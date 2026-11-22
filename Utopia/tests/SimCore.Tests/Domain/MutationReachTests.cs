using System;
using System.IO;
using SimCore.Components;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// B5-e 长肢体:变异 reach_bonus 叠加到平 A 射程。
    /// 覆盖基线、授予后两格真实命中、存档往返后仍命中。
    /// </summary>
    public class MutationReachTests
    {
        /// <summary>CombatCore.BasicAttackRange 的空手近战基线(实现内常量)。</summary>
        private const int BaselineRange = 1;

        /// <summary>data/mutations/long_arm.json 的 reach_bonus 契约值。</summary>
        private const int ReachBonus = 1;

        private static string TempRoot()
            => Path.Combine(Path.GetTempPath(), "utopia_b5e_" + Guid.NewGuid().ToString("N"));

        private static ushort LongArm(SimEngine engine)
        {
            ushort mutation = engine.Content.MutationIdOf("mutation:long_arm");
            Assert.NotEqual((ushort)0, mutation);
            return mutation;
        }

        private static void Grant(SimEngine engine, ushort mutation)
        {
            TestSim.Directed(engine, EventIds.MutationChangeRequest, engine.Player, engine.Player,
                new MutationChangePayload(mutation, MutationModes.Grant, 0, 3));
            engine.Tick();
        }

        private static void MoveTo(SimEngine engine, EntityId id, Cell cell)
            => engine.World.Get<CompPosition>(id).Cell = cell;

        private static int HpOf(SimEngine engine, EntityId id)
            => engine.World.Get<CompStats>(id).Hp.Raw;

        /// <summary>把目标放到玩家 Chebyshev 距离 2 格,单击平 A 一次,返回是否掉血。</summary>
        private static bool AttackFromTwoCells(SimEngine engine, EntityId target)
        {
            MoveTo(engine, engine.Player, new Cell(0, 0));
            MoveTo(engine, target, new Cell(2, 0));
            int hpBefore = HpOf(engine, target);
            engine.EnqueueCommand(new SimCommand(CommandIds.BasicAttackNow, engine.Player,
                (int)target.Value, 0));
            engine.Tick();
            return HpOf(engine, target) < hpBefore;
        }

        [Fact]
        public void 长肢体_无变异时距离为基线()
        {
            SimEngine engine = TestSim.NewEngine();

            Assert.Equal(BaselineRange, engine.Combat.BasicAttackRange(engine.Player));
            Assert.Equal(0, engine.Entities.MutationReachBonus(engine.Player));
        }

        [Fact]
        public void 长肢体_授予后距离加一且能打到两格外的目标()
        {
            SimEngine engine = TestSim.NewEngine();
            ushort longArm = LongArm(engine);

            Grant(engine, longArm);

            Assert.Equal(BaselineRange + ReachBonus, engine.Combat.BasicAttackRange(engine.Player));
            Assert.Equal(ReachBonus, engine.Entities.MutationReachBonus(engine.Player));
            Assert.True(AttackFromTwoCells(engine, engine.Monster), "两格外的目标应被长臂平 A 命中(不是只改了字段)");
        }

        [Fact]
        public void 长肢体_存档往返_距离仍加一()
        {
            string root = TempRoot();
            try
            {
                SimEngine a = SimEngine.Create(TestSim.DataDir(), 20261122, root);
                a.StartNewGame(new Cell(0, 0), new Cell(1, 0));
                ushort longArm = LongArm(a);

                Grant(a, longArm);
                Assert.Equal(BaselineRange + ReachBonus, a.Combat.BasicAttackRange(a.Player));
                Assert.True(a.SaveGame(1));

                SimEngine b = SimEngine.Create(TestSim.DataDir(), 20261122, root);
                Assert.True(b.LoadGame(1), b.LastLoadError);

                Assert.Equal(BaselineRange + ReachBonus, b.Combat.BasicAttackRange(b.Player));
                Assert.Equal(ReachBonus, b.Entities.MutationReachBonus(b.Player));
                // 读档只恢复玩家;另生成一只目标怪验证两格外仍能命中。
                EntityId target = b.SpawnMonster(new Cell(2, 0));
                Assert.True(target.IsValid);
                Assert.True(AttackFromTwoCells(b, target), "读档后两格外的目标仍应被长臂平 A 命中");
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
