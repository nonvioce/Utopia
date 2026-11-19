using System;
using SimCore.Infra;

// 内容契约层(05 §5.2 各表字段 → 运行时 DTO 与枚举)。
//
// ID 句柄化(04 §4.0):内容 ID 在 ContentDB 加载期驻留为句柄
// (races/classes/statuses/skills/items 等 = ushort;passive = uint,与 CompPassives 一致),
// SimCore 运行期不比较字符串——字符串只在加载/校验/日志出现。
//
// 确定性:DTO 全为只读结构/数组,数组行序 = JSON 文件内顺序 = 遍历顺序契约;
// 句柄分配按 ID 序数升序(ContentDB 保证),跨运行一致。
//
// 命名空间说明(M0 调整,8.7 #3):03 的模块 API 明确要求 Mech 引用 IContent/
// 触发点/条件 op/原语枚举,故本契约层置于中立命名空间 SimCore.Content,CI 白名单为
// "Mech 禁 Domain.*,允许 Infra/Components/Content"。
// (注:命名空间不能挂 XML 文档注释,CS1587;此处用普通注释承载同一说明。)
namespace SimCore.Content
{
    // ========================================================================
    // 枚举(05 §5.2 / 03 各节)
    // ========================================================================

    /// <summary>被动触发点(01 §1.7 映射表 / 05 passives.trigger,16 个)。</summary>
    public enum TriggerPoint : byte
    {
        /// <summary>静态型:进修饰器栈,不进事件索引(03 §3.8)。</summary>
        StatMod = 0,
        /// <summary>事件型:on_damaged → 0x108。</summary>
        OnDamaged = 1,
        /// <summary>事件型(施动者):on_hit → 0x129。</summary>
        OnHit = 2,
        /// <summary>事件型(施动者):on_kill → 0x12A。</summary>
        OnKill = 3,
        /// <summary>事件型:on_death → 0x109。</summary>
        OnDeath = 4,
        /// <summary>事件型(施动者):on_cast → 0x128。</summary>
        OnCast = 5,
        /// <summary>事件型:on_spawn → 0x10A。</summary>
        OnSpawn = 6,
        /// <summary>事件型:on_status_applied → 0x10D。</summary>
        OnStatusApplied = 7,
        /// <summary>事件型:on_status_removed → 0x10E。</summary>
        OnStatusRemoved = 8,
        /// <summary>事件型:on_eat → 0x138。</summary>
        OnEat = 9,
        /// <summary>事件型:on_breed → 0x158。</summary>
        OnBreed = 10,
        /// <summary>事件型:on_harvest → 0x14A。</summary>
        OnHarvest = 11,
        /// <summary>事件型:on_trade → 0x178。</summary>
        OnTrade = 12,
        /// <summary>事件型:on_level_up → 0x10B。</summary>
        OnLevelUp = 13,
        /// <summary>周期型:on_tick,定周期扫描(T-06)。</summary>
        OnTick = 14,
        /// <summary>周期型:on_move,定周期扫描(仅 MovedSinceLastScan 时)。</summary>
        OnMove = 15,
    }

    /// <summary>条件 op(05 passives.conditions DSL,14 个)。</summary>
    public enum ConditionOp : byte
    {
        /// <summary>目标血量百分比 &lt; value(0-100)。</summary>
        HpPctLt = 0,
        /// <summary>目标血量百分比 &gt; value。</summary>
        HpPctGt = 1,
        /// <summary>目标蓝量百分比 &lt; value。</summary>
        MpPctLt = 2,
        /// <summary>目标蓝量百分比 &gt; value。</summary>
        MpPctGt = 3,
        /// <summary>与来源实体距离 &lt; value(格)。</summary>
        DistanceLt = 4,
        /// <summary>概率条件 value(0-1),走来源实体 RNG 流。</summary>
        RandomP = 5,
        /// <summary>持有状态 RefId。</summary>
        HasStatus = 6,
        /// <summary>状态层数 ≥ value(RefId = status)。</summary>
        StatusStacks = 7,
        /// <summary>目标种族 = RefId(race 句柄)。</summary>
        IsRace = 8,
        /// <summary>目标职业 = RefId(class 句柄)。</summary>
        IsClass = 9,
        /// <summary>目标阵营 = RefId(faction 句柄)。</summary>
        IsFaction = 10,
        /// <summary>指定技能(RefId)冷却就绪。</summary>
        CooldownReady = 11,
        /// <summary>昼夜相位 = value(0-3)。</summary>
        TimeOfDay = 12,
        /// <summary>季节 = value(0-3)。</summary>
        Season = 13,
    }

