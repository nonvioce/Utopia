using System;
using System.Collections.Generic;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using SimCore.Domain.WorldCore;
using WorldCoreSystem = SimCore.Domain.WorldCore.WorldCore;
using DomainItem = SimCore.Domain.ItemCore;
using System.Text.Json.Nodes;
using SimCore.Save;


namespace SimCore.Domain.EntityCore
{
    public sealed partial class EntityCore : IEntityQuery, IPassiveQuery, Save.ISaveSource
    {
        /// <summary>
        /// 读取编译后属性。越界键(未注册的未来属性)读作 0:写入侧已拒绝非法键,
        /// 只读查询做防御性兜底,避免快照/UI 扫描把模拟打崩(B5-a)。
        /// </summary>
        public Fp32 GetStat(EntityId id, StatKey key)
        {
            int k = (int)key;
            return Fp32.FromRaw(k > 0 && k < StatCount ? _states[id].Compiled[k] : 0);
        }

        public Fp32 GetMaxHp(EntityId id) => Fp32.FromRaw(_states[id].Compiled[(int)StatKey.MaxHp]);

        public bool HasControlStatus(EntityId id)
        {
            if (!_world.Has<CompStatuses>(id)) return false;
            ref CompStatuses statuses = ref _world.Get<CompStatuses>(id);
            ReadOnlySpan<StatusEntry> entries = statuses.Entries.AsReadOnlySpan();
            for (int i = 0; i < statuses.Count; i++)
            {
                if (_content.TryGetStatus(entries[i].StatusId, out StatusDto dto)
                    && (dto.ControlType == ControlType.Stun || dto.ControlType == ControlType.Root))
                    return true;
            }
            return false;
        }

        public bool TryConsumeMp(EntityId id, Fp32 amount)
        {
            ref CompStats stats = ref _world.Get<CompStats>(id);
            if (stats.Mp.Raw < amount.Raw) return false;
            stats.Mp -= amount;
            return true;
        }

        /// <summary>资源型技能(S-19):生命代替蓝量消耗;不足返回 false。</summary>
        public bool TryConsumeHp(EntityId id, Fp32 amount)
        {
            if (!_states.TryGetValue(id, out EntityState? state) || state.Dead) return false;
            ref CompStats stats = ref _world.Get<CompStats>(id);
            if (stats.Hp.Raw <= amount.Raw) return false; // 保留至少 1 点生命,避免自杀
            stats.Hp -= amount;
            return true;
        }

        public Fp32 DirectionProgress(EntityId id, byte dir)
        {
            if (!_states.TryGetValue(id, out EntityState? state)) return Fp32.Zero;
            if (state.DirectionDirty) RecomputeDirection(id, state);
            return Fp32.FromInt(dir >= 0 && dir < (int)Direction.Count ? state.Direction[dir] : 0);
        }

        public int Proficiency(EntityId id, ushort skillKey)
        {
            if (!_states.TryGetValue(id, out EntityState? state)) return 0;
            return state.Proficiencies.TryGetValue(skillKey, out int points) ? points : 0;
        }

        /// <summary>
        /// 按用途盐取实体独立随机流(03 §3.1):缓存于 EntityState(≤8 条),同实体同盐只派生一次;
        /// 首次派生 = RngStream.Create(_worldSeed).Fork(id.Value ^ salt)。
        /// </summary>
        public ref RngStream RngOf(EntityId id, ulong salt)
        {
            EntityState state = _states[id];
            for (int i = 0; i < state.StreamCount; i++)
                if (state.Streams[i].Salt == salt) return ref state.Streams[i].Stream;
            if (state.StreamCount >= state.Streams.Length)
                throw new SimException($"实体 {id} 随机流缓存超限(>{state.Streams.Length})");
            state.Streams[state.StreamCount] = (salt, RngStream.Create(_worldSeed).Fork(id.Value ^ salt));
            return ref state.Streams[state.StreamCount++].Stream;
        }

