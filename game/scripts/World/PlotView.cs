using Funfun.Sim;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Assets;
using Godot;

namespace Funfun.Game.World;

/// <summary>单块地的可视节点：底板 + 选中框。作物精灵由 CropLayerView 的池管理。</summary>
public partial class PlotView : Node2D
{
    private Sprite2D _base = null!;
    private Line2D _highlight = null!;
    private ISimulation? _sim;
    private IWorldView? _world;
    private EntityId _entity;
    private Tween? _selectTween;
    private float _baseScale = WorldMetrics.Scale;
    private bool _selected;

    public int PlotValue => _entity.Value;

    public override void _Ready()
    {
        _base = GetNode<Sprite2D>("Base");
        _highlight = GetNode<Line2D>("Highlight");
        _base.Centered = false;
        _base.Texture = ResourceCatalog.Instance.FarmlandTile;
        _highlight.Visible = false;
    }

    public void Bind(EntityId entity, ISimulation sim, IWorldView world, float cellSize)
    {
        _entity = entity;
        _sim = sim;
        _world = world;
        _selected = false;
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
        _highlight.DefaultColor = new Color(1f, 0.86f, 0.25f);
        _highlight.Visible = false;
    }

    /// <summary>归还对象池前复位：停掉选中补间、隐藏节点，重建时再 Bind。</summary>
    public void ResetForPool()
    {
        _selectTween?.Kill();
        _selectTween = null;
        _selected = false;
        _base.Modulate = Colors.White;
        _base.Scale = new Vector2(_baseScale, _baseScale);
        _highlight.Visible = false;
        Visible = false;
    }

    public void Refresh()
    {
        if (_sim is null || _world is null || !_world.Exists(_entity))
        {
            return;
        }

        Soil soil = _world.Get<Soil>(_entity);
        bool watered = _world.TryGet<Crop>(_entity, out Crop crop)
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
    }

    /// <summary>
    /// 选中反馈：描边淡入 + 底板 4%（约 2px）回弹，取消时淡出而不是硬切。
    /// 只改表现，不碰地块状态。
    /// </summary>
    public void SetSelected(bool selected)
    {
        _selected = selected;
        _selectTween?.Kill();
        _selectTween = null;

        if (selected)
        {
            _highlight.Visible = true;
            _highlight.Modulate = new Color(1f, 1f, 1f, 0f);
            _base.Scale = new Vector2(_baseScale * 1.04f, _baseScale * 1.04f);

            _selectTween = CreateTween();
            _selectTween.SetParallel(true);
            _selectTween.TweenProperty(_highlight, "modulate:a", 1f, 0.12f);
            _selectTween.TweenProperty(_base, "scale", new Vector2(_baseScale, _baseScale), 0.16f)
                .SetTrans(Tween.TransitionType.Back)
                .SetEase(Tween.EaseType.Out);
            return;
        }

        if (!_highlight.Visible)
        {
            return;
        }

        _selectTween = CreateTween();
        _selectTween.TweenProperty(_highlight, "modulate:a", 0f, 0.1f);
        _selectTween.TweenProperty(_base, "scale", new Vector2(_baseScale, _baseScale), 0.12f);
        _selectTween.Chain().TweenCallback(Callable.From(() =>
        {
            if (!_selected)
            {
                _highlight.Visible = false;
            }
        }));
    }
}
