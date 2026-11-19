using System;
using System.Collections.Generic;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using SimCore.Save;
using SimCore.Domain.EntityCore;
using System.Text.Json.Nodes;
using DomainItem = SimCore.Domain.ItemCore;

namespace SimCore.Domain.CombatCore
{
    /// <summary>
    /// 战斗查询接口(04 §4.3):技能冷却/攻速/施法状态的只读视图。
    /// </summary>
    public interface ICombatQuery
    {
        /// <summary>技能剩余冷却 tick(0 = 就绪;无该技能 = -1)。</summary>
        int Cooldown(EntityId id, ushort skillRef);

        /// <summary>攻速(次/秒口径的 Fp32,1 = 每 30 tick 一击)。</summary>
        Fp32 AttackSpeed(EntityId id);

        /// <summary>是否正在施法(M0 施法时间恒 0,恒 false)。</summary>
        bool IsCasting(EntityId id);
    }

    /// <summary>
    /// CombatCore(04 §4.3):技能结算、平 A、伤害管线、死亡归因与掉落。
    ///
    /// <para><b>M0 子集</b>:1 个指向性投射物技能 + 平 A + 暴击 + 伤害/死亡 + 单条目掉落表;
    /// 无多技能/蓝耗回复/熟练度。</para>
    ///
    /// <para><b>伤害管线位置</b>(03 §3.5 职责边界):平 A 与技能命中由本域调 DamagePipeline.Resolve
    /// → 0x102(consume 护盾)→ 0x100;被动附伤(damage 原语)走直伤路径(不经管线)。</para>
    ///
    /// <para><b>M0 校准</b>:
    /// <list type="bullet">
    /// <item>技能冷却以 CompSkills.ReadyTick 为准(CompTimers.Cooldown 归平 A 专用);</item>
    /// <item>指向性技能目标 = 攻击锁定目标(C1 BasicAttack 先行锁定,M1 接方向枚举施法);</item>
    /// <item>随机流:暴击/掉落按实体 Fork 缓存子流;技能效果共用世界被动流(Fork(Passive))。</item>
    /// </list></para>
    /// </summary>
    public sealed partial class CombatCore : ICombatQuery, ISaveSource
    {
        // ==================== 依赖 ====================

        private readonly IWorld _world;
        private readonly IEventBus _bus;
        private readonly TickArena _arena;
        private readonly IContent _content;
        private readonly IEntityQuery _entities;
        private readonly EffectRegistry _registry;
        private readonly ArchetypeId _projectileArchetype;

        /// <summary>技能效果随机流(世界被动流,M0 共享;03 §3.8 校准)。非 readonly:效果上下文需 ref 访问。</summary>
        private RngStream _fxRng;

        /// <summary>护盾状态句柄(装配期解析)。</summary>
        private readonly ushort _shieldStatusId;

        // ==================== 状态 ====================

        /// <summary>攻击锁定目标:攻击者 → 目标(平 A 与指向性技能共用)。</summary>
        private readonly Dictionary<EntityId, EntityId> _attackTargets = new Dictionary<EntityId, EntityId>();

        /// <summary>每实体暴击子流(Fork(critSalt) 缓存,03 §3.1 同实体同用途只 Fork 一次)。</summary>
        private readonly Dictionary<EntityId, RngStream> _critStreams = new Dictionary<EntityId, RngStream>();

        /// <summary>每实体掉落子流(Fork(lootSalt))。</summary>
        private readonly Dictionary<EntityId, RngStream> _lootStreams = new Dictionary<EntityId, RngStream>();

        /// <summary>投射物路径缓存:投射物 → 路径点。</summary>
        private readonly Dictionary<EntityId, Cell[]> _projPaths = new Dictionary<EntityId, Cell[]>();

        /// <summary>投射物施法者:投射物 → 施法者(伤害归因)。</summary>
        private readonly Dictionary<EntityId, EntityId> _projCasters = new Dictionary<EntityId, EntityId>();

        /// <summary>读条中的技能(M4:cast_time_ticks &gt; 0;受伤打断)。</summary>
        private readonly List<PendingCast> _pendingCasts = new List<PendingCast>(8);

        private readonly struct PendingCast
        {
            public readonly EntityId Actor;
            public readonly EntityId Target;
            public readonly ushort SkillRef;
            public readonly ulong DueTick;

            public PendingCast(EntityId actor, EntityId target, ushort skillRef, ulong dueTick)
            {
                Actor = actor;
                Target = target;
                SkillRef = skillRef;
                DueTick = dueTick;
            }
        }

        /// <summary>是否正在读条(表现层施法条/测试)。</summary>
        public bool IsCasting(EntityId id)
        {
            for (int i = 0; i < _pendingCasts.Count; i++)
                if (_pendingCasts[i].Actor == id) return true;
            return false;
        }

        private ulong _tick;