        // ==================== ISaveSource(06 §6.9:等级/经验/熟练度/变异) ====================

        /// <summary>
        /// 清空内存实体状态(读档重建前;M1)。世界 ECS 由 SimEngine 先 <see cref="IWorld"/> Clear。
        /// </summary>
        public void ResetForLoad()
        {
            _states.Clear();
            _dispatcher.Clear();
            RecompilesThisTick = 0;
            LastSpawned = default;
        }

        /// <summary>读档收尾:全量重编译 + 被动订阅重建(SimEngine 在全部存档分节载入后调用)。</summary>
        public void FinalizeLoad()
        {
            foreach (KeyValuePair<EntityId, EntityState> kv in _states)
            {
                if (kv.Value.Dead) continue;
                RestoreConditionalStateForLoad(kv.Value); // B5-c:按已载入的永久修正还原激活态
                Recompile(kv.Key);
                RebuildPassiveSubs(kv.Key);
            }
        }

        /// <summary>
        /// 写出(M1 全量):每实体 {id, race, class, owner, 位置/朝向, hp/mp, needs 之外的全部
        /// 进度与运行态}。野生超时实体(CompDespawnRule)不存档(T-02);需求值由 SurvivalCore 分节持有。
        /// 方向进度为衍生数据不存(06 §6.2)。
        /// </summary>
        public void WriteSave(SaveWriter w)
        {
            JsonObject s = w.Section("entities");
            var arr = new System.Text.Json.Nodes.JsonArray();
            foreach (KeyValuePair<EntityId, EntityState> kv in _states)
            {
                if (kv.Value.Dead) continue;
                if (_world.Has<CompDespawnRule>(kv.Key)) continue; // 野生无名实体不存档(T-02)
                arr.Add(BuildEntityRow(kv.Key, kv.Value));
            }
            s["list"] = arr;
        }

        private JsonObject BuildEntityRow(EntityId id, EntityState state)
        {
            var e = new JsonObject
            {
                ["id"] = id.Value,
                ["race"] = (int)state.RaceRef,
                ["class"] = (int)state.ClassRef,
                ["sprite"] = (int)state.SpriteRef,
                ["owner"] = state.OwnerRef.Value,
                ["is_wild"] = state.IsWild,
                ["is_natural"] = state.IsNatural,
                ["exp"] = state.Exp,
                ["level"] = state.Level,
            };
            WriteTransform(e, id);
            WriteProgress(e, state);
            WriteStatusTimers(e, id);
            WriteSkillsPassives(e, id);
            WriteIdentity(e, id);
            WriteActor(e, id);
            WriteRng(e, state);
            return e;
        }

        private void WriteTransform(JsonObject e, EntityId id)
        {
            if (_world.Has<CompPosition>(id))
            {
                ref CompPosition pos = ref _world.Get<CompPosition>(id);
                e["x"] = pos.Cell.X;
                e["y"] = pos.Cell.Y;
                e["facing"] = (int)pos.Facing;
            }
            if (_world.Has<CompStats>(id))
            {
                ref CompStats st = ref _world.Get<CompStats>(id);
                e["hp"] = st.Hp.Raw;
                e["mp"] = st.Mp.Raw;
            }
        }

        private static void WriteProgress(JsonObject e, EntityState state)
        {
            var profs = new JsonObject();
            foreach (KeyValuePair<ushort, int> p in state.Proficiencies)
                profs[p.Key.ToString()] = p.Value;
            e["proficiencies"] = profs;

            var mutations = new System.Text.Json.Nodes.JsonArray();
            var mutationSources = new System.Text.Json.Nodes.JsonArray();
            for (int i = 0; i < state.Mutations.Count; i++)
            {
                mutations.Add((int)state.Mutations[i]);
                mutationSources.Add(i < state.MutationSources.Count ? (int)state.MutationSources[i] : 0);
            }
            e["mutations"] = mutations;
            e["mutation_sources"] = mutationSources;

            if (state.PermanentMods != null && state.PermanentMods.Count > 0)
            {
                var mods = new System.Text.Json.Nodes.JsonArray();
                for (int i = 0; i < state.PermanentMods.Count; i++)
                {
                    PermMod m = state.PermanentMods[i];
                    mods.Add(new JsonObject
                    {
                        ["stat"] = (int)m.StatKey, ["mode"] = (int)m.Mode, ["value"] = m.Value.Raw, ["src"] = m.SourceRef,
                    });
                }
                e["mods"] = mods;
            }
        }

