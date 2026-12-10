namespace Funfun.Sim;

/// <summary>
/// 模拟层对外广播的一条事件：某件事在某个 tick 发生了。上层用它驱动表现（动画、音效、提示）。
/// </summary>
/// <remarks>
/// <para>每种事件是一个只读结构体，定义在 <c>Funfun.Sim.Events</c> 命名空间；上层用模式匹配取出具体类型。</para>
/// <para>事件只描述「发生了什么」，不携带面向玩家的文案；文案由上层按事件里的句柄与数值生成。</para>
/// <para>事件在产生时定型，携带的是当时的数值副本，之后不受世界继续演化的影响。</para>
/// </remarks>
public interface ISimEvent
{
    /// <summary>事件发生时的绝对 tick。</summary>
    long Tick { get; }

    /// <summary>
    /// 事件的全局序号：从 1 起单调递增，与事件日志共用同一个计数器，同一 tick 内按产生顺序递增。
    /// 上层可用它去重、排序或发现缺口。
    /// </summary>
    long Seq { get; }
}
