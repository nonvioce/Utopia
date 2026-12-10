using System.Text.Json.Serialization;

namespace Funfun.Sim.Content;

/// <summary>
/// 作物（<c>crops.json</c>）。加工成品也放在这张表里（<see cref="Plantable"/> = false）。
/// </summary>
public sealed record CropDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>是否可播种。</summary>
    public bool Plantable { get; init; } = true;

    /// <summary>满效率（天气、浇水、技能都不折减）下从播种到成熟所需的 tick 数。</summary>
    public long GrowTicks { get; init; }

    /// <summary>生长阶段数。</summary>
    public int StageCount { get; init; }

    /// <summary>一次成熟可收获的单位数。</summary>
    public int YieldUnits { get; init; }

    /// <summary>一株最多可收获几次（默认 1 = 收完即拔）；连作作物大于 1。</summary>
    public int MaxHarvests { get; init; } = 1;

    /// <summary>每单位基础售价（金币）。</summary>
    public long SellPrice { get; init; }

    /// <summary>种子成本（金币）；手动播种与工人播种都扣。</summary>
    public long SeedCost { get; init; }

    /// <summary>适宜水分下限（点值）；低于它累计干旱。</summary>
    public int WaterRangeMin { get; init; }

    /// <summary>适宜水分上限（点值）；高于它累计涝害。</summary>
    public int WaterRangeMax { get; init; }

    /// <summary>
    /// 每个生长阶段的标准工量（100 = 1 个满效率 tick）。
    /// 按 <see cref="StageCount"/> 取用：短了重复最后一项，长了截断，空表按 40 计。
    /// </summary>
    public IReadOnlyList<int> Workload { get; init; } = [];

    /// <summary>每个生长阶段不受力量影响的最低工量；空表表示不启用下限。</summary>
    public IReadOnlyList<int> MinWorkload { get; init; } = [];

    /// <summary>收获一次的标准工量（默认 80）。</summary>
    public int HarvestWorkload { get; init; } = 80;

    /// <summary>收获工量的下限（默认 20）；力量在两者之间插值。</summary>
    public int HarvestMinWorkload { get; init; } = 20;

    /// <summary>
    /// 八维元素（0..100），顺序：甜、酸、苦、咸、鲜、爽、香、口感。
    /// 用于加工品质与顾客口味强度；空表按全 0 计。
    /// </summary>
    public IReadOnlyList<int> Elements { get; init; } = [];

    /// <summary>
    /// 四维口味基数（0..999），顺序：鲜味、食感、香气、外观。
    /// 用于评鉴计分；空表按全 0 计。
    /// </summary>
    public IReadOnlyList<int> Taste { get; init; } = [];

    /// <summary>四维口味初始值；售价加成的口味成长从它起算。空表表示不启用。</summary>
    public IReadOnlyList<int> InitTaste { get; init; } = [];

    /// <summary>四维口味上限；口味成长占「初始 .. 上限」区间的比例决定加价。空表表示不启用。</summary>
    public IReadOnlyList<int> MaxTaste { get; init; } = [];

    /// <summary>人气档位门槛：从末尾向前找第一个「口味基数 &gt;= 门槛」的下标即档位；空表恒为 0 档。</summary>
    public IReadOnlyList<int> RankTerms { get; init; } = [];

    /// <summary>可播种季节（0 春 / 1 夏 / 2 秋 / 3 冬）；空表表示全季可种。</summary>
    public IReadOnlyList<int> Seasons { get; init; } = [];

    /// <summary>解锁该作物所需的研究 id；空表示不需要研究。</summary>
    public string RequiresResearch { get; init; } = string.Empty;

    /// <summary>
    /// 丰收概率分母（原 <c>housaku_ratio</c>）：水分适宜时以 1/本值 的概率追加
    /// <c>max(5, 当前产量)</c>；0 表示不启用。
    /// </summary>
    public int BumperCropRatio { get; init; }

    /// <summary>作物图集路径（表现层用；模拟层不读取图片）。</summary>
    public string SpriteSheet { get; init; } = string.Empty;

    /// <summary>作物在图集中的行号；-1 表示未配置贴图。</summary>
    public int SpriteRow { get; init; } = -1;

    /// <summary>每个生长阶段对应的图集列号；空表示未配置贴图。</summary>
    public IReadOnlyList<int> StageFrames { get; init; } = [];

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>天气（<c>weathers.json</c>）。</summary>
public sealed record WeatherDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>自然生长倍率（万分比，10000 = 1 倍）。</summary>
    public int GrowBp { get; init; } = 10000;

    /// <summary>每次水分结算增加的水分（点值，0..水分上限）。</summary>
    public int WaterPoints { get; init; }

    /// <summary>是否雨天（表现层用）。</summary>
    public bool Rain { get; init; }

    /// <summary>原样透传的类型标记。</summary>
    public int SourceType { get; init; }

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>
/// 天气硬表（<c>weather_weeks.json</c>）：按「月 × 周」指定某一周的天气。
/// 没有配置的格子回落到 <see cref="CalendarDef.HourlyWeather"/>。
/// </summary>
public sealed record WeatherWeekDef
{
    /// <summary>月序号（0..<see cref="TimeDef.MonthsPerYear"/>-1）。</summary>
    public int Month { get; init; }

    /// <summary>周序号（0..<see cref="TimeDef.WeeksPerMonth"/>-1）。</summary>
    public int Week { get; init; }

    /// <summary>本周的天气 id。</summary>
    public string Weather { get; init; } = string.Empty;

    /// <summary>
    /// 是否灾害周。灾害周里本周天气即灾害天气：未成熟的作物全部被清除，
    /// 工人打理效率为 0（播种与收获不受影响），已成熟作物保留。
    /// </summary>
    public bool Disaster { get; init; }

    /// <summary>显示名（表现层用）。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>建筑效果。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<BuildingEffect>))]
public enum BuildingEffect
{
    /// <summary>没有特殊效果。</summary>
    [JsonStringEnumMemberName("none")]
    None = 0,

    /// <summary>自动浇水：覆盖或 8 邻接的地块在浇水窗口到期时自动续上。</summary>
    [JsonStringEnumMemberName("auto_water")]
    AutoWater = 1,
}
