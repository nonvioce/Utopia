using System;
using SimCore.Infra;

namespace SimCore.Content
{
    /// <summary>群系分类(05 biomes.category)。</summary>
    public enum BiomeCategory : byte
    {
        Temperate = 0,
        Extreme = 1,
        Special = 2,
        Magic = 3,
    }

    /// <summary>群系自然刷怪规则(M4;句柄已解析)。</summary>
    public readonly struct BiomeSpawnRule
    {
        public readonly ushort RaceRef;
        public readonly ushort ClassRef;
        public readonly int Weight;
        public readonly bool NightOnly;
        public readonly int MinDistance;
        public readonly int MaxDistance;

        public BiomeSpawnRule(ushort raceRef, ushort classRef, int weight, bool nightOnly,
            int minDistance, int maxDistance)
        {
            RaceRef = raceRef;
            ClassRef = classRef;
            Weight = weight;
            NightOnly = nightOnly;
            MinDistance = minDistance;
            MaxDistance = maxDistance;
        }
    }

    /// <summary>群系散布条目(句柄已解析)。</summary>
    public readonly struct BiomeScatterEntry
    {
        public readonly ushort Gatherable;
        public readonly int Weight;

        public BiomeScatterEntry(ushort gatherable, int weight)
        {
            Gatherable = gatherable;
            Weight = weight;
        }
    }

    /// <summary>
    /// 群系(M4):气候带 + 采集物散布 + 表现层地面样式。
    /// <see cref="HasScatter"/> = true 时 Scatter 为该群系的完整散布表(可为空);false 继承全局 gatherables.scatter_weight。
    /// </summary>
    public readonly struct BiomeDto
    {
        public readonly ushort Id;
        public readonly string NameKey;
        public readonly BiomeCategory Category;
        public readonly byte TempBand;
        public readonly byte HumBand;
        public readonly string Ground;
        public readonly BiomeScatterEntry[] Scatter;
        public readonly bool HasScatter;
        /// <summary>自然刷怪规则(M4)。</summary>
        public readonly BiomeSpawnRule[] SpawnRules;
        /// <summary>群系分布权重(M4;0 = 使用代码默认权重)。</summary>
        public readonly int Weight;
        /// <summary>地表权重(草/石/水;来自 biomes.terrain_weights;全 0 = 高度图阈值)。</summary>
        public readonly int GrassWeight;
        public readonly int StoneWeight;
        public readonly int WaterWeight;

        public BiomeDto(ushort id, string nameKey, BiomeCategory category, byte tempBand,
            byte humBand, string ground, BiomeScatterEntry[] scatter, bool hasScatter,
            BiomeSpawnRule[]? spawnRules = null, int weight = 0,
            int grassWeight = 0, int stoneWeight = 0, int waterWeight = 0)
        {
            Id = id;
            NameKey = nameKey;
            Category = category;
            TempBand = tempBand;
            HumBand = humBand;
            Ground = ground;
            Scatter = scatter;
            HasScatter = hasScatter;
            SpawnRules = spawnRules ?? System.Array.Empty<BiomeSpawnRule>();
            Weight = weight;
            GrassWeight = grassWeight;
            StoneWeight = stoneWeight;
            WaterWeight = waterWeight;
        }
    }

