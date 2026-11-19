using System;
using System.Collections.Generic;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;

namespace SimCore.Domain.EntityCore
{
    /// <summary>
    /// 统一技能/天赋系统(需求 §10,S 批):等级、费用、上限、三选一、洗点、主动槽。
    ///
    /// <para><b>数据</b>:被动等级存 <see cref="CompPassives.Levels"/>,主动等级存
    /// <see cref="SkillSlot.Level"/>;天赋点/待选状态存 <c>EntityState</c>。
    /// 所有数值效果由 SkillScaling 缩放,技能只靠 JSON 生效。</para>
    /// </summary>
    public sealed partial class EntityCore
    {
        /// <summary>角色每升一级获得 1 天赋点;1 级开局也发 1 点(50 级共 50 点)。</summary>
        public const int TalentPointsPerLevel = 1;

        /// <summary>主动快捷槽数量(需求 S-09:只有 2 个)。</summary>
        public const int ActiveSlotCount = 2;

        /// <summary>静态技能标志位(SkillFlagBits;未持有技能时为 0)。</summary>
        public ushort SkillFlagsOf(EntityId id) => _states.TryGetValue(id, out EntityState? s) ? s.SkillFlags : (ushort)0;

        /// <summary>未花天赋点。</summary>
        public int TalentPointsOf(EntityId id) => _states.TryGetValue(id, out EntityState? s) ? s.TalentPoints : 0;

        /// <summary>已花天赋点(洗点返还基数)。</summary>
        public int TalentSpentOf(EntityId id) => _states.TryGetValue(id, out EntityState? s) ? s.TalentSpent : 0;

        /// <summary>待选三选一等级(0 = 无待选)。</summary>
        public byte PendingDraftLevel(EntityId id) => _states.TryGetValue(id, out EntityState? s) ? s.PendingDraftLevel : (byte)0;

        /// <summary>待选候选技能句柄(只读副本;空 = 无待选)。</summary>
        public IReadOnlyList<uint> TalentDraftChoicesOf(EntityId id)
        {
            if (!_states.TryGetValue(id, out EntityState? s) || s.PendingDraftLevel == 0 || s.DraftCount == 0)
                return Array.Empty<uint>();
            var list = new List<uint>(s.DraftCount);
            for (int i = 0; i < s.DraftCount; i++) list.Add(s.DraftChoices[i]);
            return list;
        }

        /// <summary>当前动态技能等级上限:clamp(3 + skill_max_level_bonus, 3, 6)。</summary>
        public int SkillMaxLevel(EntityId id)
        {
            if (!_states.TryGetValue(id, out EntityState? s)) return 3;
            int bonus = (int)StatKey.SkillMaxLevelBonus < s.Compiled.Length
                ? Fp32.FromRaw(s.Compiled[(int)StatKey.SkillMaxLevelBonus]).ToIntFloor() : 0;
            return Math.Clamp(3 + bonus, 3, 6);
        }

        /// <summary>技能当前等级(被动/主动统一查询;未拥有 = 0)。</summary>
        public byte SkillLevelOf(EntityId id, ushort skillRef)
        {
            if (skillRef == 0) return 0;
            if (_states.TryGetValue(id, out EntityState? s) && !s.Dead && _world.Has<CompPassives>(id))
            {
                ref CompPassives passives = ref _world.Get<CompPassives>(id);
                for (int i = 0; i < passives.Count; i++)
                    if (passives.Refs[i] == skillRef)
                        return passives.Levels[i] == 0 ? (byte)1 : passives.Levels[i];
            }
            if (_world.Has<CompSkills>(id))
            {
                ref CompSkills skills = ref _world.Get<CompSkills>(id);
                for (int i = 0; i < skills.Count; i++)
                    if (skills.Slots[i].SkillRef == skillRef)
                        return (byte)Math.Clamp(skills.Slots[i].Level, 1, 6);
            }
            return 0;
        }

        /// <summary>是否已拥有(被动或主动)。</summary>
        public bool OwnsSkill(EntityId id, ushort skillRef) => SkillLevelOf(id, skillRef) > 0;

        /// <summary>主动快捷槽引用(0 = 空)。</summary>
        public ushort ActiveSlotRef(EntityId id, int slot)
        {
            if (slot < 0 || slot >= ActiveSlotCount || !_world.Has<CompActiveSlots>(id)) return 0;
            return _world.Get<CompActiveSlots>(id).Slots[slot];
        }

