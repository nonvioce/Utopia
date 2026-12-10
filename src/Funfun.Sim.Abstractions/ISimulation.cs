using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Rules;
using Funfun.Sim.Time;

namespace Funfun.Sim;

/// <summary>
/// 模拟层门面：上层只通过它读写游戏。上层负责渲染，模拟层保证游戏完整。
/// </summary>
/// <remarks>
/// <para>时间：模拟层自己持有 tick 主循环。宿主每个渲染帧调用 <see cref="Update"/>，
/// 传入真实时间（Unix 毫秒）；模拟层把它换算成 tick 数并推进。真实时间从不写进游戏状态。</para>
/// <para>命令：<see cref="Execute"/> 立即生效并返回结果；预期内的失败用错误码表达，不抛异常。
/// <see cref="Validate"/> 做同样的检查但不改动世界，供界面预检（按钮可用性）。</para>
/// <para>事件：<see cref="DrainEvents"/> 取走自上次调用以来产生的事件，顺序确定。</para>
/// <para>线程：同一个实例不可并发调用；全部方法都在调用方线程上同步执行。</para>
/// </remarks>
public interface ISimulation
{
    /// <summary>本实例实现的契约版本。</summary>
    SimApiVersion ApiVersion { get; }

    /// <summary>只读世界视图：组件查询与 mod 动态组件查询。</summary>
    IWorldView World { get; }

    /// <summary>本局使用的全部内容表（已合并 mod 与补丁）。</summary>
    IContent Content { get; }

    /// <summary>本局使用的日历。</summary>
    ICalendar Calendar { get; }

    /// <summary>只读规则查询：售价、产量、生长、解锁、排名等派生值。</summary>
    IRules Rules { get; }

    /// <summary>当前绝对 tick（从新档 0 开始，只统计在线模拟的 tick）。</summary>
    long Tick { get; }

    /// <summary>当前 tick 解析出的游戏日历。</summary>
    GameDate Date { get; }

    /// <summary>当前加速倍率（1 表示不加速）。</summary>
    int Speed { get; }

    /// <summary>是否处于暂停。暂停不是游戏状态，不进存档。</summary>
    bool IsPaused { get; }

    /// <summary>
    /// 暂停或恢复。暂停期间 <see cref="Update"/> 只把真实时间锚点前移，不推进 tick、不触发挂机结算；
    /// 暂停前未消化的时间作废。
    /// </summary>
    void SetPaused(bool paused);

    /// <summary>运行期被禁用的 mod 系统及原因（按发生顺序）。</summary>
    IReadOnlyList<ModSystemFailure> ModSystemFailures { get; }

    /// <summary>
    /// 按真实时间推进。返回本次实际推进的 tick 数与挂机结算结果。
    /// </summary>
    /// <param name="realNowUnixMs">宿主当前真实时间（Unix 毫秒，UTC）。</param>
    /// <remarks>
    /// <para>未消化的时间累积到下一次调用。单次最多推进 <c>tuning.offline.max_ticks_per_update</c> 个 tick，
    /// 超出部分留到下一次，不会丢也不会重复。</para>
    /// <para>累积的未消化时间达到 <c>constants.offline_threshold_ms</c> 时改为挂机结算：只积分自然生长，
    /// 不结算水分、天气、灾害与收益，不推进日历，折算 tick 数受 <c>constants.offline_cap_ticks</c> 封顶。</para>
    /// <para>真实时间早于锚点时本次不推进：回拨超过 <c>constants.clock_rollback_tolerance_ms</c> 时
    /// <see cref="TickAdvanceResult.ClockRolledBack"/> 为 true 并产生事件，否则静默跳过。</para>
    /// </remarks>
    TickAdvanceResult Update(long realNowUnixMs);

    /// <summary>同步推进指定个数的 tick（测试、回放与宿主主动快进使用）；不经过真实时间换算。</summary>
    /// <exception cref="ArgumentOutOfRangeException">ticks 为负。</exception>
    void Step(int ticks = 1);

    /// <summary>执行命令。预期内的失败返回 <see cref="CommandResult.IsSuccess"/> = false。</summary>
    /// <exception cref="ArgumentNullException">command 为 null。</exception>
    CommandResult Execute(ICommand command);

    /// <summary>预检命令：与 <see cref="Execute"/> 同样的判定，但不改动世界、不产生事件。</summary>
    /// <exception cref="ArgumentNullException">command 为 null。</exception>
    CommandResult Validate(ICommand command);

    /// <summary>取走自上次调用以来产生的全部事件（按发生顺序）；调用后队列为空。</summary>
    IReadOnlyList<ISimEvent> DrainEvents();

    /// <summary>把完整游戏状态编码成存档文本（不含文件 IO）。</summary>
    string Save();

    /// <summary>生成覆盖全部组件的规范快照与指纹（确定性校验与回放使用）。</summary>
    Snapshot CaptureSnapshot();
}

/// <summary>一条被禁用的 mod 系统记录。</summary>
public sealed class ModSystemFailure
{
    /// <summary>构造记录。</summary>
    public ModSystemFailure(string systemId, string reason, long tick)
    {
        SystemId = systemId;
        Reason = reason;
        Tick = tick;
    }

    /// <summary>mod 系统 id（<c>&lt;modId&gt;:&lt;name&gt;</c>）。</summary>
    public string SystemId { get; }

    /// <summary>禁用原因（诊断文本，不面向玩家）。</summary>
    public string Reason { get; }

    /// <summary>被禁用的 tick。</summary>
    public long Tick { get; }
}