        private void WriteStatusTimers(JsonObject e, EntityId id)
        {
            if (_world.Has<CompStatuses>(id))
            {
                ref CompStatuses statuses = ref _world.Get<CompStatuses>(id);
                var list = new System.Text.Json.Nodes.JsonArray();
                for (int i = 0; i < statuses.Count; i++)
                {
                    StatusEntry en = statuses.Entries[i];
                    list.Add(new JsonObject
                    {
                        ["id"] = (int)en.StatusId, ["rem"] = en.RemainingTicks,
                        ["stacks"] = (int)en.Stacks, ["src"] = en.Source.Value,
                    });
                }
                e["statuses"] = list;
            }
            if (_world.Has<CompTimers>(id))
            {
                ref CompTimers timers = ref _world.Get<CompTimers>(id);
                var list = new System.Text.Json.Nodes.JsonArray();
                for (int i = 0; i < timers.Count; i++)
                    list.Add(new JsonObject { ["id"] = (int)timers.Entries[i].TimerId, ["due"] = timers.Entries[i].DueTick });
                e["timers"] = list;
            }
        }

        private void WriteIdentity(JsonObject e, EntityId id)
        {
            if (_world.Has<CompMorality>(id))
                e["morality"] = _world.Get<CompMorality>(id).Morality;
            if (_world.Has<CompTaming>(id))
            {
                ref CompTaming t = ref _world.Get<CompTaming>(id);
                e["taming"] = new JsonObject
                {
                    ["value"] = t.Tameness.Raw, ["tamer"] = t.Tamer.Value, ["cd"] = (int)t.EscapeCooldown,
                };
            }
            if (_world.Has<CompGenome>(id))
            {
                ref CompGenome g = ref _world.Get<CompGenome>(id);
                e["genome"] = Convert.ToBase64String(g.Bytes.AsReadOnlySpan().Slice(0, g.Length).ToArray());
            }
            if (_world.Has<CompLoot>(id))
            {
                ref CompLoot loot = ref _world.Get<CompLoot>(id);
                var list = new System.Text.Json.Nodes.JsonArray();
                for (int i = 0; i < loot.Count; i++) list.Add(loot.DropTableRefs[i]);
                e["loot"] = list;
            }
        }

        private void WriteActor(JsonObject e, EntityId id)
        {
            if (_world.Has<CompAI>(id))
            {
                ref CompAI ai = ref _world.Get<CompAI>(id);
                e["brain"] = (int)ai.BrainRef;
                e["schedule"] = (int)ai.ScheduleState;
                e["ai_home_x"] = (int)ai.HomeX;
                e["ai_home_y"] = (int)ai.HomeY;
            }
            if (_world.Has<CompNpc>(id) && _world.Get<CompNpc>(id).Role != NpcRoles.None)
            {
                ref CompNpc npc = ref _world.Get<CompNpc>(id);
                e["npc"] = new JsonObject
                {
                    ["role"] = (int)npc.Role, ["name"] = (int)npc.NameIndex,
                    ["hx"] = (int)npc.HomeX, ["hy"] = (int)npc.HomeY,
                    ["faction"] = (int)npc.FactionRef,
                };
            }
            if (_world.Has<CompSquad>(id) && _world.Get<CompSquad>(id).Leader.IsValid)
            {
                ref CompSquad squad = ref _world.Get<CompSquad>(id);
                e["squad"] = new JsonObject
                {
                    ["leader"] = squad.Leader.Value, ["order"] = (int)squad.Order,
                    ["tx"] = (int)squad.TargetX, ["ty"] = (int)squad.TargetY,
                    ["target"] = squad.Target.Value,
                };
            }
            if (_world.Has<CompTaskQueue>(id) && _world.Get<CompTaskQueue>(id).Count > 0)
            {
                ref CompTaskQueue tasks = ref _world.Get<CompTaskQueue>(id);
                var list = new JsonArray();
                for (int i = 0; i < tasks.Count; i++)
                    list.Add(new JsonObject
                    {
                        ["ref"] = tasks.TaskRefs[i],
                        ["pri"] = (int)tasks.Priorities[i],
                    });
                e["tasks"] = list;
            }
            if (_world.Has<CompDespawnRule>(id))
                e["despawn"] = new JsonObject
                {
                    ["rule"] = (int)_world.Get<CompDespawnRule>(id).RuleRef,
                    ["due"] = _world.Get<CompDespawnRule>(id).DespawnTick,
                };
        }

