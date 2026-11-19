using System;
using SimCore.Components;
using SimCore.Infra;
using SimCore.Mech;
using Xunit;

namespace SimCore.Tests.Mech
{
    /// <summary>DamagePipeline 测试(03 §3.5 测试要点:护甲直通/半减黄金值/护盾全吸收)。</summary>
    public class DamagePipelineTests
    {
        private static readonly TestContent Empty = new TestContent();

        private static readonly StatBlockView ZeroView = new StatBlockView(Fp32.Zero, Fp32.Zero, Fp32.Zero, Fp32.Zero, Fp32.One);

        private static DamageInput Input(Fp32 raw, Fp32 armor, Fp32 resist, ReadOnlySpan<StatusEntry> statuses,
            Fp32 lifesteal = default, Fp32 reflect = default)
        {
            var attacker = new StatBlockView(Fp32.Zero, Fp32.Zero, lifesteal, Fp32.Zero, Fp32.One);
            var defender = new StatBlockView(armor, resist, Fp32.Zero, reflect, Fp32.One);
            return new DamageInput(DamageType.Physical, raw, attacker, defender, statuses, 0);
        }

        [Fact]
        public void 护甲0_直通逐位一致()
        {
            // 03 §3.5:armor=0 → Final==Raw 逐位(直通分支,避免乘除舍入)
            Fp32 raw = Fp32.FromRatio(37, 3);
            DamageResult r = DamagePipeline.Resolve(Input(raw, Fp32.Zero, Fp32.Zero, ReadOnlySpan<StatusEntry>.Empty), Empty);
            Assert.Equal(raw.Raw, r.Final.Raw);
            Assert.Equal(0, r.Absorbed.Raw);
        }

        [Fact]
        public void 护甲100_半减黄金值()
        {
            // 03 §3.5:armor=100 → Final==Raw/2(Fp32 黄金值;100/200 整除无舍入)
            Fp32 raw = Fp32.FromInt(30);
            DamageResult r = DamagePipeline.Resolve(Input(raw, Fp32.FromInt(100), Fp32.Zero, ReadOnlySpan<StatusEntry>.Empty), Empty);
            Assert.Equal((raw / Fp32.FromInt(2)).Raw, r.Final.Raw);
        }

        [Fact]
        public void 护盾大于伤害_全吸收()
        {
            // 03 §3.5:护盾大于伤害 → Final=0、Absorbed=阶段 1 后值、吸血/反弹为 0
            var content = new TestContent();
            content.AddStatus("status:shield", 3, Content.StatusStackRule.Refresh, 600, Fp32.FromInt(10), 0, Content.ControlType.None);

            Span<StatusEntry> statuses = stackalloc StatusEntry[1];
            statuses[0] = new StatusEntry { StatusId = content.StatusIdOf("status:shield"), RemainingTicks = 600, Stacks = 2, Source = default };

            Fp32 raw = Fp32.FromInt(5); // 池 20 > 5
            DamageResult r = DamagePipeline.Resolve(Input(raw, Fp32.Zero, Fp32.Zero, statuses, Fp32.FromRatio(1, 10), Fp32.FromRatio(2, 10)), content);
            Assert.Equal(0, r.Final.Raw);
            Assert.Equal(raw.Raw, r.Absorbed.Raw);
            Assert.Equal(0, r.Lifesteal.Raw);
            Assert.Equal(0, r.Reflect.Raw);
        }

        [Fact]
        public void 护盾部分吸收()
        {
            var content = new TestContent();
            content.AddStatus("status:shield", 3, Content.StatusStackRule.Refresh, 600, Fp32.FromInt(4), 0, Content.ControlType.None);

            Span<StatusEntry> statuses = stackalloc StatusEntry[1];
            statuses[0] = new StatusEntry { StatusId = content.StatusIdOf("status:shield"), RemainingTicks = 600, Stacks = 1, Source = default };

            Fp32 raw = Fp32.FromInt(10); // 池 4:吸收 4,剩余 6
            DamageResult r = DamagePipeline.Resolve(Input(raw, Fp32.Zero, Fp32.Zero, statuses), content);
            Assert.Equal(Fp32.FromInt(4).Raw, r.Absorbed.Raw);
            Assert.Equal(Fp32.FromInt(6).Raw, r.Final.Raw);
        }

