using System.Text.Json.Serialization;

namespace Funfun.Sim.Content;

/// <summary>
/// 时间与日历参数（<c>time.json</c>）。游戏里唯一的逻辑时间是 tick；真实时间只用于换算 tick 数。
/// </summary>
public sealed record TimeDef
{
    /// <summary>一个 tick 对应的真实毫秒数（默认 50，即 20 Hz）。</summary>
    public int RealMsPerTick { get; init; } = 50;

    /// <summary>一个 tick 推进的游戏秒数（默认 240，只用于显示与文案）。</summary>
    public int GameSecondsPerTick { get; init; } = 240;

    /// <summary>一天的 tick 数（默认 360）。必须能被 <see cref="HoursPerDay"/> 整除。</summary>
    public int TicksPerDay { get; init; } = 360;

    /// <summary>一月的周数（默认 4）。一周等于一个 24 小时日循环。</summary>
    public int WeeksPerMonth { get; init; } = 4;

    /// <summary>一年的月数（默认 12）。季节按 <c>month * 4 / months_per_year</c> 映射到春夏秋冬。</summary>
    public int MonthsPerYear { get; init; } = 12;

    /// <summary>一天的小时数（默认 24）。</summary>
    public int HoursPerDay { get; init; } = 24;

    /// <summary>夜晚开始小时（只供表现层使用）。</summary>
    public int NightStartHour { get; init; } = 20;

    /// <summary>夜晚结束小时（只供表现层使用）。</summary>
    public int NightEndHour { get; init; } = 6;

    /// <summary>可用的加速倍率（默认 1、2、4）；必须包含 1。</summary>
    public IReadOnlyList<int> SpeedMultipliers { get; init; } = [1, 2, 4];
}

/// <summary>
/// 季节与小时天气表（<c>calendar.json</c>）。
/// </summary>
public sealed record CalendarDef
{
    /// <summary>季节表，固定 4 项，顺序为春夏秋冬。</summary>
    public IReadOnlyList<SeasonDef> Seasons { get; init; } = [];

    /// <summary>
    /// 小时天气表：第 i 项是当天第 i 小时的天气 id。
    /// 只在没有「月 × 周」天气硬表时使用；长度必须等于 <see cref="TimeDef.HoursPerDay"/>。
    /// </summary>
    public IReadOnlyList<string> HourlyWeather { get; init; } = [];
}

/// <summary>一个季节。</summary>
/// <param name="Id">季节 id。</param>
/// <param name="Name">显示名。</param>
/// <param name="WaterOffsetPoints">每次水分结算额外增加的水分（点值）。</param>
public sealed record SeasonDef(string Id, string Name, int WaterOffsetPoints);

/// <summary>水分结算模式。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<WaterMode>))]
public enum WaterMode
{
    /// <summary>每 <c>water_settle_ticks</c> 个 tick 结算一次。</summary>
    [JsonStringEnumMemberName("hourly")]
    Hourly = 0,

    /// <summary>只在每天的第一个 tick 结算一次。</summary>
    [JsonStringEnumMemberName("daily")]
    Daily = 1,
}
