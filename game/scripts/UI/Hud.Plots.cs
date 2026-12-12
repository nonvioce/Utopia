using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// Hud 的地块进阶操作部分：转发 InfoPanel 的复耕/撂荒/种植计划/指定工人意图。
/// 本文件只做信号中转与状态透出，命令由 Main 统一执行。
/// </summary>
public partial class Hud
{
    [Signal]
    public delegate void TillPlotRequestedEventHandler();

    [Signal]
    public delegate void FallowPlotRequestedEventHandler();

    [Signal]
    public delegate void SetPlotPlanRequestedEventHandler(string cropId, bool enabled);

    [Signal]
    public delegate void SetPreferredWorkerRequestedEventHandler(int workerId);

    public bool PlotTillEnabled => _infoPanel.TillEnabled;

    public bool PlotFallowEnabled => _infoPanel.FallowEnabled;

    public bool PlotPlanOpsEnabled => _infoPanel.PlanOpsEnabled;

    public bool PlotWorkerOpsEnabled => _infoPanel.WorkerOpsEnabled;

    public int PlotPlanItemCount => _infoPanel.PlanItemCount;

    public int PlotWorkerItemCount => _infoPanel.WorkerItemCount;

    public string PlotSelectedPlanCropId => _infoPanel.SelectedPlanCropId;

    public void PressTillPlot() => _infoPanel.PressTill();

    public void PressFallowPlot() => _infoPanel.PressFallow();

    public void SelectPlotPlan(string cropId) => _infoPanel.SelectPlan(cropId);

    public void SelectPreferredWorker(int workerId) => _infoPanel.SelectPreferredWorker(workerId);

    private void ReadyPlotOps()
    {
        _infoPanel.TillPlotRequested += () => EmitSignal(SignalName.TillPlotRequested);
        _infoPanel.FallowPlotRequested += () => EmitSignal(SignalName.FallowPlotRequested);
        _infoPanel.SetPlotPlanRequested += (cropId, enabled) =>
            EmitSignal(SignalName.SetPlotPlanRequested, cropId, enabled);
        _infoPanel.SetPreferredWorkerRequested += workerId =>
            EmitSignal(SignalName.SetPreferredWorkerRequested, workerId);
    }
}
