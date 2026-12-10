using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Assets;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 建筑层：建筑实体 id → 节点，节点直接挂在共享的 y 排序根下。
/// 加工进度只读取 FactoryJob 的起止 tick，不重算配方或产出。
/// </summary>
public partial class BuildingLayerView : Node
{
    private readonly Dictionary<int, BuildingView> _views = new();
    private readonly Dictionary<int, int> _jobs = new();
    private readonly Stack<BuildingView> _pool = new();
    private PackedScene _scene = null!;
    private Node2D _actorRoot = null!;
    private ISimulation? _sim;
    private float _cellSize;

    public int Count => _views.Count;

    public int AnimatedCount
    {
        get
        {
            int count = 0;
            foreach (BuildingView view in _views.Values)
            {
                if (view.IsAnimated)
                {
                    count++;
                }
            }

            return count;
        }
    }

    public override void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://scenes/world/BuildingView.tscn");
    }

    public void Bind(ISimulation sim, float cellSize, Node2D actorRoot)
    {
        _sim = sim;
        _cellSize = cellSize;
        _actorRoot = actorRoot;

        var jobByCell = new Dictionary<(int X, int Y), int>();
        foreach (EntityId job in sim.World.EntitiesWith<FactoryJob, GridPosition>())
        {
            GridPosition at = sim.World.Get<GridPosition>(job);
            jobByCell[(at.X, at.Y)] = job.Value;
        }

        foreach (EntityId entity in sim.World.EntitiesWith<Building, GridPosition>())
        {
            Building building = sim.World.Get<Building>(entity);
            GridPosition at = sim.World.Get<GridPosition>(entity);
            if (!sim.Content.Buildings.Contains(building.BuildingHandle))
            {
                continue;
            }

            BuildingDef definition = sim.Content.Buildings[building.BuildingHandle];
            BuildingView view = Acquire();
            // 占地来自内容表（dev 已按源图内容还原），贴图本身按统一比例尺缩放。
            view.Position = new Vector2(
                at.X * cellSize + definition.WidthCells * cellSize * 0.5f,
                (at.Y + definition.HeightCells) * cellSize);
            view.Configure(ResourceCatalog.Instance.BuildingTexture(definition.Id), definition.Id);
            _views[entity.Value] = view;

            if (jobByCell.TryGetValue((at.X, at.Y), out int jobId))
            {
                _jobs[entity.Value] = jobId;
            }
        }
    }

    /// <summary>读档重建时归还建筑节点到对象池，并清空实体映射。</summary>
    public void Clear()
    {
        foreach (BuildingView view in _views.Values)
        {
            view.SetProduction(0f, false);
            view.Visible = false;
            _pool.Push(view);
        }

        _views.Clear();
        _jobs.Clear();
    }

    public void OnTicked(long tick)
    {
        if (_sim is null || tick % 10 != 0)
        {
            return;
        }

        foreach ((int buildingId, int jobId) in _jobs)
        {
            if (!_views.TryGetValue(buildingId, out BuildingView? view)
                || !_sim.World.TryGet(new EntityId(jobId), out FactoryJob job))
            {
                continue;
            }

            long duration = job.EndTick - job.StartTick;
            float fraction = duration <= 0 ? 0f : (tick - job.StartTick) / (float)duration;
            view.SetProduction(fraction, true);
        }
    }

    private BuildingView Acquire()
    {
        if (_pool.Count > 0)
        {
            BuildingView pooled = _pool.Pop();
            pooled.Visible = true;
            return pooled;
        }

        BuildingView view = _scene.Instantiate<BuildingView>();
        _actorRoot.AddChild(view);
        return view;
    }

    private void Release(BuildingView view)
    {
        view.Visible = false;
        _pool.Push(view);
    }
}
