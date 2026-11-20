using System;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using SimCore.Components;
using SimCore.Domain.AICore;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.Save;
using SimCore.World;
using Xunit;
using DomainWorld = SimCore.Domain.WorldCore;

namespace SimCore.Tests.Domain
{
    /// <summary>B2a 工作区:创建/绑定/解绑、区域门控、上限、旧档缺字段、拆卸解绑、存档往返。</summary>
    public class WorkAreaTests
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
            => Path.Combine(Path.GetTempPath(), "utopia_b2a_workarea_" + Guid.NewGuid().ToString("N"));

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

        private static void Place(SimEngine engine, Cell cell)
        {
            engine.EnqueueCommand(new SimCommand(CommandIds.PlaceBlock, engine.Player,
                cell.X, cell.Y, DomainWorld.BlockIds.WorkArea));
            engine.Tick();
        }

        private static void Remove(SimEngine engine, Cell cell)
        {
            engine.EnqueueCommand(new SimCommand(CommandIds.RemoveBlock, engine.Player,
                cell.X, cell.Y, 0));
            engine.Tick();
        }

        private static void AssignTask(SimEngine engine, EntityId npc, ushort type)
        {
            engine.Arena.Reset();
            uint h = engine.Arena.Alloc(new TaskAssignPayload(type, default, engine.Player, 50));
            engine.Bus.Publish(SimEvent.Directed(EventIds.TaskAssignRequest, npc, engine.Player, Fp32.Zero, h));
        }

        /// <summary>
        /// 推进到该 NPC 的下一个分桶调度 tick。AICore 每 <see cref="UtilityInterval"/>=10 tick
        /// 按 <c>id.Value % 10</c> 分桶,任务不是派发后下一 tick 就执行,最多等一个完整分桶周期。
        /// </summary>
        private static bool TickUntil(SimEngine engine, Func<bool> condition, int maxTicks = 32)
        {
            for (int i = 0; i < maxTicks; i++)
            {
                engine.Tick();
                if (condition()) return true;
            }
            return false;
        }

        /// <summary>
        /// 找一块「不会触发自治农活、也没有采集物」的锚点:8 格内无草地/无采集地形。
        /// 单一执行顺序下队列任务在自主农活之后才执行;门控用例需要远处工作区没有活可干,
        /// 否则农夫会一直走向播种点或等待采集,TickTask 永远轮不到。
        /// 只看 NaturalBase(不需要加载区块),水域/沙滩/石地都满足。
        /// </summary>
        private static Cell FindNoFarmAnchor(SimEngine engine, Cell from)
        {
            for (int radius = 32; radius <= 4096; radius += 32)
            {
                var candidates = new[]
                {
                    new Cell(from.X + radius, from.Y),
                    new Cell(from.X - radius, from.Y),
                    new Cell(from.X, from.Y + radius),
                    new Cell(from.X, from.Y - radius),
                };
                for (int i = 0; i < candidates.Length; i++)
                    if (IsBarrenArea(engine, candidates[i])) return candidates[i];
            }
            return new Cell(from.X + 4096, from.Y);
        }

        private static bool IsBarrenArea(SimEngine engine, Cell center)
        {
            const int r = 8;
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    ushort natural = engine.WorldCore.NaturalBase(new Cell(center.X + dx, center.Y + dy));
                    if (natural == DomainWorld.BlockIds.Grass) return false;
                    if (engine.Content.GatherableOfTerrain(natural) != 0) return false;
                }
            return true;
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

        private static void RewriteSave(string root, Action<JsonObject> mutate)
        {
            string metaPath = Path.Combine(root, "slot1", "meta.json");
            JsonObject doc = JsonNode.Parse(File.ReadAllText(metaPath))!.AsObject();
            doc.Remove("checksum");
            mutate(((JsonObject)doc["world"]!)!);
            var backend = new JsonFileBackend(root);
            backend.Write(1, Encoding.UTF8.GetBytes(doc.ToJsonString()), Array.Empty<byte>(),
                SaveSystem.SchemaVersion);
        }

