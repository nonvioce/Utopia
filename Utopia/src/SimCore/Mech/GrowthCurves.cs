using System;
using SimCore.Content;
using SimCore.Infra;

namespace SimCore.Mech
{
    /// <summary>
    /// 成长曲线参数(03 §3.9 GrowthParams):等级经验曲线的策划书写形式 a·lvl^b+c;
    /// ContentDB 构建期按 curves 表预计算 ExpTable[1..MaxLevel],运行时只查表(零指数运算)。
    /// </summary>
    public readonly struct GrowthParams
    {
        /// <summary>曲线系数 a(书写形式)。</summary>
        public readonly Fp32 A;
        /// <summary>曲线指数 b(书写形式)。</summary>
        public readonly Fp32 B;
        /// <summary>曲线常数 c(书写形式)。</summary>
        public readonly Fp32 C;
        /// <summary>等级上限。</summary>
        public readonly int MaxLevel;
        /// <summary>预计算累计经验表(下标 = 等级,ExpTable[l] = 升到 l 级所需累计经验;构建期产物)。</summary>
        public readonly long[] ExpTable;

        public GrowthParams(Fp32 a, Fp32 b, Fp32 c, int maxLevel, long[] expTable)
        {
            A = a;
            B = b;
            C = c;
            MaxLevel = maxLevel;
            ExpTable = expTable;
        }
    }

    /// <summary>主属性集(03 §3.9 PrimaryStats:力/敏/智/体,DeriveStats 输入)。</summary>
    public readonly struct PrimaryStats
    {
        /// <summary>力量。</summary>
        public readonly Fp32 Str;
        /// <summary>敏捷。</summary>
        public readonly Fp32 Agi;
        /// <summary>智力。</summary>
        public readonly Fp32 Int;
        /// <summary>体质。</summary>
        public readonly Fp32 Vit;

        public PrimaryStats(Fp32 str, Fp32 agi, Fp32 intellect, Fp32 vit)
        {
            Str = str;
            Agi = agi;
            Int = intellect;
            Vit = vit;
        }
    }

    /// <summary>职业成长曲线(03 §3.9 ClassCurve):各派生属性的主属性系数与熟练度系数。</summary>
    public readonly struct ClassCurve
    {
        /// <summary>主属性系数(固定项序 = StatKey 序;行序即契约,禁止重排)。</summary>
        public readonly Fp32[] Coefs;
        /// <summary>熟练度系数(每点熟练度的加成倍率增量)。</summary>
        public readonly Fp32 ProficiencyCoef;

        public ClassCurve(Fp32[] coefs, Fp32 proficiencyCoef)
        {
            Coefs = coefs;
            ProficiencyCoef = proficiencyCoef;
        }
    }

    /// <summary>派生属性输出对(03 §3.9 StatPair:DeriveStats 输出)。</summary>
    public readonly struct StatPair
    {
        /// <summary>属性键。</summary>
        public readonly ushort StatKey;
        /// <summary>基础值(不含被动/装备修正,由 EntityCore 与修饰器栈合并编译)。</summary>
        public readonly Fp32 Value;

        public StatPair(ushort statKey, Fp32 value)
        {
            StatKey = statKey;
            Value = value;
        }
    }

    /// <summary>
    /// GrowthCurves(03 §3.9):等级经验、熟练度档位、主属性→派生属性的纯函数曲线。
    ///
    /// <para>全部纯函数、无状态、无随机:<see cref="ExpForLevel"/>/<see cref="LevelForExp"/>
    /// 只查预计算表;<see cref="ProficiencyTier"/> 线性扫描阈值;<see cref="DeriveStats"/>
    /// 按 class 曲线固定项序"先加后乘"(base + Σcoef×primary 再乘熟练度系数),全 Fp32,
    /// 输出仅基础值——被动/装备修正由 EntityCore 修饰器栈合并(04 §4.2)。</para>
    /// </summary>
    public static class GrowthCurves
    {
        /// <summary>
        /// 升到 level 级所需累计经验(查预计算表;越界 clamp 到表尾)。
        /// 表由 ContentDB 构建期按 curves 表(ExpForLevel 书写形式)生成,运行时零指数运算。
        /// </summary>
        public static long ExpForLevel(int level, in GrowthParams p)
        {
            if (level <= 1) return 0;
            if (p.ExpTable == null || p.ExpTable.Length == 0) return 0;
            int max = Math.Min(p.MaxLevel, p.ExpTable.Length - 1);
            if (level > max) level = max;
            return p.ExpTable[level];
        }

        /// <summary>
        /// 经验 → 等级(对 ExpTable 二分,达到即升级的上界语义;严格递增由校验器保证)。
        /// 返回值 clamp 在 [1, MaxLevel]。
        /// </summary>
        public static int LevelForExp(long exp, in GrowthParams p)
        {
            if (exp < 0) exp = 0;
            if (p.MaxLevel <= 1 || p.ExpTable == null || p.ExpTable.Length < 2) return 1;
            int lo = 1, hi = Math.Min(p.MaxLevel, p.ExpTable.Length - 1);
            while (lo < hi)
            {
                int mid = (lo + hi + 1) >> 1;
                if (p.ExpTable[mid] <= exp) lo = mid;
                else hi = mid - 1;
            }
            return lo;
        }

        /// <summary>
        /// 熟练度档位:thresholds 升序线性扫描,返回满足 points ≥ thresholds[i] 的最大 i(0 起)。
        /// 空表返回 0;熟练度负值按 0。
        /// </summary>
        public static int ProficiencyTier(int points, ReadOnlySpan<int> thresholds)
        {
            int tier = 0;
            for (int i = 0; i < thresholds.Length; i++)
                if (points >= thresholds[i]) tier = i + 1;
            return tier;
        }

        /// <summary>
        /// 主属性 → 派生属性基础值:按 class 曲线固定项序先 base+Σcoef×primary,再乘熟练度系数
        /// (1 + proficiency × coef)。全 Fp32,先加后乘(舍入顺序即契约)。
        /// 输出仅基础值,不含被动/装备修正;调用方保证 outStats 缓冲足够。
        /// </summary>
        public static int DeriveStats(in PrimaryStats primary, int proficiency, in ClassCurve curve, Span<StatPair> outStats)
        {
            int n = Math.Min(curve.Coefs.Length, outStats.Length);
            Fp32 profFactor = Fp32.One + Fp32.FromInt(proficiency) * curve.ProficiencyCoef;
            for (int i = 0; i < n; i++)
            {
                Fp32 value = curve.Coefs[i] * primary.Of(i);
                value *= profFactor;
                outStats[i] = new StatPair((ushort)(i + 1), value); // 键 = 下标+1(StatKey 1 起)
            }
            return n;
        }
    }

    /// <summary>PrimaryStats 下标访问扩展(03 §3.9 固定项序:0 力 / 1 敏 / 2 智 / 3 体)。</summary>
    internal static class PrimaryStatsExtensions
    {
        /// <summary>按固定项序取主属性(0 力 / 1 敏 / 2 智 / 3 体;越界返回 0)。</summary>
        public static Fp32 Of(this PrimaryStats p, int index) => index switch
        {
            0 => p.Str,
            1 => p.Agi,
            2 => p.Int,
            3 => p.Vit,
            _ => Fp32.Zero,
        };
    }
}