        public CombatCore(IWorld world, IEventBus bus, TickArena arena, IContent content,
            IEntityQuery entities, EffectRegistry registry, ArchetypeId projectileArchetype, ulong worldSeed)
        {
            _world = world;
            _bus = bus;
            _arena = arena;
            _content = content;
            _entities = entities;
            _registry = registry;
            _projectileArchetype = projectileArchetype;
            _shieldStatusId = content.StatusIdOf("status:shield");
            _fxRng = RngStream.Create(worldSeed).Fork(RngSalts.Passive);
        }

        /// <summary>注入物品查询(武器耐久消耗;SimEngine 在 ItemCore 构造后调用)。</summary>
        public void SetItemQuery(SimCore.Domain.ItemCore.IItemQuery items) => _itemQuery = items;

        private SimCore.Domain.ItemCore.IItemQuery? _itemQuery;

        /// <summary>每 tick 起始由 SimEngine 调用(时钟口径)。</summary>
        public void BeginTick(ulong tick) => _tick = tick;

        /// <summary>清空瞬态表(读档重建前;M1)。</summary>
        public void ResetForLoad()
        {
            _attackTargets.Clear();
            _critStreams.Clear();
            _lootStreams.Clear();
            _projPaths.Clear();
            _projCasters.Clear();
            _pendingCasts.Clear();
        }

        /// <summary>写出(M1):每实体暴击/掉落子流状态(投射物/攻击锁为 tick 内瞬态,不入档)。</summary>
        public void WriteSave(SaveWriter w)
        {
            JsonObject s = w.Section("combat");
            s["crit"] = RngMapToJson(_critStreams);
            s["loot"] = RngMapToJson(_lootStreams);
        }

        /// <summary>读回:重建暴击/掉落子流状态。</summary>
        public void LoadSave(SaveReader r)
        {
            ResetForLoad();
            JsonObject? s = r.Section("combat");
            if (s == null) return;
            ReadRngMap(s["crit"] as JsonArray, _critStreams);
            ReadRngMap(s["loot"] as JsonArray, _lootStreams);
        }

        private static JsonArray RngMapToJson(Dictionary<EntityId, RngStream> map)
        {
            var ids = new List<EntityId>(map.Keys);
            ids.Sort(static (a, b) => a.Value.CompareTo(b.Value));
            var arr = new JsonArray();
            for (int i = 0; i < ids.Count; i++)
            {
                (ulong s0, ulong s1) = map[ids[i]].State;
                arr.Add(new JsonObject { ["id"] = ids[i].Value, ["s0"] = s0, ["s1"] = s1 });
            }
            return arr;
        }

        private static void ReadRngMap(JsonArray? arr, Dictionary<EntityId, RngStream> map)
        {
            if (arr == null) return;
            foreach (JsonNode? node in arr)
            {
                if (node is not JsonObject e) continue;
                map[new EntityId(e["id"]!.GetValue<uint>())] =
                    RngStream.FromState(e["s0"]!.GetValue<ulong>(), e["s1"]!.GetValue<ulong>());
            }
        }

        // ==================== tick 逻辑(系统序列顺位 4,02 §2.8) ====================

        /// <summary>Combat 槽位 tick:读条结算 → 投射物推进 → 平 A 计时。</summary>
        public void Tick()
        {
            TickPendingCasts();
            TickProjectiles();
            TickBasicAttacks();
        }

        /// <summary>投射物推进(04 §4.3):t += 1,沿 Bresenham 路径步进,到达即命中结算。</summary>
        private void TickProjectiles()
        {
            int count = _world.Count<CompProjectile, CompPosition>();
            if (count == 0) return;
            EntityId[] entities = new EntityId[count];
            int q = _world.QueryInto<CompProjectile, CompPosition>(entities);

            for (int i = 0; i < q; i++)
            {
                EntityId projId = entities[i];
                if (!_projPaths.TryGetValue(projId, out Cell[]? path) || !_projCasters.TryGetValue(projId, out EntityId caster))
                {
                    _world.Despawn(projId); // 状态丢失的投射物直接回收
                    continue;
                }

                ref CompProjectile proj = ref _world.Get<CompProjectile>(projId);
                ref CompPosition pos = ref _world.Get<CompPosition>(projId);
                if (!_content.TryGetSkill(proj.SkillRef, out SkillDto skill))
                {
                    _world.Despawn(projId);
                    CleanupProjectile(projId);
                    continue;
                }

                proj.T += Fp32.One; // 每 tick 前进 1 tick
                int idx = Math.Min((proj.T * skill.ProjectileSpeed).ToIntRounded(), path.Length - 1);
                pos.Cell = path[idx];

                if (idx == path.Length - 1)
                {
                    // 到达:命中结算
                    EntityId hit = FindEntityAtCell(pos.Cell, caster);
                    ResolveProjectileHit(projId, caster, in proj, pos.Cell, hit, in skill);
                    _world.Despawn(projId); // 排队回收(tick 末)
                    CleanupProjectile(projId);
                }
            }
        }

