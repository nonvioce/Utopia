using System;
using SimCore.Infra;

namespace SimCore.Content
{
    /// <summary>种族/职业强度档(Task 3 挂到种族/职业上;Task 2 先用于难度出身限制)。</summary>
    [Flags]
    public enum PowerTier : byte
    {
        None = 0,
        Weak = 1,
        Standard = 2,
        Strong = 4,
    }

    /// <summary>开局携带物品(句柄 + 数量)。</summary>
    public readonly struct StartingItem
    {
        public readonly ushort ItemId;
        public readonly int Count;

        public StartingItem(ushort itemId, int count)
        {
            ItemId = itemId;
            Count = count;
        }
    }

    /// <summary>难度 DTO(data/difficulties/*.json;运行期只读)。</summary>
    public readonly struct DifficultyDto
    {
        public readonly ushort Id;
        public readonly string StringId;
        public readonly bool IsDefault;
        public readonly int Order;
        public readonly string Name;
        public readonly string NameKey;
        public readonly string Description;
        public readonly string[] Features;

        public readonly Fp32 SurvivalDecayMult;
        public readonly Fp32 MonsterStatMult;
        public readonly Fp32 MonsterSpawnIntervalMult;
        public readonly int MonsterMaxCount;
        public readonly bool SpawnDay;
        public readonly bool SpawnNight;
        public readonly int MonsterMinDistanceBonus;
        public readonly int MonsterMaxDistanceBonus;

        public readonly Fp32 PlayerDamageTakenMult;
        public readonly Fp32 LootBonus;
        public readonly Fp32 ExpRateMult;
        public readonly Fp32 NodeDensityMult;
        public readonly Fp32 NodeRespawnMult;
        public readonly bool DeathKeepsItems;
        public readonly bool Ironman;
        /// <summary>是否允许睡觉跳到清晨(噩梦 = false)。</summary>
        public readonly bool SleepAllowed;
        /// <summary>治疗物品效果倍率(噩梦 0.5)。</summary>
        public readonly Fp32 HealMult;
        /// <summary>死亡永久丢失金币百分比(0..100)。</summary>
        public readonly int GoldLossPct;

        public readonly StartingItem[] StartingItems;
        public readonly uint[] PlayerPassives;
        public readonly uint[] MonsterPassives;
        public readonly PowerTier AllowedTiers;

        public DifficultyDto(ushort id, string stringId, bool isDefault, int order,
            string name, string nameKey, string description, string[] features,
            Fp32 survivalDecayMult, Fp32 monsterStatMult, Fp32 monsterSpawnIntervalMult,
            int monsterMaxCount, bool spawnDay, bool spawnNight,
            int monsterMinDistanceBonus, int monsterMaxDistanceBonus,
            Fp32 playerDamageTakenMult, Fp32 lootBonus, Fp32 expRateMult,
            Fp32 nodeDensityMult, Fp32 nodeRespawnMult,
            bool deathKeepsItems, bool ironman,
            StartingItem[] startingItems, uint[] playerPassives, uint[] monsterPassives,
            PowerTier allowedTiers, bool sleepAllowed = true, int healPct = 100, int goldLossPct = 0)
        {
            Id = id;
            StringId = stringId;
            IsDefault = isDefault;
            Order = order;
            Name = name;
            NameKey = nameKey;
            Description = description;
            Features = features;
            SurvivalDecayMult = survivalDecayMult;
            MonsterStatMult = monsterStatMult;
            MonsterSpawnIntervalMult = monsterSpawnIntervalMult;
            MonsterMaxCount = monsterMaxCount;
            SpawnDay = spawnDay;
            SpawnNight = spawnNight;
            MonsterMinDistanceBonus = monsterMinDistanceBonus;
            MonsterMaxDistanceBonus = monsterMaxDistanceBonus;
            PlayerDamageTakenMult = playerDamageTakenMult;
            LootBonus = lootBonus;
            ExpRateMult = expRateMult;
            NodeDensityMult = nodeDensityMult;
            NodeRespawnMult = nodeRespawnMult;
            DeathKeepsItems = deathKeepsItems;
            Ironman = ironman;
            SleepAllowed = sleepAllowed;
            HealMult = Fp32.FromRatio(Math.Clamp(healPct, 0, 500), 100);
            GoldLossPct = Math.Clamp(goldLossPct, 0, 100);
            StartingItems = startingItems;
            PlayerPassives = playerPassives;
            MonsterPassives = monsterPassives;
            AllowedTiers = allowedTiers;
        }

        /// <summary>指定强度档是否被允许。</summary>
        public bool Allows(PowerTier tier) => (AllowedTiers & tier) == tier;
    }

