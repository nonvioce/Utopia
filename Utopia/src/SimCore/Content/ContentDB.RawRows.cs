using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using SimCore.Components;
using SimCore.Infra;
using SimCore.Mech;

namespace SimCore.Content
{
    public sealed partial class ContentDB : IContent, IClockConfig
    {
        // ==================== 原始记录(加载中间态,字符串引用) ====================

        private class RawRow
        {
            public string Id = string.Empty;
            /// <summary>显式句柄(0 = 按 ID 字典序自动分配;旧内容显式固定以保持存档兼容)。</summary>
            public int Handle;
        }

        private sealed class RawRace : RawRow
        {
            public byte Str, Agi, Int, Vit;
            public string[] Passives = Array.Empty<string>();
            public string[] InitialSkills = Array.Empty<string>();
            public byte Direction = 0xFF;
            public bool EggLaying;
            public string NameKey = string.Empty;
            public string Description = string.Empty;
            public int MaxChaseDistance;
            public bool PlayerSelectable;
            public PowerTier Tier = PowerTier.Standard;
        }

        private sealed class RawClass : RawRow
        {
            public string[] SkillSlots = Array.Empty<string>();
            public string[] Passives = Array.Empty<string>();
            public byte Direction = 0xFF;
            public string ExpCurve = string.Empty;
            public string NameKey = string.Empty;
            public string Description = string.Empty;
            public bool PlayerSelectable;
            public StatModifier[] StatGrowth = Array.Empty<StatModifier>();
            public PowerTier Tier = PowerTier.Standard;
        }

        private sealed class RawStatus : RawRow
        {
            public byte MaxStacks;
            public StatusStackRule StackRule;
            public int DurationTicks;
            public Fp32 ShieldPerStack;
            public ushort ConflictGroup;
            public ControlType ControlType;
            public StatModifier[] StatMods = Array.Empty<StatModifier>();
            /// <summary>tick_effects 数组原始 JSON(引用解析推迟到 BuildStatuses)。</summary>
            public string TickEffectsJson = string.Empty;
            /// <summary>防御方伤害标签 ID(M4;空 = 无)。</summary>
            public string DamageTag = string.Empty;
        }

        private sealed class RawDamageTag : RawRow
        {
            public string NameKey = string.Empty;
        }

        private sealed class RawDamageRule : RawRow
        {
            public string DamageType = string.Empty;
            public string DefenderTag = string.Empty;
            public Fp32 Multiplier = Fp32.One;
        }

        private sealed class RawSkill : RawRow
        {
            public string NameKey = string.Empty;
            public string Description = string.Empty;
            public SkillKind Kind = SkillKind.Active;
            public SkillTier Tier = SkillTier.Special;
            public SkillSource Source = SkillSource.Class;
            public byte BaseMaxLevel = 1;
            public SkillScalingMode ScalingMode = SkillScalingMode.Linear;
            public Fp32 BaseScale = Fp32.One;
            public Fp32 PerLevel = Fp32.Zero;
            public Fp32 Growth = Fp32.One;
            public Fp32[]? LevelValues;
            public int[]? LevelCosts;
            public ushort StackGroup;
            public int Priority;
            public bool Unique;
            public ushort Flags;
            public TriggerPoint Trigger = TriggerPoint.StatMod;
            public int CooldownTicks;
            public Fp32 ManaCost;
            public int CastTimeTicks;
            public SkillTargeting Targeting;
            public int RangeCells;
            public Fp32 ProjectileSpeed;
            /// <summary>effects 数组的原始 JSON 文本(引用解析推迟到句柄分配完成后,见 BuildSkills)。</summary>
            public string EffectsJson = string.Empty;
            /// <summary>conditions 数组的原始 JSON 文本。</summary>
            public string ConditionsJson = string.Empty;
            public byte Direction = 0xFF;
        }

