using System;
using System.Text;
using SimCore.Infra;
using Xunit;

namespace SimCore.Tests.Infra
{
    /// <summary>
    /// RngStream 测试(03 §3.1 测试要点:黄金样本逐位一致、Fork 独立性与统计分布)。
    /// 黄金向量 = 本实现首次运行产出后锁定,任何算法改动导致漂移 = 构建失败(8.3)。
    /// </summary>
    public class RngStreamTests
    {
        // ==================== 黄金样本 ====================

        [Fact]
        public void 黄金样本_seed1前32个NextU64()
        {
            // 锚定向量:seed=1 创建,前 32 个 NextU64(小端十六进制)。
            // 改动算法前必须附"预期漂移说明"重录基线(08 §8.3)。
            ulong[] golden =
            {
                0x9750DF82CFE9EC21, 0x1C84236B9449141A, 0xCACAEFD88224DC59, 0x6414F086C7DA8D4D,
                0x650B52D7586D34DB, 0x439A554730A82B9A, 0x843A9992D857418A, 0x9CF6E6F153F369EE,
                0x11304ADAE346BBAB, 0xFCEB53679C87A502, 0xD43111E0A3DF0C0F, 0x4B573646C979E004,
                0x287846C4DD64BFDA, 0x08CC202661858971, 0x8BE4E554486D57DE, 0x5726011A005FE555,
                0x21ACB6E092E7EEE3, 0x7D86F3CDD7DDAFCB, 0xCB7ED9DB24BC64BE, 0xF70C0DC36EB9FA95,
                0x6022722CDD85D3D6, 0xC79DFD98B9FFA762, 0x324C83A20F4E5148, 0x160F97E669D1B980,
                0xCEBA99D38A1C3C3F, 0xA400266FD3F4523C, 0xDB801DF179F57CD0, 0x8095CF4A85EC4439,
                0xACACDA14C0F19568, 0xF059BEDB668FEEB8, 0xDA086FC662A1C954, 0x77FA27DFCE720E99,
            };

            RngStream r = RngStream.Create(1);
            for (int i = 0; i < golden.Length; i++)
            {
                ulong v = r.NextU64();
                if (v != golden[i])
                {
                    // 首次运行 = 生成黄金向量;之后运行 = 回归比对
                    throw new Xunit.Sdk.XunitException($"第 {i} 个 NextU64 不匹配:期望 0x{golden[i]:X16},实际 0x{v:X16}");
                }
            }
        }

        [Fact]
        public void Create_暖机后状态非全零()
        {
            RngStream r = RngStream.Create(0);
            (ulong s0, ulong s1) = r.State;
            Assert.True((s0 | s1) != 0, "Create 必须暖机到非全零状态");
        }

        // ==================== Fork 派生 ====================

        [Fact]
        public void Fork_同盐两次相同且父流不变()
        {
            RngStream parent = RngStream.Create(42);
            (ulong p0, ulong p1) = parent.State;

            RngStream childA = parent.Fork(7);
            RngStream childB = parent.Fork(7);
            Assert.Equal(childA.State, childB.State);
            Assert.Equal(childA.NextU64(), childB.NextU64());

            // 父流状态未被 Fork 消耗
            Assert.Equal((p0, p1), parent.State);
        }

        [Fact]
        public void Fork_不同盐输出统计独立()
        {
            RngStream parent = RngStream.Create(99);
            RngStream a = parent.Fork(1);
            RngStream b = parent.Fork(2);
            // 各取 4 个输出,不应全部相同(确定性下碰撞概率可忽略)
            ulong same = 0;
            for (int i = 0; i < 4; i++)
                if (a.NextU64() == b.NextU64()) same++;
            Assert.True(same < 4, "不同盐的子流输出不应逐位相同");
        }

        [Fact]
        public void FromState_续接序列一致()
        {
            RngStream original = RngStream.Create(123);
            original.NextU64();
            original.NextU64();
            (ulong s0, ulong s1) = original.State;

            RngStream restored = RngStream.FromState(s0, s1);
            for (int i = 0; i < 8; i++)
                Assert.Equal(original.NextU64(), restored.NextU64());
        }

        [Fact]
        public void FromState_全零状态抛异常()
        {
            Assert.Throws<SimException>(() => RngStream.FromState(0, 0));
        }

        // ==================== NextInt / NextChance / NextWeighted ====================

        [Fact]
        public void NextInt_区间合法且覆盖边界()
        {
            RngStream r = RngStream.Create(7);
            for (int i = 0; i < 10000; i++)
            {
                int v = r.NextInt(-5, 5);
                Assert.InRange(v, -5, 4);
            }
            Assert.Throws<SimException>(() => r.NextInt(5, 5));   // 空区间
            Assert.Throws<SimException>(() => r.NextInt(6, 5));   // 倒置区间
        }

