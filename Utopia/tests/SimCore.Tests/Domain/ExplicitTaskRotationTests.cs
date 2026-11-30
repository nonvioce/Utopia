using System;
using System.Collections.Generic;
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
    /// B2b-1c S2:R2 农活连投与 R4 安全点验收(与 ExplicitTaskTests 同一 partial 类,
    /// 保证 <c>--filter FullyQualifiedName~ExplicitTaskTests</c> 覆盖全部用例)。
    /// </summary>
    public partial class ExplicitTaskTests
    {
        // ==================== 5. R2 农活连投(§4.2) ====================

        /// <summary>
        /// 显式布置的基础:在 anchor 附近找一块 width×height 的「未占用自然草地」矩形,
        /// 用例随后在其固定偏移上放树/开田,不再依赖搜索特定地形组合。
        /// <paramref name="accept"/> 用于附加场景约束(如浇水格必须不近水)。
        /// </summary>
        private static bool TryFindGrassLot(SimEngine engine, Cell anchor, int width, int height,
            Func<Cell, bool> accept, out Cell origin)
        {
            for (int dy = -48; dy <= 48; dy++)
            {
                for (int dx = -48; dx <= 48; dx++)
                {
                    var o = new Cell(anchor.X + dx, anchor.Y + dy);
                    if (!IsFreeGrassLot(engine, o, width, height)) continue;
                    if (!accept(o)) continue;
                    origin = o;
                    return true;
                }
            }
            origin = default;
            return false;
        }

        private static bool IsFreeGrassLot(SimEngine engine, Cell origin, int width, int height)
        {
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    var c = new Cell(origin.X + x, origin.Y + y);
                    engine.WorldCore.EnsureLoaded(c);
                    if (engine.WorldCore.NaturalBase(c) != DomainWorld.BlockIds.Grass) return false;
                    if (engine.WorldCore.GetBlock(c) != DomainWorld.BlockIds.Grass) return false;
                }
            return true;
        }

        /// <summary>
        /// 显式清掉 center 半径内的自然采集物(写 Air 覆盖),保证显式采集任务只会
        /// 选中用例自己放的那棵树;清出的 Air 格仍可通行,不影响行走路径。
        /// </summary>
        private static void ClearGatherablesAround(SimEngine engine, Cell center, int radius)
        {
            for (int dy = -radius; dy <= radius; dy++)
                for (int dx = -radius; dx <= radius; dx++)
                {
                    var c = new Cell(center.X + dx, center.Y + dy);
                    engine.WorldCore.EnsureLoaded(c);
                    if (engine.Content.GatherableOfTerrain(engine.WorldCore.GetBlock(c)) == 0) continue;
                    TestSim.Directed(engine, EventIds.BlockChangeRequest, default, default,
                        new DomainWorld.BlockChangePayload(c, DomainWorld.BlockIds.Air,
                            DomainWorld.BlockActions.Remove, default));
                }
        }

        [Fact]
        public void 派令_连续无产出后连投农活()
        {
            // 场景:唯一成熟地块距 5 格(收获距离 3 → 第一槽只能移动/预留、无生产事件),
            // 树在采集距离内保证显式槽有产出。R2 应让下一个决策点继续给 farm。
            // 显式布置:6×2 草地矩形,NPC(0,0)/树(2,1)/干燥地块(4,0)/成熟地块(5,0)。
            SimEngine engine = NewEngine();
            Cell anchor = FindBareCell(engine, engine.World.Get<CompPosition>(engine.Player).Cell);
            Assert.True(TryFindGrassLot(engine, anchor, 6, 2,
                o => !engine.WorldCore.NearWater(new Cell(o.X + 4, o.Y), 3), out Cell lot),
                "应找到 6×2 空草地且 (4,0) 不近水");
            Cell npcCell = lot;
            Cell treeCell = new Cell(lot.X + 2, lot.Y + 1);
            Cell dryCell = new Cell(lot.X + 4, lot.Y);
            Cell plotCell = new Cell(lot.X + 5, lot.Y);
            // 唯一可采目标必须是我们放的树:先清掉采集半径内所有天然采集物。
            ClearGatherablesAround(engine, npcCell, AICore.GatherSearchRadius);
            Assert.True(engine.WorldCore.TryCreateWorkArea(npcCell, engine.Player, out uint areaId));

            // 评审 #7:plots[0] 是置成熟的地块,TickFarmer 只会收获它(收后移除、湿度归 0),
            // 永远不会浇水 —— 原来的「湿度增量」信号恒不成立。额外种一块未成熟、且蒸发到
            // 湿度 < 1/4 的地块,浇水才真能进入 farm 槽,「农活产出」判定才覆盖浇水路径。
            ushort seed = engine.Content.ItemIdOf("item:wheat_seed");
            engine.DebugTeleportPlayer(dryCell);
            engine.GrantItem(engine.Player, seed, 1);
            TestSim.Directed(engine, EventIds.PlantRequest, engine.Player, engine.Player,
                new PlantPayload(dryCell, seed));
            int dryPlot = engine.FarmPlots.PlotIdAtCell(dryCell);
            Assert.NotEqual(0, dryPlot);
            Fp32 dryThreshold = Fp32.FromRatio(1, 4);
            for (int guard = 0; guard < SimClock.TicksPerDay
                && engine.FarmPlots.GetMoisture(dryPlot).Raw >= dryThreshold.Raw; guard++)
                engine.Tick();
            Assert.True(engine.FarmPlots.GetMoisture(dryPlot).Raw < dryThreshold.Raw,
                $"场景前提:干燥空地应蒸发到湿度 < 1/4,实际 {engine.FarmPlots.GetMoisture(dryPlot)}");
            Assert.False(engine.FarmPlots.IsMature(dryPlot), "场景前提:浇水地块不得成熟(否则只会被收)");

            int[] plots = PlantMatureCrops(engine, new List<Cell> { plotCell });
            Assert.True(PlaceGatherable(engine, treeCell, TreeId), "应能放下橡树");
            engine.DebugTeleportPlayer(new Cell(npcCell.X + 20, npcCell.Y));
            EntityId npc = engine.SpawnNpc(npcCell, NpcRoles.Farmer, 0);
            Assert.True(npc.IsValid);
            Assert.Equal(npcCell, engine.World.Get<CompPosition>(npc).Cell); // 布置坐标未被出生点偏移改写
            Assert.True(engine.WorldCore.TryBindTeammate(areaId, npc));

            int harvested = 0, planted = 0, watered = 0, gathered = 0;
            engine.Bus.Subscribe(EventIds.CropHarvested, (in SimEvent ev) =>
            {
                int plotId = engine.Arena.GetRef<HarvestedPayload>(ev.Payload).PlotId;
                if (Array.IndexOf(plots, plotId) >= 0) harvested++;
            });
            // 0x140 PlantRequest / 0x141 WaterRequest 是**定向**事件,Bus.Subscribe 只收广播;
            // 播种看广播事实 0x146 CropPlanted(按 actor 过滤),浇水看农活地块湿度增量。
            engine.Bus.Subscribe(EventIds.CropPlanted, (in SimEvent ev) =>
            {
                if (engine.Arena.GetRef<CropPlantedPayload>(ev.Payload).Owner == npc) planted++;
            });
            engine.Bus.Subscribe(EventIds.Gathered, (in SimEvent ev) =>
            {
                if (engine.Arena.GetRef<GatherResultPayload>(ev.Payload).Actor == npc) gathered++;
            });
            AssignExplicit(engine, npc, TaskTypes.Gather);

            int maxStreak = 0, consecutive = 0;
            bool prevFarm = false;
            // 0x141 每次补水 2/5;阈值取 1/5,避开降雨(每生长间隔 +1/50)噪声。
            Fp32 waterJump = Fp32.FromRatio(1, 5);
            ulong tick = FirstDecisionTick(engine, npc);
            for (int decision = 0; decision < 12; decision++)
            {
                AdvanceTo(engine, tick);
                int h0 = harvested, p0 = planted, g0 = gathered;
                Fp32 m0 = engine.FarmPlots.GetMoisture(dryPlot);
                engine.Tick();
                int w0 = watered;
                if (engine.FarmPlots.GetMoisture(dryPlot).Raw - m0.Raw > waterJump.Raw) watered++;
                // farm 槽:发出农活生产事件,或仍握着农活地块的预留(只移动/只预留)。
                bool farmSlot = harvested > h0 || planted > p0 || watered > w0
                    || (engine.ReservedCellOf(npc) == plotCell && gathered == g0);
                if (farmSlot && prevFarm) consecutive++;
                prevFarm = farmSlot;
                // 删 R2 的 FarmNoProgressStreak++(RunFarmSlot 里 produced=false 分支)→ 恒 0,红。
                maxStreak = Math.Max(maxStreak, engine.FarmNoProgressStreakOf(npc));
                tick += (ulong)AICore.UtilityInterval;
            }

            Assert.True(maxStreak >= 1, "第一槽只移动/预留时应记一次无产出连投");
            // 删 R2 的连投分支(continuation)→ 第二槽回到显式,consecutive=0,红。
            Assert.True(consecutive >= 1, $"应出现连续 2 个 farm 槽,实际 {consecutive}");
            Assert.Equal(1, harvested);
            // 删掉干燥地块(回到只种成熟地块)→ 浇水永不发生,本断言红。
            Assert.True(watered > 0, "场景前提:农活链路应真的浇到水(覆盖浇水产出路径)");
        }

        // ==================== 6. R4 安全点:终止不留脏状态 ====================

        [Fact]
        public void 派令_安全点不产生脏状态()
        {
            // 把队友困在 1 格石墙里:树在 3 格(>2 格操作距离),已预留、只能原地 →
            // StuckTicks=60 还没到,注入的 30 tick 无进展超时就先终止(不会采到东西)。
            SimEngine engine = NewEngine();
            Cell bare = FindBareCell(engine, engine.World.Get<CompPosition>(engine.Player).Cell);
            Assert.True(TryFindGrassCell(engine, bare, 2, out Cell npcCell), "锚点旁应有草地");
            engine.DebugTeleportPlayer(new Cell(npcCell.X + 20, npcCell.Y));
            Assert.True(engine.WorldCore.TryCreateWorkArea(npcCell, engine.Player, out uint areaId));
            EntityId npc = engine.SpawnNpc(npcCell, NpcRoles.Farmer, 0);
            Assert.True(engine.WorldCore.TryBindTeammate(areaId, npc));
            Cell npcPos = engine.World.Get<CompPosition>(npc).Cell;
            Assert.True(TryFindGrassAtDistance(engine, npcPos, 3, 3, out Cell treeCell),
                "队友 3 格应有草地");
            Assert.True(PlaceGatherable(engine, treeCell, TreeId));
            var box = new List<Cell>();
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    var c = new Cell(npcPos.X + dx, npcPos.Y + dy);
                    engine.WorldCore.EnsureLoaded(c);
                    if (DomainWorld.WorldCore.IsBlocked(engine.WorldCore.GetBlock(c))) continue;
                    TestSim.PlaceBlock(engine, c, DomainWorld.BlockIds.PlacedStone);
                    box.Add(c);
                }
            int gathered = 0;
            engine.Bus.Subscribe(EventIds.Gathered, (in SimEvent ev) =>
            {
                if (engine.Arena.GetRef<GatherResultPayload>(ev.Payload).Actor == npc) gathered++;
            });
            List<Completed> done = SubscribeCompleted(engine);
            AssignExplicit(engine, npc, TaskTypes.Gather);

            ulong start = engine.TickCount;
            ulong tick = FirstDecisionTick(engine, npc);
            while (done.Count == 0 && engine.TickCount - start < 200)
            {
                AdvanceTo(engine, tick);
                engine.Tick();
                tick += (ulong)AICore.UtilityInterval;
            }

            Assert.Single(done);
            Assert.False(done[0].Success);
            Assert.True(done[0].Reason == ExplicitDropReasons.Timeout,
                $"diag6: expected Timeout(4) actual {done[0].Reason} " +
                $"attempts={engine.ExplicitAttemptsOf(npc)} " +
                $"fail={engine.TargetFailureCount(treeCell)} cool={engine.IsTargetCoolingDown(treeCell)} " +
                $"skip={engine.IsTargetSkipped(treeCell)} " +
                $"npc={engine.World.Get<CompPosition>(npc).Cell} tree={treeCell} " +
                $"dist={GridMath.Chebyshev(engine.World.Get<CompPosition>(npc).Cell, treeCell)} " +
                $"inArea={engine.WorldCore.IsCellInWorkAreaOf(npc, treeCell)} " +
                $"ticks={engine.TickCount - start}");
            // 删 SettleExplicitTask / DropExhaustedExplicitTask 里的 ReleaseCell(id) → 预留卡住,红。
            Assert.Equal(default(Cell), engine.ReservedCellOf(npc));
            Assert.Equal(0, gathered); // 本次任务没有产物残留
            // 删 DropTask 里的 ResetFairness → 目标追踪残留,IsSafePoint 可能红。
            Assert.True(engine.IsSafePoint(npc), "终止后不应残留可被误判的中间态");

            // 同一格可被再次预留并完成:拆墙 + 换回宽松超时,重新派令后应采到东西。
            for (int i = 0; i < box.Count; i++)
                TestSim.Directed(engine, EventIds.BlockChangeRequest, default, default,
                    new DomainWorld.BlockChangePayload(box[i], 0,
                        DomainWorld.BlockActions.ClearToAir, default));
            engine.ConfigureExplicitTask(ExplicitTaskRules.Default);
            AssignExplicit(engine, npc, TaskTypes.Gather);
            tick = FirstDecisionTick(engine, npc);
            ulong restart = engine.TickCount;
            while (gathered == 0 && engine.TickCount - restart < 600)
            {
                AdvanceTo(engine, tick);
                engine.Tick();
                tick += (ulong)AICore.UtilityInterval;
            }
            Assert.True(gathered > 0, "超时终止后同一格应可被再次预留并完成采集");
        }

        // ==================== 7. R4 非安全点不抢占(§4.3) ====================

        /// <summary>树在 7–8 格(搜索半径内、需长时间移动),成熟地块 ≤2 格(可就地收)。</summary>
        private static bool TryFindBlockedPreemptScene(SimEngine engine, Cell anchor,
            out Cell npcCell, out Cell treeCell, out Cell plotCell)
        {
            npcCell = default;
            treeCell = default;
            plotCell = default;
            List<Cell> grass = GrassCells(engine, anchor, 9);
            for (int i = 0; i < grass.Count; i++)
            {
                // 关键前提:第一次显式决策必须真的接上那棵树。若搜索半径内还有天然采集物,
                // 队友会先把它采掉;下一个让位槽到来时还不存在「已预留 + 移动中」的中间态,
                // 用例就退化成「空闲时让位」,无法验证 R4。
                if (TryFindGatherable(engine, grass[i], AICore.GatherSearchRadius, out _)) continue;
                bool hasTree = false, hasPlot = false;
                Cell tree = default, plot = default;
                for (int j = 0; j < grass.Count; j++)
                {
                    if (i == j) continue;
                    int d = GridMath.Chebyshev(grass[i], grass[j]);
                    if (!hasTree && d >= 7 && d <= 8) { tree = grass[j]; hasTree = true; continue; }
                    if (!hasPlot && d <= 2) { plot = grass[j]; hasPlot = true; }
                }
                if (!hasTree || !hasPlot) continue;
                npcCell = grass[i];
                treeCell = tree;
                plotCell = plot;
                return true;
            }
            return false;
        }

        [Fact]
        public void 派令_非安全点不抢占()
        {
            // 让位周期压到 2:显式槽与让位槽交替,让位槽必然落在「已预留 + 移动中」窗口。
            // 拒绝上限压到 1:第一次非安全点抢占即终止,不依赖移动速度/距离的相位,
            // 避免场景随地块间距变化而偶发(上限 2 时可能先到达目标、安全点抢占成功)。
            var rules = new ExplicitTaskRules(yieldPeriod: 2, maxAttempts: 8,
                idleTimeoutTicks: 600, starvationThreshold: 5, safePointBlockLimit: 1);
            SimEngine engine = NewEngine(rules);
            Cell bare = FindBareCell(engine, engine.World.Get<CompPosition>(engine.Player).Cell);
            Assert.True(TryFindBlockedPreemptScene(engine, bare, out Cell npcCell,
                out Cell treeCell, out Cell plotCell), "应找到「树 7–8 格 + 地块 ≤2 格」的场景");
            Assert.True(engine.WorldCore.TryCreateWorkArea(npcCell, engine.Player, out uint areaId));
            int[] plots = PlantMatureCrops(engine, new List<Cell> { plotCell });
            Assert.True(PlaceGatherable(engine, treeCell, TreeId), "应能放下橡树");
            engine.DebugTeleportPlayer(new Cell(npcCell.X + 20, npcCell.Y));
            EntityId npc = engine.SpawnNpc(npcCell, NpcRoles.Farmer, 0);
            Assert.True(npc.IsValid);

            // 先把首次决策对齐到非让位槽:先建立「已预留 + 移动中」的中间态,再触发抢占。
            // (此时还没绑工作区,自主农夫不会碰那块作物。)
            bool aligned = false;
            for (int guard = 0; guard < rules.YieldPeriod * 2; guard++)
            {
                ulong next = FirstDecisionTick(engine, npc);
                if (!IsYieldTick(next, npc, rules.YieldPeriod)) { aligned = true; break; }
                AdvanceTo(engine, next);
                engine.Tick();
            }
            Assert.True(aligned,
                $"未能在 {rules.YieldPeriod * 2} 个决策内对齐到非让位槽(npc={npc.Value} " +
                $"tick={engine.TickCount} period={rules.YieldPeriod})");

            Assert.True(engine.WorldCore.TryBindTeammate(areaId, npc));
            int harvested = 0;
            engine.Bus.Subscribe(EventIds.CropHarvested, (in SimEvent ev) =>
            {
                int plotId = engine.Arena.GetRef<HarvestedPayload>(ev.Payload).PlotId;
                if (Array.IndexOf(plots, plotId) >= 0) harvested++;
            });
            List<Completed> done = SubscribeCompleted(engine);
            string diag = "";
            engine.Bus.Subscribe(EventIds.WorkFailed, (in SimEvent ev) =>
                diag += $"[wf t={engine.TickCount} {engine.Arena.GetRef<WorkFailedPayload>(ev.Payload).Reason}] ");
            engine.Bus.Subscribe(EventIds.Gathered, (in SimEvent ev) =>
            {
                var p = engine.Arena.GetRef<GatherResultPayload>(ev.Payload);
                diag += $"[gt t={engine.TickCount} {p.Actor.Value}@{p.Cell.X},{p.Cell.Y}] ";
            });
            AssignExplicit(engine, npc, TaskTypes.Gather);

            bool terminatedOnYieldSlot = false, terminatedUnsafe = false;
            diag += $"[rules y={rules.YieldPeriod} blk={rules.SafePointBlockLimit} " +
                $"tree={treeCell} plot={plotCell} npc={engine.World.Get<CompPosition>(npc).Cell}] ";
            ulong start = engine.TickCount;
            ulong tick = FirstDecisionTick(engine, npc);
            for (int decision = 0; decision < 12 && done.Count == 0; decision++)
            {
                AdvanceTo(engine, tick);
                bool yield = IsYieldTick(tick, npc, rules.YieldPeriod);
                bool safeBeforeTick = engine.IsSafePoint(npc);
                int h0 = harvested;
                engine.Tick();
                diag += $"[d t={tick} y={yield} safeBefore={safeBeforeTick} h{h0}->{harvested} " +
                    $"blk={engine.BlockedPreemptCountOf(npc)} " +
                    $"res={engine.ReservedCellOf(npc)} safe={engine.IsSafePoint(npc)} " +
                    $"pr={engine.AI.QueueHeadPriority(npc)} " +
                    $"att={engine.ExplicitAttemptsOf(npc)} " +
                    $"pos={engine.World.Get<CompPosition>(npc).Cell} " +
                    $"inA={engine.WorldCore.IsCellInWorkAreaOf(npc, treeCell)} " +
                    $"dist={GridMath.Chebyshev(engine.World.Get<CompPosition>(npc).Cell, treeCell)}] ";
                if (done.Count > 0)
                {
                    terminatedOnYieldSlot = yield;
                    terminatedUnsafe = !safeBeforeTick;
                }
                tick += (ulong)AICore.UtilityInterval;
            }

            Assert.True(done.Count == 1,
                $"应在非安全点抢占被拒达限后按 Timeout 终止,实到 {done.Count} 条 | {diag}");
            Assert.False(done[0].Success);
            Assert.True(done[0].Reason == ExplicitDropReasons.Timeout,
                $"应在非安全点抢占被拒达限后按 Timeout 终止,实际 {done[0].Reason} | {diag}");
            // 删 R4 的 BlockedPreemptCount++ → 恒 0、永不达限 → done 为空,上一条断言红。
            Assert.True(terminatedOnYieldSlot && terminatedUnsafe,
                $"终止必须发生在「让位槽 + 非安全点」这一次抢占被拒上 | {diag}");
            // 循环上限 12 个决策(120 tick)≪ 注入的 600 tick 无进展超时,
            // 因此 Timeout 只能来自 R4 的达限终止。
            Assert.True(engine.TickCount - start < 12 * (ulong)AICore.UtilityInterval,
                $"R4 应在决策窗口内终止,实际 {engine.TickCount - start} tick");
            // 删 IsSafePoint 判定 → 让位槽会切到 farm 收掉这块地,harvested > 0,红。
            Assert.True(harvested == 0, $"非安全点不得抢占农活,实际收 {harvested} 次 | {diag}");
        }

        // ==================== 8. 让位槽农活不得刷新显式预算(评审 #1) ====================

        [Fact]
        public void 派令_让位农活不清显式预算()
        {
            // yieldPeriod=1:每个决策都是让位槽 → 农活持续成功,显式任务一个槽都拿不到。
            // 旧实现 TickFarmer 的收成分支会 ClearExplicitAttempts(清零尝试 + 刷新
            // LastProgressTick),于是被卡的显式派令永远不超时。
            var rules = new ExplicitTaskRules(yieldPeriod: 1, maxAttempts: 32,
                idleTimeoutTicks: 30, starvationThreshold: 20, safePointBlockLimit: 20);
            FarmScene scene = NewFarmScene(plotCount: 3, treeCount: 1, rules: rules);
            SimEngine engine = scene.Engine;

            int harvested = 0;
            engine.Bus.Subscribe(EventIds.CropHarvested, (in SimEvent ev) =>
            {
                int plotId = engine.Arena.GetRef<HarvestedPayload>(ev.Payload).PlotId;
                if (Array.IndexOf(scene.Plots, plotId) >= 0) harvested++;
            });
            List<Completed> done = SubscribeCompleted(engine);
            AssignExplicit(engine, scene.Npc, TaskTypes.Gather);

            ulong start = engine.TickCount;
            ulong tick = FirstDecisionTick(engine, scene.Npc);
            while (done.Count == 0 && engine.TickCount - start < 120)
            {
                AdvanceTo(engine, tick);
                engine.Tick();
                tick += (ulong)AICore.UtilityInterval;
            }

            // 把 TickFarmer 收成分支的 `produced = true;` 改回
            // `ClearExplicitAttempts(id, explicitAction: true)` → 每次农活成功都刷新
            // LastProgressTick,本断言拿不到任何 0x198(done 为空)→ 红。
            Assert.Single(done);
            Assert.False(done[0].Success);
            Assert.Equal(ExplicitDropReasons.Timeout, done[0].Reason);
            Assert.True(harvested >= 3,
                $"场景前提:让位槽农活应持续成功(旧实现正是在这里刷新预算),实际收 {harvested} 次");
            Assert.False(engine.AI.HasTask(scene.Npc, TaskTypes.Gather),
                "预算耗尽后显式队列不得滞留");
        }

        // ==================== 9. 缺工具原因码独立(评审 #4) ====================

        [Fact]
        public void 派令_缺工具按独立原因终止()
        {
            // 矿石要求镐;工作区没有投放点、队友也没有镐 → TryAcquireToolForGather 必失败。
            // 旧实现把工具门控映射成 Occupied,0x198 会误报「被占」(2)。
            var rules = new ExplicitTaskRules(yieldPeriod: 5, maxAttempts: 3,
                idleTimeoutTicks: 600, starvationThreshold: 5, safePointBlockLimit: 5);
            SimEngine engine = NewEngine(rules);
            Cell bare = FindBareCell(engine, engine.World.Get<CompPosition>(engine.Player).Cell);
            Assert.True(engine.WorldCore.TryCreateWorkArea(bare, engine.Player, out uint areaId));

            // 找一个半径内没有天然采集物的落脚格,保证唯一目标是我们放的矿石。
            Cell npcCell = default;
            List<Cell> grass = GrassCells(engine, bare, 6);
            for (int i = 0; i < grass.Count; i++)
            {
                if (TryFindGatherable(engine, grass[i], AICore.GatherSearchRadius, out _)) continue;
                npcCell = grass[i];
                break;
            }
            Assert.NotEqual(default, npcCell);
            engine.DebugTeleportPlayer(new Cell(npcCell.X + 20, npcCell.Y));
            EntityId npc = engine.SpawnNpc(npcCell, NpcRoles.Farmer, 0);
            Assert.True(engine.WorldCore.TryBindTeammate(areaId, npc));

            Cell ore = default;
            for (int dx = -2; dx <= 2 && ore == default; dx++)
                for (int dy = -2; dy <= 2 && ore == default; dy++)
                {
                    var c = new Cell(npcCell.X + dx, npcCell.Y + dy);
                    if (c == npcCell) continue;
                    engine.WorldCore.EnsureLoaded(c);
                    if (engine.WorldCore.GetBlock(c) != DomainWorld.BlockIds.Grass) continue;
                    if (!engine.WorldCore.IsCellInWorkAreaOf(npc, c)) continue;
                    if (PlaceGatherable(engine, c, "gatherable:ore_vein")) ore = c;
                }
            Assert.NotEqual(default, ore);

            List<Completed> done = SubscribeCompleted(engine);
            AssignExplicit(engine, npc, TaskTypes.Gather);

            ulong start = engine.TickCount;
            ulong tick = FirstDecisionTick(engine, npc);
            while (done.Count == 0 && engine.TickCount - start < 300)
            {
                AdvanceTo(engine, tick);
                engine.Tick();
                tick += (ulong)AICore.UtilityInterval;
            }

            Assert.Single(done);
            Assert.False(done[0].Success);
            Assert.True(done[0].Reason == ExplicitDropReasons.NoTool,
                $"缺工具应以 NoTool(5) 终止,不能混成 TargetOccupied(2);" +
                $"实际 {done[0].Reason},ore={ore} npc={npc.Value}");
        }
    }
}