    /// <summary>效果原语(03 §3.7,24 个,与主动技能共用效果列表)。</summary>
    public enum EffectPrimitive : byte
    {
        /// <summary>属性加法修正 → 0x101(Add)。</summary>
        StatAdd = 0,
        /// <summary>属性乘法修正 → 0x101(Mult)。</summary>
        StatMult = 1,
        /// <summary>治疗 → 0x100(Value = -raw)。</summary>
        Heal = 2,
        /// <summary>伤害输出修正 → 0x101(damage_out)。</summary>
        DamageMod = 3,
        /// <summary>施加状态 → 0x102。</summary>
        ApplyStatus = 4,
        /// <summary>移除状态 → 0x102(mode=remove)。</summary>
        RemoveStatus = 5,
        /// <summary>概率执行子效果(Value = 概率,不消耗确定性外的 rng)。</summary>
        Chance = 6,
        /// <summary>冷却缩减 → 0x101(cooldown_mult)。</summary>
        CooldownReduce = 7,
        /// <summary>消耗修正 → 0x101(cost_mult)。</summary>
        CostMod = 8,
        /// <summary>控制状态(stun/slow/root)→ 0x102。</summary>
        Control = 9,
        /// <summary>位移 → 0x120(verb=displace)。</summary>
        Displace = 10,
        /// <summary>召唤 → 0x120(verb=summon,CombatCore 转 0x104)。</summary>
        Summon = 11,
        /// <summary>复活 → 0x120(verb=revive)。</summary>
        Revive = 12,
        /// <summary>掉落率修正 → 0x101(drop_rate)。</summary>
        DropMod = 13,
        /// <summary>经验率修正 → 0x101(exp_rate)。</summary>
        ExpMod = 14,
        /// <summary>吸血 → 0x101(lifesteal)。</summary>
        Lifesteal = 15,
        /// <summary>反弹 → 0x101(reflect)。</summary>
        Reflect = 16,
        /// <summary>护盾 → 0x102(shield 状态,Value = 池量)。</summary>
        Shield = 17,
        /// <summary>暴击修正 → 0x101(crit)。</summary>
        CritMod = 18,
        /// <summary>攻速修正 → 0x101(attack_speed)。</summary>
        AttackSpeedMod = 19,
        /// <summary>目标选择:产出目标列表(无请求,供后续原语)。</summary>
        TargetSelect = 20,
        /// <summary>条件比较(无请求,结果供 branch)。</summary>
        ConditionCompare = 21,
        /// <summary>分支:按条件选子效果(无请求)。</summary>
        Branch = 22,
        /// <summary>免疫 → 0x102(免疫状态)。</summary>
        Immunity = 23,
        /// <summary>伤害 → 0x100(正值)。M0 补充原语(8.7 #4):被动附伤直伤路径,不走
        /// DamagePipeline(管线由 CombatCore 在技能/平 A 路径执行)。</summary>
        Damage = 24,
        /// <summary>标志位(S-19/D.2):RefId = <see cref="SkillFlagBits"/> 位下标;静态编译进
        /// <c>EntityState.SkillFlags</c>,主动技能路径忽略。优先使用属性键表达数值效果。</summary>
        FlagSet = 25,
        /// <summary>授予技能(支线/天赋奖励用):RefId = 技能句柄;执行器发 0x1E0。</summary>
        GrantSkill = 26,
    }

    /// <summary>属性修正模式(0x101 载荷 mode 字段,03 §3.4)。</summary>
    public enum StatMode : byte
    {
        /// <summary>加法修正。</summary>
        Add = 0,
        /// <summary>乘法修正(1 = 无修正,与加法共用 base+Σadd ×Πmult)。</summary>
        Mult = 1,
    }

    /// <summary>状态叠加规则(05 statuses.stack_rule,03 §3.4)。</summary>
    public enum StatusStackRule : byte
    {
        /// <summary>刷新:层数保留、剩余时间重置为 def.DurationTicks。</summary>
        Refresh = 0,
        /// <summary>替换:清旧再插、层数重置。</summary>
        Replace = 1,
        /// <summary>独立:按 source 独立成条。</summary>
        Independent = 2,
    }