        /// <summary>平 A 计时(04 §4.3):锁定目标 + 攻速计时(CompTimers.Cooldown),到期结算。</summary>
        private void TickBasicAttacks()
        {
            // 确定性:字典遍历顺序不可作为攻击结算顺序;按 EntityId 升序复制后遍历。
            var attackers = new List<EntityId>(_attackTargets.Keys);
            attackers.Sort(static (a, b) => a.Value.CompareTo(b.Value));
            for (int i = 0; i < attackers.Count; i++)
            {
                EntityId attacker = attackers[i];
                if (!_attackTargets.TryGetValue(attacker, out EntityId target)) continue;
                if (!_entities.IsAlive(attacker) || !_world.Has<CompTimers>(attacker)) continue;

                // 目标死亡/超距解除锁定
                if (!_entities.IsAlive(target))
                {
                    _attackTargets.Remove(attacker);
                    continue;
                }
                ref CompPosition attackerPos = ref _world.Get<CompPosition>(attacker);
                ref CompPosition targetPos = ref _world.Get<CompPosition>(target);
                // 平 A 射程:近战 1 格;弓等远程武器读物品 attack_range(超距等待靠近)。
                int range = BasicAttackRange(attacker);
                if (GridMath.Chebyshev(attackerPos.Cell, targetPos.Cell) > range) continue;

                ref CompTimers timers = ref _world.Get<CompTimers>(attacker);
                if (TimerSystem.Consume(ref timers, (ushort)TimerId.Cooldown, _tick))
                {
                    PerformBasicAttack(attacker, target);
                    SetBasicAttackCooldown(attacker, ref timers);
                }
                else if (!TimerSystem.Has(in timers, (ushort)TimerId.Cooldown))
                {
                    SetBasicAttackCooldown(attacker, ref timers);
                }
            }
        }

        /// <summary>平 A 射程:近战 1 格;弓等远程武器读物品 attack_range。</summary>
        private int BasicAttackRange(EntityId attacker)
        {
            int range = 1;
            if (_itemQuery != null && _content.TryGetItem(_itemQuery.GetEquipped(attacker, 1), out ItemDto weapon)
                && weapon.AttackRange > range)
            {
                range = weapon.AttackRange;
            }
            return range;
        }

        private void SetBasicAttackCooldown(EntityId attacker, ref CompTimers timers)
        {
            Fp32 atkSpeed = _entities.GetStat(attacker, StatKey.AttackSpeed);
            Fp32 interval = Fp32.FromInt(_content.CombatRules.BasicAttackIntervalTicks)
                / (atkSpeed.Raw <= 0 ? Fp32.One : atkSpeed);
            TimerSystem.Set(ref timers, (ushort)TimerId.Cooldown, _tick, Math.Max(1, interval.ToIntRounded()));
        }

        /// <summary>平 A 结算:暴击 → 管线 → 0x102(consume)→ 0x100 → 0x129(04 §4.3)。</summary>
        private void PerformBasicAttack(EntityId attacker, EntityId target)
        {
            // 弹药:弓等远程武器每击消耗 1;弹药耗尽则不结算(也不消耗暴击 RNG,保持确定性)。
            if (_itemQuery != null && _content.TryGetItem(_itemQuery.GetEquipped(attacker, 1), out ItemDto ammoWeapon)
                && ammoWeapon.AmmoItem != 0
                && !_itemQuery.ConsumeOne(attacker, ammoWeapon.AmmoItem, DomainItem.TransferReasons.Consume))
            {
                return;
            }
            if (!_critStreams.TryGetValue(attacker, out RngStream crit))
            {
                // 每实体暴击子流:worldSeed 根流的 Fork,同实体只 Fork 一次(03 §3.1)
                crit = _fxRng.Fork((ulong)attacker.Value ^ RngSalts.Crit);
                _critStreams.Add(attacker, crit);
            }

            // 暴击判定(critChance ∈ [0,1])
            Fp32 critChance = Fp32.Clamp(_entities.GetStat(attacker, StatKey.CritChance), Fp32.Zero, Fp32.One);
            int threshold = (critChance.Raw * 10000) >> Fp32.FractionBits;
            bool isCrit = crit.NextInt(0, 10000) < threshold;
            _critStreams[attacker] = crit; // RngStream 是可变 struct:推进后必须写回字典

            // 武器耐久:每次平 A 消耗 1(0x16D 由 ItemCore 结算;破损自动卸下)。
            if (_itemQuery != null)
            {
                ushort weapon = _itemQuery.GetEquipped(attacker, 1);
                if (weapon != 0 && _content.TryGetItem(weapon, out ItemDto weaponDto) && weaponDto.Durability > 0)
                {
                    var wear = new DurabilityWearPayload(weapon, 1);
                    uint wh = _arena.Alloc(wear);
                    _bus.Publish(SimEvent.Directed(EventIds.DurabilityWearRequest, attacker, attacker,
                        Fp32.Zero, wh));
                }
            }

            Fp32 raw = _entities.GetStat(attacker, StatKey.Attack);
            if (isCrit)
                raw *= _entities.GetStat(attacker, StatKey.CritMult);

            ApplyPipelinedDamage(attacker, target, DamageType.Physical, raw, skillRef: 0, isCrit: isCrit ? (byte)1 : (byte)0);
        }

