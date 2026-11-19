using System;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;

namespace SimCore.Domain.EntityCore
{
    public sealed partial class EntityCore
    {
        /// <summary>
        /// 静态被动(stat_mod)合并:被动数组行序(优先级,ID 已排序)→ 效果行序。
        /// staticMult 由调用方提供并预填 OneRaw,本方法写入各键乘法修正。
        /// </summary>
        private void AccumulateStaticPassives(EntityId id, ref Span<int> addTotal, Span<int> staticMult)
        {
            Span<int> mult = staticMult;
            ref CompPassives passives = ref _world.Get<CompPassives>(id);
            EntityState state = _states[id];

            // 第一遍:等级上限加成(不缩放,防止“加上限技能被自己等级递归放大”)
            int maxLevelBonus = 0;
            for (int i = 0; i < passives.Count; i++)
            {
                if (!_content.TryGetSkill((ushort)passives.Refs[i], out SkillDto dto)) continue;
                if (dto.Kind == SkillKind.Active || dto.Trigger != TriggerPoint.StatMod) continue;
                for (int e = 0; e < dto.Effects.Length; e++)
                {
                    EffectSpec spec = dto.Effects[e];
                    if (spec.Primitive == EffectPrimitive.StatAdd
                        && spec.StatKey == (ushort)StatKey.SkillMaxLevelBonus)
                        maxLevelBonus += spec.Value.ToIntFloor();
                }
            }
            int maxLevel = Math.Clamp(3 + maxLevelBonus, 3, 6);

            // 第二遍:同 stack_group 只取一个生效(等级最高 → 优先级最高 → 句柄最小)
            Span<bool> skipped = stackalloc bool[passives.Count];
            for (int i = 0; i < passives.Count; i++)
            {
                if (!_content.TryGetSkill((ushort)passives.Refs[i], out SkillDto a)) continue;
                if (a.StackGroup == 0 || a.Kind == SkillKind.Active || a.Trigger != TriggerPoint.StatMod) continue;
                int best = i;
                byte bestLevel = SkillLevelOf(in passives, i, maxLevel);
                int bestPriority = a.Priority;
                for (int j = i + 1; j < passives.Count; j++)
                {
                    if (!_content.TryGetSkill((ushort)passives.Refs[j], out SkillDto b)) continue;
                    if (b.StackGroup != a.StackGroup || b.Kind == SkillKind.Active
                        || b.Trigger != TriggerPoint.StatMod) continue; // 只与其他 stat_mod 被动比较
                    byte level = SkillLevelOf(in passives, j, maxLevel);
                    if (level > bestLevel || (level == bestLevel && b.Priority > bestPriority))
                    {
                        best = j;
                        bestLevel = level;
                        bestPriority = b.Priority;
                    }
                }
                if (best != i) skipped[i] = true;
            }

            ushort flags = 0;
            for (int i = 0; i < passives.Count; i++)
            {
                if (skipped[i]) continue;
                if (!_content.TryGetSkill((ushort)passives.Refs[i], out SkillDto dto)) continue;
                if (dto.Kind == SkillKind.Active || dto.Trigger != TriggerPoint.StatMod) continue;
                byte level = SkillLevelOf(in passives, i, maxLevel);
                Fp32 factor = dto.LevelFactor(level);
                flags |= StaticFlagsOf(dto);
                for (int e = 0; e < dto.Effects.Length; e++)
                {
                    EffectSpec spec = SimCore.Mech.SkillScaling.Scale(in dto.Effects[e], factor);
                    ApplyStaticEffect(spec, addTotal, mult);
                }
            }
            state.SkillFlags = flags;
        }

        /// <summary>有效等级:min(存储等级, 动态上限);0 视为 1。</summary>
        private static byte SkillLevelOf(in CompPassives passives, int index, int maxLevel)
        {
            byte level = passives.Levels[index];
            if (level == 0) level = 1;
            return (byte)Math.Min(level, maxLevel);
        }

        /// <summary>把静态标志位写进 EntityState.SkillFlags(FlagSet 原语 + 技能级 flags)。</summary>
        private static ushort StaticFlagsOf(in SkillDto dto)
        {
            ushort flags = dto.Flags;
            for (int e = 0; e < dto.Effects.Length; e++)
            {
                EffectSpec spec = dto.Effects[e];
                if (spec.Primitive == EffectPrimitive.FlagSet && spec.RefId > 0 && spec.RefId < 16)
                    flags |= (ushort)(1 << spec.RefId);
            }
            return flags;
        }

        private static void ApplyStaticEffect(in EffectSpec spec, Span<int> addTotal, Span<int> mult)
        {
            switch (spec.Primitive)
            {
                case EffectPrimitive.StatAdd:
                    addTotal[spec.StatKey] = CheckedAdd(addTotal[spec.StatKey], spec.Value.Raw, spec.StatKey);
                    break;
                case EffectPrimitive.StatMult:
                    mult[spec.StatKey] = (Fp32.FromRaw(mult[spec.StatKey]) * spec.Value).Raw;
                    break;
                case EffectPrimitive.DamageMod:
                    mult[(int)StatKey.DamageOut] = (Fp32.FromRaw(mult[(int)StatKey.DamageOut]) * spec.Value).Raw;
                    break;
                case EffectPrimitive.CooldownReduce:
                    mult[(int)StatKey.CooldownMult] = (Fp32.FromRaw(mult[(int)StatKey.CooldownMult]) * spec.Value).Raw;
                    break;
                case EffectPrimitive.CostMod:
                    mult[(int)StatKey.CostMult] = (Fp32.FromRaw(mult[(int)StatKey.CostMult]) * spec.Value).Raw;
                    break;
                case EffectPrimitive.DropMod:
                    addTotal[(int)StatKey.DropRate] = CheckedAdd(addTotal[(int)StatKey.DropRate], spec.Value.Raw, (ushort)StatKey.DropRate);
                    break;
                case EffectPrimitive.ExpMod:
                    mult[(int)StatKey.ExpRate] = (Fp32.FromRaw(mult[(int)StatKey.ExpRate]) * spec.Value).Raw;
                    break;
                case EffectPrimitive.Lifesteal:
                    addTotal[(int)StatKey.Lifesteal] = CheckedAdd(addTotal[(int)StatKey.Lifesteal], spec.Value.Raw, (ushort)StatKey.Lifesteal);
                    break;
                case EffectPrimitive.Reflect:
                    addTotal[(int)StatKey.Reflect] = CheckedAdd(addTotal[(int)StatKey.Reflect], spec.Value.Raw, (ushort)StatKey.Reflect);
                    break;
                case EffectPrimitive.CritMod:
                    addTotal[(int)StatKey.CritChance] = CheckedAdd(addTotal[(int)StatKey.CritChance], spec.Value.Raw, (ushort)StatKey.CritChance);
                    break;
                case EffectPrimitive.AttackSpeedMod:
                    mult[(int)StatKey.AttackSpeed] = (Fp32.FromRaw(mult[(int)StatKey.AttackSpeed]) * spec.Value).Raw;
                    break;
                // 其余原语对静态被动非法(ContentDB 校验器已拦截)
            }
        }

    }
}
