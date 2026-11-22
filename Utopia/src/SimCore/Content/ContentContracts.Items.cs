using System;
using SimCore.Infra;

namespace SimCore.Content
{
    /// <summary>物品主类(05 items.main_category,互斥:每物品唯一)。</summary>
    public enum ItemCategory : byte
    {
        /// <summary>装备。</summary>
        Equipment = 0,
        /// <summary>工具。</summary>
        Tool = 1,
        /// <summary>消耗品。</summary>
        Consumable = 2,
        /// <summary>可放置物品(MC 式方块)。</summary>
        Placeable = 3,
    }

    /// <summary>物品用途标签位(05 items.tags,可叠加:表达多用途;可交互方块由 Interactable 位决定)。</summary>
    [Flags]
    public enum ItemTags : ushort
    {
        /// <summary>无标签。</summary>
        None = 0,
        /// <summary>可食用(ConsumeRequest food 来源)。</summary>
        Edible = 1 << 0,
        /// <summary>可饮用(ConsumeRequest drink 来源)。</summary>
        Drinkable = 1 << 1,
        /// <summary>可投掷。</summary>
        Throwable = 1 << 2,
        /// <summary>可作燃料。</summary>
        Fuel = 1 << 3,
        /// <summary>可交互(可放置方块是否"可使用"由此位决定,v0.3 不再二分)。</summary>
        Interactable = 1 << 4,
        /// <summary>抓捕道具(BreedCore 驯服尝试消耗)。</summary>
        Capture = 1 << 5,
        /// <summary>货币(金币)。</summary>
        Currency = 1 << 6,
        /// <summary>药物(ConsumeRequest medicine 来源)。</summary>
        Medicine = 1 << 7,
        /// <summary>种子(PlantRequest 来源)。</summary>
        Seed = 1 << 8,
        /// <summary>肥料(0x144 FertilizeRequest 来源;M4)。</summary>
        Fertilizer = 1 << 9,
        /// <summary>农药(0x145 PesticideRequest 来源;M4)。</summary>
        Pesticide = 1 << 10,
        /// <summary>浇水工具(0x141 手动浇水需携带;M4)。</summary>
        WateringCan = 1 << 11,
        /// <summary>变异物(0x130 食用后按权重随机授予一条变异;B5-a)。</summary>
        Mutagen = 1 << 12,
    }

    /// <summary>物品交互类型(05 items.interact_kind,表现层按此注册交互逻辑;需 Interactable 标签)。</summary>
    public enum ItemInteractKind : byte
    {
        /// <summary>无交互。</summary>
        None = 0,
        /// <summary>容器(箱子类:打开储物界面)。</summary>
        Container = 1,
        /// <summary>合成工作站。</summary>
        Crafter = 2,
        /// <summary>床(睡眠/复活点)。</summary>
        Bed = 3,
        /// <summary>机器(查看机器状态)。</summary>
        Machine = 4,
    }

    /// <summary>
    /// 物品 DTO(05 §5.2 items,v0.3 四分类 schema)。
    /// 主类决定背包页/快捷栏行为;用途标签决定附加交互(可食用/可交互/抓捕…)。
    /// </summary>
    /// <summary>工具类型(方块/采集物要求的工具;0 = 徒手/任意)。</summary>
    public static class ToolKind
    {
        public const byte None = 0;
        public const byte Pickaxe = 1;
        public const byte Axe = 2;
        public const byte Shovel = 3;

        public static byte Parse(string? text) => text switch
        {
            "pickaxe" or "镐" => Pickaxe,
            "axe" or "斧" => Axe,
            "shovel" or "铲" => Shovel,
            _ => None,
        };

        public static string Name(byte kind) => kind switch
        {
            Pickaxe => "镐",
            Axe => "斧",
            Shovel => "铲",
            _ => "徒手",
        };
    }

