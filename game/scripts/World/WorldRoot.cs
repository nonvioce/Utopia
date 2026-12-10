using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Sim;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 世界根：绑定期建立实体 id→节点映射，之后只按事件与低频对账做增量刷新。
/// </summary>
public partial class WorldRoot : Node2D
{
    public const float CellSize = WorldMetrics.CellSize;

    [Signal]
    public delegate void PlotSelectedEventHandler(int plotId);

    private readonly Dictionary<(int X, int Y), int> _cellToPlot = new();
    private TerrainView _terrain = null!;
    private PlotLayerView _plots = null!;
    private CropLayerView _crops = null!;
    private Node2D _actors = null!;
    private BuildingLayerView _buildings = null!;
    private AnimalLayerView _animals = null!;
    private WorkerLayerView _workers = null!;
    private VisitorLayerView _visitors = null!;
    private DecorView _decor = null!;
    private ISimulation? _sim;
    private MapDef? _map;
    private int _selected;

    public int PlotCount => _plots?.Count ?? 0;

    public int TerrainNodeCount => _terrain?.NodeCount ?? 0;

    public int TerrainTileCount => _terrain?.TileCount ?? 0;

    public int BuildingAnimationCount => _buildings?.AnimatedCount ?? 0;

    public int AnimatedAnimalCount => _animals?.AnimatedCount ?? 0;

    public int ShadowActorCount => (_animals?.ShadowCount ?? 0)
        + (_workers?.Count ?? 0)
        + (_visitors?.Count ?? 0);

    public int ActiveCropCount => _crops?.ActiveCount ?? 0;

    public int BuildingCount => _buildings?.Count ?? 0;

    public int AnimalCount => _animals?.Count ?? 0;

    public int WorkerCount => _workers?.Count ?? 0;

    public int VisitorCount => _visitors?.Count ?? 0;

    /// <summary>actor 根下的实际节点数；读档重建后必须与首次绑定时一致，不能翻倍。</summary>
    public int ActorNodeCount => _actors?.GetChildCount() ?? 0;

    public int PlotNodeCount => _plots?.GetChildCount() ?? 0;

    public int SelectedPlot => _selected;

    public Rect2 WorldRect => _map is null
        ? new Rect2(0, 0, 0, 0)
        : new Rect2(0, 0, _map.Width * CellSize, _map.Height * CellSize);

    public override void _Ready()
    {
        _terrain = GetNode<TerrainView>("Terrain");
        _plots = GetNode<PlotLayerView>("Plots");
        _crops = GetNode<CropLayerView>("Crops");
        _actors = GetNode<Node2D>("Actors");
        _actors.YSortEnabled = true;
        _buildings = GetNode<BuildingLayerView>("Buildings");
        _animals = GetNode<AnimalLayerView>("Animals");
        _workers = GetNode<WorkerLayerView>("Workers");
        _visitors = GetNode<VisitorLayerView>("Visitors");
        _decor = GetNode<DecorView>("Decor");
    }

    public void Bind(ISimulation sim, SimHost host)
    {
        _sim = sim;
        _map = sim.Content.Map;

        _terrain.Bind(sim, _map, CellSize);
        _crops.Bind(sim, CellSize);
        _buildings.Bind(sim, CellSize, _actors);
        _animals.Bind(sim, CellSize, _actors);
        _workers.Bind(sim, CellSize, _actors);
        _visitors.Bind(sim, CellSize, _actors);
        _decor.Bind(sim, _map, CellSize);

        foreach (EntityId entity in sim.World.EntitiesWith<Soil, GridPosition>())
        {
            GridPosition position = sim.World.Get<GridPosition>(entity);
            _plots.AddPlot(entity, position, sim, CellSize);
            _cellToPlot[(position.X, position.Y)] = entity.Value;
        }

        foreach (int plotId in _cellToPlot.Values)
        {
            _crops.Refresh(plotId);
        }
    }

    /// <summary>
    /// 读档重建：把旧世界节点全部清掉（子层按对象池归还），再用新实例重新 Bind。
    /// 只由 Main 的读档调用链触发，避免出现双份世界。
    /// </summary>
    public void Rebind(ISimulation sim, SimHost host)
    {
        ClearSelection();
        _sim = null;
        _map = null;
        _selected = 0;
        _cellToPlot.Clear();
        _plots.Clear();
        _crops.Clear();
        _buildings.Clear();
        _animals.Clear();
        _workers.Clear();
        _visitors.Clear();
        Bind(sim, host);
    }

    public void SelectCell(int x, int y)
    {
        if (_cellToPlot.TryGetValue((x, y), out int plotId))
        {
            SelectPlot(plotId);
            return;
        }

        _selected = 0;
        _plots.ClearSelection();
        EmitSignal(SignalName.PlotSelected, 0);
    }

    public void SelectPlot(int plotId)
    {
        _selected = plotId;
        _plots.Select(plotId);
        EmitSignal(SignalName.PlotSelected, plotId);
    }

    public void ClearSelection()
    {
        _selected = 0;
        _plots.ClearSelection();
        EmitSignal(SignalName.PlotSelected, 0);
    }

    public void RefreshPlot(int plotId)
    {
        _plots.Refresh(plotId);
        _crops.Refresh(plotId);
    }

    public void OnVisitorArrived(int visitorId) => _visitors.OnVisitorArrived(visitorId);

    public void OnVisitorDeparted(int visitorId) => _visitors.OnVisitorDeparted(visitorId);

    public void OnTicked(long tick)
    {
        _buildings.OnTicked(tick);
        _animals.OnTicked(tick);
        _workers.OnTicked(tick);
        _visitors.OnTicked(tick);
        if (tick % 20 == 0)
        {
            _plots.RefreshSelected();
            if (_selected != 0)
            {
                _crops.Refresh(_selected);
            }
        }
    }

    public PlotInfo GetPlotInfo(int plotId)
    {
        if (_sim is null || plotId == 0)
        {
            return PlotInfo.Empty;
        }

        var entity = new EntityId(plotId);
        if (!_sim.World.Exists(entity) || !_sim.World.TryGet(entity, out GridPosition position))
        {
            return PlotInfo.Empty;
        }

        bool hasCrop = _sim.World.TryGet(entity, out Crop crop);
        _sim.World.TryGet(entity, out Soil soil);
        string cropName = hasCrop ? _sim.Content.Crops[crop.CropHandle].Name : "空地";
        int stageCount = hasCrop ? _sim.Content.Crops[crop.CropHandle].StageCount : 0;
        int units = hasCrop ? _sim.Rules.Crops.HarvestUnits(entity, crop.CropHandle) : 0;
        long sellValue = hasCrop ? _sim.Rules.Price.SellValue(crop.CropHandle, units) : 0;

        return new PlotInfo(
            plotId,
            position.X,
            position.Y,
            hasCrop,
            cropName,
            crop.Stage,
            stageCount,
            crop.Mature,
            crop.Water,
            soil.Fallowed,
            units,
            sellValue);
    }

    public int MaturePlotCount()
    {
        if (_sim is null)
        {
            return 0;
        }

        int count = 0;
        foreach (int plotId in _cellToPlot.Values)
        {
            if (_sim.World.TryGet(new EntityId(plotId), out Crop crop) && crop.Mature)
            {
                count++;
            }
        }

        return count;
    }
}