        /// <summary>
        /// 管线化伤害(M0 统一结算路径):DamagePipeline.Resolve → 0x102(consume 护盾)→ 0x100 → 0x129。
        /// </summary>
        private void ApplyPipelinedDamage(EntityId attacker, EntityId target, byte damageType, Fp32 raw, ushort skillRef, byte isCrit)
        {
            ref CompStatuses targetStatuses = ref _world.Get<CompStatuses>(target);
            // 防御方伤害标签:状态栈行序第一条带 damage_tag 的状态(M4 类型乘数表)。
            ushort defenderTag = 0;
            ReadOnlySpan<StatusEntry> entries = targetStatuses.Entries.AsReadOnlySpan();
            for (int i = 0; i < targetStatuses.Count; i++)
            {
                if (_content.TryGetStatus(entries[i].StatusId, out StatusDto status) && status.DamageTag != 0)
                {
                    defenderTag = status.DamageTag;
                    break;
                }
            }
            // 难度:玩家受伤倍率(困难档 = 1,原样)。
            if (target == _player && _takenMult.Raw != Fp32.OneRaw)
                raw *= _takenMult;

            var input = new DamageInput(damageType, raw,
                _entities.GetStatView(attacker), _entities.GetStatView(target),
                entries.Slice(0, targetStatuses.Count), defenderTag);
            DamageResult result = DamagePipeline.Resolve(in input, _content);

            // 护盾扣减:0x102 mode=consume(03 §3.5 阶段 2 回写)
            if (result.Absorbed.Raw > 0)
                ConsumeShield(target, result.Absorbed);

            // 0x100 伤害请求
            var dmg = new DamagePayload(damageType, 0);
            uint dmgHandle = _arena.Alloc(dmg);
            _bus.Publish(SimEvent.Directed(EventIds.DamageRequest, target, attacker, result.Final, dmgHandle));

            // 吸血:0x100 负值治疗自己(04 §4.3 不直改 hp)
            if (result.Lifesteal.Raw > 0)
            {
                var heal = new DamagePayload(DamageType.True, 0);
                uint healHandle = _arena.Alloc(heal);
                _bus.Publish(SimEvent.Directed(EventIds.DamageRequest, attacker, attacker, -result.Lifesteal, healHandle));
            }

            // 0x129 Hit(on_hit 触发点)
            var hit = new HitInfoPayload(target, isCrit, damageType, skillRef);
            uint hitHandle = _arena.Alloc(hit);
            _bus.Publish(SimEvent.Broadcast(EventIds.Hit, default, attacker, result.Final, hitHandle));
        }

        /// <summary>护盾消耗换算:absorbed → 消耗层数 = ceil(absorbed / perStack),发 0x102 consume。</summary>
        private void ConsumeShield(EntityId target, Fp32 absorbed)
        {
            if (!_content.TryGetStatus(_shieldStatusId, out StatusDto shield) || shield.ShieldPerStack.Raw <= 0) return;
            // ceil(absorbed / perStack):(a + p - 1) / p 的定点实现 → a/p 向上取整
            Fp32 quotient = absorbed / shield.ShieldPerStack;
            int stacks = quotient.ToIntCeil();
            if (stacks <= 0) return;

            var consume = new StatusApplyPayload(_shieldStatusId, 0, (byte)Math.Min(stacks, 255), StatusModes.Consume, default);
            uint h = _arena.Alloc(consume);
            _bus.Publish(SimEvent.Directed(EventIds.StatusApplyRequest, target, default, Fp32.FromInt(stacks), h));
        }

        // ==================== 技能(0x120/0x121) ====================

        /// <summary>技能实际蓝耗 = 表值 × cost_mult × 等级修正(每级 -5%,下限 50%)。</summary>
        private Fp32 ManaCostOf(EntityId actor, in SkillDto dto, int level)
        {
            CombatRulesDto r = _content.CombatRules;
            Fp32 baseCost = dto.ManaCost * Fp32.Clamp(_entities.GetStat(actor, StatKey.CostMult), r.CostMultMin, r.CostMultMax);
            return baseCost * LevelEfficiency(level);
        }

