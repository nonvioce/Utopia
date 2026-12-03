using System;
using System.Collections.Generic;
using SimCore.Content;
using SimCore.Infra;

namespace SimCore.Tests
{
    /// <summary>
    /// 测试用轻量 IContent:单测只需状态表(Mech 模块单测不加载整个 data 目录)。
    /// 只查不迭代;句柄按注册序分配(确定性)。
    /// </summary>
    public sealed class TestContent : IContent
    {
        private readonly StatusDto[] _statuses = new StatusDto[256];
        private readonly Dictionary<uint, LootTableDto> _loot = new Dictionary<uint, LootTableDto>();
        private readonly Dictionary<string, ushort> _handles = new Dictionary<string, ushort>(StringComparerInvariant);

        private static readonly System.StringComparer StringComparerInvariant = System.StringComparer.Ordinal;

        /// <summary>注册状态,返回句柄。</summary>
        public ushort AddStatus(string id, byte maxStacks, StatusStackRule rule, int durationTicks,
            Fp32 shieldPerStack, ushort conflictGroup, ControlType controlType, params StatModifier[] mods)
        {
            ushort h = (ushort)(_handles.Count + 1);
            _handles.Add(id, h);
            _statuses[h] = new StatusDto(h, maxStacks, rule, durationTicks, shieldPerStack,
                conflictGroup, controlType, mods, null);
            return h;
        }

        public bool TryGetStatus(ushort refId, out StatusDto dto)
        {
            if (refId == 0 || refId >= _statuses.Length || _statuses[refId].Id == 0)
            {
                dto = default;
                return false;
            }
            dto = _statuses[refId];
            return true;
        }

        public ushort StatusIdOf(string id) => _handles.TryGetValue(id, out ushort h) ? h : (ushort)0;

        // ---- 其余接口:测试不涉及,一律空实现 ----

        public bool TryGetRace(ushort refId, out RaceDto dto) { dto = default; return false; }
        public bool TryGetClass(ushort refId, out ClassDto dto) { dto = default; return false; }
        public bool TryGetSkill(ushort refId, out SkillDto dto) { dto = default; return false; }
        public bool TryGetPassive(uint refId, out PassiveDto dto) { dto = default; return false; }
        public bool TryGetLootTable(uint refId, out LootTableDto dto) => _loot.TryGetValue(refId, out dto);
        public bool TryGetDifficulty(ushort refId, out DifficultyDto dto) { dto = default; return false; }
        public ushort DifficultyIdOf(string id) => 0;
        public ushort DefaultDifficultyId => 0;
        public bool TryGetDecor(ushort refId, out DecorDto dto) { dto = default; return false; }
        public ushort DecorIdOf(string id) => 0;
        public int DecorCount => 0;

        /// <summary>注册掉落表,返回句柄(嵌套表测试用)。</summary>
        public uint AddLootTable(params LootEntrySpec[] entries)
        {
            uint h = (uint)_loot.Count + 1;
            _loot[h] = new LootTableDto(h, entries);
            return h;
        }
        public ushort SkillIdOf(string id) => 0;
        public uint PassiveIdOf(string id) => 0;
        public uint LootTableIdOf(string id) => 0;
        public ushort RaceIdOf(string id) => 0;
        public ushort ClassIdOf(string id) => 0;
        public Fp32 GetTypeMultiplier(byte damageType, ushort defenderTag) => Fp32.One;
        public ushort DamageTagIdOf(string id) => 0;

        // ---- v0.3 扩展接口:测试不涉及,一律空实现 ----

