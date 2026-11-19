using System;
using System.Globalization;

namespace SimCore.Infra
{
    /// <summary>
    /// Fp32:Q16.16 定点数 —— 确定性模拟的分数运算基石(T-05)。
    ///
    /// <para><b>表示</b>:int 底层值 <see cref="Raw"/>,低 16 位为小数位;量程 |v| ≤ 32767.9999847,
    /// 覆盖伤害/价格/成长曲线等全部模拟数值(总量级计数器用 long,不走 Fp32)。</para>
    ///
    /// <para><b>确定性纪律</b>(02 §2.1):
    /// <list type="bullet">
    /// <item>舍入一律 <b>RoundHalfUp</b>(远离零的一半进位)。不采用银行家舍入:不同平台浮点库的
    ///       默认舍入不一致,固定舍入策略是跨平台逐位一致的保证;</item>
    /// <item>算术溢出抛 <see cref="SimException"/>(宁可崩溃不带错,01 §1.11);</item>
    /// <item>不提供与 float/double 的任何转换——SimCore 内浮点关键字由 CI analyzer 禁止;</item>
    /// <item>序列化只存 Raw;JSON 数据表允许 "3.5" 字符串形式,经 <see cref="Parse"/> 用 decimal
    ///       精确解析(十进制解析无二进制误差)。</item>
    /// </list></para>
    /// </summary>
    public readonly struct Fp32 : IEquatable<Fp32>, IComparable<Fp32>
    {
        // ==================== 表示常量 ====================

        /// <summary>小数位数(16)。</summary>
        public const int FractionBits = 16;

        /// <summary>数值 1 的 Raw 表示(1 &lt;&lt; 16 = 65536)。</summary>
        public const int OneRaw = 1 << FractionBits;

        /// <summary>数值 0.5 的 Raw 表示(32768),舍入阈值。</summary>
        public const int HalfRaw = OneRaw >> 1;

        /// <summary>最大值 ≈ 32767.9999847。</summary>
        public const int MaxRaw = int.MaxValue;

        /// <summary>最小值 = -32768。</summary>
        public const int MinRaw = int.MinValue;

        /// <summary>数值 0。</summary>
        public static readonly Fp32 Zero = new Fp32(0);

        /// <summary>数值 1。</summary>
        public static readonly Fp32 One = new Fp32(OneRaw);

        /// <summary>数值 0.5。</summary>
        public static readonly Fp32 Half = new Fp32(HalfRaw);

        /// <summary>量程上界。</summary>
        public static readonly Fp32 MaxValue = new Fp32(MaxRaw);

        /// <summary>量程下界。</summary>
        public static readonly Fp32 MinValue = new Fp32(MinRaw);

        // ==================== 字段与构造 ====================

        /// <summary>底层定点值:真实数值 = Raw / 2^16。公开只读,序列化/快照直接存此字段。</summary>
        public readonly int Raw;

        private Fp32(int raw) { Raw = raw; }

        /// <summary>由底层值直接构造(反序列化入口,不做任何转换)。</summary>
        public static Fp32 FromRaw(int raw) => new Fp32(raw);

        /// <summary>由整数构造,越界抛 <see cref="SimException"/>。</summary>
        public static Fp32 FromInt(int v)
        {
            long scaled = (long)v << FractionBits;
            if (scaled > int.MaxValue || scaled < int.MinValue)
                throw new SimException($"Fp32.FromInt({v}) 超出量程");
            return new Fp32((int)scaled);
        }

        /// <summary>
        /// 由有理数 num/den 构造(02 §2.1:无损、确定性)。den = 0 或结果越界抛 <see cref="SimException"/>。
        /// </summary>
        public static Fp32 FromRatio(int num, int den)
        {
            if (den == 0) throw new SimException("Fp32.FromRatio 分母为零");
            return DivideRoundHalfUp((long)num << FractionBits, den);
        }

        /// <summary>
        /// 由 decimal 精确构造(ContentDB 数据表入口)。decimal 是十进制浮点,
        /// "3.5" 先由 decimal 解析再精确换算为 2^-16 刻度,全程无二进制浮点误差。
        /// </summary>
        public static Fp32 FromDecimal(decimal value)
        {
            // 乘以 2^16 后按 AwayFromZero 取整 = RoundHalfUp(远离零),与全库舍入策略一致
            decimal scaled = value * OneRaw;
            decimal rounded = decimal.Round(scaled, 0, MidpointRounding.AwayFromZero);
            if (rounded > int.MaxValue || rounded < int.MinValue)
                throw new SimException($"Fp32.FromDecimal({value}) 超出量程");
            return new Fp32((int)rounded);
        }

        /// <summary>
        /// 解析 JSON 数据表里的定点数字符串,如 "3.5"、"-0.25"(02 §2.1)。
        /// 非法格式/越界抛 <see cref="SimException"/>(数据表错误按 01 §1.11 启动报错处理)。
        /// </summary>
        public static Fp32 Parse(string text)
        {
            if (!decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal value))
                throw new SimException($"Fp32.Parse 非法格式:\"{text}\"");
            return FromDecimal(value);
        }

