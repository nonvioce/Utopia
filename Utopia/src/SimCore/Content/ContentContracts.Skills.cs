using System;
using SimCore.Infra;

namespace SimCore.Content
{
    /// <summary>技能种类(需求 S-01):主动/被动/光环/触发。</summary>
    public enum SkillKind : byte
    {
        /// <summary>主动(需要快捷槽/冷却/资源)。</summary>
        Active = 0,
        /// <summary>被动(静态属性)。</summary>
        Passive = 1,
        /// <summary>光环(常驻周期效果)。</summary>
        Aura = 2,
        /// <summary>事件触发。</summary>
        Trigger = 3,
    }

    /// <summary>技能层级(需求 S-11):特殊/一般。一般技能进入升级三选一池。</summary>
    public enum SkillTier : byte
    {
        /// <summary>特殊(种族/职业/开局/支线)。</summary>
        Special = 0,
        /// <summary>一般(升级三选一/支线)。</summary>
        General = 1,
    }

    /// <summary>技能获取来源(需求 10.2)。</summary>
    public enum SkillSource : byte
    {
        /// <summary>种族。</summary>
        Race = 0,
        /// <summary>职业。</summary>
        Class = 1,
        /// <summary>开局自选。</summary>
        Opening = 2,
        /// <summary>支线。</summary>
        Quest = 3,
        /// <summary>升级三选一。</summary>
        Level = 4,
        /// <summary>武器技能轨。</summary>
        Weapon = 5,
        /// <summary>Boss。</summary>
        Boss = 6,
        /// <summary>变异。</summary>
        Mutation = 7,
    }

    /// <summary>等级数值模式(需求 S-17):公式优先,levels[] 可逐级覆盖。</summary>
    public enum SkillScalingMode : byte
    {
        /// <summary>线性:base + per_level × (level-1)。</summary>
        Linear = 0,
        /// <summary>乘法:base × growth^(level-1)。</summary>
        Multiplicative = 1,
        /// <summary>表:levels[level-1]。</summary>
        Table = 2,
    }

    /// <summary>
    /// 技能标志位(D.2/S-19):静态编译进 <c>EntityState.SkillFlags</c>。
    /// 新标志只能追加,禁止复用位。
    /// </summary>
    [Flags]
    public enum SkillFlagBits : ushort
    {
        /// <summary>无。</summary>
        None = 0,
        /// <summary>不显示蓝条;所有蓝耗转生命(S-19)。</summary>
        NoMana = 1,
        /// <summary>蓝耗按 1:1 扣血。</summary>
        ManaCostToHp = 2,
        /// <summary>回蓝转回血。</summary>
        MpRegenToHp = 4,
        /// <summary>死亡不掉背包(不保噩梦金币)。</summary>
        DeathNoDrop = 8,
        /// <summary>启用自动收获钩子。</summary>
        AutoHarvest = 16,
        /// <summary>启用自动灼烧钩子。</summary>
        AutoBurn = 32,
        /// <summary>启用范围采集。</summary>
        GatherArea = 64,
        /// <summary>自动喂养/挤奶。</summary>
        AutoHerd = 128,
        /// <summary>远程仓储/取货。</summary>
        RemoteStorage = 256,
        /// <summary>收获留种。</summary>
        SeedKeep = 512,
    }