        /// <summary>技能实际冷却 = 表值 × cooldown_mult × 等级修正(每级 -5%,下限 50%)。</summary>
        private int CooldownTicksOf(EntityId actor, in SkillDto dto, int level)
        {
            CombatRulesDto r = _content.CombatRules;
            Fp32 mult = Fp32.Clamp(_entities.GetStat(actor, StatKey.CooldownMult), r.CooldownMultMin, r.CooldownMultMax);
            return Math.Max(0, (Fp32.FromInt(dto.CooldownTicks) * mult * LevelEfficiency(level)).ToIntRounded());
        }

        /// <summary>等级效率:1 级 = 1.0,每级 -5%,最低 0.5。</summary>
        private static Fp32 LevelEfficiency(int level)
        {
            int steps = Math.Max(0, Math.Min(level, 6) - 1);
            return Fp32.FromDecimal(1m - 0.05m * steps);
        }

        /// <summary>
        /// C1 CastSkill 路由:slot 0/1 = 主动快捷槽(玩家);无 CompActiveSlots 的 NPC 回退为
        /// 技能书槽位。校验(存活/非控制/冷却/资源/距离)→ 冷却登记 → 0x128 → 0x121 或直接结算。
        /// </summary>
        public void OnCastSkillCommand(EntityId actor, int slot, int dir8)
        {
            if (!_entities.IsAlive(actor) || !_world.Has<CompSkills>(actor)) return;
            ref CompSkills skills = ref _world.Get<CompSkills>(actor);

            ushort skillRef = 0;
            if (_world.Has<CompActiveSlots>(actor) && slot >= 0 && slot < 2)
                skillRef = _world.Get<CompActiveSlots>(actor).Slots[slot];
            if (skillRef == 0 && !_world.Has<CompActiveSlots>(actor))
            {
                if (slot < 0 || slot >= skills.Count) return;
                skillRef = skills.Slots[slot].SkillRef;
            }
            if (!_content.TryGetSkill(skillRef, out SkillDto dto))
            {
                SimLog.Warn($"CastSkill 拒绝:技能句柄 {skillRef} 不存在");
                return;
            }
            if (dto.Kind != SkillKind.Active)
            {
                SimLog.Warn($"CastSkill 拒绝:技能句柄 {skillRef} 不是主动技能");
                return;
            }

            // 技能书条目(冷却/等级权威);不在书里则拒绝。
            int bookIndex = -1;
            for (int i = 0; i < skills.Count; i++)
                if (skills.Slots[i].SkillRef == skillRef) { bookIndex = i; break; }
            if (bookIndex < 0) return;
            ref SkillSlot skillSlot = ref skills.Slots[bookIndex];
            int level = Math.Max(1, skillSlot.Level);

            // 校验链(04 §4.3 0x120 校验规则)
            if (_entities.HasControlStatus(actor))
            {
                SimLog.Debug("CastSkill 拒绝:施法者被控制(眩晕/定身)");
                return;
            }
            if (_tick < skillSlot.ReadyTick)
            {
                SimLog.Debug("CastSkill 拒绝:冷却中");
                return;
            }

            if (!TryResolveCastTarget(actor, in dto, out EntityId target, out Cell targetCell)) return;
            if (!TryPayCastCost(actor, in dto, level)) return;

            // 冷却登记(M0 校准:ReadyTick 为技能冷却唯一口径;cooldown_mult 静态被动在此生效)
            skillSlot.ReadyTick = _tick + (ulong)CooldownTicksOf(actor, in dto, level);

            // 0x128 SkillCast(on_cast 触发点,施动者型:Target=0, Source=施法者)
            var castInfo = new CastInfoPayload(target, targetCell);
            uint h = _arena.Alloc(castInfo);
            _bus.Publish(SimEvent.Broadcast(EventIds.SkillCast, default, actor, Fp32.FromInt(skillRef), h));

            // 施法时间 > 0:读条,完成时结算(M4;受伤打断见 OnEntityDamagedInterruptCast)。
            if (dto.CastTimeTicks > 0)
            {
                _pendingCasts.Add(new PendingCast(actor, target, skillRef,
                    _tick + (ulong)dto.CastTimeTicks));
                return;
            }

            ExecuteCast(actor, target, targetCell, in dto, skillRef, level);
        }

        /// <summary>资源型技能扣费:no_mana/mana_cost_to_hp → 扣血,否则扣蓝。</summary>
        private bool TryPayCastCost(EntityId actor, in SkillDto dto, int level)
        {
            ushort flags = _entities.SkillFlagsOf(actor);
            Fp32 cost = ManaCostOf(actor, in dto, level);
            bool hpCost = (flags & (ushort)(SkillFlagBits.NoMana | SkillFlagBits.ManaCostToHp)) != 0;
            if (cost.Raw <= 0) return true;
            bool paid = hpCost ? _entities.TryConsumeHp(actor, cost) : _entities.TryConsumeMp(actor, cost);
            if (!paid) SimLog.Debug(hpCost ? "CastSkill 拒绝:生命不足" : "CastSkill 拒绝:蓝量不足");
            return paid;
        }