        private static void WriteRng(JsonObject e, EntityState state)
        {
            if (state.StreamCount == 0) return;
            var rngs = new System.Text.Json.Nodes.JsonArray();
            for (int i = 0; i < state.StreamCount; i++)
            {
                (ulong salt, RngStream stream) = state.Streams[i];
                (ulong s0, ulong s1) = stream.State;
                rngs.Add(new JsonObject { ["salt"] = salt, ["s0"] = s0, ["s1"] = s1 });
            }
            e["rng"] = rngs;
        }

        /// <summary>
        /// 读回(M1 全量):按存档 EntityId 原样重建实体(世界须已清空)。
        /// 兼容 v1 迁移档:条目无 "race" 字段时仅回填进度到既有实体。
        /// </summary>
        public void LoadSave(SaveReader r)
        {
            // SimEngine 读档前已清空 ECS 世界:无论 entities 分节是否存在,都必须清掉旧状态。
            ResetForLoad();
            JsonObject? s = r.Section("entities");
            if (s?["list"] is not System.Text.Json.Nodes.JsonArray arr) return;

            foreach (System.Text.Json.Nodes.JsonNode? node in arr)
            {
                if (node is JsonObject e) LoadEntityRow(e);
            }
        }

        private void LoadEntityRow(JsonObject e)
        {
            EntityId id = new EntityId(e["id"]!.GetValue<uint>());
            if (!e.ContainsKey("race"))
            {
                // v1 旧档:无位置/运行态,只回填进度(迁移步骤把旧 list 转到这里)
                if (_states.TryGetValue(id, out EntityState? legacy)) ApplyLegacyProgress(e, id, legacy);
                return;
            }

            ushort raceRef = (ushort)e["race"]!.GetValue<int>();
            if (!_content.TryGetRace(raceRef, out RaceDto race))
            {
                SimLog.Warn($"读档:实体 {id} 种族 {raceRef} 不存在,跳过");
                return;
            }
            ushort classRef = (ushort)(e["class"]?.GetValue<int>() ?? 0);

            EntityId stored = _world.SpawnWithId(_charArchetype, id);
            var state = new EntityState
            {
                RaceRef = raceRef,
                ClassRef = classRef,
                SpriteRef = (ushort)(e["sprite"]?.GetValue<int>() ?? 0),
                OwnerRef = new EntityId(e["owner"]?.GetValue<uint>() ?? 0),
                IsWild = e["is_wild"]?.GetValue<bool>() ?? false,
                IsNatural = e["is_natural"]?.GetValue<bool>() ?? false,
                Exp = e["exp"]?.GetValue<long>() ?? 0,
                Level = e["level"]?.GetValue<int>() ?? 1,
                Growth = GrowthOf(classRef),
            };
            _states[stored] = state;

            _world.Get<CompPosition>(stored) = new CompPosition
            {
                Cell = new Cell(e["x"]?.GetValue<int>() ?? 0, e["y"]?.GetValue<int>() ?? 0),
                Facing = (byte)(e["facing"]?.GetValue<int>() ?? 0),
            };
            _world.Get<CompMovement>(stored) = new CompMovement { PathRef = -1, Speed = Fp32.Zero, Progress = Fp32.Zero };
            _world.Get<CompStatuses>(stored) = default;
            _world.Get<CompTimers>(stored) = default;
            _world.Get<CompNeeds>(stored) = new CompNeeds
            {
                Hunger = Fp32.One, Thirst = Fp32.One, BodyTemp = Fp32.FromInt(20), Disease = Fp32.Zero,
            };
            _world.Get<CompMorality>(stored) = new CompMorality { Morality = e["morality"]?.GetValue<int>() ?? 0, Flags = 0 };

            ReadProgress(e, stored, state);
            ReadStatusTimers(e, stored);
            ReadSkillsPassives(e, stored, state);
            ReadOptionalComponents(e, stored);
            ReadRng(e, state);

            // 属性编译 + hp/mp 回填(state 已就位)
            CompileBaseStats(state, race, state.IsWild);
            Recompile(stored);
            ref CompStats stats = ref _world.Get<CompStats>(stored);
            Fp32 maxHp = Fp32.FromRaw(state.Compiled[(int)StatKey.MaxHp]);
            Fp32 maxMp = Fp32.FromRaw(state.Compiled[(int)StatKey.MaxMp]);
            stats.Hp = Fp32.Clamp(Fp32.FromRaw(e["hp"]?.GetValue<int>() ?? maxHp.Raw), Fp32.Zero, maxHp);
            stats.Mp = Fp32.Clamp(Fp32.FromRaw(e["mp"]?.GetValue<int>() ?? maxMp.Raw), Fp32.Zero, maxMp);

            state.DirectionDirty = true;
            RecomputeDirection(stored, state);
        }