    public readonly struct CropDto
    {
        /// <summary>句柄。</summary>
        public readonly ushort Id;
        /// <summary>基因表句柄。</summary>
        public readonly ushort GeneTableId;
        /// <summary>生长阶段(行序 = 阶段序)。</summary>
        public readonly CropStageSpec[] Stages;
        /// <summary>收获物(行序 = 抽取序)。</summary>
        public readonly CropYieldSpec[] Yields;
        /// <summary>环境要求。</summary>
        public readonly EnvRange Env;
        /// <summary>基础抗虫(0..1,基因可提升)。</summary>
        public readonly Fp32 PestResistanceBase;
        /// <summary>种子物品句柄(M2 种子→作物映射;0 = 不可种植)。</summary>
        public readonly ushort SeedItemId;

        /// <summary>可种植节气(0..23;空 = 不限,兼容旧数据)。</summary>
        public readonly byte[] PlantingTerms;
        /// <summary>总生长天数(0 = 由 stages 的 stage_ticks 推导)。</summary>
        public readonly int GrowthDays;
        /// <summary>错季产量倍率下限(默认 0.4)。</summary>
        public readonly Fp32 OffSeasonYieldMult;
        /// <summary>错季品质倍率下限(默认 0.5;当前无品质系统,预留)。</summary>
        public readonly Fp32 OffSeasonQualityMult;
        /// <summary>错季病害概率加成(默认 0.4)。</summary>
        public readonly Fp32 OffSeasonPestAdd;
        /// <summary>错季水肥消耗倍率(默认 1.5)。</summary>
        public readonly Fp32 OffSeasonInputMult;
        /// <summary>再生作物首收后再收天数(0 = 一次性)。</summary>
        public readonly int RegrowDays;
        /// <summary>S 从种植窗口边缘衰减到 0 的节气距离(1..12;默认 6)。</summary>
        public readonly int SuitabilityFalloffTerms;
        /// <summary>是否需要浇水才会生长(默认 true)。</summary>
        public readonly bool NeedsWatering;
        /// <summary>是否稻田作物(近水自动浇水 + 25% 生长)。</summary>
        public readonly bool IsPaddy;
        /// <summary>收割方式(0 手摘 / 1 镰刀;当前全部 0)。</summary>
        public readonly byte HarvestMethod;
        /// <summary>收获品质下限(0..3)。</summary>
        public readonly byte HarvestMinQuality;
        /// <summary>收获品质上限(0..3;255 = 不限制)。</summary>
        public readonly byte HarvestMaxQuality;
        /// <summary>额外产出概率(0..0.9;循环掷)。</summary>
        public readonly Fp32 ExtraHarvestChance;
        /// <summary>每点农耕进度(折算 0..10 级)增加的最大产量。</summary>
        public readonly Fp32 HarvestMaxIncreasePerFarmingLevel;
        /// <summary>收获经验(默认 5)。</summary>
        public readonly int HarvestExp;
        /// <summary>留种概率(0..0.95;默认 0.6)。</summary>
        public readonly Fp32 SeedReturnChance;
        /// <summary>留种数量下限。</summary>
        public readonly int SeedReturnMin;
        /// <summary>留种数量上限。</summary>
        public readonly int SeedReturnMax;
        /// <summary>轮作科属(0 未知 / 1 叶菜 / 2 根茎 / 3 主粮 / 4 果实 / 5 花卉)。</summary>
        public readonly byte Family;

        public CropDto(ushort id, ushort geneTableId, CropStageSpec[] stages,
            CropYieldSpec[] yields, EnvRange env, Fp32 pestResistanceBase,
            ushort seedItemId = 0, byte[]? plantingTerms = null, int growthDays = 0,
            Fp32? offSeasonYieldMult = null, Fp32? offSeasonQualityMult = null,
            Fp32? offSeasonPestAdd = null, Fp32? offSeasonInputMult = null,
            int regrowDays = 0, int suitabilityFalloffTerms = 6,
            bool needsWatering = true, bool isPaddy = false, byte harvestMethod = 0,
            byte harvestMinQuality = 0, byte harvestMaxQuality = 255,
            Fp32? extraHarvestChance = null, Fp32? harvestMaxIncreasePerFarmingLevel = null,
            int harvestExp = 5, Fp32? seedReturnChance = null,
            int seedReturnMin = 1, int seedReturnMax = 1, byte family = 0)
        {
            Id = id;
            GeneTableId = geneTableId;
            Stages = stages;
            Yields = yields;
            Env = env;
            PestResistanceBase = pestResistanceBase;
            SeedItemId = seedItemId;
            PlantingTerms = plantingTerms ?? Array.Empty<byte>();
            GrowthDays = growthDays;
            OffSeasonYieldMult = offSeasonYieldMult ?? Fp32.FromRatio(2, 5);
            OffSeasonQualityMult = offSeasonQualityMult ?? Fp32.FromRatio(1, 2);
            OffSeasonPestAdd = offSeasonPestAdd ?? Fp32.FromRatio(2, 5);
            OffSeasonInputMult = offSeasonInputMult ?? Fp32.FromRatio(3, 2);
            RegrowDays = regrowDays;
            SuitabilityFalloffTerms = suitabilityFalloffTerms;
            NeedsWatering = needsWatering;
            IsPaddy = isPaddy;
            HarvestMethod = harvestMethod;
            HarvestMinQuality = harvestMinQuality;
            HarvestMaxQuality = harvestMaxQuality;
            ExtraHarvestChance = extraHarvestChance ?? Fp32.Zero;
            HarvestMaxIncreasePerFarmingLevel = harvestMaxIncreasePerFarmingLevel ?? Fp32.Zero;
            HarvestExp = harvestExp;
            SeedReturnChance = seedReturnChance ?? Fp32.FromRatio(3, 5);
            SeedReturnMin = seedReturnMin;
            SeedReturnMax = seedReturnMax;
            Family = family;
        }
    }

