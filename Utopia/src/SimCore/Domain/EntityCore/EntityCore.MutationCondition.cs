using System;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;

namespace SimCore.Domain.EntityCore
{
    /// <summary>
    /// B5-c 变异条件效果:hp_below_percent 阈值跨入时挂上 stat_effects,
    /// 跨出时按来源整组回滚。条件状态为派生数据,不单独存档(读档按 HP 重建)。
    /// </summary>
    public sealed partial class EntityCore
    {
        /// <summary>该变异是否带条件(threshold 输出 0-100;false = 无条件/未知)。</summary>
        private bool IsConditionalMutation(ushort mutationId, out int hpBelowPercent)
        {
            if (_content.TryGetMutation(mutationId, out MutationDto dto) && dto.HpBelowPercent > 0)
            {
                hpBelowPercent = dto.HpBelowPercent;
                return true;
            }
            hpBelowPercent = 0;
            return false;
        }

        /// <summary>当前生命百分比是否严格低于阈值(整数比较,无浮点)。</summary>
        private bool ConditionSatisfied(EntityId id, EntityState state, int hpBelowPercent)
        {
            if (!_world.Has<CompStats>(id)) return false;
            int maxRaw = state.Compiled[(int)StatKey.MaxHp];
            if (maxRaw <= 0) return false;
            ref CompStats stats = ref _world.Get<CompStats>(id);
            return (long)stats.Hp.Raw * 100 < (long)maxRaw * hpBelowPercent;
        }

        private static bool IsActiveConditional(EntityState state, ushort mutationId)
        {
            for (int i = 0; i < state.ActiveConditionalMutations.Count; i++)
                if (state.ActiveConditionalMutations[i] == mutationId) return true;
            return false;
        }

        private static void ForgetActiveConditional(EntityState state, ushort mutationId)
        {
            for (int i = state.ActiveConditionalMutations.Count - 1; i >= 0; i--)
                if (state.ActiveConditionalMutations[i] == mutationId)
                    state.ActiveConditionalMutations.RemoveAt(i);
        }

        /// <summary>应用某变异的 stat_effects(来源 = MutationSourceRef,便于整组回滚)。</summary>
        private void ApplyMutationStatEffects(EntityId target, ushort mutationId)
        {
            Span<StatModifier> statMods = stackalloc StatModifier[8];
            Span<uint> passiveRefs = stackalloc uint[4];
            (int sm, int _pr) = MutationTable.Describe(mutationId, _content, statMods, passiveRefs);
            for (int i = 0; i < sm; i++)
            {
                var attr = new AttrChangePayload(statMods[i].StatKey,
                    statMods[i].Mode == StatMode.Add ? StatModes.Add : StatModes.Mult,
                    statMods[i].Value, 0, MutationSourceRef(mutationId));
                uint ah = _arena.Alloc(attr);
                _bus.Publish(SimEvent.Directed(EventIds.AttributeChangeRequest, target, default, Fp32.Zero, ah));
            }
        }

        /// <summary>按来源回滚某变异的全部属性修正(未激活时为空操作)。</summary>
        private void RemoveMutationStatEffects(EntityId target, ushort mutationId)
        {
            var remove = new AttrChangePayload(0, StatModes.RemoveSource, Fp32.Zero, 0, MutationSourceRef(mutationId));
            uint rh = _arena.Alloc(remove);
            _bus.Publish(SimEvent.Directed(EventIds.AttributeChangeRequest, target, default, Fp32.Zero, rh));
        }

        /// <summary>单个变异跨阈值判定:满足且未激活 → 挂上;不满足且已激活 → 回滚。</summary>
        private void EvaluateMutationCondition(EntityId target, EntityState state, ushort mutationId)
        {
            if (!IsConditionalMutation(mutationId, out int threshold)) return;
            bool shouldBeActive = ConditionSatisfied(target, state, threshold);
            bool active = IsActiveConditional(state, mutationId);
            if (shouldBeActive == active) return;

            if (shouldBeActive)
            {
                state.ActiveConditionalMutations.Add(mutationId);
                ApplyMutationStatEffects(target, mutationId);
            }
            else
            {
                ForgetActiveConditional(state, mutationId);
                RemoveMutationStatEffects(target, mutationId);
            }
        }

        /// <summary>评估实体持有的全部条件变异。</summary>
        private void EvaluateMutationConditions(EntityId target, EntityState state)
        {
            if (state.Dead || !state.HasConditionalMutation) return;
            for (int i = 0; i < state.Mutations.Count; i++)
                EvaluateMutationCondition(target, state, state.Mutations[i]);
        }

        /// <summary>
        /// 0x100 血量结算后判定:只在最外层血量事务执行。
        /// 伤害级联内的 on_damaged 自愈是同一事务的后续修正,不能把刚刚跨入的状态立刻翻回去
        /// (否则人类「背水」被动治愈 8 点就会吃掉低血加成)。
        /// </summary>
        private void EvaluateMutationConditionsAfterHpChange(EntityId target, EntityState state)
        {
            if (_bus.Depth > 1) return;
            EvaluateMutationConditions(target, state);
        }

        /// <summary>治疗/等级变化等移除变异时同步清理条件状态(避免再次获得时误判为已激活)。</summary>
        private void ForgetConditionalMutation(EntityState state, ushort mutationId)
        {
            ForgetActiveConditional(state, mutationId);
            state.HasConditionalMutation = false;
            for (int i = 0; i < state.Mutations.Count; i++)
            {
                if (!IsConditionalMutation(state.Mutations[i], out _)) continue;
                state.HasConditionalMutation = true;
                return;
            }
        }

        /// <summary>
        /// 读档重建:加成是否生效已由存档中的永久修正(来源 = MutationSourceRef)表达,
        /// 这里只把内存态 active 列表按来源还原,不重算百分比、不重复挂修正。
        /// </summary>
        private void RestoreConditionalStateForLoad(EntityState state)
        {
            state.ActiveConditionalMutations.Clear();
            state.HasConditionalMutation = false;
            for (int i = 0; i < state.Mutations.Count; i++)
            {
                ushort mutationId = state.Mutations[i];
                if (!IsConditionalMutation(mutationId, out _)) continue;
                state.HasConditionalMutation = true;
                if (HasPermanentModsFrom(state, MutationSourceRef(mutationId)))
                    state.ActiveConditionalMutations.Add(mutationId);
            }
        }

        private static bool HasPermanentModsFrom(EntityState state, uint sourceRef)
        {
            if (state.PermanentMods == null) return false;
            for (int i = 0; i < state.PermanentMods.Count; i++)
                if (state.PermanentMods[i].SourceRef == sourceRef) return true;
            return false;
        }
    }
}
