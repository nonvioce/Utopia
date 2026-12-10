using System.Text.Json.Serialization;

namespace Funfun.Sim.Content;

/// <summary>执照覆盖的内容类别。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<LicenseKind>))]
public enum LicenseKind
{
    /// <summary>作物。</summary>
    [JsonStringEnumMemberName("crop")]
    Crop = 0,

    /// <summary>建筑。</summary>
    [JsonStringEnumMemberName("building")]
    Building = 1,

    /// <summary>配方（加工配方与组合配方）。</summary>
    [JsonStringEnumMemberName("recipe")]
    Recipe = 2,
}

/// <summary>执照（<c>licenses.json</c>）。</summary>
public sealed record LicenseDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>说明文本。</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>覆盖的内容类别。</summary>
    public LicenseKind Kind { get; init; } = LicenseKind.Crop;

    /// <summary>放开的对象 id（同一类别下的内容 id）。</summary>
    public IReadOnlyList<string> Targets { get; init; } = [];

    /// <summary>购买价。</summary>
    public long Cost { get; init; }

    /// <summary>新档开局是否默认解锁。</summary>
    public bool UnlockedByDefault { get; init; }

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>研究效果。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ResearchEffect>))]
public enum ResearchEffect
{
    /// <summary>全局售价加成（万分比）。</summary>
    [JsonStringEnumMemberName("sell_bp")]
    SellBp = 0,

    /// <summary>指定作物的售价加成（万分比）。</summary>
    [JsonStringEnumMemberName("crop_sell_bp")]
    CropSellBp = 1,

    /// <summary>解锁指定作物。</summary>
    [JsonStringEnumMemberName("unlock_crop")]
    UnlockCrop = 2,
}

/// <summary>研究（<c>research.json</c>）。</summary>
public sealed record ResearchDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>说明文本。</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>研究费。</summary>
    public long Cost { get; init; }

    /// <summary>前置研究 id；空表示没有前置。指向不存在的研究时视为未满足。</summary>
    public string Requires { get; init; } = string.Empty;

    /// <summary>效果类型。</summary>
    public ResearchEffect Effect { get; init; } = ResearchEffect.SellBp;

    /// <summary>目标作物 id（<see cref="ResearchEffect.CropSellBp"/> 与 <see cref="ResearchEffect.UnlockCrop"/> 必填）。</summary>
    public string Target { get; init; } = string.Empty;

    /// <summary>效果数值（万分比；解锁作物时忽略）。</summary>
    public int Value { get; init; }

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>委托（<c>requests.json</c>）。</summary>
public sealed record RequestDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>需求清单。</summary>
    public IReadOnlyList<RequestRequirementDef> Requirements { get; init; } = [];

    /// <summary>接单后的期限（月，默认 1）。</summary>
    public int Months { get; init; } = 1;

    /// <summary>交齐后的奖励金币。</summary>
    public long RewardGold { get; init; }

    /// <summary>新档开局是否可接。</summary>
    public bool AvailableAtStart { get; init; } = true;

    /// <summary>上架的月序号（开局不可接的委托用它决定何时出现）。</summary>
    public int AvailableMonth { get; init; }

    /// <summary>完成或过期后隔多少个月可以再接；0 表示不复接。</summary>
    public int RepeatMonths { get; init; }

    /// <summary>说明文本（表现层用）。</summary>
    public string Comment { get; init; } = string.Empty;

    /// <summary>原样透传：委托方编号。</summary>
    public int Company { get; init; }

    /// <summary>原样透传：难度等级。</summary>
    public int Level { get; init; }

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>委托里的一项需求。</summary>
/// <param name="Crop">作物 id。</param>
/// <param name="Units">需求数量。</param>
public sealed record RequestRequirementDef(string Crop, int Units);

/// <summary>技能效果类型。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SkillEffectType>))]
public enum SkillEffectType
{
    /// <summary>生长速度加成（万分比）。</summary>
    [JsonStringEnumMemberName("grow_bp")]
    GrowBp = 0,

    /// <summary>每次收获额外单位数。</summary>
    [JsonStringEnumMemberName("yield_flat")]
    YieldFlat = 1,

    /// <summary>收获产量加成（万分比）。</summary>
    [JsonStringEnumMemberName("yield_bp")]
    YieldBp = 2,

    /// <summary>售价加成（万分比）。</summary>
    [JsonStringEnumMemberName("sell_bp")]
    SellBp = 3,

    /// <summary>浇水窗口时长加成（万分比）。</summary>
    [JsonStringEnumMemberName("water_window_bp")]
    WaterWindowBp = 4,

    /// <summary>自动浇水（开关，数值忽略）。</summary>
    [JsonStringEnumMemberName("auto_water")]
    AutoWater = 5,