        [Fact]
        public void 工作区_放置创建_绑定与解绑()
        {
            SimEngine engine = NewEngine();
            Cell cell = engine.World.Get<CompPosition>(engine.Player).Cell;
            Assert.True(TryFindGrassCell(engine, cell, 3, out cell));
            engine.GrantItem(engine.Player, engine.Content.ItemIdOf("item:workarea"), 1);
            Place(engine, cell);

            Assert.Equal(DomainWorld.BlockIds.WorkArea, engine.WorldCore.GetBlock(cell));
            Assert.Equal(1, engine.WorldCore.WorkAreaCount);
            Assert.True(engine.WorldCore.TryGetWorkAreaAt(cell, out DomainWorld.WorkAreaView area));
            Assert.Equal(engine.Player, area.Owner);
            Assert.Equal(DomainWorld.WorldCore.WorkAreaDefaultRadius, area.Radius);

            EntityId npc = engine.SpawnNpc(new Cell(cell.X + 1, cell.Y), NpcRoles.Farmer, 0);
            Assert.True(npc.IsValid);
            Assert.True(engine.WorldCore.TryBindTeammate(area.Id, npc));
            Assert.True(engine.WorldCore.HasWorkArea(npc));
            Assert.True(engine.WorldCore.IsCellInWorkAreaOf(npc, cell));

            Assert.True(engine.WorldCore.UnbindTeammate(npc));
            Assert.False(engine.WorldCore.HasWorkArea(npc));
            Assert.False(engine.WorldCore.IsCellInWorkAreaOf(npc, cell));
        }

        [Fact]
        public void 工作区_绑定不限制人身移动_区外仍可寻路()
        {
            // BLOCKER 1 回归:工作区只过滤生产目标,不限制归家/跟随/追击等移动。
            SimEngine engine = NewEngine();
            Cell anchor = engine.World.Get<CompPosition>(engine.Player).Cell;
            Assert.True(engine.WorldCore.TryCreateWorkArea(anchor, engine.Player, out uint areaId));
            EntityId npc = engine.SpawnNpc(new Cell(anchor.X + 1, anchor.Y), NpcRoles.Farmer, 0);
            Assert.True(engine.WorldCore.TryBindTeammate(areaId, npc));

            Cell inside = new Cell(anchor.X + 2, anchor.Y);
            Cell outside = new Cell(anchor.X + DomainWorld.WorldCore.WorkAreaDefaultRadius + 5, anchor.Y);
            Assert.True(engine.WorldCore.IsCellInWorkAreaOf(npc, inside));
            Assert.False(engine.WorldCore.IsCellInWorkAreaOf(npc, outside));

            Assert.True(engine.World.Has<CompMovement>(npc), "农民 NPC 应带移动组件");
            engine.WorldCore.OnMoveTo(npc, outside);
            Assert.True(engine.WorldCore.HasPath(npc, out Cell goal), "区外目标应照常生成路径");
            Assert.Equal(outside, goal);
            engine.WorldCore.OnMoveTo(npc, inside);
            Assert.True(engine.WorldCore.HasPath(npc, out goal));
            Assert.Equal(inside, goal);
        }

        [Fact]
        public void 工作区_玩家指派与按人解绑_不影响他人()
        {
            SimEngine engine = NewEngine();
            Cell cell = engine.World.Get<CompPosition>(engine.Player).Cell;
            Assert.True(TryFindGrassCell(engine, cell, 3, out cell));
            engine.GrantItem(engine.Player, engine.Content.ItemIdOf("item:workarea"), 1);
            Place(engine, cell);
            Assert.True(engine.WorldCore.TryGetWorkAreaAt(cell, out DomainWorld.WorkAreaView area));

            EntityId a = engine.SpawnNpc(new Cell(cell.X + 1, cell.Y), NpcRoles.Farmer, 0);
            EntityId b = engine.SpawnNpc(new Cell(cell.X, cell.Y + 1), NpcRoles.Farmer, 1);
            // 只有玩家指派才绑定(不再有「路过即绑」)。
            Assert.True(engine.BindNpcToWorkArea(a, cell));
            Assert.True(engine.BindNpcToWorkArea(b, cell));
            Assert.True(engine.BindNpcToWorkArea(a, cell)); // 幂等
            Assert.Equal(2, engine.WorldCore.TryGetWorkAreaOf(a, out DomainWorld.WorkAreaView view) ? view.TeammateCount : 0);

            // 按人解绑:只影响 a。
            Assert.True(engine.UnbindNpcFromWorkArea(a));
            Assert.False(engine.WorldCore.HasWorkArea(a));
            Assert.True(engine.WorldCore.HasWorkArea(b));
            Assert.True(engine.WorldCore.TryGetWorkAreaOf(b, out view));
            Assert.Equal(1, view.TeammateCount);
            Assert.True(engine.UnbindNpcFromWorkArea(a)); // 幂等:未绑定也成功
            Assert.True(engine.WorldCore.TryGetWorkAreaAt(cell, out _));

            // 不存在的锚点 / 非 NPC 目标:拒绝。
            Assert.False(engine.BindNpcToWorkArea(a, new Cell(cell.X + 50, cell.Y + 50)));
            Assert.False(engine.BindNpcToWorkArea(engine.Player, cell));
        }

