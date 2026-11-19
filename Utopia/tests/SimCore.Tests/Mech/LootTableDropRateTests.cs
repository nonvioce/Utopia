using System;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using Xunit;

namespace SimCore.Tests.Mech
{
    /// <summary>
    /// LootTable(03 §3.12):加权抽取 + drop_rate 额外掉落概率。
    /// drop_rate = 0 时不消耗 rng(旧内容/旧基线不变);>0 时每 Roll 最多多滚一整份。
    /// </summary>
    public class LootTableDropRateTests
    {
        private static LootTableDto OneEntryTable(TestContent content, ushort itemId, int weight = 100)
        {
            uint id = content.AddLootTable(new LootEntrySpec(itemId, weight, 1, 1, false, null, 0));
            content.TryGetLootTable(id, out LootTableDto table);
            return table;
        }

        [Fact]
        public void drop_rate为0_不额外掉落且不消耗rng()
        {
            var content = new TestContent();
            LootTableDto table = OneEntryTable(content, 7);

            // 两次独立流的抽取结果必须一致:drop_rate=0 不得多消耗随机数
            var a = RngStream.Create(12345);
            var b = RngStream.Create(12345);
            Span<LootEntryResult> ra = stackalloc LootEntryResult[LootTable.MaxOutput];
            Span<LootEntryResult> rb = stackalloc LootEntryResult[LootTable.MaxOutput];
            int na = LootTable.Roll(ref a, Fp32.Zero, Fp32.Zero, in table, content, ra);
            int nb = LootTable.Roll(ref b, Fp32.Zero, Fp32.Zero, in table, content, rb);
            Assert.Equal(1, na);
            Assert.Equal(1, nb);
            Assert.Equal(a.NextInt(0, 1000), b.NextInt(0, 1000));
        }

        [Fact]
        public void drop_rate为1_必定多掉一份()
        {
            var content = new TestContent();
            LootTableDto table = OneEntryTable(content, 7);

            var rng = RngStream.Create(777);
            Span<LootEntryResult> results = stackalloc LootEntryResult[LootTable.MaxOutput];
            int n = LootTable.Roll(ref rng, Fp32.Zero, Fp32.One, in table, content, results);
            Assert.Equal(2, n);
            Assert.Equal((ushort)7, results[0].ItemId);
            Assert.Equal((ushort)7, results[1].ItemId);
        }

        [Fact]
        public void drop_rate概率落在统计区间()
        {
            var content = new TestContent();
            LootTableDto table = OneEntryTable(content, 7);

            var rng = RngStream.Create(2024);
            Span<LootEntryResult> results = stackalloc LootEntryResult[LootTable.MaxOutput];
            int extra = 0;
            const int trials = 2000;
            for (int i = 0; i < trials; i++)
            {
                int n = LootTable.Roll(ref rng, Fp32.Zero, Fp32.FromRatio(1, 4), in table, content, results);
                if (n == 2) extra++;
            }
            // 25% 期望,宽松区间防浮点/实现微调误报
            Assert.InRange(extra, trials / 5, trials * 3 / 10);
        }
    }
}