    /// <summary>控制类型(05 statuses.control_type,免疫状态检查用)。</summary>
    public enum ControlType : byte
    {
        /// <summary>非控制状态。</summary>
        None = 0,
        /// <summary>眩晕(无法行动)。</summary>
        Stun = 1,
        /// <summary>减速。</summary>
        Slow = 2,
        /// <summary>定身(不可移动)。</summary>
        Root = 3,
    }

    /// <summary>被动来源种类(05 passives.source 六来源)。</summary>
    public enum PassiveSourceKind : byte
    {
        /// <summary>class:* 职业被动。</summary>
        Class = 0,
        /// <summary>race:* 种族被动。</summary>
        Race = 1,
        /// <summary>talent:* 天赋被动。</summary>
        Talent = 2,
        /// <summary>weapon:* 武器被动。</summary>
        Weapon = 3,
        /// <summary>boss:* Boss 被动。</summary>
        Boss = 4,
        /// <summary>mutation:* 变异被动。</summary>
        Mutation = 5,
    }

    /// <summary>技能目标模式(05 skills.targeting)。</summary>
    public enum SkillTargeting : byte
    {
        /// <summary>自身。</summary>
        Self = 0,
        /// <summary>指向性(方向)。</summary>
        Direction = 1,
        /// <summary>锁定目标。</summary>
        Locked = 2,
        /// <summary>范围(area)。</summary>
        Area = 3,
    }

    // ========================================================================
    // DTO 结构(05 §5.2,加载期由 JSON 解析生成,运行期只读)
    // ========================================================================

    /// <summary>属性修正条目(05 各表 stat_mods/stat_contrib/stat_effects 共用)。</summary>
    public readonly struct StatModifier
    {
        /// <summary>属性键(<see cref="Components.StatKey"/>)。</summary>
        public readonly ushort StatKey;
        /// <summary>修正值。</summary>
        public readonly Fp32 Value;
        /// <summary>模式(Add/Mult)。</summary>
        public readonly StatMode Mode;

        public StatModifier(ushort statKey, Fp32 value, StatMode mode)
        {
            StatKey = statKey;
            Value = value;
            Mode = mode;
        }
    }

    /// <summary>效果规格(05 passives.effects / skills.effects,与 03 §3.7 原语对应)。</summary>
    public readonly struct EffectSpec
    {
        /// <summary>原语。</summary>
        public readonly EffectPrimitive Primitive;
        /// <summary>主数值(修正值/概率/伤害量…,按原语语义)。</summary>
        public readonly Fp32 Value;
        /// <summary>引用 ID(status/skill/item 句柄,按原语语义)。</summary>
        public readonly ushort RefId;
        /// <summary>属性键(stat_add/stat_mult/damage_mod 等用;0 = 无)。</summary>
        public readonly ushort StatKey;
        /// <summary>持续 tick(apply_status/control 等用;0 = 永久,&lt;0 = 用状态表默认)。</summary>
        public readonly int DurationTicks;
        /// <summary>伤害类型(damage 原语用,<see cref="Mech.DamageType"/>;其余原语忽略)。</summary>
        public readonly byte DamageType;
        /// <summary>子效果(chance/branch/target_select 的组合原语;无 = null)。</summary>
        public readonly EffectSpec[]? Children;

        public EffectSpec(EffectPrimitive primitive, Fp32 value, ushort refId, ushort statKey,
            int durationTicks, byte damageType, EffectSpec[]? children)
        {
            Primitive = primitive;
            Value = value;
            RefId = refId;
            StatKey = statKey;
            DurationTicks = durationTicks;
            DamageType = damageType;
            Children = children;
        }
    }

    /// <summary>条件规格(05 passives.conditions DSL)。</summary>
    public readonly struct ConditionSpec
    {
        /// <summary>条件 op。</summary>
        public readonly ConditionOp Op;
        /// <summary>数值参数(百分比/距离/概率/相位…)。</summary>
        public readonly Fp32 Value;
        /// <summary>引用 ID(status/skill/race/class/faction 句柄,0 = 无)。</summary>
        public readonly ushort RefId;

        public ConditionSpec(ConditionOp op, Fp32 value, ushort refId)
        {
            Op = op;
            Value = value;
            RefId = refId;
        }
    }

