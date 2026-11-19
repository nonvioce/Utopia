using System;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using Xunit;

namespace SimCore.Tests.Mech
{
    /// <summary>StatusEffectStack 测试(03 §3.4 测试要点:refresh/independent/冲突组/衰减)。</summary>
    public class StatusEffectStackTests
    {
        private static StatusDef Def(byte maxStacks, StatusStackRule rule, int duration, ushort conflict = 0)
            => new StatusDef(maxStacks, rule, duration, conflict, Fp32.Zero);

        private static StatusApplyArgs Args(ushort statusId, int duration = -1, byte stacks = 1, EntityId source = default)
            => new StatusApplyArgs(statusId, duration, stacks, source);

        [Fact]
        public void Refresh_层数不变时间回满()
        {
            // 03 §3.4:refresh 两层 → 层数不变、时间回满
            var content = new TestContent();
            ushort rage = content.AddStatus("status:rage", 2, StatusStackRule.Refresh, 300, Fp32.Zero, 0, ControlType.None);

            var statuses = new CompStatuses();
            Assert.True(StatusEffectStack.Apply(ref statuses, Def(2, StatusStackRule.Refresh, 300), Args(rage), content));
            Assert.Equal(1, StatusEffectStack.TotalStacks(in statuses, rage));
            Assert.Equal(300, statuses.Entries[0].RemainingTicks);

            // 模拟 100 tick 后再施加
            statuses.Entries[0].RemainingTicks = 200;
            Assert.True(StatusEffectStack.Apply(ref statuses, Def(2, StatusStackRule.Refresh, 300), Args(rage), content));
            Assert.Equal(1, statuses.Count);                  // 不新增条目
            Assert.Equal(1, StatusEffectStack.TotalStacks(in statuses, rage)); // 层数不变
            Assert.Equal(300, statuses.Entries[0].RemainingTicks);            // 时间回满
        }

        [Fact]
        public void Independent_三层且max2第三次拒绝()
        {
            // 03 §3.4:independent 三层且 maxStacks=2 → 第三次 false
            var content = new TestContent();
            ushort mark = content.AddStatus("status:mark", 2, StatusStackRule.Independent, 300, Fp32.Zero, 0, ControlType.None);

            var statuses = new CompStatuses();
            Assert.True(StatusEffectStack.Apply(ref statuses, Def(2, StatusStackRule.Independent, 300), Args(mark), content));
            Assert.True(StatusEffectStack.Apply(ref statuses, Def(2, StatusStackRule.Independent, 300), Args(mark), content));
            Assert.False(StatusEffectStack.Apply(ref statuses, Def(2, StatusStackRule.Independent, 300), Args(mark), content));
            Assert.Equal(2, StatusEffectStack.TotalStacks(in statuses, mark));
        }

        [Fact]
        public void Independent_异源独立成条()
        {
            var content = new TestContent();
            ushort mark = content.AddStatus("status:mark", 2, StatusStackRule.Independent, 300, Fp32.Zero, 0, ControlType.None);

            var statuses = new CompStatuses();
            var a = new EntityId(1);
            var b = new EntityId(2);
            Assert.True(StatusEffectStack.Apply(ref statuses, Def(2, StatusStackRule.Independent, 300), Args(mark, source: a), content));
            Assert.True(StatusEffectStack.Apply(ref statuses, Def(2, StatusStackRule.Independent, 300), Args(mark, source: b), content));
            Assert.Equal(2, statuses.Count); // 异源各一条
            Assert.Equal(2, StatusEffectStack.TotalStacks(in statuses, mark)); // 总层数 = 2(max)
        }

        [Fact]
        public void Independent_总层数跨来源受限()
        {
            var content = new TestContent();
            ushort mark = content.AddStatus("status:mark", 5, StatusStackRule.Independent, 300, Fp32.Zero, 0, ControlType.None);
            var statuses = new CompStatuses();
            var a = new EntityId(1);
            var b = new EntityId(2);

            Assert.True(StatusEffectStack.Apply(ref statuses,
                Def(5, StatusStackRule.Independent, 300), Args(mark, stacks: 4, source: a), content));
            Assert.True(StatusEffectStack.Apply(ref statuses,
                Def(5, StatusStackRule.Independent, 300), Args(mark, stacks: 1, source: b), content));
            // 总层数已满 5:A 再加 3 层必须拒绝,不能变成 8。
            Assert.False(StatusEffectStack.Apply(ref statuses,
                Def(5, StatusStackRule.Independent, 300), Args(mark, stacks: 3, source: a), content));
            Assert.Equal(5, StatusEffectStack.TotalStacks(in statuses, mark));
        }

