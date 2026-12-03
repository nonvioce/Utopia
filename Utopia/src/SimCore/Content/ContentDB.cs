using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using SimCore.Components;
using SimCore.Infra;
using SimCore.Mech;

namespace SimCore.Content
{
    /// <summary>
    /// ContentDB:内容数据表加载、句柄分配、索引构建与校验(02 §2.6 / 05 §5.3)。
    ///
    /// <para><b>句柄化</b>(04 §4.0):内容 ID 在加载期驻留为句柄(ushort,0 = 无效,1 起 = 数组下标+1),
    /// 分配序 = ID 字符串序数升序(文件枚举序无关,跨平台一致);运行期不比较字符串。</para>
    ///
    /// <para><b>校验失败 = 启动报错退出</b>(01 §1.11):<see cref="Load"/> 返回全部错误,
    /// 组合根检测到错误即拒绝启动,绝不带错运行;CI 无头校验器走同一代码路径(05 §5.3)。</para>
    ///
    /// <para><b>数值解析</b>:数值字段允许字符串小数("0.5"),统一经 decimal 精确解析为
    /// Fp32(02 §2.1),十进制路径无二进制误差。</para>
    /// </summary>
    public sealed partial class ContentDB : IContent, IClockConfig
    {
        // ==================== 存储(1-based 句柄数组,0 = 无效) ====================

        private RaceDto[] _races = Array.Empty<RaceDto>();
        private ClassDto[] _classes = Array.Empty<ClassDto>();
        private StatusDto[] _statuses = Array.Empty<StatusDto>();
        private SkillDto[] _skills = Array.Empty<SkillDto>();
        /// <summary>被动视图来源种类(统一技能表;旧 UI 兼容)。</summary>
        private readonly Dictionary<uint, PassiveSourceKind> _passiveSourceKinds = new Dictionary<uint, PassiveSourceKind>();
        private LootTableDto[] _lootTables = Array.Empty<LootTableDto>();
        private ItemDto[] _items = Array.Empty<ItemDto>();
        private KnowledgeDto[] _knowledge = Array.Empty<KnowledgeDto>();
        private FusionRuleDto[] _fusions = Array.Empty<FusionRuleDto>();
        private GatherableDto[] _gatherables = Array.Empty<GatherableDto>();
        /// <summary>方块硬度表(M5;按方块 ID 索引,0 = 未配置)。</summary>
        private BlockDto[] _blocks = Array.Empty<BlockDto>();
        /// <summary>方块 ID 名 → 方块 ID(M5:任务/成就 build 目标解析)。</summary>
        private readonly Dictionary<string, ushort> _blockIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
        private BiomeDto[] _biomes = Array.Empty<BiomeDto>();
        private DialogueDto[] _dialogues = Array.Empty<DialogueDto>();
        private readonly Dictionary<byte, ushort> _dialogueByRole = new Dictionary<byte, ushort>();
        /// <summary>派系表(M4;可选数据,缺省 = 空)。</summary>
        private FactionDto[] _factions = Array.Empty<FactionDto>();
        private readonly Dictionary<string, ushort> _factionIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
        /// <summary>城镇表(M4;可选数据,缺省 = 单城镇旧行为)。</summary>
        private TownDto[] _towns = Array.Empty<TownDto>();
        private readonly Dictionary<string, ushort> _townIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
        /// <summary>效用 AI 大脑表(M4;可选数据)。</summary>
        private BrainDto[] _brains = Array.Empty<BrainDto>();
        private readonly Dictionary<string, ushort> _brainIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
        private readonly Dictionary<byte, ushort> _brainByRole = new Dictionary<byte, ushort>();
        private readonly Dictionary<ushort, ushort> _brainByRace = new Dictionary<ushort, ushort>();
        /// <summary>NPC 作息表(M4;可选数据)。</summary>
        private ScheduleDto[] _schedules = Array.Empty<ScheduleDto>();
        private readonly Dictionary<string, ushort> _scheduleIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
        private readonly Dictionary<byte, ushort> _scheduleByRole = new Dictionary<byte, ushort>();
        /// <summary>物品部件表(M4;可选数据)。</summary>
        private PartDto[] _parts = Array.Empty<PartDto>();
        private readonly Dictionary<string, ushort> _partIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
        /// <summary>世界生成全局参数(M4;可选数据)。</summary>
        private WorldGenDto? _worldGen;
        private CropDto[] _crops = Array.Empty<CropDto>();
        private GeneDto[] _genes = Array.Empty<GeneDto>();
        private FertilizerDto[] _fertilizers = Array.Empty<FertilizerDto>();
        private readonly Dictionary<ushort, ushort> _fertilizerByItem = new Dictionary<ushort, ushort>();
        private MachineDto[] _machines = Array.Empty<MachineDto>();
        private QuestDto[] _quests = Array.Empty<QuestDto>();
        private AchievementDto[] _achievements = Array.Empty<AchievementDto>();
        private MutationDto[] _mutations = Array.Empty<MutationDto>();
        private RecipeDto[] _recipes = Array.Empty<RecipeDto>();
        private readonly Dictionary<string, uint> _passiveIdByName = new Dictionary<string, uint>(StringComparer.Ordinal);
        private readonly Dictionary<string, ushort> _statusIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
        private readonly Dictionary<string, ushort> _skillIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
        private readonly Dictionary<string, ushort> _raceIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
        private readonly Dictionary<string, ushort> _classIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
        private readonly Dictionary<string, ushort> _itemIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
        private readonly Dictionary<string, uint> _lootIdByName = new Dictionary<string, uint>(StringComparer.Ordinal);
        private readonly Dictionary<string, ushort> _knowledgeIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
        private readonly Dictionary<string, ushort> _gatherableIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
        private readonly Dictionary<string, ushort> _cropIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
        private readonly Dictionary<string, ushort> _biomeIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
        private readonly Dictionary<string, ushort> _damageTagIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
        /// <summary>类型乘数规则(按 ID 序;同 type+tag 多行相乘)。</summary>
        private readonly List<(byte Type, ushort Tag, Fp32 Mult)> _damageRules = new List<(byte, ushort, Fp32)>();
        private readonly Dictionary<string, ushort> _geneIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
        private readonly Dictionary<string, ushort> _machineIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
        private readonly Dictionary<string, ushort> _questIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
        private readonly Dictionary<string, ushort> _mutationIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
        private readonly Dictionary<string, ushort> _recipeIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);