        [Fact]
        public void 工作区_无工作区队友不自动生产()
        {
            SimEngine engine = NewEngine();
            Cell playerCell = engine.World.Get<CompPosition>(engine.Player).Cell;
            Assert.True(TryFindGrassCell(engine, playerCell, 6, out Cell cell));
            EntityId npc = engine.SpawnNpc(cell, NpcRoles.Farmer, 0);
            Assert.True(npc.IsValid);
            Assert.False(engine.WorldCore.HasWorkArea(npc));

            for (int i = 0; i < 200; i++) engine.Tick();
            Assert.Equal(0, engine.WorkAcceptedCount(npc));
        }

        [Fact]
        public void 工作区_站在区内不自动绑定_显式指派后才绑()
        {
            // BLOCKER 2 回归:若恢复「路过/站进区域自动绑定」,本用例第一段断言必红。
            SimEngine engine = NewEngine();
            Cell playerCell = engine.World.Get<CompPosition>(engine.Player).Cell;
            Assert.True(TryFindGrassCell(engine, playerCell, 4, out Cell anchor));
            Assert.True(engine.WorldCore.TryCreateWorkArea(anchor, engine.Player, out uint areaId));
            Assert.True(engine.WorldCore.TryGetWorkAreaAt(anchor, out DomainWorld.WorkAreaView area));

            // NPC 出生在工作区内部,原地 tick 200 次:不得自动绑定,也不得接活。
            EntityId npc = engine.SpawnNpc(new Cell(anchor.X + 1, anchor.Y), NpcRoles.Farmer, 0);
            Assert.True(npc.IsValid);
            Cell npcCell = engine.World.Get<CompPosition>(npc).Cell;
            Assert.True(area.Contains(npcCell), "NPC 应站在工作区内");

            for (int i = 0; i < 200; i++) engine.Tick();
            Assert.False(engine.WorldCore.HasWorkArea(npc), "站在工作区内不应自动绑定");
            Assert.Equal(0, engine.WorkAcceptedCount(npc));
            Assert.True(engine.WorldCore.TryGetWorkAreaAt(anchor, out area));
            Assert.Equal(0, area.TeammateCount);

            // 只有显式指派才绑定。
            Assert.True(engine.BindNpcToWorkArea(npc, anchor));
            Assert.True(engine.WorldCore.HasWorkArea(npc));
            Assert.True(engine.WorldCore.TryGetWorkAreaAt(anchor, out area));
            Assert.Equal(1, area.TeammateCount);
        }

        [Fact]
        public void 工作区_区内目标被接受_与区域外对照()
        {
            SimEngine engine = NewEngine();
            Cell playerCell = engine.World.Get<CompPosition>(engine.Player).Cell;
            Assert.True(TryFindGrassCell(engine, playerCell, 4, out Cell cell));

            Assert.True(engine.WorldCore.TryCreateWorkArea(cell, engine.Player, out uint areaId));
            EntityId worker = engine.SpawnNpc(cell, NpcRoles.Farmer, 0);
            Assert.True(worker.IsValid);
            Assert.True(engine.WorldCore.TryBindTeammate(areaId, worker));

            // 对照:另一名农民不在任何工作区内。
            Assert.True(TryFindGrassCell(engine, new Cell(playerCell.X + 20, playerCell.Y), 6,
                out Cell controlCell));
            EntityId control = engine.SpawnNpc(controlCell, NpcRoles.Farmer, 1);
            Assert.True(control.IsValid);
            Assert.False(engine.WorldCore.HasWorkArea(control));

            for (int i = 0; i < 300; i++) engine.Tick();
            Assert.True(engine.WorkAcceptedCount(worker) > 0, "工作区内的农民应接活");
            Assert.Equal(0, engine.WorkAcceptedCount(control));
        }

