using System;
using SimCore.Infra;
using Xunit;

namespace SimCore.Tests.Infra
{
    /// <summary>
    /// Fp32 黄金样本与边界测试(02 §2.1 测试要点:舍入/溢出黄金值逐位一致)。
    /// 所有期望 Raw 均为手算值——这些断言是跨平台逐位一致的机器守卫。
    /// </summary>
    public class Fp32Tests
    {
        // ==================== 构造与表示 ====================

        [Fact]
        public void FromInt_基本换算()
        {
            Assert.Equal(0, Fp32.FromInt(0).Raw);
            Assert.Equal(65536, Fp32.FromInt(1).Raw);
            Assert.Equal(-65536, Fp32.FromInt(-1).Raw);
            Assert.Equal(Fp32.OneRaw, Fp32.One.Raw);
            Assert.Equal(32768, Fp32.Half.Raw);
        }

        [Fact]
        public void FromInt_越界抛SimException()
        {
            Assert.Throws<SimException>(() => Fp32.FromInt(32768));    // 2^31 越界
            Assert.Throws<SimException>(() => Fp32.FromInt(-32769));
        }

        [Fact]
        public void FromRatio_黄金值()
        {
            Assert.Equal(21845, Fp32.FromRatio(1, 3).Raw);   // 65536/3 = 21845.33 → 截断
            Assert.Equal(43691, Fp32.FromRatio(2, 3).Raw);   // 131072/3 = 43690.67 → 进位
            Assert.Equal(32768, Fp32.FromRatio(1, 2).Raw);
            Assert.Equal(-21845, Fp32.FromRatio(-1, 3).Raw); // -65536/3 = -21845.33 → 截断(远离零舍入后向零截断到 -21845.33 → -21845)
            Assert.Equal(-43691, Fp32.FromRatio(-2, 3).Raw); // -43690.67 → 远离零 → -43691
            Assert.Throws<SimException>(() => Fp32.FromRatio(1, 0));
        }

        [Fact]
        public void FromDecimal_精确换算()
        {
            Assert.Equal(229376, Fp32.FromDecimal(3.5m).Raw);   // 3.5 × 65536
            Assert.Equal(-16384, Fp32.FromDecimal(-0.25m).Raw);
            Assert.Equal(6554, Fp32.FromDecimal(0.1m).Raw);     // 6553.6 → RoundHalfUp → 6554
        }

        [Fact]
        public void Parse_字符串与ToString_往返()
        {
            Assert.Equal(229376, Fp32.Parse("3.5").Raw);
            Assert.Equal(-16384, Fp32.Parse("-0.25").Raw);
            Assert.Throws<SimException>(() => Fp32.Parse("abc"));
            Assert.Throws<SimException>(() => Fp32.Parse("40000")); // 越界

            Assert.Equal("1.5000", Fp32.Parse("1.5").ToString());
            Assert.Equal("-0.5000", Fp32.FromRatio(-1, 2).ToString());
            Assert.Equal("0.0000", Fp32.FromRaw(1).ToString());
            Assert.Equal("-2.5000", Fp32.FromRatio(-5, 2).ToString());
        }

        // ==================== 算术与舍入 ====================

        [Fact]
        public void 乘法_RoundHalfUp黄金值()
        {
            Assert.Equal(16384, (Fp32.Half * Fp32.Half).Raw);        // 0.25
            Assert.Equal(32768, (Fp32.Half * Fp32.One).Raw);         // 0.5
            Assert.Equal(196608, (Fp32.FromRatio(3, 2) * Fp32.FromInt(2)).Raw); // 3
            // (2/3)×(3/2) = 1 + 1/131072 → RoundHalfUp 后 = 65537(舍入黄金样本,非 65536)
            Assert.Equal(65537, (Fp32.FromRatio(2, 3) * Fp32.FromRatio(3, 2)).Raw);
            // 负数 RoundHalfUp:远离零
            Assert.Equal(-16384, (Fp32.Half * -Fp32.Half).Raw);      // -0.25
            Assert.Equal(-98304, (-Fp32.FromRatio(3, 2)).Raw);       // -1.5
            Assert.Equal(-196608, (-Fp32.FromRatio(3, 2) * Fp32.FromInt(2)).Raw); // -3
        }

        [Fact]
        public void 除法_RoundHalfUp黄金值()
        {
            Assert.Equal(32768, (Fp32.One / Fp32.FromInt(2)).Raw);           // 0.5
            Assert.Equal(21845, (Fp32.One / Fp32.FromInt(3)).Raw);           // 1/3
            Assert.Equal(65536, (Fp32.FromRatio(2, 3) / Fp32.FromRatio(2, 3)).Raw); // 1
            Assert.Equal(-32768, (-Fp32.One / Fp32.FromInt(2)).Raw);         // -0.5
            Assert.Equal(-131072, (Fp32.FromInt(-4) / Fp32.FromInt(2)).Raw); // -2
            Assert.Throws<SimException>(() => Fp32.One / Fp32.Zero);
        }

