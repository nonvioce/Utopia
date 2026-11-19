using System;
using System.Text.Json.Nodes;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;

namespace SimCore.Domain.EntityCore
{
    public sealed partial class EntityCore
    {
        private void WriteSkillsPassives(JsonObject e, EntityId id)
        {
            if (_world.Has<CompPassives>(id))
            {
                ref CompPassives passives = ref _world.Get<CompPassives>(id);
                var list = new System.Text.Json.Nodes.JsonArray();
                for (int i = 0; i < passives.Count; i++)
                    list.Add(new JsonObject { ["ref"] = passives.Refs[i], ["level"] = passives.Levels[i] });
                e["passives"] = list;
            }
            if (_world.Has<CompSkills>(id))
            {
                ref CompSkills skills = ref _world.Get<CompSkills>(id);
                var list = new System.Text.Json.Nodes.JsonArray();
                for (int i = 0; i < skills.Count; i++)
                    list.Add(new JsonObject
                    {
                        ["ref"] = (int)skills.Slots[i].SkillRef, ["ready"] = skills.Slots[i].ReadyTick,
                        ["level"] = skills.Slots[i].Level, ["src"] = (int)skills.Slots[i].Source,
                    });
                e["skills"] = list;
            }
            if (_world.Has<CompActiveSlots>(id))
            {
                ref CompActiveSlots active = ref _world.Get<CompActiveSlots>(id);
                e["active_slots"] = new JsonArray(active.Slots[0], active.Slots[1]);
            }
            e["talent"] = new JsonObject
            {
                ["points"] = _states[id].TalentPoints,
                ["spent"] = _states[id].TalentSpent,
                ["drafts"] = (int)_states[id].DraftsResolved,
                ["pending"] = (int)_states[id].PendingDraftLevel,
                ["choices"] = new JsonArray(_states[id].DraftChoices[0], _states[id].DraftChoices[1], _states[id].DraftChoices[2]),
                ["draft_count"] = (int)_states[id].DraftCount,
                ["seed"] = _states[id].DraftSeed,
            };
        }

        private void ReadSkillsPassives(JsonObject e, EntityId stored, EntityState state)
        {
            // 技能槽
            if (e["skills"] is System.Text.Json.Nodes.JsonArray skills)
            {
                ref CompSkills compSkills = ref _world.Get<CompSkills>(stored);
                foreach (JsonNode? n in skills)
                {
                    if (n is not JsonObject sk || compSkills.Count >= Buf8<SkillSlot>.Capacity) continue;
                    ushort skillRef = (ushort)sk["ref"]!.GetValue<int>();
                    // S 批统一表:1-110 是被动;旧档句柄若落在被动上,拒绝写入技能书。
                    if (!_content.TryGetSkill(skillRef, out SkillDto dto) || dto.Kind != SkillKind.Active)
                    {
                        SimLog.Warn($"读档:技能槽引用 {skillRef} 不是主动技能,已丢弃");
                        continue;
                    }
                    compSkills.Slots[compSkills.Count++] = new SkillSlot
                    {
                        SkillRef = skillRef,
                        ReadyTick = sk["ready"]?.GetValue<ulong>() ?? 0,
                        Level = Math.Max(1, sk["level"]?.GetValue<int>() ?? 1),
                        Source = (byte)(sk["src"]?.GetValue<int>() ?? (int)SkillSource.Class),
                    };
                }
                // 职业槽数量:按职业内容表推导(旧档没有武器技能时等于 Count)。
                if (state.ClassRef != 0 && _content.TryGetClass(state.ClassRef, out ClassDto cls2))
                    compSkills.ClassCount = (byte)Math.Min(cls2.SkillSlots.Length, compSkills.Count);
                else
                    compSkills.ClassCount = compSkills.Count;
            }

            // 被动(完整列表;装配期已含种族/职业);兼容旧档纯数字数组
            ref CompPassives passives = ref _world.Get<CompPassives>(stored);
            if (e["passives"] is System.Text.Json.Nodes.JsonArray passiveArr)
            {
                foreach (JsonNode? n in passiveArr)
                {
                    if (passives.Count >= MaxPassives) break;
                    if (n is JsonObject entry)
                    {
                        passives.Refs[passives.Count] = entry["ref"]!.GetValue<uint>();
                        passives.Levels[passives.Count] = (byte)Math.Clamp(entry["level"]?.GetValue<int>() ?? 1, 1, 6);
                    }
                    else
                    {
                        passives.Refs[passives.Count] = n!.GetValue<uint>();
                        passives.Levels[passives.Count] = 1;
                    }
                    passives.Count++;
                }
            }
            DedupePassives(ref passives);
            SortPassives(ref passives);

            ReadActiveSlots(e, stored);
            ReadTalentState(e, state);
        }

