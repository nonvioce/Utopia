using Funfun.Sim.Ecs;

namespace Funfun.Sim.State;

/// <summary>周天气状态（单例）。</summary>
public struct WeatherState : IComponent
{
    /// <summary>上次结算到的绝对周序号；-1 表示从未结算。</summary>
    public long LastWeekIndex;

    /// <summary>本周天气句柄；-1 表示没有。</summary>
    public int WeatherHandle;

    /// <summary>本周灾害对应的天气句柄；-1 表示没有灾害。</summary>
    public int DisasterHandle;

    /// <summary>最近一次灾害的绝对周序号；-1 表示从未发生。</summary>
    public long LastDisasterWeek;

    /// <summary>最近一次灾害清掉的作物数。</summary>
    public int LastDisasterKills;
}

/// <summary>月度事件状态（单例）。</summary>
public struct EventState : IComponent
{
    /// <summary>上次结算到的月序号；-1 表示从未结算。</summary>
    public int LastEventMonth;

    /// <summary>最近一次触发的事件句柄；-1 表示从未触发。</summary>
    public int LastEventHandle;
}

/// <summary>月度财务结算记录（单例）。</summary>
public struct MonthlyFinance : IComponent
{
    /// <summary>上次结算到的月序号；-1 表示从未结算。</summary>
    public int LastSettledMonth;

    /// <summary>上次结算的工资总额。</summary>
    public long LastWages;

    /// <summary>上次结算的维护费总额。</summary>
    public long LastUpkeep;

    /// <summary>上次结算时因余额不足未扣的金额。</summary>
    public long LastUnpaid;

    /// <summary>上次结算前的余额。</summary>
    public long LastGoldBefore;

    /// <summary>上次结算后的余额。</summary>
    public long LastGoldAfter;
}
