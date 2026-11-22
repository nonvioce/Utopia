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
        /// 0x001 TickEnd:状态到期(0x10E)→ 定时器回收 → 临时修正到期 → 死亡实体回收(generation++)。
        /// 注意:通用冷却(Cooldown=1)由 CombatCore Consume 消费,不进批量到期(M0 校准)。
        /// </summary>
        public void OnTickEnd(in SimEvent ev)
        {
            TickStatusEffects();
            TickStatusDecay();
            TickTimerExpire();
            TickTempModsExpire();
            ReclaimDead();
            TrySpawnWild();
        }

        /// <summary>
        /// 自然刷怪(M4):默认每 120 tick 尝试一次,野生配额/间隔/距离/昼夜由难度规则调整;
        /// 在玩家 8..24 格内按群系 spawn_rules 加权生成(夜晚规则优先由 night_only 过滤);生成走 0x104。
        /// 候选/权重使用世界种子+tick+序号哈希,无额外随机流状态(读档后可复现)。
        /// </summary>
        private void TrySpawnWild()
        {
            if (!_naturalSpawnsEnabled) return;
            int interval = WildSpawnIntervalTicks;
            if (_difficulty.MonsterSpawnIntervalMult.Raw != Fp32.OneRaw)
                interval = Math.Max(30, (Fp32.FromInt(WildSpawnIntervalTicks) * _difficulty.MonsterSpawnIntervalMult).ToIntRounded());
            if (_tick == 0 || _tick % (ulong)interval != 0) return;
            if (!_player.IsValid || !_world.Exists(_player)) return;
            if (!_states.TryGetValue(_player, out EntityState? playerState) || playerState.Dead) return;
            if (WildCount() >= _difficulty.MonsterMaxCount) return;

            Cell playerCell = _world.Get<CompPosition>(_player).Cell;
            for (int attempt = 0; attempt < WildSpawnAttempts; attempt++)
            {
                ulong h = SpawnHash(_worldSeed, _tick, attempt);
                int dx = (int)(h % 41) - 20;
                int dy = (int)((h >> 16) % 41) - 20;
                int dist = Math.Max(Math.Abs(dx), Math.Abs(dy));
                if (dist < 8 || dist > 24) continue;
                var cell = new Cell(playerCell.X + dx, playerCell.Y + dy);
                if (!_worldQuery.IsCellLoaded(cell)) continue;
                // 出生保护区块:开局所在的区块不自然刷怪(安全区)。
                if (_worldQuery.IsSpawnSafeChunk(cell)) continue;
                SpawnRuleSample sample = _worldQuery.SampleSpawnRule(cell);
                if (!sample.CanSpawn || sample.BlockId != 1) continue; // 仅草方块
                if (!_content.TryGetBiome(_worldQuery.SampleClimate(cell).BiomeRef, out BiomeDto biome))
                    continue;
                if (biome.SpawnRules.Length == 0) continue;

                bool night = sample.Light < 8;
                int total = 0;
                for (int i = 0; i < biome.SpawnRules.Length; i++)
                {
                    BiomeSpawnRule rule = biome.SpawnRules[i];
                    if (!RuleAllowed(rule, night, dist)) continue;
                    total += rule.Weight;
                }
                if (total <= 0) continue;

                int roll = (int)((h >> 32) % (ulong)total);
                int accum = 0;
                for (int i = 0; i < biome.SpawnRules.Length; i++)
                {
                    BiomeSpawnRule rule = biome.SpawnRules[i];
                    if (!RuleAllowed(rule, night, dist)) continue;
                    accum += rule.Weight;
                    if (roll >= accum) continue;
                    SpawnWildCreature(rule.RaceRef, rule.ClassRef, cell);
                    return;
                }
            }
        }

        /// <summary>
        /// 刷怪规则过滤(难度注入):种族/权重 → 昼夜门槛 → 难度距离修正 → 昼夜时段门槛。
        /// 困难档距离/时段与原样一致,保证逐位无操作。
        /// </summary>
        private bool RuleAllowed(in BiomeSpawnRule rule, bool night, int dist)
        {
            if (rule.RaceRef == 0 || rule.Weight <= 0) return false;
            if (rule.NightOnly && !night) return false;
            int minDist = Math.Max(1, rule.MinDistance + _difficulty.MonsterMinDistanceBonus);
            int maxDist = Math.Min(64, rule.MaxDistance + _difficulty.MonsterMaxDistanceBonus);
            if (dist < minDist || dist > maxDist) return false;
            if (night && !_difficulty.SpawnNight) return false;
            if (!night && !_difficulty.SpawnDay) return false;
            return true;
        }

        /// <summary>当前野生 AI 实体数(不含玩家/NPC/宠物;HUD/测试用)。</summary>
        public int WildMonsterCount => WildCount();

        private int WildCount()
        {
            int count = 0;
            foreach (KeyValuePair<EntityId, EntityState> kv in _states)
            {
                if (kv.Value.Dead) continue;
                // 只计自然刷怪;宠物(驯服)不算,Boss/刷怪塔产物/测试怪不算。
                if (!kv.Value.IsNatural) continue;
                if (_world.Has<CompTaming>(kv.Key)) continue;
                count++;
            }
            return count;
        }

        private void SpawnWildCreature(ushort race, ushort cls, Cell cell)
        {
            var spec = new SpawnSpecPayload(race, cls, cell, default, 0, isWild: true, isNatural: true);
            uint h = _arena.Alloc(spec);
            _bus.Publish(SimEvent.Directed(EventIds.SpawnRequest, default, default, Fp32.Zero, h));
            EntityId id = LastSpawned;
            if (!id.IsValid) return;

            // 野生怪:按 race id 约定推导掉落表(race:goblin → loot:goblin)+ 1 游戏日超时回收 + AI。
            if (_content.TryGetRace(race, out RaceDto raceDto)
                && raceDto.StringId.StartsWith("race:", System.StringComparison.Ordinal))
            {
                uint loot = _content.LootTableIdOf("loot:" + raceDto.StringId.Substring("race:".Length));
                if (loot != 0)
                {
                    var comp = new CompLoot();
                    comp.DropTableRefs[0] = loot;
                    comp.Count = 1;
                    _world.Add(id, in comp);
                }
            }
            _world.Add(id, new CompDespawnRule { RuleRef = 0, DespawnTick = _tick + SimClock.TicksPerDay });
            _world.Add(id, new CompAI
            {
                BrainRef = 0, ScheduleState = 0, HomeX = (short)cell.X, HomeY = (short)cell.Y,
            });
        }

        private static ulong SpawnHash(ulong seed, ulong tick, int attempt)
        {
            ulong z = seed ^ (tick * 0x9E3779B97F4A7C15UL)
                      ^ ((ulong)(uint)attempt * 0xBF58476D1CE4E5B9UL);
            z += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        /// <summary>
        /// 状态 tick_effects(DoT/HoT,M1):按存档状态行序 → tick_effects 行序执行;
        /// 每实体使用 StatusTick 独立随机流(chance 原语消耗序固定)。效果唯一出口仍是请求事件。
        /// </summary>
        private void TickStatusEffects()
        {
            int count = _world.Count<CompStats, CompStatuses>();
            if (count == 0) return;
            EntityId[] entities = new EntityId[count];
            int q = _world.QueryInto<CompStats, CompStatuses>(entities);

            for (int i = 0; i < q; i++)
            {
                EntityId id = entities[i];
                if (!_states.TryGetValue(id, out EntityState? state) || state.Dead) continue;
                ref CompStatuses statuses = ref _world.Get<CompStatuses>(id);
                if (statuses.Count == 0) continue;

                ref RngStream rng = ref RngOf(id, RngSalts.StatusTick);
                for (int s = 0; s < statuses.Count; s++)
                {
                    StatusEntry entry = statuses.Entries[s];
                    if (!_content.TryGetStatus(entry.StatusId, out StatusDto dto) || dto.TickEffects == null) continue;
                    for (int e = 0; e < dto.TickEffects.Length; e++)
                    {
                        var ctx = new EffectContext
                        {
                            Actor = entry.Source.IsValid ? entry.Source : id,
                            Target = id,
                            Value = Fp32.FromInt(entry.Stacks),
                            Rng = ref rng,
                            Depth = 0,
                            Sink = _sink,
                        };
                        _registry.Execute(ref ctx, in dto.TickEffects[e]);
                        if (state.Dead) break;
                    }
                    if (state.Dead) break;
                }
            }
        }

        private void TickStatusDecay()
        {
            int count = _world.Count<CompStats, CompStatuses>();
            if (count == 0) return;
            EntityId[] entities = new EntityId[count];
            int q = _world.QueryInto<CompStats, CompStatuses>(entities);

            Span<ushort> removed = stackalloc ushort[Buf16<StatusEntry>.Capacity];
            for (int i = 0; i < q; i++)
            {
                EntityId id = entities[i];
                if (!_states.TryGetValue(id, out EntityState? state) || state.Dead) continue;
                ref CompStatuses statuses = ref _world.Get<CompStatuses>(id);
                int n = StatusEffectStack.TickDecay(ref statuses, removed);
                if (n == 0) continue;
                Recompile(id);
                for (int r = 0; r < n; r++)
                {
                    var payload = new StatusRemovedPayload(StatusRemoveReasons.Expired);
                    uint h = _arena.Alloc(payload);
                    _bus.Publish(SimEvent.Broadcast(EventIds.StatusRemoved, id, default, Fp32.FromInt(removed[r]), h));
                }
            }
        }

        private void TickTimerExpire()
        {
            int count = _world.Count<CompTimers, CompStats>();
            if (count == 0) return;
            EntityId[] entities = new EntityId[count];
            int q = _world.QueryInto<CompTimers, CompStats>(entities);

            Span<ushort> expired = stackalloc ushort[Buf16<TimerEntry>.Capacity];
            for (int i = 0; i < q; i++)
            {
                ref CompTimers timers = ref _world.Get<CompTimers>(entities[i]);
                int n = TimerSystem.TickExpire(ref timers, _tick, expired);
                // M0:到期输出丢弃(状态类定时器的到期动作由各域在 M1+ 订阅处理;Cooldown 由 CombatCore Consume)
            }
        }

        private void TickTempModsExpire()
        {
            foreach (KeyValuePair<EntityId, EntityState> kv in _states)
            {
                EntityState state = kv.Value;
                if (state.Dead || state.TempMods == null || state.TempMods.Count == 0) continue;
                bool removed = false;
                for (int i = state.TempMods.Count - 1; i >= 0; i--)
                {
                    if (state.TempMods[i].ExpiresTick <= _tick)
                    {
                        state.TempMods.RemoveAt(i);
                        removed = true;
                    }
                }
                if (removed) Recompile(kv.Key);
            }
        }

        /// <summary>
        /// 复活玩家（表现层按 Enter 调用）：保留实体与成长数据，清空死亡/状态/生存压力，
        /// 移动到复活点并回满 HP/MP。物品掉落由 ItemCore 在死亡事件里完成。
        /// </summary>
        public bool RespawnPlayer(Cell cell)
        {
            if (!_player.IsValid || !_states.TryGetValue(_player, out EntityState? state) || !state.Dead)
                return false;
            if (!_world.Has<CompPosition>(_player) || !_world.Has<CompStats>(_player)) return false;

            state.Dead = false;
            state.LastDamageSource = default;
            if (_world.Has<CompStatuses>(_player)) _world.Get<CompStatuses>(_player) = default;
            ref CompPosition pos = ref _world.Get<CompPosition>(_player);
            pos.Cell = cell;
            if (_world.Has<CompNeeds>(_player))
            {
                ref CompNeeds needs = ref _world.Get<CompNeeds>(_player);
                needs.Hunger = Fp32.One;
                needs.Thirst = Fp32.One;
                needs.BodyTemp = Fp32.FromInt(20);
                needs.Disease = Fp32.Zero;
            }
            Recompile(_player);
            ref CompStats stats = ref _world.Get<CompStats>(_player);
            stats.Hp = Fp32.FromRaw(state.Compiled[(int)StatKey.MaxHp]);
            stats.Mp = Fp32.FromRaw(state.Compiled[(int)StatKey.MaxMp]);
            return true;
        }

        private void ReclaimDead()
        {
            List<EntityId>? dead = null;
            foreach (KeyValuePair<EntityId, EntityState> kv in _states)
            {
                if (!kv.Value.Dead) continue;
                if (kv.Key == _player) continue; // 玩家尸体保留到显式复活（保留成长/装备数据）
                dead ??= new List<EntityId>(4);
                dead.Add(kv.Key);
            }

            for (int i = 0; i < (dead?.Count ?? 0); i++)
            {
                _world.Despawn(dead![i]);
                _dispatcher.Remove(dead[i]); // 被动订阅随实体清除,避免索引/周期表泄漏
                _states.Remove(dead[i]);
            }

            // 世界 despawn 队列统一回收(超时回收/域模块直接 Despawn 的实体也可能入队;
            // 回收后 generation+1,防悬垂)。回收后清理其残留状态(非 Dead 标记的 despawn 路径)。
            _world.ReclaimDespawned();

            List<EntityId>? stale = null;
            foreach (KeyValuePair<EntityId, EntityState> kv in _states)
            {
                if (_world.Exists(kv.Key)) continue; // generation 已翻转 = 该实体已被回收
                stale ??= new List<EntityId>(4);
                stale.Add(kv.Key);
            }
            for (int i = 0; i < (stale?.Count ?? 0); i++)
            {
                _dispatcher.Remove(stale![i]);
                _states.Remove(stale[i]);
            }
        }

        // ==================== 属性编译 ====================

        /// <summary>基础属性(M0 公式:种族主属性 → 派生属性;数值来自 data/rules/combat.json)。</summary>
        private void CompileBaseStats(EntityState state, in RaceDto race, bool isWild = false)
        {
            CombatRulesDto r = _content.CombatRules;

            state.Base[(int)StatKey.Str] = Fp32.FromInt(race.Str).Raw;
            state.Base[(int)StatKey.Agi] = Fp32.FromInt(race.Agi).Raw;
            state.Base[(int)StatKey.Int] = Fp32.FromInt(race.Int).Raw;
            state.Base[(int)StatKey.Vit] = Fp32.FromInt(race.Vit).Raw;

            Fp32 vit = Fp32.FromInt(race.Vit);
            Fp32 str = Fp32.FromInt(race.Str);
            Fp32 agi = Fp32.FromInt(race.Agi);
            Fp32 intel = Fp32.FromInt(race.Int);

            state.Base[(int)StatKey.MaxHp] = (Fp32.FromInt(r.HpBase) + vit * Fp32.FromInt(r.HpPerConstitution)).Raw;
            state.Base[(int)StatKey.MaxMp] = (Fp32.FromInt(r.MpBase) + intel * Fp32.FromInt(r.MpPerIntellect)).Raw;
            state.Base[(int)StatKey.Attack] = (Fp32.FromInt(r.AttackBase) + str * Fp32.FromInt(r.AttackPerStrength)).Raw;
            state.Base[(int)StatKey.Armor] = (agi / Fp32.FromInt(r.ArmorDivisor)).Raw;
            state.Base[(int)StatKey.Resist] = (intel / Fp32.FromInt(r.ResistDivisor)).Raw;
            state.Base[(int)StatKey.MoveSpeed] = (r.MoveBase + agi / Fp32.FromInt(r.MovePerAgilityDivisor)).Raw;
            state.Base[(int)StatKey.AttackSpeed] = Fp32.One.Raw;
            state.Base[(int)StatKey.CritChance] = r.CritBase.Raw;
            state.Base[(int)StatKey.CritMult] = r.CritMult.Raw;
            state.Base[(int)StatKey.DamageOut] = Fp32.One.Raw;
            state.Base[(int)StatKey.CooldownMult] = Fp32.One.Raw;
            state.Base[(int)StatKey.CostMult] = Fp32.One.Raw;
            state.Base[(int)StatKey.ExpRate] = Fp32.One.Raw;
            // D.2 免疫值是“0..1 的免疫量”,基础 0(无免疫);由技能 stat_add 叠加。
            // 其余键(HpRegen/MpRegen/Lifesteal/Reflect/DropRate/ShieldPool)= 0

            // M5:职业每级成长(stat_growth.per_level;只支持加法)。
            if (state.Level > 1)
            {
                int levels = state.Level - 1;
                for (int i = 0; i < state.Growth.Length; i++)
                {
                    StatModifier g = state.Growth[i];
                    if (g.Mode != StatMode.Add || g.StatKey == 0 || g.StatKey >= StatCount) continue;
                    long sum = (long)state.Base[g.StatKey] + (long)g.Value.Raw * levels;
                    state.Base[g.StatKey] = (int)Math.Clamp(sum, int.MinValue, int.MaxValue);
                }
            }

            // 难度:野生怪派生属性缩放(困难档 = 1,原样;玩家/NPC/宠物 isWild=false 跳过)。
            ApplyWildStatScaling(state, isWild);
        }

        /// <summary>职业成长读取(读档/升级用;无职业 = 空)。</summary>
        private StatModifier[] GrowthOf(ushort classRef)
            => classRef != 0 && _content.TryGetClass(classRef, out ClassDto cls)
                ? (cls.StatGrowth ?? Array.Empty<StatModifier>())
                : Array.Empty<StatModifier>();

        /// <summary>
        /// 重编译全部派生属性与哈希(脏标记 → O(1) 查询,02 §2.7)。
        /// 顺序即契约:add 总序 = 永久 → 临时 → 静态被动 → 状态(各自行序);
        /// mult 连乘序 = 永久 → 临时 → 静态被动 → 状态。
        /// </summary>
        private void Recompile(EntityId id)
        {
            EntityState state = _states[id];
            RecompilesThisTick++;

            // ---- 第零趟:永久修正来源表 → 聚合 Add/Mult(行序 = 应用序,舍入顺序稳定) ----
            RebuildPermanentAggregates(state);

            // ---- 第一趟:加法合计(固定序:基础 → 永久 → 临时 → 静态被动 → 状态) ----
            Span<int> addTotal = stackalloc int[StatCount];
            for (int k = 1; k < StatCount; k++)
                addTotal[k] = CheckedAdd(state.Base[k], state.Add[k], (ushort)k);
            AccumulateAdds(state, ref addTotal);
            if (_world.Has<CompStatuses>(id))
                AccumulateStatusAdds(id, ref addTotal);
            Span<int> staticMult = stackalloc int[StatCount];
            staticMult.Fill(Fp32.OneRaw);
            AccumulateStaticPassives(id, ref addTotal, staticMult);

            // ---- 第二趟:乘法连乘(固定序) ----
            Span<int> multTotal = stackalloc int[StatCount];
            multTotal.Fill(Fp32.OneRaw);
            for (int k = 1; k < StatCount; k++)
                if (state.Mult[k] != Fp32.OneRaw)
                    multTotal[k] = (Fp32.FromRaw(multTotal[k]) * Fp32.FromRaw(state.Mult[k])).Raw;
            if (state.TempMods != null)
            {
                for (int i = 0; i < state.TempMods.Count; i++)
                {
                    TempMod mod = state.TempMods[i];
                    if (mod.Mode == StatModes.Mult)
                        multTotal[mod.StatKey] = (Fp32.FromRaw(multTotal[mod.StatKey]) * mod.Value).Raw;
                }
            }
            for (int k = 1; k < StatCount; k++)
                if (staticMult[k] != Fp32.OneRaw)
                    multTotal[k] = (Fp32.FromRaw(multTotal[k]) * Fp32.FromRaw(staticMult[k])).Raw;
            if (_world.Has<CompStatuses>(id))
                AccumulateStatusMults(id, ref multTotal);

            // ---- 第三趟:编译 + 哈希 ----
            for (int k = 1; k < StatCount; k++)
                state.Compiled[k] = (Fp32.FromRaw(addTotal[k]) * Fp32.FromRaw(multTotal[k])).Raw;

            ref CompStatBlock block = ref _world.Get<CompStatBlock>(id);
            block.BaseHash = FnvOver(state.Base);
            block.AdditiveHash = FnvOver(state.Add);
            block.MultHash = FnvOver(state.Mult);

            ref CompStats stats = ref _world.Get<CompStats>(id);
            stats.StatHash = FnvOver(state.Compiled);
            stats.ModifierVersion++;

            // 移动速度同步到 CompMovement(WorldCore 移动系统消费)
            if (_world.Has<CompMovement>(id))
                _world.Get<CompMovement>(id).Speed = Fp32.FromRaw(state.Compiled[(int)StatKey.MoveSpeed]);
        }

        /// <summary>
        /// 永久修正来源表重算聚合(装备/被动/变异统一记账):Add 累加、Mult 按行序连乘。
        /// 无来源表 = 空聚合(Add 0 / Mult 1)。
        /// </summary>
        private static void RebuildPermanentAggregates(EntityState state)
        {
            state.Add.AsSpan().Clear();
            state.Mult.AsSpan().Fill(Fp32.OneRaw);
            if (state.PermanentMods == null) return;
            for (int i = 0; i < state.PermanentMods.Count; i++)
            {
                PermMod mod = state.PermanentMods[i];
                if (mod.Mode == StatModes.Add)
                {
                    long sum = (long)state.Add[mod.StatKey] + mod.Value.Raw;
                    if (sum > int.MaxValue || sum < int.MinValue)
                        throw new SimException($"0x101 加法修正溢出:statKey {mod.StatKey}");
                    state.Add[mod.StatKey] = (int)sum;
                }
                else
                {
                    state.Mult[mod.StatKey] = (Fp32.FromRaw(state.Mult[mod.StatKey]) * mod.Value).Raw;
                }
            }
        }

        /// <summary>临时加法修正合并(行序)。</summary>
        private static void AccumulateAdds(EntityState state, ref Span<int> addTotal)
        {
            if (state.TempMods == null) return;
            for (int i = 0; i < state.TempMods.Count; i++)
            {
                TempMod mod = state.TempMods[i];
                if (mod.Mode == StatModes.Add)
                {
                    long sum = (long)addTotal[mod.StatKey] + mod.Value.Raw;
                    if (sum > int.MaxValue || sum < int.MinValue)
                        throw new SimException($"属性编译加法溢出:statKey {mod.StatKey}");
                    addTotal[mod.StatKey] = (int)sum;
                }
            }
        }

        /// <summary>状态携带的加法修正合并(状态行序 → stat_mods 行序,03 §3.4)。</summary>
        private void AccumulateStatusAdds(EntityId id, ref Span<int> addTotal)
        {
            ref CompStatuses statuses = ref _world.Get<CompStatuses>(id);
            Span<StatModifier> mods = stackalloc StatModifier[StatCount * 2];
            int n = StatusEffectStack.QueryModifiers(in statuses, _content, mods);
            for (int i = 0; i < n; i++)
            {
                StatModifier m = mods[i];
                if (m.Mode == StatMode.Add)
                {
                    long sum = (long)addTotal[m.StatKey] + m.Value.Raw;
                    if (sum > int.MaxValue || sum < int.MinValue)
                        throw new SimException($"属性编译加法溢出:statKey {m.StatKey}");
                    addTotal[m.StatKey] = (int)sum;
                }
            }
        }

        /// <summary>状态携带的乘法修正连乘(行序,舍入顺序即契约)。</summary>
        private void AccumulateStatusMults(EntityId id, ref Span<int> multTotal)
        {
            ref CompStatuses statuses = ref _world.Get<CompStatuses>(id);
            Span<StatModifier> mods = stackalloc StatModifier[StatCount * 2];
            int n = StatusEffectStack.QueryModifiers(in statuses, _content, mods);
            for (int i = 0; i < n; i++)
            {
                StatModifier m = mods[i];
                if (m.Mode == StatMode.Mult)
                    multTotal[m.StatKey] = (Fp32.FromRaw(multTotal[m.StatKey]) * m.Value).Raw;
            }
        }

        private static int CheckedAdd(int current, int addRaw, ushort statKey)
        {
            long sum = (long)current + addRaw;
            if (sum > int.MaxValue || sum < int.MinValue)
                throw new SimException($"属性编译加法溢出:statKey {statKey}");
            return (int)sum;
        }

        /// <summary>FNV-1a 32 位数组哈希(视图失效判定)。</summary>
        private static int FnvOver(int[] values)
        {
            uint hash = 2166136261;
            for (int i = 0; i < values.Length; i++)
            {
                hash ^= (uint)values[i];
                hash *= 16777619;
                hash ^= (uint)values[i] >> 16;
                hash *= 16777619;
            }
            return (int)hash;
        }

        // ==================== 状态栈工具 ====================

        private static bool RemoveStatusEntries(ref CompStatuses statuses, ushort statusId)
        {
            Span<StatusEntry> entries = statuses.Entries.AsSpan();
            int write = 0;
            bool removed = false;
            for (int i = 0; i < statuses.Count; i++)
            {
                if (entries[i].StatusId == statusId) { removed = true; continue; }
                entries[write++] = entries[i];
            }
            statuses.Count = (byte)write;
            return removed;
        }

        /// <summary>按行序消耗护盾层数,返回是否整体耗尽移除。</summary>
        private static bool ConsumeStacks(ref CompStatuses statuses, ushort statusId, byte stacksToConsume)
        {
            Span<StatusEntry> entries = statuses.Entries.AsSpan();
            int consume = stacksToConsume;
            int write = 0;
            for (int i = 0; i < statuses.Count; i++)
            {
                ref StatusEntry e = ref entries[i];
                if (e.StatusId != statusId) { entries[write++] = e; continue; }
                if (consume >= e.Stacks)
                {
                    consume -= e.Stacks; // 该条目耗尽,移除
                    continue;
                }
                e.Stacks = (byte)(e.Stacks - consume);
                consume = 0;
                entries[write++] = e;
            }
            bool removedAny = write < statuses.Count;
            statuses.Count = (byte)write;
            return removedAny;
        }

        private static void AddPassiveRefs(ref CompPassives passives, ReadOnlySpan<uint> refs)
        {
            for (int i = 0; i < refs.Length; i++)
            {
                if (passives.Count >= MaxPassives) break;
                passives.Refs[passives.Count] = refs[i];
                passives.Levels[passives.Count] = 1;
                passives.Count++;
            }
        }

        /// <summary>重建该实体的被动事件订阅(连同等级一起传给 TriggerDispatcher)。</summary>
        private void RebuildPassiveSubs(EntityId id)
        {
            if (!_world.Has<CompPassives>(id)) return;
            ref CompPassives passives = ref _world.Get<CompPassives>(id);
            _dispatcher.Rebuild(id, passives.Refs.AsReadOnlySpan().Slice(0, passives.Count),
                passives.Levels.AsReadOnlySpan().Slice(0, passives.Count), _content);
        }

        /// <summary>职业技能槽装配(0x104 生成时;野生怪无职业无技能)。</summary>
        private void AssignClassSkills(EntityId id, in ClassDto cls)
        {
            ref CompSkills skills = ref _world.Get<CompSkills>(id);
            int slotCount = Math.Min(cls.SkillSlots.Length, Buf8<SkillSlot>.Capacity);
            for (int i = 0; i < slotCount; i++)
                skills.Slots[i] = new SkillSlot
                {
                    SkillRef = cls.SkillSlots[i], ReadyTick = 0, Level = 1,
                    Source = (byte)SkillSource.Class,
                };
            skills.Count = (byte)slotCount;
            skills.ClassCount = (byte)slotCount;
        }

        /// <summary>追加初始技能(种族/开局/支线),按来源去重;不覆盖职业技能槽。</summary>
        private void AddInitialSkills(EntityId id, ReadOnlySpan<ushort> refs, SkillSource source)
        {
            if (refs.Length == 0) return;
            ref CompSkills skills = ref _world.Get<CompSkills>(id);
            for (int i = 0; i < refs.Length; i++)
            {
                ushort skillRef = refs[i];
                if (skillRef == 0) continue;
                if (!_content.TryGetSkill(skillRef, out SkillDto dto)) continue;
                if (dto.Kind != SkillKind.Active)
                {
                    // 种族/支线给的被动型特殊技能:进 CompPassives。
                    ref CompPassives passives = ref _world.Get<CompPassives>(id);
                    if (passives.Count >= MaxPassives) continue;
                    bool known = false;
                    for (int p = 0; p < passives.Count; p++)
                        if (passives.Refs[p] == skillRef) { known = true; break; }
                    if (known) continue;
                    passives.Refs[passives.Count] = skillRef;
                    passives.Levels[passives.Count] = 1;
                    passives.Count++;
                    continue;
                }
                if (skills.Count >= Buf8<SkillSlot>.Capacity) continue;
                bool owned = false;
                for (int s = 0; s < skills.Count; s++)
                    if (skills.Slots[s].SkillRef == skillRef) { owned = true; break; }
                if (owned) continue;
                skills.Slots[skills.Count++] = new SkillSlot
                {
                    SkillRef = skillRef, ReadyTick = 0, Level = 1, Source = (byte)source,
                };
            }
        }

        /// <summary>主动槽默认填前两个主动技能(玩家/可选 NPC;无技能时留空)。</summary>
        private void AutoAssignActiveSlotsFor(EntityId id)
        {
            if (!_world.Has<CompActiveSlots>(id) || !_world.Has<CompSkills>(id)) return;
            ref CompSkills skills = ref _world.Get<CompSkills>(id);
            ref CompActiveSlots active = ref _world.Get<CompActiveSlots>(id);
            if (active.Count > 0) return;
            int count = 0;
            for (int i = 0; i < skills.Count && count < 2; i++)
            {
                if (skills.Slots[i].SkillRef == 0) continue;
                active.Slots[count++] = skills.Slots[i].SkillRef;
            }
            active.Count = (byte)count;
        }

        /// <summary>按(优先级降序, ID 升序)排序——同触发点求值序第一/第二键(01 §1.7)。</summary>
        /// <summary>种族/职业同名被动去重(保留首个;Levels 同步)。</summary>
        private static void DedupePassives(ref CompPassives passives)
        {
            Span<uint> refs = passives.Refs.AsSpan();
            Span<byte> levels = passives.Levels.AsSpan();
            int write = 0;
            for (int i = 0; i < passives.Count; i++)
            {
                bool dup = false;
                for (int j = 0; j < write; j++)
                    if (refs[j] == refs[i]) { dup = true; break; }
                if (dup) continue;
                refs[write] = refs[i];
                levels[write] = levels[i];
                write++;
            }
            passives.Count = (byte)write;
        }

        private void SortPassives(ref CompPassives passives)
        {
            // 简单插入排序(≤20 项),确定性;Refs 与 Levels 同步换位
            Span<uint> refs = passives.Refs.AsSpan();
            Span<byte> levels = passives.Levels.AsSpan();
            for (int i = 1; i < passives.Count; i++)
            {
                uint key = refs[i];
                byte keyLevel = levels[i];
                int j = i - 1;
                while (j >= 0 && ComparePassives(refs[j], key) > 0)
                {
                    refs[j + 1] = refs[j];
                    levels[j + 1] = levels[j];
                    j--;
                }
                refs[j + 1] = key;
                levels[j + 1] = keyLevel;
            }
        }

        private int ComparePassives(uint a, uint b)
        {
            _content.TryGetSkill((ushort)a, out SkillDto pa);
            _content.TryGetSkill((ushort)b, out SkillDto pb);
            int c = pb.Priority.CompareTo(pa.Priority); // 优先级降序
            return c != 0 ? c : pa.Id.CompareTo(pb.Id); // ID 升序(句柄 = ID 字典序)
        }

        // ==================== IEntityQuery 实现 ====================

        public EntityHandle Get(EntityId id) => new EntityHandle(id, IsAlive(id));

        public ref readonly CompStats GetStats(EntityId id) => ref _world.Get<CompStats>(id);

        public ReadOnlySpan<uint> GetPassives(EntityId id)
        {
            ref CompPassives passives = ref _world.Get<CompPassives>(id);
            return passives.Refs.AsReadOnlySpan().Slice(0, passives.Count);
        }

        public ReadOnlySpan<StatusEntry> GetStatuses(EntityId id)
        {
            ref CompStatuses statuses = ref _world.Get<CompStatuses>(id);
            return statuses.Entries.AsReadOnlySpan().Slice(0, statuses.Count);
        }

        public bool IsAlive(EntityId id)
        {
            return _world.Exists(id) && _states.TryGetValue(id, out EntityState? state) && !state.Dead;
        }

        public bool HasMutation(EntityId id, ushort mutationRef)
            => _states.TryGetValue(id, out EntityState? state) && state.Mutations.Contains(mutationRef);

        public ushort[] MutationsOf(EntityId id)
            => _states.TryGetValue(id, out EntityState? state) ? state.Mutations.ToArray() : Array.Empty<ushort>();

        public int MutationReachBonus(EntityId id)
        {
            if (!_states.TryGetValue(id, out EntityState? state) || state.Mutations.Count == 0) return 0;
            int bonus = 0;
            for (int i = 0; i < state.Mutations.Count; i++)
            {
                ushort mutation = state.Mutations[i];
                if (!_content.TryGetMutation(mutation, out MutationDto dto)) continue;
                // 条件变异的 reach_bonus 同样只在条件满足(已激活)时生效。
                if (IsConditionalMutation(mutation, out _) && !IsActiveConditional(state, mutation)) continue;
                bonus += dto.ReachBonus;
            }
            return bonus;
        }

        public StatBlockView GetStatView(EntityId id)
        {
            EntityState state = _states[id];
            return new StatBlockView(
                Fp32.FromRaw(state.Compiled[(int)StatKey.Armor]),
                Fp32.FromRaw(state.Compiled[(int)StatKey.Resist]),
                Fp32.FromRaw(state.Compiled[(int)StatKey.Lifesteal]),
                Fp32.FromRaw(state.Compiled[(int)StatKey.Reflect]),
                Fp32.FromRaw(state.Compiled[(int)StatKey.DamageOut]));
        }

    }
}
