namespace Funfun.Sim;

/// <summary>读档结果。失败时 <see cref="IsSuccess"/> 为 false，不抛异常。</summary>
public sealed class SimulationLoadResult
{
    /// <summary>构造结果。</summary>
    public SimulationLoadResult(
        ISimulation? simulation,
        SaveError error,
        string message,
        IReadOnlyList<string> warnings,
        TickAdvanceResult catchUp)
    {
        Simulation = simulation;
        Error = error;
        Message = message;
        Warnings = warnings;
        CatchUp = catchUp;
    }

    /// <summary>读档成功时的模拟实例；失败时为 null。</summary>
    public ISimulation? Simulation { get; }

    /// <summary>是否读档成功。</summary>
    public bool IsSuccess => Simulation is not null;

    /// <summary>失败类别；成功时为 <see cref="SaveError.None"/>。</summary>
    public SaveError Error { get; }

    /// <summary>面向开发者的诊断文本，不面向玩家。</summary>
    public string Message { get; }

    /// <summary>
    /// 读档成功但有偏差时的提示：例如存档里的 mod 组件已不存在、某个 mod 系统被禁用。
    /// 读档失败时为空。
    /// </summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>
    /// 读档时按「存档时刻 → 当前真实时间」做的追赶结算结果：离开得够久就是一次挂机结算，否则是逐 tick 模拟。
    /// 读档失败时为默认值。
    /// </summary>
    public TickAdvanceResult CatchUp { get; }
}
