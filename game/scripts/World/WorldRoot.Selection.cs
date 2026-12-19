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

    /// <summary>
    /// 按格拾取实体：动物/工人（单格，小体积）→ 建筑（多格占地）→ 地块。
    /// 只做命中判断，不改变选中态，也不调任何命令。
    /// </summary>
    public WorldPick PickCell(int x, int y)
    {
        if (_sim is null)
        {
            return WorldPick.None;
        }

        // 小体积实体优先：它们只占一格，却被多格建筑/地块覆盖时应该先被点到。
        IReadOnlyList<EntityId> gathering = _view.EntitiesWith<GatherNode>();
        for (int i = 0; i < gathering.Count; i++)
        {
            GatherNode node = _view.Get<GatherNode>(gathering[i]);
            if (_sim.Content.GatheringNodes.Contains(node.NodeHandle)
                && _sim.Content.GatheringNodes[node.NodeHandle] is GatheringNodeDef definition
                && definition.X == x
                && definition.Y == y)
            {
                return new WorldPick(gathering[i].Value, WorldPickKind.GatheringNode);
            }
        }

        IReadOnlyList<EntityId> vehicles = _view.EntitiesWith<Vehicle>();
        for (int i = 0; i < vehicles.Count; i++)
        {
            Vehicle vehicle = _view.Get<Vehicle>(vehicles[i]);
            if (vehicle.GridX == x && vehicle.GridY == y)
            {
                return new WorldPick(vehicles[i].Value, WorldPickKind.Vehicle);
            }
        }

        IReadOnlyList<EntityId> animals = _view.EntitiesWith<Animal, GridPosition>();
        for (int i = 0; i < animals.Count; i++)
        {
            GridPosition at = _view.Get<GridPosition>(animals[i]);
            if (at.X == x && at.Y == y)
            {
                return new WorldPick(animals[i].Value, WorldPickKind.Animal);
            }
        }

        IReadOnlyList<EntityId> workers = _view.EntitiesWith<Worker>();
        for (int i = 0; i < workers.Count; i++)
        {
            Worker worker = _view.Get<Worker>(workers[i]);
            if (worker.GridX == x && worker.GridY == y)
            {
                return new WorldPick(workers[i].Value, WorldPickKind.Worker);
            }
        }

        // 建筑多格：用内容表的占地宽高 + 原点格判断命中，不重复维护占格表。
        IReadOnlyList<EntityId> buildings = _view.EntitiesWith<Building, GridPosition>();
        for (int i = 0; i < buildings.Count; i++)
        {
            Building building = _view.Get<Building>(buildings[i]);
            if (!_sim.Content.Buildings.Contains(building.BuildingHandle))
            {
                continue;
            }

            BuildingDef definition = _sim.Content.Buildings[building.BuildingHandle];
            GridPosition at = _view.Get<GridPosition>(buildings[i]);
            if (x >= at.X && x < at.X + definition.WidthCells
                && y >= at.Y && y < at.Y + definition.HeightCells)
            {
                return new WorldPick(buildings[i].Value, WorldPickKind.Building);
            }
        }

        if (_cellToPlot.TryGetValue((x, y), out int plotId))
        {
            return new WorldPick(plotId, WorldPickKind.Plot);
        }

        return WorldPick.None;
    }

    public void SelectCell(int x, int y)
    {
        WorldPick pick = PickCell(x, y);
        switch (pick.Kind)
        {
            case WorldPickKind.Animal:
                SelectAnimal(pick.EntityId);
                break;

            case WorldPickKind.Building:
                SelectBuilding(pick.EntityId);
                break;

            case WorldPickKind.GatheringNode:
                SelectGatheringNode(pick.EntityId);
                break;

            case WorldPickKind.Vehicle:
                SelectVehicle(pick.EntityId);
                break;

            case WorldPickKind.Plot:
                SelectPlot(pick.EntityId);
                break;

            default:
                ClearSelection();
                break;
        }
    }

    public void SelectPlot(int plotId)
    {
        _selected = plotId;
        _selectedBuilding = 0;
        _selectedAnimal = 0;
        _selectedGathering = 0;
        _selectedVehicle = 0;
        _buildings.Select(0);
        _animals.Select(0);
        _gatheringNodes.Select(0);
        _vehicles.Select(0);
        _plots.Select(plotId);
        EmitSignal(SignalName.PlotSelected, plotId);
    }

    /// <summary>选中建筑：取消地块/动物选中，保证同一时刻只有一种世界选中态。</summary>
    public void SelectBuilding(int buildingId)
    {
        _selected = 0;
        _selectedAnimal = 0;
        _selectedGathering = 0;
        _selectedVehicle = 0;
        _selectedBuilding = buildingId;
        _plots.ClearSelection();
        _animals.Select(0);
        _gatheringNodes.Select(0);
        _vehicles.Select(0);
        _buildings.Select(buildingId);
        EmitSignal(SignalName.BuildingSelected, buildingId);
    }

    /// <summary>选中动物：取消地块/建筑选中。</summary>
    public void SelectAnimal(int animalId)
    {
        _selected = 0;
        _selectedBuilding = 0;
        _selectedAnimal = animalId;
        _selectedGathering = 0;
        _selectedVehicle = 0;
        _plots.ClearSelection();
        _buildings.Select(0);
        _gatheringNodes.Select(0);
        _vehicles.Select(0);
        _animals.Select(animalId);
        EmitSignal(SignalName.AnimalSelected, animalId);
    }

    public void ClearSelection()
    {
        _selected = 0;
        _selectedBuilding = 0;
        _selectedAnimal = 0;
        _selectedGathering = 0;
        _selectedVehicle = 0;
        _plots.ClearSelection();
        _buildings.Select(0);
        _animals.Select(0);
        _gatheringNodes.Select(0);
        _vehicles.Select(0);
        EmitSignal(SignalName.PlotSelected, 0);
    }

    /// <summary>选中采集点：取消地块/建筑/动物选中，并把实体 id 发给 Main 开面板。</summary>
    public void SelectGatheringNode(int entityId)
    {
        _selected = 0;
        _selectedBuilding = 0;
        _selectedAnimal = 0;
        _selectedVehicle = 0;
        _selectedGathering = entityId;
        _plots.ClearSelection();
        _buildings.Select(0);
        _animals.Select(0);
        _vehicles.Select(0);
        _gatheringNodes.Select(entityId);
        EmitSignal(SignalName.GatheringNodeSelected, entityId);
    }

    /// <summary>选中车辆：取消其它选中，并把实体 id 发给 Main 开车库面板。</summary>
    public void SelectVehicle(int entityId)
    {
        _selected = 0;
        _selectedBuilding = 0;
        _selectedAnimal = 0;
        _selectedGathering = 0;
        _selectedVehicle = entityId;
        _plots.ClearSelection();
        _buildings.Select(0);
        _animals.Select(0);
        _gatheringNodes.Select(0);
        _vehicles.Select(entityId);
        EmitSignal(SignalName.VehicleSelected, entityId);
    }
}
