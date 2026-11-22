using System;
using SimCore.Infra;

namespace SimCore.Content
{
    /// <summary>进度规则(data/rules/progression.json;缺表时用 <see cref="Default"/>)。</summary>
    public readonly struct ProgressionRulesDto
    {
        public readonly int MaxLevel;
        public readonly int BaseSkillMax;
        public readonly int SkillMaxCap;
        public readonly int ActiveSlots;
        public readonly int RespecUnitCost;
        public readonly int DraftEveryLevels;

        public ProgressionRulesDto(int maxLevel, int baseSkillMax, int skillMaxCap,
            int activeSlots, int respecUnitCost, int draftEveryLevels)
        {
            MaxLevel = maxLevel;
            BaseSkillMax = baseSkillMax;
            SkillMaxCap = skillMaxCap;
            ActiveSlots = activeSlots;
            RespecUnitCost = respecUnitCost;
            DraftEveryLevels = draftEveryLevels;
        }

        public static readonly ProgressionRulesDto Default =
            new ProgressionRulesDto(50, 3, 6, 2, 10, 5);
    }

    /// <summary>
    /// 线缆颜色配置行(data/rules/automation.json 的 <c>wire_colors</c>)。
    /// <see cref="Id"/> 0 保留为默认色,配置行从 1 起连续;颜色不另立枚举,统一由本表取值。
    /// </summary>
    public readonly struct WireColorDto
    {
        /// <summary>颜色 ID(1..N;0 = 默认/无染色)。</summary>
        public readonly byte Id;
        /// <summary>稳定 key(存档/命令/测试用,如 red/blue)。</summary>
        public readonly string Key;
        /// <summary>显示名 key(本地化用,如 wire_color.red)。</summary>
        public readonly string NameKey;

        public WireColorDto(byte id, string key, string nameKey)
        {
            Id = id;
            Key = key;
            NameKey = nameKey;
        }
    }

    /// <summary>自动化规则(data/rules/automation.json;缺表时用 <see cref="Default"/>)。</summary>
    public readonly struct AutomationRulesDto
    {
        public readonly int SimDistanceChunks;
        public readonly int MachineBudgetPerTick;
        public readonly int PipeBudgetPerTick;
        public readonly int SignalIterations;
        public readonly int PistonChain;
        /// <summary>线缆颜色表(按 Id 升序;0 = 默认色,不在表内)。</summary>
        public readonly WireColorDto[] WireColors;

        public AutomationRulesDto(int simDistanceChunks, int machineBudgetPerTick,
            int pipeBudgetPerTick, int signalIterations, int pistonChain,
            WireColorDto[]? wireColors = null)
        {
            SimDistanceChunks = simDistanceChunks;
            MachineBudgetPerTick = machineBudgetPerTick;
            PipeBudgetPerTick = pipeBudgetPerTick;
            SignalIterations = signalIterations;
            PistonChain = pistonChain;
            WireColors = wireColors ?? Array.Empty<WireColorDto>();
        }

        /// <summary>颜色 key → 颜色 ID(未知返回 0 = 默认色)。</summary>
        public byte WireColorIdOf(string key)
        {
            for (int i = 0; i < WireColors.Length; i++)
                if (string.Equals(WireColors[i].Key, key, StringComparison.Ordinal))
                    return WireColors[i].Id;
            return 0;
        }

        /// <summary>颜色 ID 是否有效(0 = 默认色,始终有效)。</summary>
        public bool HasWireColor(byte id)
        {
            if (id == 0) return true;
            for (int i = 0; i < WireColors.Length; i++)
                if (WireColors[i].Id == id) return true;
            return false;
        }

        /// <summary>颜色 ID → 显示名 key(未知返回空串)。</summary>
        public string WireColorNameKey(byte id)
        {
            for (int i = 0; i < WireColors.Length; i++)
                if (WireColors[i].Id == id) return WireColors[i].NameKey;
            return string.Empty;
        }

        public static readonly AutomationRulesDto Default =
            new AutomationRulesDto(4, 1024, 4096, 64, 16);
    }

    /// <summary>战斗与技能全局调参表(data/rules/combat.json;缺表时用 <see cref="Default"/>)。</summary>
    public readonly struct CombatRulesDto
    {
        public readonly int HpBase;
        public readonly int HpPerConstitution;
        public readonly int MpBase;
        public readonly int MpPerIntellect;
        public readonly int AttackBase;
        public readonly int AttackPerStrength;
        public readonly int ArmorDivisor;
        public readonly int ResistDivisor;
        public readonly int MovePerAgilityDivisor;
        public readonly int BasicAttackIntervalTicks;

        public readonly Fp32 MoveBase;
        public readonly Fp32 CritBase;
        public readonly Fp32 CritMult;
        public readonly Fp32 CooldownMultMin;
        public readonly Fp32 CooldownMultMax;
        public readonly Fp32 CostMultMin;
        public readonly Fp32 CostMultMax;

        public CombatRulesDto(int hpBase, int hpPerConstitution, int mpBase, int mpPerIntellect,
            int attackBase, int attackPerStrength, int armorDivisor, int resistDivisor,
            int movePerAgilityDivisor, int basicAttackIntervalTicks,
            Fp32 moveBase, Fp32 critBase, Fp32 critMult,
            Fp32 cooldownMultMin, Fp32 cooldownMultMax, Fp32 costMultMin, Fp32 costMultMax)
        {
            HpBase = hpBase;
            HpPerConstitution = hpPerConstitution;
            MpBase = mpBase;
            MpPerIntellect = mpPerIntellect;
            AttackBase = attackBase;
            AttackPerStrength = attackPerStrength;
            ArmorDivisor = armorDivisor;
            ResistDivisor = resistDivisor;
            MovePerAgilityDivisor = movePerAgilityDivisor;
            BasicAttackIntervalTicks = basicAttackIntervalTicks;
            MoveBase = moveBase;
            CritBase = critBase;
            CritMult = critMult;
            CooldownMultMin = cooldownMultMin;
            CooldownMultMax = cooldownMultMax;
            CostMultMin = costMultMin;
            CostMultMax = costMultMax;
        }

        /// <summary>旧硬编码常量,保证缺表时 Mech 单测等行为不变。</summary>
        public static readonly CombatRulesDto Default = new CombatRulesDto(
            50, 5, 20, 5, 5, 1, 4, 4, 100, 30,
            Fp32.FromRatio(1, 5),
            Fp32.FromRatio(1, 20),
            Fp32.FromRatio(3, 2),
            Fp32.FromRatio(1, 10),
            Fp32.FromInt(3),
            Fp32.FromRatio(1, 10),
            Fp32.FromInt(3));
    }
}
