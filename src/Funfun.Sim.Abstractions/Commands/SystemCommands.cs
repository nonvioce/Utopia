namespace Funfun.Sim.Commands;

/// <summary>
/// 设置模拟加速倍率。合法档位来自 <c>time.json</c> 的 <c>speed_multipliers</c>。
/// </summary>
/// <param name="Speed">加速倍率。</param>
/// <remarks>
/// 失败：<see cref="CommandError.InvalidSpeed"/>。
/// </remarks>
public sealed record SetSpeed(int Speed) : ICommand;

/// <summary>
/// 直接增减金币（系统与调试入口）。
/// </summary>
/// <param name="Amount">金额；正数为收入，负数为支出，0 无效。</param>
/// <remarks>
/// 失败：<see cref="CommandError.InvalidArgument"/>。
/// </remarks>
public sealed record GrantGold(long Amount) : ICommand;

/// <summary>
/// 排期一条延迟事件。
/// </summary>
/// <param name="DelayedEventId">延迟事件 id。</param>
/// <param name="DelayTicks">延迟 tick 数；负数表示用定义里的 <c>wait_ticks</c>，0 表示下一个 tick 触发。</param>
/// <remarks>
/// 成功：<see cref="CommandResult.Entity"/> = 排期记录实体。
/// 失败：<see cref="CommandError.UnknownContent"/>。
/// </remarks>
public sealed record ScheduleDelayedEvent(string DelayedEventId, long DelayTicks = -1) : ICommand;

/// <summary>
/// 追加一条事件日志（系统与调试入口；正常玩法的日志由模拟层按 <c>event_log.json</c> 的触发器自动追加）。
/// </summary>
/// <param name="LogId">事件日志模板 id。</param>
/// <param name="Value">模板里数值占位符的值。</param>
/// <remarks>
/// 失败：<see cref="CommandError.UnknownContent"/>。
/// </remarks>
public sealed record AppendEventLog(string LogId, long Value = 0) : ICommand;