        private sealed class RawPassive : RawRow
        {
            public string Source = string.Empty;
            public TriggerPoint Trigger;
            public int Priority;
            /// <summary>conditions 数组的原始 JSON 文本(引用解析推迟到句柄分配完成后)。</summary>
            public string ConditionsJson = string.Empty;
            /// <summary>effects 数组的原始 JSON 文本。</summary>
            public string EffectsJson = string.Empty;
            public byte Direction = 0xFF;
            public string Description = string.Empty;
            public string NameKey = string.Empty;
            // 统一技能表附加字段(缺省值保持旧内容行为)
            public SkillKind Kind = SkillKind.Passive;
            public SkillTier Tier = SkillTier.General;
            public byte BaseMaxLevel = 3;
            public SkillScalingMode ScalingMode = SkillScalingMode.Linear;
            public Fp32 BaseScale = Fp32.One;
            public Fp32 PerLevel = Fp32.FromDecimal(0.5m);
            public Fp32 Growth = Fp32.One;
            public Fp32[]? LevelValues;
            public int[]? LevelCosts;
            public ushort StackGroup;
            public bool Unique;
            public ushort Flags;
        }

        private sealed class RawItem : RawRow
        {
            public ItemCategory MainCategory;
            public ItemTags Tags;
            public byte Direction = 0xFF;
            public int StackSize;
            public byte ToolTier;
            public byte EquipSlot;
            public ushort BlockId;
            public ItemInteractKind InteractKind;
            public string KnowledgeReq = string.Empty;
            public Fp32 PriceBase;
            public int CapturePower;
            public string UseEffectsJson = string.Empty;
            public StatModifier[] StatContrib = Array.Empty<StatModifier>();
            public int Warmth;
            public string[] WeaponSkills = Array.Empty<string>();
            public string Material = string.Empty;
            public int Durability;
            public string[] Parts = Array.Empty<string>();
            public byte ToolType;
            public int AttackRange = 1;
            public string AmmoItem = string.Empty;
        }

        private sealed class RawPart : RawRow
        {
            public string NameKey = string.Empty;
            public string Slot = string.Empty;
            public string Material = string.Empty;
            public StatModifier[] StatContrib = Array.Empty<StatModifier>();
        }

        private sealed class RawKnowledge : RawRow
        {
            public (KnowledgeUnlockType Type, int Param, string ParamRef)[] Paths
                = Array.Empty<(KnowledgeUnlockType, int, string)>();
            public string[] RecipesUnlocked = Array.Empty<string>();
        }

        private sealed class RawRecipe : RawRow
        {
            public (string ItemId, int Count)[] Inputs = Array.Empty<(string, int)>();
            public string OutputItem = string.Empty;
            public int OutputCount;
            public string Station = string.Empty;
            public string StationBlock = string.Empty;
            public string KnowledgeReq = string.Empty;
            public int TimeTicks;
            public byte Direction = 0xFF;
        }

        private sealed class RawGatherable : RawRow
        {
            public GatherableCategory Category;
            public GatherableScatterBase ScatterBase = GatherableScatterBase.Grass;
            public ushort TerrainId;
            public byte ToolTier;
            public int ProficiencyReq;
            public string LootTable = string.Empty;
            public int RespawnTicks;
            public string SeedItem = string.Empty;
            public int ScatterWeight;
            public byte HarvestCharges = 1;
            public int Hardness;
            public byte ToolType;
        }

        private sealed class RawBlock : RawRow
        {
            public int BlockId;
            public int Hardness;
            public byte ToolType;
            public byte ToolTier;
        }

        private sealed class RawBiome : RawRow
        {
            public string NameKey = string.Empty;
            public string Category = string.Empty;
            public string Ground = string.Empty;
            public byte TempBand = 1;
            public byte HumBand = 1;
            public bool HasScatter;
            public string[] ScatterIds = Array.Empty<string>();
            public int[] ScatterWeights = Array.Empty<int>();
            public SpawnRuleSpec[] SpawnRuleSpecs = Array.Empty<SpawnRuleSpec>();
            public int Weight = 1;
            public int GrassWeight;
            public int StoneWeight;
            public int WaterWeight;
        }

