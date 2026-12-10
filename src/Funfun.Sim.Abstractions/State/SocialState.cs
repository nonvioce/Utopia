using Funfun.Sim.Ecs;

namespace Funfun.Sim.State;

/// <summary>交货订单阶段。</summary>
public enum DeliveryPhase
{
    /// <summary>没有订单。</summary>
    None = 0,

    /// <summary>待交货。</summary>
    Available = 1,

    /// <summary>已交货。</summary>
    Fulfilled = 2,

    /// <summary>已过期。</summary>
    Expired = 3,
}

/// <summary>当前的顾客订单（单例）。</summary>
public struct DeliveryOrder : IComponent
{
    /// <summary>顾客句柄；-1 表示没有订单。</summary>
    public int CustomerHandle;

    /// <summary>订单所属的游戏日序号；-1 表示还没有生成过订单。</summary>
    public long DayIndex;

    /// <summary>阶段。</summary>
    public DeliveryPhase Phase;

    /// <summary>需求数量。</summary>
    public int Required;

    /// <summary>交货所得金币。</summary>
    public long PaidGold;
}

/// <summary>一位在园的游客。</summary>
public struct Visitor : IComponent
{
    /// <summary>当天的到访序号。</summary>
    public int VisitorIndex;

    /// <summary>入园 tick。</summary>
    public long ArrivedTick;

    /// <summary>离园 tick。</summary>
    public long LeaveTick;

    /// <summary>本次消费金额。</summary>
    public long SpentGold;

    /// <summary>买走的作物句柄；-1 表示没有买。</summary>
    public int GoodsCropHandle;

    /// <summary>买走的单位数。</summary>
    public int GoodsUnits;

    /// <summary>所在列。</summary>
    public int GridX;

    /// <summary>所在行。</summary>
    public int GridY;

    /// <summary>队列位置。</summary>
    public int QueueIndex;

    /// <summary>入园时的满意度（0..100）。</summary>
    public int Satisfaction;
}

/// <summary>游客统计（单例）。</summary>
public struct VisitorState : IComponent
{
    /// <summary>上次推进到的游戏日序号；-1 表示从未推进。</summary>
    public long LastSeenDay;

    /// <summary>上次开园的游戏日序号；-1 表示从未开园。</summary>
    public long LastArrivalDay;

    /// <summary>今日到访人数。</summary>
    public int TodayArrivals;

    /// <summary>今日消费金额。</summary>
    public long TodaySpent;

    /// <summary>累计到访人次。</summary>
    public long TotalArrivals;

    /// <summary>累计消费金额。</summary>
    public long TotalSpent;

    /// <summary>满意度样本数。</summary>
    public int SatisfactionSamples;

    /// <summary>满意度样本合计。</summary>
    public long TotalSatisfaction;
}

/// <summary>观光门票结算状态（单例）。</summary>
public struct TourismState : IComponent
{
    /// <summary>上次结算门票的月序号；-1 表示从未结算。</summary>
    public int LastPaidMonth;
}

/// <summary>事件日志的一条记录。</summary>
public struct EventLogEntry : IComponent
{
    /// <summary>日志模板句柄。</summary>
    public int LogHandle;

    /// <summary>写入时的游戏日序号。</summary>
    public long DayIndex;

    /// <summary>全局序号（越大越新）。</summary>
    public long Seq;

    /// <summary>模板里的数值占位。</summary>
    public long Value;
}

/// <summary>一条已排期的延迟事件。</summary>
public struct DelayedEventState : IComponent
{
    /// <summary>延迟事件句柄。</summary>
    public int DelayHandle;

    /// <summary>触发 tick。</summary>
    public long FireTick;
}