    /// <summary>
    /// 方块硬度表(M5 blocks 表):玩家可放置方块/地形的裸手挖掘 tick 与正确工具。
    /// BlockId 直接对应 <c>WorldCore.BlockIds</c>,不走句柄(方块 ID 本身是稳定 ABI)。
    /// </summary>
    public readonly struct BlockDto
    {
        public readonly ushort BlockId;
        /// <summary>裸手挖掘耗时(tick;工具按类型/等级加速)。</summary>
        public readonly int Hardness;
        /// <summary>正确工具类型(<see cref="ToolKind"/>;0 = 任意)。</summary>
        public readonly byte ToolType;
        /// <summary>工具等级门槛(0 = 徒手可拆;不满足时仍可拆但更慢/无掉落由域决定)。</summary>
        public readonly byte ToolTier;

        public BlockDto(ushort blockId, int hardness, byte toolType, byte toolTier)
        {
            BlockId = blockId;
            Hardness = hardness;
            ToolType = toolType;
            ToolTier = toolTier;
        }
    }

    public readonly struct ItemDto
    {
        /// <summary>句柄。</summary>
        public readonly ushort Id;
        /// <summary>互斥主类。</summary>
        public readonly ItemCategory MainCategory;
        /// <summary>用途标签位集。</summary>
        public readonly ItemTags Tags;
        /// <summary>方向标签(0xFF = 中立;有效值见 <see cref="Direction"/>)。</summary>
        public readonly byte Direction;
        /// <summary>堆叠上限。</summary>
        public readonly int StackSize;
        /// <summary>工具等级(采集工具需求校验;非工具 = 0)。</summary>
        public readonly byte ToolTier;
        /// <summary>工具类型(<see cref="ToolKind"/>;非工具 = 0)。</summary>
        public readonly byte ToolType;
        /// <summary>装备槽(非装备 = 0)。</summary>
        public readonly byte EquipSlot;
        /// <summary>放置后对应的地形方块 ID(仅 placeable;0 = 无)。</summary>
        public readonly ushort BlockId;
        /// <summary>交互类型(需 Interactable 标签)。</summary>
        public readonly ItemInteractKind InteractKind;
        /// <summary>使用需解锁的知识句柄(0 = 无)。</summary>
        public readonly ushort KnowledgeReq;
        /// <summary>物价基准(经济系统)。</summary>
        public readonly Fp32 PriceBase;
        /// <summary>抓捕道具强度(仅 Capture 标签)。</summary>
        public readonly int CapturePower;
        /// <summary>消耗品效果(可食用/饮用/药物/书本;null = 无)。</summary>
        public readonly EffectSpec[]? UseEffects;
        /// <summary>装备属性修正(装备时经 0x101 应用,卸下按 source 回滚;M1 起生效)。</summary>
        public readonly StatModifier[] StatContrib;
        /// <summary>保暖值(℃,装备时叠加到体感环境温度;M1 生存温度)。</summary>
        public readonly int Warmth;

        public ItemDto(ushort id, ItemCategory mainCategory, ItemTags tags, byte direction,
            int stackSize, byte toolTier, byte equipSlot, ushort blockId, ItemInteractKind interactKind,
            ushort knowledgeReq, Fp32 priceBase, int capturePower, EffectSpec[]? useEffects,
            StatModifier[]? statContrib = null, int warmth = 0, ushort[]? weaponSkills = null,
            string material = "", int durability = 0, ushort[]? partRefs = null, byte toolType = 0,
            int attackRange = 1, ushort ammoItem = 0)
        {
            Id = id;
            MainCategory = mainCategory;
            Tags = tags;
            Direction = direction;
            StackSize = stackSize;
            ToolTier = toolTier;
            ToolType = toolType;
            EquipSlot = equipSlot;
            BlockId = blockId;
            InteractKind = interactKind;
            KnowledgeReq = knowledgeReq;
            PriceBase = priceBase;
            CapturePower = capturePower;
            UseEffects = useEffects;
            StatContrib = statContrib ?? System.Array.Empty<StatModifier>();
            Warmth = warmth;
            WeaponSkills = weaponSkills ?? System.Array.Empty<ushort>();
            Material = material;
            Durability = durability;
            PartRefs = partRefs ?? System.Array.Empty<ushort>();
            AttackRange = attackRange;
            AmmoItem = ammoItem;
        }

        /// <summary>武器专属技能(第二技能轨;装备时追加到技能槽)。</summary>
        public readonly ushort[] WeaponSkills;
        /// <summary>部件材料(匠魂式材料差异,M4;空 = 无)。</summary>
        public readonly string Material;
        /// <summary>最大耐久(0 = 无耐久,装备/工具使用消耗)。</summary>
        public readonly int Durability;
        /// <summary>定义级部件引用(M4;属性已合并进 StatContrib;实例级材料待后续)。</summary>
        public readonly ushort[] PartRefs;
        /// <summary>平 A 射程(格;缺省 1 = 近战,弓等远程武器配置更大值)。</summary>
        public readonly int AttackRange;
        /// <summary>每击消耗的弹药物品句柄(0 = 不消耗;弓消耗箭)。</summary>
        public readonly ushort AmmoItem;
    }

