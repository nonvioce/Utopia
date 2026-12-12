using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Input;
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

    [Signal]
    public delegate void BuildingSelectedEventHandler(int buildingId);

    [Signal]
    public delegate void AnimalSelectedEventHandler(int animalId);

    [Signal]
    public delegate void GatheringNodeSelectedEventHandler(int entityId);

    [Signal]
    public delegate void VehicleSelectedEventHandler(int entityId);

    private readonly Dictionary<(int X, int Y), int> _cellToPlot = new();
    private TerrainView _terrain = null!;
    private PlotLayerView _plots = null!;
    private CropLayerView _crops = null!;
    private Node2D _actors = null!;
    private BuildingLayerView _buildings = null!;
    private AnimalLayerView _animals = null!;
    private WorkerLayerView _workers = null!;
    private VisitorLayerView _visitors = null!;
    private GatheringNodeView _gatheringNodes = null!;
    private VehicleLayerView _vehicles = null!;
    private DecorView _decor = null!;
    private LandObstacleView _landObstacles = null!;
    private BuildPlacementView _placement = null!;
    private ISimulation? _sim;
    private MapDef? _map;
    private float _shadowStrength = 0.55f;
    private int _selected;
    private int _selectedBuilding;
    private int _selectedAnimal;
    private int _selectedGathering;
    private int _selectedVehicle;

    public int PlotCount => _plots?.Count ?? 0;

    public int LandObstacleCount => _landObstacles?.ObstacleCount ?? 0;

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

    public int GatheringNodeCount => _gatheringNodes?.Count ?? 0;

    public int VehicleCount => _vehicles?.Count ?? 0;

    public bool PlacementActive => _placement?.Active ?? false;

    public BuildPlacementKind PlacementKind => _placement?.Kind ?? BuildPlacementKind.None;

    public string PlacementBuildingId => _placement?.BuildingId ?? string.Empty;

    public int PlacementHighlightCount => _placement?.HighlightCount ?? 0;

    /// <summary>actor 根下的实际节点数；读档重建后必须与首次绑定时一致，不能翻倍。</summary>
    public int ActorNodeCount => _actors?.GetChildCount() ?? 0;

    public int PlotNodeCount => _plots?.GetChildCount() ?? 0;

    public int SelectedPlot => _selected;

    public int SelectedBuilding => _selectedBuilding;

    public int SelectedAnimal => _selectedAnimal;

    public int SelectedGathering => _selectedGathering;

    public int SelectedVehicle => _selectedVehicle;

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
        _gatheringNodes = GetNode<GatheringNodeView>("GatheringNodes");
        _vehicles = GetNode<VehicleLayerView>("Vehicles");
        _decor = GetNode<DecorView>("Decor");
        _landObstacles = GetNode<LandObstacleView>("LandObstacles");
        _placement = GetNode<BuildPlacementView>("Placement");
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
        _gatheringNodes.Bind(sim, CellSize, _actors);
        _vehicles.Bind(sim, CellSize, _actors);
        _decor.Bind(sim, _map, CellSize);
        _landObstacles.Bind(sim, CellSize);
        _placement.Bind(sim, _map, CellSize);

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
            || !_sim.World.TryGet(new EntityId(entityId), out GatherNode node)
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
        if (_sim is null || !_sim.World.TryGet(new EntityId(entityId), out Vehicle vehicle))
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
        Bind(sim, host);
    }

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
        IReadOnlyList<EntityId> gathering = _sim.World.EntitiesWith<GatherNode>();
        for (int i = 0; i < gathering.Count; i++)
        {
            GatherNode node = _sim.World.Get<GatherNode>(gathering[i]);
            if (_sim.Content.GatheringNodes.Contains(node.NodeHandle)
                && _sim.Content.GatheringNodes[node.NodeHandle] is GatheringNodeDef definition
                && definition.X == x
                && definition.Y == y)
            {
                return new WorldPick(gathering[i].Value, WorldPickKind.GatheringNode);
            }
        }

        IReadOnlyList<EntityId> vehicles = _sim.World.EntitiesWith<Vehicle>();
        for (int i = 0; i < vehicles.Count; i++)
        {
            Vehicle vehicle = _sim.World.Get<Vehicle>(vehicles[i]);
            if (vehicle.GridX == x && vehicle.GridY == y)
            {
                return new WorldPick(vehicles[i].Value, WorldPickKind.Vehicle);
            }
        }

        IReadOnlyList<EntityId> animals = _sim.World.EntitiesWith<Animal, GridPosition>();
        for (int i = 0; i < animals.Count; i++)
        {
            GridPosition at = _sim.World.Get<GridPosition>(animals[i]);
            if (at.X == x && at.Y == y)
            {
                return new WorldPick(animals[i].Value, WorldPickKind.Animal);
            }
        }

        IReadOnlyList<EntityId> workers = _sim.World.EntitiesWith<Worker>();
        for (int i = 0; i < workers.Count; i++)
        {
            Worker worker = _sim.World.Get<Worker>(workers[i]);
            if (worker.GridX == x && worker.GridY == y)
            {
                return new WorldPick(workers[i].Value, WorldPickKind.Worker);
            }
        }

        // 建筑多格：用内容表的占地宽高 + 原点格判断命中，不重复维护占格表。
        IReadOnlyList<EntityId> buildings = _sim.World.EntitiesWith<Building, GridPosition>();
        for (int i = 0; i < buildings.Count; i++)
        {
            Building building = _sim.World.Get<Building>(buildings[i]);
            if (!_sim.Content.Buildings.Contains(building.BuildingHandle))
            {
                continue;
            }

            BuildingDef definition = _sim.Content.Buildings[building.BuildingHandle];
            GridPosition at = _sim.World.Get<GridPosition>(buildings[i]);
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

    public void RefreshPlot(int plotId)
    {
        _plots.Refresh(plotId);
        _crops.Refresh(plotId);
    }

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
        if (!_sim.World.TryGet(entity, out Soil _) || !_sim.World.TryGet(entity, out GridPosition at))
        {
            return;
        }

        if (_cellToPlot.ContainsKey((at.X, at.Y)))
        {
            return;
        }

        _plots.AddPlot(entity, at, _sim, CellSize);
        _cellToPlot[(at.X, at.Y)] = plotId;
        _crops.Refresh(plotId);
    }

    /// <summary>清障后重画山石层；岩块由内容表 + ObstacleState 决定，不新增实体。</summary>
    public void RefreshLandObstacles()
    {
        if (_sim is not null)
        {
            _landObstacles.Bind(_sim, CellSize);
        }
    }

    /// <summary>道路变化后重建地形图块，并重算建造高亮（道路会改变可建造格）。</summary>
    public void RefreshRoads()
    {
        if (_sim is not null && _map is not null)
        {
            _terrain.Bind(_sim, _map, CellSize);
        }

        _placement.Refresh();
    }

    public void BeginBuildingPlacement(string buildingId) => _placement.BeginBuilding(buildingId);

    public void BeginRoadPlacement() => _placement.BeginRoad();

    public void BeginDemolishPlacement() => _placement.BeginDemolish();

    public void BeginRemoveRoadPlacement() => _placement.BeginRemoveRoad();

    public void CancelPlacement() => _placement.Cancel();

    public void RefreshPlacement() => _placement.Refresh();

    /// <summary>动物实体增减（商店购买等）后立即补齐节点，不等 20 tick 对账。</summary>
    public void RefreshAnimals() => _animals.Refresh();

    public void OnVisitorArrived(int visitorId) => _visitors.OnVisitorArrived(visitorId);

    public void OnVisitorDeparted(int visitorId) => _visitors.OnVisitorDeparted(visitorId);

    public void OnTicked(long tick)
    {
        _buildings.OnTicked(tick);
        _animals.OnTicked(tick);
        _workers.OnTicked(tick);
        _visitors.OnTicked(tick);
        _vehicles.OnTicked(tick);
        if (tick % 20 == 0)
        {
            _plots.RefreshSelected();
            if (_selected != 0)
            {
                _crops.Refresh(_selected);
            }
        }
    }

    /// <summary>建筑信息条数据：名称、占地、当前作业进度与可执行配方。</summary>
    public BuildingInfo GetBuildingInfo(int buildingValue)
    {
        if (_sim is null || buildingValue == 0)
        {
            return BuildingInfo.Empty;
        }

        var entity = new EntityId(buildingValue);
        if (!_sim.World.TryGet(entity, out Building building)
            || !_sim.World.TryGet(entity, out GridPosition position)
            || !_sim.Content.Buildings.Contains(building.BuildingHandle))
        {
            return BuildingInfo.Empty;
        }

        BuildingDef definition = _sim.Content.Buildings[building.BuildingHandle];
        bool working = false;
        float progress = 0f;
        int activeRecipe = -1;
        IReadOnlyList<EntityId> jobs = _sim.World.EntitiesWith<FactoryJob, GridPosition>();
        for (int i = 0; i < jobs.Count; i++)
        {
            if (!_sim.World.TryGet(jobs[i], out FactoryJob job)
                || !_sim.World.TryGet(jobs[i], out GridPosition at)
                || job.Done
                || at.X != position.X || at.Y != position.Y)
            {
                continue;
            }

            working = true;
            activeRecipe = job.RecipeHandle;
            long duration = job.EndTick - job.StartTick;
            progress = duration <= 0
                ? 1f
                : Mathf.Clamp((_sim.Tick - job.StartTick) / (float)duration, 0f, 1f);
            break;
        }

        int recipeHandle = -1;
        if (activeRecipe >= 0 && _sim.Content.FactoryRecipes.Contains(activeRecipe))
        {
            recipeHandle = activeRecipe;
        }
        else
        {
            for (int i = 0; i < _sim.Content.FactoryRecipes.Count; i++)
            {
                if (_sim.Content.FactoryRecipes[i].Building == definition.Id)
                {
                    recipeHandle = i;
                    break;
                }
            }
        }

        string recipeId = string.Empty;
        string recipeName = string.Empty;
        string outputName = string.Empty;
        int outputUnits = 0;
        string inputSummary = string.Empty;
        if (recipeHandle >= 0)
        {
            FactoryRecipeDef recipe = _sim.Content.FactoryRecipes[recipeHandle];
            recipeId = recipe.Id;
            recipeName = recipe.Name;
            outputUnits = recipe.OutputUnits;
            outputName = _sim.Content.Crops.TryGet(recipe.OutputCrop, out CropDef? output, out _)
                && output is not null
                ? output.Name
                : recipe.OutputCrop;
            var parts = new List<string>();
            for (int i = 0; i < recipe.Inputs.Count; i++)
            {
                FactoryInputDef input = recipe.Inputs[i];
                string cropName = _sim.Content.Crops.TryGet(input.Crop, out CropDef? crop, out _)
                    && crop is not null
                    ? crop.Name
                    : input.Crop;
                parts.Add(cropName + "×" + input.Units);
            }

            inputSummary = string.Join(" + ", parts);
        }

        return new BuildingInfo(
            buildingValue,
            position.X,
            position.Y,
            definition.WidthCells,
            definition.HeightCells,
            definition.Name,
            working,
            progress,
            recipeId,
            recipeName,
            outputName,
            outputUnits,
            inputSummary);
    }

    /// <summary>动物信息条数据：饥饿状态、产出周期与饲料配置。</summary>
    public AnimalInfo GetAnimalInfo(int animalValue)
    {
        if (_sim is null || animalValue == 0)
        {
            return AnimalInfo.Empty;
        }

        var entity = new EntityId(animalValue);
        if (!_sim.World.TryGet(entity, out Animal animal)
            || !_sim.World.TryGet(entity, out GridPosition position)
            || !_sim.Content.Animals.Contains(animal.AnimalHandle))
        {
            return AnimalInfo.Empty;
        }

        AnimalDef definition = _sim.Content.Animals[animal.AnimalHandle];
        bool needsFeed = !string.IsNullOrEmpty(definition.FeedCrop) && definition.FeedUnits > 0;
        bool hungry = needsFeed && animal.FeedCycles <= 0;
        long remaining = Math.Max(0, animal.NextProduceTick - _sim.Tick);
        float progress = hungry || definition.ProduceTicks <= 0
            ? (hungry ? 0f : 1f)
            : Mathf.Clamp(1f - remaining / (float)definition.ProduceTicks, 0f, 1f);

        string productName = _sim.Content.Crops.TryGet(definition.Product, out CropDef? product, out _)
            && product is not null
            ? product.Name
            : definition.Product;
        string feedName = _sim.Content.Crops.TryGet(definition.FeedCrop, out CropDef? feed, out _)
            && feed is not null
            ? feed.Name
            : definition.FeedCrop;

        return new AnimalInfo(
            animalValue,
            position.X,
            position.Y,
            definition.Id,
            animal.AnimalHandle,
            definition.Name,
            animal.FeedCycles,
            hungry,
            needsFeed,
            _sim.Rules.Production.AnimalCount(animal.AnimalHandle),
            _sim.Rules.Production.HungryAnimalCount(animal.AnimalHandle),
            progress,
            remaining,
            productName,
            definition.YieldUnits,
            feedName,
            definition.FeedUnits);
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

        string planCropId = string.Empty;
        bool planEnabled = false;
        int preferredWorkerId = 0;
        string preferredWorkerName = string.Empty;
        if (_sim.World.TryGet(entity, out PlotPlan plan))
        {
            planEnabled = plan.Enabled;
            if (plan.CropHandle >= 0 && _sim.Content.Crops.Contains(plan.CropHandle))
            {
                planCropId = _sim.Content.Crops[plan.CropHandle].Id;
            }

            if (!plan.PreferredWorker.IsNone)
            {
                preferredWorkerId = plan.PreferredWorker.Value;
                if (_sim.World.TryGet(plan.PreferredWorker, out Worker worker)
                    && _sim.Content.Workers.Contains(worker.WorkerHandle))
                {
                    preferredWorkerName = _sim.Content.Workers[worker.WorkerHandle].Name;
                }
            }
        }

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
            sellValue,
            planCropId,
            planEnabled,
            preferredWorkerId,
            preferredWorkerName);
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
