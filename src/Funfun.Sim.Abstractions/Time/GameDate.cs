using System.Globalization;

namespace Funfun.Sim.Time;

/// <summary>
/// 某个绝对 tick 解析出的游戏日历。全部字段由 <see cref="ICalendar.Resolve"/> 计算。
/// </summary>
/// <remarks>
/// 年、月、周、时、分都是从 0 起算的下标（<see cref="Month"/> = 0 表示 1 月），显示时加 1。
/// 「周」等于一个 24 小时日循环，不是现实七天。
/// </remarks>
public readonly struct GameDate
{
    /// <summary>构造日历值。</summary>
    public GameDate(
        long tick,
        int year,
        int month,
        int weekOfMonth,
        int hour,
        int minute,
        int seasonIndex,
        int secondOfDay)
    {
        Tick = tick;
        Year = year;
        Month = month;
        WeekOfMonth = weekOfMonth;
        Hour = hour;
        Minute = minute;
        SeasonIndex = seasonIndex;
        SecondOfDay = secondOfDay;
    }

    /// <summary>被解析的绝对 tick。</summary>
    public long Tick { get; }

    /// <summary>年序号（从 0 起）。</summary>
    public int Year { get; }

    /// <summary>年内月序号（0..<see cref="ICalendar.MonthsPerYear"/>-1）。</summary>
    public int Month { get; }

    /// <summary>月内周序号（0..<see cref="ICalendar.WeeksPerMonth"/>-1）。</summary>
    public int WeekOfMonth { get; }

    /// <summary>当天小时（0..<see cref="ICalendar.HoursPerDay"/>-1）。</summary>
    public int Hour { get; }

    /// <summary>小时内分钟（0..59）。</summary>
    public int Minute { get; }

    /// <summary>季节下标（0 春 / 1 夏 / 2 秋 / 3 冬）。</summary>
    public int SeasonIndex { get; }

    /// <summary>当天已过的游戏秒数（0..<see cref="ICalendar.GameSecondsPerDay"/>-1）。</summary>
    public int SecondOfDay { get; }

    /// <summary>形如 <c>Y0 M1 W1 00:00</c> 的诊断文本（月份与周从 1 起显示）。</summary>
    public override string ToString() =>
        "Y" + Year.ToString(CultureInfo.InvariantCulture)
        + " M" + (Month + 1).ToString(CultureInfo.InvariantCulture)
        + " W" + (WeekOfMonth + 1).ToString(CultureInfo.InvariantCulture)
        + " " + Hour.ToString("00", CultureInfo.InvariantCulture)
        + ":" + Minute.ToString("00", CultureInfo.InvariantCulture);
}