    // ========================================================================
    // v0.3 知识与融合(05 §5.2 knowledge / fusions.json,ADR-0015)
    // ========================================================================

    /// <summary>知识解锁途径类型(05 knowledge.unlock_paths;第五途径=融合走 fusions 表,不在本枚举)。</summary>
    public enum KnowledgeUnlockType : byte
    {
        /// <summary>书本阅读。</summary>
        Book = 0,
        /// <summary>熟练度阈值(param = 所需点数)。</summary>
        Proficiency = 1,
        /// <summary>NPC 传授(paramRef = 知识句柄,要求导师已会)。</summary>
        Npc = 2,
        /// <summary>任务奖励。</summary>
        Quest = 3,
    }

    /// <summary>知识解锁途径条目(05 knowledge.unlock_paths)。</summary>
    public readonly struct KnowledgeUnlockPath
    {
        /// <summary>途径类型。</summary>
        public readonly KnowledgeUnlockType Type;
        /// <summary>数值参数(proficiency = 熟练度阈值)。</summary>
        public readonly int Param;
        /// <summary>引用参数(npc = 导师需会的知识句柄)。</summary>
        public readonly ushort ParamRef;

        public KnowledgeUnlockPath(KnowledgeUnlockType type, int param, ushort paramRef)
        {
            Type = type;
            Param = param;
            ParamRef = paramRef;
        }
    }

    /// <summary>知识 DTO(05 §5.2 knowledge)。知识解锁 → 配方/技能解锁的中间层(KnowledgeGate)。</summary>
    public readonly struct KnowledgeDto
    {
        /// <summary>句柄。</summary>
        public readonly ushort Id;
        /// <summary>四途径列表(OR,任一满足即 true;融合途径见 <see cref="FusionRuleDto"/>)。</summary>
        public readonly KnowledgeUnlockPath[] UnlockPaths;
        /// <summary>解锁的配方句柄(可空)。</summary>
        public readonly ushort[] RecipesUnlocked;

        public KnowledgeDto(ushort id, KnowledgeUnlockPath[] unlockPaths, ushort[] recipesUnlocked)
        {
            Id = id;
            UnlockPaths = unlockPaths;
            RecipesUnlocked = recipesUnlocked;
        }
    }

    /// <summary>
    /// 融合规则 DTO(05 §5.2 knowledge/fusions.json,ADR-0015):
    /// 双方向进度达标 → 自动解锁跨界知识(第五获取途径)。方向对无序(ContentDB 规范化 DirA ≤ DirB)。
    /// </summary>
    public readonly struct FusionRuleDto
    {
        /// <summary>句柄(1 起,ID 字典序)。</summary>
        public readonly ushort Id;
        /// <summary>方向 A(规范化后 ≤ DirB)。</summary>
        public readonly byte DirA;
        /// <summary>方向 B。</summary>
        public readonly byte DirB;
        /// <summary>方向 A 进度阈值(熟练度点数)。</summary>
        public readonly int MinA;
        /// <summary>方向 B 进度阈值。</summary>
        public readonly int MinB;
        /// <summary>达成后自动解锁的知识句柄。</summary>
        public readonly ushort UnlockKnowledge;

        public FusionRuleDto(ushort id, byte dirA, byte dirB, int minA, int minB, ushort unlockKnowledge)
        {
            Id = id;
            DirA = dirA;
            DirB = dirB;
            MinA = minA;
            MinB = minB;
            UnlockKnowledge = unlockKnowledge;
        }
    }

    // ========================================================================
    // v0.3 采集物(05 §5.2 gatherables,内容设计第七章)
    // ========================================================================

    /// <summary>采集物类别(05 gatherables.category:双轨,内容设计 7.1)。</summary>
    public enum GatherableCategory : byte
    {
        /// <summary>可再生散布类(定时再生、可种子化)。</summary>
        Renewable = 0,
        /// <summary>不可再生矿脉类(采完不复生,推动探索)。</summary>
        Vein = 1,
    }