        /// <summary>融合规则索引:dir → 该方向参与的规则行号列表(按(另一方向, ID)升序;KnowledgeGate.CheckFusion 只查不迭代)。</summary>
        private readonly List<int>[] _fusionIndex = new List<int>[(int)Direction.Count];

        /// <summary>地形方块 ID → 采集物句柄(WorldCore/GatheringCore 反查;只查不迭代)。</summary>
        private readonly Dictionary<ushort, ushort> _terrainToGatherable = new Dictionary<ushort, ushort>();

        /// <summary>种子物品句柄 → 作物句柄(M2 种子→作物映射)。</summary>
        private readonly Dictionary<ushort, ushort> _cropBySeed = new Dictionary<ushort, ushort>();

        /// <summary>物品 → 物价参数(economy 表;缺省走 ItemDto.PriceBase 恒价)。</summary>
        private readonly Dictionary<ushort, EconomyParams> _economyByItem = new Dictionary<ushort, EconomyParams>();

        /// <summary>道德行为表:actType → delta(morality.json 表)。</summary>
        private readonly Dictionary<ushort, int> _moralityActs = new Dictionary<ushort, int>();

        /// <summary>职业 → (预计算累计经验表, 等级上限)(curves 表 exp_curve 引用)。</summary>
        private readonly Dictionary<ushort, (long[] Table, int MaxLevel)> _expCurves = new Dictionary<ushort, (long[], int)>();

        /// <summary>战斗与技能全局调参表(data/rules/combat.json;缺表 = 默认值)。</summary>
        private CombatRulesDto _combatRules = CombatRulesDto.Default;
        /// <summary>进度规则(data/rules/progression.json;缺表 = 默认值)。</summary>
        private ProgressionRulesDto _progressionRules = ProgressionRulesDto.Default;
        /// <summary>自动化规则(data/rules/automation.json;缺表 = 默认值)。</summary>
        private AutomationRulesDto _automationRules = AutomationRulesDto.Default;

        /// <summary>难度表(data/difficulties/*.json;1 起连续)。</summary>
        private DifficultyDto[] _difficulties = Array.Empty<DifficultyDto>();