    /// <summary>等位基因 DTO(05 genes.Allele;trait_mods 的 trait 已在 ContentDB 构建期经 trait_map 解析为 stat)。</summary>
    public readonly struct AlleleDto
    {
        /// <summary>等位基因索引(0 起,位点内行序)。</summary>
        public readonly byte AlleleIndex;
        /// <summary>属性效应(已解析为 StatModifier;行序 = 表行序)。</summary>
        public readonly StatModifier[] TraitMods;

        public AlleleDto(byte alleleIndex, StatModifier[] traitMods)
        {
            AlleleIndex = alleleIndex;
            TraitMods = traitMods;
        }
    }

    /// <summary>位点 DTO(05 genes.loci)。</summary>
    public readonly struct LocusDto
    {
        /// <summary>位点索引(0 起,数组行序 = 基因组位点序,禁止重排)。</summary>
        public readonly byte LocusIndex;
        /// <summary>等位基因列表。</summary>
        public readonly AlleleDto[] Alleles;
        /// <summary>显性关系:0 显性(取低索引) / 1 隐性(取高索引) / 2 共显(均值)。</summary>
        public readonly byte Dominance;
        /// <summary>该位点每代变异率(0..1,GeneticsEngine 逐位点使用)。</summary>
        public readonly Fp32 MutationRate;

        public LocusDto(byte locusIndex, AlleleDto[] alleles, byte dominance, Fp32 mutationRate)
        {
            LocusIndex = locusIndex;
            Alleles = alleles;
            Dominance = dominance;
            MutationRate = mutationRate;
        }
    }

    /// <summary>跨种族位点映射(M4):父系基因表句柄 + 母系位点下标 → 父系位点下标(0xFF = 无对应)。</summary>
    public readonly struct GeneCrossCompat
    {
        /// <summary>父系基因表句柄。</summary>
        public readonly ushort OtherGene;
        /// <summary>位点映射(下标 = 母系位点;值 = 父系位点,0xFF = 无对应)。</summary>
        public readonly byte[] LocusMap;

        public GeneCrossCompat(ushort otherGene, byte[] locusMap)
        {
            OtherGene = otherGene;
            LocusMap = locusMap;
        }
    }

    /// <summary>基因表 DTO(05 genes;作物与角色共用)。</summary>
    public readonly struct GeneDto
    {
        /// <summary>句柄。</summary>
        public readonly ushort Id;
        /// <summary>位点(行序 = 位点序,≤255)。</summary>
        public readonly LocusDto[] Loci;
        /// <summary>跨种族扰动率(per 其他物种句柄 → 扰动概率;0 或缺失 = 不扰动)。</summary>
        public readonly byte[] CrossPerturb;
        /// <summary>跨种族位点映射(M4;缺省 = 按位点下标直接对应)。</summary>
        public readonly GeneCrossCompat[] CrossCompat;

        public GeneDto(ushort id, LocusDto[] loci, byte[] crossPerturb,
            GeneCrossCompat[]? crossCompat = null)
        {
            Id = id;
            Loci = loci;
            CrossPerturb = crossPerturb;
            CrossCompat = crossCompat ?? System.Array.Empty<GeneCrossCompat>();
        }
    }