    /// <summary>种族 DTO(05 races)。</summary>
    public readonly struct RaceDto
    {
        /// <summary>句柄(ContentDB 分配)。</summary>
        public readonly ushort Id;
        /// <summary>主属性基础值(Str/Agi/Int/Vit)。</summary>
        public readonly byte Str, Agi, Int, Vit;
        /// <summary>种族被动句柄(必带,可多条)。</summary>
        public readonly uint[] Passives;
        /// <summary>初始技能句柄(可空)。</summary>
        public readonly ushort[] InitialSkills;
        /// <summary>方向标签(v0.3;0xFF = 中立)。</summary>
        public readonly byte Direction;
        /// <summary>卵生(M2):true = 繁殖产蛋孵化;false = 胎生直出。</summary>
        public readonly bool EggLaying;
        /// <summary>字符串 ID(<c>race:*</c>;开档/界面显示用)。</summary>
        public readonly string StringId;
        /// <summary>本地化键(如 <c>race.human</c>;可空)。</summary>
        public readonly string NameKey;
        /// <summary>玩家开档时是否可选择(data/races/*.json 的 player_selectable)。</summary>
        public readonly bool PlayerSelectable;
        /// <summary>开档介绍文本(data/races/*.json 的 description;可空)。</summary>
        public readonly string Description;
        /// <summary>野生怪物最大追击距离(格,距出生点;0 = 不限/非怪物)。</summary>
        public readonly int MaxChaseDistance;
        /// <summary>强度档(data/races/*.json 的 power_tier;Task 3)。</summary>
        public readonly PowerTier Tier;

        public RaceDto(ushort id, byte str, byte agi, byte intellect, byte vit, uint[] passives,
            ushort[] initialSkills, byte direction, bool eggLaying = false,
            string stringId = "", string nameKey = "", bool playerSelectable = false,
            string description = "", int maxChaseDistance = 0,
            PowerTier tier = PowerTier.Standard)
        {
            Id = id;
            Str = str;
            Agi = agi;
            Int = intellect;
            Vit = vit;
            Passives = passives;
            InitialSkills = initialSkills;
            Direction = direction;
            EggLaying = eggLaying;
            StringId = stringId;
            NameKey = nameKey;
            PlayerSelectable = playerSelectable;
            Description = description;
            MaxChaseDistance = maxChaseDistance;
            Tier = tier;
        }
    }

    /// <summary>职业 DTO(05 classes,M0 仅技能组+被动)。</summary>
    public readonly struct ClassDto
    {
        /// <summary>句柄。</summary>
        public readonly ushort Id;
        /// <summary>职业技能组句柄。</summary>
        public readonly ushort[] SkillSlots;
        /// <summary>职业被动句柄。</summary>
        public readonly uint[] Passives;
        /// <summary>方向标签(v0.3;0xFF = 中立)。</summary>
        public readonly byte Direction;
        /// <summary>字符串 ID(<c>class:*</c>;开档/界面显示用)。</summary>
        public readonly string StringId;
        /// <summary>本地化键(如 <c>class.warrior</c>;可空)。</summary>
        public readonly string NameKey;
        /// <summary>玩家开档时是否可选择(data/classes/*.json 的 player_selectable)。</summary>
        public readonly bool PlayerSelectable;
        /// <summary>开档介绍文本(data/classes/*.json 的 description;可空)。</summary>
        public readonly string Description;
        /// <summary>每级属性成长(data/classes/*.json 的 stat_growth.per_level)。</summary>
        public readonly StatModifier[] StatGrowth;
        /// <summary>强度档(data/classes/*.json 的 power_tier;Task 3)。</summary>
        public readonly PowerTier Tier;

        public ClassDto(ushort id, ushort[] skillSlots, uint[] passives, byte direction,
            string stringId = "", string nameKey = "", bool playerSelectable = false,
            string description = "", StatModifier[]? statGrowth = null,
            PowerTier tier = PowerTier.Standard)
        {
            Id = id;
            SkillSlots = skillSlots;
            Passives = passives;
            Direction = direction;
            StringId = stringId;
            NameKey = nameKey;
            PlayerSelectable = playerSelectable;
            Description = description;
            StatGrowth = statGrowth ?? Array.Empty<StatModifier>();
            Tier = tier;
        }
    }

