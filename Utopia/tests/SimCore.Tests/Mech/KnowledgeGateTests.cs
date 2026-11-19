using System;
using System.IO;
using SimCore.Content;
using SimCore.Mech;
using Xunit;

namespace SimCore.Tests.Mech
{
    /// <summary>五途径知识解锁(03 §3.11 / ADR-0015):四途径 OR、位集、融合阈值。</summary>
    public class KnowledgeGateTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static ContentDB Load() => ContentDB.Load(DataDir());

        [Fact]
        public void CanUnlock_FourPathwaysAndBitset()
        {
            ContentDB content = Load();
            var bits = new KnowledgeBitset();

            ushort book = content.KnowledgeIdOf("knowledge:field_notes");
            ushort prof = content.KnowledgeIdOf("knowledge:foraging");
            ushort npc = content.KnowledgeIdOf("knowledge:herbalism");
            ushort quest = content.KnowledgeIdOf("knowledge:trailblazer");
            ushort multi = content.KnowledgeIdOf("knowledge:harvest_lore");
            Assert.NotEqual(0, book);
            Assert.NotEqual(0, prof);
            Assert.NotEqual(0, npc);
            Assert.NotEqual(0, quest);
            Assert.NotEqual(0, multi);

            // 全 false
            var none = new KnowledgeState(0, false, false, false, false);
            Assert.False(KnowledgeGate.CanUnlock(book, in bits, in none, content));
            Assert.False(KnowledgeGate.CanUnlock(prof, in bits, in none, content));
            Assert.False(KnowledgeGate.CanUnlock(npc, in bits, in none, content));
            Assert.False(KnowledgeGate.CanUnlock(quest, in bits, in none, content));

            // 书本
            Assert.True(KnowledgeGate.CanUnlock(book, in bits, new KnowledgeState(0, true, false, false, false), content));
            // 熟练度(skill:foraging 阈值 10)
            Assert.False(KnowledgeGate.CanUnlock(prof, in bits, new KnowledgeState(99, false, false, false, false), content));
            Assert.True(KnowledgeGate.CanUnlock(prof, in bits, new KnowledgeState(100, false, false, false, false), content));
            // 导师:需要同时有导师且导师已会
            Assert.False(KnowledgeGate.CanUnlock(npc, in bits, new KnowledgeState(0, false, true, false, false), content));
            Assert.False(KnowledgeGate.CanUnlock(npc, in bits, new KnowledgeState(0, false, false, true, false), content));
            Assert.True(KnowledgeGate.CanUnlock(npc, in bits, new KnowledgeState(0, false, true, true, false), content));
            // 任务
            Assert.True(KnowledgeGate.CanUnlock(quest, in bits, new KnowledgeState(0, false, false, false, true), content));
            // 多途径 OR(harvest_lore:book / prof 25 / quest)
            Assert.True(KnowledgeGate.CanUnlock(multi, in bits, new KnowledgeState(120, false, false, false, false), content));
            Assert.True(KnowledgeGate.CanUnlock(multi, in bits, new KnowledgeState(0, true, false, false, false), content));

            // 已解锁恒 true
            KnowledgeGate.ApplyUnlock(book, ref bits, content);
            Assert.True(KnowledgeGate.CanUnlock(book, in bits, in none, content));

            // 未知知识
            Assert.False(KnowledgeGate.CanUnlock(65000, in bits, in none, content));
        }

        [Fact]
        public void ApplyUnlock_IdempotentAndBitsetGrowth()
        {
            ContentDB content = Load();
            ushort id = content.KnowledgeIdOf("knowledge:foraging");
            var bits = new KnowledgeBitset();

            Assert.True(KnowledgeGate.ApplyUnlock(id, ref bits, content));
            Assert.False(KnowledgeGate.ApplyUnlock(id, ref bits, content));
            Assert.True(bits.IsSet(id - 1));
            Assert.False(KnowledgeGate.ApplyUnlock(65000, ref bits, content));

            // 跨 64 位块增长 + 边界
            Assert.True(bits.Set(0));
            Assert.False(bits.Set(0));
            Assert.True(bits.Set(63));
            Assert.True(bits.Set(64));
            Assert.True(bits.Set(130));
            Assert.True(bits.IsSet(63));
            Assert.True(bits.IsSet(64));
            Assert.True(bits.IsSet(130));
            Assert.False(bits.IsSet(131));
        }

        [Fact]
        public void CheckFusion_ThresholdsAndDirectionIndex()
        {
            ContentDB content = Load();
            ushort wildSeed = content.KnowledgeIdOf("knowledge:wild_seed");
            Assert.NotEqual(0, wildSeed);

            Span<ushort> output = stackalloc ushort[16];

            // 双方向 50 达标(gather × farm)
            var progress = new DirectionProgress(gather: 50, farm: 50, herd: 0, combat: 0, economy: 0, tech: 0);
            int n = KnowledgeGate.CheckFusion((byte)Direction.Gather, in progress, content, output);
            Assert.True(n >= 1);
            Assert.Equal(wildSeed, output[0]);

            // 单方向未达标
            var low = new DirectionProgress(gather: 49, farm: 50, herd: 0, combat: 0, economy: 0, tech: 0);
            Assert.Equal(0, KnowledgeGate.CheckFusion((byte)Direction.Gather, in low, content, output));

            // 变更方向不参与规则
            Assert.Equal(0, KnowledgeGate.CheckFusion((byte)Direction.Combat, in progress, content, output));

            // 输出缓冲不足:仍返回命中数但不写入
            var one = new DirectionProgress(gather: 80, farm: 80, herd: 0, combat: 0, economy: 0, tech: 0);
            Span<ushort> tiny = stackalloc ushort[0];
            Assert.True(KnowledgeGate.CheckFusion((byte)Direction.Farm, in one, content, tiny) >= 1);
        }
    }
}
