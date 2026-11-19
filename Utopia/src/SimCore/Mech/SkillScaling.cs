using System;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;

namespace SimCore.Mech
{
    /// <summary>
    /// 技能等级数值缩放(设计 09 §3.3.3):所有等级数值都以“1 级 = 1.0 倍”为基准，
    /// 由 <see cref="SkillDto.LevelFactor"/> 给出倍率，本类把倍率应用到效果值。
    ///
    /// <para><b>缩放语义</b>：加法类效果线性放大；乘法类效果放大“偏离 1 的幅度”
    /// （0.92 → 1-(1-0.92)×2 = 0.84；1.10 → 1+(1.10-1)×2 = 1.20），避免把减益/增益方向弄反；
    /// 概率夹取到 0..1；持续时间不缩放；<c>skill_max_level_bonus</c> 不缩放（防循环依赖）。</para>
    /// </summary>
    public static class SkillScaling
    {
        /// <summary>按等级缩放单条效果(递归子效果)。</summary>
        public static EffectSpec Scale(in EffectSpec spec, Fp32 factor)
        {
            if (factor.Raw == Fp32.OneRaw) return spec;

            Fp32 value = ScaleValue(spec.Primitive, spec.StatKey, spec.Value, factor);
            EffectSpec[]? children = spec.Children;
            if (children != null && children.Length > 0)
            {
                children = new EffectSpec[children.Length];
                for (int i = 0; i < spec.Children!.Length; i++)
                    children[i] = Scale(in spec.Children[i], factor);
            }
            return new EffectSpec(spec.Primitive, value, spec.RefId, spec.StatKey,
                spec.DurationTicks, spec.DamageType, children);
        }

        /// <summary>按等级缩放整组效果。</summary>
        public static EffectSpec[] ScaleAll(EffectSpec[] effects, Fp32 factor)
        {
            if (factor.Raw == Fp32.OneRaw) return effects;
            var scaled = new EffectSpec[effects.Length];
            for (int i = 0; i < effects.Length; i++) scaled[i] = Scale(in effects[i], factor);
            return scaled;
        }

        private static Fp32 ScaleValue(EffectPrimitive primitive, ushort statKey, Fp32 value, Fp32 factor)
        {
            // 技能上限加成不参与等级缩放:否则“加等级上限的技能”会被自身等级递归放大。
            if (statKey == (ushort)StatKey.SkillMaxLevelBonus) return value;

            switch (primitive)
            {
                case EffectPrimitive.StatMult:
                case EffectPrimitive.DamageMod:
                case EffectPrimitive.CooldownReduce:
                case EffectPrimitive.CostMod:
                case EffectPrimitive.ExpMod:
                case EffectPrimitive.AttackSpeedMod:
                {
                    // 乘法类:放大偏离 1 的幅度。
                    Fp32 delta = value - Fp32.One;
                    return Fp32.One + delta * factor;
                }
                case EffectPrimitive.Chance:
                {
                    Fp32 scaled = value * factor;
                    return Fp32.Clamp(scaled, Fp32.Zero, Fp32.One);
                }
                case EffectPrimitive.FlagSet:
                case EffectPrimitive.GrantSkill:
                    return value; // 布尔/引用类不缩放
                default:
                    return value * factor;
            }
        }
    }
}