        /// <summary>主动快捷槽(S-09:2 个);旧档缺字段时用技能书前两个主动填充。</summary>
        private void ReadActiveSlots(JsonObject e, EntityId stored)
        {
            ref CompActiveSlots active = ref _world.Get<CompActiveSlots>(stored);
            if (e["active_slots"] is JsonArray activeArr)
            {
                int i = 0;
                foreach (JsonNode? n in activeArr)
                {
                    if (i >= 2) break;
                    ushort activeRef = (ushort)(n?.GetValue<int>() ?? 0);
                    if (activeRef != 0)
                    {
                        // 槽位必须指向技能书中的主动技能;旧档/坏档引用直接清空。
                        bool owned = false;
                        ref CompSkills book = ref _world.Get<CompSkills>(stored);
                        for (int b = 0; b < book.Count; b++)
                            if (book.Slots[b].SkillRef == activeRef) { owned = true; break; }
                        if (!owned || !_content.TryGetSkill(activeRef, out SkillDto ad) || ad.Kind != SkillKind.Active)
                        {
                            SimLog.Warn($"读档:主动槽引用 {activeRef} 非法,已清空");
                            activeRef = 0;
                        }
                    }
                    active.Slots[i++] = activeRef;
                }
                int nonZero = (active.Slots[0] != 0 ? 1 : 0) + (active.Slots[1] != 0 ? 1 : 0);
                active.Count = (byte)nonZero;
                return;
            }
            ref CompSkills loadedSkills = ref _world.Get<CompSkills>(stored);
            AutoAssignActiveSlots(ref loadedSkills, ref active);
        }

        /// <summary>天赋点/已花/待选三选一;旧档按等级补发。</summary>
        private static void ReadTalentState(JsonObject e, EntityState state)
        {
            if (e["talent"] is not JsonObject talent)
            {
                state.TalentPoints = Math.Max(1, state.Level);
                state.TalentSpent = 0;
                state.DraftsResolved = (byte)(state.Level / 5);
                return;
            }
            state.TalentPoints = talent["points"]?.GetValue<int>() ?? 1;
            state.TalentSpent = talent["spent"]?.GetValue<int>() ?? 0;
            state.DraftsResolved = (byte)(talent["drafts"]?.GetValue<int>() ?? 0);
            state.PendingDraftLevel = (byte)(talent["pending"]?.GetValue<int>() ?? 0);
            state.DraftCount = (byte)(talent["draft_count"]?.GetValue<int>() ?? 0);
            state.DraftSeed = talent["seed"]?.GetValue<uint>() ?? 0;
            if (talent["choices"] is not JsonArray choices) return;
            int i = 0;
            foreach (JsonNode? n in choices)
            {
                if (i >= 3) break;
                state.DraftChoices[i++] = (uint)(n?.GetValue<int>() ?? 0);
            }
        }

        /// <summary>默认主动槽:技能书中前两个主动技能。</summary>
        private static void AutoAssignActiveSlots(ref CompSkills skills, ref CompActiveSlots active)
        {
            int count = 0;
            for (int i = 0; i < skills.Count && count < 2; i++)
            {
                if (skills.Slots[i].SkillRef == 0) continue;
                active.Slots[count++] = skills.Slots[i].SkillRef;
            }
            active.Count = (byte)count;
        }

    }
}
