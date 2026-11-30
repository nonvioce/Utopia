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
    /// B2b-1c 显式派令(priority &gt; 0)验收:优先级抢占、1/5 决策轮转让位、
    /// 尝试/时长双预算终止并清队列、无显式任务时与 B2b-1 基线顺序一致。
    /// </summary>
    public partial class ExplicitTaskTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        /// <summary>
        /// 测试专用小参数(B2b-1c S2 注入接缝):让位周期保持 5(用例 2 的相位前提),
        /// 其余压到最小,避免每条用例推进 600+ tick。生产默认值不在这里。
        /// </summary>
        private static readonly ExplicitTaskRules FastRules = new ExplicitTaskRules(
            yieldPeriod: 5, maxAttempts: 3, idleTimeoutTicks: 30,
            starvationThreshold: 3, safePointBlockLimit: 3);

        private static SimEngine NewEngine(ExplicitTaskRules? rules = null)
        {
            SimEngine engine = SimEngine.Create(DataDir(), 20261120);
            engine.ConfigureExplicitTask(rules ?? FastRules);
            engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
            return engine;
        }

        // ==================== 场景常量 ====================

        /// <summary>多段收获的树(ToolTier=0,徒手可采;4 段),撑住多次决策不被采空。</summary>
        private const string TreeId = "gatherable:oak_big";

        /// <summary>记录一次 0x198 TaskCompleted。</summary>
        private readonly struct Completed
        {
            public readonly ushort TaskType;
            public readonly bool Success;
            public readonly byte Reason;
            public readonly EntityId Worker;

            public Completed(ushort taskType, bool success, byte reason, EntityId worker)
            {
                TaskType = taskType;
                Success = success;
                Reason = reason;
                Worker = worker;
            }
        }

        // ==================== 地图/场景辅助 ====================

        private static bool TryFindGrassCell(SimEngine engine, Cell center, int radius, out Cell found)
        {
            for (int r = 0; r <= radius; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        var c = new Cell(center.X + dx, center.Y + dy);
                        engine.WorldCore.EnsureLoaded(c); // 未加载区块的 GetBlock 是 Air,会漏判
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
                        engine.WorldCore.EnsureLoaded(c); // 未加载区块的 GetBlock 是 Air,会漏判
                        if (engine.Content.GatherableOfTerrain(engine.WorldCore.GetBlock(c)) == 0) continue;
                        found = c;
                        return true;
                    }
            found = default;
            return false;
        }

        /// <summary>
        /// 找一块工作区半径内没有采集物、且附近有草地的锚点。
        /// 口径必须覆盖 <see cref="DomainWorld.WorkCore.WorkAreaDefaultRadius"/> 的工作区:
        /// 3a/3b 的「区内无可取目标/目标不在搜索半径」前提靠它成立。
        /// </summary>
        private static Cell FindBareCell(SimEngine engine, Cell from)
        {
            int radius = DomainWorld.WorldCore.WorkAreaDefaultRadius;
            for (int step = 40; step <= 2000; step += 40)
            {
                foreach (Cell c in new[]
                {
                    new Cell(from.X + step, from.Y), new Cell(from.X - step, from.Y),
                    new Cell(from.X, from.Y + step), new Cell(from.X, from.Y - step),
                })
                {
                    engine.WorldCore.EnsureLoaded(c);
                    if (!TryFindGatherable(engine, c, radius, out _)
                        && TryFindGrassCell(engine, c, 2, out _)) return c;
                }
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

        private static void PlaceStone(SimEngine engine, Cell cell)
        {
            engine.WorldCore.EnsureLoaded(cell);
            if (DomainWorld.WorldCore.IsBlocked(engine.WorldCore.GetBlock(cell))) return;
            TestSim.PlaceBlock(engine, cell, DomainWorld.BlockIds.PlacedStone);
        }

        /// <summary>用石砖围住 center 的 Chebyshev 半径 1..radius(已阻挡格跳过)。</summary>
        private static void EncloseWithStone(SimEngine engine, Cell center, int radius)
        {
            for (int dy = -radius; dy <= radius; dy++)
                for (int dx = -radius; dx <= radius; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == 0) continue;
                    PlaceStone(engine, new Cell(center.X + dx, center.Y + dy));
                }
        }

        /// <summary>收集 center 半径内、当前为草地的格(固定 dx/dy 扫描序,确定性)。</summary>
        private static List<Cell> GrassCells(SimEngine engine, Cell center, int radius)
        {
            var list = new List<Cell>();
            for (int dy = -radius; dy <= radius; dy++)
                for (int dx = -radius; dx <= radius; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == 0) continue;
                    var c = new Cell(center.X + dx, center.Y + dy);
                    engine.WorldCore.EnsureLoaded(c);
                    if (engine.WorldCore.NaturalBase(c) != DomainWorld.BlockIds.Grass) continue;
                    if (engine.WorldCore.GetBlock(c) != DomainWorld.BlockIds.Grass) continue;
                    list.Add(c);
                }
            return list;
        }

        /// <summary>
        /// 找到一个「自己周围 2 格内有 ≥ plotCount+treeCount 块草地」的草地格:
        /// 前 plotCount 块种成熟作物、后 treeCount 块放树。
        /// 作物在收获距离 3 内、树在采集距离 2 内 → 每次决策都能当场推进。
        /// </summary>
        private static bool TryFindFarmScene(SimEngine engine, Cell anchor,
            int plotCount, int treeCount,
            out Cell npcCell, out List<Cell> plotCells, out List<Cell> treeCells)
        {
            int need = plotCount + treeCount;
            npcCell = default;
            plotCells = new List<Cell>(plotCount);
            treeCells = new List<Cell>(treeCount);
            List<Cell> grass = GrassCells(engine, anchor, 6);
            for (int i = 0; i < grass.Count; i++)
            {
                var spots = new List<Cell>();
                for (int j = 0; j < grass.Count; j++)
                {
                    if (i == j) continue;
                    if (GridMath.Chebyshev(grass[i], grass[j]) > 2) continue;
                    spots.Add(grass[j]);
                    if (spots.Count == need) break;
                }
                if (spots.Count < need) continue;
                npcCell = grass[i];
                plotCells.AddRange(spots.GetRange(0, plotCount));
                treeCells.AddRange(spots.GetRange(plotCount, treeCount));
                return true;
            }
            return false;
        }

        /// <summary>玩家名下播 3 块并一次性催熟(所有地块同批)。</summary>
        private static int[] PlantMatureCrops(SimEngine engine, List<Cell> cells)
        {
            ushort seed = engine.Content.ItemIdOf("item:wheat_seed");
            var plots = new int[cells.Count];
            for (int i = 0; i < cells.Count; i++)
            {
                engine.DebugTeleportPlayer(cells[i]);
                engine.GrantItem(engine.Player, seed, 1);
                TestSim.Directed(engine, EventIds.PlantRequest, engine.Player, engine.Player,
                    new PlantPayload(cells[i], seed));
                plots[i] = engine.FarmPlots.PlotIdAtCell(cells[i]);
                Assert.NotEqual(0, plots[i]);
            }
            // 直接置成熟,避免每条用例空跑 60000 tick(与 DebugFarmAdvance 同一调试口径)。
            for (int i = 0; i < plots.Length; i++)
            {
                engine.DebugMaturePlot(plots[i]);
                Assert.True(engine.FarmPlots.IsMature(plots[i]), "场景前提:作物应成熟");
            }
            return plots;
        }

        private sealed class FarmScene
        {
            public SimEngine Engine = null!;
            public EntityId Npc;
            public int[] Plots = Array.Empty<int>();
            public List<Cell> Trees = new();
        }

        /// <summary>工作区 + 3 块成熟作物 + 2 棵橡树 + 已绑定农夫。</summary>
        private static FarmScene NewFarmScene(int plotCount = 3, int treeCount = 2,
            ExplicitTaskRules? rules = null)
        {
            SimEngine engine = NewEngine(rules);
            Cell bare = FindBareCell(engine, engine.World.Get<CompPosition>(engine.Player).Cell);
            Assert.True(TryFindFarmScene(engine, bare, plotCount, treeCount, out Cell npcCell,
                out List<Cell> plotCells, out List<Cell> treeCells), "应能找到草地场景");
            Assert.True(engine.WorldCore.TryCreateWorkArea(npcCell, engine.Player, out uint areaId));

            int[] plots = PlantMatureCrops(engine, plotCells.GetRange(0, plotCount));
            var trees = new List<Cell>();
            for (int i = 0; i < treeCount; i++)
            {
                Assert.True(PlaceGatherable(engine, treeCells[i], TreeId), "应能放下橡树");
                trees.Add(treeCells[i]);
            }

            // 玩家走远但留在模拟半径内;作物仍归玩家(队友来收)。
            engine.DebugTeleportPlayer(new Cell(npcCell.X + 20, npcCell.Y));
            EntityId npc = engine.SpawnNpc(npcCell, NpcRoles.Farmer, 0);
            Assert.True(npc.IsValid);
            engine.WorldCore.TryBindTeammate(areaId, npc);
            return new FarmScene { Engine = engine, Npc = npc, Plots = plots, Trees = trees };
        }

        // ==================== 决策相位辅助 ====================

        /// <summary>该实体下一个 AI 决策 tick(tick % 10 == id % 10)。</summary>
        private static ulong FirstDecisionTick(SimEngine engine, EntityId id)
        {
            ulong t = engine.TickCount;
            ulong want = (ulong)(id.Value % 10);
            return t + (want + 10 - t % 10) % 10;
        }

        /// <summary>R1 让位相位:<c>(tick / UtilityInterval + id) % YieldPeriod == 0</c>。</summary>
        private static bool IsYieldTick(ulong tick, EntityId id, int period)
            => (tick / (ulong)AICore.UtilityInterval + id.Value) % (ulong)period == 0;

        private static void AdvanceTo(SimEngine engine, ulong tick)
        {
            while (engine.TickCount < tick) engine.Tick();
        }

        private static int CountMature(SimEngine engine, int[] plots)
        {
            int n = 0;
            for (int i = 0; i < plots.Length; i++)
                if (engine.FarmPlots.IsMature(plots[i])) n++;
            return n;
        }

        private static void AssignExplicit(SimEngine engine, EntityId npc, ushort taskType)
        {
            TestSim.Directed(engine, EventIds.TaskAssignRequest, npc, engine.Player,
                new TaskAssignPayload(taskType, default, engine.Player,
                    AICore.ExplicitTaskPriority));
            Assert.Equal(AICore.ExplicitTaskPriority, engine.AI.QueueHeadPriority(npc));
        }

        private static List<Completed> SubscribeCompleted(SimEngine engine)
        {
            var list = new List<Completed>();
            engine.Bus.Subscribe(EventIds.TaskCompleted, (in SimEvent ev) =>
            {
                var p = engine.Arena.GetRef<TaskResultPayload>(ev.Payload);
                list.Add(new Completed(p.TaskType, p.Success, p.Reason, p.Worker));
            });
            return list;
        }

        // ==================== 1. 显式任务优先于农活 ====================

        [Fact]
        public void 派令_显式任务优先于农活()
        {
            FarmScene scene = NewFarmScene();
            SimEngine engine = scene.Engine;
            AssignExplicit(engine, scene.Npc, TaskTypes.Gather);

            int gathered = 0;
            // 只统计本场景队友的产出:开局刷在 (1,0) 附近的怪物也会采集,全局计数会串味。
            engine.Bus.Subscribe(EventIds.Gathered, (in SimEvent ev) =>
            {
                if (engine.Arena.GetRef<GatherResultPayload>(ev.Payload).Actor == scene.Npc) gathered++;
            });

            ulong tick = FirstDecisionTick(engine, scene.Npc);
            int nonYield = 0, yieldSeen = 0;
            for (int decision = 0; decision < 20 && (nonYield == 0 || yieldSeen == 0); decision++)
            {
                AdvanceTo(engine, tick);
                bool yield = IsYieldTick(tick, scene.Npc, engine.ExplicitRules.YieldPeriod);
                int matureBefore = CountMature(engine, scene.Plots);
                int gatheredBefore = gathered;
                engine.Tick();

                if (yield && matureBefore > 0)
                {
                    // 让位 tick:农活先走 → 成熟作物当场被收(不是派令推进)。
                    Assert.Equal(matureBefore - 1, CountMature(engine, scene.Plots));
                    Assert.Equal(gatheredBefore, gathered);
                    yieldSeen++;
                }
                else if (!yield)
                {
                    // 非让位 tick:派令先走 → 采集结算 +1,成熟作物一块不少。
                    Assert.Equal(matureBefore, CountMature(engine, scene.Plots));
                    Assert.True(gathered > gatheredBefore,
                        $"tick {tick} 非让位却未推进显式采集(reserved={engine.ReservedCellOf(scene.Npc)})");
                    nonYield++;
                }
                tick += (ulong)AICore.UtilityInterval;
            }

            Assert.True(nonYield > 0, "应观察到非让位 tick 上显式任务推进");
            Assert.True(yieldSeen > 0, "应观察到让位 tick 上农活推进");
        }

        // ==================== 2. 每五次决策让位一次 ====================

        [Fact]
        public void 派令_每五tick让位给农活()
        {
            FarmScene scene = NewFarmScene(plotCount: 3, treeCount: 3);
            SimEngine engine = scene.Engine;
            AssignExplicit(engine, scene.Npc, TaskTypes.Gather);

            int gathered = 0, harvested = 0;
            engine.Bus.Subscribe(EventIds.Gathered, (in SimEvent ev) =>
            {
                if (engine.Arena.GetRef<GatherResultPayload>(ev.Payload).Actor == scene.Npc) gathered++;
            });
            engine.Bus.Subscribe(EventIds.CropHarvested, (in SimEvent ev) =>
            {
                int plotId = engine.Arena.GetRef<HarvestedPayload>(ev.Payload).PlotId;
                if (Array.IndexOf(scene.Plots, plotId) >= 0) harvested++;
            });

            // 连续 10 个决策机会(AICore 每实体每 UtilityInterval=10 tick 决策一次)。
            ulong tick = FirstDecisionTick(engine, scene.Npc);
            int yieldTicks = 0;
            string diag = "";
            for (int decision = 0; decision < 10; decision++)
            {
                AdvanceTo(engine, tick);
                bool yield = IsYieldTick(tick, scene.Npc, engine.ExplicitRules.YieldPeriod);
                if (yield) yieldTicks++;
                int g0 = gathered, h0 = harvested;
                engine.Tick();
                diag += $"[d{decision} t={tick} y={yield} g{g0}->{gathered} h{h0}->{harvested} " +
                    $"prio={engine.AI.QueueHeadPriority(scene.Npc)} " +
                    $"res={engine.ReservedCellOf(scene.Npc)} safe={engine.IsSafePoint(scene.Npc)}] ";
                // 一个决策槽只能推进一侧:不得「一次两件」把守恒等式刷过去。
                Assert.False(gathered > g0 && harvested > h0,
                    $"决策槽 {decision} 同时产出了 gathered 与 harvested | {diag}");
                tick += (ulong)AICore.UtilityInterval;
            }

            // 1/5 轮转:10 次决策恰有 2 次让位。
            Assert.Equal(2, yieldTicks);
            // 守恒式比单侧精确值更强:每个决策槽恰好消耗 1 次生产(采集或收获)。
            Assert.True(gathered + harvested == 10,
                $"每个决策槽应恰好 1 次生产:gathered={gathered} harvested={harvested} " +
                $"npc={scene.Npc.Value} | {diag}");
            Assert.True(harvested >= 2, $"让位槽应至少收获 2 次,实际 {harvested} | {diag}");
            Assert.True(gathered >= 6, $"非让位槽应至少采集 6 次,实际 {gathered} | {diag}");
            Assert.True(harvested > 0, "农活至少推进 1 次(不被派令饿死)");
            Assert.True(gathered > 0, "派令至少推进 1 次(不被农活反向饿死)");
        }

        // ==================== 3. 尝试/时长双预算终止 ====================

        [Fact]
        public void 派令_预算耗尽终止并清队列()
        {
            // 3a. 区内无可取目标 → 立即以 NoTarget 终止。
            {
                SimEngine engine = NewEngine();
                Cell bare = FindBareCell(engine, engine.World.Get<CompPosition>(engine.Player).Cell);
                // FindBareCell 可能落在玩家模拟半径外;TickNpc 对离场 NPC 整段跳过,
                // 场景必须把玩家留在附近,否则 NPC 根本不会决策(与 NewFarmScene 同一口径)。
                engine.DebugTeleportPlayer(new Cell(bare.X + 20, bare.Y));
                Assert.True(engine.WorldCore.TryCreateWorkArea(bare, engine.Player, out uint areaId));
                EntityId npc = engine.SpawnNpc(bare, NpcRoles.Farmer, 0);
                Assert.True(engine.WorldCore.TryBindTeammate(areaId, npc));
                List<Completed> done = SubscribeCompleted(engine);
                AssignExplicit(engine, npc, TaskTypes.Gather);

                ulong first = FirstDecisionTick(engine, npc);
                AdvanceTo(engine, first);
                engine.Tick();
                Cell npcPos = engine.World.Get<CompPosition>(npc).Cell;
                Assert.True(done.Count > 0,
                    $"diag3a: tick={engine.TickCount} first={first} decisions? " +
                    $"id={npc.Value} bucket={npc.Value % 10} " +
                    $"sim={engine.WorldCore.IsCellSimulated(npcPos)} pos={npcPos} player={engine.World.Get<CompPosition>(engine.Player).Cell} " +
                    $"prio={engine.AI.QueueHeadPriority(npc)} hasTask={engine.AI.HasTask(npc, TaskTypes.Gather)} " +
                    $"sched={engine.AI.ScheduleState(npc)}");
                Assert.Single(done);
                Assert.False(done[0].Success);
                Assert.Equal(ExplicitDropReasons.NoTarget, done[0].Reason);
                Assert.False(engine.AI.HasTask(npc, TaskTypes.Gather), "终止后队列应清空");
            }

            // 3b. 工作区内有目标、但不在感知半径:属「搜索半径内无候选」(§3.2 无目标),
            // 不是「被占」。首次决策即 NoTarget 终止,不再拖 8 次。
            {
                SimEngine engine = NewEngine();
                Cell bare = FindBareCell(engine, engine.World.Get<CompPosition>(engine.Player).Cell);
                engine.DebugTeleportPlayer(new Cell(bare.X + 20, bare.Y)); // 同上:留在模拟半径内
                Assert.True(engine.WorldCore.TryCreateWorkArea(bare, engine.Player, out uint areaId));
                List<Cell> grass = GrassCells(engine, bare, 8);
                Assert.True(TryPickFarPair(grass, out Cell npcCell, out Cell treeCell),
                    "区内应能找到相距 >8 的两块草地");
                Assert.True(PlaceGatherable(engine, treeCell, TreeId));
                EntityId npc = engine.SpawnNpc(npcCell, NpcRoles.Farmer, 0);

                // 相位确定性:让位槽会先跑农活(本场景农民能就地播种/浇水),显式判定被推迟。
                // 绑定/派令前把「下一次决策」对到非让位槽(未绑定的农民不会动),之后
                // TickExplicitTask 首次被调用就直接走显式分支。
                ulong first = FirstDecisionTick(engine, npc);
                for (int guard = 0; guard < engine.ExplicitRules.YieldPeriod
                    && IsYieldTick(first, npc, engine.ExplicitRules.YieldPeriod); guard++)
                {
                    AdvanceTo(engine, first);
                    engine.Tick();
                    first = FirstDecisionTick(engine, npc);
                }
                Assert.False(IsYieldTick(first, npc, engine.ExplicitRules.YieldPeriod));

                Assert.True(engine.WorldCore.TryBindTeammate(areaId, npc));
                // 场景前提(旧断言没有、新断言必须有):目标真实存在且在**工作区内**,
                // 只是超出采集感知半径。否则本场景会退化成 3a(区内根本没有目标)。
                Assert.True(engine.WorldCore.IsCellInWorkAreaOf(npc, treeCell),
                    "目标必须在工作区内,才能证明 NoTarget 来自搜索半径判定");
                Assert.True(GridMath.Chebyshev(engine.World.Get<CompPosition>(npc).Cell, treeCell)
                    > AICore.GatherSearchRadius, "目标必须在采集搜索半径之外");
                List<Completed> done = SubscribeCompleted(engine);
                AssignExplicit(engine, npc, TaskTypes.Gather);

                AdvanceTo(engine, first);
                engine.Tick(); // 无目标不可通过重试改变 → 首次显式决策 tick 内终止
                Assert.Single(done);
                Assert.Equal(ExplicitDropReasons.NoTarget, done[0].Reason);
                Assert.False(done[0].Success);
                Assert.False(engine.AI.HasTask(npc, TaskTypes.Gather), "终止后队列应清空");
            }

            // 3c. 目标被石墙围死 → 走不到(Unreachable)终止,不再原地无限等待。
            // 无进展超时放宽到 600:让「走不到」判定(StuckTicks=60)先于超时成立。
            {
                SimEngine engine = NewEngine(new ExplicitTaskRules(
                    yieldPeriod: 5, maxAttempts: 3, idleTimeoutTicks: 600,
                    starvationThreshold: 3, safePointBlockLimit: 20));
                Cell bare = FindBareCell(engine, engine.World.Get<CompPosition>(engine.Player).Cell);
                engine.DebugTeleportPlayer(new Cell(bare.X + 20, bare.Y)); // 同上:留在模拟半径内
                Assert.True(engine.WorldCore.TryCreateWorkArea(bare, engine.Player, out uint areaId));
                Assert.True(PlaceGatherable(engine, bare, TreeId));
                EncloseWithStone(engine, bare, 2);
                Assert.True(TryFindGrassAtDistance(engine, bare, 3, 6, out Cell npcCell),
                    "围墙外应有草地落脚");
                EntityId npc = engine.SpawnNpc(npcCell, NpcRoles.Farmer, 0);
                Assert.True(engine.WorldCore.TryBindTeammate(areaId, npc));
                List<Completed> done = SubscribeCompleted(engine);
                AssignExplicit(engine, npc, TaskTypes.Gather);

                ulong start = engine.TickCount;
                ulong tick = FirstDecisionTick(engine, npc);
                string diag = "";
                while (done.Count == 0 && engine.TickCount - start < 700)
                {
                    AdvanceTo(engine, tick);
                    engine.Tick();
                    diag += $"[d t={tick} pr={engine.AI.QueueHeadPriority(npc)} " +
                        $"att={engine.ExplicitAttemptsOf(npc)} fail={engine.TargetFailureCount(bare)} " +
                        $"cool={engine.IsTargetCoolingDown(bare)} skip={engine.IsTargetSkipped(bare)} " +
                        $"res={engine.ReservedCellOf(npc)} npc={engine.World.Get<CompPosition>(npc).Cell}] ";
                    tick += (ulong)AICore.UtilityInterval;
                }
                Assert.Single(done);
                Assert.False(done[0].Success);
                Assert.True(done[0].Reason == ExplicitDropReasons.Unreachable,
                    $"diag3c: expected Unreachable(3) actual {done[0].Reason} | {diag} " +
                    $"attempts={engine.ExplicitAttemptsOf(npc)} " +
                    $"fail={engine.TargetFailureCount(bare)} cool={engine.IsTargetCoolingDown(bare)} " +
                    $"skip={engine.IsTargetSkipped(bare)} pr={engine.AI.QueueHeadPriority(npc)} " +
                    $"has={engine.AI.HasTask(npc, TaskTypes.Gather)} " +
                    $"npc={engine.World.Get<CompPosition>(npc).Cell} tree={bare} " +
                    $"dist={GridMath.Chebyshev(engine.World.Get<CompPosition>(npc).Cell, bare)} " +
                    $"inArea={engine.WorldCore.IsCellInWorkAreaOf(npc, bare)} " +
                    $"ticks={engine.TickCount - start}");
                Assert.True(engine.TickCount - start <= 600, "应在 600 tick 预算内终止");
                // 语义:显式派令已丢弃(上面 Single + Unreachable 已证明 0x198 发出);
                // 同一 tick 的 TickNpc 继续走自主分支——农户已绑定工作区且区内仍有可采目标,
                // 农活空闲后 EnsureGatherTask 会补一条**优先级 0** 的自主采集任务。
                // 注意 TickFarmer 成功时(播种/浇水)本 tick 不会走到 EnsureGatherTask,
                // 所以这里推进若干决策槽,等农活空闲再断言「自主任务确实重建了」,
                // 否则 `QueueHeadPriority == 0` 无法区分「空队列」与「优先级 0 队首」。
                Assert.Equal(0, engine.AI.QueueHeadPriority(npc));
                ulong autoTick = FirstDecisionTick(engine, npc);
                for (int i = 0; i < 40 && !engine.AI.HasTask(npc, TaskTypes.Gather); i++)
                {
                    AdvanceTo(engine, autoTick);
                    engine.Tick();
                    autoTick += (ulong)AICore.UtilityInterval;
                }
                Assert.True(engine.AI.HasTask(npc, TaskTypes.Gather),
                    "显式任务丢弃后,自主侧应重建一条优先级 0 的采集任务");
                Assert.Equal(0, engine.AI.QueueHeadPriority(npc));
            }

            // 3d. 显式农活目标始终走不到(尝试数不增长)→ 600 tick 时长预算以 Timeout 终止。
            {
                SimEngine engine = NewEngine();
                Cell bare = FindBareCell(engine, engine.World.Get<CompPosition>(engine.Player).Cell);
                Assert.True(TryFindGrassCell(engine, bare, 3, out Cell plotCell), "应有草地种作物");
                int[] plots = PlantMatureCrops(engine, new List<Cell> { plotCell });
                Assert.True(engine.WorldCore.TryCreateWorkArea(plotCell, engine.Player, out uint areaId));
                EncloseWithStone(engine, plotCell, 3);
                Assert.True(TryFindGrassAtDistance(engine, plotCell, 4, 7, out Cell npcCell),
                    "围墙外应有草地落脚");
                engine.DebugTeleportPlayer(new Cell(npcCell.X + 20, npcCell.Y));
                EntityId npc = engine.SpawnNpc(npcCell, NpcRoles.Farmer, 0);
                Assert.True(engine.WorldCore.TryBindTeammate(areaId, npc));
                List<Completed> done = SubscribeCompleted(engine);
                AssignExplicit(engine, npc, TaskTypes.Farm);

                ulong start = engine.TickCount;
                ulong tick = FirstDecisionTick(engine, npc);
                while (done.Count == 0 && engine.TickCount - start < 900)
                {
                    AdvanceTo(engine, tick);
                    engine.Tick();
                    tick += (ulong)AICore.UtilityInterval;
                }
                Assert.Single(done);
                Assert.False(done[0].Success);
                Assert.Equal(ExplicitDropReasons.Timeout, done[0].Reason);
                Assert.True(engine.FarmPlots.IsMature(plots[0]), "场景前提:作物未被收走(走不到)");
                Assert.False(engine.AI.HasTask(npc, TaskTypes.Farm));
            }
        }

        /// <summary>草地上找一对 Chebyshev 距离 &gt; 8 的格(一个站人、一个放目标)。</summary>
        private static bool TryPickFarPair(List<Cell> cells, out Cell near, out Cell far)
        {
            for (int i = 0; i < cells.Count; i++)
                for (int j = cells.Count - 1; j > i; j--)
                    if (GridMath.Chebyshev(cells[i], cells[j]) > 8)
                    {
                        near = cells[i];
                        far = cells[j];
                        return true;
                    }
            near = default;
            far = default;
            return false;
        }

        /// <summary>在 center 的 Chebyshev 环 [minR, maxR] 上找一块草地。</summary>
        private static bool TryFindGrassAtDistance(SimEngine engine, Cell center, int minR, int maxR,
            out Cell found)
        {
            for (int r = minR; r <= maxR; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        var c = new Cell(center.X + dx, center.Y + dy);
                        engine.WorldCore.EnsureLoaded(c);
                        if (engine.WorldCore.NaturalBase(c) != DomainWorld.BlockIds.Grass) continue;
                        if (engine.WorldCore.GetBlock(c) != DomainWorld.BlockIds.Grass) continue;
                        found = c;
                        return true;
                    }
            found = default;
            return false;
        }

        // ==================== 4. 无显式任务时与基线一致 ====================

        [Fact]
        public void 派令_无显式任务时行为与基线一致()
        {
            FarmScene scene = NewFarmScene();
            SimEngine engine = scene.Engine;

            // B2b-1 基线:农民队列里只有玩家(队长)口径的自动采集任务(priority 0)。
            TestSim.Directed(engine, EventIds.TaskAssignRequest, scene.Npc, engine.Player,
                new TaskAssignPayload(TaskTypes.Gather, default, engine.Player));
            Assert.Equal(0, engine.AI.QueueHeadPriority(scene.Npc));

            int gathered = 0, harvested = 0;
            ulong firstHarvestTick = ulong.MaxValue;
            engine.Bus.Subscribe(EventIds.Gathered, (in SimEvent ev) =>
            {
                if (engine.Arena.GetRef<GatherResultPayload>(ev.Payload).Actor == scene.Npc) gathered++;
            });
            engine.Bus.Subscribe(EventIds.CropHarvested, (in SimEvent ev) =>
            {
                int plotId = engine.Arena.GetRef<HarvestedPayload>(ev.Payload).PlotId;
                if (Array.IndexOf(scene.Plots, plotId) < 0) return;
                // SimEngine.Tick() 在域 tick 全部结束后才 _tick++(SimEngine.Part2.cs),
                // 事件同步派发时 TickCount 仍是当前 tick,不需要 -1。
                if (harvested == 0) firstHarvestTick = engine.TickCount;
                harvested++;
            });

            // 对照断言(改动前的固定顺序):首个决策 tick 先农活——成熟作物当场收掉,
            // 且同一 tick 之前没有任何采集结算。若显式调度泄漏到 priority 0(非让位 tick 先采集),
            // 首个决策 tick 会变为「采集 +0 收获」,本断言即红。
            ulong firstDecision = FirstDecisionTick(engine, scene.Npc);
            AdvanceTo(engine, firstDecision);
            Assert.Equal(0, gathered);
            engine.Tick();
            Assert.Equal(1, harvested);
            Assert.Equal(0, gathered);
            Assert.Equal(firstDecision, firstHarvestTick);

            // 收割后可继续走自动采集任务;采集仍然只能发生在农活之后。
            // 农夫自带 18 份种子,收完 3 块成熟地后还会补种/浇水直到 MaxNpcFarmPlots,
            // 因此农活会持续一段决策槽;窗口放宽到 30 个决策,确保农活空闲后采集能拿到槽位。
            ulong tick = firstDecision + (ulong)AICore.UtilityInterval;
            string diag = "";
            for (int decision = 0; decision < 30; decision++)
            {
                AdvanceTo(engine, tick);
                int g0 = gathered, h0 = harvested;
                engine.Tick();
                Cell t0 = scene.Trees[0], t1 = scene.Trees[1];
                diag += $"[d{decision} t={tick} g{g0}->{gathered} h{h0}->{harvested} " +
                    $"hasTask={engine.AI.HasTask(scene.Npc, TaskTypes.Gather)} " +
                    $"prio={engine.AI.QueueHeadPriority(scene.Npc)} " +
                    $"reserved={engine.ReservedCellOf(scene.Npc)} " +
                    $"mature={CountMature(engine, scene.Plots)} plots={engine.FarmPlots.PlotCount} " +
                    $"pos={engine.World.Get<CompPosition>(scene.Npc).Cell} " +
                    $"t0={t0}/cd={engine.IsTargetCoolingDown(t0)}/fc={engine.TargetFailureCount(t0)}/blk={engine.WorldCore.GetBlock(t0)} " +
                    $"t1={t1}/cd={engine.IsTargetCoolingDown(t1)}/fc={engine.TargetFailureCount(t1)}/blk={engine.WorldCore.GetBlock(t1)}] ";
                tick += (ulong)AICore.UtilityInterval;
            }
            Assert.True(gathered > 0,
                $"无显式任务时自动采集任务仍应照常执行 | trees={scene.Trees[0]},{scene.Trees[1]} " +
                $"npcStart={engine.World.Get<CompPosition>(scene.Npc).Cell} | {diag}");
            Assert.Equal(0, engine.AI.QueueHeadPriority(scene.Npc));
        }

        // ==================== 5. 小队占用时预算仍能终止(S1 §2.3) ====================

        [Fact]
        public void 派令_小队占用时预算仍能终止并清队列()
        {
            SimEngine engine = NewEngine();
            Cell bare = FindBareCell(engine, engine.World.Get<CompPosition>(engine.Player).Cell);
            engine.DebugTeleportPlayer(new Cell(bare.X + 20, bare.Y)); // 留在模拟半径内
            Assert.True(engine.WorldCore.TryCreateWorkArea(bare, engine.Player, out uint areaId));
            EntityId npc = engine.SpawnNpc(bare, NpcRoles.Farmer, 0);
            Assert.True(engine.WorldCore.TryBindTeammate(areaId, npc));

            // 玩家用「停留」令占住队友:TickSquad 会在决策入口早退。旧实现的预算判定
            // 放在 TickExplicitTask 内,被占用的队友永远轮不到 → 派令队列永久滞留。
            TestSim.Directed(engine, EventIds.SquadOrderRequest, npc, engine.Player,
                new SquadOrderPayload(1, default));
            Assert.Equal(1, engine.AI.SquadOrder(npc));

            // 订阅放在小队令之后:SquadOrderRequest 自身会同步广播一条 Guard 完成事件。
            List<Completed> done = SubscribeCompleted(engine);
            AssignExplicit(engine, npc, TaskTypes.Gather);

            ulong start = engine.TickCount;
            ulong tick = FirstDecisionTick(engine, npc);
            while (done.Count == 0 && engine.TickCount - start < 900)
            {
                AdvanceTo(engine, tick);
                engine.Tick();
                tick += (ulong)AICore.UtilityInterval;
            }

            Assert.Single(done);
            Assert.False(done[0].Success);
            Assert.Equal(ExplicitDropReasons.Timeout, done[0].Reason);
            Assert.False(engine.AI.HasTask(npc, TaskTypes.Gather), "预算耗尽后队列不得滞留");
            Assert.Equal(1, engine.AI.SquadOrder(npc)); // 小队指令仍在:终止来自入口预算判定
            Assert.True(engine.TickCount - start
                <= (ulong)engine.ExplicitRules.IdleTimeoutTicks + (ulong)AICore.UtilityInterval,
                $"应在预算窗口内终止,实际 {engine.TickCount - start} tick");
        }
    }
}