        private sealed class RawDialogue : RawRow
        {
            public string NpcRole = string.Empty;
            public string Start = string.Empty;
            public RawDialogueNode[] Nodes = Array.Empty<RawDialogueNode>();
        }

        private sealed class RawDialogueNode
        {
            public string Id = string.Empty;
            public string TextKey = string.Empty;
            public string Text = string.Empty;
            public RawDialogueOption[] Options = Array.Empty<RawDialogueOption>();
        }

        private sealed class RawDialogueOption
        {
            public string TextKey = string.Empty;
            public string Text = string.Empty;
            public string Action = string.Empty;
            public string Quest = string.Empty;
            public string Next = string.Empty;
        }

        private sealed class RawFaction : RawRow
        {
            public string NameKey = string.Empty;
            public int DefaultReputation;
            public int HostileThreshold = -100;
            public (ushort ActType, int Delta)[] ActDeltas = Array.Empty<(ushort, int)>();
        }

        private sealed class RawTown : RawRow
        {
            public string NameKey = string.Empty;
            public int X;
            public int Y;
            public string Faction = string.Empty;
            public (string Item, int Count)[] Stock = Array.Empty<(string, int)>();
            public string[] Produce = Array.Empty<string>();
            public string[] Seeds = Array.Empty<string>();
            public string[] Supplies = Array.Empty<string>();
            /// <summary>建筑矩形(BlockId, x, y, w, h),相对城镇中心。</summary>
            public (int BlockId, int X, int Y, int W, int H)[] Buildings =
                Array.Empty<(int, int, int, int, int)>();
            /// <summary>NPC 布置(Role, x, y, NameIndex),相对城镇中心。</summary>
            public (int Role, int X, int Y, int NameIndex)[] Npcs = Array.Empty<(int, int, int, int)>();
        }

        private sealed class RawAchievement : RawRow
        {
            public string Name = string.Empty;
            public string Description = string.Empty;
            public AchievementCategory Category;
            public bool Hidden;
            public RawQuestObjective[] Objectives = Array.Empty<RawQuestObjective>();
            public string[] RewardItems = Array.Empty<string>();
            public int RewardExp;
            public string RewardPassive = string.Empty;
        }

        private sealed class RawBrain : RawRow
        {
            public string NameKey = string.Empty;
            /// <summary>-1 = 不绑定角色;0..3 = NpcRoles。</summary>
            public sbyte NpcRole = -1;
            public string Race = string.Empty;
            public int VisionRadius;
            public int[] Weights = new int[6];
        }

        private sealed class RawSchedule : RawRow
        {
            public string NameKey = string.Empty;
            /// <summary>-1 = 不绑定角色;0..3 = NpcRoles。</summary>
            public sbyte NpcRole = -1;
            public int WorkStart = 6000;
            public int WorkEnd = 21000;
            public bool HomeWhenOffDuty = true;
        }

        private struct SpawnRuleSpec
        {
            public string Race;
            public string Class;
            public int Weight;
            public bool NightOnly;
            public int MinDistance;
            public int MaxDistance;
        }

        private sealed class RawWorldGen : RawRow
        {
            public Fp32 SeaLevel = Fp32.FromRatio(34, 100);
            public Fp32 StoneThreshold = Fp32.FromRatio(60, 100);
            public int ContinentScale = 256;
            public Fp32 ContinentWeight = Fp32.FromRatio(7, 10);
            public int RiverScale = 64;
            public int RiverWidth = 2;
            public Fp32 RiverDepth = Fp32.FromRatio(6, 100);
            public int LakeScale = 96;
            public Fp32 LakeThreshold = Fp32.FromRatio(18, 100);
            public Fp32 LakeDepth = Fp32.FromRatio(8, 100);
            public ushort WaterBlock = 83;
            public int SpawnDryRadius = 24;
            public int StoneScale = 32;
            public int WaterScale = 48;
            public int BeachWidth = 1;
        }