    /// <summary>
    /// 内容只读视图(02 §2.6 / 04 §4.0):域/机制模块经 SimContext 注入。
    /// 全部 TryGet 只查不迭代;句柄 → DTO 查找是 O(1) 数组下标。
    /// </summary>
    public interface IContent
    {
        /// <summary>按句柄取种族 DTO。</summary>
        bool TryGetRace(ushort refId, out RaceDto dto);

        /// <summary>按句柄取职业 DTO。</summary>
        bool TryGetClass(ushort refId, out ClassDto dto);

        /// <summary>按句柄取状态 DTO。</summary>
        bool TryGetStatus(ushort refId, out StatusDto dto);

        /// <summary>按句柄取技能 DTO。</summary>
        bool TryGetSkill(ushort refId, out SkillDto dto);

        /// <summary>按句柄取被动 DTO。</summary>
        bool TryGetPassive(uint refId, out PassiveDto dto);

        /// <summary>按句柄取掉落表 DTO。</summary>
        bool TryGetLootTable(uint refId, out LootTableDto dto);

        /// <summary>按 ID 字符串查状态句柄(加载期/校验期用;0 = 不存在)。</summary>
        ushort StatusIdOf(string id);

        /// <summary>按 ID 字符串查种族句柄(装配期用;0 = 不存在)。</summary>
        ushort RaceIdOf(string id);

        /// <summary>按 ID 字符串查职业句柄(装配期用;0 = 不存在)。</summary>
        ushort ClassIdOf(string id);

        /// <summary>按 ID 字符串查技能句柄(0 = 不存在)。</summary>
        ushort SkillIdOf(string id);

        /// <summary>按 ID 字符串查被动句柄(0 = 不存在)。</summary>
        uint PassiveIdOf(string id);

        /// <summary>按 ID 字符串查掉落表句柄(0 = 不存在;M0 补充,装配期用)。</summary>
        uint LootTableIdOf(string id);

        /// <summary>类型乘数表(03 §3.5 阶段 3):[damageType][defenderTag] 的 Fp32 乘数,按表行序连乘。</summary>
        Fp32 GetTypeMultiplier(byte damageType, ushort defenderTag);

        /// <summary>按 ID 查防御伤害标签句柄(0 = 不存在)。</summary>
        ushort DamageTagIdOf(string id);

        // ---- v0.3 扩展(ADR-0015/物品四分类/采集/作物/机器/任务/变异/经济)----

        /// <summary>按句柄取物品 DTO。</summary>
        bool TryGetItem(ushort refId, out ItemDto dto);

        /// <summary>按 ID 字符串查物品句柄(0 = 不存在)。</summary>
        ushort ItemIdOf(string id);

        /// <summary>按句柄取知识 DTO。</summary>
        bool TryGetKnowledge(ushort refId, out KnowledgeDto dto);

        /// <summary>按 ID 字符串查知识句柄(0 = 不存在)。</summary>
        ushort KnowledgeIdOf(string id);

        /// <summary>
        /// 取与指定方向相关的融合规则(任一方向 == dir),按(另一方向, ID)升序写入缓冲,返回条数。
        /// 只查不迭代:ContentDB 按方向建索引;KnowledgeGate.CheckFusion 消费(03 §3.11)。
        /// </summary>
        int FusionsWithDir(byte dir, Span<FusionRuleDto> outRules);

        /// <summary>按句柄取采集物 DTO。</summary>
        bool TryGetGatherable(ushort refId, out GatherableDto dto);

        /// <summary>按地形方块 ID 反查采集物句柄(0 = 该方块非采集物;GatheringCore/WorldCore 用)。</summary>
        ushort GatherableOfTerrain(ushort terrainId);

        /// <summary>按方块 ID 取硬度/工具要求(M5;未配置 = false,调用方回退默认)。</summary>
        bool TryGetBlock(ushort blockId, out BlockDto dto);

        /// <summary>按字符串 ID 查方块句柄(0 = 不存在)。</summary>
        ushort BlockIdOf(string id);

        /// <summary>按句柄取群系 DTO(M4)。</summary>
        bool TryGetBiome(ushort refId, out BiomeDto dto);

