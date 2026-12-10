using Funfun.Sim.Content;
using Funfun.Sim.Time;

namespace Funfun.Game.DevSim;

/// <summary>dev-only 日历：按 <see cref="TimeDef"/> 的默认参数换算 tick。</summary>
public sealed class DevCalendar : ICalendar
{
    private readonly TimeDef _time;

    public DevCalendar(TimeDef time)
    {
        _time = time;
        TicksPerHour = time.TicksPerDay / time.HoursPerDay;
        TicksPerMonth = time.TicksPerDay * time.WeeksPerMonth;
        TicksPerYear = TicksPerMonth * time.MonthsPerYear;
        GameSecondsPerDay = time.GameSecondsPerTick * time.TicksPerDay;
    }

    public int RealMsPerTick => _time.RealMsPerTick;

    public int GameSecondsPerTick => _time.GameSecondsPerTick;

    public int TicksPerHour { get; }

    public int TicksPerDay => _time.TicksPerDay;

    public int TicksPerWeek => _time.TicksPerDay;

    public int TicksPerMonth { get; }

    public int TicksPerYear { get; }

    public int HoursPerDay => _time.HoursPerDay;

    public int WeeksPerMonth => _time.WeeksPerMonth;

    public int MonthsPerYear => _time.MonthsPerYear;

    public int GameSecondsPerDay { get; }

    public int NightStartHour => _time.NightStartHour;

    public int NightEndHour => _time.NightEndHour;

    public GameDate Resolve(long tick)
    {
        if (tick < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(tick));
        }

        int hour = (int)((tick % TicksPerDay) / TicksPerHour);
        int minute = (int)(((tick % TicksPerHour) * 60) / TicksPerHour);
        int year = (int)(tick / TicksPerYear);
        int month = (int)((tick % TicksPerYear) / TicksPerMonth);
        int week = (int)((tick % TicksPerMonth) / TicksPerDay);
        int season = SeasonOfMonth(month);
        int secondOfDay = (int)((tick % TicksPerDay) * GameSecondsPerTick);
        return new GameDate(tick, year, month, week, hour, minute, season, secondOfDay);
    }

    public long DayIndex(long tick) => tick / TicksPerDay;

    public long WeekIndex(long tick) => tick / TicksPerWeek;

    public long MonthIndex(long tick) => tick / TicksPerMonth;

    public long YearIndex(long tick) => tick / TicksPerYear;

    public int HourOfDay(long tick) => (int)((tick % TicksPerDay) / TicksPerHour);

    public int SeasonOfMonth(int month) => month * 4 / MonthsPerYear;

    public int WeatherSlot(long tick)
    {
        int month = (int)((tick % TicksPerYear) / TicksPerMonth);
        int week = (int)((tick % TicksPerMonth) / TicksPerDay);
        return month * WeeksPerMonth + week;
    }

    public long TicksFromRealMs(long realMs) => realMs < 0 ? 0 : realMs / RealMsPerTick;

    public bool IsHourBoundary(long tick) => tick % TicksPerHour == 0;

    public bool IsDayBoundary(long tick) => tick % TicksPerDay == 0;

    public bool IsMonthBoundary(long tick) => tick % TicksPerMonth == 0;

    public bool IsYearBoundary(long tick) => tick % TicksPerYear == 0;

    public bool CrossesHour(long fromTick, long toTick) => toTick > fromTick && toTick / TicksPerHour > fromTick / TicksPerHour;

    public bool CrossesDay(long fromTick, long toTick) => toTick > fromTick && toTick / TicksPerDay > fromTick / TicksPerDay;

    public bool CrossesMonth(long fromTick, long toTick) => toTick > fromTick && toTick / TicksPerMonth > fromTick / TicksPerMonth;

    public bool CrossesSeason(long fromTick, long toTick)
    {
        int fromMonth = (int)((fromTick % TicksPerYear) / TicksPerMonth);
        int toMonth = (int)((toTick % TicksPerYear) / TicksPerMonth);
        return SeasonOfMonth(fromMonth) != SeasonOfMonth(toMonth);
    }

    public bool IsNight(long tick)
    {
        int hour = HourOfDay(tick);
        return hour >= NightStartHour || hour < NightEndHour;
    }
}