    /// <summary>采集物散布基底(WorldCore 按高度图草/石基底分别做加权散布)。</summary>
    public enum GatherableScatterBase : byte
    {
        /// <summary>草地基底(植物/树木/泉水等)。</summary>
        Grass = 0,
        /// <summary>石地基底(巨岩/矿脉/宝石等,分布在山地)。</summary>
        Stone = 1,
    }

    /// <summary>
    /// 采集物 DTO(05 §5.2 gatherables)。散布本身 = 区块地形(WorldCore 生成写入地形 ID,
    /// Region 文件存差异);被采后的再生状态由 GatheringCore 持有(06 gatherables 表)。
    /// </summary>
    public readonly struct GatherableDto
    {
        /// <summary>句柄。</summary>
        public readonly ushort Id;
        /// <summary>类别(可再生/矿脉)。</summary>
        public readonly GatherableCategory Category;
        /// <summary>散布基底(草地/石地;WorldCore 按基底分组加权)。</summary>
        public readonly GatherableScatterBase ScatterBase;
        /// <summary>散布时写入世界格的地形方块 ID。</summary>
        public readonly ushort TerrainId;
        /// <summary>所需工具等级(0 = 徒手可采)。</summary>
        public readonly byte ToolTier;
        /// <summary>采集熟练度门槛(点数)。</summary>
        public readonly int ProficiencyReq;
        /// <summary>产出掉落表句柄。</summary>
        public readonly uint LootTableId;
        /// <summary>再生时长(tick;仅 renewable 有效,vein = 0)。</summary>
        public readonly int RespawnTicks;
        /// <summary>种子化产物句柄(农业×采集融合解锁后掉落;0 = 无)。</summary>
        public readonly ushort SeedItemId;
        /// <summary>散布权重(WorldCore 生成用;同一基底权重和 ≤ 10000,0 = 不散布)。</summary>
        public readonly int ScatterWeight;
        /// <summary>多段收获次数(1..9;Task 9 实现运行时逻辑)。</summary>
        public readonly byte HarvestCharges;
        /// <summary>裸手挖掘耗时(tick;M5 blocks/gatherables 硬度表)。</summary>
        public readonly int Hardness;
        /// <summary>正确工具类型(<see cref="ToolKind"/>;0 = 任意)。</summary>
        public readonly byte ToolType;

        public GatherableDto(ushort id, GatherableCategory category, GatherableScatterBase scatterBase,
            ushort terrainId, byte toolTier, int proficiencyReq, uint lootTableId, int respawnTicks,
            ushort seedItemId, int scatterWeight, int hardness = 0, byte toolType = 0, byte harvestCharges = 1)
        {
            Id = id;
            Category = category;
            ScatterBase = scatterBase;
            TerrainId = terrainId;
            ToolTier = toolTier;
            ProficiencyReq = proficiencyReq;
            LootTableId = lootTableId;
            RespawnTicks = respawnTicks;
            SeedItemId = seedItemId;
            ScatterWeight = scatterWeight;
            HarvestCharges = harvestCharges;
            Hardness = hardness;
            ToolType = toolType;
        }
    }

    // ========================================================================
    // v0.3 作物与基因(05 §5.2 crops / genes,GeneticsEngine 共用)
    // ========================================================================

    /// <summary>作物生长阶段(05 crops.growth_stages)。</summary>
    public readonly struct CropStageSpec
    {
        /// <summary>该阶段时长(tick)。</summary>
        public readonly int StageTicks;

        public CropStageSpec(int stageTicks) { StageTicks = stageTicks; }
    }

    /// <summary>作物产出(05 crops.yields)。</summary>
    public readonly struct CropYieldSpec
    {
        /// <summary>产出物品句柄。</summary>
        public readonly ushort ItemId;
        /// <summary>数量下限。</summary>
        public readonly int CountMin;
        /// <summary>数量上限(含)。</summary>
        public readonly int CountMax;

        public CropYieldSpec(ushort itemId, int countMin, int countMax)
        {
            ItemId = itemId;
            CountMin = countMin;
            CountMax = countMax;
        }
    }

