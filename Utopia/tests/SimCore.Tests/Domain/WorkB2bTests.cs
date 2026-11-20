using System;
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
    /// B2b-1:作业面归属统一、按工作区派采集、格占用登记、失败退避与 0x19A 可见事件。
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

        /// <summary>找一块 12 格内没有任何采集物的格子(避免工作区自动派采集任务干扰对照)。</summary>
        private static Cell FindBareCell(SimEngine engine, Cell from)
        {
            for (int step = 40; step <= 400; step += 40)
            {
                var c = new Cell(from.X + step, from.Y);
                engine.WorldCore.EnsureLoaded(c);
                if (!TryFindGatherable(engine, c, 12, out _)) return c;
            }
            return new Cell(from.X + 800, from.Y);
        }

        /// <summary>取格子的 8 邻域内第一块草地(用于摆采集物,避免压在 NPC 脚下)。</summary>
        private static bool TryFindNeighborGrass(SimEngine engine, Cell center, out Cell found)
        {
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    var c = new Cell(center.X + dx, center.Y + dy);
                    if (engine.WorldCore.GetBlock(c) != DomainWorld.BlockIds.Grass) continue;
                    found = c;
                    return true;
                }
            found = default;
            return false;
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

        private static bool TickUntil(SimEngine engine, Func<bool> condition, int maxTicks)
        {
            for (int i = 0; i < maxTicks; i++)
            {
                engine.Tick();
                if (condition()) return true;
            }
            return false;
        }

        [Fact]
        public void 玩家名下的成熟地块_队友会来收()
        {
            SimEngine engine = NewEngine();
            Cell bare = FindBareCell(engine, engine.World.Get<CompPosition>(engine.Player).Cell);
            Assert.True(TryFindGrassCell(engine, bare, 3, out Cell plotCell), "对照锚点附近应有草地");
            engine.DebugTeleportPlayer(plotCell);

            // 玩家亲手播种并催熟:地块归属玩家。
            ushort seed = engine.Content.ItemIdOf("item:wheat_seed");
            engine.GrantItem(engine.Player, seed, 1);
            TestSim.Directed(engine, EventIds.PlantRequest, engine.Player, engine.Player,
                new PlantPayload(plotCell, seed));
            int plotId = engine.FarmPlots.PlotIdAtCell(plotCell);
            Assert.NotEqual(0, plotId);
            engine.DebugFarmAdvance(60000);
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
        }

        [Fact]
        public void 占用_同区四人不抢同一格_离开死亡与读档释放()
        {
            string root = TempRoot();
            try
            {
                SimEngine engine = NewEngine(root);
                Cell anchor = engine.World.Get<CompPosition>(engine.Player).Cell;
                engine.WorldCore.EnsureLoaded(anchor);
                Assert.True(engine.WorldCore.TryCreateWorkArea(anchor, engine.Player, out uint areaId));

                // 在锚点 5 格外放 4 个采集物(给占用登记留出走路时间)。
                int placed = 0;
                for (int dy = -5; dy <= 5 && placed < 4; dy++)
                    for (int dx = -5; dx <= 5 && placed < 4; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != 5) continue;
                        var c = new Cell(anchor.X + dx, anchor.Y + dy);
                        if (engine.WorldCore.GetBlock(c) != DomainWorld.BlockIds.Grass) continue;
                        if (PlaceGatherable(engine, c, "gatherable:apple_tree")) placed++;
                    }
                Assert.Equal(4, placed);

                var mates = new EntityId[4];
                for (int i = 0; i < mates.Length; i++)
                {
                    mates[i] = engine.SpawnNpc(new Cell(anchor.X + 1 + i, anchor.Y + 1), NpcRoles.Farmer, (byte)i);
                    Assert.True(engine.WorldCore.TryBindTeammate(areaId, mates[i]));
                }

                int maxDistinct = 0;
                for (int t = 0; t < 60; t++)
                {
                    engine.Tick();
                    var seen = new System.Collections.Generic.Dictionary<Cell, EntityId>();
                    int distinct = 0;
                    for (int i = 0; i < mates.Length; i++)
                    {
                        Cell cell = engine.ReservedCellOf(mates[i]);
                        if (cell == default) continue;
                        distinct++;
                        // 去掉占用登记时,4 人会同时选中同一格 → 这里必红。
                        Assert.False(seen.TryGetValue(cell, out EntityId holder) && holder != mates[i],
                            $"格 {cell} 被 {holder} 与 {mates[i]} 同时占用");
                        seen[cell] = mates[i];
                    }
                    if (distinct > maxDistinct) maxDistinct = distinct;
                }
                Assert.True(maxDistinct >= 2, $"同区队友应分散作业(实际最大并发占用 {maxDistinct})");

                // 解绑与死亡释放占用。
                Assert.True(engine.UnbindNpcFromWorkArea(mates[0]));
                engine.Tick();
                Assert.Equal(default, engine.ReservedCellOf(mates[0]));

                engine.Arena.Reset();
                uint h = engine.Arena.Alloc(new DamagePayload(DamageType.True, 0));
                engine.Bus.Publish(SimEvent.Directed(EventIds.DamageRequest, mates[1], default,
                    Fp32.FromInt(9999), h));
                engine.Tick();
                engine.Tick();
                Assert.False(engine.World.Exists(mates[1]));
                Assert.Equal(default, engine.ReservedCellOf(mates[1]));

                // 读档清空占用(瞬态状态不跨档)。
                Assert.True(engine.SaveGame(1));
                var loaded = SimEngine.Create(DataDir(), 20261120, root);
                Assert.True(loaded.LoadGame(1), loaded.LastLoadError);
                Assert.Equal(default, loaded.ReservedCellOf(mates[2]));
                Assert.Equal(default, loaded.ReservedCellOf(mates[3]));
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
            Assert.True(TryFindNeighborGrass(engine, npcCell, out Cell veinCell));
            Assert.True(PlaceGatherable(engine, veinCell, "gatherable:copper_vein"));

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
            Assert.True(engine.IsTargetCoolingDown(veinCell), "连续失败后应进入长冷却(换目标)");
            Assert.Equal(default, engine.ReservedCellOf(npc)); // 失败即释放占用
        }
    }
}