        /// <summary>容错解析(内容表可选字段):非法格式返回 false,不抛异常。</summary>
        public static bool TryParse(string text, out Fp32 value)
        {
            if (decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal parsed))
            {
                try
                {
                    value = FromDecimal(parsed);
                    return true;
                }
                catch (SimException)
                {
                }
            }
            value = default;
            return false;
        }

        // ==================== 算术运算符 ====================

        /// <summary>加法:64 位中转检测溢出,溢出抛 <see cref="SimException"/>。</summary>
        public static Fp32 operator +(Fp32 a, Fp32 b)
        {
            long sum = (long)a.Raw + b.Raw;
            if (sum > int.MaxValue || sum < int.MinValue)
                throw new SimException($"Fp32 加法溢出:({a} + {b})");
            return new Fp32((int)sum);
        }

        /// <summary>减法:同加法,溢出抛 <see cref="SimException"/>。</summary>
        public static Fp32 operator -(Fp32 a, Fp32 b)
        {
            long diff = (long)a.Raw - b.Raw;
            if (diff > int.MaxValue || diff < int.MinValue)
                throw new SimException($"Fp32 减法溢出:({a} - {b})");
            return new Fp32((int)diff);
        }

        /// <summary>取负。注意:MinValue(-32768) 无法取负(超出量程),抛 <see cref="SimException"/>。</summary>
        public static Fp32 operator -(Fp32 a)
        {
            if (a.Raw == int.MinValue)
                throw new SimException("Fp32 取负溢出(MinValue)");
            return new Fp32(-a.Raw);
        }

        /// <summary>
        /// 乘法:(long)乘积 &gt;&gt; 16,RoundHalfUp 舍入(02 §2.1)。
        /// 64 位中间量不溢出(|int×int| ≤ 2^62),舍入后越界才抛 <see cref="SimException"/>。
        /// </summary>
        public static Fp32 operator *(Fp32 a, Fp32 b)
        {
            return new Fp32(RoundHalfUp((long)a.Raw * b.Raw));
        }

        /// <summary>
        /// 除法:先左移 16 再除(64 位中间量),RoundHalfUp 舍入(02 §2.1)。
        /// 除数为零抛 <see cref="SimException"/>。
        /// </summary>
        public static Fp32 operator /(Fp32 a, Fp32 b)
        {
            if (b.Raw == 0) throw new SimException("Fp32 除以零");
            return DivideRoundHalfUp((long)a.Raw << FractionBits, b.Raw);
        }

        // ==================== 比较与相等 ====================

        public static bool operator ==(Fp32 a, Fp32 b) => a.Raw == b.Raw;
        public static bool operator !=(Fp32 a, Fp32 b) => a.Raw != b.Raw;
        public static bool operator <(Fp32 a, Fp32 b) => a.Raw < b.Raw;
        public static bool operator <=(Fp32 a, Fp32 b) => a.Raw <= b.Raw;
        public static bool operator >(Fp32 a, Fp32 b) => a.Raw > b.Raw;
        public static bool operator >=(Fp32 a, Fp32 b) => a.Raw >= b.Raw;

        /// <summary>相等 = 底层值逐位相等。</summary>
        public bool Equals(Fp32 other) => Raw == other.Raw;

        public override bool Equals(object? obj) => obj is Fp32 other && Equals(other);

        public override int GetHashCode() => Raw;

        /// <summary>按数值比较(Raw 比较即数值比较,单调)。</summary>
        public int CompareTo(Fp32 other) => Raw.CompareTo(other.Raw);

        // ==================== 静态工具 ====================

        public static Fp32 Min(Fp32 a, Fp32 b) => a.Raw <= b.Raw ? a : b;
        public static Fp32 Max(Fp32 a, Fp32 b) => a.Raw >= b.Raw ? a : b;

        /// <summary>绝对值。MinValue 无正值表示,抛 <see cref="SimException"/>。</summary>
        public static Fp32 Abs(Fp32 a) => a.Raw < 0 ? -a : a;

        /// <summary>区间钳制,min &gt; max 视为调用方逻辑错误,抛 <see cref="SimException"/>。</summary>
        public static Fp32 Clamp(Fp32 value, Fp32 min, Fp32 max)
        {
            if (min.Raw > max.Raw) throw new SimException($"Fp32.Clamp 区间非法:[{min},{max}]");
            if (value.Raw < min.Raw) return min;
            if (value.Raw > max.Raw) return max;
            return value;
        }

        // ==================== 取整转换 ====================

        /// <summary>RoundHalfUp 取整:0.5 → 1、-0.5 → -1、-1.5 → -2(远离零)。</summary>
        public int ToIntRounded()
        {
            long shifted = (long)Raw + (Raw < 0 ? -HalfRaw : HalfRaw);
            // 按符号偏移半值后向零截断;算术右移是 floor,会让负数多舍一次
            // (如 -1.0 → -2、-0.4 → -1),必须用整数除法。
            shifted /= OneRaw;
            if (shifted > int.MaxValue || shifted < int.MinValue)
                throw new SimException("Fp32.ToIntRounded 溢出");
            return (int)shifted;
        }

        /// <summary>向下取整(floor):-1.5 → -2、1.5 → 1。算术右移天然是 floor。</summary>
        public int ToIntFloor() => Raw >> FractionBits;

        /// <summary>向上取整(ceil):-1.5 → -1、1.5 → 2。ceil(x) = -floor(-x)。</summary>
        public int ToIntCeil()
        {
            // 用 long 取负:MinValue(-32768)的 -Raw 会在 int 溢出回绕。
            long shifted = -((-(long)Raw) >> FractionBits);
            if (shifted > int.MaxValue || shifted < int.MinValue)
                throw new SimException("Fp32.ToIntCeil 溢出");
            return (int)shifted;
        }

        // ==================== 文本表示 ====================

        /// <summary>
        /// 确定性十进制文本:RoundHalfUp 到 4 位小数,如 -1.5000。
        /// 只用于日志/调试输出(JSON 序列化走 <see cref="Raw"/>),不参与数值运算。
        /// </summary>
        public override string ToString()
        {
            // 换算为 1/10000 刻度后拆分整数/小数部分,全程整数运算
            long scaled = Raw * 10000L + (Raw < 0 ? -HalfRaw : HalfRaw);
            scaled /= OneRaw;
            bool negative = scaled < 0;
            long mag = negative ? -scaled : scaled;
            long ip = mag / 10000;
            long fp = mag % 10000;
            string text = ip.ToString(CultureInfo.InvariantCulture) + "." + fp.ToString("0000", CultureInfo.InvariantCulture);
            return negative ? "-" + text : text;
        }

        // ==================== 内部舍入工具 ====================

        /// <summary>
        /// 64 位定点乘积 → 32 位,RoundHalfUp(远离零)。
        /// |int32 × int32| ≤ 2^62 &lt; long.MaxValue,故乘积永不溢出;舍入结果越界才抛异常。
        /// </summary>
        private static int RoundHalfUp(long product)
        {
            bool negative = product < 0;
            long mag = negative ? -product : product;      // 安全:2^62 以内
            long quotient = mag >> FractionBits;
            if ((mag & (OneRaw - 1)) >= HalfRaw) quotient++;   // 小数部分 ≥ 0.5 → 进位
            long signed = negative ? -quotient : quotient;
            if (signed > int.MaxValue || signed < int.MinValue)
                throw new SimException("Fp32 乘法舍入后溢出量程");
            return (int)signed;
        }

        /// <summary>
        /// 定点除法核心:numerator(已含 ×2^16 刻度)÷ den,RoundHalfUp。
        /// C# 整数除法向零截断,故按 |余数|×2 ≥ |除数| 判定进位,方向与商的符号一致(远离零)。
        /// </summary>
        private static Fp32 DivideRoundHalfUp(long numerator, int den)
        {
            long quotient = numerator / den;   // 向零截断
            long remainder = numerator % den;
            if (remainder != 0)
            {
                long absRem2 = (remainder < 0 ? -remainder : remainder) * 2;   // ≤ 2^32,long 安全
                long absDen = den < 0 ? -(long)den : (long)den;
                if (absRem2 >= absDen)
                {
                    // 进位方向 = 数学商的方向(远离零)
                    quotient += (numerator < 0) == (den < 0) ? 1 : -1;
                }
            }
            if (quotient > int.MaxValue || quotient < int.MinValue)
                throw new SimException("Fp32 除法结果溢出量程");
            return new Fp32((int)quotient);
        }
    }
}