    /// <summary>难度规则:DTO 的运行时数值形态(后续 SimCore 按此消费)。</summary>
    public readonly struct DifficultyRules
    {
        public readonly Fp32 SurvivalDecayMult;
        public readonly Fp32 MonsterStatMult;
        public readonly Fp32 PlayerDamageTakenMult;
        public readonly Fp32 LootBonus;
        public readonly Fp32 ExpRateMult;
        public readonly Fp32 NodeDensityMult;
        public readonly Fp32 NodeRespawnMult;
        public readonly Fp32 MonsterSpawnIntervalMult;
        public readonly int MonsterMaxCount;
        public readonly int MonsterMinDistanceBonus;
        public readonly int MonsterMaxDistanceBonus;
        public readonly bool SpawnDay;
        public readonly bool SpawnNight;
        public readonly bool DeathKeepsItems;
        public readonly bool Ironman;
        public readonly bool SleepAllowed;
        public readonly int GoldLossPct;
        public readonly Fp32 HealMult;
        public readonly StartingItem[] StartingItems;
        public readonly uint[] PlayerPassives;
        public readonly uint[] MonsterPassives;

        public DifficultyRules(Fp32 survivalDecayMult, Fp32 monsterStatMult,
            Fp32 playerDamageTakenMult, Fp32 lootBonus, Fp32 expRateMult,
            Fp32 nodeDensityMult, Fp32 nodeRespawnMult, Fp32 monsterSpawnIntervalMult,
            int monsterMaxCount, int monsterMinDistanceBonus, int monsterMaxDistanceBonus,
            bool spawnDay, bool spawnNight, bool deathKeepsItems, bool ironman,
            StartingItem[] startingItems, uint[] playerPassives, uint[] monsterPassives,
            bool sleepAllowed = true, int healPct = 100, int goldLossPct = 0)
        {
            SurvivalDecayMult = survivalDecayMult;
            MonsterStatMult = monsterStatMult;
            PlayerDamageTakenMult = playerDamageTakenMult;
            LootBonus = lootBonus;
            ExpRateMult = expRateMult;
            NodeDensityMult = nodeDensityMult;
            NodeRespawnMult = nodeRespawnMult;
            MonsterSpawnIntervalMult = monsterSpawnIntervalMult;
            MonsterMaxCount = monsterMaxCount;
            MonsterMinDistanceBonus = monsterMinDistanceBonus;
            MonsterMaxDistanceBonus = monsterMaxDistanceBonus;
            SpawnDay = spawnDay;
            SpawnNight = spawnNight;
            DeathKeepsItems = deathKeepsItems;
            Ironman = ironman;
            SleepAllowed = sleepAllowed;
            GoldLossPct = Math.Clamp(goldLossPct, 0, 100);
            HealMult = Fp32.FromRatio(Math.Clamp(healPct, 0, 500), 100);
            StartingItems = startingItems;
            PlayerPassives = playerPassives;
            MonsterPassives = monsterPassives;
        }

        /// <summary>从 DTO 拷贝字段。</summary>
        public static DifficultyRules From(in DifficultyDto dto)
        {
            return new DifficultyRules(
                dto.SurvivalDecayMult, dto.MonsterStatMult, dto.PlayerDamageTakenMult,
                dto.LootBonus, dto.ExpRateMult, dto.NodeDensityMult, dto.NodeRespawnMult,
                dto.MonsterSpawnIntervalMult, dto.MonsterMaxCount,
                dto.MonsterMinDistanceBonus, dto.MonsterMaxDistanceBonus,
                dto.SpawnDay, dto.SpawnNight, dto.DeathKeepsItems, dto.Ironman,
                dto.StartingItems, dto.PlayerPassives, dto.MonsterPassives, dto.SleepAllowed,
                (int)(dto.HealMult * Fp32.FromInt(100)).ToIntRounded(), dto.GoldLossPct);
        }

        /// <summary>生存衰减倍率应用(倍率 = 1 时逐位原样返回,困难档无操作)。</summary>
        public Fp32 ScaleDecay(Fp32 value)
            => SurvivalDecayMult.Raw == Fp32.OneRaw ? value : value * SurvivalDecayMult;

        /// <summary>玩家受伤倍率应用(倍率 = 1 时逐位原样返回)。</summary>
        public Fp32 ScaleIncomingDamage(Fp32 value)
            => PlayerDamageTakenMult.Raw == Fp32.OneRaw ? value : value * PlayerDamageTakenMult;

        /// <summary>野生怪属性倍率应用(倍率 = 1 时逐位原样返回)。</summary>
        /// <summary>治疗倍率应用(噩梦 0.5)。</summary>
        public Fp32 ScaleHealing(Fp32 value)
            => HealMult.Raw == Fp32.OneRaw ? value : value * HealMult;

        public Fp32 ScaleMonsterStat(Fp32 value)
            => MonsterStatMult.Raw == Fp32.OneRaw ? value : value * MonsterStatMult;

        /// <summary>困难档规则(当前平衡:全部乘率为 1/0,5 怪,无额外内容)。</summary>
        public static readonly DifficultyRules Hard = new DifficultyRules(
            Fp32.One, Fp32.One, Fp32.One, Fp32.Zero, Fp32.One,
            Fp32.One, Fp32.One, Fp32.One, 5, 0, 0,
            true, true, false, false,
            Array.Empty<StartingItem>(), Array.Empty<uint>(), Array.Empty<uint>(), true);
    }
}
