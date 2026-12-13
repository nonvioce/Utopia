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
    private ISimulation? _sim;
    private IWorldView? _world;
    private EntityId _entity;
    private Tween? _selectTween;
    private float _baseScale = WorldMetrics.Scale;

    public int PlotValue => _entity.Value;

    /// <summary>当前四角框颜色（只读）；smoke 用它核对状态着色。</summary>
    public Color CornerColor => _corners.Color;

    public override void _Ready()
    {
        _base = GetNode<Sprite2D>("Base");
        _highlight = GetNode<Line2D>("Highlight");
        _base.Centered = false;
        _base.Texture = ResourceCatalog.Instance.FarmlandTile;
        // 旧 Line2D 保留在场景里但不再使用；选中改画四角 L 形框。
        _highlight.Visible = false;
        _corners = new SelectionCorners();
        AddChild(_corners);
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

    /// <summary>归还对象池前复位：停掉选中补间、隐藏节点，重建时再 Bind。</summary>
    public void ResetForPool()
    {
        _selectTween?.Kill();
        _selectTween = null;
        _base.Modulate = Colors.White;
        _base.Scale = new Vector2(_baseScale, _baseScale);
        _highlight.Visible = false;
        _corners.SetSelected(false, animated: false);
        Visible = false;
    }

    public void Refresh()
    {
        if (_sim is null || _world is null || !_world.Exists(_entity))
        {
            return;
        }

        Soil soil = _world.Get<Soil>(_entity);
        bool hasCrop = _world.TryGet<Crop>(_entity, out Crop crop);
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
