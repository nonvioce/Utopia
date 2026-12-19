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
    public const float CellSize = WorldMetrics.CellSize;

    /// <summary>压测里视图层单次刷新的世界查询上限；超过说明又退回全量扫描。</summary>
    public const int StressQueryCapPerFrame = 64;

    /// <summary>建造/拆除的轻微屏幕震动参数（屏幕像素 / 秒）。</summary>
    public const float BuildingShakeAmplitude = 4f;
    public const float BuildingShakeDuration = 0.14f;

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

    [Signal]
    public delegate void ScreenShakeRequestedEventHandler(float amplitude, float duration);

    private readonly Dictionary<(int X, int Y), int> _cellToPlot = new();
    private TerrainView _terrain = null!;
    private WaterShoreFx _waterFx = null!;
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
    private WorldFxLayer _fx = null!;
    private bool _animationsFrozen;
    private ISimulation? _sim;
    private MapDef? _map;
    private float _shadowStrength = 0.55f;
    private int _selected;
    private int _selectedBuilding;
    private int _selectedAnimal;
    private int _selectedGathering;
    private int _selectedVehicle;
    private IWorldView _view = null!;
    private WorldQueryStats _queryStats = null!;
    private bool _stressMode;
    private readonly List<Vector2> _occludeeScratch = new();
    private float _occlusionTimer;

    /// <summary>视图层世界查询计数；调试 HUD 与压测 smoke 读取。</summary>
    public WorldQueryStats QueryStats => _queryStats;

    /// <summary>压测地图标记：决定装饰层是否铺满固定树木/花丛。</summary>
    public bool StressMode => _stressMode;

    public int PlotCount => _plots?.Count ?? 0;

    public int LandObstacleCount => _landObstacles?.ObstacleCount ?? 0;

    public int TerrainNodeCount => _terrain?.NodeCount ?? 0;

    public int TerrainTileCount => _terrain?.TileCount ?? 0;

    /// <summary>本次地形重建用到的草地变体位集；smoke 断言四种变体都参与。</summary>
    public int GrassVariantsUsed => _terrain?.GrassVariantsUsed ?? 0;

    /// <summary>本次地形重建用到的道路掩码位集；smoke 断言四向过渡都出现。</summary>
    public int RoadMaskCoverage => _terrain?.RoadMaskCoverage ?? 0;

    /// <summary>地块层与地形层耕地掩码并集；smoke 断言四边过渡砖都出现。</summary>
    public int FarmlandMaskCoverage =>
        (_plots?.FarmlandMaskCoverage ?? 0) | (_terrain?.FarmlandMaskCoverage ?? 0);

    /// <summary>装饰树数量；遮挡探针与 smoke 读取。</summary>
    public int TreeDecorCount => _decor?.TreeCount ?? 0;

    /// <summary>当前季节索引（由 WorldTint.SeasonChanged 驱动）；smoke 只读断言。</summary>
    public int SeasonIndex => _decor?.SeasonIndex ?? 0;

    /// <summary>丰收季装饰总数（秋季干草垛/木桶）。</summary>
    public int SeasonAccentTotal => _decor?.SeasonAccentTotal ?? 0;

    /// <summary>当前季节可见的丰收季装饰数。</summary>
    public int VisibleSeasonAccentCount => _decor?.VisibleSeasonAccentCount ?? 0;

    /// <summary>水面格数；smoke 只读断言。</summary>
    public int WaterCellCount => _waterFx?.WaterCellCount ?? 0;

    /// <summary>水岸高光边数；smoke 只读断言。</summary>
    public int WaterShoreEdgeCount => _waterFx?.ShoreEdgeCount ?? 0;

    /// <summary>静态波纹短划数；smoke 只读断言。</summary>
    public int WaterRippleCount => _waterFx?.RippleCount ?? 0;

    /// <summary>水岸节点子树节点数（应为 1）；smoke 只读断言。</summary>
    public int WaterFxNodeCount => _waterFx?.NodeCount ?? 0;

    /// <summary>水岸层是否逐帧处理（应为 false，静态轻量）。</summary>
    public bool WaterFxAnimated => _waterFx?.IsProcessing() == true;

    /// <summary>当前目标为淡出的树（装饰树 + 采集树）数量。</summary>
    public int OccludedTreeCount =>
        (_decor?.OccludedTreeCount ?? 0) + (_gatheringNodes?.OccludedTreeCount ?? 0);

    /// <summary>当前目标为淡出的建筑数量。</summary>
    public int OccludedBuildingCount => _buildings?.OccludedBuildingCount ?? 0;

    public int BuildingAnimationCount => _buildings?.AnimatedCount ?? 0;

    public int AnimatedAnimalCount => _animals?.AnimatedCount ?? 0;

    public int ShadowActorCount => (_animals?.ShadowCount ?? 0)
        + (_workers?.Count ?? 0)
        + (_visitors?.Count ?? 0);

    public int ActiveCropCount => _crops?.ActiveCount ?? 0;

    /// <summary>截屏/自测用：冻结世界动画计时，定格在真实动画帧。</summary>
    public bool AnimationsFrozen
    {
        get => _animationsFrozen;
        set => _animationsFrozen = value;
    }

    public int HarvestParticleCount => _fx?.ActiveHarvestParticleCount ?? 0;

    public int DustParticleCount => _fx?.ActiveDustParticleCount ?? 0;

    public string HarvestFloatText => _fx?.ActiveFloatText ?? string.Empty;

    public int ActiveCropBounceCount => _crops?.ActiveBounceCount ?? 0;

    public int ActiveCropFlashCount => _crops?.ActiveFlashCount ?? 0;

    public int CropStageBounceTriggeredCount => _crops?.StageBounceTriggeredCount ?? 0;

    public int MatureFlashTriggeredCount => _crops?.MatureFlashTriggeredCount ?? 0;

    public int ActiveAnimalBubbleCount => _animals?.VisibleBubbleCount ?? 0;

    public int AnimalBubbleIconCount => _animals?.BubbleIconReadyCount ?? 0;

    public float CropScaleOf(int plotId) => _crops?.CropScaleOf(plotId) ?? WorldMetrics.Scale;

    public Color CropModulateOf(int plotId) => _crops?.CropModulateOf(plotId) ?? Colors.White;

    public bool CropIsBouncing(int plotId) => _crops?.IsBouncing(plotId) ?? false;

    public bool CropIsFlashing(int plotId) => _crops?.IsFlashing(plotId) ?? false;

    public bool CropHasFlashed(int plotId) => _crops?.HasFlashed(plotId) ?? false;

    /// <summary>带金色成熟角标的作物精灵数；应与成熟地块数一致。</summary>
    public int MatureMarkerCount => _crops?.VisibleMatureMarkerCount ?? 0;

    /// <summary>当前显示种植计划图标的地块数；smoke 只读断言。</summary>
    public int PlanMarkVisibleCount => _plots?.PlanMarkVisibleCount ?? 0;

    /// <summary>计划标记子树节点总数；压测断言不随时间增长。</summary>
    public int PlanMarkNodeCount => _plots?.PlanMarkNodeCount ?? 0;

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

    public int PlacementInvalidCount => _placement?.InvalidCount ?? 0;

    public bool PlacementHoverActive => _placement?.HoverActive ?? false;

    public bool PlacementHoverValid => _placement?.HoverValid ?? false;

    /// <summary>actor 根下的实际节点数；读档重建后必须与首次绑定时一致，不能翻倍。</summary>
    public int ActorNodeCount => _actors?.GetChildCount() ?? 0;

    public int PlotNodeCount => _plots?.GetChildCount() ?? 0;

    /// <summary>作物精灵节点数（含池中隐藏节点）；压测要求不随时间增长。</summary>
    public int CropSpriteNodeCount => _crops?.GetChildCount() ?? 0;

    /// <summary>装饰层子节点数；固定内容，压测里同样应保持不变。</summary>
    public int DecorNodeCount => _decor?.GetChildCount() ?? 0;

    /// <summary>
    /// 世界视图节点总数：地形 + 地块 + 作物精灵 + actor + 装饰。
    /// 不含 UI 与飘字，压测用它断言「节点数不随时间增长」。
    /// </summary>
    public int ViewNodeCount => TerrainNodeCount
        + PlotNodeCount
        + CropSpriteNodeCount
        + ActorNodeCount
        + DecorNodeCount;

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

    public void OnTicked(long tick)
    {
        // 统计窗口 = 一次视图刷新；事件驱动的 RefreshPlot 在窗口外，不计入。
        _queryStats.BeginFrame();
        _buildings.OnTicked(tick);
        _animals.OnTicked(tick);
        _workers.OnTicked(tick);
        _visitors.OnTicked(tick);
        _vehicles.OnTicked(tick);
        if (tick % 20 == 0)
        {
            _plots.RefreshSelected();
            // 计划/指定工人没有契约事件：只复核当前有标记的集合，空集合零成本。
            _plots.RefreshPlanMarks();
            if (_selected != 0)
            {
                _crops.Refresh(_selected);
            }
        }

        _queryStats.EndFrame();
    }

    /// <summary>压测预热后清空查询峰值，只统计稳态。</summary>
    public void ResetQueryStats() => _queryStats?.Reset();

    /// <summary>
    /// 各视图层对象池快照：在用 / 空闲 / 上限。只读统计，供调试 HUD 与性能长跑断言。
    /// </summary>
    public IReadOnlyList<PoolSnapshot> PoolSnapshots()
    {
        return new List<PoolSnapshot>
        {
            new("plots", _plots.Count, _plots.PooledCount, PlotLayerView.MaxPooled),
            new("crops", _crops.ActiveCount, _crops.PooledCount, CropLayerView.MaxPooled),
            new("buildings", _buildings.Count, _buildings.PooledCount, BuildingLayerView.MaxPooled),
            new("animals", _animals.Count, _animals.PooledCount, AnimalLayerView.MaxPooled),
            new("workers", _workers.Count, _workers.PooledCount, WorkerLayerView.MaxPooled),
            new("visitors", _visitors.Count, _visitors.PooledCount, VisitorLayerView.MaxPooled),
            new("gathering", _gatheringNodes.Count, _gatheringNodes.PooledCount, GatheringNodeView.MaxPooled),
            new("vehicles", _vehicles.Count, _vehicles.PooledCount, VehicleLayerView.MaxPooled),
        };
    }

    /// <summary>固定容量短命特效池当前占用 / 容量；压测与长跑断言使用。</summary>
    public int FxParticleCount => _fx?.ActiveParticleCount ?? 0;

    public int FxParticleCapacity => WorldFxLayer.MaxParticles;

}