        /// <summary>按 ID 字符串查群系句柄(0 = 不存在)。</summary>
        ushort BiomeIdOf(string id);

        /// <summary>群系表长度(句柄 1..N 连续)。</summary>
        int BiomeCount { get; }

        /// <summary>按句柄取作物 DTO。</summary>
        bool TryGetCrop(ushort refId, out CropDto dto);

        /// <summary>种子物品句柄 → 作物句柄(M2 种子→作物映射;0 = 不可种植)。</summary>
        ushort CropOfSeed(ushort seedItemId);

        /// <summary>按句柄取基因表 DTO。</summary>
        bool TryGetGene(ushort refId, out GeneDto dto);

        /// <summary>按句柄取肥料 DTO(种田 v2)。</summary>
        bool TryGetFertilizer(ushort refId, out FertilizerDto dto);

        /// <summary>物品句柄 → 肥料句柄(0 = 不是肥料)。</summary>
        ushort FertilizerOfItem(ushort itemId);

        /// <summary>按句柄取机器 DTO。</summary>
        bool TryGetMachine(ushort refId, out MachineDto dto);

        /// <summary>24 节气行数(0 = 缺表)。</summary>
        int SolarTermCount { get; }

        /// <summary>按 0 起序号取节气。</summary>
        bool TryGetSolarTerm(byte index, out SolarTermDto dto);

        /// <summary>第几天所属节气(0..23)。</summary>
        byte TermOfDay(int dayOfYear);

        /// <summary>第几天所属季节分组(0..3)。</summary>
        byte SeasonOfDay(int dayOfYear);

        /// <summary>按种族句柄取家畜配置(M7;未配置 = false)。</summary>
        bool TryGetLivestock(ushort raceRef, out LivestockDto dto);

        /// <summary>按节气取行情需求倍率(M7;缺表 = false)。</summary>
        bool TryGetMarketTerm(byte term, out MarketTermDto dto);

        /// <summary>农业成本规则(M7;缺表 = 默认值)。</summary>
        FarmCostRulesDto FarmCosts { get; }

        /// <summary>报纸配置(M7;缺表 = false)。</summary>
        bool TryGetNewspaper(out NewspaperDto dto);

        /// <summary>按 NPC 角色取身份情报池(M7;缺表 = false)。</summary>
        bool TryGetNpcInfo(byte role, out NpcInfoDto dto);

        /// <summary>按句柄取任务 DTO。</summary>
        bool TryGetQuest(ushort refId, out QuestDto dto);
        /// <summary>按句柄取成就(M5;0 = 无效)。</summary>
        bool TryGetAchievement(ushort refId, out AchievementDto dto);
        /// <summary>成就句柄数组长度(1 起连续)。</summary>
        int AchievementCount { get; }

        /// <summary>按句柄取变异 DTO。</summary>
        bool TryGetMutation(ushort refId, out MutationDto dto);

        /// <summary>按 ID 字符串查变异句柄(0 = 不存在)。</summary>
        ushort MutationIdOf(string id);

        /// <summary>按句柄取对话树(M4)。</summary>
        bool TryGetDialogue(ushort refId, out DialogueDto dto);

        /// <summary>按 NPC 角色取对话树(0 = 无)。</summary>
        bool TryGetDialogueByRole(byte npcRole, out DialogueDto dto);

        /// <summary>按句柄取派系(M4;数据表可选)。</summary>
        bool TryGetFaction(ushort refId, out FactionDto dto);

        /// <summary>按 ID 字符串查派系句柄(0 = 不存在)。</summary>
        ushort FactionIdOf(string id);

        /// <summary>派系表长度(句柄 1..N 连续;0 = 无数据)。</summary>
        int FactionCount { get; }

        /// <summary>按句柄取城镇(M4 多城镇;数据表可选)。</summary>
        bool TryGetTown(ushort refId, out TownDto dto);

        /// <summary>按 ID 字符串查城镇句柄(0 = 不存在)。</summary>
        ushort TownIdOf(string id);

        /// <summary>城镇表长度(句柄 1..N 连续;0 = 无数据)。</summary>
        int TownCount { get; }

        /// <summary>按句柄取效用 AI 大脑(M4;数据表可选)。</summary>
        bool TryGetBrain(ushort refId, out BrainDto dto);