        private sealed class RawCrop : RawRow
        {
            public string GeneTable = string.Empty;
            public string SeedItem = string.Empty;
            public CropStageSpec[] Stages = Array.Empty<CropStageSpec>();
            /// <summary>产物物品原始 ID 串(与 Yields 下标对应,构建期解析句柄)。</summary>
            public string[] YieldItemIds = Array.Empty<string>();
            public CropYieldSpec[] Yields = Array.Empty<CropYieldSpec>();
            public EnvRange Env;
            public Fp32 PestResistanceBase;
            public byte[] PlantingTerms = Array.Empty<byte>();
            public int GrowthDays;
            public Fp32 OffSeasonYieldMult = Fp32.FromRatio(2, 5);
            public Fp32 OffSeasonQualityMult = Fp32.FromRatio(1, 2);
            public Fp32 OffSeasonPestAdd = Fp32.FromRatio(2, 5);
            public Fp32 OffSeasonInputMult = Fp32.FromRatio(3, 2);
            public int RegrowDays;
            public int SuitabilityFalloffTerms = 6;
            public bool NeedsWatering = true;
            public bool IsPaddy;
            public byte HarvestMethod;
            public byte HarvestMinQuality;
            public byte HarvestMaxQuality = 255;
            public Fp32 ExtraHarvestChance = Fp32.Zero;
            public Fp32 HarvestMaxIncreasePerFarmingLevel = Fp32.Zero;
            public int HarvestExp = 5;
            public Fp32 SeedReturnChance = Fp32.FromRatio(3, 5);
            public int SeedReturnMin = 1;
            public int SeedReturnMax = 1;
            public byte Family;
        }

        private sealed class RawFertilizer : RawRow
        {
            public string Item = string.Empty;
            public Fp32 SpeedPct = Fp32.Zero;
            public byte QualityBoost;
            public Fp32 RetainPct = Fp32.Zero;
            public Fp32 YieldPct = Fp32.Zero;
            public Fp32 FertilityAdd = Fp32.Zero;
            public int DurationDays;
            public bool ApplyAfterPlant;
            public bool Organic;
        }

        private sealed class RawGene : RawRow
        {
            public LocusDto[] Loci = Array.Empty<LocusDto>();
            public byte[] CrossPerturb = Array.Empty<byte>();
            /// <summary>跨种族位点映射(M4):父系基因表 ID + 位点下标映射。</summary>
            public (string Species, byte[] Map)[] CrossCompat = Array.Empty<(string, byte[])>();
        }

        private sealed class RawMachine : RawRow
        {
            public MachineCategory Category;
            public int WaterIntakeRadius;
            public string[] ProcessInputs = Array.Empty<string>();
            public string[] ProcessOutputs = Array.Empty<string>();
            public int ProcessDuration;
            public string KnowledgeReq = string.Empty;
            public string[] FarmActions = Array.Empty<string>();
            public int FarmRadius;
            public string SpawnRace = string.Empty;
            public int SpawnInterval;
            public int SpawnMax;
            public LogicRole LogicRole;
            public int Interval;
            public int Range = 1;
            public byte Ports;
            public byte DefaultRot;
            public byte ToolTier;
            public int Threshold = 3;
        }

        private sealed class RawQuest : RawRow
        {
            public QuestChain Chain;
            public string[] Prerequisites = Array.Empty<string>();
            public RawQuestStage[] Stages = Array.Empty<RawQuestStage>();
            public RawQuestDynamic Dynamic = new RawQuestDynamic();
            public string NpcRef = string.Empty;
        }

        private sealed class RawQuestStage
        {
            public RawQuestObjective[] Objectives = Array.Empty<RawQuestObjective>();
            public string[] RewardItems = Array.Empty<string>();
            public int RewardExp;
            public string RewardPassive = string.Empty;
        }

        private sealed class RawQuestObjective
        {
            public QuestObjectiveType Type;
            public string Target = string.Empty;
            public int Count;
        }

        private sealed class RawQuestDynamic
        {
            public string[] TargetPool = Array.Empty<string>();
            public int CountMin, CountMax;
            public string[] RewardPool = Array.Empty<string>();
        }

