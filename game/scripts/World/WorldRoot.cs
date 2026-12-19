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
