using System;
using SimCore.Components;

namespace SimCore.Content
{
    /// <summary>
    /// 难度出身门槛(纯函数,SimHost 与测试共用):判断种族/职业强度档是否被难度允许,
    /// 并遍历 player_selectable 找第一个合法项(句柄升序)。不依赖 SimCore 运行态。
    /// </summary>
    public static class DifficultyGate
    {
        /// <summary>种族强度档是否被该难度允许。</summary>
        public static bool AllowsRace(in DifficultyDto diff, in RaceDto race)
            => diff.Allows(race.Tier);

        /// <summary>职业强度档是否被该难度允许。</summary>
        public static bool AllowsClass(in DifficultyDto diff, in ClassDto cls)
            => diff.Allows(cls.Tier);

        /// <summary>D.2:种族是否带生存免疫特殊技能(按效果属性判定,不匹配技能 ID)。</summary>
        public static bool HasSurvivalImmunity(IContent content, in RaceDto race)
        {
            ReadOnlySpan<ushort> skills = race.InitialSkills;
            for (int i = 0; i < skills.Length; i++)
            {
                if (!content.TryGetSkill(skills[i], out SkillDto dto)) continue;
                for (int e = 0; e < dto.Effects.Length; e++)
                {
                    EffectSpec effect = dto.Effects[e];
                    if (effect.Primitive != EffectPrimitive.StatAdd) continue;
                    if (effect.StatKey == (ushort)StatKey.HungerImmunity
                        || effect.StatKey == (ushort)StatKey.ThirstImmunity
                        || effect.StatKey == (ushort)StatKey.DiseaseImmunity
                        || effect.StatKey == (ushort)StatKey.ColdImmunity
                        || effect.StatKey == (ushort)StatKey.HeatImmunity)
                        return true;
                }
            }
            return false;
        }

        /// <summary>第一个被允许的玩家可选种族(句柄升序;噩梦跳过免疫种族;0 = 无)。</summary>
        public static ushort FirstAllowedRace(IContent content, in DifficultyDto diff)
        {
            for (ushort h = 1; content.TryGetRace(h, out RaceDto race); h++)
            {
                if (!race.PlayerSelectable || !AllowsRace(diff, race)) continue;
                if (diff.Ironman && HasSurvivalImmunity(content, in race)) continue;
                return h;
            }
            return 0;
        }

        /// <summary>第一个被允许的玩家可选职业(句柄升序;0 = 无)。</summary>
        public static ushort FirstAllowedClass(IContent content, in DifficultyDto diff)
        {
            for (ushort h = 1; content.TryGetClass(h, out ClassDto cls); h++)
                if (cls.PlayerSelectable && AllowsClass(diff, cls)) return h;
            return 0;
        }
    }
}