        [Fact]
        public void 法伤走抗性()
        {
            Fp32 raw = Fp32.FromInt(20);
            var attacker = new StatBlockView(Fp32.Zero, Fp32.Zero, Fp32.Zero, Fp32.Zero, Fp32.One);
            var defender = new StatBlockView(Fp32.Zero, Fp32.FromInt(100), Fp32.Zero, Fp32.Zero, Fp32.One);
            var input = new DamageInput(DamageType.Magic, raw, attacker, defender, ReadOnlySpan<StatusEntry>.Empty, 0);
            DamageResult r = DamagePipeline.Resolve(in input, Empty);
            Assert.Equal(Fp32.FromInt(10).Raw, r.Final.Raw); // 20×100/200 = 10
        }

        [Fact]
        public void 真实伤害跳过抗性()
        {
            Fp32 raw = Fp32.FromInt(20);
            var attacker = new StatBlockView(Fp32.Zero, Fp32.Zero, Fp32.Zero, Fp32.Zero, Fp32.One);
            var defender = new StatBlockView(Fp32.FromInt(100), Fp32.FromInt(100), Fp32.Zero, Fp32.Zero, Fp32.One);
            var input = new DamageInput(DamageType.True, raw, attacker, defender, ReadOnlySpan<StatusEntry>.Empty, 0);
            DamageResult r = DamagePipeline.Resolve(in input, Empty);
            Assert.Equal(raw.Raw, r.Final.Raw);
        }

        [Fact]
        public void 吸血反弹_以最终值为基数()
        {
            Fp32 raw = Fp32.FromInt(10);
            Fp32 lifesteal = Fp32.FromRatio(1, 5);  // 20%
            Fp32 reflect = Fp32.FromRatio(1, 10);   // 10%
            DamageResult r = DamagePipeline.Resolve(Input(raw, Fp32.Zero, Fp32.Zero, ReadOnlySpan<StatusEntry>.Empty, lifesteal, reflect), Empty);
            Assert.Equal((raw * lifesteal).Raw, r.Lifesteal.Raw);
            Assert.Equal((raw * reflect).Raw, r.Reflect.Raw);
        }

        [Fact]
        public void 攻击方伤害输出倍率生效()
        {
            Fp32 raw = Fp32.FromInt(10);
            var attacker = new StatBlockView(Fp32.Zero, Fp32.Zero, Fp32.Zero, Fp32.Zero, Fp32.FromRatio(3, 2));
            var defender = new StatBlockView(Fp32.Zero, Fp32.Zero, Fp32.Zero, Fp32.Zero, Fp32.One);
            var input = new DamageInput(DamageType.Physical, raw, attacker, defender, ReadOnlySpan<StatusEntry>.Empty, 0);
            DamageResult r = DamagePipeline.Resolve(in input, Empty);
            Assert.Equal(Fp32.FromInt(15).Raw, r.Final.Raw);
        }

        [Fact]
        public void 治疗不被护盾抹零()
        {
            var content = new TestContent();
            content.AddStatus("status:shield", 3, Content.StatusStackRule.Refresh, 600, Fp32.FromInt(10), 0, Content.ControlType.None);
            Span<StatusEntry> statuses = stackalloc StatusEntry[1];
            statuses[0] = new StatusEntry { StatusId = content.StatusIdOf("status:shield"), RemainingTicks = 600, Stacks = 1, Source = default };

            Fp32 raw = Fp32.FromInt(-5); // 负值 = 治疗
            var attacker = new StatBlockView(Fp32.Zero, Fp32.Zero, Fp32.Zero, Fp32.Zero, Fp32.One);
            var defender = new StatBlockView(Fp32.Zero, Fp32.Zero, Fp32.Zero, Fp32.Zero, Fp32.One);
            var input = new DamageInput(DamageType.True, raw, attacker, defender, statuses, 0);
            DamageResult r = DamagePipeline.Resolve(in input, content);
            Assert.Equal(Fp32.Zero.Raw, r.Absorbed.Raw);
            Assert.Equal(raw.Raw, r.Final.Raw);
        }
    }
}