        /// <summary>难度 ID → 句柄。</summary>
        private readonly Dictionary<string, ushort> _difficultyIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);

        /// <summary>难度表长度(句柄 1..N 连续;0 = 无数据)。</summary>
        public int DifficultyCount => _difficulties.Length;

        /// <summary>默认难度句柄(0 = 未配置)。</summary>
        public ushort DefaultDifficultyId { get; private set; }

        /// <summary>默认难度 DTO(找不到 = default)。</summary>
        public DifficultyDto DefaultDifficulty =>
            TryGetDifficulty(DefaultDifficultyId, out DifficultyDto dto) ? dto : default;

        /// <summary>校验错误(空 = 通过;非空 = 拒绝启动)。</summary>
        public IReadOnlyList<string> Errors { get; }

        /// <summary>1 游戏日 tick 数(constants.json 覆盖默认,02 §2.3)。</summary>
        public int TicksPerDay { get; }

        /// <summary>每季节游戏日数。</summary>
        public int SeasonLenDays { get; }

        /// <summary>加载半径(区块,M0 用)。</summary>
        public int LoadRadiusChunks { get; } = 6;

        private ContentDB(IReadOnlyList<string> errors, int ticksPerDay, int seasonLenDays, int loadRadiusChunks)
        {
            Errors = errors;
            TicksPerDay = ticksPerDay;
            SeasonLenDays = seasonLenDays;
            LoadRadiusChunks = loadRadiusChunks;
            for (int i = 0; i < _fusionIndex.Length; i++)
                _fusionIndex[i] = new List<int>();
        }

        // ==================== 加载 ====================

        /// <summary>
        /// 加载 data/ 全部数据表并校验:语法 → 句柄分配 → 引用解析 → 规则校验,错误全量累积。
        /// 调用方检查 <see cref="Errors"/> 决定启动/退出(01 §1.11)。
        /// </summary>
        public static ContentDB Load(string dataDir)
        {
            var errors = new List<string>();

            // ---- 1. 扫描文件(按表目录分组,路径序数排序 → 句柄分配确定性) ----
            if (!CollectTableFiles(dataDir, errors, out Dictionary<string, List<string>> files))
                return new ContentDB(errors, SimClock.TicksPerDay, SimClock.SeasonLenDays, 6);

            // ---- 2. 逐表解析(原始字符串引用) ----
            LoadState parsed = ParseAllTables(files, errors);

            // ---- 3. 句柄分配 + ID 唯一性 + 前缀校验 ----
            AssignAllHandles(parsed, errors);
            var db = new ContentDB(errors, SimClock.TicksPerDay, SimClock.SeasonLenDays, 6);
            db.SetIdMaps(parsed.RaceIdByName, parsed.ClassIdByName, parsed.StatusIdByName,
                parsed.SkillIdByName, parsed.ItemIdByName, parsed.KnowledgeIdByName,
                parsed.GatherableIdByName, parsed.BiomeIdByName, parsed.DamageTagIdByName,
                parsed.CropIdByName, parsed.GeneIdByName, parsed.MachineIdByName,
                parsed.QuestIdByName, parsed.MutationIdByName, parsed.RecipeIdByName,
                parsed.DifficultyIdByName);

            // ---- 4. 构建(句柄化 DTO + ID/索引表) ----
            BuildContent(db, parsed, files, errors);

            // ---- 5. 跨表校验(Validator) ----
            Validator.CheckAll(db, errors);

            return db;
        }

        // ==================== IContent 实现 ====================

        public bool TryGetRace(ushort refId, out RaceDto dto) => TryGet(_races, refId, out dto);
        public bool TryGetClass(ushort refId, out ClassDto dto) => TryGet(_classes, refId, out dto);
        public bool TryGetStatus(ushort refId, out StatusDto dto) => TryGet(_statuses, refId, out dto);
        public bool TryGetSkill(ushort refId, out SkillDto dto) => TryGet(_skills, refId, out dto);

        /// <summary>被动视图:统一技能表中 kind != active 的条目(旧调用点兼容)。</summary>
        public bool TryGetPassive(uint refId, out PassiveDto dto)
        {
            dto = default;
            if (refId == 0 || refId > ushort.MaxValue) return false;
            if (!TryGet(_skills, refId, out SkillDto skill) || skill.Kind == SkillKind.Active) return false;
            dto = ToPassiveView(in skill);
            return true;
        }

        /// <summary>统一技能表条目数(含被动;按句柄 1..N 探测,确定性)。</summary>
        public int SkillCount
        {
            get
            {
                int n = 0;
                for (ushort h = 1; TryGet(_skills, h, out _); h++) n++;
                return n;
            }
        }
        public bool TryGetLootTable(uint refId, out LootTableDto dto) => TryGet(_lootTables, refId, out dto);

        /// <summary>按句柄取难度 DTO。</summary>
        public bool TryGetDifficulty(ushort refId, out DifficultyDto dto) => TryGet(_difficulties, refId, out dto);

        public ushort StatusIdOf(string id) => _statusIdByName.TryGetValue(id, out ushort h) ? h : (ushort)0;
        public ushort RaceIdOf(string id) => _raceIdByName.TryGetValue(id, out ushort h) ? h : (ushort)0;
        public ushort ClassIdOf(string id) => _classIdByName.TryGetValue(id, out ushort h) ? h : (ushort)0;
        public ushort SkillIdOf(string id) => _skillIdByName.TryGetValue(id, out ushort h) ? h : (ushort)0;
        public uint PassiveIdOf(string id) => _passiveIdByName.TryGetValue(id, out uint h) ? h : 0;
        public uint LootTableIdOf(string id) => _lootIdByName.TryGetValue(id, out uint h) ? h : 0;

        /// <summary>按 ID 字符串查难度句柄(0 = 不存在)。</summary>
        public ushort DifficultyIdOf(string id) => _difficultyIdByName.TryGetValue(id, out ushort h) ? h : (ushort)0;

        /// <summary>类型乘数表(03 §3.5 阶段 3):同 (type, tag) 的规则按 ID 序连乘;无规则 = 1。</summary>
        public Fp32 GetTypeMultiplier(byte damageType, ushort defenderTag)
        {
            Fp32 result = Fp32.One;
            for (int i = 0; i < _damageRules.Count; i++)
            {
                (byte type, ushort tag, Fp32 mult) = _damageRules[i];
                if (type == damageType && tag == defenderTag)
                    result = result * mult;
            }
            return result;
        }

        /// <summary>按 ID 查防御标签句柄(0 = 不存在)。</summary>
        public ushort DamageTagIdOf(string id) => _damageTagIdByName.TryGetValue(id, out ushort h) ? h : (ushort)0;

        // ==================== IContent v0.3 扩展实现 ====================

        public bool TryGetItem(ushort refId, out ItemDto dto) => TryGet(_items, refId, out dto);
        public bool TryGetKnowledge(ushort refId, out KnowledgeDto dto) => TryGet(_knowledge, refId, out dto);
        public bool TryGetGatherable(ushort refId, out GatherableDto dto) => TryGet(_gatherables, refId, out dto);
        public ushort BlockIdOf(string id) => _blockIdByName.TryGetValue(id, out ushort h) ? h : (ushort)0;

        public bool TryGetBlock(ushort blockId, out BlockDto dto)
        {
            if (blockId < _blocks.Length && _blocks[blockId].BlockId != 0)
            {
                dto = _blocks[blockId];
                return true;
            }
            dto = default;
            return false;
        }
        public bool TryGetBiome(ushort refId, out BiomeDto dto) => TryGet(_biomes, refId, out dto);
        public bool TryGetDialogue(ushort refId, out DialogueDto dto) => TryGet(_dialogues, refId, out dto);

        public bool TryGetDialogueByRole(byte npcRole, out DialogueDto dto)
        {
            if (_dialogueByRole.TryGetValue(npcRole, out ushort id))
                return TryGetDialogue(id, out dto);
            dto = default;
            return false;
        }

        public bool TryGetFaction(ushort refId, out FactionDto dto) => TryGet(_factions, refId, out dto);
        public ushort FactionIdOf(string id) => _factionIdByName.TryGetValue(id, out ushort h) ? h : (ushort)0;
        public int FactionCount => _factions.Length;

        public bool TryGetTown(ushort refId, out TownDto dto) => TryGet(_towns, refId, out dto);
        public ushort TownIdOf(string id) => _townIdByName.TryGetValue(id, out ushort h) ? h : (ushort)0;
        public int TownCount => _towns.Length;

        public bool TryGetBrain(ushort refId, out BrainDto dto) => TryGet(_brains, refId, out dto);
        public ushort BrainIdOf(string id) => _brainIdByName.TryGetValue(id, out ushort h) ? h : (ushort)0;
        public ushort BrainForRole(byte npcRole) => _brainByRole.TryGetValue(npcRole, out ushort h) ? h : (ushort)0;
        public ushort BrainForRace(ushort raceRef) => _brainByRace.TryGetValue(raceRef, out ushort h) ? h : (ushort)0;
        public int BrainCount => _brains.Length;

        public bool TryGetSchedule(ushort refId, out ScheduleDto dto) => TryGet(_schedules, refId, out dto);
        public ushort ScheduleIdOf(string id) => _scheduleIdByName.TryGetValue(id, out ushort h) ? h : (ushort)0;
        public ushort ScheduleForRole(byte npcRole) => _scheduleByRole.TryGetValue(npcRole, out ushort h) ? h : (ushort)0;
        public int ScheduleCount => _schedules.Length;

        public bool TryGetPart(ushort refId, out PartDto dto) => TryGet(_parts, refId, out dto);
        public ushort PartIdOf(string id) => _partIdByName.TryGetValue(id, out ushort h) ? h : (ushort)0;
        public int PartCount => _parts.Length;

        public bool TryGetWorldGen(out WorldGenDto dto)
        {
            if (_worldGen.HasValue) { dto = _worldGen.Value; return true; }
            dto = default;
            return false;
        }

        public bool TryGetCrop(ushort refId, out CropDto dto) => TryGet(_crops, refId, out dto);

        public ushort CropOfSeed(ushort seedItemId) =>
            _cropBySeed.TryGetValue(seedItemId, out ushort cropId) ? cropId : (ushort)0;

        public bool TryGetGene(ushort refId, out GeneDto dto) => TryGet(_genes, refId, out dto);
        public bool TryGetFertilizer(ushort refId, out FertilizerDto dto) => TryGet(_fertilizers, refId, out dto);
        public ushort FertilizerOfItem(ushort itemId) =>
            _fertilizerByItem.TryGetValue(itemId, out ushort id) ? id : (ushort)0;
        public bool TryGetMachine(ushort refId, out MachineDto dto) => TryGet(_machines, refId, out dto);
        public bool TryGetQuest(ushort refId, out QuestDto dto) => TryGet(_quests, refId, out dto);
        public bool TryGetAchievement(ushort refId, out AchievementDto dto) => TryGet(_achievements, refId, out dto);
        public int AchievementCount => _achievements.Length;
        public bool TryGetMutation(ushort refId, out MutationDto dto) => TryGet(_mutations, refId, out dto);
        public ushort MutationIdOf(string id) => _mutationIdByName.TryGetValue(id, out ushort h) ? h : (ushort)0;
        public bool TryGetRecipe(ushort refId, out RecipeDto dto) => TryGet(_recipes, refId, out dto);

        public ushort ItemIdOf(string id) => _itemIdByName.TryGetValue(id, out ushort h) ? h : (ushort)0;

        /// <summary>物品句柄 → 字符串 ID(表现层图标查表用;找不到 = 空)。</summary>
        public string ItemStringId(ushort id)
        {
            foreach (KeyValuePair<string, ushort> kv in _itemIdByName)
            {
                if (kv.Value == id) return kv.Key;
            }
            return string.Empty;
        }
        public ushort MachineIdOf(string id) => _machineIdByName.TryGetValue(id, out ushort h) ? h : (ushort)0;
        public ushort KnowledgeIdOf(string id) => _knowledgeIdByName.TryGetValue(id, out ushort h) ? h : (ushort)0;
        public ushort GatherableIdOf(string id) => _gatherableIdByName.TryGetValue(id, out ushort h) ? h : (ushort)0;
        public ushort BiomeIdOf(string id) => _biomeIdByName.TryGetValue(id, out ushort h) ? h : (ushort)0;

        /// <summary>群系表长度(句柄 1..N 连续)。</summary>
        public int BiomeCount => _biomes.Length;
        public ushort RecipeIdOf(string id) => _recipeIdByName.TryGetValue(id, out ushort h) ? h : (ushort)0;

        public ushort GatherableOfTerrain(ushort terrainId) =>
            _terrainToGatherable.TryGetValue(terrainId, out ushort h) ? h : (ushort)0;

        public bool TryGetEconomyParams(ushort itemId, out EconomyParams p)
        {
            if (_economyByItem.TryGetValue(itemId, out p)) return true;
            if (TryGetItem(itemId, out ItemDto item))
            {
                p = new EconomyParams(item.PriceBase, Fp32.Zero, Fp32.One, Fp32.One);
                return true;
            }
            p = default;
            return false;
        }

        public int MoralityDeltaOf(ushort actType) =>
            _moralityActs.TryGetValue(actType, out int delta) ? delta : 0;

        public byte DirectionOfSkill(ushort skillRef) =>
            TryGetSkill(skillRef, out SkillDto dto) ? dto.Direction : (byte)0xFF;

        public bool TryGetExpCurve(ushort classRef, out long[] expTable, out int maxLevel)
        {
            if (_expCurves.TryGetValue(classRef, out (long[] Table, int MaxLevel) curve))
            {
                expTable = curve.Table;
                maxLevel = curve.MaxLevel;
                return true;
            }
            expTable = Array.Empty<long>();
            maxLevel = 1;
            return false;
        }

        /// <summary>
        /// 取与指定方向相关的融合规则(任一方向 == dir),按(另一方向, ID)升序写入缓冲,返回条数。
        /// 索引在构建期建立:dir_a 索引与 dir_b 索引各自按(另一方向, ID)升序,查询时合并两列表
        /// (两列表元素不相交——规则已规范化 DirA ≤ DirB)。
        /// </summary>
        public int FusionsWithDir(byte dir, Span<FusionRuleDto> outRules)
        {
            if (dir >= (int)Direction.Count) return 0;
            int written = 0;
            foreach (int row in _fusionIndex[dir])
            {
                if (written >= outRules.Length) break;
                outRules[written++] = _fusions[row];
            }
            return written;
        }

        // ==================== 解析辅助 ====================

        /// <summary>装载句柄映射(Load 阶段 4:静态上下文 → 实例)。</summary>
        private void SetIdMaps(Dictionary<string, ushort> raceIdByName, Dictionary<string, ushort> classIdByName,
            Dictionary<string, ushort> statusIdByName, Dictionary<string, ushort> skillIdByName,
            Dictionary<string, ushort> itemIdByName, Dictionary<string, ushort> knowledgeIdByName,
            Dictionary<string, ushort> gatherableIdByName, Dictionary<string, ushort> biomeIdByName,
            Dictionary<string, ushort> damageTagIdByName, Dictionary<string, ushort> cropIdByName,
            Dictionary<string, ushort> geneIdByName, Dictionary<string, ushort> machineIdByName,
            Dictionary<string, ushort> questIdByName, Dictionary<string, ushort> mutationIdByName,
            Dictionary<string, ushort> recipeIdByName, Dictionary<string, ushort> difficultyIdByName)
        {
            foreach (KeyValuePair<string, ushort> kv in raceIdByName) _raceIdByName.Add(kv.Key, kv.Value);
            foreach (KeyValuePair<string, ushort> kv in classIdByName) _classIdByName.Add(kv.Key, kv.Value);
            foreach (KeyValuePair<string, ushort> kv in statusIdByName) _statusIdByName.Add(kv.Key, kv.Value);
            foreach (KeyValuePair<string, ushort> kv in skillIdByName) _skillIdByName.Add(kv.Key, kv.Value);
            foreach (KeyValuePair<string, ushort> kv in itemIdByName) _itemIdByName.Add(kv.Key, kv.Value);
            foreach (KeyValuePair<string, ushort> kv in knowledgeIdByName) _knowledgeIdByName.Add(kv.Key, kv.Value);
            foreach (KeyValuePair<string, ushort> kv in gatherableIdByName) _gatherableIdByName.Add(kv.Key, kv.Value);
            foreach (KeyValuePair<string, ushort> kv in biomeIdByName) _biomeIdByName.Add(kv.Key, kv.Value);
            foreach (KeyValuePair<string, ushort> kv in damageTagIdByName) _damageTagIdByName.Add(kv.Key, kv.Value);
            foreach (KeyValuePair<string, ushort> kv in cropIdByName) _cropIdByName.Add(kv.Key, kv.Value);
            foreach (KeyValuePair<string, ushort> kv in geneIdByName) _geneIdByName.Add(kv.Key, kv.Value);
            foreach (KeyValuePair<string, ushort> kv in machineIdByName) _machineIdByName.Add(kv.Key, kv.Value);
            foreach (KeyValuePair<string, ushort> kv in questIdByName) _questIdByName.Add(kv.Key, kv.Value);
            foreach (KeyValuePair<string, ushort> kv in mutationIdByName) _mutationIdByName.Add(kv.Key, kv.Value);
            foreach (KeyValuePair<string, ushort> kv in recipeIdByName) _recipeIdByName.Add(kv.Key, kv.Value);
            foreach (KeyValuePair<string, ushort> kv in difficultyIdByName) _difficultyIdByName.Add(kv.Key, kv.Value);
        }

        private static readonly string[] TableDirs =
        {
            "races", "classes", "statuses", "skills", "passives", "loot_tables", "items", "curves",
            "calendar", "livestock", "market", "costs", "newspaper", "npc_info", "knowledge", "gatherables", "biomes", "crops", "genes", "fertilizers", "machines", "quests", "mutations",
            "recipes", "economy", "morality", "damage_tags", "damage_rules", "dialogues", "factions", "towns",
            "brains", "schedules", "parts", "worldgen", "blocks", "achievements", "rules", "difficulties", "decor",
        };

        /// <summary>从 knowledge 目录里摘出 fusions.json(数组根,单独解析)。</summary>
        private static List<string> SplitFusionFiles(Dictionary<string, List<string>> files)
        {
            var fusionFiles = new List<string>();
            for (int i = files["knowledge"].Count - 1; i >= 0; i--)
            {
                if (Path.GetFileName(files["knowledge"][i]) == "fusions.json")
                {
                    fusionFiles.Add(files["knowledge"][i]);
                    files["knowledge"].RemoveAt(i);
                }
            }
            return fusionFiles;
        }

        private static void CollectJson(string root, string dir, Dictionary<string, List<string>> files)
        {
            foreach (string sub in Directory.GetDirectories(dir))
            {
                string name = Path.GetFileName(sub);
                if (files.ContainsKey(name)) CollectJson(root, sub, files);
            }
            foreach (string file in Directory.GetFiles(dir, "*.json"))
            {
                string rel = Path.GetRelativePath(root, file);
                string table = Path.GetFileName(Path.GetDirectoryName(rel) ?? string.Empty);
                if (table.Length == 0) continue; // 顶层单文件表(constants.json 等,M0 未解析)
                if (files.TryGetValue(table, out List<string>? list)) list.Add(file);
            }
            // 排序:确定性句柄分配(文件系统枚举序无关)
            foreach (KeyValuePair<string, List<string>> kv in files)
                kv.Value.Sort(StringComparer.Ordinal);
        }

        private static Dictionary<string, T> ParseTable<T>(Dictionary<string, List<string>> files, string table,
            Func<JsonElement, string, List<string>, T?> parser, List<string> errors)
            where T : RawRow
        {
            var result = new Dictionary<string, T>(StringComparer.Ordinal);
            foreach (string file in files[table])
            {
                try
                {
                    using JsonDocument doc = JsonDocument.Parse(File.ReadAllBytes(file));
                    T? parsed = parser(doc.RootElement, file, errors);
                    if (parsed != null)
                    {
                        // 可选显式句柄(旧内容冻结句柄 → 新增内容不改变旧存档里的句柄)。
                        parsed.Handle = OptInt(doc.RootElement, "handle", 0);
                        if (result.ContainsKey(parsed.Id))
                            errors.Add($"ID 重复:{parsed.Id}({file})");
                        else
                            result.Add(parsed.Id, parsed);
                    }
                }
                catch (JsonException ex)
                {
                    errors.Add($"JSON 语法错误:{file}:{ex.Message}");
                }
            }
            return result;
        }

        /// <summary>
        /// 句柄分配(04 §4.0):带显式 handle 的行固定句柄(旧内容冻结,旧存档继续有效);
        /// 其余行按 ID 字典序占用剩余的空闲句柄(1..N 连续,不产生空洞)。
        /// 所有行都显式时即"数据文件声明的稳定句柄表"。
        /// </summary>
        private static void AssignHandles<T>(Dictionary<string, T> raw, Func<T, string> idOf,
            string prefix, List<string> errors, Dictionary<string, ushort> nameMap) where T : RawRow
        {
            List<T> sorted = new List<T>(raw.Values);
            sorted.Sort((a, b) => string.CompareOrdinal(idOf(a), idOf(b)));
            var used = new HashSet<ushort>();
            var implicitRows = new List<T>();
            for (int i = 0; i < sorted.Count; i++)
            {
                T row = sorted[i];
                string id = idOf(row);
                if (!id.StartsWith(prefix, StringComparison.Ordinal))
                    errors.Add($"ID 前缀非法:{id}(应为 {prefix}*)");
                if (nameMap.ContainsKey(id)) errors.Add($"ID 重复:{id}");
                if (row.Handle != 0)
                {
                    if (row.Handle < 1 || row.Handle > ushort.MaxValue)
                    {
                        errors.Add($"{id}:handle 越界 {row.Handle}(应为 1..{ushort.MaxValue})");
                        implicitRows.Add(row);
                        continue;
                    }
                    ushort h = (ushort)row.Handle;
                    if (!used.Add(h)) errors.Add($"{id}:handle {h} 重复");
                    if (!nameMap.ContainsKey(id)) nameMap.Add(id, h);
                }
                else
                {
                    implicitRows.Add(row);
                }
            }
            ushort next = 1;
            for (int i = 0; i < implicitRows.Count; i++)
            {
                string id = idOf(implicitRows[i]);
                while (used.Contains(next)) next++;
                if (!nameMap.ContainsKey(id)) nameMap.Add(id, next);
                used.Add(next);
                next++;
            }
        }

        /// <summary>uint 句柄分配(掉落表;规则同 <see cref="AssignHandles{T}"/>)。</summary>
        private static void AssignUintHandles(Dictionary<string, RawLootTable> raw,
            List<string> errors, Dictionary<string, uint> nameMap)
        {
            List<RawLootTable> sorted = new List<RawLootTable>(raw.Values);
            sorted.Sort(static (a, b) => string.CompareOrdinal(a.Id, b.Id));
            var used = new HashSet<uint>();
            var implicitRows = new List<RawLootTable>();
            for (int i = 0; i < sorted.Count; i++)
            {
                RawLootTable row = sorted[i];
                string id = row.Id;
                if (!id.StartsWith("loot:", StringComparison.Ordinal))
                    errors.Add($"掉落表 ID 前缀非法:{id}(应为 loot:*)");
                if (nameMap.ContainsKey(id)) errors.Add($"掉落表 ID 重复:{id}");
                if (row.Handle != 0)
                {
                    if (row.Handle < 1)
                    {
                        errors.Add($"{id}:handle 越界 {row.Handle}");
                        implicitRows.Add(row);
                        continue;
                    }
                    uint h = (uint)row.Handle;
                    if (!used.Add(h)) errors.Add($"{id}:handle {h} 重复");
                    if (!nameMap.ContainsKey(id)) nameMap.Add(id, h);
                }
                else
                {
                    implicitRows.Add(row);
                }
            }
            uint next = 1;
            for (int i = 0; i < implicitRows.Count; i++)
            {
                string id = implicitRows[i].Id;
                while (used.Contains(next)) next++;
                if (!nameMap.ContainsKey(id)) nameMap.Add(id, next);
                used.Add(next);
                next++;
            }
        }

        /// <summary>
        /// 按句柄落位(句柄 = 下标 + 1)。句柄可显式指定,因此数组顺序不再依赖 ID 字典序;
        /// 空洞位置保持 default(Id = 0,<see cref="TryGet{T}"/> 拒绝)。
        /// </summary>
        private static T[] ToHandleArray<T>(List<T> list, Func<T, int> handleOf) where T : struct
        {
            int max = 0;
            for (int i = 0; i < list.Count; i++) max = Math.Max(max, handleOf(list[i]));
            T[] array = new T[max];
            for (int i = 0; i < list.Count; i++) array[handleOf(list[i]) - 1] = list[i];
            return array;
        }

        private static bool TryGet<T>(T[] array, uint refId, out T dto) where T : struct
        {
            if (refId == 0 || refId > (uint)array.Length)
            {
                dto = default!;
                return false;
            }
            dto = array[refId - 1];
            return !EqualityComparer<T>.Default.Equals(dto, default);
        }

    }

}
