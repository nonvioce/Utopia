using Funfun.Sim;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.World;

/// <summary>地块层：实体 id → PlotView 映射，只做选中与增量刷新。</summary>
public partial class PlotLayerView : Node2D
{
    private readonly Dictionary<int, PlotView> _plots = new();
    private readonly Stack<PlotView> _pool = new();
    private PackedScene _scene = null!;
    private int _selected;

    public int Count => _plots.Count;

    public int Selected => _selected;

    public override void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://scenes/world/PlotView.tscn");
    }

    public void AddPlot(
        EntityId entity,
        GridPosition position,
        ISimulation sim,
        IWorldView world,
        float cellSize)
    {
        PlotView view = Acquire();
        view.Position = new Vector2(position.X * cellSize, position.Y * cellSize);
        view.Bind(entity, sim, world, cellSize);
        view.Refresh();
        _plots[entity.Value] = view;
    }

    /// <summary>读档重建前把地块节点还回对象池；节点不销毁，重建时复用。</summary>
    public void Clear()
    {
        foreach (PlotView view in _plots.Values)
        {
            view.ResetForPool();
            _pool.Push(view);
        }

        _plots.Clear();
        _selected = 0;
    }

    private PlotView Acquire()
    {
        if (_pool.Count > 0)
        {
            PlotView pooled = _pool.Pop();
            pooled.Visible = true;
            return pooled;
        }

        var view = _scene.Instantiate<PlotView>();
        AddChild(view);
        return view;
    }

    public void Refresh(int plotId)
    {
        if (_plots.TryGetValue(plotId, out PlotView? view) && view is not null)
        {
            view.Refresh();
        }
    }

    public void Select(int plotId)
    {
        _selected = plotId;
        foreach ((int id, PlotView view) in _plots)
        {
            view.SetSelected(id == plotId);
        }
    }

    public void ClearSelection() => Select(0);

    public void RefreshSelected() => Refresh(_selected);

    /// <summary>某地块四角框当前颜色；只读表现状态，smoke 用。</summary>
    public Color CornerColorOf(int plotId)
    {
        return _plots.TryGetValue(plotId, out PlotView? view) && view is not null
            ? view.CornerColor
            : Colors.Transparent;
    }
}