    /// <summary>状态 DTO(05 statuses)。</summary>
    public readonly struct StatusDto
    {
        /// <summary>句柄。</summary>
        public readonly ushort Id;
        /// <summary>层数上限。</summary>
        public readonly byte MaxStacks;
        /// <summary>叠加规则。</summary>
        public readonly StatusStackRule StackRule;
        /// <summary>默认持续 tick(0 = 永久)。</summary>
        public readonly int DurationTicks;
        /// <summary>每层护盾量(0 = 非护盾状态)。</summary>
        public readonly Fp32 ShieldPerStack;
        /// <summary>冲突组(0 = 无冲突组)。</summary>
        public readonly ushort ConflictGroup;
        /// <summary>控制类型。</summary>
        public readonly ControlType ControlType;
        /// <summary>携带的属性修正(进修饰器栈)。</summary>
        public readonly StatModifier[] StatMods;
        /// <summary>每 tick 效果(DoT/HoT,M1 起执行)。</summary>
        public readonly EffectSpec[]? TickEffects;
        /// <summary>防御方伤害标签(M4:类型乘数表下标;0 = 无)。</summary>
        public readonly ushort DamageTag;

        public StatusDto(ushort id, byte maxStacks, StatusStackRule stackRule, int durationTicks,
            Fp32 shieldPerStack, ushort conflictGroup, ControlType controlType,
            StatModifier[] statMods, EffectSpec[]? tickEffects, ushort damageTag = 0)
        {
            Id = id;
            MaxStacks = maxStacks;
            StackRule = stackRule;
            DurationTicks = durationTicks;
            ShieldPerStack = shieldPerStack;
            ConflictGroup = conflictGroup;
            ControlType = controlType;
            StatMods = statMods;
            TickEffects = tickEffects;
            DamageTag = damageTag;
        }
    }

    /// <summary>被动 DTO(05 passives,完整 DSL)。</summary>
    public readonly struct PassiveDto
    {
        /// <summary>句柄(uint,与 CompPassives 一致)。</summary>
        public readonly uint Id;
        /// <summary>内容 ID(`passive:*`;开档预览/玩家面板按 ID 取中文名)。</summary>
        public readonly string StringId;
        /// <summary>给设计者/玩家看的一句话说明(解析 `description`,不影响逻辑)。</summary>
        public readonly string Description;
        /// <summary>来源句柄(class/race 等)。</summary>
        public readonly ushort SourceRef;
        /// <summary>来源种类。</summary>
        public readonly PassiveSourceKind SourceKind;
        /// <summary>触发点。</summary>
        public readonly TriggerPoint Trigger;
        /// <summary>优先级(同触发点求值第一键,第二键 = ID 字典序)。</summary>
        public readonly int Priority;
        /// <summary>条件列表(可空)。</summary>
        public readonly ConditionSpec[]? Conditions;
        /// <summary>效果列表。</summary>
        public readonly EffectSpec[] Effects;
        /// <summary>方向标签(v0.3;0xFF = 中立)。</summary>
        public readonly byte Direction;

        public PassiveDto(uint id, string stringId, string description, ushort sourceRef,
            PassiveSourceKind sourceKind, TriggerPoint trigger, int priority, ConditionSpec[]? conditions,
            EffectSpec[] effects, byte direction)
        {
            Id = id;
            StringId = stringId;
            Description = description;
            SourceRef = sourceRef;
            SourceKind = sourceKind;
            Trigger = trigger;
            Priority = priority;
            Conditions = conditions;
            Effects = effects;
            Direction = direction;
        }
    }

    /// <summary>掉落条目(05 loot_tables.entries,03 §3.12)。</summary>
    public readonly struct LootEntrySpec
    {
        /// <summary>物品句柄。</summary>
        public readonly ushort ItemId;
        /// <summary>权重。</summary>
        public readonly int Weight;
        /// <summary>数量下限。</summary>
        public readonly int CountMin;
        /// <summary>数量上限(含)。</summary>
        public readonly int CountMax;
        /// <summary>稀有件(luck 加成)。</summary>
        public readonly bool Rare;
        /// <summary>条件(等级/群系/任务标记,M1+ 使用)。</summary>
        public readonly ConditionSpec[]? Conditions;
        /// <summary>嵌套表句柄(0 = 无)。</summary>
        public readonly uint NestedTableId;

        public LootEntrySpec(ushort itemId, int weight, int countMin, int countMax,
            bool rare, ConditionSpec[]? conditions, uint nestedTableId)
        {
            ItemId = itemId;
            Weight = weight;
            CountMin = countMin;
            CountMax = countMax;
            Rare = rare;
            Conditions = conditions;
            NestedTableId = nestedTableId;
        }
    }

    /// <summary>掉落表 DTO(05 loot_tables)。</summary>
    public readonly struct LootTableDto
    {
        /// <summary>句柄(uint)。</summary>
        public readonly uint Id;
        /// <summary>条目(数组行序 = 抽取行序)。</summary>
        public readonly LootEntrySpec[] Entries;

        public LootTableDto(uint id, LootEntrySpec[] entries)
        {
            Id = id;
            Entries = entries;
        }
    }