    /// <summary>环境要求范围(05 crops.env_requirements;基因可放宽范围)。</summary>
    public readonly struct EnvRange
    {
        /// <summary>温度下限(℃)。</summary>
        public readonly Fp32 TempMin;
        /// <summary>温度上限(℃)。</summary>
        public readonly Fp32 TempMax;
        /// <summary>湿度下限(0..1)。</summary>
        public readonly Fp32 HumMin;
        /// <summary>湿度上限(0..1)。</summary>
        public readonly Fp32 HumMax;

        public EnvRange(Fp32 tempMin, Fp32 tempMax, Fp32 humMin, Fp32 humMax)
        {
            TempMin = tempMin;
            TempMax = tempMax;
            HumMin = humMin;
            HumMax = humMax;
        }

        /// <summary>温湿度是否在范围内。</summary>
        public readonly bool Contains(Fp32 temp, Fp32 hum) =>
            temp.Raw >= TempMin.Raw && temp.Raw <= TempMax.Raw && hum.Raw >= HumMin.Raw && hum.Raw <= HumMax.Raw;
    }

    /// <summary>作物 DTO(05 §5.2 crops)。</summary>
    /// <summary>对话选项动作(M4 数据驱动对话)。</summary>
    public enum DialogueAction : byte
    {
        Close = 0,
        Trade = 1,
        QuestAccept = 2,
        Next = 3,
    }

    /// <summary>对话选项(文本由数据填写)。</summary>
    public readonly struct DialogueOptionDto
    {
        public readonly string TextKey;
        public readonly string Text;
        public readonly DialogueAction Action;
        public readonly ushort QuestRef;
        public readonly string Next;

        public DialogueOptionDto(string textKey, string text, DialogueAction action,
            ushort questRef, string next)
        {
            TextKey = textKey;
            Text = text;
            Action = action;
            QuestRef = questRef;
            Next = next;
        }
    }

    /// <summary>对话节点。</summary>
    public readonly struct DialogueNodeDto
    {
        public readonly string Id;
        public readonly string TextKey;
        public readonly string Text;
        public readonly DialogueOptionDto[] Options;

        public DialogueNodeDto(string id, string textKey, string text, DialogueOptionDto[] options)
        {
            Id = id;
            TextKey = textKey;
            Text = text;
            Options = options;
        }
    }

    /// <summary>派系行为修正条目(05 factions;M4 代码层)。</summary>
    public readonly struct FactionActDelta
    {
        /// <summary>行为类型(与 data/morality 的 act_type 对应)。</summary>
        public readonly ushort ActType;
        /// <summary>声望增量。</summary>
        public readonly int Delta;

        public FactionActDelta(ushort actType, int delta)
        {
            ActType = actType;
            Delta = delta;
        }
    }

    /// <summary>
    /// 派系(05 factions;M4 代码层)。数据表可选：缺省 = 无派系，旧行为不变。
    /// </summary>
    public readonly struct FactionDto
    {
        /// <summary>句柄。</summary>
        public readonly ushort Id;
        /// <summary>名称键(表现层本地化)。</summary>
        public readonly string NameKey;
        /// <summary>初始声望。</summary>
        public readonly int DefaultReputation;
        /// <summary>敌视阈值(声望 ≤ 此值 = 敌视)。</summary>
        public readonly int HostileThreshold;
        /// <summary>行为 → 声望增量(行序 = 数据行序)。</summary>
        public readonly FactionActDelta[] ActDeltas;

        public FactionDto(ushort id, string nameKey, int defaultReputation, int hostileThreshold,
            FactionActDelta[] actDeltas)
        {
            Id = id;
            NameKey = nameKey;
            DefaultReputation = defaultReputation;
            HostileThreshold = hostileThreshold;
            ActDeltas = actDeltas;
        }
    }

    /// <summary>物品部件(M4 代码层;data/parts 可选):槽位 + 材料标记 + 属性修正。</summary>
    public readonly struct PartDto
    {
        public readonly ushort Id;
        public readonly string NameKey;
        /// <summary>部件槽位(如 blade/guard/handle;数据自定)。</summary>
        public readonly string Slot;
        /// <summary>材料标记(匠魂式;数据自定)。</summary>
        public readonly string Material;
        /// <summary>属性修正(装备时与物品 stat_contrib 合并)。</summary>
        public readonly StatModifier[] StatContrib;

        public PartDto(ushort id, string nameKey, string slot, string material, StatModifier[] statContrib)
        {
            Id = id;
            NameKey = nameKey;
            Slot = slot;
            Material = material;
            StatContrib = statContrib;
        }
    }