        /// <summary>自身技能不需要锁定目标;其余技能校验锁定目标与射程。</summary>
        private bool TryResolveCastTarget(EntityId actor, in SkillDto dto, out EntityId target, out Cell cell)
        {
            ref CompPosition actorPos = ref _world.Get<CompPosition>(actor);
            target = actor;
            cell = actorPos.Cell;
            if (dto.Targeting == SkillTargeting.Self) return true;
            if (!_attackTargets.TryGetValue(actor, out target) || !_entities.IsAlive(target))
            {
                SimLog.Debug("CastSkill 拒绝:无锁定目标(指向性技能目标 = 攻击锁定目标)");
                return false;
            }
            cell = _world.Get<CompPosition>(target).Cell;
            if (GridMath.Chebyshev(actorPos.Cell, cell) > dto.RangeCells)
            {
                SimLog.Debug("CastSkill 拒绝:目标超距");
                return false;
            }
            return true;
        }

        /// <summary>结算一次技能施放:投射物 → 0x121;否则立即结算效果。</summary>
        private void ExecuteCast(EntityId actor, EntityId target, Cell targetCell, in SkillDto dto,
            ushort skillRef, int level)
        {
            if (!_world.Has<CompPosition>(actor)) return;
            Cell origin = _world.Get<CompPosition>(actor).Cell;
            if (dto.ProjectileSpeed.Raw > 0)
            {
                var proj = new ProjectilePayload(origin, targetCell, dto.ProjectileSpeed, default);
                uint ph = _arena.Alloc(proj);
                _bus.Publish(SimEvent.Directed(EventIds.ProjectileSpawnRequest, actor, actor, Fp32.FromInt(skillRef), ph));
            }
            else
            {
                ResolveSkillEffects(actor, target, targetCell, in dto, level);
            }
        }

        /// <summary>技能书中的主动技能等级(不在书里 = 1)。</summary>
        private int BookLevelOf(EntityId actor, ushort skillRef)
        {
            if (!_world.Has<CompSkills>(actor)) return 1;
            ref CompSkills skills = ref _world.Get<CompSkills>(actor);
            for (int i = 0; i < skills.Count; i++)
                if (skills.Slots[i].SkillRef == skillRef)
                    return Math.Max(1, skills.Slots[i].Level);
            return 1;
        }

        /// <summary>0x108 订阅:受伤打断读条(M4)。</summary>
        public void OnEntityDamagedInterruptCast(in SimEvent ev)
        {
            for (int i = _pendingCasts.Count - 1; i >= 0; i--)
                if (_pendingCasts[i].Actor == ev.Target) _pendingCasts.RemoveAt(i);
        }

        /// <summary>推进读条:到期且施法者/目标有效 → 结算;死亡/控制/目标失效 → 取消。</summary>
        private void TickPendingCasts()
        {
            for (int i = _pendingCasts.Count - 1; i >= 0; i--)
            {
                PendingCast pending = _pendingCasts[i];
                if (_tick < pending.DueTick) continue;
                _pendingCasts.RemoveAt(i);
                if (!_entities.IsAlive(pending.Actor) || _entities.HasControlStatus(pending.Actor)) continue;
                if (!_entities.IsAlive(pending.Target)) continue;
                if (!_content.TryGetSkill(pending.SkillRef, out SkillDto dto)) continue;
                Cell targetCell = _entities.Position(pending.Target);
                ExecuteCast(pending.Actor, pending.Target, targetCell, in dto, pending.SkillRef,
                    BookLevelOf(pending.Actor, pending.SkillRef));
            }
        }

        /// <summary>
        /// 0x120 SkillEffectRequest(M0 桩):displace/summon/revive 动作 M0 未实现
        /// (数据表暂无此类原语引用),仅记开发日志——非法即丢弃,不崩溃(01 §1.11)。
        /// </summary>
        public void OnSkillEffectRequest(in SimEvent ev)
        {
            var payload = _arena.GetRef<SkillEffectPayload>(ev.Payload);
            SimLog.Debug($"0x120 M0 未实现:verb={payload.Verb}(displace/summon/revive M1+ 启用)");
        }

