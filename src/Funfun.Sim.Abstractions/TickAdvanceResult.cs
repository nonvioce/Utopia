namespace Funfun.Sim;

/// <summary>
/// 一次 <see cref="ISimulation.Update"/> 的结果。
/// </summary>
public readonly struct TickAdvanceResult
{
    /// <summary>构造结果。</summary>
    public TickAdvanceResult(
        int ticksRun,
        long realElapsedMs,
        bool offline,
        bool clockRolledBack,
        long offlineTicks,
        int offlineMatured)
    {
        TicksRun = ticksRun;
        RealElapsedMs = realElapsedMs;
        Offline = offline;
        ClockRolledBack = clockRolledBack;
        OfflineTicks = offlineTicks;
        OfflineMatured = offlineMatured;
    }

    /// <summary>本次逐 tick 完整模拟的 tick 数；挂机结算或时钟回拨时为 0。</summary>
    public int TicksRun { get; }

    /// <summary>本次调用距上次调用经过的真实毫秒数（回拨时为负）。</summary>
    public long RealElapsedMs { get; }

    /// <summary>本次是否按挂机结算（只积分自然生长，不推进日历）。</summary>
    public bool Offline { get; }

    /// <summary>宿主时钟是否回拨超过容忍度；为 true 时本次没有推进任何 tick。</summary>
    public bool ClockRolledBack { get; }

    /// <summary>挂机结算折算出的 tick 数（已按封顶值截断）；非挂机时为 0。</summary>
    public long OfflineTicks { get; }

    /// <summary>挂机结算期间成熟的作物株数；非挂机时为 0。</summary>
    public int OfflineMatured { get; }
}
