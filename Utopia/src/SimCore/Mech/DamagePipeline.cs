using System;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;

namespace SimCore.Mech
{
    /// <summary>伤害类型(03 §3.5 阶段 1;类型修正表下标)。</summary>
    public static class DamageType
    {
        /// <summary>物理:受护甲减免。</summary>
        public const byte Physical = 0;

        /// <summary>法术:受抗性减免。</summary>
        public const byte Magic = 1;

        /// <summary>真实:跳过抗性与类型修正。</summary>
        public const byte True = 2;
    }

    /// <summary>
    /// 属性块视图(03 §3.5 补充定义):DamagePipeline 需要的攻防派生属性切片。
    /// 由 EntityCore 从 CompStatBlock 编译产物投影。
    /// </summary>
    public readonly struct StatBlockView
    {
        /// <summary>护甲(物理减免)。</summary>
        public readonly Fp32 Armor;
        /// <summary>抗性(法术减免)。</summary>
        public readonly Fp32 Resist;
        /// <summary>吸血率(0..1)。</summary>
        public readonly Fp32 Lifesteal;
        /// <summary>反弹率(0..1)。</summary>
        public readonly Fp32 Reflect;
        /// <summary>伤害输出修正(乘法,1 = 不变)。</summary>
        public readonly Fp32 DamageOut;

        public StatBlockView(Fp32 armor, Fp32 resist, Fp32 lifesteal, Fp32 reflect, Fp32 damageOut)
        {
            Armor = armor;
            Resist = resist;
            Lifesteal = lifesteal;
            Reflect = reflect;
            DamageOut = damageOut;
        }
    }

    /// <summary>单次伤害的管线输入(03 §3.5 补充定义)。</summary>
    public readonly ref struct DamageInput
    {
        /// <summary>伤害类型(<see cref="DamageType"/>)。</summary>
        public readonly byte Type;
        /// <summary>原始伤害(暴击倍率已由 CombatCore 计入)。</summary>
        public readonly Fp32 Raw;
        /// <summary>攻击方属性视图。</summary>
        public readonly StatBlockView Attacker;
        /// <summary>防御方属性视图。</summary>
        public readonly StatBlockView Defender;
        /// <summary>防御方状态栈(护盾池按行序读取)。</summary>
        public readonly ReadOnlySpan<StatusEntry> DefenderStatuses;
        /// <summary>防御方标签(类型修正表下标,M0 恒 0)。</summary>
        public readonly ushort DefenderTag;

        public DamageInput(byte type, Fp32 raw, StatBlockView attacker, StatBlockView defender,
            ReadOnlySpan<StatusEntry> defenderStatuses, ushort defenderTag)
        {
            // 注意:attacker/defender 按值传入——DamageInput 是含 Span 的 ref struct,
            // in 传参会把局部变量的引用卷进逃逸分析(CS8168),按值拷贝 20 字节没有成本。
            Type = type;
            Raw = raw;
            Attacker = attacker;
            Defender = defender;
            DefenderStatuses = defenderStatuses;
            DefenderTag = defenderTag;
        }
    }

    /// <summary>结算结果(03 §3.5 补充定义)。</summary>
    public readonly struct DamageResult
    {
        /// <summary>最终伤害(护盾/抗性/修正后,可负 = 治疗)。</summary>
        public readonly Fp32 Final;
        /// <summary>被护盾吸收量(≤ 阶段 1 后值)。</summary>
        public readonly Fp32 Absorbed;
        /// <summary>吸血量(= Final × 攻击方吸血率,clamp ≥ 0)。</summary>
        public readonly Fp32 Lifesteal;
        /// <summary>反弹量(= Final × 防御方反弹率,clamp ≥ 0)。</summary>
        public readonly Fp32 Reflect;

        public DamageResult(Fp32 final, Fp32 absorbed, Fp32 lifesteal, Fp32 reflect)
        {
            Final = final;
            Absorbed = absorbed;
            Lifesteal = lifesteal;
            Reflect = reflect;
        }
    }