        /// <summary>0x121 ProjectileSpawnRequest:生成 CompProjectile 实体(04 §4.3)。</summary>
        public void OnProjectileSpawnRequest(in SimEvent ev)
        {
            EntityId caster = ev.Target; // T=施法者
            ushort skillRef = (ushort)ev.Value.ToIntRounded();
            if (!_entities.IsAlive(caster) || !_content.TryGetSkill(skillRef, out SkillDto skill) || skill.ProjectileSpeed.Raw <= 0)
            {
                SimLog.Warn("0x121 拒绝:施法者无效或技能非投射物");
                return;
            }
            var payload = _arena.GetRef<ProjectilePayload>(ev.Payload);

            EntityId projId = _world.Spawn(_projectileArchetype);
            _world.Get<CompProjectile>(projId) = new CompProjectile
            {
                Origin = payload.Origin,
                Target = payload.Target,
                T = Fp32.Zero,
                SkillRef = skillRef,
            };
            _world.Get<CompPosition>(projId) = new CompPosition
            {
                Cell = payload.Origin,
                Facing = (byte)GridMath.DirBetween8(payload.Origin, payload.Target),
            };

            Span<Cell> waypoints = stackalloc Cell[GridMath.Chebyshev(payload.Origin, payload.Target) + 1];
            int n = GridMath.BresenhamLine(payload.Origin, payload.Target, waypoints);
            _projPaths[projId] = waypoints.Slice(0, n).ToArray();
            _projCasters[projId] = caster;
        }

        /// <summary>投射物命中结算:0x12C → 技能效果(伤害走管线,其余走注册表)。</summary>
        private void ResolveProjectileHit(EntityId projId, EntityId caster, in CompProjectile proj, Cell cell, EntityId hit, in SkillDto skill)
        {
            // 0x12C
            var projHit = new ProjHitPayload(projId, proj.SkillRef, cell, hit);
            uint h = _arena.Alloc(projHit);
            _bus.Publish(SimEvent.Broadcast(EventIds.ProjectileHit, hit, caster, Fp32.Zero, h));

            if (!hit.IsValid || !_entities.IsAlive(hit)) return; // 落空
            ResolveSkillEffects(caster, hit, cell, in skill, BookLevelOf(caster, proj.SkillRef));
        }

        /// <summary>技能效果结算(04 §4.3):damage 原语走管线,其余原语经注册表;按等级缩放数值。</summary>
        private void ResolveSkillEffects(EntityId caster, EntityId target, Cell cell, in SkillDto skill, int level)
        {
            Fp32 factor = skill.LevelFactor(level);
            for (int i = 0; i < skill.Effects.Length; i++)
            {
                EffectSpec effect = SkillScaling.Scale(in skill.Effects[i], factor);
                if (effect.Primitive == EffectPrimitive.Damage)
                {
                    ApplyPipelinedDamage(caster, target, effect.DamageType, effect.Value, skill.Id, isCrit: 0);
                    continue;
                }
                var ctx = new EffectContext
                {
                    Actor = caster,
                    Target = target,
                    Value = Fp32.Zero,
                    Rng = ref _fxRng,
                    Depth = 0,
                    Sink = _sink,
                    SkillRef = skill.Id,
                };
                _registry.Execute(ref ctx, in effect);
            }
        }

        private IRequestSink _sink = null!;

        /// <summary>设置请求槽(SimEngine 装配;注册表效果执行用)。</summary>
        public void SetSink(IRequestSink sink) => _sink = sink;

        // ==================== 死亡归因与掉落(0x109 订阅) ====================

        /// <summary>0x109 → 击杀归因 0x12A → LootTable 抽取 0x12B(04 §4.3)。</summary>
        public void OnEntityDied(in SimEvent ev)
        {
            var death = _arena.GetRef<DeathPayload>(ev.Payload);
            if (!death.Killer.IsValid) return; // 环境击杀无归因
            if (!_entities.IsAlive(death.Killer)) return;

            // 0x12A Kill(on_kill 触发点,施动者型)
            var kill = new KillInfoPayload(death.Victim, death.Killer, 0);
            uint h = _arena.Alloc(kill);
            _bus.Publish(SimEvent.Broadcast(EventIds.Kill, default, death.Killer, Fp32.Zero, h));

            // 掉落:受害者 CompLoot 表行序逐一抽取
            if (!_world.Has<CompLoot>(death.Victim)) return;
            ref CompLoot loot = ref _world.Get<CompLoot>(death.Victim);
            if (!_lootStreams.TryGetValue(death.Killer, out RngStream lootRng))
            {
                lootRng = _fxRng.Fork((ulong)death.Killer.Value ^ RngSalts.Loot);
                _lootStreams.Add(death.Killer, lootRng);
            }

            // 循环上界:CompLoot.Count ≤ Buf8<uint>.Capacity = 8,故此处只做一次栈分配
            // (CA2014:sub 原先在 for 内 stackalloc,8 次迭代会累积栈占用)。
            Span<LootEntryResult> results = stackalloc LootEntryResult[LootTable.MaxOutput];
            Span<LootEntryResult> sub = stackalloc LootEntryResult[LootTable.MaxOutput];
            int totalItems = 0;
            for (int t = 0; t < loot.Count; t++)
            {
                if (!_content.TryGetLootTable(loot.DropTableRefs[t], out LootTableDto table)) continue;
                // v0.3:luck 取击杀者幸运(掉落归属者),drop_rate 取击杀者额外掉落概率
                int n = LootTable.Roll(ref lootRng, _entities.GetStat(death.Killer, StatKey.Luck),
                    _entities.GetStat(death.Killer, StatKey.DropRate), in table, _content, sub);
                _lootStreams[death.Killer] = lootRng; // 可变 struct:每次抽取后写回,避免重复同一随机序列
                for (int i = 0; i < n && totalItems < results.Length; i++)
                    results[totalItems++] = sub[i];
            }
            if (totalItems == 0) return;

            var items = new Buf8<DropItem>();
            byte dropCount = (byte)Math.Min(totalItems, Buf8<DropItem>.Capacity);
            for (int i = 0; i < dropCount; i++)
                items[i] = new DropItem(results[i].ItemId, results[i].Count);
            var dropList = new DropListPayload(items, dropCount);
            uint dh = _arena.Alloc(dropList);
            _bus.Publish(SimEvent.Broadcast(EventIds.LootDropped, death.Victim, death.Killer, Fp32.FromInt(dropCount), dh));

            // 地面掉落由 ItemCore 订阅 0x12B 生成(M4):在死者格生成掉落物,玩家走到同格自动拾取。
        }