        private static void ReadProgress(JsonObject e, EntityId stored, EntityState state)
        {
            if (e["proficiencies"] is JsonObject profs)
                foreach (KeyValuePair<string, JsonNode?> p in profs)
                    state.Proficiencies[ushort.Parse(p.Key)] = p.Value!.GetValue<int>();
            ReadMutations(e, state, clear: false);

            // 永久修正(装备/被动/变异)
            if (e["mods"] is System.Text.Json.Nodes.JsonArray mods)
            {
                state.PermanentMods = new List<PermMod>(mods.Count);
                foreach (JsonNode? m in mods)
                {
                    if (m is not JsonObject mod) continue;
                    state.PermanentMods.Add(new PermMod
                    {
                        StatKey = (ushort)mod["stat"]!.GetValue<int>(),
                        Mode = (byte)mod["mode"]!.GetValue<int>(),
                        Value = Fp32.FromRaw(mod["value"]!.GetValue<int>()),
                        SourceRef = mod["src"]?.GetValue<uint>() ?? 0,
                    });
                }
            }
        }

        /// <summary>变异句柄 + 同序来源(B5-b;旧档缺来源时补 0)。</summary>
        private static void ReadMutations(JsonObject e, EntityState state, bool clear)
        {
            if (clear)
            {
                state.Mutations.Clear();
                state.MutationSources.Clear();
            }
            if (e["mutations"] is System.Text.Json.Nodes.JsonArray mutations)
                foreach (JsonNode? m in mutations) state.Mutations.Add((ushort)m!.GetValue<int>());
            if (e["mutation_sources"] is System.Text.Json.Nodes.JsonArray sources)
            {
                foreach (JsonNode? s in sources)
                {
                    if (state.MutationSources.Count >= state.Mutations.Count) break;
                    state.MutationSources.Add((byte)s!.GetValue<int>());
                }
            }
            while (state.MutationSources.Count < state.Mutations.Count) state.MutationSources.Add(0);
        }

