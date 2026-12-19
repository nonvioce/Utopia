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

    /// <summary>加工作业新增/完成时立即重算建筑→作业映射，进度条不用等低频对账。</summary>
    public void RefreshJobs() => _buildings.RefreshJobs();

    /// <summary>建筑实体增删后补齐/归还节点；由 SimHost 的建造事件驱动。</summary>
    public void RefreshBuildings() => _buildings.Refresh();

    /// <summary>
    /// 买地成功后把新 Soil 实体补进地块层与拾取表；由 SimHost 的 LandPurchased 事件驱动。
    /// </summary>
    public void OnLandPurchased(int plotId)
    {
        if (_sim is null)
        {
            return;
        }

        var entity = new EntityId(plotId);
        if (!_view.TryGet(entity, out Soil _) || !_view.TryGet(entity, out GridPosition at))
        {
            return;
        }

        if (_cellToPlot.ContainsKey((at.X, at.Y)))
        {
            return;
        }

        _plots.AddPlot(entity, at, _sim, _view, CellSize);
        _cellToPlot[(at.X, at.Y)] = plotId;
        _crops.Refresh(plotId);
    }

    /// <summary>清障后重画山石层；岩块由内容表 + ObstacleState 决定，不新增实体。</summary>
    public void RefreshLandObstacles()
    {
        if (_sim is not null)
        {
            _landObstacles.Bind(_sim, _view, CellSize);
        }
    }

    /// <summary>道路变化后重建地形图块，并重算建造高亮（道路会改变可建造格）。</summary>
    public void RefreshRoads()
    {
        if (_sim is not null && _map is not null)
        {
            _terrain.Bind(_sim, _view, _map, CellSize);
        }

        _placement.Refresh();
    }

    public void BeginBuildingPlacement(string buildingId) => _placement.BeginBuilding(buildingId);

    public void BeginRoadPlacement() => _placement.BeginRoad();

    public void BeginDemolishPlacement() => _placement.BeginDemolish();

    public void BeginRemoveRoadPlacement() => _placement.BeginRemoveRoad();

    public void CancelPlacement() => _placement.Cancel();

    public void RefreshPlacement() => _placement.Refresh();

    /// <summary>鼠标悬停到某格：只更新放置高亮的预览，不执行命令。</summary>
    public void SetPlacementHover(int x, int y) => _placement.SetHoverCell(x, y);

    public void ClearPlacementHover() => _placement.ClearHover();

    /// <summary>演示/自测用：取离目标格最近的可落子格。</summary>
    public bool TryGetPlacementHighlightNear(int x, int y, out Vector2I cell) =>
        _placement.TryGetHighlightNear(x, y, out cell);

    /// <summary>动物实体增减（商店购买等）后立即补齐节点，不等 20 tick 对账。</summary>
    public void RefreshAnimals() => _animals.Refresh();

    public void OnVisitorArrived(int visitorId) => _visitors.OnVisitorArrived(visitorId);

    public void OnVisitorDeparted(int visitorId) => _visitors.OnVisitorDeparted(visitorId);
}
