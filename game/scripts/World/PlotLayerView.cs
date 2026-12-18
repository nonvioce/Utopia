using Funfun.Sim;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.World;

/// <summary>地块层：实体 id → PlotView 映射，只做选中与增量刷新。</summary>
public partial class PlotLayerView : Node2D
{
    /// <summary>空闲池上限；超过后归还的节点直接释放，防止一次性峰谷把池撑大。</summary>
    public const int MaxPooled = 96;

    private readonly Dictionary<int, PlotView> _plots = new();
    private readonly Dictionary<(int X, int Y), PlotView> _cells = new();
    private readonly Stack<PlotView> _pool = new();
    private readonly HashSet<int> _planMarked = new();
    private readonly List<int> _planScratch = new();
    private PackedScene _scene = null!;
    private int _selected;

    public int Count => _plots.Count;

    public int PooledCount => _pool.Count;

    public int Selected => _selected;

    /// <summary>当前所有地块耕地掩码的并集；smoke 断言四边过渡砖都被用到。</summary>
    public int FarmlandMaskCoverage
    {
        get
        {
            int coverage = 0;
            foreach (PlotView view in _plots.Values)
            {
                coverage |= 1 << view.FarmlandMask;
            }

            return coverage;
        }
    }

    /// <summary>当前显示计划图标的地块数；smoke 只读断言。</summary>
    public int PlanMarkVisibleCount
    {
        get
        {
            int count = 0;
            foreach (PlotView view in _plots.Values)
            {
                if (view.PlanMarkVisible)
                {
                    count++;
                }
            }

            return count;
        }
    }

    /// <summary>计划标记子树节点总数（含常驻隐藏节点）；压测断言不增长。</summary>
    public int PlanMarkNodeCount
    {
        get
        {
            int count = 0;
            foreach (PlotView view in _plots.Values)
            {
                count += view.PlanMarkNodeCount;
            }

            return count;
        }
    }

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
        _cells[(position.X, position.Y)] = view;
        TrackPlanMark(entity.Value, view);
        RefreshFarmlandMasksAround(position.X, position.Y);
    }

    /// <summary>
    /// 新地块加入后刷新自身与四邻的耕地掩码：成片地块的边/角砖会即时重算，
    /// 买地不会留下旧的直边砖。只改贴图，不触发任何模拟查询或状态写入。
    /// </summary>
    private void RefreshFarmlandMasksAround(int x, int y)
    {
        ApplyFarmlandMask(x, y);
        ApplyFarmlandMask(x + 1, y);
        ApplyFarmlandMask(x - 1, y);
        ApplyFarmlandMask(x, y + 1);
        ApplyFarmlandMask(x, y - 1);
    }

    private void ApplyFarmlandMask(int x, int y)
    {
        if (!_cells.TryGetValue((x, y), out PlotView? view))
        {
            return;
        }

        int mask = 0;
        if (!_cells.ContainsKey((x, y - 1)))
        {
            mask |= 1;
        }

        if (!_cells.ContainsKey((x + 1, y)))
        {
            mask |= 2;
        }

        if (!_cells.ContainsKey((x, y + 1)))
        {
            mask |= 4;
        }

        if (!_cells.ContainsKey((x - 1, y)))
        {
            mask |= 8;
        }

        view.SetFarmlandMask(mask);
    }

    /// <summary>某地块计划图标是否可见；smoke 只读断言。</summary>
    public bool PlanMarkVisibleOf(int plotId)
    {
        return _plots.TryGetValue(plotId, out PlotView? view)
            && view is not null
            && view.PlanMarkVisible;
    }

    /// <summary>某地块计划图标上的工人金点是否可见；smoke 只读断言。</summary>
    public bool PlanMarkWorkerDotVisibleOf(int plotId)
    {
        return _plots.TryGetValue(plotId, out PlotView? view)
            && view is not null
            && view.PlanMarkWorkerDotVisible;
    }

    /// <summary>读档重建前把地块节点还回对象池；节点不销毁，重建时复用。</summary>
    public void Clear()
    {
        foreach (PlotView view in _plots.Values)
        {
            view.ResetForPool();
            ReturnToPool(view);
        }

        _plots.Clear();
        _cells.Clear();
        _planMarked.Clear();
        _planScratch.Clear();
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

    private void ReturnToPool(PlotView view)
    {
        if (_pool.Count < MaxPooled)
        {
            _pool.Push(view);
            return;
        }

        // 池已满：节点已隐藏，直接释放，下次需要时再实例化。
        view.QueueFree();
    }

    public void Refresh(int plotId)
    {
        if (_plots.TryGetValue(plotId, out PlotView? view) && view is not null)
        {
            view.Refresh();
            TrackPlanMark(plotId, view);
        }
    }

    /// <summary>
    /// 兜底对账：只复核当前有标记的地块，集合为空时零成本。
    /// 计划/指定工人没有契约事件，按 20 tick 低频重读，避免全量遍历 900 块。
    /// </summary>
    public void RefreshPlanMarks()
    {
        if (_planMarked.Count == 0)
        {
            return;
        }

        _planScratch.Clear();
        _planScratch.AddRange(_planMarked);
        for (int i = 0; i < _planScratch.Count; i++)
        {
            int plotId = _planScratch[i];
            if (!_plots.TryGetValue(plotId, out PlotView? view) || view is null)
            {
                _planMarked.Remove(plotId);
                continue;
            }

            view.Refresh();
            TrackPlanMark(plotId, view);
        }
    }

    private void TrackPlanMark(int plotId, PlotView view)
    {
        if (view.PlanMarkVisible)
        {
            _planMarked.Add(plotId);
        }
        else
        {
            _planMarked.Remove(plotId);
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