    /// <summary>NPC 作息(M4;数据表可选):工作时段的日内 tick 区间。</summary>
    public readonly struct ScheduleDto
    {
        public readonly ushort Id;
        public readonly byte NpcRole;
        /// <summary>工作开始(日内 tick;0 = 黎明)。</summary>
        public readonly int WorkStartTick;
        /// <summary>工作结束(日内 tick;可小于开始 = 跨夜班)。</summary>
        public readonly int WorkEndTick;
        /// <summary>非工作时段是否回家。</summary>
        public readonly bool HomeWhenOffDuty;

        public ScheduleDto(ushort id, byte npcRole, int workStartTick, int workEndTick,
            bool homeWhenOffDuty)
        {
            Id = id;
            NpcRole = npcRole;
            WorkStartTick = workStartTick;
            WorkEndTick = workEndTick;
            HomeWhenOffDuty = homeWhenOffDuty;
        }
    }

    /// <summary>
    /// 效用 AI 大脑(M4;数据表可选)。权重顺序固定 = Combat/Guard/Farm/Gather/Flee/Wander,
    /// AICore 写入 CompUtility.Weights;缺省 = 旧硬编码行为。
    /// </summary>
    public readonly struct BrainDto
    {
        public readonly ushort Id;
        public readonly string NameKey;
        /// <summary>绑定 NPC 角色(NpcRoles;0 = 不按角色绑定)。</summary>
        public readonly byte NpcRole;
        /// <summary>绑定种族句柄(0 = 不按种族绑定)。</summary>
        public readonly ushort RaceRef;
        /// <summary>视野半径(格);0 = 使用 AICore 默认半径。</summary>
        public readonly int VisionRadius;
        /// <summary>权重[6]:Combat/Guard/Farm/Gather/Flee/Wander。</summary>
        public readonly int[] Weights;

        public BrainDto(ushort id, string nameKey, byte npcRole, ushort raceRef,
            int visionRadius, int[] weights)
        {
            Id = id;
            NameKey = nameKey;
            NpcRole = npcRole;
            RaceRef = raceRef;
            VisionRadius = visionRadius;
            Weights = weights;
        }
    }

    /// <summary>城镇初始库存条目(M4 多城镇)。</summary>
    public readonly struct TownStockEntry
    {
        public readonly ushort ItemId;
        public readonly int Count;

        public TownStockEntry(ushort itemId, int count)
        {
            ItemId = itemId;
            Count = count;
        }
    }

    /// <summary>城镇建筑矩形(M5):相对城镇中心的方块填充区域。</summary>
    public readonly struct TownBuildingDto
    {
        public readonly ushort BlockId;
        public readonly int X;
        public readonly int Y;
        public readonly int W;
        public readonly int H;

        public TownBuildingDto(ushort blockId, int x, int y, int w, int h)
        {
            BlockId = blockId;
            X = x;
            Y = y;
            W = w;
            H = h;
        }
    }

    /// <summary>城镇 NPC 布置(M5):相对城镇中心的偏移 + 角色/名字序号。</summary>
    public readonly struct TownNpcDto
    {
        public readonly byte Role;
        public readonly int X;
        public readonly int Y;
        public readonly byte NameIndex;

        public TownNpcDto(byte role, int x, int y, byte nameIndex)
        {
            Role = role;
            X = x;
            Y = y;
            NameIndex = nameIndex;
        }
    }

