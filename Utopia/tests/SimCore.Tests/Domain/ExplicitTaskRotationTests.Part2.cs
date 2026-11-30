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
    /// B2b-1c S3b:评审 9 条里的人证用例(R3 累计口径 / 连投安全点 / 抢占计数重置 /
    /// 非法规则回落 / 农活无目标原因码)。与 ExplicitTaskTests 同一 partial 类。
    /// </summary>
    public partial class ExplicitTaskTests
    {
        // ==================== 10. R4:安全点无农活也清抢占计数 ====================

        /// <summary>
        /// 在石头圈(半径 4)外的环带 5..8 里找一对「NPC + 目标」格(相距 5..7),
        /// 保证圈内铺满石头后仍够得着。
        /// </summary>
        private static bool TryPickAnnulusPair(SimEngine engine, Cell anchor,
            out Cell npcCell, out Cell treeCell)
        {
            npcCell = default;
            treeCell = default;
            var ring = new List<Cell>();
            foreach (Cell c in GrassCells(engine, anchor, 8))
                if (GridMath.Chebyshev(anchor, c) > 4) ring.Add(c);
            for (int i = 0; i < ring.Count; i++)
            {
                // 唯一可采目标必须是我们放的那棵树。
                if (TryFindGatherable(engine, ring[i], AICore.GatherSearchRadius, out _)) continue;
                for (int j = 0; j < ring.Count; j++)
                {
                    if (i == j) continue;
                    int d = GridMath.Chebyshev(ring[i], ring[j]);
                    if (d < 6 || d > 7) continue;
                    npcCell = ring[i];
                    treeCell = ring[j];
                    return true;
                }
            }
            return false;
        }

        [Fact]
        public void 派令_安全点无农活也清抢占计数()
        {
            // 石头工作区:半径 4 内铺满石头 → FindFarmCell(只找 1..4)找不到空地,
            // 农民「有工作区但无农活可做」。旧实现只在 TickFarmer 成功后才清计数,
            // 这里计数会永远停在 1。
            var rules = new ExplicitTaskRules(yieldPeriod: 2, maxAttempts: 32,
                idleTimeoutTicks: 600, starvationThreshold: 20, safePointBlockLimit: 20);
            SimEngine engine = NewEngine(rules);
            Cell bare = FindBareCell(engine, engine.World.Get<CompPosition>(engine.Player).Cell);
            // 找一个锚点:石头圈(半径 4)外的环带里存在相距 5..7 的 NPC/目标格。
            Cell anchor = default, npcCell = default, treeCell = default;
            bool found = false;
            foreach (Cell a in GrassCells(engine, bare, 12))
            {
                if (!TryPickAnnulusPair(engine, a, out npcCell, out treeCell)) continue;
                anchor = a;
                found = true;
                break;
            }
            Assert.True(found, "应能找到「圈外环带含 NPC/目标对」的锚点");
            engine.WorldCore.EnsureLoaded(anchor);
            Assert.True(engine.WorldCore.TryCreateWorkArea(anchor, engine.Player, out uint areaId));
            EncloseWithStone(engine, anchor, 4);
            Assert.True(PlaceGatherable(engine, treeCell, TreeId), "应能放下橡树");
            engine.DebugTeleportPlayer(new Cell(npcCell.X + 20, npcCell.Y));
            EntityId npc = engine.SpawnNpc(npcCell, NpcRoles.Farmer, 0);
            Assert.True(engine.WorldCore.TryBindTeammate(areaId, npc));
            AssignExplicit(engine, npc, TaskTypes.Gather);

            bool sawBlocked = false, sawReset = false;
            ulong tick = FirstDecisionTick(engine, npc);
            for (int decision = 0; decision < 40 && !sawReset; decision++)
            {
                AdvanceTo(engine, tick);
                bool safeBefore = engine.IsSafePoint(npc);
                int blkBefore = engine.BlockedPreemptCountOf(npc);
                engine.Tick();
                int blkAfter = engine.BlockedPreemptCountOf(npc);
                if (blkAfter > blkBefore) sawBlocked = true;
                if (sawBlocked && safeBefore && blkBefore > 0
                    && engine.AI.HasTask(npc, TaskTypes.Gather))
                    sawReset = blkAfter == 0;
                tick += (ulong)AICore.UtilityInterval;
            }

            Assert.True(sawBlocked, "应先出现一次非安全点抢占被拒");
            // 删掉 TickExplicitTask 顶部「safePoint && BlockedPreemptCount != 0 → 清零」那段
            // (回到只在 TickFarmer 成功后清)→ 石头工作区里 TickFarmer 恒 false,计数停在 1,红。
            Assert.True(sawReset, "安全点即使无农活可做也应清零 BlockedPreemptCount");
        }

        // ==================== 11. R2:连投不绕过安全点 ====================

        /// <summary>地块 7~8 格(第一槽只移动)、树 6~7 格且与地块同向(移动中仍够得着)。</summary>
        private static bool TryFindContinuationScene(SimEngine engine, Cell anchor,
            out Cell npcCell, out Cell plotCell, out Cell treeCell)
        {
            npcCell = default;
            plotCell = default;
            treeCell = default;
            List<Cell> grass = GrassCells(engine, anchor, 12);
            for (int i = 0; i < grass.Count; i++)
            {
                // 唯一可采目标必须是我们放的那棵树。
                if (TryFindGatherable(engine, grass[i], AICore.GatherSearchRadius, out _)) continue;
                for (int j = 0; j < grass.Count; j++)
                {
                    if (i == j) continue;
                    int dp = GridMath.Chebyshev(grass[i], grass[j]);
                    if (dp < 7 || dp > 8) continue;
                    for (int k = 0; k < grass.Count; k++)
                    {
                        if (k == i || k == j) continue;
                        int dt = GridMath.Chebyshev(grass[i], grass[k]);
                        if (dt < 6 || dt > 7) continue;
                        if (GridMath.Chebyshev(grass[j], grass[k]) > 3) continue;
                        npcCell = grass[i];
                        plotCell = grass[j];
                        treeCell = grass[k];
                        return true;
                    }
                }
            }
            return false;
        }

        [Fact]
        public void 派令_连投不绕过安全点()
        {
            // 第一槽 farm 只走向远处地块(无产出)→ FarmNoProgressStreak=1;
            // 后续连投落在「显式动作在途」的非安全点,必须被拒并计 BlockedPreemptCount。
            var rules = new ExplicitTaskRules(yieldPeriod: 2, maxAttempts: 32,
                idleTimeoutTicks: 600, starvationThreshold: 20, safePointBlockLimit: 20);
            SimEngine engine = NewEngine(rules);
            Cell bare = FindBareCell(engine, engine.World.Get<CompPosition>(engine.Player).Cell);
            Assert.True(TryFindContinuationScene(engine, bare, out Cell npcCell, out Cell plotCell,
                out Cell treeCell), "应找到「地块 7~8 格 + 树 6~7 格同向」的场景");
            Assert.True(engine.WorldCore.TryCreateWorkArea(npcCell, engine.Player, out uint areaId));
            int[] plots = PlantMatureCrops(engine, new List<Cell> { plotCell });
            Assert.True(PlaceGatherable(engine, treeCell, TreeId), "应能放下橡树");
            engine.DebugTeleportPlayer(new Cell(npcCell.X + 20, npcCell.Y));
            EntityId npc = engine.SpawnNpc(npcCell, NpcRoles.Farmer, 0);
            Assert.True(engine.WorldCore.TryBindTeammate(areaId, npc));

            // 对齐到让位槽:第一槽必须是 farm,才会产生「无产出连投」。
            ulong first = FirstDecisionTick(engine, npc);
            for (int guard = 0; guard < rules.YieldPeriod * 2
                && !IsYieldTick(first, npc, rules.YieldPeriod); guard++)
            {
                AdvanceTo(engine, first);
                engine.Tick();
                first = FirstDecisionTick(engine, npc);
            }
            Assert.True(IsYieldTick(first, npc, rules.YieldPeriod), "应能对齐到让位槽");

            int harvested = 0;
            engine.Bus.Subscribe(EventIds.CropHarvested, (in SimEvent ev) =>
            {
                int plotId = engine.Arena.GetRef<HarvestedPayload>(ev.Payload).PlotId;
                if (Array.IndexOf(plots, plotId) >= 0) harvested++;
            });
            AssignExplicit(engine, npc, TaskTypes.Gather);

            bool sawBlocked = false, sawFarmAfterSafe = false, sawUnsafe = false;
            ulong tick = FirstDecisionTick(engine, npc);
            for (int decision = 0; decision < 60; decision++)
            {
                AdvanceTo(engine, tick);
                int streak = engine.FarmNoProgressStreakOf(npc);
                bool safeBefore = engine.IsSafePoint(npc);
                int blkBefore = engine.BlockedPreemptCountOf(npc);
                bool hadTask = engine.AI.QueueHeadPriority(npc) > 0;
                bool continuation = streak > 0 && streak < AICore.FarmContinuationLimit;
                engine.Tick();
                int blkAfter = engine.BlockedPreemptCountOf(npc);
                int streakAfter = engine.FarmNoProgressStreakOf(npc);
                bool stillExplicit = engine.AI.QueueHeadPriority(npc) > 0;
                // farm 槽会把 streak 从 1 推到 2(无产出)或清零(有产出);被拒的连投保持 1。
                bool farmRan = streakAfter != streak;
                if (hadTask && stillExplicit && continuation && !safeBefore)
                {
                    sawUnsafe = true;
                    // 删掉 `if (wantFarm && !safePoint)`(改回只拦 R1)→ 连投直接 RunFarmSlot,
                    // farmRan 为真、blk 不涨,两条断言都红。
                    Assert.False(farmRan, $"连投不得在非安全点抢占 farm(t={tick} {streak}->{streakAfter})");
                    Assert.True(blkAfter > blkBefore, $"非安全点连投应计一次抢占被拒(t={tick})");
                    sawBlocked = true;
                }
                if (sawUnsafe && hadTask && stillExplicit && continuation && safeBefore && farmRan)
                    sawFarmAfterSafe = true;
                tick += (ulong)AICore.UtilityInterval;
            }

            Assert.True(sawBlocked, "应观察到非安全点上的连投被拒");
            Assert.True(sawFarmAfterSafe, "非安全点解除后应恢复连投(同一 farm 动作链)");
        }

        // ==================== 12. R3:默认阈值下真实触发 ====================

        [Fact]
        public void 派令_R3补偿在默认阈值下真实触发()
        {
            // 默认阈值 5:让位周期 5,每 5 个决策被 farm 拿走 1 槽;显式任务是 Guard
            // (无敌人时不做任何生产 = 永远没有「进展」),债务只能靠 R3 补偿清零。
            // 旧「连续」口径下 farm 最多连拿 2 槽,阈值 5 永远到不了(死规则)。
            FarmScene scene = NewFarmScene(plotCount: 5, treeCount: 0, rules: ExplicitTaskRules.Default);
            SimEngine engine = scene.Engine;
            int threshold = AICore.DefaultStarvationThreshold;
            Assert.Equal(5, threshold);

            TestSim.Directed(engine, EventIds.TaskAssignRequest, scene.Npc, engine.Player,
                new TaskAssignPayload(TaskTypes.Guard, default, engine.Player, AICore.ExplicitTaskPriority));
            Assert.Equal(AICore.ExplicitTaskPriority, engine.AI.QueueHeadPriority(scene.Npc));

            int harvested = 0;
            engine.Bus.Subscribe(EventIds.CropHarvested, (in SimEvent ev) =>
            {
                int plotId = engine.Arena.GetRef<HarvestedPayload>(ev.Payload).PlotId;
                if (Array.IndexOf(scene.Plots, plotId) >= 0) harvested++;
            });

            int farmSlots = 0;
            bool sawThreshold = false, sawReset = false;
            ulong tick = FirstDecisionTick(engine, scene.Npc);
            for (int decision = 0; decision < 40; decision++)
            {
                AdvanceTo(engine, tick);
                int skipBefore = engine.ExplicitSkippedStreakOf(scene.Npc);
                int h0 = harvested;
                engine.Tick();
                int skipAfter = engine.ExplicitSkippedStreakOf(scene.Npc);
                if (harvested > h0) farmSlots++;
                if (skipBefore >= threshold) sawThreshold = true;
                if (skipBefore >= threshold && skipAfter == 0
                    && engine.AI.HasTask(scene.Npc, TaskTypes.Guard))
                {
                    sawReset = true;
                    break;
                }
                tick += (ulong)AICore.UtilityInterval;
            }

            Assert.True(sawThreshold,
                $"默认阈值 {threshold} 应能被跨显式槽累计到(旧「连续」口径最多 2,到不了)");
            // 删掉 R3 的 `f.ExplicitSkippedStreak = 0;`(或 explicitDebt 判定)→ Guard 无进展,
            // 债务只涨不清,永不归零,本断言红。
            Assert.True(sawReset, "R3 应在累计到默认阈值 5 后强制一次显式槽并清零债务");
            Assert.True(farmSlots <= threshold + 1,
                $"补偿应发生在约 {threshold} 个 farm 槽内,实际 {farmSlots}");
        }

        // ==================== 13. 非法规则入参回落默认 ====================

        [Fact]
        public void 派令_非法规则入参回落默认不崩()
        {
            // default(ExplicitTaskRules):YieldPeriod=0,旧实现会在 `% YieldPeriod` 处除零打崩 tick。
            FarmScene scene = NewFarmScene();
            SimEngine engine = scene.Engine;
            engine.ConfigureExplicitTask(default(ExplicitTaskRules));
            Assert.Equal(AICore.DefaultYieldPeriod, engine.ExplicitRules.YieldPeriod);
            Assert.Equal(AICore.DefaultMaxExplicitAttempts, engine.ExplicitRules.MaxAttempts);
            Assert.Equal(AICore.DefaultExplicitTaskBudgetTicks, engine.ExplicitRules.IdleTimeoutTicks);
            Assert.Equal(AICore.DefaultStarvationThreshold, engine.ExplicitRules.StarvationThreshold);
            Assert.Equal(AICore.DefaultSafePointBlockLimit, engine.ExplicitRules.SafePointBlockLimit);

            AssignExplicit(engine, scene.Npc, TaskTypes.Gather);
            ulong tick = FirstDecisionTick(engine, scene.Npc);
            AdvanceTo(engine, tick);
            engine.Tick(); // 不抛 DivideByZeroException = 通过
            Assert.Equal(AICore.ExplicitTaskPriority, engine.AI.QueueHeadPriority(scene.Npc));
        }

        // ==================== 14. 农活无目标原因码 ====================

        [Fact]
        public void 派令_农活区内无地块按NoTarget终止()
        {
            // 工作区里一块地都没有:TickFarmTask 的 plotId==0 分支必须带 NoTarget(1),
            // 不能是 Success=false + Reason=0 的自相矛盾载荷。
            SimEngine engine = NewEngine();
            Cell bare = FindBareCell(engine, engine.World.Get<CompPosition>(engine.Player).Cell);
            engine.DebugTeleportPlayer(new Cell(bare.X + 20, bare.Y));
            Assert.True(engine.WorldCore.TryCreateWorkArea(bare, engine.Player, out uint areaId));
            EntityId npc = engine.SpawnNpc(bare, NpcRoles.Farmer, 0);
            Assert.True(engine.WorldCore.TryBindTeammate(areaId, npc));

            List<Completed> done = SubscribeCompleted(engine);
            AssignExplicit(engine, npc, TaskTypes.Farm);
            ulong tick = FirstDecisionTick(engine, npc);
            for (int decision = 0; decision < 6 && done.Count == 0; decision++)
            {
                AdvanceTo(engine, tick);
                engine.Tick();
                tick += (ulong)AICore.UtilityInterval;
            }

            Assert.Single(done);
            Assert.False(done[0].Success);
            // 删掉 TickFarmTask 里 `DropTask(..., ExplicitDropReasons.NoTarget)` 的原因参数
            // → reason 回到 0,本断言红。
            Assert.Equal(ExplicitDropReasons.NoTarget, done[0].Reason);
        }
    }
}