        [Fact]
        public void 工作区_单存档上限与每区队友上限_拒绝且给出理由()
        {
            SimEngine engine = NewEngine();
            int max = DomainWorld.WorldCore.WorkAreaPerSaveMax;
            Assert.Equal(4, max); // B1.1:单机单存档单人,统一上限 4
            Assert.Equal(4, DomainWorld.WorldCore.WorkAreaTeammateMax);
            for (int i = 0; i < max; i++)
                Assert.True(engine.WorldCore.TryCreateWorkArea(new Cell(i * 40, 0), engine.Player,
                    out _));
            Assert.Equal(max, engine.WorldCore.WorkAreaCount);

            Assert.False(engine.WorldCore.TryCreateWorkArea(new Cell(999, 999), engine.Player, out _));
            Assert.Contains("单存档", engine.WorldCore.LastWorkAreaError);
            Assert.Equal(max, engine.WorldCore.WorkAreaCount);

            // 每区队友上限:4 名成功,第 5 名拒绝。
            Assert.True(engine.WorldCore.TryGetWorkAreaAt(new Cell(0, 0), out DomainWorld.WorkAreaView area));
            int mateMax = DomainWorld.WorldCore.WorkAreaTeammateMax;
            for (int i = 0; i < mateMax; i++)
            {
                EntityId npc = engine.SpawnNpc(new Cell(2 + i, 1), NpcRoles.Farmer, (byte)i);
                Assert.True(engine.WorldCore.TryBindTeammate(area.Id, npc), $"第 {i + 1} 名队友应绑定成功");
            }
            EntityId extra = engine.SpawnNpc(new Cell(10, 1), NpcRoles.Farmer, 9);
            Assert.False(engine.WorldCore.TryBindTeammate(area.Id, extra));
            Assert.Contains("上限", engine.WorldCore.LastWorkAreaError);
        }

        [Fact]
        public void 工作区_拆卸标记解绑全部队友()
        {
            SimEngine engine = NewEngine();
            Cell cell = engine.World.Get<CompPosition>(engine.Player).Cell;
            Assert.True(TryFindGrassCell(engine, cell, 3, out cell));
            engine.GrantItem(engine.Player, engine.Content.ItemIdOf("item:workarea"), 1);
            Place(engine, cell);
            Assert.True(engine.WorldCore.TryGetWorkAreaAt(cell, out DomainWorld.WorkAreaView area));

            EntityId a = engine.SpawnNpc(new Cell(cell.X + 1, cell.Y), NpcRoles.Farmer, 0);
            EntityId b = engine.SpawnNpc(new Cell(cell.X, cell.Y + 1), NpcRoles.Farmer, 1);
            Assert.True(engine.WorldCore.TryBindTeammate(area.Id, a));
            Assert.True(engine.WorldCore.TryBindTeammate(area.Id, b));

            Remove(engine, cell);
            Assert.Equal(0, engine.WorldCore.WorkAreaCount);
            Assert.False(engine.WorldCore.HasWorkArea(a));
            Assert.False(engine.WorldCore.HasWorkArea(b));
            Assert.False(engine.WorldCore.IsCellInWorkAreaOf(a, cell));
        }