        [Fact]
        public void NextInt_全区间负边界()
        {
            // min=-2^31, max=2^31-1:range = 2^32-1 的 uint 回绕路径
            RngStream r = RngStream.Create(3);
            int v = r.NextInt(int.MinValue, int.MaxValue);
            Assert.True(v >= int.MinValue && v < int.MaxValue);
        }

        [Fact]
        public void NextInt_十万次卡方检验()
        {
            // 03 §3.1:NextInt(0,10) 1e6 次卡方通过(df=9, α=0.01 临界值 ≈ 21.666)
            RngStream r = RngStream.Create(1);
            const int n = 1_000_000;
            const int buckets = 10;
            Span<int> counts = stackalloc int[buckets];
            for (int i = 0; i < n; i++)
                counts[r.NextInt(0, buckets)]++;

            double expected = n / (double)buckets;
            double chi = 0;
            for (int i = 0; i < buckets; i++)
            {
                double diff = counts[i] - expected;
                chi += diff * diff / expected;
            }
            Assert.True(chi < 21.666, $"卡方值 {chi:F2} 超临界值(分布不均匀)");
        }

        [Fact]
        public void NextChance_边界不消耗随机数()
        {
            RngStream r = RngStream.Create(5);
            (ulong s0, ulong s1) = r.State;
            Assert.False(r.NextChance(0, 10));   // num≤0:false,不消耗
            Assert.True(r.NextChance(10, 10));   // num≥den:true,不消耗
            Assert.Equal((s0, s1), r.State);     // 状态未动 = 随机数未消耗
            Assert.Throws<SimException>(() => r.NextChance(1, 0));
        }

        [Fact]
        public void NextChance_频率符合概率()
        {
            RngStream r = RngStream.Create(11);
            int hits = 0;
            const int n = 100_000;
            for (int i = 0; i < n; i++)
                if (r.NextChance(3, 10)) hits++;
            double p = hits / (double)n;
            Assert.True(Math.Abs(p - 0.3) < 0.01, $"实测概率 {p:F4} 偏离 0.3 超 1%");
        }

        [Fact]
        public void NextWeighted_十万次频率1比3比6()
        {
            // 03 §3.1:NextWeighted([1,3,6]) ≈ 1:3:6(±1%)
            RngStream r = RngStream.Create(13);
            Span<int> weights = stackalloc int[] { 1, 3, 6 };
            Span<int> counts = stackalloc int[3];
            const int n = 100_000;
            for (int i = 0; i < n; i++)
            {
                int idx = r.NextWeighted(weights);
                Assert.InRange(idx, 0, 2);
                counts[idx]++;
            }
            Assert.True(Math.Abs(counts[0] / (double)n - 0.10) < 0.01, $"权重1实测 {counts[0] / (double)n:F4}");
            Assert.True(Math.Abs(counts[1] / (double)n - 0.30) < 0.01, $"权重3实测 {counts[1] / (double)n:F4}");
            Assert.True(Math.Abs(counts[2] / (double)n - 0.60) < 0.01, $"权重6实测 {counts[2] / (double)n:F4}");
        }

        [Fact]
        public void NextWeighted_边界()
        {
            RngStream r = RngStream.Create(17);
            Span<int> zero = stackalloc int[] { 0, 0 };
            Assert.Equal(-1, r.NextWeighted(zero));                    // 全零 → -1
            Span<int> negative = stackalloc int[] { -5, 3 };
            (ulong s0, ulong s1) = r.State;
            Assert.Equal(1, r.NextWeighted(negative));                 // 负权视为 0
            Assert.NotEqual((s0, s1), r.State);                        // 有正权时正常消耗
            Span<int> single = stackalloc int[] { 100 };
            Assert.Equal(0, r.NextWeighted(single));                   // 单条目必中
        }

        [Fact]
        public void NextU32_与NextU64高32位一致()
        {
            RngStream a = RngStream.Create(19);
            RngStream b = RngStream.Create(19);
            Assert.Equal((uint)(a.NextU64() >> 32), b.NextU32());
        }

        // ==================== 黄金向量生成器(一次性,生成后删除本测试) ====================

        [Fact(Skip = "黄金向量生成器:需要重录基线时启用,输出贴回上面的 golden 数组")]
        public void PrintGolden()
        {
            RngStream r = RngStream.Create(1);
            var sb = new StringBuilder();
            for (int i = 0; i < 32; i++)
                sb.AppendFormat("0x{0:X16}, ", r.NextU64());
            throw new Xunit.Sdk.XunitException(sb.ToString());
        }
    }
}