        /// <summary>按 ID 字符串查大脑句柄(0 = 不存在)。</summary>
        ushort BrainIdOf(string id);

        /// <summary>按 NPC 角色取大脑句柄(0 = 无绑定)。</summary>
        ushort BrainForRole(byte npcRole);

        /// <summary>按种族取大脑句柄(0 = 无绑定)。</summary>
        ushort BrainForRace(ushort raceRef);

        /// <summary>大脑表长度(句柄 1..N 连续;0 = 无数据)。</summary>
        int BrainCount { get; }

        /// <summary>按句柄取 NPC 作息(M4;数据表可选)。</summary>
        bool TryGetSchedule(ushort refId, out ScheduleDto dto);

        /// <summary>按 ID 字符串查作息句柄(0 = 不存在)。</summary>
        ushort ScheduleIdOf(string id);

        /// <summary>按 NPC 角色取作息句柄(0 = 无绑定)。</summary>
        ushort ScheduleForRole(byte npcRole);

        /// <summary>作息表长度(句柄 1..N 连续;0 = 无数据)。</summary>
        int ScheduleCount { get; }

        /// <summary>按句柄取物品部件(M4;数据表可选)。</summary>
        bool TryGetPart(ushort refId, out PartDto dto);

        /// <summary>按 ID 字符串查部件句柄(0 = 不存在)。</summary>
        ushort PartIdOf(string id);

        /// <summary>部件表长度(句柄 1..N 连续;0 = 无数据)。</summary>
        int PartCount { get; }

        /// <summary>世界生成全局参数(M4;数据表可选;无数据 = 代码默认)。</summary>
        bool TryGetWorldGen(out WorldGenDto dto);

        /// <summary>按物品句柄取物价曲线参数(缺省 = 恒 Base 价)。</summary>
        bool TryGetEconomyParams(ushort itemId, out EconomyParams p);

        /// <summary>按行为类型取道德值 delta(05 morality 行为表;0 = 未定义行为,MoralityCore 拒绝)。</summary>
        int MoralityDeltaOf(ushort actType);

        /// <summary>按技能句柄取方向标签(0xFF = 中立;EntityCore 方向进度聚合用)。</summary>
        byte DirectionOfSkill(ushort skillRef);

        /// <summary>按句柄取配方 DTO。</summary>
        bool TryGetRecipe(ushort refId, out RecipeDto dto);

        /// <summary>按 ID 字符串查配方句柄(0 = 不存在)。</summary>
        ushort RecipeIdOf(string id);

        /// <summary>按职业句柄取经验曲线(0x105 等级结算用;类表 exp_curve 引用,构建期预计算)。</summary>
        bool TryGetExpCurve(ushort classRef, out long[] expTable, out int maxLevel);

        /// <summary>按句柄取难度 DTO。</summary>
        bool TryGetDifficulty(ushort refId, out DifficultyDto dto);

        /// <summary>按句柄取装饰物定义(N-012a;纯表现,不进碰撞)。</summary>
        bool TryGetDecor(ushort refId, out DecorDto dto);

        /// <summary>按 ID 字符串查装饰物句柄(0 = 不存在)。</summary>
        ushort DecorIdOf(string id);

        /// <summary>装饰物表长度(句柄 1..N 连续;0 = 无数据)。</summary>
        int DecorCount { get; }

        /// <summary>按 ID 字符串查难度句柄(0 = 不存在)。</summary>
        ushort DifficultyIdOf(string id);

        /// <summary>默认难度句柄(0 = 未配置)。</summary>
        ushort DefaultDifficultyId { get; }

        /// <summary>战斗与技能全局调参表(缺表 = <see cref="CombatRulesDto.Default"/>)。</summary>
        CombatRulesDto CombatRules { get; }

        /// <summary>进度规则(缺表 = <see cref="ProgressionRulesDto.Default"/>)。</summary>
        ProgressionRulesDto Progression { get; }

        /// <summary>自动化规则(缺表 = <see cref="AutomationRulesDto.Default"/>)。</summary>
        AutomationRulesDto Automation { get; }
    }

}