    /// <summary>状态定义视图(03 §3.4 StatusDef,由 StatusDto 派生)。</summary>
    public readonly struct StatusDef
    {
        /// <summary>层数上限。</summary>
        public readonly byte MaxStacks;
        /// <summary>叠加规则。</summary>
        public readonly StatusStackRule StackRule;
        /// <summary>默认持续 tick(0 = 永久)。</summary>
        public readonly int DurationTicks;
        /// <summary>冲突组。</summary>
        public readonly ushort ConflictGroup;
        /// <summary>每层护盾量。</summary>
        public readonly Fp32 ShieldPerStack;

        public StatusDef(byte maxStacks, StatusStackRule stackRule, int durationTicks, ushort conflictGroup, Fp32 shieldPerStack)
        {
            MaxStacks = maxStacks;
            StackRule = stackRule;
            DurationTicks = durationTicks;
            ConflictGroup = conflictGroup;
            ShieldPerStack = shieldPerStack;
        }
    }

    /// <summary>状态施加参数(03 §3.4 StatusApplyArgs,0x102 载荷)。</summary>
    public readonly struct StatusApplyArgs
    {
        /// <summary>状态句柄。</summary>
        public readonly ushort StatusId;
        /// <summary>持续 tick(&lt;0 用状态表默认;0 = 永久;>0 覆盖)。</summary>
        public readonly int DurationTicks;
        /// <summary>层数。</summary>
        public readonly byte Stacks;
        /// <summary>施加者。</summary>
        public readonly EntityId Source;

        public StatusApplyArgs(ushort statusId, int durationTicks, byte stacks, EntityId source)
        {
            StatusId = statusId;
            DurationTicks = durationTicks;
            Stacks = stacks;
            Source = source;
        }
    }

    // ========================================================================
    // v0.3 六方向(架构 ADR-0015 / 05 §5.2 direction 字段)
    // ========================================================================

    /// <summary>
    /// 六方向枚举(v0.3 ADR-0015):内容表 direction 字段的运行时形态。
    /// 方向是内容分类标签 + 熟练度进度轴,不是独立成长系统;
    /// <see cref="Count"/> 为方向数(数组下标上限),不是真实方向。
    /// </summary>
    public enum Direction : byte
    {
        /// <summary>采集(gather)。</summary>
        Gather = 0,
        /// <summary>农业(farm)。</summary>
        Farm = 1,
        /// <summary>牧业(herd)。</summary>
        Herd = 2,
        /// <summary>战斗(combat)。</summary>
        Combat = 3,
        /// <summary>经济(economy)。</summary>
        Economy = 4,
        /// <summary>科技(tech)。</summary>
        Tech = 5,
        /// <summary>方向总数(6,数组长度用)。</summary>
        Count = 6,
    }

    /// <summary>
    /// 方向进度视图(03 §3.11 补充定义):EntityCore 聚合缓存读取视图。
    /// 方向进度 = 该方向相关技能熟练度点数之和(内容设计 4.12 已确认),单位 = 熟练度点。
    /// </summary>
    public readonly struct DirectionProgress
    {
        /// <summary>采集方向进度。</summary>
        public readonly int Gather;
        /// <summary>农业方向进度。</summary>
        public readonly int Farm;
        /// <summary>牧业方向进度。</summary>
        public readonly int Herd;
        /// <summary>战斗方向进度。</summary>
        public readonly int Combat;
        /// <summary>经济方向进度。</summary>
        public readonly int Economy;
        /// <summary>科技方向进度。</summary>
        public readonly int Tech;

        public DirectionProgress(int gather, int farm, int herd, int combat, int economy, int tech)
        {
            Gather = gather; Farm = farm; Herd = herd; Combat = combat; Economy = economy; Tech = tech;
        }

        /// <summary>按方向枚举取进度值(聚合缓存下标访问)。</summary>
        public readonly int Of(Direction d) => d switch
        {
            Direction.Gather => Gather,
            Direction.Farm => Farm,
            Direction.Herd => Herd,
            Direction.Combat => Combat,
            Direction.Economy => Economy,
            Direction.Tech => Tech,
            _ => 0,
        };
    }

    // ========================================================================
    // v0.3 物品四分类(05 §5.2 items:互斥主类 + 可叠加用途标签)
    // ========================================================================

}