    /// <summary>
    /// 统一技能 DTO(需求 S-01):主动/被动/光环/触发共用一张表。
    /// 被动/光环/触发与主动的唯一区别是 <see cref="Kind"/> 与 <see cref="Trigger"/>;
    /// 旧 <c>passives</c> 目录在加载期合并进同一 <c>SkillDto</c> 数组(见 ContentDB.LoadPhases)。
    /// </summary>
    public readonly struct SkillDto
    {
        /// <summary>句柄。</summary>
        public readonly ushort Id;
        /// <summary>字符串 ID(skill:* 或 passive:*)。</summary>
        public readonly string StringId;
        /// <summary>本地化键(可空)。</summary>
        public readonly string NameKey;
        /// <summary>一句话说明(可空)。</summary>
        public readonly string Description;
        /// <summary>种类。</summary>
        public readonly SkillKind Kind;
        /// <summary>层级。</summary>
        public readonly SkillTier Tier;
        /// <summary>获取来源。</summary>
        public readonly SkillSource Source;
        /// <summary>基础上限等级(默认 3;主动旧内容默认 1)。</summary>
        public readonly byte BaseMaxLevel;
        /// <summary>等级数值模式。</summary>
        public readonly SkillScalingMode ScalingMode;
        /// <summary>1 级基础倍率(默认 1)。</summary>
        public readonly Fp32 BaseValue;
        /// <summary>线性每级增量(默认 0)。</summary>
        public readonly Fp32 PerLevel;
        /// <summary>乘法每级成长(默认 1)。</summary>
        public readonly Fp32 Growth;
        /// <summary>逐级覆盖倍率(可空;优先于公式)。</summary>
        public readonly Fp32[]? LevelValues;
        /// <summary>逐级费用覆盖(可空;默认 2^(目标级-2))。</summary>
        public readonly int[]? LevelCosts;
        /// <summary>叠加组(0 = 无;同组只取最高)。</summary>
        public readonly ushort StackGroup;
        /// <summary>确定性排序优先级(大者先)。</summary>
        public readonly int Priority;
        /// <summary>唯一奖励(只能获得一次)。</summary>
        public readonly bool Unique;
        /// <summary>标志位(<see cref="SkillFlagBits"/>)。</summary>
        public readonly ushort Flags;
        /// <summary>被动/光环/触发的触发点(主动技能为 StatMod 占位)。</summary>
        public readonly TriggerPoint Trigger;
        /// <summary>冷却(tick)。</summary>
        public readonly int CooldownTicks;
        /// <summary>蓝耗。</summary>
        public readonly Fp32 ManaCost;
        /// <summary>施法时间(0 = 瞬发)。</summary>
        public readonly int CastTimeTicks;
        /// <summary>目标模式。</summary>
        public readonly SkillTargeting Targeting;
        /// <summary>射程(格)。</summary>
        public readonly int RangeCells;
        /// <summary>投射物速度(格/tick,0 = 非投射物)。</summary>
        public readonly Fp32 ProjectileSpeed;
        /// <summary>效果列表。</summary>
        public readonly EffectSpec[] Effects;
        /// <summary>条件列表。</summary>
        public readonly ConditionSpec[]? Conditions;
        /// <summary>方向标签(v0.3;0xFF = 中立;熟练度聚合进方向进度)。</summary>
        public readonly byte Direction;

        /// <summary>旧构造(M0 主动技能兼容;新代码用完整构造)。</summary>
        public SkillDto(ushort id, int cooldownTicks, Fp32 manaCost, int castTimeTicks,
            SkillTargeting targeting, int rangeCells, Fp32 projectileSpeed,
            EffectSpec[] effects, ConditionSpec[]? conditions, byte direction)
            : this(id, string.Empty, string.Empty, string.Empty, SkillKind.Active, SkillTier.Special,
                SkillSource.Class, 1, SkillScalingMode.Linear, Fp32.One, Fp32.Zero, Fp32.One,
                null, null, 0, 0, false, 0, TriggerPoint.StatMod, cooldownTicks, manaCost,
                castTimeTicks, targeting, rangeCells, projectileSpeed, effects, conditions, direction)
        {
        }

        public SkillDto(ushort id, string stringId, string nameKey, string description,
            SkillKind kind, SkillTier tier, SkillSource source, byte baseMaxLevel,
            SkillScalingMode scalingMode, Fp32 baseValue, Fp32 perLevel, Fp32 growth,
            Fp32[]? levelValues, int[]? levelCosts, ushort stackGroup, int priority,
            bool unique, ushort flags, TriggerPoint trigger, int cooldownTicks, Fp32 manaCost,
            int castTimeTicks, SkillTargeting targeting, int rangeCells, Fp32 projectileSpeed,
            EffectSpec[] effects, ConditionSpec[]? conditions, byte direction)
        {
            Id = id;
            StringId = stringId;
            NameKey = nameKey;
            Description = description;
            Kind = kind;
            Tier = tier;
            Source = source;
            BaseMaxLevel = baseMaxLevel;
            ScalingMode = scalingMode;
            BaseValue = baseValue;
            PerLevel = perLevel;
            Growth = growth;
            LevelValues = levelValues;
            LevelCosts = levelCosts;
            StackGroup = stackGroup;
            Priority = priority;
            Unique = unique;
            Flags = flags;
            Trigger = trigger;
            CooldownTicks = cooldownTicks;
            ManaCost = manaCost;
            CastTimeTicks = castTimeTicks;
            Targeting = targeting;
            RangeCells = rangeCells;
            ProjectileSpeed = projectileSpeed;
            Effects = effects;
            Conditions = conditions;
            Direction = direction;
        }

        /// <summary>该等级相对 1 级的数值倍率(表优先;非法等级回退 1)。</summary>
        public Fp32 LevelFactor(int level)
        {
            if (level < 1) level = 1;
            if (LevelValues != null && LevelValues.Length > 0)
            {
                int idx = Math.Min(level, LevelValues.Length) - 1;
                return LevelValues[idx];
            }
            switch (ScalingMode)
            {
                case SkillScalingMode.Multiplicative:
                {
                    // 解析器缺省 base=1;Raw==0 是显式配置的 0 倍率,不能再当"未配置"改写。
                    Fp32 factor = BaseValue;
                    for (int i = 1; i < level; i++) factor *= Growth;
                    return factor;
                }
                case SkillScalingMode.Table:
                    return BaseValue;
                default:
                    return BaseValue + PerLevel * Fp32.FromInt(level - 1);
            }
        }

        /// <summary>升到目标等级所需天赋点(2^(目标级-2);level_costs 可覆盖)。</summary>
        public int CostToLevel(int targetLevel)
        {
            if (targetLevel <= 1) return 0;
            if (LevelCosts != null && LevelCosts.Length >= targetLevel - 1)
                return LevelCosts[targetLevel - 2];
            if (targetLevel > 32) return int.MaxValue; // C# int 位移按 32 取模,高等级不能回绕
            return 1 << (targetLevel - 2);
        }
    }

    /// <summary>0x1E0 技能授予请求载荷(横跨 Mech/Domain,放内容契约层避免 Mech 引用 Domain)。</summary>
    public readonly struct SkillGrantPayload
    {
        /// <summary>技能句柄。</summary>
        public readonly ushort SkillRef;
        /// <summary>来源(<see cref="SkillSource"/>)。</summary>
        public readonly byte Source;

        public SkillGrantPayload(ushort skillRef, byte source)
        {
            SkillRef = skillRef;
            Source = source;
        }
    }

}
