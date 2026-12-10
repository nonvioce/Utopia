namespace Funfun.Sim.Content;

/// <summary>
/// 全局常量（<c>constants.json</c>）。只放「一局里不变、但设计师会调」的数值；
/// 各系统的调参常量在 <see cref="TuningDef"/>。
/// </summary>
public sealed record ConstantsDef
{
    /// <summary>基础住房容量（默认 2）。</summary>
    public int BaseHousing { get; init; } = 2;

    /// <summary>复耕一块撂荒地块的费用（默认 20）。</summary>
    public long TillCost { get; init; } = 20;

    /// <summary>铺一段路的费用（默认 10）。</summary>
    public long RoadCost { get; init; } = 10;

    /// <summary>拆一段路的费用（默认 0；原实现取自道路模型的数据）。</summary>
    public long RoadRemovalCost { get; init; }

    /// <summary>品质 0..4 的售价倍率（万分比），必须 5 项且第 0 项为 10000。</summary>
    public IReadOnlyList<int> QualityPriceBp { get; init; } = [10000, 10500, 11000, 12000, 13500];

    /// <summary>新播种作物的初始水分。</summary>
    public int InitialWater { get; init; }

    /// <summary>作物水分下限。</summary>
    public int WaterMin { get; init; }

    /// <summary>作物水分上限。</summary>
    public int WaterMax { get; init; }

    /// <summary>浇水窗口内的生长倍率（万分比，必须大于 0）。</summary>
    public int WaterBonusBp { get; init; }

    /// <summary>浇水窗口时长（tick）。</summary>
    public int WaterWindowTicks { get; init; }

    /// <summary>水分结算模式。</summary>
    public WaterMode WaterMode { get; init; } = WaterMode.Hourly;

    /// <summary>
    /// 两次水分结算之间的 tick 数（默认 72000，相当于默认时间参数下的现实 1 小时）。
    /// 只在 <see cref="WaterMode.Hourly"/> 下使用。
    /// </summary>
    public int WaterSettleTicks { get; init; } = 72000;

    /// <summary>连续干旱多少 tick 后作物死亡。</summary>
    public int DryDeathTicks { get; init; }

    /// <summary>连续涝害多少 tick 后作物死亡。</summary>
    public int FloodDeathTicks { get; init; }

    /// <summary>
    /// 挂机阈值（真实毫秒，默认 5 分钟）：一次 <see cref="ISimulation.Update"/> 累积的未消化时间
    /// 达到它时改为挂机结算。
    /// </summary>
    public long OfflineThresholdMs { get; init; } = 300_000;

    /// <summary>挂机结算最多折算的 tick 数（默认 576000，相当于默认时间参数下的现实 8 小时）。</summary>
    public long OfflineCapTicks { get; init; } = 576_000;

    /// <summary>宿主时钟回拨容忍度（真实毫秒，默认 5 分钟）：回拨不超过它时本次不推进。</summary>
    public long ClockRollbackToleranceMs { get; init; } = 300_000;
}
