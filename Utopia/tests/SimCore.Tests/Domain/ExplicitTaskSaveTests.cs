using System;
using System.Collections.Generic;
using System.IO;
using SimCore.Components;
using SimCore.Domain.AICore;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using Xunit;
using DomainWorld = SimCore.Domain.WorldCore;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// B2b-1c S3:显式派令的存档往返(§6)。预算/防饿死计数全部瞬态,读档必须清零;
    /// 任务队列本身由 EntityCore 存档,队首与优先级保留。
    /// </summary>
    public partial class ExplicitTaskTests
    {
        private static SimEngine NewEngineWithSave(in ExplicitTaskRules rules, string saveRoot)
        {
            SimEngine engine = SimEngine.Create(DataDir(), 20261120, saveRoot);
            engine.ConfigureExplicitTask(rules);
            engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
            return engine;
        }

        /// <summary>推进决策槽直到该队友的显式尝试数达到 target(返回是否达到)。</summary>
        private static bool AdvanceUntilAttempts(SimEngine engine, EntityId npc, int target,
            int maxDecisions)
        {
            ulong tick = FirstDecisionTick(engine, npc);
            for (int i = 0; i < maxDecisions && engine.ExplicitAttemptsOf(npc) < target; i++)
            {
                AdvanceTo(engine, tick);
                engine.Tick();
                tick += (ulong)AICore.UtilityInterval;
            }
            return engine.ExplicitAttemptsOf(npc) >= target;
        }

        [Fact]
        public void 读档_显式任务队首保留且预算清零()
        {
            string root = Path.Combine(Path.GetTempPath(),
                "utopia_b2b1c_save_" + Guid.NewGuid().ToString("N"));
            try
            {
                // 上限 8、无进展超时放宽:让「7 次失败后存档」不被时间预算抢先终止。
                var rules = new ExplicitTaskRules(
                    yieldPeriod: 5, maxAttempts: 8, idleTimeoutTicks: 3600,
                    starvationThreshold: 3, safePointBlockLimit: 20);
                SimEngine engine = NewEngineWithSave(rules, root);

                // 场景同 3c:唯一目标被石墙围死 → 每次显式决策记一次 Unreachable。
                // 固定布置:草地 40×40,tree 在 bare、石墙半径 2、工作区锚点距 bare 5 格、
                // NPC 距 bare 4 格;前提由固定坐标保证,不再扫描世界找地形。
                Cell bare = PrepareFlatGrass(engine);
                Cell anchor = new Cell(bare.X + 5, bare.Y);
                // 工作区必须用真实方块落地:读档会丢弃「锚点方块已不在」的幽灵区,
                // 直接 TryCreateWorkArea 的测试区在读档后消失,队友随之失去生产门控。
                // 场景前提:工作区锚点是 40×40 强制草地(自然基底与当前方块都是草地)。
                Assert.Equal(DomainWorld.BlockIds.Grass, engine.WorldCore.NaturalBase(anchor));
                Assert.Equal(DomainWorld.BlockIds.Grass, engine.WorldCore.GetBlock(anchor));
                engine.DebugTeleportPlayer(anchor);
                engine.GrantItem(engine.Player, engine.Content.ItemIdOf("item:workarea"), 1);
                engine.EnqueueCommand(new SimCommand(CommandIds.PlaceBlock, engine.Player,
                    anchor.X, anchor.Y, DomainWorld.BlockIds.WorkArea));
                engine.Tick();
                Assert.True(engine.WorldCore.TryGetWorkAreaAt(anchor,
                    out DomainWorld.WorkAreaView area), "工作区方块应创建区域");
                Cell npcCell = new Cell(bare.X + 4, bare.Y + 4);
                ClearGatherablesAround(engine, npcCell, AICore.GatherSearchRadius);
                Assert.True(PlaceGatherable(engine, bare, TreeId));
                EncloseWithStone(engine, bare, 2);
                engine.DebugTeleportPlayer(new Cell(bare.X + 20, bare.Y));
                EntityId npc = engine.SpawnNpc(npcCell, NpcRoles.Farmer, 0);
                // 场景前提:从实体表取 NPC 真实坐标,确认它在围墙(半径 2)之外。
                Assert.True(GridMath.Chebyshev(engine.World.Get<CompPosition>(npc).Cell, bare) > 2,
                    "NPC 真实位置应在围墙(半径 2)之外");
                Assert.True(engine.WorldCore.TryBindTeammate(area.Id, npc));

                // 让农民有「就地可做」的农活:脚下 2 格内放几块成熟作物。否则只移动的
                // 农活槽会留下农场路径,R4 安全点约束下农民会沿旧路径走远、把目标甩出
                // 搜索半径(本用例关心的是预算累计,不该被离场干扰)。
                var nearPlots = new List<Cell>();
                for (int i = 0; i < 4; i++)
                {
                    var c = new Cell(npcCell.X + FarmPlotOffsets[i].Dx,
                        npcCell.Y + FarmPlotOffsets[i].Dy);
                    if (!engine.WorldCore.IsCellInWorkAreaOf(npc, c)) continue;
                    if (engine.FarmPlots.PlotIdAtCell(c) != 0) continue;
                    nearPlots.Add(c);
                }
                Assert.True(nearPlots.Count >= 2, $"脚下应能放下至少 2 块成熟作物,实际 {nearPlots.Count}");
                PlantMatureCrops(engine, nearPlots);
                engine.DebugTeleportPlayer(new Cell(bare.X + 20, bare.Y));

                List<Completed> done = SubscribeCompleted(engine);
                AssignExplicit(engine, npc, TaskTypes.Gather);

                // 7 次失败 = 未达上限,派令仍在途;此时存档。
                Assert.True(AdvanceUntilAttempts(engine, npc, 7, 400),
                    $"应累计到 7 次失败,实际 {engine.ExplicitAttemptsOf(npc)} 次");
                Assert.Empty(done);
                Assert.Equal(AICore.ExplicitTaskPriority, engine.AI.QueueHeadPriority(npc));
                Assert.True(engine.SaveGame(1));

                // 读档:任务队列保留队首,瞬态预算/防饿死计数清零。
                SimEngine loaded = NewEngineWithSave(rules, root);
                Assert.True(loaded.LoadGame(1), loaded.LastLoadError);
                // 调试地形层不进存档(见 DebugFillTerrain 契约):读档后在新引擎上重铺同一块草地。
                loaded.DebugFillTerrain(new Cell(SceneOrigin.X - 4, SceneOrigin.Y - 4), 40, 40,
                    DomainWorld.BlockIds.Grass);
                Assert.Equal(AICore.ExplicitTaskPriority, loaded.AI.QueueHeadPriority(npc));
                Assert.True(loaded.AI.HasTask(npc, TaskTypes.Gather));
                Assert.Equal(0, loaded.ExplicitAttemptsOf(npc));
                Assert.Equal(0, loaded.FarmNoProgressStreakOf(npc));
                Assert.Equal(0, loaded.ExplicitSkippedStreakOf(npc));
                Assert.Equal(0, loaded.BlockedPreemptCountOf(npc));

                // 再累计 7 次失败仍存活(读档后重新计数,而不是沿用存档前的 7)。
                List<Completed> doneAfterLoad = SubscribeCompleted(loaded);
                Assert.True(AdvanceUntilAttempts(loaded, npc, 7, 400),
                    $"读档后应重新累计到 7 次失败,实际 {loaded.ExplicitAttemptsOf(npc)} 次");
                Assert.Empty(doneAfterLoad);
                Assert.Equal(AICore.ExplicitTaskPriority, loaded.AI.QueueHeadPriority(npc));

                // 第 8 次尝试后,下一次决策入口以最近一次失败原因终止并清队列。
                ulong start = loaded.TickCount;
                ulong tick = FirstDecisionTick(loaded, npc);
                while (doneAfterLoad.Count == 0 && loaded.TickCount - start < 400)
                {
                    AdvanceTo(loaded, tick);
                    loaded.Tick();
                    tick += (ulong)AICore.UtilityInterval;
                }
                Assert.Single(doneAfterLoad);
                Assert.False(doneAfterLoad[0].Success);
                Assert.Equal(ExplicitDropReasons.Unreachable, doneAfterLoad[0].Reason);
                Assert.Equal(0, loaded.AI.QueueHeadPriority(npc));
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