        /// <summary>配置主动快捷槽(0 = 清空);校验拥有/主动/不重复。</summary>
        public bool SetActiveSkill(EntityId id, int slot, ushort skillRef)
        {
            if (slot < 0 || slot >= ActiveSlotCount || !_world.Has<CompActiveSlots>(id)) return false;
            ref CompActiveSlots active = ref _world.Get<CompActiveSlots>(id);
            if (skillRef != 0)
            {
                if (!_content.TryGetSkill(skillRef, out SkillDto dto) || dto.Kind != SkillKind.Active) return false;
                if (!OwnsSkill(id, skillRef)) return false;
                int other = 1 - slot;
                if (active.Slots[other] == skillRef) return false;
            }
            active.Slots[slot] = skillRef;
            active.Count = (byte)Math.Min(ActiveSlotCount,
                (active.Slots[0] != 0 ? 1 : 0) + (active.Slots[1] != 0 ? 1 : 0));
            return true;
        }

        /// <summary>
        /// 花天赋点升 1 级(需求 S-04):费用 2^(目标级-2);受动态上限约束。
        /// 被动升级后立即重编译并重建事件订阅。
        /// </summary>
        public bool UpgradeSkill(EntityId id, ushort skillRef)
        {
            if (!_states.TryGetValue(id, out EntityState? state) || state.Dead) return false;
            if (!_content.TryGetSkill(skillRef, out SkillDto dto)) return false;
            int current = SkillLevelOf(id, skillRef);
            if (current <= 0) return false;
            int max = Math.Min(dto.BaseMaxLevel, SkillMaxLevel(id));
            if (current >= max) return false;

            int cost = dto.CostToLevel(current + 1);
            if (cost <= 0 || state.TalentPoints < cost) return false;
            state.TalentPoints -= cost;
            state.TalentSpent += cost;

            bool passive = dto.Kind != SkillKind.Active;
            if (passive)
            {
                ref CompPassives passives = ref _world.Get<CompPassives>(id);
                for (int i = 0; i < passives.Count; i++)
                    if (passives.Refs[i] == skillRef)
                    {
                        passives.Levels[i] = (byte)(current + 1);
                        break;
                    }
                Recompile(id);
                RebuildPassiveSubs(id);
            }
            else
            {
                ref CompSkills skills = ref _world.Get<CompSkills>(id);
                for (int i = 0; i < skills.Count; i++)
                    if (skills.Slots[i].SkillRef == skillRef)
                    {
                        skills.Slots[i].Level = current + 1;
                        break;
                    }
            }
            PublishSkillChanged(id, skillRef);
            return true;
        }

        /// <summary>洗点(需求 S-08):所有技能回 1 级,返还全部已花点数;金币由 SimEngine 扣除。</summary>
        public bool RespecSkills(EntityId id)
        {
            if (!_states.TryGetValue(id, out EntityState? state) || state.Dead) return false;
            int refund = state.TalentSpent;
            if (refund <= 0) return false;
            if (_world.Has<CompPassives>(id))
            {
                ref CompPassives passives = ref _world.Get<CompPassives>(id);
                for (int i = 0; i < passives.Count; i++) passives.Levels[i] = 1;
            }
            if (_world.Has<CompSkills>(id))
            {
                ref CompSkills skills = ref _world.Get<CompSkills>(id);
                for (int i = 0; i < skills.Count; i++) skills.Slots[i].Level = 1;
            }
            state.TalentPoints += refund;
            state.TalentSpent = 0;
            Recompile(id);
            RebuildPassiveSubs(id);
            return true;
        }

        /// <summary>选择三选一候选(免费获得 1 级);index 越界/候选无效返回 false。</summary>
        public bool ChooseTalentDraft(EntityId id, int index)
        {
            if (!_states.TryGetValue(id, out EntityState? state) || state.Dead) return false;
            if (state.PendingDraftLevel == 0 || index < 0 || index >= state.DraftCount) return false;
            uint chosen = state.DraftChoices[index];
            if (chosen == 0 || chosen > ushort.MaxValue) return false;
            if (!GrantSkill(id, (ushort)chosen, SkillSource.Level)) return false;
            CloseDraft(state, id);
            return true;
        }

        /// <summary>跳过一次三选一,换 1 天赋点。</summary>
        public bool SkipTalentDraft(EntityId id)
        {
            if (!_states.TryGetValue(id, out EntityState? state) || state.Dead) return false;
            if (state.PendingDraftLevel == 0) return false;
            state.TalentPoints += 1;
            CloseDraft(state, id);
            return true;
        }

        /// <summary>0x1E0 技能授予请求(支线/天赋原语)。</summary>
        public void OnSkillGrantRequest(in SimEvent ev)
        {
            var payload = _arena.GetRef<SkillGrantPayload>(ev.Payload);
            if (payload.SkillRef == 0) return;
            GrantSkill(ev.Target, payload.SkillRef, (SkillSource)payload.Source);
        }