        private void ReadStatusTimers(JsonObject e, EntityId stored)
        {
            // 状态栈
            if (e["statuses"] is System.Text.Json.Nodes.JsonArray statuses)
            {
                ref CompStatuses compStatuses = ref _world.Get<CompStatuses>(stored);
                foreach (JsonNode? n in statuses)
                {
                    if (n is not JsonObject st || compStatuses.Count >= Buf16<StatusEntry>.Capacity) continue;
                    compStatuses.Entries[compStatuses.Count++] = new StatusEntry
                    {
                        StatusId = (ushort)st["id"]!.GetValue<int>(),
                        RemainingTicks = st["rem"]!.GetValue<int>(),
                        Stacks = (byte)st["stacks"]!.GetValue<int>(),
                        Source = new EntityId(st["src"]?.GetValue<uint>() ?? 0),
                    };
                }
            }

            // 定时器(绝对 tick)
            if (e["timers"] is System.Text.Json.Nodes.JsonArray timers)
            {
                ref CompTimers compTimers = ref _world.Get<CompTimers>(stored);
                foreach (JsonNode? n in timers)
                {
                    if (n is not JsonObject t || compTimers.Count >= Buf16<TimerEntry>.Capacity) continue;
                    compTimers.Entries[compTimers.Count++] = new TimerEntry
                    {
                        TimerId = (ushort)t["id"]!.GetValue<int>(),
                        DueTick = t["due"]!.GetValue<ulong>(),
                    };
                }
            }
        }

        private void ReadOptionalComponents(JsonObject e, EntityId stored)
        {
            if (e["taming"] is JsonObject taming)
                _world.Add(stored, new CompTaming
                {
                    Tameness = Fp32.FromRaw(taming["value"]!.GetValue<int>()),
                    Tamer = new EntityId(taming["tamer"]?.GetValue<uint>() ?? 0),
                    EscapeCooldown = (byte)(taming["cd"]?.GetValue<int>() ?? 0),
                });
            if (e["genome"] is JsonValue genomeValue)
            {
                byte[] genome = Convert.FromBase64String(genomeValue.GetValue<string>());
                var comp = new CompGenome();
                int len = Math.Min(genome.Length, Buf512<byte>.Capacity);
                genome.AsSpan(0, len).CopyTo(comp.Bytes.AsSpan());
                comp.Length = (ushort)len;
                _world.Add(stored, in comp);
            }
            if (e["loot"] is System.Text.Json.Nodes.JsonArray lootArr)
            {
                var comp = new CompLoot();
                foreach (JsonNode? n in lootArr)
                {
                    if (comp.Count >= Buf8<uint>.Capacity) break;
                    comp.DropTableRefs[comp.Count++] = (uint)n!.GetValue<uint>();
                }
                _world.Add(stored, in comp);
            }
            ReadActorComponents(e, stored);
        }

