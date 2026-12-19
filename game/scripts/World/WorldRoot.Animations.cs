using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Input;
using Funfun.Game.Sim;
using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 世界根：绑定期建立实体 id→节点映射，之后只按事件与低频对账做增量刷新。
/// 同时是世界动画的帧协调点：推进作物弹跳/成熟闪、动物气泡与短命特效池。
/// </summary>
public partial class WorldRoot : Node2D
{

    public void RefreshPlot(int plotId)
    {
        _plots.Refresh(plotId);
        _crops.Refresh(plotId);
    }

    // —— 第 60 批：事件驱动的世界动画入口（Main.Wiring 转发）——

    /// <summary>作物阶段切换：启动 0.12s 弹跳；减少动效时不启动。</summary>
    public bool OnCropStageChanged(int plotId) => _crops?.StartStageBounce(plotId) ?? false;

    /// <summary>作物成熟：启动一次淡金闪；同一作物只触发一次。</summary>
    public bool OnCropMatured(int plotId) => _crops?.StartMatureFlash(plotId) ?? false;

    /// <summary>收获：在格中心生成 4–6 粒像素粒子与「+N」数量飘字。</summary>
    public bool OnCropHarvested(int plotId, int units)
    {
        if (_fx is null || _sim is null || _view is null || UiMotion.ReducedMotion)
        {
            return false;
        }

        var entity = new EntityId(plotId);
        if (!_view.TryGet(entity, out GridPosition at))
        {
            return false;
        }

        var center = new Vector2((at.X + 0.5f) * CellSize, (at.Y + 0.5f) * CellSize);
        return _fx.SpawnHarvest(center, units, plotId);
    }

    /// <summary>动物产出：对同模板动物显示 0.8s 头顶图标气泡。</summary>
    public bool OnAnimalProduced(int animalHandle, int cropHandle, int units) =>
        (_animals?.ShowProduction(animalHandle, cropHandle, units) ?? 0) > 0;

    /// <summary>建筑落地/拆除：占地底边中点烟尘 + 请求轻微屏幕震动。</summary>
    public void OnBuildingPlaced(int buildingHandle, int x, int y)
    {
        PlayBuildingDust(buildingHandle, x, y);
        EmitSignal(SignalName.ScreenShakeRequested, BuildingShakeAmplitude, BuildingShakeDuration);
    }

    public void OnBuildingDemolished(int buildingHandle, int x, int y)
    {
        PlayBuildingDust(buildingHandle, x, y);
        EmitSignal(SignalName.ScreenShakeRequested, BuildingShakeAmplitude, BuildingShakeDuration);
    }

    private bool PlayBuildingDust(int buildingHandle, int x, int y)
    {
        if (_fx is null || _sim is null || UiMotion.ReducedMotion
            || !_sim.Content.Buildings.Contains(buildingHandle))
        {
            return false;
        }

        BuildingDef definition = _sim.Content.Buildings[buildingHandle];
        var groundCenter = new Vector2(
            (x + definition.WidthCells * 0.5f) * CellSize,
            (y + definition.HeightCells) * CellSize);
        return _fx.SpawnDust(groundCenter, definition.WidthCells * CellSize);
    }

    /// <summary>地块四角框当前颜色；只给表现层自测读取，不参与任何规则计算。</summary>
    public Color PlotCornerColor(int plotId) => _plots?.CornerColorOf(plotId) ?? Colors.Transparent;

    /// <summary>某地块计划图标是否可见；smoke 只读断言。</summary>
    public bool PlotPlanMarkVisible(int plotId) => _plots?.PlanMarkVisibleOf(plotId) ?? false;

    /// <summary>某地块计划图标上的工人金点是否可见；smoke 只读断言。</summary>
    public bool PlotPlanWorkerDotVisible(int plotId) =>
        _plots?.PlanMarkWorkerDotVisibleOf(plotId) ?? false;
}