        // ==================== C1 命令路由 ====================

        /// <summary>C1 BasicAttack:设置攻击锁定目标。</summary>
        public void OnBasicAttackCommand(EntityId actor, EntityId target)
        {
            if (!_entities.IsAlive(actor)) return;
            if (target.IsValid && _entities.IsAlive(target))
                _attackTargets[actor] = target;
        }

        /// <summary>C1 BasicAttackNow:单击立即结算一次平 A,再进入正常冷却(松开左键仍可停止自动平 A)。</summary>
        public void OnBasicAttackNowCommand(EntityId actor, EntityId target)
        {
            if (!_entities.IsAlive(actor) || !_entities.IsAlive(target)) return;
            if (!_world.Has<CompPosition>(actor) || !_world.Has<CompPosition>(target)
                || !_world.Has<CompTimers>(actor)) return;
            ref CompPosition attackerPos = ref _world.Get<CompPosition>(actor);
            ref CompPosition targetPos = ref _world.Get<CompPosition>(target);
            if (GridMath.Chebyshev(attackerPos.Cell, targetPos.Cell) > BasicAttackRange(actor)) return;
            _attackTargets[actor] = target;
            ref CompTimers timers = ref _world.Get<CompTimers>(actor);
            // 冷却未好:只锁定目标,由自动平 A 在到期时结算;禁止连点绕过攻速。
            if (TimerSystem.Has(in timers, (ushort)TimerId.Cooldown)
                && !TimerSystem.Consume(ref timers, (ushort)TimerId.Cooldown, _tick))
            {
                return;
            }
            PerformBasicAttack(actor, target);
            SetBasicAttackCooldown(actor, ref timers);
        }

        /// <summary>C1 StopAttack:松开左键,停止自动平 A(M5 操作手感)。</summary>
        public void OnStopAttackCommand(EntityId actor) => _attackTargets.Remove(actor);

        /// <summary>复活时清理残留战斗态：攻击锁定与未完成读条。</summary>
        public void ResetForRespawn(EntityId id)
        {
            _attackTargets.Remove(id);
            for (int i = _pendingCasts.Count - 1; i >= 0; i--)
                if (_pendingCasts[i].Actor == id) _pendingCasts.RemoveAt(i);
        }

        // ==================== ICombatQuery 实现 ====================

        public int Cooldown(EntityId id, ushort skillRef)
        {
            if (!_world.Has<CompSkills>(id)) return -1;
            ref CompSkills skills = ref _world.Get<CompSkills>(id);
            for (int i = 0; i < skills.Count; i++)
            {
                if (skills.Slots[i].SkillRef != skillRef) continue;
                return skills.Slots[i].ReadyTick <= _tick ? 0 : (int)(skills.Slots[i].ReadyTick - _tick);
            }
            return -1;
        }

        public Fp32 AttackSpeed(EntityId id) => _entities.GetStat(id, StatKey.AttackSpeed);

        // ==================== 内部 ====================

        /// <summary>查找格上的存活实体(排除自身;行序首个命中)。</summary>
        private EntityId FindEntityAtCell(Cell cell, EntityId exclude)
        {
            int count = _world.Count<CompPosition, CompStats>();
            if (count == 0) return default;
            EntityId[] entities = new EntityId[count];
            int q = _world.QueryInto<CompPosition, CompStats>(entities);
            for (int i = 0; i < q; i++)
            {
                EntityId id = entities[i];
                if (id == exclude) continue;
                if (!_entities.IsAlive(id)) continue;
                if (_world.Get<CompPosition>(id).Cell == cell) return id;
            }
            return default;
        }

        private void CleanupProjectile(EntityId projId)
        {
            _projPaths.Remove(projId);
            _projCasters.Remove(projId);
        }
    }
}