        public bool TryGetItem(ushort refId, out ItemDto dto) { dto = default; return false; }
        public ushort ItemIdOf(string id) => 0;
        public ushort BlockIdOf(string id) => 0;
        public bool TryGetKnowledge(ushort refId, out KnowledgeDto dto) { dto = default; return false; }
        public ushort KnowledgeIdOf(string id) => 0;
        public int FusionsWithDir(byte dir, Span<FusionRuleDto> outRules) => 0;
        public bool TryGetGatherable(ushort refId, out GatherableDto dto) { dto = default; return false; }
        public bool TryGetBlock(ushort blockId, out BlockDto dto) { dto = default; return false; }
        public ushort GatherableOfTerrain(ushort terrainId) => 0;
        public bool TryGetBiome(ushort refId, out BiomeDto dto) { dto = default; return false; }
        public bool TryGetDialogue(ushort refId, out DialogueDto dto) { dto = default; return false; }
        public bool TryGetDialogueByRole(byte npcRole, out DialogueDto dto) { dto = default; return false; }
        public bool TryGetFaction(ushort refId, out FactionDto dto) { dto = default; return false; }
        public ushort FactionIdOf(string id) => 0;
        public int FactionCount => 0;
        public bool TryGetTown(ushort refId, out TownDto dto) { dto = default; return false; }
        public ushort TownIdOf(string id) => 0;
        public int TownCount => 0;
        public bool TryGetBrain(ushort refId, out BrainDto dto) { dto = default; return false; }
        public ushort BrainIdOf(string id) => 0;
        public ushort BrainForRole(byte npcRole) => 0;
        public ushort BrainForRace(ushort raceRef) => 0;
        public int BrainCount => 0;
        public bool TryGetSchedule(ushort refId, out ScheduleDto dto) { dto = default; return false; }
        public ushort ScheduleIdOf(string id) => 0;
        public ushort ScheduleForRole(byte npcRole) => 0;
        public int ScheduleCount => 0;
        public bool TryGetPart(ushort refId, out PartDto dto) { dto = default; return false; }
        public ushort PartIdOf(string id) => 0;
        public int PartCount => 0;
        public bool TryGetWorldGen(out WorldGenDto dto) { dto = default; return false; }
        public ushort BiomeIdOf(string id) => 0;
        public int BiomeCount => 0;
        public bool TryGetCrop(ushort refId, out CropDto dto) { dto = default; return false; }
        public ushort CropOfSeed(ushort seedItemId) => 0;
        public bool TryGetGene(ushort refId, out GeneDto dto) { dto = default; return false; }
        public bool TryGetFertilizer(ushort refId, out FertilizerDto dto) { dto = default; return false; }
        public ushort FertilizerOfItem(ushort itemId) => 0;
        public bool TryGetMachine(ushort refId, out MachineDto dto) { dto = default; return false; }
        public bool TryGetQuest(ushort refId, out QuestDto dto) { dto = default; return false; }
                public bool TryGetAchievement(ushort refId, out AchievementDto dto) { dto = default; return false; }
        public int AchievementCount => 0;
public bool TryGetMutation(ushort refId, out MutationDto dto) { dto = default; return false; }
        public ushort MutationIdOf(string id) => 0;
        public bool TryGetRecipe(ushort refId, out RecipeDto dto) { dto = default; return false; }
        public ushort RecipeIdOf(string id) => 0;
        public bool TryGetEconomyParams(ushort itemId, out EconomyParams p) { p = default; return false; }
        public int MoralityDeltaOf(ushort actType) => 0;
        public byte DirectionOfSkill(ushort skillRef) => 0xFF;
        public bool TryGetExpCurve(ushort classRef, out long[] expTable, out int maxLevel)
        {
            expTable = System.Array.Empty<long>();
            maxLevel = 1;
            return false;
        }

        public CombatRulesDto CombatRules => CombatRulesDto.Default;
        public ProgressionRulesDto Progression => ProgressionRulesDto.Default;
        public AutomationRulesDto Automation => AutomationRulesDto.Default;
        public int SolarTermCount => 0;
        public bool TryGetSolarTerm(byte index, out SolarTermDto dto) { dto = default; return false; }
        public byte TermOfDay(int dayOfYear) => 0;
        public byte SeasonOfDay(int dayOfYear) => 0;
        public bool TryGetLivestock(ushort raceRef, out LivestockDto dto) { dto = default; return false; }
        public bool TryGetMarketTerm(byte term, out MarketTermDto dto) { dto = default; return false; }
        public FarmCostRulesDto FarmCosts => FarmCostRulesDto.Default;
        public bool TryGetNewspaper(out NewspaperDto dto) { dto = default; return false; }
        public bool TryGetNpcInfo(byte role, out NpcInfoDto dto) { dto = default; return false; }
    }
}