        [Fact]
        public void 加减与取负_溢出保护()
        {
            Assert.Equal(Fp32.OneRaw, (Fp32.Half + Fp32.Half).Raw);
            Assert.Equal(-Fp32.OneRaw, (Fp32.Half - Fp32.FromRatio(3, 2)).Raw);
            Assert.Throws<SimException>(() => Fp32.MaxValue + Fp32.One);
            Assert.Throws<SimException>(() => Fp32.MinValue - Fp32.One);
            Assert.Throws<SimException>(() => -Fp32.MinValue); // MinValue 无正值表示
        }

        [Fact]
        public void 取整转换_RoundHalfUp远离零()
        {
            Assert.Equal(1, Fp32.Half.ToIntRounded());
            Assert.Equal(-1, (-Fp32.Half).ToIntRounded());
            Assert.Equal(2, Fp32.FromRatio(3, 2).ToIntRounded());   // 1.5 → 2
            Assert.Equal(-2, Fp32.FromRatio(-3, 2).ToIntRounded()); // -1.5 → -2(远离零,非 -1)
            Assert.Equal(0, Fp32.FromRaw(1).ToIntRounded());
            Assert.Equal(0, Fp32.FromRaw(-1).ToIntRounded());       // -0.000015 → 0(不是 -1)
            Assert.Equal(-1, Fp32.FromInt(-1).ToIntRounded());      // 整数负数不能被多舍一次
            Assert.Equal(0, Fp32.FromDecimal(-0.4m).ToIntRounded()); // -0.4 → 0
            Assert.Equal(-1, Fp32.FromDecimal(-0.6m).ToIntRounded()); // -0.6 → -1
        }

        [Fact]
        public void 取整转换_Floor与Ceil()
        {
            Fp32 v = Fp32.FromRatio(3, 2);    // 1.5
            Assert.Equal(1, v.ToIntFloor());
            Assert.Equal(2, v.ToIntCeil());
            Fp32 n = Fp32.FromRatio(-3, 2);   // -1.5
            Assert.Equal(-2, n.ToIntFloor());
            Assert.Equal(-1, n.ToIntCeil());
            Assert.Equal(-32768, Fp32.MinValue.ToIntCeil()); // MinValue 取负必须走 long,不能 int 回绕
        }

        // ==================== 工具与比较 ====================

        [Fact]
        public void MinMaxAbsClamp()
        {
            Assert.Equal(Fp32.Half, Fp32.Min(Fp32.Half, Fp32.One));
            Assert.Equal(Fp32.One, Fp32.Max(Fp32.Half, Fp32.One));
            Assert.Equal(Fp32.Half, Fp32.Abs(-Fp32.Half));
            Assert.Equal(Fp32.Half, Fp32.Clamp(Fp32.Half, Fp32.Zero, Fp32.One));
            Assert.Equal(Fp32.One, Fp32.Clamp(Fp32.FromInt(5), Fp32.Zero, Fp32.One));
            Assert.Throws<SimException>(() => Fp32.Abs(Fp32.MinValue));
            Assert.Throws<SimException>(() => Fp32.Clamp(Fp32.Zero, Fp32.One, Fp32.Half)); // 区间倒置
        }

        [Fact]
        public void 比较运算()
        {
            Fp32 half = Fp32.Half;
            Fp32 sameHalf = Fp32.Half; // 独立局部量:刻意验证自比较(而非比较到别的值)
            Assert.True(Fp32.Half < Fp32.One);
            Assert.True(half <= sameHalf);
            Assert.True(Fp32.One > Fp32.Half);
            Assert.True(half >= sameHalf);
            Assert.True(Fp32.Half == Fp32.FromRatio(1, 2));
            Assert.True(Fp32.Half != Fp32.One);
            Assert.Equal(Fp32.Half.Raw, Fp32.Half.GetHashCode());
            Assert.Equal(0, Fp32.Half.CompareTo(Fp32.Half));
            Assert.True(Fp32.FromInt(-1).CompareTo(Fp32.Zero) < 0);
        }

        [Fact]
        public void 加法结合律黄金值()
        {
            // (1/3 + 1/3) + 1/3 与 1 的差是固定舍入结果(21845×2+21845 = 65535 ≠ 65536)
            Fp32 third = Fp32.FromRatio(1, 3);
            Assert.Equal(65535, (third + third + third).Raw); // 逐位固定,不是 65536
            Assert.Equal(65535, (third * Fp32.FromInt(3)).Raw); // 乘法路径同样:21845×3 = 65535,无小数位舍入
        }
    }
}
