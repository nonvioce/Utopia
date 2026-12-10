using System.Text.Json.Serialization;

namespace Funfun.Sim.Content;

/// <summary>
/// 顾客口味偏好：对应作物八维元素里的某一维。
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<TasteKind>))]
public enum TasteKind
{
    /// <summary>甜（元素第 0 维）。</summary>
    [JsonStringEnumMemberName("sweet")]
    Sweet = 0,

    /// <summary>酸（元素第 1 维）。</summary>
    [JsonStringEnumMemberName("sour")]
    Sour = 1,

    /// <summary>苦（元素第 2 维）。</summary>
    [JsonStringEnumMemberName("bitter")]
    Bitter = 2,

    /// <summary>鲜（元素第 4 维）。</summary>
    [JsonStringEnumMemberName("umami")]
    Umami = 3,
}

/// <summary>顾客（<c>customers.json</c>）：每天轮换一位顾客下订单。</summary>
public sealed record CustomerDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>采购的作物 id。</summary>
    public string Crop { get; init; } = string.Empty;

    /// <summary>订单需求量。</summary>
    public int Units { get; init; }

    /// <summary>顾客加价（万分比，按货物金额计）。</summary>
    public int BonusBp { get; init; }

    /// <summary>口味偏好：作物对应元素越高，口味溢价越多。</summary>
    public TasteKind Taste { get; init; } = TasteKind.Sweet;

    /// <summary>口味溢价上限（万分比，按口味强度折算）。</summary>
    public int TastePremiumBp { get; init; }

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>排名对手（<c>rivals.json</c>）：农场价值分榜单里的电脑对手。</summary>
public sealed record RivalDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>对手的农场价值分。</summary>
    public long Score { get; init; }

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>评鉴计分维度。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ContestType>))]
public enum ContestType
{
    /// <summary>四维口味之和。</summary>
    [JsonStringEnumMemberName("taste_sum")]
    TasteSum = 0,

    /// <summary>鲜味。</summary>
    [JsonStringEnumMemberName("taste_0")]
    Taste0 = 1,

    /// <summary>食感。</summary>
    [JsonStringEnumMemberName("taste_1")]
    Taste1 = 2,

    /// <summary>香气。</summary>
    [JsonStringEnumMemberName("taste_2")]
    Taste2 = 3,

    /// <summary>外观。</summary>
    [JsonStringEnumMemberName("taste_3")]
    Taste3 = 4,

    /// <summary>四维口味之和（与 <see cref="TasteSum"/> 同口径）。</summary>
    [JsonStringEnumMemberName("taste_sum_alt")]
    TasteSumAlt = 5,

    /// <summary>元素第 0 维（甜）。</summary>
    [JsonStringEnumMemberName("element_0")]
    Element0 = 6,

    /// <summary>元素第 1 维（酸）。</summary>
    [JsonStringEnumMemberName("element_1")]
    Element1 = 7,

    /// <summary>元素第 2 维（苦）。</summary>
    [JsonStringEnumMemberName("element_2")]
    Element2 = 8,

    /// <summary>元素第 3 维（咸）。</summary>
    [JsonStringEnumMemberName("element_3")]
    Element3 = 9,

    /// <summary>元素第 4 维（鲜）。</summary>
    [JsonStringEnumMemberName("element_4")]
    Element4 = 10,

    /// <summary>元素第 5 维（爽）。</summary>
    [JsonStringEnumMemberName("element_5")]
    Element5 = 11,

    /// <summary>元素第 6 维（香）。</summary>
    [JsonStringEnumMemberName("element_6")]
    Element6 = 12,

    /// <summary>元素第 7 维（口感）。</summary>
    [JsonStringEnumMemberName("element_7")]
    Element7 = 13,
}