    /// <summary>
    /// DamagePipeline:单次伤害的纯函数结算(03 §3.5)——抗性 → 护盾 → 类型修正 → 吸血/反弹。
    ///
    /// <para><b>职责边界</b>:纯函数,不发事件、不改组件;CombatCore 以 Final 发 0x100
    /// (负值即治疗由 EntityCore 解释);护盾扣减由 CombatCore 以 0x102 mode=consume 回写;
    /// 暴击倍率已由 CombatCore 计入 Raw,不重复计算。</para>
    ///
    /// <para><b>阶段</b>:
    /// <list type="bullet">
    /// <item>1 抗性:物理 m = raw×100/(100+armor)、法术 raw×100/(100+resist),负抗性按 0;
    ///        armor/resist = 0 走直通分支返回 raw(避免乘除舍入,黄金测试:armor=0 → Final==Raw 逐位);</item>
    /// <item>2 护盾:按状态行序取 shield 池(stacks × ShieldPerStack),absorbed = min(m, pool);</item>
    /// <item>3 类型修正:内容表 typeMultiplier[damageType][defenderTag] 按表行序 Fp32 连乘;</item>
    /// <item>4 吸血/反弹:以最终值为基数,clamp ≥ 0。</item>
    /// </list></para>
    ///
    /// <para>溢出纪律:checked 语义,任何溢出抛 <see cref="SimException"/>(Fp32 运算符自带)。</para>
    /// </summary>
    public static class DamagePipeline
    {
        /// <summary>结算一次伤害。</summary>
        public static DamageResult Resolve(in DamageInput input, in IContent content)
        {
            // ==================== 阶段 1:输出修正 + 抗性 ====================
            // damage_out 是攻击方输出倍率(1 = 不变),先于防御方减伤生效。
            Fp32 raw = input.Raw * input.Attacker.DamageOut;
            Fp32 afterResist;
            switch (input.Type)
            {
                case DamageType.Physical:
                {
                    Fp32 armor = input.Defender.Armor.Raw < 0 ? Fp32.Zero : input.Defender.Armor; // 负抗性按 0
                    afterResist = armor.Raw == 0
                        ? raw // 直通分支:避免乘除舍入,Final==Raw 逐位
                        : (raw * Fp32.FromInt(100)) / (Fp32.FromInt(100) + armor);
                    break;
                }
                case DamageType.Magic:
                {
                    Fp32 resist = input.Defender.Resist.Raw < 0 ? Fp32.Zero : input.Defender.Resist;
                    afterResist = resist.Raw == 0
                        ? raw
                        : (raw * Fp32.FromInt(100)) / (Fp32.FromInt(100) + resist);
                    break;
                }
                default: // True:跳过抗性
                    afterResist = raw;
                    break;
            }

            // ==================== 阶段 2:护盾池(状态行序) ====================
            Fp32 shieldPool = Fp32.Zero;
            for (int i = 0; i < input.DefenderStatuses.Length; i++)
            {
                StatusEntry entry = input.DefenderStatuses[i];
                if (!content.TryGetStatus(entry.StatusId, out StatusDto dto)) continue;
                if (dto.ShieldPerStack.Raw <= 0) continue;
                shieldPool += dto.ShieldPerStack * Fp32.FromInt(entry.Stacks);
            }
            // 负值 = 治疗:护盾不吸收治疗量,否则会被抹成 0。
            Fp32 absorbed = afterResist.Raw <= 0 ? Fp32.Zero : Fp32.Min(afterResist, shieldPool);
            Fp32 afterShield = afterResist - absorbed;

            // ==================== 阶段 3:类型修正(表行序连乘) ====================
            Fp32 final = input.Type == DamageType.True
                ? afterShield
                : afterShield * content.GetTypeMultiplier(input.Type, input.DefenderTag);

            // ==================== 阶段 4:吸血/反弹(以最终值为基数,clamp ≥ 0) ====================
            Fp32 lifesteal = Fp32.Max(final * input.Attacker.Lifesteal, Fp32.Zero);
            Fp32 reflect = Fp32.Max(final * input.Defender.Reflect, Fp32.Zero);

            return new DamageResult(final, absorbed, lifesteal, reflect);
        }
    }
}
