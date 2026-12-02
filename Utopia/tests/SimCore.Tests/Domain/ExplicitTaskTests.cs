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

        // ==================== 固定地形布置(B10-2) ====================
        // 显式派令用例不再扫描世界找地形:统一在远离出生点的固定坐标铺草地,
        // 场景前提(距离/地块数/不近水/区内无目标)全部由固定偏移直接构造。

        /// <summary>布置基准点:远离出生点 (0,0)、出生保护区块与初始刷怪。</summary>
        private static readonly Cell SceneOrigin = new Cell(104, 104);

        /// <summary>
        /// 铺一块 40×40 草地(基准点四周各留 ≥4 格):工作区半径 8 与近水判定 3
        /// 都不会探到矩形外的自然地形,场景不再依赖世界生成结果。
        /// </summary>
        private static Cell PrepareFlatGrass(SimEngine engine)
        {
            engine.DebugFillTerrain(new Cell(SceneOrigin.X - 4, SceneOrigin.Y - 4), 40, 40,
                DomainWorld.BlockIds.Grass);
            return SceneOrigin;
        }

        /// <summary>3 块成熟作物的固定偏移(距 NPC ≤2 格,在收获距离 3 内)。</summary>
        private static readonly (int Dx, int Dy)[] FarmPlotOffsets =
        {
            (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1),
        };

        /// <summary>树的固定偏移(距 NPC ≤2 格,在采集距离 2 内)。</summary>
        private static readonly (int Dx, int Dy)[] FarmTreeOffsets =
        {
            (2, 2), (2, 1), (1, 2), (2, -1), (-2, 2),
        };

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
            // 固定布置:草地 40×40 + 作物/树按固定偏移放在 NPC 2 格内,
            // 「每次决策都能当场推进」的前提由坐标保证,不再扫描世界找草地。
            SimEngine engine = NewEngine(rules);
            Cell npcCell = PrepareFlatGrass(engine);
            ClearGatherablesAround(engine, npcCell, AICore.GatherSearchRadius);
            Assert.True(engine.WorldCore.TryCreateWorkArea(npcCell, engine.Player, out uint areaId));

            Assert.True(plotCount <= FarmPlotOffsets.Length && treeCount <= FarmTreeOffsets.Length,
                "固定偏移表容量不足");
            var plotCells = new List<Cell>(plotCount);
            for (int i = 0; i < plotCount; i++)
                plotCells.Add(new Cell(npcCell.X + FarmPlotOffsets[i].Dx,
                    npcCell.Y + FarmPlotOffsets[i].Dy));
            int[] plots = PlantMatureCrops(engine, plotCells);
            var trees = new List<Cell>();
            for (int i = 0; i < treeCount; i++)
            {
                var treeCell = new Cell(npcCell.X + FarmTreeOffsets[i].Dx,
                    npcCell.Y + FarmTreeOffsets[i].Dy);
                Assert.True(PlaceGatherable(engine, treeCell, TreeId), "应能放下橡树");
                trees.Add(treeCell);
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
            for (int decision = 0; decision < 10; decision++)
            {
                AdvanceTo(engine, tick);
                bool yield = IsYieldTick(tick, scene.Npc, engine.ExplicitRules.YieldPeriod);
                if (yield) yieldTicks++;
                int g0 = gathered, h0 = harvested;
                engine.Tick();
                // 一个决策槽只能推进一侧:不得「一次两件」把守恒等式刷过去。
                Assert.False(gathered > g0 && harvested > h0,
                    $"决策槽 {decision} 不应同时产出 gathered 与 harvested");
                tick += (ulong)AICore.UtilityInterval;
            }

            // 1/5 轮转:10 次决策恰有 2 次让位。
            Assert.Equal(2, yieldTicks);
            // 守恒式比单侧精确值更强:每个决策槽恰好消耗 1 次生产(采集或收获)。
            Assert.True(gathered + harvested == 10,
                $"每个决策槽应恰好 1 次生产:gathered={gathered} harvested={harvested}");
            Assert.True(harvested >= 2, $"让位槽应至少收获 2 次,实际 {harvested}");
            Assert.True(gathered >= 6, $"非让位槽应至少采集 6 次,实际 {gathered}");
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
                Cell bare = PrepareFlatGrass(engine);
                // 场景前提由固定坐标保证:工作区半径 8 全落在 40×40 草地内,
                // 清掉自然采集物后区内没有任何可取目标。
                ClearGatherablesAround(engine, bare, DomainWorld.WorldCore.WorkAreaDefaultRadius);
                // 玩家留在 NPC 附近,否则 TickNpc 对离场 NPC 整段跳过(与 NewFarmScene 同一口径)。
                engine.DebugTeleportPlayer(new Cell(bare.X + 20, bare.Y));
                Assert.True(engine.WorldCore.TryCreateWorkArea(bare, engine.Player, out uint areaId));
                EntityId npc = engine.SpawnNpc(bare, NpcRoles.Farmer, 0);
                Assert.True(engine.WorldCore.TryBindTeammate(areaId, npc));
                List<Completed> done = SubscribeCompleted(engine);
                AssignExplicit(engine, npc, TaskTypes.Gather);

                ulong first = FirstDecisionTick(engine, npc);
                AdvanceTo(engine, first);
                engine.Tick();
                Assert.True(done.Count > 0,
                    "工作区内无可取目标时,首个决策 tick 应以 NoTarget 终止并广播 0x198");
                Assert.Single(done);
                Assert.False(done[0].Success);
                Assert.Equal(ExplicitDropReasons.NoTarget, done[0].Reason);
                Assert.False(engine.AI.HasTask(npc, TaskTypes.Gather), "终止后队列应清空");
            }

            // 3b. 工作区内有目标、但不在感知半径:属「搜索半径内无候选」(§3.2 无目标),
            // 不是「被占」。首次决策即 NoTarget 终止,不再拖 8 次。
            {
                SimEngine engine = NewEngine();
                Cell bare = PrepareFlatGrass(engine);
                // 固定坐标保证:两块草地都距工作区锚点 ≤8(在区内),彼此相距 12(> 搜索半径 8)。
                Cell npcCell = new Cell(bare.X - 4, bare.Y);
                Cell treeCell = new Cell(bare.X + 8, bare.Y);
                ClearGatherablesAround(engine, npcCell, AICore.GatherSearchRadius);
                // 场景前提:落脚格/目标格必须在 40×40 强制草地内、自然基底与当前方块都是草地。
                Assert.Equal(DomainWorld.BlockIds.Grass, engine.WorldCore.NaturalBase(npcCell));
                Assert.Equal(DomainWorld.BlockIds.Grass, engine.WorldCore.GetBlock(npcCell));
                Assert.Equal(DomainWorld.BlockIds.Grass, engine.WorldCore.NaturalBase(treeCell));
                Assert.Equal(DomainWorld.BlockIds.Grass, engine.WorldCore.GetBlock(treeCell));
                engine.DebugTeleportPlayer(new Cell(bare.X + 20, bare.Y)); // 留在模拟半径内
                Assert.True(engine.WorldCore.TryCreateWorkArea(bare, engine.Player, out uint areaId));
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
                Cell bare = PrepareFlatGrass(engine);
                ClearGatherablesAround(engine, bare, AICore.GatherSearchRadius);
                engine.DebugTeleportPlayer(new Cell(bare.X + 20, bare.Y)); // 留在模拟半径内
                Assert.True(engine.WorldCore.TryCreateWorkArea(bare, engine.Player, out uint areaId));
                Assert.True(PlaceGatherable(engine, bare, TreeId));
                EncloseWithStone(engine, bare, 2);
                // 场景前提:落脚点是 40×40 强制草地(自然基底与当前方块都是草地)。
                Cell npcCell = new Cell(bare.X + 4, bare.Y);
                Assert.Equal(DomainWorld.BlockIds.Grass, engine.WorldCore.NaturalBase(npcCell));
                Assert.Equal(DomainWorld.BlockIds.Grass, engine.WorldCore.GetBlock(npcCell));
                EntityId npc = engine.SpawnNpc(npcCell, NpcRoles.Farmer, 0);
                // 场景前提:从实体表取 NPC 真实坐标,确认它在围墙(半径 2)之外。
                Assert.True(GridMath.Chebyshev(engine.World.Get<CompPosition>(npc).Cell, bare) > 2,
                    "NPC 真实位置应在围墙(半径 2)之外");
                Assert.True(engine.WorldCore.TryBindTeammate(areaId, npc));
                List<Completed> done = SubscribeCompleted(engine);
                AssignExplicit(engine, npc, TaskTypes.Gather);

                ulong start = engine.TickCount;
                ulong tick = FirstDecisionTick(engine, npc);
                while (done.Count == 0 && engine.TickCount - start < 700)
                {
                    AdvanceTo(engine, tick);
                    engine.Tick();
                    tick += (ulong)AICore.UtilityInterval;
                }
                Assert.Single(done);
                Assert.False(done[0].Success);
                Assert.True(done[0].Reason == ExplicitDropReasons.Unreachable,
                    $"走不到的目标应以 Unreachable(3) 终止,实际 reason={done[0].Reason}");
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
                Cell plotCell = PrepareFlatGrass(engine);
                // 场景前提:种植格是 40×40 强制草地(自然基底与当前方块都是草地)。
                Assert.Equal(DomainWorld.BlockIds.Grass, engine.WorldCore.NaturalBase(plotCell));
                Assert.Equal(DomainWorld.BlockIds.Grass, engine.WorldCore.GetBlock(plotCell));
                ClearGatherablesAround(engine, plotCell, AICore.GatherSearchRadius);
                int[] plots = PlantMatureCrops(engine, new List<Cell> { plotCell });
                Assert.True(engine.WorldCore.TryCreateWorkArea(plotCell, engine.Player, out uint areaId));
                EncloseWithStone(engine, plotCell, 3);
                // 场景前提:落脚点是 40×40 强制草地(自然基底与当前方块都是草地)。
                Cell npcCell = new Cell(plotCell.X + 5, plotCell.Y);
                Assert.Equal(DomainWorld.BlockIds.Grass, engine.WorldCore.NaturalBase(npcCell));
                Assert.Equal(DomainWorld.BlockIds.Grass, engine.WorldCore.GetBlock(npcCell));
                engine.DebugTeleportPlayer(new Cell(npcCell.X + 20, npcCell.Y));
                EntityId npc = engine.SpawnNpc(npcCell, NpcRoles.Farmer, 0);
                // 场景前提:从实体表取 NPC 真实坐标,确认它在围墙(半径 3)之外。
                Assert.True(GridMath.Chebyshev(engine.World.Get<CompPosition>(npc).Cell, plotCell) > 3,
                    "NPC 真实位置应在围墙(半径 3)之外");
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
            for (int decision = 0; decision < 30; decision++)
            {
                AdvanceTo(engine, tick);
                engine.Tick();
                tick += (ulong)AICore.UtilityInterval;
            }
            Assert.True(gathered > 0, "无显式任务时自动采集任务仍应照常执行");
            Assert.Equal(0, engine.AI.QueueHeadPriority(scene.Npc));
        }

        // ==================== 5. 小队占用时预算仍能终止(S1 §2.3) ====================

        [Fact]
        public void 派令_小队占用时预算仍能终止并清队列()
        {
            SimEngine engine = NewEngine();
            Cell bare = PrepareFlatGrass(engine);
            ClearGatherablesAround(engine, bare, DomainWorld.WorldCore.WorkAreaDefaultRadius);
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