/// <summary>评鉴（<c>contests.json</c>）。</summary>
public sealed record ContestDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>参赛作物 id。</summary>
    public string Crop { get; init; } = string.Empty;

    /// <summary>提交的作品数量。</summary>
    public int RequiredUnits { get; init; }

    /// <summary>报名费。</summary>
    public long EntryFee { get; init; }

    /// <summary>每单位作品的基础得分。</summary>
    public int ScorePerUnit { get; init; }

    /// <summary>品质每升一级的得分加成（万分比）。</summary>
    public int QualityBonusBp { get; init; }

    /// <summary>获奖线：得分低于它没有奖金。</summary>
    public int MinScore { get; init; }

    /// <summary>第一名奖金。</summary>
    public long PrizeGold { get; init; }

    /// <summary>第二名奖金占第一名的比例（万分比，默认 6000）。</summary>
    public int SecondPrizeBp { get; init; } = 6000;

    /// <summary>第三名奖金占第一名的比例（万分比，默认 3000）。</summary>
    public int ThirdPrizeBp { get; init; } = 3000;

    /// <summary>夺冠后该作物的售价加成（百分比，永久生效）。</summary>
    public int PriceBonusPercent { get; init; }

    /// <summary>夺冠后该作物的人气加成（百分比，永久生效）。</summary>
    public int PopularBonusPercent { get; init; }

    /// <summary>计分维度。</summary>
    public ContestType Type { get; init; } = ContestType.TasteSum;

    /// <summary>评委维度序列（原样透传；非空表示这张评鉴带评分表）。</summary>
    public IReadOnlyList<int> Judgement { get; init; } = [];

    /// <summary>
    /// 对手口味表：每行一位对手（口味型取前 4 项，元素型取前 8 项）。
    /// 与 <see cref="Judgement"/> 同时非空时按表计分，行数即对手数。
    /// </summary>
    public IReadOnlyList<int[]> RivalTaste { get; init; } = [];

    /// <summary>没有评分表时的电脑参赛者数。</summary>
    public int RivalCount { get; init; }

    /// <summary>没有评分表时对手的底分。</summary>
    public int RivalBaseScore { get; init; }

    /// <summary>没有评分表时对手分数的浮动范围。</summary>
    public int RivalSpread { get; init; }

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>农场榜的排名依据。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<RankingFarmType>))]
public enum RankingFarmType
{
    /// <summary>销售额。</summary>
    [JsonStringEnumMemberName("sales")]
    Sales = 0,

    /// <summary>产量。</summary>
    [JsonStringEnumMemberName("quantity")]
    Quantity = 1,

    /// <summary>人气。</summary>
    [JsonStringEnumMemberName("popular")]
    Popular = 2,

    /// <summary>居民数。</summary>
    [JsonStringEnumMemberName("resident")]
    Resident = 3,
}

/// <summary>农场榜里程碑奖励的发放形式。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<RankingBonusType>))]
public enum RankingBonusType
{
    /// <summary>金币。</summary>
    [JsonStringEnumMemberName("gold")]
    Gold = 0,

    /// <summary>研究点（按 1 点 = 1 金发放）。</summary>
    [JsonStringEnumMemberName("research_point")]
    ResearchPoint = 1,
}

/// <summary>农场榜（<c>ranking_farms.json</c>）。</summary>
public sealed record RankingFarmDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>排名依据。</summary>
    public RankingFarmType Type { get; init; } = RankingFarmType.Sales;

    /// <summary>前 10 名的门槛值（降序）。</summary>
    public IReadOnlyList<long> Top10 { get; init; } = [];

    /// <summary>里程碑奖励的发放形式。</summary>
    public RankingBonusType BonusType { get; init; } = RankingBonusType.Gold;

    /// <summary>奖励数值。</summary>
    public int BonusValue { get; init; }

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>作物产量榜（<c>ranking_crops.json</c>）。</summary>
public sealed record RankingCropDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>上榜作物 id。</summary>
    public string Crop { get; init; } = string.Empty;

    /// <summary>前 10 名的年产量门槛（降序）。</summary>
    public IReadOnlyList<int> Top10 { get; init; } = [];

    /// <summary>第一名的年度奖励。</summary>
    public long BonusRank1 { get; init; }

    /// <summary>进入前 10 名的年度奖励。</summary>
    public long BonusRank10 { get; init; }

    /// <summary>进入前 30 名的年度奖励。</summary>
    public long BonusRank30 { get; init; }

    /// <summary>原样透传：标志位。</summary>
    public int Flag { get; init; }

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>害虫（<c>pests.json</c>）。</summary>
public sealed record PestDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>说明文本。</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>每株作物每天的发生概率（万分比）。</summary>
    public int ChanceBp { get; init; }

    /// <summary>虫害期间的生长倍率（万分比，默认 10000）。</summary>
    public int GrowthBp { get; init; } = 10000;

    /// <summary>收获时扣减的品质级数（0..4）。</summary>
    public int QualityPenalty { get; init; }

    /// <summary>持续 tick 数；到期自动清除。</summary>
    public int DurationTicks { get; init; }

    /// <summary>每天判定的时刻（小时，默认 6）。</summary>
    public int SpawnHour { get; init; } = 6;

    /// <summary>限定的作物 id；空表示不限。</summary>
    public IReadOnlyList<string> Crops { get; init; } = [];

    /// <summary>限定的季节；空表示不限。</summary>
    public IReadOnlyList<int> Seasons { get; init; } = [];

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}
