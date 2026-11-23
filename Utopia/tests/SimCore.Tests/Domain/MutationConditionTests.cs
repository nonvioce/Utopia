using System;
using System.IO;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// B5-c 变异条件效果:带 hp_below_percent 的变异只在低血时提供属性加成,
    /// 跨阈值时成对生效/回滚且不累加,存档往返后状态一致。
    /// </summary>
    public class MutationConditionTests
    {
        /// <summary>data/mutations/last_stand.json 的契约:30% 阈值 + 攻击 +4。</summary>
        private const int ThresholdPercent = 30;
        private const int AttackBonus = 4;

        /// <summary>Attack() 返回 Fp32 Raw,期望值必须同单位换算。</summary>
        private static readonly int AttackBonusRaw = Fp32.FromInt(AttackBonus).Raw;

        /// <summary>data/mutations/blood_moon.json 的契约:50% 阈值 + 攻击 +3。</summary>
        private const int BloodMoonThresholdPercent = 50;
        private const int BloodMoonAttackBonus = 3;
        private static readonly int BloodMoonAttackBonusRaw = Fp32.FromInt(BloodMoonAttackBonus).Raw;

        private static string TempRoot()
            => Path.Combine(Path.GetTempPath(), "utopia_b5c_" + Guid.NewGuid().ToString("N"));

        private static ushort ConditionalMutation(SimEngine engine)
        {
            ushort mutation = engine.Content.MutationIdOf("mutation:last_stand");
            Assert.NotEqual((ushort)0, mutation);
            return mutation;
        }

        private static void Grant(SimEngine engine, ushort mutation)
        {
            TestSim.Directed(engine, EventIds.MutationChangeRequest, engine.Player, engine.Player,
                new MutationChangePayload(mutation, MutationModes.Grant, 0, 3));
            engine.Tick();
        }

        /// <summary>把实体血量调整到 maxHp 的 percent%(正=伤害,负=治疗走 0x100 负值分支)。</summary>
        private static void SetHpPercent(SimEngine engine, EntityId id, int percent)
        {
            ref CompStats stats = ref engine.World.Get<CompStats>(id);
            Fp32 maxHp = engine.Entities.GetMaxHp(id);
            int targetRaw = (int)((long)maxHp.Raw * percent / 100);
            Fp32 delta = Fp32.FromRaw(stats.Hp.Raw - targetRaw);

            engine.Arena.Reset();
            uint h = engine.Arena.Alloc(new DamagePayload(0, 0));
            engine.Bus.Publish(SimEvent.Directed(EventIds.DamageRequest, id, default, delta, h));
        }

        private static int Attack(SimEngine engine)
            => engine.Entities.GetStat(engine.Player, StatKey.Attack).Raw;

        [Fact]
        public void 变异条件_低血触发加成()
        {
            SimEngine engine = TestSim.NewEngine();
            ushort mutation = ConditionalMutation(engine);
            int baseline = Attack(engine);

            Grant(engine, mutation);
            Assert.Equal(baseline, Attack(engine)); // 满血:条件未满足,不加成

            SetHpPercent(engine, engine.Player, ThresholdPercent - 1); // 29%
            Assert.Equal(baseline + AttackBonusRaw, Attack(engine));

            SetHpPercent(engine, engine.Player, 50); // 回到 50%
            Assert.Equal(baseline, Attack(engine));
        }

        [Fact]
        public void 变异条件_只会上下各生效一次()
        {
            SimEngine engine = TestSim.NewEngine();
            ushort mutation = ConditionalMutation(engine);
            int baseline = Attack(engine);
            Grant(engine, mutation);

            for (int i = 0; i < 3; i++)
            {
                SetHpPercent(engine, engine.Player, ThresholdPercent - 1);
                Assert.Equal(baseline + AttackBonusRaw, Attack(engine)); // 每次跨入只加一次

                SetHpPercent(engine, engine.Player, 50);
                Assert.Equal(baseline, Attack(engine)); // 每次跨出只回滚一次
            }
        }

        [Fact]
        public void 变异内容_条件型新条目阈值生效()
        {
            SimEngine engine = TestSim.NewEngine();
            ushort mutation = engine.Content.MutationIdOf("mutation:blood_moon");
            Assert.NotEqual((ushort)0, mutation);
            Assert.True(engine.Content.TryGetMutation(mutation, out MutationDto dto));
            Assert.Equal(BloodMoonThresholdPercent, dto.HpBelowPercent);

            // 内容 DTO 与实际加成双向核对,避免数据漂移时测试跟着漂。
            int bonusRaw = 0;
            for (int i = 0; i < dto.StatEffects.Length; i++)
            {
                StatModifier effect = dto.StatEffects[i];
                if ((StatKey)effect.StatKey == StatKey.Attack && effect.Mode == StatMode.Add)
                    bonusRaw += effect.Value.Raw;
            }
            Assert.Equal(BloodMoonAttackBonusRaw, bonusRaw);

            int baseline = Attack(engine);
            Grant(engine, mutation);
            Assert.Equal(baseline, Attack(engine)); // 满血:条件未满足,不加成

            SetHpPercent(engine, engine.Player, BloodMoonThresholdPercent - 1); // 49%:跨入阈值
            Assert.Equal(baseline + BloodMoonAttackBonusRaw, Attack(engine));

            SetHpPercent(engine, engine.Player, BloodMoonThresholdPercent); // 恰好 50%:不满足“低于”,回滚
            Assert.Equal(baseline, Attack(engine));
        }

        [Fact]
        public void 变异条件_存档往返_阈值状态一致()
        {
            string root = TempRoot();
            try
            {
                SimEngine a = SimEngine.Create(TestSim.DataDir(), 20261122, root);
                a.StartNewGame(new Cell(0, 0), new Cell(1, 0));
                ushort mutation = ConditionalMutation(a);
                int baseline = Attack(a);

                Grant(a, mutation);
                SetHpPercent(a, a.Player, ThresholdPercent - 1);
                Assert.Equal(baseline + AttackBonusRaw, Attack(a));
                Assert.True(a.SaveGame(1));

                SimEngine b = SimEngine.Create(TestSim.DataDir(), 20261122, root);
                Assert.True(b.LoadGame(1), b.LastLoadError);

                Assert.Equal(baseline + AttackBonusRaw, Attack(b)); // 读档后加成仍在

                SetHpPercent(b, b.Player, 50);
                Assert.Equal(baseline, Attack(b)); // 回血后正常回滚
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