    /// <summary>
    /// 城镇(M4 多城镇;数据表可选):坐标/派系/初始库存/NPC 每日交易清单。
    /// 缺省 = 单城镇 townId=1 的旧行为。M5 增加 NPC 布置与建筑布局(纯函数叠加到自然基底)。
    /// </summary>
    public readonly struct TownDto
    {
        public readonly ushort Id;
        public readonly string NameKey;
        /// <summary>世界格坐标(表现层最近城镇/商店选择)。</summary>
        public readonly int X;
        public readonly int Y;
        /// <summary>所属派系(0 = 无;用于交易封锁/声望)。</summary>
        public readonly ushort FactionRef;
        /// <summary>初始库存。</summary>
        public readonly TownStockEntry[] Stock;
        /// <summary>NPC 每日卖出的农产品。</summary>
        public readonly ushort[] Produce;
        /// <summary>NPC 每日买入的种子。</summary>
        public readonly ushort[] Seeds;
        /// <summary>NPC 每日补货的杂货。</summary>
        public readonly ushort[] Supplies;
        /// <summary>建筑布局(相对中心的矩形;后列覆盖前列)。</summary>
        public readonly TownBuildingDto[] Buildings;
        /// <summary>NPC 布置(相对中心的偏移)。</summary>
        public readonly TownNpcDto[] Npcs;

        public TownDto(ushort id, string nameKey, int x, int y, ushort factionRef,
            TownStockEntry[] stock, ushort[] produce, ushort[] seeds, ushort[] supplies,
            TownBuildingDto[] buildings, TownNpcDto[] npcs)
        {
            Id = id;
            NameKey = nameKey;
            X = x;
            Y = y;
            FactionRef = factionRef;
            Stock = stock;
            Produce = produce;
            Seeds = seeds;
            Supplies = supplies;
            Buildings = buildings;
            Npcs = npcs;
        }
    }

    /// <summary>对话树(按 NPC 角色挂接;数据驱动,M4)。</summary>
    public readonly struct DialogueDto
    {
        public readonly ushort Id;
        public readonly byte NpcRole;
        public readonly string Start;
        public readonly DialogueNodeDto[] Nodes;

        public DialogueDto(ushort id, byte npcRole, string start, DialogueNodeDto[] nodes)
        {
            Id = id;
            NpcRole = npcRole;
            Start = start;
            Nodes = nodes;
        }
    }

    /// <summary>
    /// 世界生成全局参数(M4;data/worldgen 可选):海域/河流/湖泊/石头/水域占比。
    /// 缺省 = 代码默认(与旧高度图兼容的最小水化参数)。
    /// </summary>
    public readonly struct WorldGenDto
    {
        public readonly ushort Id;
        /// <summary>海平面(0..1 高度;低于此值 = 海)。</summary>
        public readonly Fp32 SeaLevel;
        /// <summary>全局石地阈值(无群系 terrain_weights 时使用)。</summary>
        public readonly Fp32 StoneThreshold;
        /// <summary>大陆度噪声尺度/权重(低八度)。</summary>
        public readonly int ContinentScale;
        public readonly Fp32 ContinentWeight;
        /// <summary>河流噪声尺度/宽度/深度。</summary>
        public readonly int RiverScale;
        public readonly int RiverWidth;
        public readonly Fp32 RiverDepth;
        /// <summary>湖泊噪声尺度/阈值/深度。</summary>
        public readonly int LakeScale;
        public readonly Fp32 LakeThreshold;
        public readonly Fp32 LakeDepth;
        /// <summary>水域方块 ID(默认 83)。</summary>
        public readonly ushort WaterBlock;
        /// <summary>出生点干燥半径(格;该范围内不生成水域)。</summary>
        public readonly int SpawnDryRadius;
        /// <summary>石地/水塘低八度噪声尺度(越大斑块越大)。</summary>
        public readonly int StoneScale;
        public readonly int WaterScale;
        /// <summary>沙滩宽度(格;水域周围陆地变为沙滩)。</summary>
        public readonly int BeachWidth;

        public WorldGenDto(ushort id, Fp32 seaLevel, Fp32 stoneThreshold, int continentScale,
            Fp32 continentWeight, int riverScale, int riverWidth, Fp32 riverDepth,
            int lakeScale, Fp32 lakeThreshold, Fp32 lakeDepth, ushort waterBlock,
            int spawnDryRadius = 24, int stoneScale = 32, int waterScale = 48, int beachWidth = 1)
        {
            Id = id;
            SeaLevel = seaLevel;
            StoneThreshold = stoneThreshold;
            ContinentScale = continentScale;
            ContinentWeight = continentWeight;
            RiverScale = riverScale;
            RiverWidth = riverWidth;
            RiverDepth = riverDepth;
            LakeScale = lakeScale;
            LakeThreshold = lakeThreshold;
            LakeDepth = lakeDepth;
            WaterBlock = waterBlock;
            SpawnDryRadius = spawnDryRadius;
            StoneScale = stoneScale;
            WaterScale = waterScale;
            BeachWidth = beachWidth;
        }
    }

}
