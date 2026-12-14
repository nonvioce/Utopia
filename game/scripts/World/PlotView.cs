using Funfun.Sim;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Assets;
using Godot;

namespace Funfun.Game.World;

/// <summary>单块地的可视节点：底板 + 选中框。作物精灵由 CropLayerView 的池管理。</summary>
public partial class PlotView : Node2D
{
    // 四角框状态色：空地 / 生长中 / 成熟 / 撂荒。集中在这里，别散落到调用方。
    public static readonly Color CornerEmpty = new(0.55f, 0.84f, 0.42f);
    public static readonly Color CornerGrowing = new(1f, 0.95f, 0.85f);
    public static readonly Color CornerMature = new(1f, 0.86f, 0.25f);
    public static readonly Color CornerFallow = new(0.62f, 0.57f, 0.52f);

    private Sprite2D _base = null!;
    private Line2D _highlight = null!;
    private SelectionCorners _corners = null!;
    private PlotPlanMark _planMark = null!;
    private ISimulation? _sim;
    private IWorldView? _world;
    private EntityId _entity;
    private Tween? _selectTween;
    private float _baseScale = WorldMetrics.Scale;
    private int _farmlandMask;

    public int PlotValue => _entity.Value;

    /// <summary>当前耕地边角掩码；PlotLayerView 在买地后按邻格刷新。</summary>
    public int FarmlandMask => _farmlandMask;

    /// <summary>当前四角框颜色（只读）；smoke 用它核对状态着色。</summary>
    public Color CornerColor => _corners.Color;

    /// <summary>计划图标是否可见；smoke 只读断言。</summary>
    public bool PlanMarkVisible => _planMark.Visible;

    /// <summary>计划图标上的指定工人金点是否可见；smoke 只读断言。</summary>
    public bool PlanMarkWorkerDotVisible => _planMark.HasWorkerDot;

    /// <summary>计划标记子树节点数（含池中节点）；压测断言节点不增长。</summary>
    public int PlanMarkNodeCount => 1 + _planMark.GetChildCount();

    public override void _Ready()
    {
        _base = GetNode<Sprite2D>("Base");
        _highlight = GetNode<Line2D>("Highlight");
        _base.Centered = false;
        _base.Texture = ResourceCatalog.Instance.FarmlandTexture(0);
        // 旧 Line2D 保留在场景里但不再使用；选中改画四角 L 形框。
        _highlight.Visible = false;
        _corners = new SelectionCorners();
        AddChild(_corners);
        // 常驻创建、只切 Visible：压测里标记节点数不随计划增删增长。
        _planMark = new PlotPlanMark();
        AddChild(_planMark);
    }

    public void Bind(EntityId entity, ISimulation sim, IWorldView world, float cellSize)
    {
        _entity = entity;
        _sim = sim;
        _world = world;
        _selectTween?.Kill();
        _selectTween = null;
        _baseScale = WorldMetrics.Scale;
        _base.Modulate = Colors.White;
        _base.Scale = new Vector2(_baseScale, _baseScale);
        _highlight.Points = new Vector2[]
        {
            new(0, 0), new(cellSize, 0), new(cellSize, cellSize), new(0, cellSize), new(0, 0),
        };
        _highlight.Width = 3;
        _highlight.DefaultColor = CornerMature;
        _highlight.Visible = false;
        _corners.Configure(
            new Rect2(2f, 2f, cellSize - 4f, cellSize - 4f),
            cellSize * 0.28f,
            CornerMature);
    }

    /// <summary>按四邻接掩码换耕地边角砖；只换贴图，不动地块状态。</summary>
    public void SetFarmlandMask(int mask)
    {
        _farmlandMask = mask;
        if (_base is not null)
        {
            _base.Texture = ResourceCatalog.Instance.FarmlandTexture(mask);
        }
    }

    /// <summary>归还对象池前复位：停掉选中补间、隐藏节点，重建时再 Bind。</summary>
    public void ResetForPool()
    {
        _selectTween?.Kill();
        _selectTween = null;
        _base.Modulate = Colors.White;
        _base.Scale = new Vector2(_baseScale, _baseScale);
        _highlight.Visible = false;
        _corners.SetSelected(false, animated: false);
        _planMark.HideMark();
        Visible = false;
    }

    public void Refresh()
    {
        if (_sim is null || _world is null || !_world.Exists(_entity))
        {
            _planMark?.HideMark();
            return;
        }

        Soil soil = _world.Get<Soil>(_entity);
        bool hasCrop = _world.TryGet<Crop>(_entity, out Crop crop);
        RefreshPlanMark(hasCrop);
        bool watered = hasCrop
            && crop.WateredUntilTick > _sim.Tick
            && !crop.Mature;

        if (soil.Fallowed)
        {
            _base.Modulate = new Color(0.72f, 0.68f, 0.62f);
        }
        else if (watered)
        {
            _base.Modulate = new Color(0.82f, 0.88f, 0.92f);
        }
        else
        {
            _base.Modulate = Colors.White;
        }

        // 四角框跟地块状态走：撂荒 > 空地 > 成熟 > 生长中。数据来自上面已取到的组件，
        // 不额外查 ECS；颜色未变时 SelectionCorners 内部直接跳过重绘。
        _corners.SetColor(soil.Fallowed
            ? CornerFallow
            : !hasCrop
                ? CornerEmpty
                : crop.Mature
                    ? CornerMature
                    : CornerGrowing);
    }

    /// <summary>
    /// 计划标记只读 <see cref="PlotPlan"/> 与内容表：启用、句柄有效、且地块当前无作物时显示。
    /// 有作物时让位给真实作物精灵；句柄越界当不存在处理。不调用 Validate、不写状态。
    /// </summary>
    private void RefreshPlanMark(bool hasCrop)
    {
        if (hasCrop
            || !_world!.TryGet(_entity, out PlotPlan plan)
            || !plan.Enabled
            || plan.CropHandle < 0
            || !_sim!.Content.Crops.Contains(plan.CropHandle))
        {
            _planMark.HideMark();
            return;
        }

        _planMark.Show(
            _sim.Content.Crops[plan.CropHandle],
            !plan.PreferredWorker.IsNone);
    }

    /// <summary>
    /// 选中反馈：描边淡入 + 底板 4%（约 2px）回弹，取消时淡出而不是硬切。
    /// 只改表现，不碰地块状态。
    /// </summary>
    public void SetSelected(bool selected)
    {
        _selectTween?.Kill();
        _selectTween = null;

        if (selected)
        {
            _corners.SetSelected(true);
            _base.Scale = new Vector2(_baseScale * 1.04f, _baseScale * 1.04f);

            _selectTween = CreateTween();
            _selectTween.TweenProperty(_base, "scale", new Vector2(_baseScale, _baseScale), 0.16f)
                .SetTrans(Tween.TransitionType.Back)
                .SetEase(Tween.EaseType.Out);
            return;
        }

        if (!_corners.Visible)
        {
            return;
        }

        _corners.SetSelected(false);
        _base.Scale = new Vector2(_baseScale, _baseScale);
    }
}
