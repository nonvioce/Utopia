namespace Funfun.Sim.Content;

/// <summary>
/// 新档配置（<c>new_game.json</c>）：模拟层按它创建新档的初始状态。
/// </summary>
/// <remarks>
/// 初始地块来自 <see cref="MapDef.Plots"/> 里 <see cref="PlotUnlock.Initial"/> 类槽位，
/// 初始道路来自 <see cref="MapDef.InitialRoads"/>，初始道具来自各道具的 <see cref="ItemDef.Have"/>，
/// 默认解锁的执照来自 <see cref="LicenseDef.UnlockedByDefault"/>。这张表只放数据里没有的项。
/// </remarks>
public sealed record NewGameDef
{
    /// <summary>初始金币。</summary>
    public long Gold { get; init; }

    /// <summary>开局自带的工人模板 id（免费雇用）。</summary>
    public IReadOnlyList<string> Workers { get; init; } = [];

    /// <summary>开局已拥有的技能 id。</summary>
    public IReadOnlyList<string> Skills { get; init; } = [];
}