        private sealed class RawMutation : RawRow
        {
            public string Name = string.Empty;
            public MutationCategory Category;
            public int Weight;
            public Fp32 HeredityProb;
            public StatModifier[] StatEffects = Array.Empty<StatModifier>();
            public string[] Passives = Array.Empty<string>();
            public string CureItem = string.Empty;
            public byte Direction = 0xFF;
            /// <summary>条件效果阈值(0 = 无条件)。</summary>
            public int HpBelowPercent;
            /// <summary>附加平 A 射程(B5-e;0 = 无)。</summary>
            public int ReachBonus;
        }

        private sealed class RawEconomyRow : RawRow
        {
            public string ItemId = string.Empty;
            public Fp32 Base, K, Min, Max;
        }

        private sealed class RawMoralityAct : RawRow
        {
            public ushort ActType;
            public int Delta;
        }

        private sealed class RawCurve : RawRow
        {
            public string Type = string.Empty;
            public int MaxLevel;
            public Fp32 A, B, C;
        }

        private sealed class RawLootTable : RawRow
        {
            public RawLootEntry[] Entries = Array.Empty<RawLootEntry>();
        }

        private sealed class RawLootEntry
        {
            public string ItemId = string.Empty;
            public int Weight;
            public int CountMin, CountMax;
            public bool Rare;
            public string NestedTableId = string.Empty;
        }

        private sealed class RawProgressionRules : RawRow
        {
            public int MaxLevel;
            public int BaseSkillMax;
            public int SkillMaxCap;
            public int ActiveSlots;
            public int RespecUnitCost;
            public int DraftEveryLevels;
        }

        private sealed class RawAutomationRules : RawRow
        {
            public int SimDistanceChunks;
            public int MachineBudgetPerTick;
            public int PipeBudgetPerTick;
            public int SignalIterations;
            public int PistonChain;
            public WireColorDto[] WireColors = System.Array.Empty<WireColorDto>();
        }

        private sealed class RawCombatRules : RawRow
        {
            public int HpBase;
            public int HpPerConstitution;
            public int MpBase;
            public int MpPerIntellect;
            public int AttackBase;
            public int AttackPerStrength;
            public int ArmorDivisor;
            public int ResistDivisor;
            public int MovePerAgilityDivisor;
            public int BasicAttackIntervalTicks;
            public Fp32 MoveBase;
            public Fp32 CritBase;
            public Fp32 CritMult;
            public Fp32 CooldownMultMin;
            public Fp32 CooldownMultMax;
            public Fp32 CostMultMin;
            public Fp32 CostMultMax;
        }

        private sealed class RawDifficulty : RawRow
        {
            public int Order;
            public bool IsDefault;
            public string Name = string.Empty;
            public string NameKey = string.Empty;
            public string Description = string.Empty;
            public string[] Features = Array.Empty<string>();
            public Fp32 SurvivalDecayMult = Fp32.One;
            public Fp32 MonsterStatMult = Fp32.One;
            public Fp32 MonsterSpawnIntervalMult = Fp32.One;
            public int MonsterMaxCount;
            public bool SpawnDay = true;
            public bool SpawnNight = true;
            public int MonsterMinDistanceBonus;
            public int MonsterMaxDistanceBonus;
            public Fp32 PlayerDamageTakenMult = Fp32.One;
            public Fp32 LootBonus = Fp32.Zero;
            public Fp32 ExpRateMult = Fp32.One;
            public Fp32 NodeDensityMult = Fp32.One;
            public Fp32 NodeRespawnMult = Fp32.One;
            public bool DeathKeepsItems;
            public bool Ironman;
            public bool SleepAllowed = true;
            public Fp32 HealMult = Fp32.One;
            public int GoldLossPct;
            public (string ItemId, int Count)[] StartingItems = Array.Empty<(string, int)>();
            public string[] PlayerPassives = Array.Empty<string>();
            public string[] MonsterPassives = Array.Empty<string>();
            public string[] AllowedPowerTiers = Array.Empty<string>();
        }

    }
}