        [Fact]
        public void 冲突组_应用rage移除同组fear()
        {
            // 03 §3.4:应用 rage 后同组 fear 被移除且不计入 TickDecay 的 removedOut
            var content = new TestContent();
            ushort rage = content.AddStatus("status:rage", 2, StatusStackRule.Refresh, 300, Fp32.Zero, 1, ControlType.None);
            ushort fear = content.AddStatus("status:fear", 1, StatusStackRule.Replace, 100, Fp32.Zero, 1, ControlType.None);

            var statuses = new CompStatuses();
            Assert.True(StatusEffectStack.Apply(ref statuses, Def(1, StatusStackRule.Replace, 100, 1), Args(fear), content));
            Assert.True(StatusEffectStack.Apply(ref statuses, Def(2, StatusStackRule.Refresh, 300, 1), Args(rage), content));

            Assert.Equal(1, statuses.Count); // fear 被冲突组移除
            Assert.True(StatusEffectStack.Has(in statuses, rage));
            Assert.False(StatusEffectStack.Has(in statuses, fear));

            // fear 不入衰减 removedOut(它被静默移除)
            Span<ushort> removed = stackalloc ushort[4];
            Assert.Equal(0, StatusEffectStack.TickDecay(ref statuses, removed));
        }

        [Fact]
        public void 冲突组_同状态异源再施加不越界()
        {
            var content = new TestContent();
            ushort rage = content.AddStatus("status:rage", 2, StatusStackRule.Refresh, 300, Fp32.Zero, 1, ControlType.None);
            var statuses = new CompStatuses();
            var a = new EntityId(1);
            var b = new EntityId(2);

            Assert.True(StatusEffectStack.Apply(ref statuses,
                Def(2, StatusStackRule.Refresh, 300, 1), Args(rage, source: a), content));
            // 同状态异源:冲突组先移除旧条目,旧 existing 索引必须作废,不能 RemoveAt 越界。
            Assert.True(StatusEffectStack.Apply(ref statuses,
                Def(2, StatusStackRule.Refresh, 300, 1), Args(rage, source: b), content));

            Assert.Equal(1, statuses.Count);
            Assert.True(StatusEffectStack.Has(in statuses, rage));
            Assert.Equal(300, statuses.Entries[0].RemainingTicks);
        }

        [Fact]
        public void Replace_清旧重置层数()
        {
            var content = new TestContent();
            ushort stun = content.AddStatus("status:stun", 1, StatusStackRule.Replace, 60, Fp32.Zero, 0, ControlType.Stun);

            var statuses = new CompStatuses();
            Assert.True(StatusEffectStack.Apply(ref statuses, Def(1, StatusStackRule.Replace, 60), Args(stun, duration: 30), content));
            Assert.Equal(30, statuses.Entries[0].RemainingTicks); // args 覆盖
            Assert.True(StatusEffectStack.Apply(ref statuses, Def(1, StatusStackRule.Replace, 60), Args(stun), content));
            Assert.Equal(1, statuses.Count);
            Assert.Equal(60, statuses.Entries[0].RemainingTicks); // 重置为 def 时长
        }

        [Fact]
        public void TickDecay_永久状态跳过()
        {
            var content = new TestContent();
            ushort perm = content.AddStatus("status:perm", 1, StatusStackRule.Refresh, 0, Fp32.Zero, 0, ControlType.None);

            var statuses = new CompStatuses();
            Assert.True(StatusEffectStack.Apply(ref statuses, Def(1, StatusStackRule.Refresh, 0), Args(perm, duration: 0), content));

            Span<ushort> removed = stackalloc ushort[4];
            Assert.Equal(0, StatusEffectStack.TickDecay(ref statuses, removed)); // 0 = 永久,不衰减
            Assert.Equal(1, statuses.Count);
        }

        [Fact]
        public void QueryModifiers_行序聚合()
        {
            var content = new TestContent();
            ushort buff = content.AddStatus("status:buff", 2, StatusStackRule.Refresh, 300, Fp32.Zero, 0, ControlType.None,
                new StatModifier((ushort)StatKey.Attack, Fp32.FromInt(3), StatMode.Add),
                new StatModifier((ushort)StatKey.AttackSpeed, Fp32.FromRatio(12, 10), StatMode.Mult));

            var statuses = new CompStatuses();
            StatusEffectStack.Apply(ref statuses, Def(2, StatusStackRule.Refresh, 300), Args(buff), content);

            Span<StatModifier> mods = stackalloc StatModifier[8];
            int n = StatusEffectStack.QueryModifiers(in statuses, content, mods);
            Assert.Equal(2, n);
            Assert.Equal((ushort)StatKey.Attack, mods[0].StatKey);
            Assert.Equal(Fp32.FromInt(3).Raw, mods[0].Value.Raw);
            Assert.Equal(StatMode.Add, mods[0].Mode);
            Assert.Equal((ushort)StatKey.AttackSpeed, mods[1].StatKey);
            Assert.Equal(StatMode.Mult, mods[1].Mode);
        }
    }
}
