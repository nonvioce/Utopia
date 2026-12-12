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
    private readonly Dictionary<int, GridPosition> _origins = new();
    private readonly Dictionary<int, int> _jobs = new();
    private readonly Stack<BuildingView> _pool = new();
    private PackedScene _scene = null!;
    private Node2D _actorRoot = null!;
    private ISimulation? _sim;
    private IWorldView? _world;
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

    public void Bind(ISimulation sim, IWorldView world, float cellSize, Node2D actorRoot)
    {
        _sim = sim;
        _world = world;
        _cellSize = cellSize;
        _actorRoot = actorRoot;
        Sync();
        RefreshJobs();
    }

    /// <summary>
    /// 运行期增删建筑（建造 / 拆除）后做增量对账：新实体补节点，旧实体归还对象池。
    /// 读档重建仍走 Clear + Bind，不在这里做全量重建。
    /// </summary>
    public void Refresh() => Sync();

    private void Sync()
    {
        if (_sim is null || _world is null)
        {
            return;
        }

        var alive = new HashSet<int>();
        foreach (EntityId entity in _world.EntitiesWith<Building, GridPosition>())
        {
            Building building = _world.Get<Building>(entity);
            if (!_sim.Content.Buildings.Contains(building.BuildingHandle))
            {
                continue;
            }

            alive.Add(entity.Value);
            if (!_views.ContainsKey(entity.Value))
            {
                CreateView(entity);
            }
        }

        var stale = new List<int>();
        foreach (int id in _views.Keys)
        {
            if (!alive.Contains(id))
            {
                stale.Add(id);
            }
        }

        for (int i = 0; i < stale.Count; i++)
        {
            _origins.Remove(stale[i]);
            Release(stale[i]);
        }

        RefreshJobs();
    }

    private void CreateView(EntityId entity)
    {
        ISimulation sim = _sim!;
        Building building = _world!.Get<Building>(entity);
        if (!sim.Content.Buildings.Contains(building.BuildingHandle))
        {
            return;
        }

        GridPosition at = _world!.Get<GridPosition>(entity);
        BuildingDef definition = sim.Content.Buildings[building.BuildingHandle];
        BuildingView view = Acquire();
        // 占地来自内容表（dev 已按源图内容还原），贴图本身按统一比例尺缩放。
        view.Position = new Vector2(
            at.X * _cellSize + definition.WidthCells * _cellSize * 0.5f,
            (at.Y + definition.HeightCells) * _cellSize);
        view.Configure(
            ResourceCatalog.Instance.BuildingTexture(definition.Id),
            definition.Id,
            definition.WidthCells,
            definition.HeightCells,
            _cellSize);
        _views[entity.Value] = view;
        _origins[entity.Value] = at;
    }

    /// <summary>读档重建时归还建筑节点到对象池，并清空实体映射。</summary>
    public void Clear()
    {
        foreach (BuildingView view in _views.Values)
        {
            view.SetProduction(0f, false);
            view.SetSelected(false);
            view.Visible = false;
            _pool.Push(view);
        }

        _views.Clear();
        _origins.Clear();
        _jobs.Clear();
    }

    /// <summary>
    /// 重新按当前世界里的未完成作业建立「建筑 → 作业」映射。
    /// StartFactoryJob 是运行期命令，不能只在 Bind 时扫一次。
    /// </summary>
    public void RefreshJobs()
    {
        _jobs.Clear();
        if (_sim is null || _world is null)
        {
            return;
        }

        var jobsByCell = new Dictionary<(int X, int Y), int>();
        foreach (EntityId jobEntity in _world.EntitiesWith<FactoryJob, GridPosition>())
        {
            FactoryJob job = _world.Get<FactoryJob>(jobEntity);
            if (job.Done)
            {
                continue;
            }

            GridPosition at = _world.Get<GridPosition>(jobEntity);
            jobsByCell[(at.X, at.Y)] = jobEntity.Value;
        }

        var entries = new List<KeyValuePair<int, GridPosition>>(_origins);
        for (int i = 0; i < entries.Count; i++)
        {
            int buildingId = entries[i].Key;
            GridPosition at = entries[i].Value;
            if (jobsByCell.TryGetValue((at.X, at.Y), out int jobId))
            {
                _jobs[buildingId] = jobId;
            }
            else if (_views.TryGetValue(buildingId, out BuildingView? idle))
            {
                idle.SetProduction(0f, false);
            }
        }
    }

    public void SetShadowStrength(float strength)
    {
        foreach (BuildingView view in _views.Values)
        {
            view.SetShadowStrength(strength);
        }
    }

    public void Select(int buildingId)
    {
        foreach ((int id, BuildingView view) in _views)
        {
            view.SetSelected(id == buildingId);
        }
    }

    public void OnTicked(long tick)
    {
        if (_sim is null || _world is null || tick % 10 != 0)
        {
            return;
        }

        RefreshJobs();
        foreach ((int buildingId, int jobId) in _jobs)
        {
            if (!_views.TryGetValue(buildingId, out BuildingView? view)
                || !_world.TryGet(new EntityId(jobId), out FactoryJob job))
            {
                continue;
            }

            long duration = job.EndTick - job.StartTick;
            float fraction = duration <= 0 ? 0f : (tick - job.StartTick) / (float)duration;
            view.SetProduction(fraction, !job.Done);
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

    private void Release(int id)
    {
        if (!_views.Remove(id, out BuildingView? view))
        {
            return;
        }

        view.SetProduction(0f, false);
        view.SetSelected(false);
        view.Visible = false;
        _pool.Push(view);
    }
}
