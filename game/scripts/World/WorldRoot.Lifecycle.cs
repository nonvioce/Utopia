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

    public override void _Ready()
    {
        _terrain = GetNode<TerrainView>("Terrain");
        _waterFx = GetNode<WaterShoreFx>("WaterFx");
        _plots = GetNode<PlotLayerView>("Plots");
        _crops = GetNode<CropLayerView>("Crops");
        _actors = GetNode<Node2D>("Actors");
        _actors.YSortEnabled = true;
        _buildings = GetNode<BuildingLayerView>("Buildings");
        _animals = GetNode<AnimalLayerView>("Animals");
        _workers = GetNode<WorkerLayerView>("Workers");
        _visitors = GetNode<VisitorLayerView>("Visitors");
        _gatheringNodes = GetNode<GatheringNodeView>("GatheringNodes");
        _vehicles = GetNode<VehicleLayerView>("Vehicles");
        _decor = GetNode<DecorView>("Decor");
        _landObstacles = GetNode<LandObstacleView>("LandObstacles");
        _placement = GetNode<BuildPlacementView>("Placement");
        _fx = GetNode<WorldFxLayer>("Fx");
    }

    /// <summary>世界动画统一推进入口；正常由 _Process 每帧调用，smoke 用固定步长调用。</summary>
    public void AdvanceAnimations(float delta)
    {
        if (delta <= 0f)
        {
            return;
        }

        _crops?.Advance(delta);
        _animals?.Advance(delta);
        _fx?.Advance(delta);
    }

    /// <summary>
    /// 遮挡淡出低频采样（10Hz）：只读 actor 节点位置，不做世界查询。
    /// 树冠/建筑/采集树在角色身后且身体矩形相交时淡出，离开后自行恢复。
    /// </summary>
    public override void _Process(double delta)
    {
        if (_sim is null)
        {
            return;
        }

        if (!_animationsFrozen)
        {
            AdvanceAnimations((float)delta);
        }

        _occlusionTimer -= (float)delta;
        if (_occlusionTimer > 0f)
        {
            return;
        }

        _occlusionTimer = 0.1f;
        _occludeeScratch.Clear();
        _animals?.CollectFeet(_occludeeScratch);
        _workers?.CollectFeet(_occludeeScratch);
        _visitors?.CollectFeet(_occludeeScratch);
        _decor?.UpdateOcclusion(_occludeeScratch);
        _buildings?.UpdateOcclusion(_occludeeScratch);
        _gatheringNodes?.UpdateOcclusion(_occludeeScratch);
    }

    /// <summary>
    /// smoke 专用：依次把合成脚底放进树/建筑/采集树，返回通过淡出探针的位集
    /// （bit0 装饰树、bit1 建筑、bit2 采集树）。
    /// </summary>
    public int DebugProbeOcclusion()
    {
        int passed = 0;
        if (_decor?.ProbeOcclusion() == true)
        {
            passed |= 1;
        }

        if (_buildings?.ProbeOcclusion() == true)
        {
            passed |= 2;
        }

        if (_gatheringNodes?.ProbeOcclusion() == true)
        {
            passed |= 4;
        }

        return passed;
    }

    public void Bind(ISimulation sim, SimHost host, bool stress = false)
    {
        _sim = sim;
        _map = sim.Content.Map;
        _stressMode = stress;
        _queryStats = new WorldQueryStats();
        _view = new CountingWorldView(sim.World, _queryStats);

        _terrain.Bind(sim, _view, _map, CellSize);
        _waterFx.Bind(sim, _view, _map, CellSize);
        _crops.Bind(sim, _view, CellSize);
        _buildings.Bind(sim, _view, CellSize, _actors);
        _animals.Bind(sim, _view, CellSize, _actors);
        _workers.Bind(sim, _view, CellSize, _actors);
        _visitors.Bind(sim, _view, CellSize, _actors);
        _gatheringNodes.Bind(sim, _view, CellSize, _actors);
        _vehicles.Bind(sim, _view, CellSize, _actors);
        _decor.Bind(sim, _view, _map, CellSize, decorate: !stress);
        _landObstacles.Bind(sim, _view, CellSize);
        _placement.Bind(sim, _map, CellSize);

        foreach (EntityId entity in _view.EntitiesWith<Soil, GridPosition>())
        {
            GridPosition position = _view.Get<GridPosition>(entity);
            _plots.AddPlot(entity, position, sim, _view, CellSize);
            _cellToPlot[(position.X, position.Y)] = entity.Value;
        }

        foreach (int plotId in _cellToPlot.Values)
        {
            _crops.Refresh(plotId);
        }

        ApplyShadowStrength();
    }

    /// <summary>工人实体增减后按当前实体集合补/回收 actor 节点。</summary>
    public void RefreshWorkers() => _workers?.Refresh();

    /// <summary>买车后按当前 Vehicle 实体补节点；采集点静态，内容不变不重建。</summary>
    public void RefreshVehicles() => _vehicles?.Refresh();

    /// <summary>采集点/车辆的逻辑格，供 Main 计算相机揭示矩形；只读内容与组件。</summary>
    public bool TryGetGatheringCell(int entityId, out int x, out int y)
    {
        x = 0;
        y = 0;
        if (_sim is null
            || !_view.TryGet(new EntityId(entityId), out GatherNode node)
            || !_sim.Content.GatheringNodes.Contains(node.NodeHandle))
        {
            return false;
        }

        GatheringNodeDef definition = _sim.Content.GatheringNodes[node.NodeHandle];
        x = definition.X;
        y = definition.Y;
        return true;
    }

    public bool TryGetVehicleCell(int entityId, out int x, out int y)
    {
        x = 0;
        y = 0;
        if (_sim is null || !_view.TryGet(new EntityId(entityId), out Vehicle vehicle))
        {
            return false;
        }

        x = vehicle.GridX;
        y = vehicle.GridY;
        return true;
    }

    /// <summary>昼夜/天气决定的阴影浓度，由 Main 从 WorldTint 转发；重建世界后重新套用。</summary>
    public void SetShadowStrength(float strength)
    {
        _shadowStrength = Mathf.Clamp(strength, 0f, 1f);
        ApplyShadowStrength();
    }

    /// <summary>季节切换入口：Main.Wiring 把 WorldTint.SeasonChanged 转发到这里，只切装饰可见性。</summary>
    public void SetSeason(int seasonIndex) => _decor?.SetSeason(seasonIndex);

    private void ApplyShadowStrength()
    {
        _buildings?.SetShadowStrength(_shadowStrength);
        _animals?.SetShadowStrength(_shadowStrength);
        _workers?.SetShadowStrength(_shadowStrength);
        _visitors?.SetShadowStrength(_shadowStrength);
        _gatheringNodes?.SetShadowStrength(_shadowStrength);
        _vehicles?.SetShadowStrength(_shadowStrength);
        _decor?.SetShadowStrength(_shadowStrength);
    }

    /// <summary>
    /// 读档重建：把旧世界节点全部清掉（子层按对象池归还），再用新实例重新 Bind。
    /// 只由 Main 的读档调用链触发，避免出现双份世界。
    /// </summary>
    public void Rebind(ISimulation sim, SimHost host)
    {
        ClearSelection();
        _placement?.Cancel();
        _sim = null;
        _map = null;
        _animationsFrozen = false;
        _fx?.Clear();
        _selected = 0;
        _selectedBuilding = 0;
        _selectedAnimal = 0;
        _selectedGathering = 0;
        _selectedVehicle = 0;
        _cellToPlot.Clear();
        _plots.Clear();
        _crops.Clear();
        _buildings.Clear();
        _animals.Clear();
        _workers.Clear();
        _visitors.Clear();
        _gatheringNodes.Clear();
        _vehicles.Clear();
        Bind(sim, host, _stressMode);
    }
}
