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
    /// <summary>
    /// 实体查询接口(04 §4.2):角色的统一只读视图,域模块经 SimContext 注入。
    /// (M0 补充:StatBlockView/GetStat/GetMaxHp/控状态判定/蓝耗——CombatCore 与 DamagePipeline 需要。)
    /// </summary>
    public interface IEntityQuery
    {
        /// <summary>实体句柄(无效实体返回 Alive=false)。</summary>
        EntityHandle Get(EntityId id);

        /// <summary>血量/蓝量组件只读引用(无效实体 = 内部错误,抛 <see cref="SimException"/>)。</summary>
        ref readonly CompStats GetStats(EntityId id);

        /// <summary>被动引用数组((优先级, ID)已排序)。</summary>
        ReadOnlySpan<uint> GetPassives(EntityId id);

        /// <summary>状态栈条目数组(行序 = 应用顺序)。</summary>
        ReadOnlySpan<StatusEntry> GetStatuses(EntityId id);

        /// <summary>是否存活。</summary>
        bool IsAlive(EntityId id);

        /// <summary>是否持有指定变异(M4:药物治愈/UI 查询)。</summary>
        bool HasMutation(EntityId id, ushort mutationRef);

        /// <summary>已持有变异句柄(B5-a:变异物抽取时排除重复;无 = 空数组)。</summary>
        ushort[] MutationsOf(EntityId id);

        /// <summary>变异附加平 A 射程(B5-e,整数格;无变异/无加成 = 0)。</summary>
        int MutationReachBonus(EntityId id);

        /// <summary>当前变异只读视图(B5-b:句柄/名称/来源,顺序 = 获得顺序)。</summary>
        MutationView[] MutationViewsOf(EntityId id);

        /// <summary>属性块视图(护甲/抗性/吸血/反弹/伤害输出,03 §3.5)。</summary>
        StatBlockView GetStatView(EntityId id);

        /// <summary>编译后的派生属性值。</summary>
        Fp32 GetStat(EntityId id, StatKey key);

        /// <summary>最大血量。</summary>
        Fp32 GetMaxHp(EntityId id);

        /// <summary>是否处于控制状态(眩晕/定身;0x120 校验用)。</summary>
        bool HasControlStatus(EntityId id);

        /// <summary>血量百分比(0..1;无 CompStats = 0)。</summary>
        Fp32 HpPct(EntityId id);

        /// <summary>种族句柄(0 = 未知)。</summary>
        ushort RaceOf(EntityId id);

        /// <summary>职业句柄(0 = 无职业;开档选择/表现层显示用)。</summary>
        ushort ClassOf(EntityId id);

        /// <summary>外观句柄(0 = 按种族自动;玩家开档选择)。</summary>
        ushort SpriteOf(EntityId id);

        /// <summary>等级(玩家面板显示;0 = 未知实体)。</summary>
        int LevelOf(EntityId id);

        /// <summary>累计经验(玩家面板显示;0 = 未知实体)。</summary>
        long ExpOf(EntityId id);

        /// <summary>所在格(无位置 = 默认格;M2 农业/交互距离校验)。</summary>
        Cell Position(EntityId id);

        /// <summary>生成时的主人(0x104 Owner;宠物/子代归属,M1)。</summary>
        EntityId OwnerOf(EntityId id);

        /// <summary>扣除蓝量(不足返回 false,不扣)。</summary>
        bool TryConsumeMp(EntityId id, Fp32 amount);

        /// <summary>扣除生命(资源型技能;不足返回 false,不扣)。</summary>
        bool TryConsumeHp(EntityId id, Fp32 amount);

        /// <summary>静态技能标志位(<see cref="Content.SkillFlagBits"/>)。</summary>
        ushort SkillFlagsOf(EntityId id);

        /// <summary>方向进度(六方向熟练度聚合缓存读取,v0.3 ADR-0015;03 §3.11)。</summary>
        Fp32 DirectionProgress(EntityId id, byte dir);

        /// <summary>技能熟练度点数(0x105 累计;skillKey = skills 表句柄)。</summary>
        int Proficiency(EntityId id, ushort skillKey);

        /// <summary>按用途盐取实体独立随机流(同实体同盐只派生一次;03 §3.1)。</summary>
        ref RngStream RngOf(EntityId id, ulong salt);
    }

    /// <summary>
    /// EntityCore(04 §4.2):角色统一实体生命周期、属性/被动/状态。
    ///
    /// <para><b>存储型所有者</b>(02 §2.8):无独立 6.1 槽位——0x100/0x101/0x102/0x103 在发布点
    /// 同步结算;订阅 0x001 TickEnd 完成状态到期、临时修正回收、死亡实体回收(generation++)。</para>
    ///
    /// <para><b>属性编译</b>(02 §2.7 / 03 §3.9):
    /// <code>
    /// compiled[k] = (base[k] + Σ永久add + Σ临时add + Σ静态被动add + Σ状态add)
    ///             × (Π永久mult × Π临时mult × Π静态被动mult × Π状态mult)
    /// </code>
    /// 加总序与连乘序固定(舍入依赖顺序,顺序即契约);哈希(CompStatBlock 三哈希 +
    /// CompStats.statHash)供视图失效判定。</para>
    ///
    /// <para><b>M0 子集</b>(04 §4.2):玩家+1 怪物原型;hp/mp、0x100/0x108/0x109、静态 stat_mod +
    /// on_damaged 被动(0x10D/0x10E/0x10F 链路);无等级/变异(0x105/0x10B/0x10C M1+)。</para>
    /// </summary>
    public sealed partial class EntityCore : IEntityQuery, IPassiveQuery, Save.ISaveSource
    {
        // ==================== 常量 ====================

        /// <summary>StatKey 键空间大小(1..28 含 v0.3 幸运与 M2 作物性状,下标 0 闲置)。</summary>
        public const int StatCount = 54;

        /// <summary>每角色被动上限(02 §2.7)。</summary>
        public const int MaxPassives = 20;

        // ==================== 依赖 ====================

        private readonly IWorld _world;
        private readonly IEventBus _bus;
        private readonly TickArena _arena;
        private readonly IContent _content;
        private readonly TriggerDispatcher _dispatcher;
        private readonly IWorldQuery _worldQuery;
        private readonly WorldCoreSystem _worldCore;
        private readonly ArchetypeId _charArchetype;
        private readonly EffectRegistry _registry;
        private readonly IRequestSink _sink;

        /// <summary>免疫状态句柄(装配期解析一次,运行期零字符串)。</summary>
        private readonly ushort _immunityStatusId;

        /// <summary>世界种子(实体随机流派生源,03 §3.1)。</summary>
        private readonly ulong _worldSeed;

        /// <summary>玩家实体(自然刷怪距离基准;SimEngine 开档/读档时注入)。</summary>
        private EntityId _player;

        /// <summary>自然刷怪:间隔 tick / 每轮候选尝试数(M4;野生配额由难度 MonsterMaxCount 决定)。</summary>
        private const int WildSpawnIntervalTicks = 120;
        private const int WildSpawnAttempts = 32;

        /// <summary>自然刷怪开关(默认关;宿主/测试显式开启,避免单元测试被随机刷怪污染)。</summary>
        private bool _naturalSpawnsEnabled;

        public void SetNaturalSpawnsEnabled(bool enabled) => _naturalSpawnsEnabled = enabled;

        /// <summary>当前 tick(SimEngine 每 tick 起始调用 <see cref="BeginTick"/> 更新;TickEnd 处理用)。</summary>
        private ulong _tick;

        // ==================== 实体状态 ====================

        /// <summary>每实体属性数据(编译产物与修正集,只查不迭代)。</summary>
        private readonly Dictionary<EntityId, EntityState> _states = new Dictionary<EntityId, EntityState>();

        private sealed class EntityState
        {
            public ushort RaceRef;
            public ushort ClassRef;
            /// <summary>表现层外观句柄(0 = 按种族自动;玩家开档选择)。</summary>
            public ushort SpriteRef;
            public EntityId OwnerRef;                                   // 生成时的主人(0x104 Owner;子代/宠物持久化)
            /// <summary>是否野生(野怪/Boss = true;难度属性缩放只作用于野生;随存档持久化)。</summary>
            public bool IsWild;
            public bool IsNatural;
            public bool Dead;
            public EntityId LastDamageSource;
            public int[] Base = new int[StatCount];
            public int[] Add = new int[StatCount];                    // 永久加法修正(0x101,由 PermanentMods 重算)
            public int[] Mult = new int[StatCount];                    // 永久乘法修正(0x101,由 PermanentMods 重算)
            public int[] Compiled = new int[StatCount];                // 编译产物(Raw)
            public List<PermMod>? PermanentMods;                        // 永久修正来源表(M1:装备按 source 回滚 + 存档)
            public List<TempMod>? TempMods;                             // 临时修正(0x101 带时长)
            public long Exp;                                            // 累计经验(0x105)
            public int Level = 1;                                       // 等级(GrowthCurves.LevelForExp)
            public StatModifier[] Growth = Array.Empty<StatModifier>(); // 每级成长(M5;来自职业 stat_growth)
            // ---- 统一技能/天赋(S 批) ----
            public int TalentPoints = 1;                                // 未花天赋点(1 级即得 1 点,50 级共 50)
            public int TalentSpent;                                     // 已花天赋点(洗点返还)
            public byte DraftsResolved;                                 // 已完成的三选一次数
            public byte PendingDraftLevel;                              // 待选三选一触发等级(0 = 无)
            public readonly uint[] DraftChoices = new uint[3];          // 待选候选(最多 3)
            public byte DraftCount;                                     // 候选数(池子不足 <3)
            public uint DraftSeed;                                      // 抽取种子(调试/复现)
            public ushort SkillFlags;                                   // 静态技能标志位(SkillFlagBits)
            public readonly Dictionary<ushort, int> Proficiencies = new Dictionary<ushort, int>(); // 技能 → 熟练度点数
            public readonly int[] Direction = new int[(int)SimCore.Content.Direction.Count]; // 方向进度缓存(脏标记重算,ADR-0015)
            public bool DirectionDirty = true;
            public readonly (ulong Salt, RngStream Stream)[] Streams = new (ulong, RngStream)[8]; // 每实体独立随机流缓存
            public byte StreamCount;
            public readonly List<ushort> Mutations = new List<ushort>(4); // 已持有变异(去重)
            public readonly List<byte> MutationSources = new List<byte>(4); // 与 Mutations 同序的获得来源
            /// <summary>B5-c:当前条件满足、已挂上属性修正的变异(每次跨入/跨出只增删一次)。</summary>
            public readonly List<ushort> ActiveConditionalMutations = new List<ushort>(2);
            /// <summary>持有带条件的变异(无 = 跳过每 tick 条件评估)。</summary>
            public bool HasConditionalMutation;
        }

        /// <summary>永久属性修正条目(M1):来源可回滚(装备/被动),读档原样重建。</summary>
        private sealed class PermMod
        {
            public ushort StatKey;
            public byte Mode;
            public Fp32 Value;
            public uint SourceRef;
        }

        private sealed class TempMod
        {
            public ushort StatKey;
            public byte Mode;
            public Fp32 Value;
            public ulong ExpiresTick;
            public uint SourceRef;
        }

        /// <summary>本次编译的实体数(性能观察)。</summary>
        public int RecompilesThisTick { get; private set; }

        /// <summary>最近一次 0x104 装配完成的实体(SimEngine 开档取用;0 = 尚无)。</summary>
        public EntityId LastSpawned { get; private set; }

        public EntityCore(IWorld world, IEventBus bus, TickArena arena, IContent content,
            TriggerDispatcher dispatcher, IWorldQuery worldQuery, WorldCoreSystem worldCore,
            ArchetypeId charArchetype, ulong worldSeed, EffectRegistry registry, IRequestSink sink)
        {
            _world = world;
            _bus = bus;
            _arena = arena;
            _content = content;
            _dispatcher = dispatcher;
            _worldQuery = worldQuery;
            _worldCore = worldCore;
            _charArchetype = charArchetype;
            _worldSeed = worldSeed;
            _registry = registry;
            _sink = sink;
            _immunityStatusId = content.StatusIdOf("status:immunity");
        }

        /// <summary>每 tick 起始由 SimEngine 调用(时钟口径)。</summary>
        public void BeginTick(ulong tick)
        {
            _tick = tick;
            RecompilesThisTick = 0;
        }

        /// <summary>设置玩家实体(自然刷怪距离基准)。</summary>
        public void SetPlayer(EntityId player) => _player = player;

        // ==================== 请求处理(装配期注册) ====================

        /// <summary>0x104 SpawnRequest:角色类实体唯一生成口(04 §4.0)。校验 → 装配 → 0x10A。</summary>
        public void OnSpawnRequest(in SimEvent ev)
        {
            var spec = _arena.GetRef<SpawnSpecPayload>(ev.Payload);
            LastSpawned = default; // 拒绝生成时不能把上一次成功的实体留给调用方

            if (!_content.TryGetRace(spec.RaceRef, out RaceDto race))
            {
                SimLog.Warn($"0x104 拒绝:种族句柄 {spec.RaceRef} 不存在");
                return;
            }
            if (!_worldQuery.IsCellLoaded(spec.Cell))
            {
                SimLog.Warn($"0x104 拒绝:出生格 {spec.Cell} 区块未加载");
                return;
            }
            if (IsBlockedSpawn(spec.Cell))
            {
                SimLog.Warn($"0x104 拒绝:出生格 {spec.Cell} 被阻挡");
                return;
            }
            ClassDto cls = default;
            if (spec.ClassRef != 0 && !_content.TryGetClass(spec.ClassRef, out cls))
            {
                SimLog.Warn($"0x104 拒绝:职业句柄 {spec.ClassRef} 不存在");
                return;
            }

            EntityId id = SetupSpawnedEntity(in spec, in cls, in race);

            // ---- 0x10A 事实 ----
            var payload = new SpawnPayload(spec.RaceRef, spec.ClassRef, spec.Cell, spec.CorrelationRef);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Broadcast(EventIds.EntitySpawned, id, spec.Owner, Fp32.Zero, h));
        }

        /// <summary>0x104 装配(02 §2.7):组件初始值 → 被动/技能 → 基础属性 → 编译 → 订阅。</summary>
        private EntityId SetupSpawnedEntity(in SpawnSpecPayload spec, in ClassDto cls, in RaceDto race)
        {
            EntityId id = _world.Spawn(_charArchetype);
            LastSpawned = id;
            var state = new EntityState
            {
                RaceRef = spec.RaceRef, ClassRef = spec.ClassRef, SpriteRef = spec.SpriteRef,
                OwnerRef = spec.Owner, IsWild = spec.IsWild, IsNatural = spec.IsNatural,
                Growth = cls.StatGrowth ?? Array.Empty<StatModifier>(),
            };
            state.Mult.AsSpan().Fill(Fp32.OneRaw); // 乘法修正集初始 = 1.0
            _states.Add(id, state);

            _world.Get<CompPosition>(id) = new CompPosition { Cell = spec.Cell, Facing = 0 };
            _world.Get<CompMovement>(id) = new CompMovement { PathRef = -1, Speed = Fp32.Zero, Progress = Fp32.Zero };
            _world.Get<CompStatuses>(id) = default;
            _world.Get<CompTimers>(id) = default;
            _world.Get<CompNeeds>(id) = new CompNeeds
            {
                Hunger = Fp32.One, Thirst = Fp32.One, BodyTemp = Fp32.FromInt(20), Disease = Fp32.Zero,
            };
            _world.Get<CompMorality>(id) = new CompMorality { Morality = 0, Flags = 0 };
            _world.Get<CompNpc>(id) = default;
            _world.Get<CompSquad>(id) = default;
            _world.Get<CompActiveSlots>(id) = default;

            ref CompPassives passives = ref _world.Get<CompPassives>(id);
            AddPassiveRefs(ref passives, race.Passives);
            if (spec.IsWild) AddPassiveRefs(ref passives, _difficulty.MonsterPassives);
            if (spec.ClassRef != 0)
            {
                AddPassiveRefs(ref passives, cls.Passives);
                AssignClassSkills(id, in cls);
            }
            AddInitialSkills(id, race.InitialSkills, SkillSource.Race);
            AutoAssignActiveSlotsFor(id);
            DedupePassives(ref passives);
            SortPassives(ref passives);

            CompileBaseStats(state, race, spec.IsWild);
            Recompile(id);
            ref CompStats stats = ref _world.Get<CompStats>(id);
            stats.Hp = Fp32.FromRaw(state.Compiled[(int)StatKey.MaxHp]);
            stats.Mp = Fp32.FromRaw(state.Compiled[(int)StatKey.MaxMp]);
            stats.ModifierVersion = 0;
            RebuildPassiveSubs(id);
            return id;
        }

        /// <summary>0x100 DamageRequest:T=受击者;V=Final(负=治疗)。校验 → 结算 → 0x108/0x109。</summary>
        public void OnDamageRequest(in SimEvent ev)
        {
            EntityId target = ev.Target;
            if (!target.IsValid || !_world.Exists(target) || !_world.Has<CompStats>(target)) return;
            if (!_states.TryGetValue(target, out EntityState? state) || state.Dead) return;

            var dmg = _arena.GetRef<DamagePayload>(ev.Payload);

            // 免疫拦截(immunity 状态,04 §4.2 校验规则)
            ref CompStatuses statuses = ref _world.Get<CompStatuses>(target);
            if (StatusEffectStack.Has(in statuses, _immunityStatusId))
            {
                SimLog.Debug($"0x100 拒绝:{target} 免疫状态中");
                return;
            }

            ref CompStats stats = ref _world.Get<CompStats>(target);
            Fp32 maxHp = Fp32.FromRaw(state.Compiled[(int)StatKey.MaxHp]);
            Fp32 value = ev.Value;

            if (value.Raw < 0)
            {
                // 治疗:难度 heal_mult(噩梦 0.5);clamp 到上限,不发 0x108(04 §4.2)
                Fp32 heal = _difficulty.ScaleHealing(-value);
                stats.Hp = Fp32.Clamp(stats.Hp + heal, Fp32.Zero, maxHp);
                EvaluateMutationConditionsAfterHpChange(target, state); // B5-c:回血跨出阈值 → 撤回
                return;
            }

            // 伤害应用:致死先锁死(发 0x108 前),避免 on_damaged 治疗把 0 血"救活"——
            // 死亡由本次伤害结算决定,不由事件级联后的血量决定(M0 验收发现并修复)。
            state.LastDamageSource = ev.Source;
            stats.Hp = Fp32.Max(stats.Hp - value, Fp32.Zero);
            bool lethal = stats.Hp.Raw <= 0;
            if (lethal) state.Dead = true;

            // B5-c:掉血跨入阈值 → 挂上条件加成(在 0x108 级联前判定,级联自愈不反复翻转)
            EvaluateMutationConditionsAfterHpChange(target, state);

            var result = new DamageResultPayload(stats.Hp, dmg.Type, dmg.Flags);
            uint h = _arena.Alloc(result);
            _bus.Publish(SimEvent.Broadcast(EventIds.EntityDamaged, target, ev.Source, value, h));

            if (lethal)
            {
                var death = new DeathPayload(target, state.LastDamageSource, dmg.Type);
                uint dh = _arena.Alloc(death);
                _bus.Publish(SimEvent.Broadcast(EventIds.EntityDied, target, state.LastDamageSource, Fp32.Zero, dh));
            }
        }

        /// <summary>0x101 AttributeChangeRequest:属性修正(永久/临时)。校验 → 应用 → 重编译。</summary>
        public void OnAttrChangeRequest(in SimEvent ev)
        {
            EntityId target = ev.Target;
            if (!target.IsValid || !_states.TryGetValue(target, out EntityState? state) || state.Dead) return;

            var payload = _arena.GetRef<AttrChangePayload>(ev.Payload);

            if (payload.Mode == StatModes.RemoveSource)
            {
                // M1:按来源移除永久修正(装备卸下);无匹配 = 空操作
                if (payload.SourceRef == 0 || state.PermanentMods == null) return;
                int removed = state.PermanentMods.RemoveAll(m => m.SourceRef == payload.SourceRef);
                if (removed == 0) return;
                Recompile(target);
                return;
            }

            if (payload.StatKey == 0 || payload.StatKey >= StatCount)
            {
                SimLog.Warn($"0x101 拒绝:statKey {payload.StatKey} 未注册");
                return;
            }
            if (payload.Mode != StatModes.Add && payload.Mode != StatModes.Mult)
            {
                SimLog.Warn($"0x101 拒绝:mode {payload.Mode} 非法");
                return;
            }

            if (payload.DurationTicks > 0)
            {
                // 临时修正:同一技能/属性/模式刷新而非叠加(on_tick 周期效果每 10 tick 执行一次)
                state.TempMods ??= new List<TempMod>(4);
                // SourceRef=0 也必须刷新同键条目(周期性 on_tick 效果),否则列表会无界增长并叠加属性。
                state.TempMods.RemoveAll(m => m.SourceRef == payload.SourceRef
                    && m.StatKey == payload.StatKey && m.Mode == payload.Mode);
                state.TempMods.Add(new TempMod
                {
                    StatKey = payload.StatKey,
                    Mode = payload.Mode,
                    Value = payload.Value,
                    ExpiresTick = _tick + (ulong)payload.DurationTicks,
                    SourceRef = payload.SourceRef,
                });
            }
            else
            {
                // 永久修正:入来源表(Add/Mult 聚合由 Recompile 重算,来源可整体回滚)
                state.PermanentMods ??= new List<PermMod>(8);
                state.PermanentMods.Add(new PermMod
                {
                    StatKey = payload.StatKey,
                    Mode = payload.Mode,
                    Value = payload.Value,
                    SourceRef = payload.SourceRef,
                });
            }

            Recompile(target);
        }

        /// <summary>0x102 StatusApplyRequest:状态施加/移除/消耗。校验 → 栈操作 → 0x10D/0x10E。</summary>
        public void OnStatusApplyRequest(in SimEvent ev)
        {
            EntityId target = ev.Target;
            if (!target.IsValid || !_world.Exists(target) || !_world.Has<CompStatuses>(target)) return;
            if (!_states.TryGetValue(target, out EntityState? state) || state.Dead) return;

            var payload = _arena.GetRef<StatusApplyPayload>(ev.Payload);
            if (!_content.TryGetStatus(payload.StatusId, out StatusDto dto))
            {
                SimLog.Warn($"0x102 拒绝:状态句柄 {payload.StatusId} 不存在");
                return;
            }

            ref CompStatuses statuses = ref _world.Get<CompStatuses>(target);

            switch (payload.Mode)
            {
                case StatusModes.Apply:
                {
                    // 免疫拦截:目标持免疫状态且新状态为控制类(04 §4.2 校验规则)
                    if (StatusEffectStack.Has(in statuses, _immunityStatusId) && dto.ControlType != ControlType.None)
                    {
                        SimLog.Debug($"0x102 拒绝:{target} 免疫控制状态");
                        return;
                    }
                    var def = new StatusDef(dto.MaxStacks, dto.StackRule, dto.DurationTicks, dto.ConflictGroup, dto.ShieldPerStack);
                    var args = new StatusApplyArgs(payload.StatusId, payload.DurationTicks, payload.Stacks, payload.Source);
                    if (!StatusEffectStack.Apply(ref statuses, in def, in args, _content))
                        return; // 满层拒绝:不发 0x10D(03 §3.4 边界规则)

                    Recompile(target); // 状态 stat_mods 进修饰器栈

                    int totalStacks = StatusEffectStack.TotalStacks(in statuses, payload.StatusId);
                    var applied = new StatusAppliedPayload((byte)Math.Min(totalStacks, 255), payload.DurationTicks, payload.Source);
                    uint h = _arena.Alloc(applied);
                    _bus.Publish(SimEvent.Broadcast(EventIds.StatusApplied, target, payload.Source, Fp32.FromInt(payload.StatusId), h));
                    break;
                }
                case StatusModes.Remove:
                {
                    if (!RemoveStatusEntries(ref statuses, payload.StatusId)) return;
                    Recompile(target);
                    var removed = new StatusRemovedPayload(StatusRemoveReasons.Dispelled);
                    uint h = _arena.Alloc(removed);
                    _bus.Publish(SimEvent.Broadcast(EventIds.StatusRemoved, target, payload.Source, Fp32.FromInt(payload.StatusId), h));
                    break;
                }
                case StatusModes.Consume:
                {
                    // 护盾消耗:按行序扣除 payload.Stacks 层(CombatCore 换算自 absorbed)
                    bool gone = ConsumeStacks(ref statuses, payload.StatusId, payload.Stacks);
                    Recompile(target);
                    if (gone)
                    {
                        var removed = new StatusRemovedPayload(StatusRemoveReasons.Consumed);
                        uint h = _arena.Alloc(removed);
                        _bus.Publish(SimEvent.Broadcast(EventIds.StatusRemoved, target, payload.Source, Fp32.FromInt(payload.StatusId), h));
                    }
                    break;
                }
                default:
                    SimLog.Warn($"0x102 拒绝:mode {payload.Mode} 非法");
                    break;
            }
        }

        /// <summary>0x103 PassiveChangeRequest:被动增删。校验 → 更新 → 重排 → 0x10F(订阅重建)。</summary>
        public void OnPassiveChangeRequest(in SimEvent ev)
        {
            EntityId target = ev.Target;
            if (!target.IsValid || !_states.TryGetValue(target, out EntityState? state) || state.Dead) return;
            if (!_world.Has<CompPassives>(target)) return;

            var payload = _arena.GetRef<PassiveChangePayload>(ev.Payload);
            if (payload.PassiveRef == 0 || payload.PassiveRef > ushort.MaxValue
                || !_content.TryGetSkill((ushort)payload.PassiveRef, out SkillDto dto)
                || dto.Kind == SkillKind.Active)
            {
                SimLog.Warn($"0x103 拒绝:被动句柄 {payload.PassiveRef} 不存在或不是被动");
                return;
            }

            ref CompPassives passives = ref _world.Get<CompPassives>(target);

            if (payload.AddRemove == 0)
            {
                // 添加:≤20;去重;按(优先级降序, ID 升序)重排
                if (passives.Count >= MaxPassives)
                {
                    SimLog.Warn($"0x103 拒绝:{target} 被动超上限 {MaxPassives}");
                    return;
                }
                for (int i = 0; i < passives.Count; i++)
                    if (passives.Refs[i] == payload.PassiveRef) return; // 已持有
                passives.Refs[passives.Count] = payload.PassiveRef;
                passives.Levels[passives.Count] = 1;
                passives.Count++;
            }
            else
            {
                // 移除:保序压缩(Levels 同步)
                int write = 0;
                bool found = false;
                for (int i = 0; i < passives.Count; i++)
                {
                    if (passives.Refs[i] == payload.PassiveRef && !found) { found = true; continue; }
                    passives.Refs[write] = passives.Refs[i];
                    passives.Levels[write] = passives.Levels[i];
                    write++;
                }
                if (!found) return;
                passives.Count = (byte)write;
            }

            SortPassives(ref passives);
            Recompile(target); // stat_mod 静态被动参与编译

            // 0x10F → TriggerDispatcher 重建订阅(装配期已注册转发)
            var changed = new PassiveChangedPayload(payload.AddRemove == 0 ? (byte)1 : (byte)0);
            uint h = _arena.Alloc(changed);
            _bus.Publish(SimEvent.Broadcast(EventIds.PassiveChanged, target, default, Fp32.Zero, h));
        }

        /// <summary>0x10F 转发:TriggerDispatcher 重建该实体订阅(装配期注册)。</summary>
        public void OnPassiveChanged(in SimEvent ev)
        {
            RebuildPassiveSubs(ev.Target);
        }

        /// <summary>
        /// 0x105 ExpGrantRequest(04 §4.2,v0.3 完整实现):经验(×ExpRate 修正)→ 等级
        /// (GrowthCurves.LevelForExp,跨阈值 0x10B);熟练度写入 proficiency 表 →
        /// <b>方向进度脏标记 → 融合检查(KnowledgeGate.CheckFusion)→ 0x163 source=fusion</b>;
        /// 同时检查熟练度途径知识(proficiency 阈值达成 → 0x163 source=proficiency)。
        /// </summary>
        public void OnExpGrantRequest(in SimEvent ev)
        {
            EntityId target = ev.Target;
            if (!target.IsValid || !_states.TryGetValue(target, out EntityState? state) || state.Dead) return;

            var payload = _arena.GetRef<ExpGrantPayload>(ev.Payload);
            int exp = payload.Exp > 0 ? payload.Exp : ev.Value.ToIntFloor();
            if (exp <= 0) return;

            // 1. 经验(×ExpRate 乘法修正,Compiled 缓存)
            Fp32 expRate = Fp32.FromRaw(state.Compiled[(int)StatKey.ExpRate]);
            long gained = (Fp32.FromInt(exp) * expRate).ToIntFloor();
            state.Exp += Math.Max(0, gained);

            // 2. 等级结算(职业经验曲线;无职业/无曲线 = 不升级)
            int newLevel = state.Level;
            if (state.ClassRef != 0 && _content.TryGetExpCurve(state.ClassRef, out long[] table, out int maxLevel))
            {
                var p = new GrowthParams(Fp32.Zero, Fp32.Zero, Fp32.Zero, maxLevel, table);
                newLevel = GrowthCurves.LevelForExp(state.Exp, in p);
            }
            if (newLevel > state.Level)
            {
                var level = new LevelPayload(state.Level, newLevel, Math.Max(0, newLevel - state.Level));
                uint lh = _arena.Alloc(level);
                _bus.Publish(SimEvent.Broadcast(EventIds.LevelUp, target, default, Fp32.FromInt(newLevel), lh));
                int oldMaxHp = state.Compiled[(int)StatKey.MaxHp];
                int levelsGained = newLevel - state.Level;
                state.Level = newLevel;
                OnLevelGained(target, state, newLevel, levelsGained);
                if (_content.TryGetRace(state.RaceRef, out RaceDto race))
                {
                    CompileBaseStats(state, race, state.IsWild);
                    ApplyPlayerDifficulty(target, in _difficulty); // 升级重置 Base 后补回难度经验/掉落
                    Recompile(target);
                    int newMaxHp = state.Compiled[(int)StatKey.MaxHp];
                    if (newMaxHp > oldMaxHp)
                    {
                        ref CompStats stats = ref _world.Get<CompStats>(target);
                        stats.Hp = Fp32.Clamp(stats.Hp + Fp32.FromRaw(newMaxHp - oldMaxHp),
                            Fp32.Zero, Fp32.FromRaw(newMaxHp));
                        EvaluateMutationConditionsAfterHpChange(target, state); // B5-c:上限变化改变百分比
                    }
                }
            }

            // 3. 熟练度(0 = 不计;第一版:经验值 1:1 计入指定技能熟练度)
            if (payload.ProficiencyStatKey == 0) return;
            int points = state.Proficiencies.TryGetValue(payload.ProficiencyStatKey, out int cur) ? cur : 0;
            points += exp;
            state.Proficiencies[payload.ProficiencyStatKey] = points;

            // 4. 方向进度聚合(脏标记)+ 融合检查(v0.3 ADR-0015)
            byte dir = _content.DirectionOfSkill(payload.ProficiencyStatKey);
            if (dir < (int)Direction.Count)
            {
                state.DirectionDirty = true;
                RecomputeDirection(target, state);
                CheckFusionUnlocks(target, state, dir);
            }

            // 5. 熟练度途径知识检查(知识表 proficiency 途径阈值)
            CheckProficiencyKnowledge(target, points);
        }

        /// <summary>方向进度聚合缓存重算(脏标记 → O(1) 查询;ADR-0015)。</summary>
        private void RecomputeDirection(EntityId id, EntityState state)
        {
            if (!state.DirectionDirty) return;
            state.Direction.AsSpan().Clear();
            foreach (KeyValuePair<ushort, int> kv in state.Proficiencies)
            {
                byte dir = _content.DirectionOfSkill(kv.Key);
                if (dir < (int)Direction.Count)
                    state.Direction[dir] += kv.Value;
            }
            state.DirectionDirty = false;
            _ = id;
        }

        /// <summary>
        /// 融合检查:KnowledgeGate.CheckFusion(变更方向)→ 命中知识 → 0x163(source=fusion)。
        /// ItemCore 订阅 0x163 落地解锁并发 0x16A。
        /// </summary>
        private void CheckFusionUnlocks(EntityId target, EntityState state, byte changedDir)
        {
            var progress = new DirectionProgress(state.Direction[0], state.Direction[1], state.Direction[2],
                state.Direction[3], state.Direction[4], state.Direction[5]);
            Span<ushort> unlocks = stackalloc ushort[8];
            int n = KnowledgeGate.CheckFusion(changedDir, in progress, _content, unlocks);
            int count = Math.Min(n, unlocks.Length); // CheckFusion 返回命中总数,可能大于缓冲
            for (int i = 0; i < count; i++)
            {
                var payload = new DomainItem.KnowledgePayload(unlocks[i], DomainItem.KnowledgeSources.Fusion);
                uint h = _arena.Alloc(payload);
                _bus.Publish(SimEvent.Directed(EventIds.KnowledgeGrantRequest, target, default, Fp32.Zero, h));
            }
        }

        /// <summary>熟练度途径知识检查:proficiency 阈值达成 → 0x163(source=proficiency)。</summary>
        private void CheckProficiencyKnowledge(EntityId target, int proficiencyPoints)
        {
            for (ushort h = 1; _content.TryGetKnowledge(h, out KnowledgeDto dto); h++)
            {
                for (int i = 0; i < dto.UnlockPaths.Length; i++)
                {
                    if (dto.UnlockPaths[i].Type == KnowledgeUnlockType.Proficiency
                        && proficiencyPoints >= dto.UnlockPaths[i].Param)
                    {
                        var payload = new DomainItem.KnowledgePayload(h, DomainItem.KnowledgeSources.Proficiency);
                        uint ph = _arena.Alloc(payload);
                        _bus.Publish(SimEvent.Directed(EventIds.KnowledgeGrantRequest, target, default, Fp32.Zero, ph));
                    }
                }
            }
        }

        /// <summary>
        /// 0x16B Equipped(M4):武器槽变化 → 重建 CompSkills = 职业技能 + 新武器技能。
        /// 旧武器技能因从 ClassCount 处重写而自动移除;与职业重复的技能跳过。
        /// </summary>
        public void OnEquippedSyncWeaponSkills(in SimEvent ev)
        {
            EntityId actor = ev.Target;
            if (!_world.Has<CompSkills>(actor)) return;
            var payload = _arena.GetRef<EquipInfoPayload>(ev.Payload);
            if (payload.Slot != 1) return;
            ref CompSkills skills = ref _world.Get<CompSkills>(actor);

            // 保留非武器来源条目(职业/种族/开局/支线),移除旧武器技能
            int write = 0;
            for (int i = 0; i < skills.Count; i++)
            {
                if (skills.Slots[i].Source == (byte)SkillSource.Weapon) continue;
                skills.Slots[write++] = skills.Slots[i];
            }
            if (payload.ItemRef != 0 && _content.TryGetItem(payload.ItemRef, out ItemDto item))
            {
                for (int i = 0; i < item.WeaponSkills.Length && write < Buf8<SkillSlot>.Capacity; i++)
                {
                    ushort skillRef = item.WeaponSkills[i];
                    if (skillRef == 0) continue;
                    bool duplicate = false;
                    for (int s = 0; s < write; s++)
                        if (skills.Slots[s].SkillRef == skillRef) { duplicate = true; break; }
                    if (duplicate) continue;
                    skills.Slots[write++] = new SkillSlot
                    {
                        SkillRef = skillRef, ReadyTick = 0, Level = 1,
                        Source = (byte)SkillSource.Weapon,
                    };
                }
            }
            skills.Count = (byte)write;
            AutoAssignActiveSlotsFor(actor);
        }

        // ==================== TickEnd(0x001 订阅) ====================

    }
}
