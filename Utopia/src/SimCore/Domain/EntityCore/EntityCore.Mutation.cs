using System;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;

namespace SimCore.Domain.EntityCore
{
    public sealed partial class EntityCore : IEntityQuery, IPassiveQuery, Save.ISaveSource
    {
        /// <summary>0x108 订阅:随机变异触发(内容设计 4.6 随机事件途径;概率 1/400,可调)。</summary>
        public void OnEntityDamagedForMutation(in SimEvent ev)
        {
            if (!ev.Target.IsValid || !_states.TryGetValue(ev.Target, out EntityState? state) || state.Dead) return;
            ref RngStream mutationRng = ref RngOf(ev.Target, RngSalts.Mutation);
            if (!mutationRng.NextChance(1, 400)) return;
            var ctx = new MutationContext(state.RaceRef, 0, state.Level, null, 0, state.Mutations.ToArray());
            ushort mutation = MutationTable.RollMutation(ref mutationRng, MutationCategory.Random, in ctx, _content);
            if (mutation == 0) return;
            ApplyMutation(ev.Target, state, mutation, 0, 0);
        }

        /// <summary>变异属性修正的来源标签(高位标记,避免与装备物品句柄冲突)。</summary>
        private static uint MutationSourceRef(ushort mutationId) => 0x8000_0000u | mutationId;

        /// <summary>变异落地:属性效应 → 0x101;被动 → 0x103;0x10C 事实(03 §3.15)。</summary>
        private void ApplyMutation(EntityId target, EntityState state, ushort mutationId, byte source, ushort slot)
        {
            if (state.Mutations.Contains(mutationId)) return; // 同一变异不重复获得
            state.Mutations.Add(mutationId);
            state.MutationSources.Add(source);

            // B5-c:带条件的变异属性效应不立即生效,由 EvaluateMutationCondition 按血量挂/撤。
            bool conditional = IsConditionalMutation(mutationId, out _);
            if (conditional)
                state.HasConditionalMutation = true;
            else
                ApplyMutationStatEffects(target, mutationId);
            ApplyMutationPassives(target, mutationId);

            var payload = new MutationPayload(mutationId, source, slot);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Broadcast(EventIds.MutationGained, target, default, Fp32.FromInt(mutationId), h));

            if (conditional)
                EvaluateMutationCondition(target, state, mutationId);
        }

        /// <summary>变异承载的被动(无条件生效;B5-c 条件只约束 stat_effects)。</summary>
        private void ApplyMutationPassives(EntityId target, ushort mutationId)
        {
            Span<StatModifier> statMods = stackalloc StatModifier[8];
            Span<uint> passiveRefs = stackalloc uint[4];
            (_, int pr) = MutationTable.Describe(mutationId, _content, statMods, passiveRefs);
            for (int i = 0; i < pr; i++)
            {
                var passive = new PassiveChangePayload(passiveRefs[i], 0, (byte)PassiveSourceKind.Mutation);
                uint ph = _arena.Alloc(passive);
                _bus.Publish(SimEvent.Directed(EventIds.PassiveChangeRequest, target, default, Fp32.Zero, ph));
            }
        }

        /// <summary>
        /// 0x106 MutationChangeRequest(M4):Grant = 直接授予(药物/环境/调试);
        /// Cure = 按药物句柄移除第一条可治变异,回滚属性来源修正与被动,发 0x107。
        /// </summary>
        public void OnMutationChangeRequest(in SimEvent ev)
        {
            EntityId target = ev.Target;
            if (!target.IsValid || !_states.TryGetValue(target, out EntityState? state) || state.Dead) return;
            var payload = _arena.GetRef<MutationChangePayload>(ev.Payload);
            if (payload.Mode == MutationModes.Grant)
            {
                if (payload.MutationRef == 0 || !_content.TryGetMutation(payload.MutationRef, out _)) return;
                ApplyMutation(target, state, payload.MutationRef, payload.Source, 0);
                return;
            }
            if (payload.Mode == MutationModes.Cure)
                CureMutation(target, state, payload.ItemRef);
        }

        private void CureMutation(EntityId target, EntityState state, ushort itemRef)
        {
            if (itemRef == 0) return;
            ushort cured = 0;
            for (int i = 0; i < state.Mutations.Count; i++)
            {
                if (MutationTable.TryGetCure(state.Mutations[i], _content, out ushort cureItem)
                    && cureItem == itemRef)
                {
                    cured = state.Mutations[i];
                    state.Mutations.RemoveAt(i);
                    if (i < state.MutationSources.Count) state.MutationSources.RemoveAt(i);
                    break;
                }
            }
            if (cured == 0) return;

            ForgetConditionalMutation(state, cured); // B5-c:清理激活态,避免再次获得时误判

            // 回滚该变异的属性修正(按来源)与被动。
            var remove = new AttrChangePayload(0, StatModes.RemoveSource, Fp32.Zero, 0, MutationSourceRef(cured));
            uint rh = _arena.Alloc(remove);
            _bus.Publish(SimEvent.Directed(EventIds.AttributeChangeRequest, target, default, Fp32.Zero, rh));

            Span<uint> passiveRefs = stackalloc uint[4];
            Span<StatModifier> statMods = stackalloc StatModifier[8];
            var (_, pr) = MutationTable.Describe(cured, _content, statMods, passiveRefs);
            for (int i = 0; i < pr; i++)
            {
                var passive = new PassiveChangePayload(passiveRefs[i], 1, (byte)PassiveSourceKind.Mutation);
                uint ph = _arena.Alloc(passive);
                _bus.Publish(SimEvent.Directed(EventIds.PassiveChangeRequest, target, default, Fp32.Zero, ph));
            }

            _bus.Publish(SimEvent.Broadcast(EventIds.MutationCured, target, default, Fp32.FromInt(cured), 0));
        }

        /// <summary>当前变异只读视图(B5-b):顺序 = 获得顺序;无变异 = 空数组。</summary>
        public MutationView[] MutationViewsOf(EntityId id)
        {
            if (!_states.TryGetValue(id, out EntityState? state) || state.Mutations.Count == 0)
                return Array.Empty<MutationView>();

            var views = new MutationView[state.Mutations.Count];
            for (int i = 0; i < views.Length; i++)
            {
                ushort mutation = state.Mutations[i];
                _content.TryGetMutation(mutation, out MutationDto dto);
                byte source = i < state.MutationSources.Count ? state.MutationSources[i] : (byte)0;
                views[i] = new MutationView(mutation, dto.StringId, dto.Name, source);
            }
            return views;
        }
    }
}