        /// <summary>
        /// 授予技能(去重;唯一奖励只发一次)。主动进 CompSkills,被动进 CompPassives。
        /// </summary>
        public bool GrantSkill(EntityId id, ushort skillRef, SkillSource source)
        {
            if (!_states.TryGetValue(id, out EntityState? state) || state.Dead) return false;
            if (!_content.TryGetSkill(skillRef, out SkillDto dto)) return false;
            if (OwnsSkill(id, skillRef))
            {
                if (dto.Unique) return false;
                return true; // 已拥有非唯一技能视为成功(支线重复奖励折算由调用方处理)
            }

            if (dto.Kind == SkillKind.Active)
            {
                if (!_world.Has<CompSkills>(id)) return false;
                ref CompSkills skills = ref _world.Get<CompSkills>(id);
                if (skills.Count >= Buf8<SkillSlot>.Capacity) return false;
                skills.Slots[skills.Count++] = new SkillSlot
                {
                    SkillRef = skillRef, ReadyTick = 0, Level = 1, Source = (byte)source,
                };
                AutoAssignActiveSlotsFor(id);
            }
            else
            {
                if (!_world.Has<CompPassives>(id)) return false;
                ref CompPassives passives = ref _world.Get<CompPassives>(id);
                if (passives.Count >= MaxPassives) return false;
                passives.Refs[passives.Count] = skillRef;
                passives.Levels[passives.Count] = 1;
                passives.Count++;
                SortPassives(ref passives);
                Recompile(id);
                RebuildPassiveSubs(id);
            }
            PublishSkillChanged(id, skillRef);
            return true;
        }

        /// <summary>等级变化入口:发天赋点,并在 5 的倍数等级打开三选一。</summary>
        private void OnLevelGained(EntityId id, EntityState state, int newLevel, int levelsGained)
        {
            if (levelsGained <= 0) return;
            state.TalentPoints += levelsGained * TalentPointsPerLevel;
            TryOpenDraft(id, state, newLevel);
        }

        /// <summary>若还有未结算的 5 级节点,打开当选(池子不足时减少候选数)。</summary>
        private void TryOpenDraft(EntityId id, EntityState state, int level)
        {
            if (state.PendingDraftLevel != 0) return;
            while (state.DraftsResolved < level / 5)
            {
                byte triggerLevel = (byte)((state.DraftsResolved + 1) * 5);
                FillDraft(state, id, triggerLevel);
                if (state.DraftCount == 0) continue; // 池子为空:FillDraft 已折算并推进,继续下一个节点
                state.PendingDraftLevel = triggerLevel;
                PublishDraftOpened(id, state);
                return;
            }
        }

        private void CloseDraft(EntityState state, EntityId id)
        {
            state.PendingDraftLevel = 0;
            state.DraftCount = 0;
            state.DraftChoices[0] = state.DraftChoices[1] = state.DraftChoices[2] = 0;
            state.DraftsResolved++;
            TryOpenDraft(id, state, state.Level);
        }

        /// <summary>从“未拥有 + 一般 + 非唯一”技能池均匀抽 3 个(确定性)。</summary>
        private void FillDraft(EntityState state, EntityId id, byte triggerLevel)
        {
            var pool = new List<ushort>(128);
            for (ushort h = 1; _content.TryGetSkill(h, out SkillDto dto); h++)
            {
                if (dto.Kind == SkillKind.Active) continue;
                if (dto.Tier != SkillTier.General) continue;
                if (dto.Unique) continue;
                if (OwnsSkill(id, h)) continue;
                pool.Add(h);
            }

            state.DraftChoices[0] = state.DraftChoices[1] = state.DraftChoices[2] = 0;
            state.DraftCount = 0;
            if (pool.Count == 0)
            {
                // 池子为空:直接折算 1 点,不弹窗。
                state.TalentPoints += 1;
                state.DraftsResolved++;
                return;
            }

            state.DraftSeed = (uint)(_worldSeed ^ id.Value ^ (0xD4AFu + (uint)triggerLevel * 7919u));
            var rng = RngStream.Create(_worldSeed).Fork(state.DraftSeed);
            int count = Math.Min(3, pool.Count);
            for (int i = 0; i < count; i++)
            {
                int pick = rng.NextInt(i, pool.Count);
                (pool[i], pool[pick]) = (pool[pick], pool[i]);
                state.DraftChoices[i] = pool[i];
            }
            state.DraftCount = (byte)count;
            // 池子不足 3 个:每个空位折算 1 点。
            if (count < 3) state.TalentPoints += 3 - count;
        }

        private void PublishSkillChanged(EntityId id, ushort skillRef)
        {
            uint h = _arena.Alloc(new SkillChangedPayload(skillRef));
            _bus.Publish(SimEvent.Broadcast(EventIds.SkillChanged, id, default, Fp32.Zero, h));
        }

        private void PublishDraftOpened(EntityId id, EntityState state)
        {
            uint h = _arena.Alloc(new TalentDraftPayload(state.DraftChoices[0], state.DraftChoices[1],
                state.DraftChoices[2], state.DraftCount, state.PendingDraftLevel));
            _bus.Publish(SimEvent.Broadcast(EventIds.TalentDraftOpened, id, default, Fp32.Zero, h));
        }
    }
}
