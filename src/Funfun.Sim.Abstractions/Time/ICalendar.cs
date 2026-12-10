namespace Funfun.Sim.Time;

/// <summary>
/// 游戏日历：把绝对 tick 解析成年/月/周/时:分/季节，并提供边界判定。
/// 全部参数来自 <c>time.json</c>；0 tick = 第 0 年 1 月第 0 周 00:00。
/// </summary>
/// <remarks>
/// 「周」等于一个 24 小时日循环（<see cref="TicksPerWeek"/> == <see cref="TicksPerDay"/>），
/// 不是现实七天。日历只认 tick；真实时间只通过 <see cref="TicksFromRealMs"/> 换算成 tick 数。
/// </remarks>
public interface ICalendar
{
    /// <summary>一个 tick 对应的真实毫秒数（由 <c>time.real_ms_per_tick</c> 决定）。</summary>
    int RealMsPerTick { get; }

    /// <summary>一个 tick 推进的游戏秒数（只用于显示与文案）。</summary>
    int GameSecondsPerTick { get; }

    /// <summary>一小时的 tick 数（<see cref="TicksPerDay"/> / <see cref="HoursPerDay"/>）。</summary>
    int TicksPerHour { get; }

    /// <summary>一天的 tick 数。</summary>
    int TicksPerDay { get; }

    /// <summary>一周的 tick 数（等于 <see cref="TicksPerDay"/>）。</summary>
    int TicksPerWeek { get; }

    /// <summary>一月的 tick 数。</summary>
    int TicksPerMonth { get; }

    /// <summary>一年的 tick 数。</summary>
    int TicksPerYear { get; }

    /// <summary>一天的小时数。</summary>
    int HoursPerDay { get; }

    /// <summary>一月的周数。</summary>
    int WeeksPerMonth { get; }

    /// <summary>一年的月数。</summary>
    int MonthsPerYear { get; }

    /// <summary>一天的游戏秒数。</summary>
    int GameSecondsPerDay { get; }

    /// <summary>夜晚开始小时（只供表现层使用）。</summary>
    int NightStartHour { get; }

    /// <summary>夜晚结束小时（只供表现层使用）。</summary>
    int NightEndHour { get; }

    /// <summary>把绝对 tick 解析成日历；tick 为负时抛 <see cref="ArgumentOutOfRangeException"/>。</summary>
    GameDate Resolve(long tick);

    /// <summary>绝对日序号（tick / <see cref="TicksPerDay"/>）。</summary>
    long DayIndex(long tick);

    /// <summary>绝对周序号（tick / <see cref="TicksPerWeek"/>）。</summary>
    long WeekIndex(long tick);

    /// <summary>绝对月序号（tick / <see cref="TicksPerMonth"/>）。</summary>
    long MonthIndex(long tick);

    /// <summary>绝对年序号（tick / <see cref="TicksPerYear"/>）。</summary>
    long YearIndex(long tick);

    /// <summary>当天的小时（0..<see cref="HoursPerDay"/>-1）。</summary>
    int HourOfDay(long tick);

    /// <summary>月份对应的季节下标（0 春 / 1 夏 / 2 秋 / 3 冬）。</summary>
    int SeasonOfMonth(int month);

    /// <summary>天气硬表槽位：<c>month * weeks_per_month + weekOfMonth</c>。</summary>
    int WeatherSlot(long tick);

    /// <summary>把真实毫秒换算成 tick 数（向下取整，负数按 0 计）。</summary>
    long TicksFromRealMs(long realMs);

    /// <summary>该 tick 是否恰好是整点边界。</summary>
    bool IsHourBoundary(long tick);

    /// <summary>该 tick 是否恰好是日/周边界。</summary>
    bool IsDayBoundary(long tick);

    /// <summary>该 tick 是否恰好是月边界。</summary>
    bool IsMonthBoundary(long tick);

    /// <summary>该 tick 是否恰好是年边界。</summary>
    bool IsYearBoundary(long tick);

    /// <summary>两个 tick 之间是否跨过小时边界。</summary>
    bool CrossesHour(long fromTick, long toTick);

    /// <summary>两个 tick 之间是否跨过日/周边界。</summary>
    bool CrossesDay(long fromTick, long toTick);

    /// <summary>两个 tick 之间是否跨过月边界。</summary>
    bool CrossesMonth(long fromTick, long toTick);

    /// <summary>两个 tick 之间是否跨过季节边界。</summary>
    bool CrossesSeason(long fromTick, long toTick);

    /// <summary>该 tick 是否处于夜晚（只供表现层使用）。</summary>
    bool IsNight(long tick);
}