    /// <summary>自动收获（开关，数值忽略）。</summary>
    [JsonStringEnumMemberName("auto_harvest")]
    AutoHarvest = 6,

    /// <summary>额外开垦的地块数。</summary>
    [JsonStringEnumMemberName("extra_plot")]
    ExtraPlot = 7,

    /// <summary>技能商店权重加成（万分比）。</summary>
    [JsonStringEnumMemberName("shop_weight_bp")]
    ShopWeightBp = 8,
}

/// <summary>技能稀有度。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SkillRarity>))]
public enum SkillRarity
{
    /// <summary>普通。</summary>
    [JsonStringEnumMemberName("common")]
    Common = 0,

    /// <summary>稀有。</summary>
    [JsonStringEnumMemberName("rare")]
    Rare = 1,

    /// <summary>传说。</summary>
    [JsonStringEnumMemberName("legendary")]
    Legendary = 2,
}

/// <summary>技能（<c>skills.json</c>）。</summary>
public sealed record SkillDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>说明文本。</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>购买价。</summary>
    public long Price { get; init; }

    /// <summary>商店抽取权重。</summary>
    public int Weight { get; init; }

    /// <summary>稀有度。</summary>
    public SkillRarity Rarity { get; init; } = SkillRarity.Common;

    /// <summary>效果清单（各项独立累加，开关项取逻辑或）。</summary>
    public IReadOnlyList<SkillEffectDef> Effects { get; init; } = [];

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>技能的一项效果。</summary>
/// <param name="Type">效果类型。</param>
/// <param name="Value">效果数值；含义随类型，开关型忽略。</param>
public sealed record SkillEffectDef(SkillEffectType Type, int Value);

/// <summary>图鉴条目（<c>bibles.json</c>）。</summary>
public sealed record BibleDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>条目类型（原样字符串；<c>crop</c> 表示作物条目，作物发现时自动登记）。</summary>
    public string Kind { get; init; } = string.Empty;

    /// <summary>关联的内容 id（作物条目的 <c>Kind</c> = <c>crop</c> 时是作物 id）。</summary>
    public string Target { get; init; } = string.Empty;

    /// <summary>排序权重。</summary>
    public int Rank { get; init; }

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>投资（<c>investments.json</c>）。</summary>
public sealed record InvestmentDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>说明文本。</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>首次入股金额。</summary>
    public long Cost { get; init; }

    /// <summary>每次再入股涨价的百分比。</summary>
    public int CostUpPercent { get; init; }

    /// <summary>每月基础分红。</summary>
    public long MonthlyDividend { get; init; }

    /// <summary>分红波动幅度（万分比）：每月在 ±本值 范围内按确定性哈希偏移。</summary>
    public int VolatilityBp { get; init; }

    /// <summary>入股后提供的全局售价加成（万分比）。</summary>
    public int SellBonusBp { get; init; }

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>场所效果。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PlaceEffect>))]
public enum PlaceEffect
{
    /// <summary>游客满意度加成（点值）。</summary>
    [JsonStringEnumMemberName("satisfaction")]
    Satisfaction = 0,

    /// <summary>全局售价加成（万分比）。</summary>
    [JsonStringEnumMemberName("sale_bonus_bp")]
    SaleBonusBp = 1,

    /// <summary>观光吸引力加成（点值）。</summary>
    [JsonStringEnumMemberName("tour_appeal")]
    TourAppeal = 2,
}

