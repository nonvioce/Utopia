using System;
using SimCore.Content;
using SimCore.Infra;

namespace SimCore.Mech
{
    /// <summary>
    /// 变异抽取上下文(03 §3.15 MutationContext):按类别过滤的条件输入。
    /// ParentMutations 为双亲已变异句柄集合(heredity 继承判定);DrugItemId 为触发药物句柄(drug 途径)。
    /// </summary>
    public readonly struct MutationContext
    {
        /// <summary>物种基因表句柄(预留:物种限制条件)。</summary>
        public readonly ushort GeneTableId;
        /// <summary>群系句柄(env 途径条件)。</summary>
        public readonly ushort BiomeRef;
        /// <summary>等级(条件用)。</summary>
        public readonly int Level;
        /// <summary>双亲已变异集合(heredity;可为空)。</summary>
        public readonly ushort[]? ParentMutations;
        /// <summary>触发药物句柄(drug 途径;0 = 无药物)。</summary>
        public readonly ushort DrugItemId;
        /// <summary>已持有的变异集合(去重;可为空)。</summary>
        public readonly ushort[]? ExistingMutations;

        public MutationContext(ushort geneTableId, ushort biomeRef, int level,
            ushort[]? parentMutations, ushort drugItemId, ushort[]? existingMutations)
        {
            GeneTableId = geneTableId;
            BiomeRef = biomeRef;
            Level = level;
            ParentMutations = parentMutations;
            DrugItemId = drugItemId;
            ExistingMutations = existingMutations;
        }
    }

    /// <summary>
    /// MutationTable(03 §3.15):四类变异来源的加权抽取、效果描述与治疗道具反查。
    ///
    /// <para>每类一张加权表(mutationId/weight),按表行序过滤条件后累加,一次 NextInt(0,total)
    /// 定位(03 §3.15 算法);total=0 → null 且不消耗随机数(调用方契约)。</para>
    ///
    /// <para><b>heredity 语义</b>(内容设计 4.6):双亲已变异集合去重后按数组序逐个
    /// NextChance(heredity_prob),命中即继承;全未命中再走随机表(random 类)。</para>
    ///
    /// <para>本模块只产描述(变异句柄 + 属性修正 + 被动引用);应用由 EntityCore 经
    /// 0x101/0x103 落地(04 §4.2 订阅 0x10C 链路)。需要代码的特殊变异受"≤5/里程碑"约束。</para>
    /// </summary>
    public static class MutationTable
    {
        /// <summary>
        /// 变异抽取:按 category 过滤变异表,排除已持有集合,按行序累计权重一次抽取。
        /// 返回变异句柄;无可用变异返回 0(不消耗随机数——total=0 时直接返回)。
        /// </summary>
        public static ushort RollMutation(ref RngStream rng, MutationCategory category, in MutationContext ctx, IContent content)
            => RollCore(ref rng, category, in ctx, content);

        /// <summary>
        /// 变异物食用(B5-a):全表加权抽取,不限 trigger_category;排除已持有。
        /// 与 <see cref="RollMutation"/> 同一行序与随机消耗规则。
        /// </summary>
        public static ushort RollWeighted(ref RngStream rng, in MutationContext ctx, IContent content)
            => RollCore(ref rng, null, in ctx, content);

        private static ushort RollCore(ref RngStream rng, MutationCategory? category,
            in MutationContext ctx, IContent content)
        {
            // 1. 累计有效权重(排除已持有;drug 途径要求携带药物)
            int total = 0;
            // 变异句柄允许稀疏:不能以 TryGetMutation 失败作为遍历终止条件。
            for (ushort h = 1; h < 256; h++)
            {
                if (!content.TryGetMutation(h, out MutationDto m) || !Eligible(in m, category, in ctx, h)) continue;
                total += m.Weight;
            }
            if (total <= 0) return 0; // 无可用变异:不消耗随机数(03 §3.15 边界规则)

            // 2. 一次抽取定位(同一行序遍历,确定性)
            int roll = rng.NextInt(0, total);
            int cum = 0;
            for (ushort h = 1; h < 256; h++)
            {
                if (!content.TryGetMutation(h, out MutationDto m) || !Eligible(in m, category, in ctx, h)) continue;
                cum += m.Weight;
                if (roll < cum) return h;
            }
            return 0; // 不可达(权重守恒)
        }