        private void ReadActorComponents(JsonObject e, EntityId stored)
        {
            if (e["brain"] is JsonValue brain)
                _world.Add(stored, new CompAI
                {
                    BrainRef = (ushort)brain.GetValue<int>(),
                    ScheduleState = (byte)(e["schedule"]?.GetValue<int>() ?? 0),
                    // 旧档无巢穴字段:以实体当前格作为家。
                    HomeX = (short)(e["ai_home_x"]?.GetValue<int>()
                        ?? e["x"]?.GetValue<int>() ?? 0),
                    HomeY = (short)(e["ai_home_y"]?.GetValue<int>()
                        ?? e["y"]?.GetValue<int>() ?? 0),
                });
            if (e["npc"] is JsonObject npcObj)
            {
                _world.Get<CompNpc>(stored) = new CompNpc
                {
                    Role = (byte)(npcObj["role"]?.GetValue<int>() ?? 0),
                    NameIndex = (byte)(npcObj["name"]?.GetValue<int>() ?? 0),
                    HomeX = (short)(npcObj["hx"]?.GetValue<int>() ?? 0),
                    HomeY = (short)(npcObj["hy"]?.GetValue<int>() ?? 0),
                    FactionRef = (ushort)(npcObj["faction"]?.GetValue<int>() ?? 0),
                };
            }
            if (e["squad"] is JsonObject squadObj)
            {
                _world.Get<CompSquad>(stored) = new CompSquad
                {
                    Leader = new EntityId(squadObj["leader"]?.GetValue<uint>() ?? 0),
                    Order = (byte)(squadObj["order"]?.GetValue<int>() ?? 0),
                    TargetX = (short)(squadObj["tx"]?.GetValue<int>() ?? 0),
                    TargetY = (short)(squadObj["ty"]?.GetValue<int>() ?? 0),
                    Target = new EntityId(squadObj["target"]?.GetValue<uint>() ?? 0),
                };
            }
            if (e["tasks"] is JsonArray taskArr)
            {
                var queue = new CompTaskQueue();
                foreach (JsonNode? n in taskArr)
                {
                    if (queue.Count >= Buf8<uint>.Capacity) break;
                    if (n is JsonObject obj)
                    {
                        queue.TaskRefs[queue.Count] = obj["ref"]!.GetValue<uint>();
                        queue.Priorities[queue.Count] = (byte)(obj["pri"]?.GetValue<int>() ?? 0);
                    }
                    else
                    {
                        // 旧档:仅 packed ref(M4 前),优先级默认 0。
                        queue.TaskRefs[queue.Count] = n!.GetValue<uint>();
                        queue.Priorities[queue.Count] = 0;
                    }
                    queue.Count++;
                }
                _world.Add(stored, in queue);
            }
            if (e["despawn"] is JsonObject despawn)
                _world.Add(stored, new CompDespawnRule
                {
                    RuleRef = (ushort)despawn["rule"]!.GetValue<int>(),
                    DespawnTick = despawn["due"]!.GetValue<ulong>(),
                });
        }

        private static void ReadRng(JsonObject e, EntityState state)
        {
            if (e["rng"] is not System.Text.Json.Nodes.JsonArray rngs) return;
            foreach (JsonNode? n in rngs)
            {
                if (n is not JsonObject rngObj || state.StreamCount >= state.Streams.Length) continue;
                state.Streams[state.StreamCount++] = (
                    rngObj["salt"]!.GetValue<ulong>(),
                    RngStream.FromState(rngObj["s0"]!.GetValue<ulong>(), rngObj["s1"]!.GetValue<ulong>()));
            }
        }

        /// <summary>v1 旧档进度回填(无完整实体字段)。</summary>
        private void ApplyLegacyProgress(JsonObject e, EntityId id, EntityState state)
        {
            state.Exp = e["exp"]?.GetValue<long>() ?? 0;
            state.Level = e["level"]?.GetValue<int>() ?? 1;
            state.Proficiencies.Clear();
            if (e["proficiencies"] is JsonObject profs)
                foreach (KeyValuePair<string, JsonNode?> p in profs)
                    state.Proficiencies[ushort.Parse(p.Key)] = p.Value!.GetValue<int>();
            ReadMutations(e, state, clear: true);
            state.DirectionDirty = true;
            RecomputeDirection(id, state);
        }

        // ==================== IPassiveQuery 实现(03 §3.8) ====================

        public Fp32 HpPct(EntityId id)
        {
            if (!_world.Has<CompStats>(id)) return Fp32.Zero;
            ref CompStats stats = ref _world.Get<CompStats>(id);
            Fp32 max = GetMaxHp(id);
            return max.Raw <= 0 ? Fp32.Zero : stats.Hp / max;
        }

        public Fp32 MpPct(EntityId id)
        {
            if (!_world.Has<CompStats>(id)) return Fp32.Zero;
            ref CompStats stats = ref _world.Get<CompStats>(id);
            Fp32 max = Fp32.FromRaw(_states[id].Compiled[(int)StatKey.MaxMp]);
            return max.Raw <= 0 ? Fp32.Zero : stats.Mp / max;
        }

        public Cell Position(EntityId id) => _world.Has<CompPosition>(id) ? _world.Get<CompPosition>(id).Cell : default;

