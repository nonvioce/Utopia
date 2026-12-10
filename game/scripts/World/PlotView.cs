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
    private EntityId _entity;

    public int PlotValue => _entity.Value;

    public override void _Ready()
    {
        _base = GetNode<Sprite2D>("Base");
        _highlight = GetNode<Line2D>("Highlight");
        _base.Centered = false;
        _base.Texture = ResourceCatalog.Instance.FarmlandTile;
        _highlight.Visible = false;
    }

    public void Bind(EntityId entity, ISimulation sim, float cellSize)
    {
        _entity = entity;
        _sim = sim;
        float scale = WorldMetrics.Scale;
        _base.Scale = new Vector2(scale, scale);
        _highlight.Points = new Vector2[]
        {
            new(0, 0), new(cellSize, 0), new(cellSize, cellSize), new(0, cellSize), new(0, 0),
        };
        _highlight.Width = 3;
        _highlight.DefaultColor = new Color(1f, 0.86f, 0.25f);
        _highlight.Visible = false;
    }

    public void Refresh()
    {
        if (_sim is null || !_sim.World.Exists(_entity))
        {
            return;
        }

        Soil soil = _sim.World.Get<Soil>(_entity);
        bool watered = _sim.World.TryGet<Crop>(_entity, out Crop crop)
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

    public void SetSelected(bool selected)
    {
        _highlight.Visible = selected;
    }
}