        /// <summary>该行是否进入本次抽取表(category=null 表示不限类别)。</summary>
        private static bool Eligible(in MutationDto m, MutationCategory? category,
            in MutationContext ctx, ushort h)
        {
            if (m.Weight <= 0) return false;
            if (category.HasValue && m.Category != category.Value) return false;
            if (category == MutationCategory.Drug && ctx.DrugItemId == 0) return false;
            return !Contains(ctx.ExistingMutations, h);
        }

        /// <summary>
        /// 遗传继承(heredity 途径,03 §3.15):双亲已变异集合去重后按数组序逐个
        /// NextChance(heredity_prob),命中即继承;全未命中再走 random 类随机表。
        /// 只取第一条结果(首个命中或随机表兜底)。
        /// </summary>
        public static ushort RollHeredity(ref RngStream rng, in MutationContext ctx, IContent content)
        {
            Span<ushort> rolled = stackalloc ushort[MaxHeredityResults];
            int count = RollHeredityAll(ref rng, in ctx, content, rolled);
            return count == 0 ? (ushort)0 : rolled[0];
        }

        /// <summary>一次遗传判定最多产出的结果数(父代变异去重后上限按变异表句柄空间取小值)。</summary>
        public const int MaxHeredityResults = 16;

        /// <summary>
        /// 遗传继承·多结果(B5-h):双亲已变异集合去重(保留首次出现序)后,<b>每条</b>变异按自身
        /// heredity_prob 独立 NextChance,命中即列入结果;互不影响(同名不叠加、不同名各自掷)。
        /// 全部未命中再走 random 类随机表兜底(与 <see cref="RollHeredity"/> 同一契约)。
        /// 返回写入 results 的条数(超出容量部分丢弃)。
        /// </summary>
        public static int RollHeredityAll(ref RngStream rng, in MutationContext ctx, IContent content,
            Span<ushort> results)
        {
            int count = 0;
            if (ctx.ParentMutations != null)
            {
                ReadOnlySpan<ushort> parents = ctx.ParentMutations;
                for (int i = 0; i < parents.Length; i++)
                {
                    ushort h = parents[i];
                    if (Contains(parents.Slice(0, i), h)) continue; // 同名变异只掷一次
                    if (Contains(ctx.ExistingMutations, h)) continue;
                    if (!content.TryGetMutation(h, out MutationDto m)) continue;
                    if (m.HeredityProb.Raw <= 0) continue;
                    if (!rng.NextChance(m.HeredityProb.Raw, Fp32.OneRaw)) continue;
                    if (count < results.Length) results[count] = h;
                    count++;
                }
            }
            if (count > 0) return Math.Min(count, results.Length);

            ushort fallback = RollMutation(ref rng, MutationCategory.Random, in ctx, content);
            if (fallback == 0 || results.Length == 0) return 0;
            results[0] = fallback;
            return 1;
        }

        /// <summary>治疗道具反查:返回该变异的治疗道具句柄(0 = 不可治)。</summary>
        public static bool TryGetCure(ushort mutationId, IContent content, out ushort cureItemId)
        {
            if (content.TryGetMutation(mutationId, out MutationDto m))
            {
                cureItemId = m.CureItemId;
                return cureItemId != 0;
            }
            cureItemId = 0;
            return false;
        }

        /// <summary>
        /// 变异效果描述:输出属性修正(行序)与被动引用(行序);返回(修正数, 被动数)。
        /// 应用方(EntityCore)据此发 0x101/0x103。
        /// </summary>
        public static (int StatMods, int Passives) Describe(ushort mutationId, IContent content,
            Span<StatModifier> statMods, Span<uint> passiveRefs)
        {
            if (!content.TryGetMutation(mutationId, out MutationDto m)) return (0, 0);
            int sm = 0;
            for (int i = 0; i < m.StatEffects.Length && sm < statMods.Length; i++)
                statMods[sm++] = m.StatEffects[i];
            int pr = 0;
            for (int i = 0; i < m.Passives.Length && pr < passiveRefs.Length; i++)
                passiveRefs[pr++] = m.Passives[i];
            return (sm, pr);
        }

        private static bool Contains(ushort[]? array, ushort value)
            => array != null && Contains(array.AsSpan(), value);

        private static bool Contains(ReadOnlySpan<ushort> span, ushort value)
        {
            for (int i = 0; i < span.Length; i++)
                if (span[i] == value) return true;
            return false;
        }
    }
}
