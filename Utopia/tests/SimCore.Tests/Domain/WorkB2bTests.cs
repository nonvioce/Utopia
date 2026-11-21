using System;
using System.Collections.Generic;
using System.IO;
using SimCore.Components;
using SimCore.Content;
using SimCore.Domain.AICore;
using SimCore.Domain.FarmCore;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using Xunit;
using DomainWorld = SimCore.Domain.WorldCore;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// B2b-1:作业面归属统一、按工作区派采集、格占用登记、失败退避(放弃目标)与 0x19A 可见事件。
    /// 每项都有「去掉该改动就变红」的断言(见各用例注释)。
    /// </summary>
    public class WorkB2bTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static SimEngine NewEngine(string? root = null)
        {
            SimEngine engine = root == null
                ? SimEngine.Create(DataDir(), 20261120)
                : SimEngine.Create(DataDir(), 20261120, root);
            engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
            return engine;
        }

        private static string TempRoot()
            => Path.Combine(Path.GetTempPath(), "utopia_b2b_" + Guid.NewGuid().ToString("N"));

        private static bool TryFindGrassCell(SimEngine engine, Cell center, int radius, out Cell found)
        {
            for (int r = 0; r <= radius; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        var c = new Cell(center.X + dx, center.Y + dy);
                        if (engine.WorldCore.NaturalBase(c) != DomainWorld.BlockIds.Grass) continue;
                        if (engine.WorldCore.GetBlock(c) != DomainWorld.BlockIds.Grass) continue;
                        found = c;
                        return true;
                    }
            found = default;
            return false;
        }

        private static bool TryFindGatherable(SimEngine engine, Cell center, int radius, out Cell found)
        {
            for (int r = 1; r <= radius; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        var c = new Cell(center.X + dx, center.Y + dy);
                        if (engine.Content.GatherableOfTerrain(engine.WorldCore.GetBlock(c)) == 0) continue;
                        found = c;
                        return true;
                    }
            found = default;
            return false;
        }

        /// <summary>找一块 12 格内没有采集物、且附近有草地的锚点(避免工作区自动派采集任务干扰对照)。</summary>
        private static Cell FindBareCell(SimEngine engine, Cell from)
        {
            for (int step = 40; step <= 400; step += 40)
            {
                var c = new Cell(from.X + step, from.Y);
                engine.WorldCore.EnsureLoaded(c);
                if (!TryFindGatherable(engine, c, 12, out _)
                    && TryFindGrassCell(engine, c, 2, out _)) return c;
            }
            return new Cell(from.X + 800, from.Y);
        }

        /// <summary>系统行为放置采集物地形(actor=0 跳过材料/距离校验)。</summary>
        private static bool PlaceGatherable(SimEngine engine, Cell cell, string id)
        {
            ushort gid = engine.Content.GatherableIdOf(id);
            if (gid == 0 || !engine.Content.TryGetGatherable(gid, out GatherableDto dto)) return false;
            engine.WorldCore.EnsureLoaded(cell);
            TestSim.Directed(engine, EventIds.BlockChangeRequest, default, default,
                new DomainWorld.BlockChangePayload(cell, dto.TerrainId,
                    DomainWorld.BlockActions.Place, default));
            return engine.WorldCore.GetBlock(cell) == dto.TerrainId;
        }

        /// <summary>在 center 的环(minR..maxR)上摆 count 个采集物,避开 avoid 附近。</summary>
        private static List<Cell> PlaceGatherables(SimEngine engine, Cell center, int minR, int maxR,
            int count, Cell avoid, int avoidRadius, string gatherableId)
        {
            var cells = new List<Cell>();
            for (int r = minR; r <= maxR && cells.Count < count; r++)
                for (int dy = -r; dy <= r && cells.Count < count; dy++)
                    for (int dx = -r; dx <= r && cells.Count < count; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        var c = new Cell(center.X + dx, center.Y + dy);
                        if (avoidRadius > 0 && GridMath.Chebyshev(c, avoid) <= avoidRadius) continue;
                        if (engine.WorldCore.GetBlock(c) != DomainWorld.BlockIds.Grass) continue;
                        if (PlaceGatherable(engine, c, gatherableId)) cells.Add(c);
                    }
            return cells;
        }

        /// <summary>玩家亲手种下并催熟一块地(返回 plotId,0 = 失败;调用后玩家站在地块上)。</summary>
        private static int PlantMaturePlayerCrop(SimEngine engine, Cell plotCell)
        {
            ushort seed = engine.Content.ItemIdOf("item:wheat_seed");
            engine.DebugTeleportPlayer(plotCell);
            engine.GrantItem(engine.Player, seed, 1);
            TestSim.Directed(engine, EventIds.PlantRequest, engine.Player, engine.Player,
                new PlantPayload(plotCell, seed));
            int plotId = engine.FarmPlots.PlotIdAtCell(plotCell);
            if (plotId == 0) return 0;
            engine.DebugFarmAdvance(60000);
            return plotId;
        }

        /// <summary>向 NPC 下达采集任务(0x190);当前只有自动口径(priority 0)。</summary>
        private static bool AssignGatherTask(SimEngine engine, EntityId npc)
        {
            if (!engine.World.Exists(npc)) return false;
            TestSim.Directed(engine, EventIds.TaskAssignRequest, npc, engine.Player,
                new TaskAssignPayload(TaskTypes.Gather, default, engine.Player));
            return true;
        }

        private static bool TickUntil(SimEngine engine, Func<bool> condition, int maxTicks)
        {
            for (int i = 0; i < maxTicks; i++)
            {
                engine.Tick();
                if (condition()) return true;
            }
            return false;
        }

        /// <summary>推进直到 workers 中有人登记占用(返回该队友;超时 = default)。</summary>
        private static EntityId WaitForHolder(SimEngine engine, params EntityId[] workers)
        {
            for (int t = 0; t < 300; t++)
            {
                engine.Tick();
                for (int i = 0; i < workers.Length; i++)
                    if (engine.ReservedCellOf(workers[i]) != default) return workers[i];
            }
            return default;
        }

        [Fact]
        public void 玩家名下的成熟地块_队友会来收()
        {
            SimEngine engine = NewEngine();
            Cell bare = FindBareCell(engine, engine.World.Get<CompPosition>(engine.Player).Cell);
            Assert.True(TryFindGrassCell(engine, bare, 3, out Cell plotCell), "对照锚点附近应有草地");
            engine.DebugTeleportPlayer(plotCell);

            // 玩家亲手播种并催熟:地块归属玩家。
            int plotId = PlantMaturePlayerCrop(engine, plotCell);
            Assert.NotEqual(0, plotId);
            Assert.True(engine.FarmPlots.IsMature(plotId), "玩家地块应成熟");

            // 玩家走远,只留队友在区内:收获只能由队友触发。
            engine.DebugTeleportPlayer(new Cell(plotCell.X + 20, plotCell.Y));
            Assert.True(engine.WorldCore.TryCreateWorkArea(plotCell, engine.Player, out uint areaId));
            EntityId npc = engine.SpawnNpc(new Cell(plotCell.X + 1, plotCell.Y), NpcRoles.Farmer, 0);
            Assert.True(npc.IsValid);
            Assert.True(engine.WorldCore.TryBindTeammate(areaId, npc));

            int harvested = 0;
            EntityId harvestActor = default;
            Cell npcAtHarvest = default;
            engine.Bus.Subscribe(EventIds.CropHarvested, (in SimEvent ev) =>
            {
                var p = engine.Arena.GetRef<HarvestedPayload>(ev.Payload);
                if (p.PlotId != plotId) return;
                harvested++;
                harvestActor = p.Actor;
                npcAtHarvest = engine.World.Get<CompPosition>(npc).Cell;
            });

            // 去掉「归属本人或玩家」判定(只认 plot.Owner == id)时,harvested 恒为 0 → 本断言红。
            Assert.True(TickUntil(engine, () => harvested > 0, 400), "队友应收割玩家名下的成熟地块");
            Assert.Equal(engine.Player, harvestActor); // 产出归地块主人
            Assert.True(Math.Max(Math.Abs(npcAtHarvest.X - plotCell.X),
                Math.Abs(npcAtHarvest.Y - plotCell.Y)) <= 3, "收割时队友应在成熟地块 3 格内");
            Assert.True(engine.WorkAcceptedCount(npc) > 0);
        }

        [Fact]
        public void 采集_绑定工作区后自动派活_未绑定不派()
        {
            SimEngine engine = NewEngine();
            Cell start = engine.World.Get<CompPosition>(engine.Player).Cell;
            Assert.True(TryFindGatherable(engine, start, 8, out Cell gatherable));
            Assert.True(TryFindGrassCell(engine, gatherable, 2, out Cell workerCell));
            Assert.True(engine.WorldCore.TryCreateWorkArea(gatherable, engine.Player, out uint areaId));

            EntityId worker = engine.SpawnNpc(workerCell, NpcRoles.Farmer, 0);
            Assert.True(worker.IsValid);
            Assert.True(engine.WorldCore.TryBindTeammate(areaId, worker));
            int requests = 0;
            Cell requested = default;
            engine.Bus.SubscribeDirected(EventIds.GatherRequest, worker, (in SimEvent ev) =>
            {
                requested = engine.Arena.GetRef<GatherPayload>(ev.Payload).Cell;
                requests++;
            });

            // 去掉「按工作区自动持有采集任务」时 requests 恒为 0 → 本断言红。
            Assert.True(TickUntil(engine, () => requests > 0, 120), "绑定工作区的队友应自动接采集任务");
            Assert.True(engine.WorldCore.IsCellInWorkAreaOf(worker, requested), "采集目标必须落在工作区内");
            Assert.NotEqual((ushort)0,
                engine.Content.GatherableOfTerrain(engine.WorldCore.GetBlock(requested)));
            Assert.Equal(TaskTypes.Gather, engine.AI.FirstTask(worker));

            // 对照:同样站在区内但未绑定 → 不派活、不发采集请求。
            EntityId control = engine.SpawnNpc(workerCell, NpcRoles.Farmer, 1);
            Assert.False(engine.WorldCore.HasWorkArea(control));
            int controlRequests = 0;
            engine.Bus.SubscribeDirected(EventIds.GatherRequest, control, (in SimEvent _) => controlRequests++);
            for (int i = 0; i < 150; i++) engine.Tick();
            Assert.Equal(0, controlRequests);
            Assert.Equal(0, engine.WorkAcceptedCount(control));

            // 非空过校验:同一位置补一棵新树并把对照绑定到工作区 → 同一队友应立刻接活,
            // 证明上面的 0 来自工作区门控,而不是「附近已经没有采集物」。
            List<Cell> fresh = PlaceGatherables(engine, gatherable, 1, 6, 1,
                engine.World.Get<CompPosition>(worker).Cell, 1, "gatherable:apple_tree");
            Assert.Single(fresh);
            Assert.True(engine.WorldCore.TryBindTeammate(areaId, control));
            Assert.True(TickUntil(engine, () => controlRequests > 0, 300), "绑定后同一队友应接采集任务");
        }

        [Fact]
        public void 占用_同区四人不抢同一格()
        {
            SimEngine engine = NewEngine();
            Cell bare = FindBareCell(engine, engine.World.Get<CompPosition>(engine.Player).Cell);
            Assert.True(engine.WorldCore.TryCreateWorkArea(bare, engine.Player, out uint areaId));
            Assert.True(TryFindGrassCell(engine, bare, 2, out Cell npcCell));

            // 区内只放 1 棵树:4 人都想要它。没有占用登记时 4 人会同时登记同一格。
            List<Cell> trees = PlaceGatherables(engine, bare, 4, 6, 1, npcCell, 1,
                "gatherable:apple_tree");
            Assert.Single(trees);
            Cell treeCell = trees[0];

            var mates = new EntityId[4];
            for (int i = 0; i < mates.Length; i++)
            {
                mates[i] = engine.SpawnNpc(new Cell(npcCell.X + i, npcCell.Y + 1), NpcRoles.Farmer, (byte)i);
                Assert.True(engine.WorldCore.TryBindTeammate(areaId, mates[i]));
            }

            // 去掉 TryReserveCell 的「他人已占」判定时,4 人会同 tick 抢到同一格 → holding=4 必红。
            int maxHolders = 0;
            for (int t = 0; t < 400; t++)
            {
                engine.Tick();
                int holding = 0;
                for (int i = 0; i < mates.Length; i++)
                    if (engine.ReservedCellOf(mates[i]) == treeCell) holding++;
                if (holding > maxHolders) maxHolders = holding;
                Assert.True(holding <= 1, $"格 {treeCell} 同一时刻被 {holding} 名队友占用");
            }
            Assert.Equal(1, maxHolders); // >0 证明断言不是空过
        }

        [Fact]
        public void 占用_解绑死亡与读档释放()
        {
            string root = TempRoot();
            try
            {
                SimEngine engine = NewEngine(root);
                Cell bare = FindBareCell(engine, engine.World.Get<CompPosition>(engine.Player).Cell);
                Assert.True(engine.WorldCore.TryCreateWorkArea(bare, engine.Player, out uint areaId));
                Assert.True(TryFindGrassCell(engine, bare, 2, out Cell npcCell));
                EntityId a = engine.SpawnNpc(npcCell, NpcRoles.Farmer, 0);
                EntityId b = engine.SpawnNpc(new Cell(npcCell.X + 1, npcCell.Y), NpcRoles.Farmer, 1);
                Assert.True(engine.WorldCore.TryBindTeammate(areaId, a));
                Assert.True(engine.WorldCore.TryBindTeammate(areaId, b));

                // 解绑释放:放一棵树,等到有人登记占用,解绑后必须立即释放。
                Assert.Single(PlaceGatherables(engine, bare, 3, 6, 1, npcCell, 1, "gatherable:apple_tree"));
                EntityId holder = WaitForHolder(engine, a, b);
                Assert.True(holder.IsValid, "应有一名队友登记占用(否则释放断言空过)");
                Assert.True(engine.UnbindNpcFromWorkArea(holder));
                engine.Tick();
                Assert.Equal(default, engine.ReservedCellOf(holder));

                // 死亡释放:重新绑定,再放一棵树,持有占用后击杀。
                Assert.True(engine.WorldCore.TryBindTeammate(areaId, holder));
                Assert.Single(PlaceGatherables(engine, bare, 3, 6, 1, npcCell, 1, "gatherable:apple_tree"));
                holder = WaitForHolder(engine, a, b);
                Assert.True(holder.IsValid, "死亡前应持有占用(否则释放断言空过)");
                engine.Arena.Reset();
                uint h = engine.Arena.Alloc(new DamagePayload(DamageType.True, 0));
                engine.Bus.Publish(SimEvent.Directed(EventIds.DamageRequest, holder, default,
                    Fp32.FromInt(9999), h));
                engine.Tick();
                engine.Tick();
                Assert.False(engine.World.Exists(holder));
                Assert.Equal(default, engine.ReservedCellOf(holder));

                // 读档清空:存活队友仍持有占用时存档,读档后必须为空。
                Assert.Single(PlaceGatherables(engine, bare, 3, 6, 1, npcCell, 1, "gatherable:apple_tree"));
                Assert.True(WaitForHolder(engine, a, b).IsValid, "存档前应有人持有占用(否则读档断言空过)");
                Assert.True(engine.SaveGame(1));
                var loaded = SimEngine.Create(DataDir(), 20261120, root);
                Assert.True(loaded.LoadGame(1), loaded.LastLoadError);
                Assert.Equal(default, loaded.ReservedCellOf(a));
                Assert.Equal(default, loaded.ReservedCellOf(b));
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        [Fact]
        public void 采集失败_发可见事件并进入冷却_不再每十tick重试()
        {
            SimEngine engine = NewEngine();
            Cell bare = FindBareCell(engine, engine.World.Get<CompPosition>(engine.Player).Cell);
            Assert.True(TryFindGrassCell(engine, bare, 2, out Cell npcCell));
            Assert.True(engine.WorldCore.TryCreateWorkArea(bare, engine.Player, out uint areaId));

            // 铜矿脉 T1 + 镐:农民徒手且无镐 → 必失败。
            List<Cell> veins = PlaceGatherables(engine, npcCell, 1, 2, 1, default, 0,
                "gatherable:copper_vein");
            Assert.Single(veins);
            Cell veinCell = veins[0];

            EntityId npc = engine.SpawnNpc(npcCell, NpcRoles.Farmer, 0);
            Assert.True(npc.IsValid);
            Assert.True(engine.WorldCore.TryBindTeammate(areaId, npc));

            int failures = 0;
            byte reason = 0;
            engine.Bus.Subscribe(EventIds.WorkFailed, (in SimEvent ev) =>
            {
                var p = engine.Arena.GetRef<WorkFailedPayload>(ev.Payload);
                if (p.Worker != npc || p.Cell != veinCell) return;
                failures++;
                reason = p.Reason;
            });

            // 去掉 0x19A 发布时 failures 恒为 0 → 红;去掉冷却时 200 tick 内会重试约 20 次 → 红。
            for (int i = 0; i < 200; i++) engine.Tick();
            Assert.InRange(failures, 1, AICore.TargetFailuresToSkip);
            Assert.Equal(WorkFailureReasons.NoTool, reason);
            Assert.True(engine.TargetFailureCount(veinCell) <= AICore.TargetFailuresToSkip);
            // 连续失败达阈值 → 该格被放弃(长冷却 + 选目标跳过),不再是「每 60 tick 重试」。
            Assert.True(engine.IsTargetSkipped(veinCell), "连续失败后应放弃该格(长冷却)");
            // 失败即释放该目标占用(此处 NPC 可能已转去农活并登记了另一个格子,故只断言矿脉未被占)。
            Assert.NotEqual(veinCell, engine.ReservedCellOf(npc));
        }

        [Fact]
        public void 采集_连续失败三次后改去区内另一格_不原地等()
        {
            SimEngine engine = NewEngine();
            Cell bare = FindBareCell(engine, engine.World.Get<CompPosition>(engine.Player).Cell);
            Assert.True(TryFindGrassCell(engine, bare, 2, out Cell npcCell));
            Assert.True(engine.WorldCore.TryCreateWorkArea(bare, engine.Player, out uint areaId));

            // 最近目标:铜矿脉(T1,徒手必失败)。
            List<Cell> veins = PlaceGatherables(engine, npcCell, 1, 2, 1, default, 0,
                "gatherable:copper_vein");
            Assert.Single(veins);
            Cell veinCell = veins[0];
            // 区内另一格:可采的苹果树。
            List<Cell> trees = PlaceGatherables(engine, npcCell, 4, 5, 1, veinCell, 2,
                "gatherable:apple_tree");
            Assert.Single(trees);
            Cell treeCell = trees[0];

            EntityId npc = engine.SpawnNpc(npcCell, NpcRoles.Farmer, 0);
            Assert.True(npc.IsValid);
            Assert.True(engine.WorldCore.TryBindTeammate(areaId, npc));

            int failures = 0;
            var failReasons = new Dictionary<byte, int>();
            engine.Bus.Subscribe(EventIds.WorkFailed, (in SimEvent ev) =>
            {
                var p = engine.Arena.GetRef<WorkFailedPayload>(ev.Payload);
                if (p.Worker != npc) return;
                if (p.Cell == veinCell) failures++;
                failReasons[p.Reason] = (failReasons.TryGetValue(p.Reason, out int n) ? n : 0) + 1;
            });

            // 观测「改去另一格」:选目标即登记占用(ReservedCellOf),不截断生产事件。
            // 不用 SubscribeDirected 订阅 Plant/Water/Harvest/GatherRequest——事件总线对
            // 同一事件「实体定向处理器优先于类型处理器」,测试订阅会遮掉 FarmCore/
            // GatheringCore 的生产处理器(农田永远种不上、采集永远不结算)。
            bool requested = TickUntil(engine, () => engine.ReservedCellOf(npc) == treeCell, 1200);
            Cell npcPos = engine.World.Get<CompPosition>(npc).Cell;
            string fails = string.Empty;
            foreach (KeyValuePair<byte, int> kv in failReasons) fails += $"{kv.Key}x{kv.Value} ";
            Assert.True(requested,
                $"vein={veinCell} tree={treeCell} npc={npcPos} spawn={npcCell} " +
                $"fails={fails} veinFails={engine.TargetFailureCount(veinCell)} " +
                $"plots={engine.FarmPlots.PlotCount} accepted={engine.WorkAcceptedCount(npc)} " +
                $"firstTask={engine.AI.FirstTask(npc)} reserved={engine.ReservedCellOf(npc)} " +
                $"inArea={engine.WorldCore.IsCellInWorkAreaOf(npc, treeCell)} treeBlock={engine.WorldCore.GetBlock(treeCell)}");
            // S3 起「缺工具」对同一目标只发布一次 0x19A(限频,避免 60 tick 冷却到期后刷屏),
            // 因此 0x19A 条数不再等于连续失败次数 —— 度量对象改为 AI 内部的失败计数,
            // 语义不变:矿脉仍需先累积 3 次连续失败才会被放弃。
            int veinFailures = engine.TargetFailureCount(veinCell);
            Assert.True(veinFailures >= AICore.TargetFailuresToSkip,
                $"矿脉应先累积 {AICore.TargetFailuresToSkip} 次连续失败" +
                $"(实际 {veinFailures};0x19A 已按 S3 去重,收到 {failures} 条)");
        }

        [Fact]
        public void 自动采集任务_让位于自主农活_先收成熟作物()
        {
            SimEngine engine = NewEngine();
            Cell bare = FindBareCell(engine, engine.World.Get<CompPosition>(engine.Player).Cell);
            Assert.True(TryFindGrassCell(engine, bare, 3, out Cell plotCell), "对照锚点附近应有草地");
            int plotId = PlantMaturePlayerCrop(engine, plotCell);
            Assert.NotEqual(0, plotId);
            Assert.True(engine.FarmPlots.IsMature(plotId), "玩家地块应成熟");

            engine.DebugTeleportPlayer(new Cell(plotCell.X + 20, plotCell.Y));
            Assert.True(engine.WorldCore.TryCreateWorkArea(plotCell, engine.Player, out uint areaId));
            Assert.True(TryFindGrassCell(engine, plotCell, 2, out Cell npcCell));
            Assert.Equal(2, PlaceGatherables(engine, plotCell, 3, 5, 2, npcCell, 2,
                "gatherable:apple_tree").Count);

            EntityId npc = engine.SpawnNpc(npcCell, NpcRoles.Farmer, 0);
            Assert.True(npc.IsValid);
            Assert.True(engine.WorldCore.TryBindTeammate(areaId, npc));
            // 队列里先挂一条优先级 0 的自动采集任务:农活若排在它后面,采集会抢走这一 tick。
            Assert.True(AssignGatherTask(engine, npc));

            int tick = 0, harvestTick = -1, firstGatherTick = -1;
            engine.Bus.Subscribe(EventIds.CropHarvested, (in SimEvent ev) =>
            {
                if (engine.Arena.GetRef<HarvestedPayload>(ev.Payload).PlotId == plotId) harvestTick = tick;
            });
            engine.Bus.SubscribeDirected(EventIds.GatherRequest, npc, (in SimEvent _) =>
            {
                if (firstGatherTick < 0) firstGatherTick = tick;
            });
            for (; tick < 600; tick++) engine.Tick();

            // 去掉「优先级 0 让位于农活」的顺序时,采集请求会先发出 → 本断言红。
            Assert.True(harvestTick >= 0, "成熟作物应先被收掉");
            Assert.True(firstGatherTick < 0 || firstGatherTick > harvestTick,
                "优先级 0 的自动采集任务不得抢在自主农活之前");
        }
    }
}
