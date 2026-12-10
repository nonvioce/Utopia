using Funfun.Sim.Ecs;

namespace Funfun.Sim.Commands;

/// <summary>
/// 在一块空地上手动播种。扣种子费；工人自动播种走 tick 内的工人系统，不经过这条命令。
/// </summary>
/// <param name="Plot">目标地块（带 <see cref="State.Soil"/> 的实体）。</param>
/// <param name="CropId">作物 id。</param>
/// <remarks>
/// 成功：<see cref="CommandResult.GoldDelta"/> = -种子费，<see cref="CommandResult.Entity"/> = 地块。
/// 失败：<see cref="CommandError.NotAPlot"/>、<see cref="CommandError.PlotFallowed"/>、
/// <see cref="CommandError.PlotOccupied"/>、<see cref="CommandError.PlotClaimed"/>、
/// <see cref="CommandError.CropNotPlantable"/>、<see cref="CommandError.SeasonNotAllowed"/>、
/// <see cref="CommandError.CropLocked"/>、<see cref="CommandError.InsufficientGold"/>、
/// <see cref="CommandError.UnknownContent"/>。
/// </remarks>
public sealed record PlantCrop(EntityId Plot, string CropId) : ICommand;

/// <summary>
/// 给地块上的作物浇水：把浇水窗口刷新为「现在 .. 现在 + 窗口时长」。
/// </summary>
/// <param name="Plot">目标地块。</param>
/// <remarks>
/// 成功：<see cref="CommandResult.Entity"/> = 地块。窗口时长 = <c>water_window_ticks</c> ×（1 + 技能加成）。
/// 失败：<see cref="CommandError.NotAPlot"/>、<see cref="CommandError.NoCrop"/>。
/// </remarks>
public sealed record WaterPlot(EntityId Plot) : ICommand;

/// <summary>
/// 手动收获一株成熟作物，货物直接入仓（不经车辆）。
/// </summary>
/// <param name="Plot">目标地块。</param>
/// <remarks>
/// 成功：<see cref="CommandResult.Amount"/> = 收获单位数，<see cref="CommandResult.Entity"/> = 地块。
/// 产量、品质与冻结加价按 <see cref="Rules.ICropRules"/> 的预估公式结算，与工人收获同一套公式。
/// 连作作物收获后回到第 0 阶段；达到 <c>max_harvests</c> 的作物收获后移除。
/// 失败：<see cref="CommandError.NotAPlot"/>、<see cref="CommandError.NoCrop"/>、
/// <see cref="CommandError.CropNotMature"/>、<see cref="CommandError.PlotClaimed"/>（工人正在这块地上作业）。
/// </remarks>
public sealed record HarvestPlot(EntityId Plot) : ICommand;

/// <summary>
/// 复耕一块撂荒的地块，扣开垦费。
/// </summary>
/// <param name="Plot">目标地块。</param>
/// <remarks>
/// 成功：<see cref="CommandResult.GoldDelta"/> = -开垦费。
/// 失败：<see cref="CommandError.NotAPlot"/>、<see cref="CommandError.PlotNotFallowed"/>、
/// <see cref="CommandError.InsufficientGold"/>。
/// </remarks>
public sealed record TillPlot(EntityId Plot) : ICommand;

/// <summary>
/// 让一块地进入撂荒：撂荒期间不接活、不可播种。
/// </summary>
/// <param name="Plot">目标地块。</param>
/// <remarks>
/// 失败：<see cref="CommandError.NotAPlot"/>、<see cref="CommandError.PlotFallowed"/>、
/// <see cref="CommandError.PlotOccupied"/>（地里有作物）、<see cref="CommandError.PlotClaimed"/>。
/// </remarks>
public sealed record FallowPlot(EntityId Plot) : ICommand;

/// <summary>
/// 设置地块的种植计划：工人找活时按计划播种。
/// </summary>
/// <param name="Plot">目标地块。</param>
/// <param name="CropId">计划播种的作物 id；<paramref name="Enabled"/> 为 false 时可忽略。</param>
/// <param name="Enabled">是否启用计划。</param>
/// <remarks>
/// 失败：<see cref="CommandError.NotAPlot"/>、<see cref="CommandError.UnknownContent"/>。
/// </remarks>
public sealed record SetPlotPlan(EntityId Plot, string CropId, bool Enabled) : ICommand;

/// <summary>
/// 指定负责某块地的工人；传 <see cref="EntityId.None"/> 表示不限定。
/// </summary>
/// <param name="Plot">目标地块。</param>
/// <param name="Worker">工人实体，或 <see cref="EntityId.None"/>。</param>
/// <remarks>
/// 失败：<see cref="CommandError.NotAPlot"/>、<see cref="CommandError.NotAWorker"/>。
/// </remarks>
public sealed record SetPreferredWorker(EntityId Plot, EntityId Worker) : ICommand;
