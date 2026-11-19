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

    /// <summary>自动化规则(data/rules/automation.json;缺表时用 <see cref="Default"/>)。</summary>
    public readonly struct AutomationRulesDto
    {
        public readonly int SimDistanceChunks;
        public readonly int MachineBudgetPerTick;
        public readonly int PipeBudgetPerTick;
        public readonly int SignalIterations;
        public readonly int PistonChain;

        public AutomationRulesDto(int simDistanceChunks, int machineBudgetPerTick,
            int pipeBudgetPerTick, int signalIterations, int pistonChain)
        {
            SimDistanceChunks = simDistanceChunks;
            MachineBudgetPerTick = machineBudgetPerTick;
            PipeBudgetPerTick = pipeBudgetPerTick;
            SignalIterations = signalIterations;
            PistonChain = pistonChain;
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