        public bool HasStatus(EntityId id, ushort statusId)
        {
            if (!_world.Has<CompStatuses>(id)) return false;
            ref CompStatuses statuses = ref _world.Get<CompStatuses>(id);
            return StatusEffectStack.Has(in statuses, statusId);
        }

        public int StatusStacks(EntityId id, ushort statusId)
        {
            if (!_world.Has<CompStatuses>(id)) return 0;
            ref CompStatuses statuses = ref _world.Get<CompStatuses>(id);
            return StatusEffectStack.TotalStacks(in statuses, statusId);
        }

        public ushort RaceOf(EntityId id) => _states.TryGetValue(id, out EntityState? state) ? state.RaceRef : (ushort)0;

        public EntityId OwnerOf(EntityId id) => _states.TryGetValue(id, out EntityState? state) ? state.OwnerRef : default;

        /// <summary>设置归属(驯服成功/领养;M1)。</summary>
        public void SetOwner(EntityId id, EntityId owner)
        {
            if (_states.TryGetValue(id, out EntityState? state)) state.OwnerRef = owner;
        }

        public ushort ClassOf(EntityId id) => _states.TryGetValue(id, out EntityState? state) ? state.ClassRef : (ushort)0;

        public ushort SpriteOf(EntityId id) => _states.TryGetValue(id, out EntityState? state) ? state.SpriteRef : (ushort)0;

        public int LevelOf(EntityId id) => _states.TryGetValue(id, out EntityState? state) ? state.Level : 0;

        public long ExpOf(EntityId id) => _states.TryGetValue(id, out EntityState? state) ? state.Exp : 0;

        /// <summary>当前存活的 NPC 角色实体数(城镇补生成判断用)。</summary>
        public int NpcCount()
        {
            int n = 0;
            foreach (KeyValuePair<EntityId, EntityState> kv in _states)
            {
                EntityId id = kv.Key;
                if (_states[id].Dead) continue;
                if (!_world.Has<CompNpc>(id)) continue;
                if (_world.Get<CompNpc>(id).Role == NpcRoles.None) continue;
                n++;
            }
            return n;
        }

        /// <summary>移除所有 NPC 角色实体(城镇 NPC 暂不启用;玩家/宠物/怪物不受影响)。</summary>
        public int RemoveNpcEntities()
        {
            var ids = new List<EntityId>();
            foreach (KeyValuePair<EntityId, EntityState> kv in _states)
            {
                EntityId id = kv.Key;
                if (!_world.Has<CompNpc>(id)) continue;
                if (_world.Get<CompNpc>(id).Role == NpcRoles.None) continue;
                ids.Add(id);
            }
            for (int i = 0; i < ids.Count; i++)
            {
                EntityId id = ids[i];
                _dispatcher.Remove(id);
                _world.Despawn(id);
                _states.Remove(id);
            }
            if (ids.Count > 0) _world.ReclaimDespawned();
            return ids.Count;
        }

        public ushort FactionOf(EntityId id) => 0; // M0:无阵营(M2 MoralityCore)

        public bool CooldownReady(EntityId id, ushort skillRef)
        {
            if (!_world.Has<CompSkills>(id)) return false;
            ref CompSkills skills = ref _world.Get<CompSkills>(id);
            for (int i = 0; i < skills.Count; i++)
            {
                if (skills.Slots[i].SkillRef == skillRef)
                    return _tick >= skills.Slots[i].ReadyTick;
            }
            return false;
        }

        public bool MovedSinceLastScan(EntityId id) => _worldCore.MovedRecently(id, _tick);

        public int TimeOfDayPhase => (int)Calendar.PhaseOfTick(_tick);

        public int Season => Calendar.SeasonOfTick(_tick);

        // ==================== 生成辅助 ====================

        private bool IsBlockedSpawn(Cell cell) => WorldCoreSystem.IsBlocked(_worldQuery.GetBlock(cell));
    }
}