        [Fact]
        public void 工作区_随存档往返()
        {
            string root = TempRoot();
            try
            {
                SimEngine a = NewEngine(root);
                Cell cell = a.World.Get<CompPosition>(a.Player).Cell;
                Assert.True(TryFindGrassCell(a, cell, 3, out cell));
                a.GrantItem(a.Player, a.Content.ItemIdOf("item:workarea"), 1);
                Place(a, cell);
                Assert.True(a.WorldCore.TryGetWorkAreaAt(cell, out DomainWorld.WorkAreaView saved));
                EntityId npc = a.SpawnNpc(new Cell(cell.X + 1, cell.Y), NpcRoles.Farmer, 0);
                Assert.True(a.BindNpcToWorkArea(npc, cell));
                Assert.True(a.SaveGame(1));

                var b = SimEngine.Create(DataDir(), 20261120, root);
                Assert.True(b.LoadGame(1), b.LastLoadError + " | " + string.Join(" | ", SimLog.Recent(8)));
                Assert.Equal(1, b.WorldCore.WorkAreaCount);
                Assert.True(b.WorldCore.TryGetWorkAreaOf(npc, out DomainWorld.WorkAreaView view));
                Assert.Equal(cell, view.Anchor);
                Assert.Equal(1, view.TeammateCount);
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        [Fact]
        public void 工作区_旧档缺work_areas按空()
        {
            string root = TempRoot();
            try
            {
                SimEngine a = NewEngine(root);
                Assert.True(a.WorldCore.TryCreateWorkArea(new Cell(5, 5), a.Player, out _));
                Assert.True(a.SaveGame(1));
                RewriteSave(root, world => world.Remove("work_areas"));

                var b = SimEngine.Create(DataDir(), 20261120, root);
                Assert.True(b.LoadGame(1), b.LastLoadError + " | " + string.Join(" | ", SimLog.Recent(8)));
                Assert.Equal(0, b.WorldCore.WorkAreaCount);
                Assert.False(b.WorldCore.TryGetWorkAreaAt(new Cell(5, 5), out _));
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        [Fact]
        public void 任务队列_采集任务只认工作区内的目标()
        {
            SimEngine engine = NewEngine();
            Cell start = engine.World.Get<CompPosition>(engine.Player).Cell;
            Assert.True(TryFindGatherable(engine, start, 8, out Cell gatherable));
            Assert.True(TryFindGrassCell(engine, gatherable, 2, out Cell workerCell));

            // 无工作区:采集任务被门控丢弃(任务在 NPC 的分桶 tick 才执行,最多等 10 tick)。
            // GatherRequest 是定向事件,EventBus 只按 (Type, Target) 派发,广播订阅收不到;
            // 探针必须用按实体的定向订阅,否则「没观测到」会被误读成「没发出」。
            EntityId unbound = engine.SpawnNpc(workerCell, NpcRoles.Farmer, 0);
            int unboundRequests = 0;
            engine.Bus.SubscribeDirected(EventIds.GatherRequest, unbound,
                (in SimEvent ev) => unboundRequests++);
            AssignTask(engine, unbound, TaskTypes.Gather);
            Assert.True(TickUntil(engine, () => engine.WorkRejectedCount(unbound) > 0),
                "无工作区不应接采集任务");
            Assert.Equal(0, unboundRequests);

            // 附近有采集物,但绑定的工作区在远处:目标全部在区外 → 丢弃。
            // (NPC 站在玩家附近以保证被模拟;门控只看「目标格是否属于绑定区域」。)
            // 远处区域无农活也无采集物,农夫才能轮空到 TickTask 处理这条队列任务。
            Cell barren = FindNoFarmAnchor(engine, start);
            Assert.True(engine.WorldCore.TryCreateWorkArea(barren, engine.Player, out uint farArea));
            EntityId blocked = engine.SpawnNpc(workerCell, NpcRoles.Farmer, 1);
            Assert.True(engine.WorldCore.TryBindTeammate(farArea, blocked));
            int blockedRequests = 0;
            engine.Bus.SubscribeDirected(EventIds.GatherRequest, blocked,
                (in SimEvent ev) => blockedRequests++);
            AssignTask(engine, blocked, TaskTypes.Gather);
            Assert.True(TickUntil(engine, () => engine.WorkRejectedCount(blocked) > 0),
                "区外采集目标应被丢弃");
            Assert.Equal(0, blockedRequests);

            // 工作区包含采集物:接受(真正发出采集请求),不增加拒绝计数。
            Assert.True(engine.WorldCore.TryCreateWorkArea(gatherable, engine.Player, out uint nearArea));
            EntityId worker = engine.SpawnNpc(workerCell, NpcRoles.Farmer, 2);
            Assert.True(engine.WorldCore.TryBindTeammate(nearArea, worker));
            int gatherRequests = 0;
            Cell requestedCell = default;
            engine.Bus.SubscribeDirected(EventIds.GatherRequest, worker, (in SimEvent ev) =>
            {
                requestedCell = engine.Arena.GetRef<GatherPayload>(ev.Payload).Cell;
                gatherRequests++;
            });
            AssignTask(engine, worker, TaskTypes.Gather);
            // 单一执行顺序:农夫先做自主农活(最多 4 块地),轮空后才执行队列里的采集任务。
            Assert.True(TickUntil(engine, () => gatherRequests > 0, 600), "区内目标应被接取并发出采集请求");
            // 不断言「请求格 == 玩家侧螺旋首块」:NPC 从自身格搜索,地形调整后合法请求可能落在另一块区内采集物。
            Assert.True(engine.WorldCore.IsCellInWorkAreaOf(worker, requestedCell), "采集请求格应落在工作区内");
            Assert.True(engine.Content.GatherableOfTerrain(engine.WorldCore.GetBlock(requestedCell)) != 0,
                "采集请求格应是可采集地形");
            Assert.Equal(0, engine.WorkRejectedCount(worker));
        }

        [Fact]
        public void 任务队列_农活只认工作区内的自有地块()
        {
            SimEngine engine = NewEngine();
            Cell playerCell = engine.World.Get<CompPosition>(engine.Player).Cell;
            Assert.True(TryFindGrassCell(engine, playerCell, 4, out Cell anchor));
            Assert.True(engine.WorldCore.TryCreateWorkArea(anchor, engine.Player, out uint areaId));
            EntityId farmer = engine.SpawnNpc(anchor, NpcRoles.Farmer, 0);
            Assert.True(engine.WorldCore.TryBindTeammate(areaId, farmer));

            // 先让农民在区内种出一块自有地块。
            Cell plotCell = default;
            int plotId = 0;
            for (int i = 0; i < 600 && plotId == 0; i++)
            {
                engine.Tick();
                for (int p = 0; p < engine.FarmPlots.PlotCount; p++)
                {
                    var plot = engine.FarmPlots.GetPlotAt(p);
                    if (plot.Owner != farmer) continue;
                    plotId = plot.PlotId;
                    plotCell = plot.Cell;
                    break;
                }
            }
            Assert.NotEqual(0, plotId);

            // 换绑到远处工作区后,自有地块在区外 → 农活任务被丢弃。
            // 远处区域无农活也无采集物,农夫不会先去播种/采集,队列任务才有机会执行。
            Cell barren = FindNoFarmAnchor(engine, playerCell);
            Assert.True(engine.WorldCore.TryCreateWorkArea(barren, engine.Player, out uint farArea));
            Assert.True(engine.WorldCore.TryBindTeammate(farArea, farmer));
            engine.World.Get<CompPosition>(farmer).Cell = plotCell; // 站在地块上,若门控失效会立刻接活
            int before = engine.WorkRejectedCount(farmer);
            AssignTask(engine, farmer, TaskTypes.Farm);
            // 任务在该 NPC 的分桶 tick(id % 10)才执行,不是派发后下一 tick。
            Assert.True(TickUntil(engine, () => engine.WorkRejectedCount(farmer) > before),
                "区外自有地块不应被农活任务接取");
        }

        [Fact]
        public void 工作区_NPC死亡后名额释放()
        {
            SimEngine engine = NewEngine();
            Cell anchor = engine.World.Get<CompPosition>(engine.Player).Cell;
            Assert.True(engine.WorldCore.TryCreateWorkArea(anchor, engine.Player, out uint areaId));

            var mates = new EntityId[DomainWorld.WorldCore.WorkAreaTeammateMax];
            for (int i = 0; i < mates.Length; i++)
            {
                mates[i] = engine.SpawnNpc(new Cell(anchor.X + 1 + i, anchor.Y), NpcRoles.Farmer, (byte)i);
                Assert.True(engine.WorldCore.TryBindTeammate(areaId, mates[i]));
            }
            EntityId fifth = engine.SpawnNpc(new Cell(anchor.X + 9, anchor.Y), NpcRoles.Farmer, 9);
            Assert.False(engine.WorldCore.TryBindTeammate(areaId, fifth)); // 满员

            // 击杀一名队友 → 回收后名额应释放。
            engine.Arena.Reset();
            uint h = engine.Arena.Alloc(new DamagePayload(DamageType.True, 0));
            engine.Bus.Publish(SimEvent.Directed(EventIds.DamageRequest, mates[0], default,
                Fp32.FromInt(9999), h));
            engine.Tick();
            engine.Tick();

            Assert.False(engine.World.Exists(mates[0]));
            Assert.False(engine.WorldCore.HasWorkArea(mates[0]));
            Assert.True(engine.WorldCore.TryBindTeammate(areaId, fifth), "死亡队友应释放名额");
        }

        [Fact]
        public void 工作区_读档丢弃幽灵区与悬空绑定()
        {
            string root = TempRoot();
            try
            {
                SimEngine a = NewEngine(root);
                Cell cell = a.World.Get<CompPosition>(a.Player).Cell;
                Assert.True(TryFindGrassCell(a, cell, 3, out cell));
                a.GrantItem(a.Player, a.Content.ItemIdOf("item:workarea"), 1);
                Place(a, cell);
                EntityId npc = a.SpawnNpc(new Cell(cell.X + 1, cell.Y), NpcRoles.Farmer, 0);
                Assert.True(a.BindNpcToWorkArea(npc, cell));
                Assert.True(a.SaveGame(1));

                RewriteSave(root, world =>
                {
                    var arr = (JsonArray)world["work_areas"]!;
                    var area = (JsonObject)arr[0]!;
                    area["teammates"] = new JsonArray(JsonValue.Create(999999u));
                    arr.Add(new JsonObject
                    {
                        ["id"] = 99u,
                        ["x"] = 1234,
                        ["y"] = 1234,
                        ["radius"] = 8,
                        ["owner"] = a.Player.Value,
                        ["teammates"] = new JsonArray(),
                    });
                });

                var b = SimEngine.Create(DataDir(), 20261120, root);
                Assert.True(b.LoadGame(1), b.LastLoadError + " | " + string.Join(" | ", SimLog.Recent(8)));
                Assert.Equal(1, b.WorldCore.WorkAreaCount); // 幽灵区(无锚点方块)被丢弃
                Assert.False(b.WorldCore.TryGetWorkAreaAt(new Cell(1234, 1234), out _));
                Assert.True(b.WorldCore.TryGetWorkAreaAt(cell, out DomainWorld.WorkAreaView view));
                Assert.Equal(0, view.TeammateCount); // 悬空队友被丢弃,名额释放

                for (int i = 0; i < DomainWorld.WorldCore.WorkAreaTeammateMax; i++)
                {
                    EntityId fresh = b.SpawnNpc(new Cell(cell.X + 1 + i, cell.Y), NpcRoles.Farmer, (byte)i);
                    Assert.True(b.BindNpcToWorkArea(fresh, cell), $"第 {i + 1} 个名额应可用");
                }
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        /// <summary>找一块附近没有任何采集物的格子(用作「区外无目标」对照锚点)。</summary>
        private static Cell FindBareCell(SimEngine engine, Cell from)
        {
            int radius = DomainWorld.WorldCore.WorkAreaDefaultRadius;
            for (int step = 40; step <= 400; step += 40)
            {
                var c = new Cell(from.X + step, from.Y);
                // 先加载整片区域:未加载格 GetBlock=Air,会把采集物误判成空地。
                for (int dy = -radius; dy <= radius; dy++)
                    for (int dx = -radius; dx <= radius; dx++)
                        engine.WorldCore.EnsureLoaded(new Cell(c.X + dx, c.Y + dy));
                // 锚点自身也要检查(r=0 不在 TryFindGatherable 的环扫描里):
                // 区内只要有一个可采格,HasUsableGatherableInWorkArea 就会让队列任务等待而不丢弃。
                if (engine.Content.GatherableOfTerrain(engine.WorldCore.GetBlock(c)) != 0) continue;
                if (!TryFindGatherable(engine, c, radius, out _)) return c;
            }
            return new Cell(from.X + 800, from.Y);
        }
    }
}