/// <summary>场所（<c>places.json</c>）。</summary>
public sealed record PlaceDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>说明文本。</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>开放费。</summary>
    public long Cost { get; init; }

    /// <summary>开放条件：已建成建筑总数至少这么多。</summary>
    public int RequiresBuildings { get; init; }

    /// <summary>开放条件：必须建成的建筑 id；空表示不要求。</summary>
    public string RequiresBuilding { get; init; } = string.Empty;

    /// <summary>开放条件：必须完成的研究 id；空表示不要求。</summary>
    public string RequiresResearch { get; init; } = string.Empty;

    /// <summary>开放后的效果类型。</summary>
    public PlaceEffect Effect { get; init; } = PlaceEffect.Satisfaction;

    /// <summary>效果数值（含义随 <see cref="Effect"/>）。</summary>
    public int EffectValue { get; init; }

    /// <summary>开放条件的说明文本（表现层用）。</summary>
    public string TermExplain { get; init; } = string.Empty;

    /// <summary>原样透传：标志位。</summary>
    public int Flag { get; init; }

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>观光点（<c>tours.json</c>）。</summary>
public sealed record TourDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>主持的角色 id；空表示不关联角色。</summary>
    public string CharacterId { get; init; } = string.Empty;

    /// <summary>到访人数。</summary>
    public int Num { get; init; } = 1;

    /// <summary>评分基数（默认 100）。</summary>
    public int ScoreBase { get; init; } = 100;

    /// <summary>观光点自身的吸引力。</summary>
    public int Appeal { get; init; }

    /// <summary>观光点自身的人气。</summary>
    public int Popular { get; init; }

    /// <summary>执行费。</summary>
    public long ExecCost { get; init; }

    /// <summary>两次执行之间的冷却月数（默认 1）。</summary>
    public int CooldownMonths { get; init; } = 1;

    /// <summary>发现条件：已建成建筑总数至少这么多。</summary>
    public int MinBuildings { get; init; }

    /// <summary>发现条件：必须建成的建筑 id；空表示不要求。</summary>
    public string DiscoverBuilding { get; init; } = string.Empty;

    /// <summary>发现条件：仓库里必须有的作物 id；空表示不要求。</summary>
    public string DiscoverCrop { get; init; } = string.Empty;

    /// <summary>金币奖励下限。</summary>
    public long MoneyMin { get; init; }

    /// <summary>金币奖励上限。</summary>
    public long MoneyMax { get; init; }

    /// <summary>研究点奖励下限（1 点折 1 金）。</summary>
    public int ResearchMin { get; init; }

    /// <summary>研究点奖励上限（1 点折 1 金）。</summary>
    public int ResearchMax { get; init; }

    /// <summary>掉落掷点小于本值（百分比）时掉落道具。</summary>
    public int RatioItem { get; init; }

    /// <summary>掉落掷点小于本值（百分比）时获得研究点。</summary>
    public int RatioResearchPoint { get; init; }

    /// <summary>原样透传：金币掉落比例（原实现未接线）。</summary>
    public int RatioMoney { get; init; }

    /// <summary>道具掉落表：掷点落在哪一行的累计阈值内就掉哪一件，数量恒 1。</summary>
    public IReadOnlyList<TourDropDef> DropItems { get; init; } = [];

    /// <summary>
    /// 评分权重表：行 = 性别（0、1），列 = 世代（0..3），值 = 该角色到访时建筑人气计入评分的百分比。
    /// 空表表示按 100% 计。
    /// </summary>
    public IReadOnlyList<int[]> ScoreRatio { get; init; } = [];

    /// <summary>原样透传：标志位。</summary>
    public int Flag { get; init; }

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>观光掉落表的一行。</summary>
/// <param name="ThresholdPercent">累计概率阈值（百分比）。</param>
/// <param name="ItemId">掉落的道具 id。</param>
public sealed record TourDropDef(int ThresholdPercent, string ItemId);

/// <summary>角色（<c>characters.json</c>）。</summary>
public sealed record CharacterDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>新档开局是否已发现。</summary>
    public bool DiscoveredAtStart { get; init; }

    /// <summary>初始体力（默认 100）。</summary>
    public int InitStamina { get; init; } = 100;

    /// <summary>初始力量。</summary>
    public int InitPower { get; init; }

    /// <summary>初始脑力。</summary>
    public int InitBrain { get; init; }

    /// <summary>到访间隔（tick）。</summary>
    public int ComeIntervalTicks { get; init; }

    /// <summary>偏好的作物 id；附近有同作物建筑时满足度增益翻倍。</summary>
    public string Crop { get; init; } = string.Empty;

    /// <summary>性别（0 或 1；观光评分权重表的行下标）。</summary>
    public int Gender { get; init; }

    /// <summary>世代（0..3；观光评分权重表的列下标）。</summary>
    public int Generation { get; init; }

    /// <summary>原样透传：体力上限。</summary>
    public int MaxStamina { get; init; } = 100;

    /// <summary>原样透传：力量上限。</summary>
    public int MaxPower { get; init; } = 100;

    /// <summary>原样透传：脑力上限。</summary>
    public int MaxBrain { get; init; } = 100;

    /// <summary>原样透传：满足度上限（模拟层使用调参常量）。</summary>
    public int SatisfactionMax { get; init; } = 100;

    /// <summary>原样透传：初始薪资。</summary>
    public long InitSalary { get; init; }

    /// <summary>原样透传：登场费。</summary>
    public long EnterCost { get; init; }

    /// <summary>原样透传：形象编号。</summary>
    public int AnimalType { get; init; }

    /// <summary>原样透传：形象编号。</summary>
    public int Face { get; init; }

    /// <summary>原样透传：形象编号。</summary>
    public int Body { get; init; }

    /// <summary>原样透传：形象编号。</summary>
    public int Talk { get; init; }

    /// <summary>原样透传：形象编号。</summary>
    public int Height { get; init; }

    /// <summary>原样透传：形象编号。</summary>
    public int Physique { get; init; }

    /// <summary>原样透传：类型编号。</summary>
    public int Type { get; init; }

    /// <summary>原样透传：分组。</summary>
    public IReadOnlyList<int> Group { get; init; } = [];

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}
