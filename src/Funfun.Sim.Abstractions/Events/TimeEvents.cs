namespace Funfun.Sim.Events;

/// <summary>进入新的一天（同时也是新的一周）。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="DayIndex">绝对日序号。</param>
public readonly record struct DayStarted(long Tick, long Seq, long DayIndex) : ISimEvent;

/// <summary>进入新的一月。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="MonthIndex">绝对月序号。</param>
public readonly record struct MonthStarted(long Tick, long Seq, int MonthIndex) : ISimEvent;

/// <summary>进入新的一年。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="YearIndex">绝对年序号。</param>
public readonly record struct YearStarted(long Tick, long Seq, int YearIndex) : ISimEvent;

/// <summary>
/// 一次挂机结算完成：只积分了自然生长，日历没有推进。
/// </summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="OfflineTicks">折算出的 tick 数（已按封顶值截断）。</param>
/// <param name="Matured">期间成熟的作物株数。</param>
public readonly record struct OfflineSettled(long Tick, long Seq, long OfflineTicks, int Matured) : ISimEvent;

/// <summary>
/// 宿主时钟回拨超过容忍度：本次 <see cref="ISimulation.Update"/> 没有推进任何 tick。
/// </summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="RealElapsedMs">负的经过毫秒数。</param>
public readonly record struct ClockRolledBack(long Tick, long Seq, long RealElapsedMs) : ISimEvent;

/// <summary>模拟加速倍率改变。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Speed">新的倍率。</param>
public readonly record struct SpeedChanged(long Tick, long Seq, int Speed) : ISimEvent;
