using System;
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
    /// <summary>空闲池上限；超过后归还的节点直接释放。</summary>
    public const int MaxPooled = 32;

    private readonly Dictionary<int, BuildingView> _views = new();
    private readonly Dictionary<int, GridPosition> _origins = new();
    private readonly Dictionary<int, int> _jobs = new();
    private readonly Dictionary<int, float> _occlusionTargets = new();
    private readonly Stack<BuildingView> _pool = new();
    private PackedScene _scene = null!;
    private Node2D _actorRoot = null!;
    private ISimulation? _sim;
    private IWorldView? _world;
    private float _cellSize;

    public int Count => _views.Count;

    public int PooledCount => _pool.Count;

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
            ReturnToPool(view);
        }

        _views.Clear();
        _origins.Clear();
        _jobs.Clear();
        _occlusionTargets.Clear();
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

    /// <summary>当前目标为淡出的建筑数；smoke 探针读取。</summary>
    public int OccludedBuildingCount
    {
        get
        {
            int count = 0;
            foreach (float target in _occlusionTargets.Values)
            {
                if (target < 1f)
                {
                    count++;
                }
            }

            return count;
        }
    }

    /// <summary>
    /// 角色脚底在建筑身后（脚底 Y 不高于建筑落地点）且身体矩形压到建筑主体时，
    /// 建筑淡出；只改视觉 alpha，不参与拾取与规则。
    /// </summary>
    public void UpdateOcclusion(IReadOnlyList<Vector2> feet)
    {
        foreach ((int id, BuildingView view) in _views)
        {
            bool fade = false;
            if (feet.Count > 0)
            {
                Rect2 canopy = view.CanopyWorldRect;
                for (int i = 0; i < feet.Count; i++)
                {
                    Vector2 foot = feet[i];
                    if (foot.Y <= view.FeetY + 2f
                        && canopy.Intersects(WorldMetrics.ActorBodyRect(foot, _cellSize)))
                    {
                        fade = true;
                        break;
                    }
                }
            }

            _occlusionTargets[id] = fade ? WorldMetrics.OccludedAlpha : 1f;
        }
    }

    /// <summary>smoke 专用：合成脚底放进首栋建筑主体，验证淡出目标生效后恢复。</summary>
    public bool ProbeOcclusion()
    {
        if (_views.Count == 0)
        {
            return false;
        }

        int probeId = 0;
        bool found = false;
        Rect2 rect = default;
        foreach ((int id, BuildingView view) in _views)
        {
            Rect2 candidate = view.CanopyWorldRect;
            if (candidate.Size.X > 0f && candidate.Size.Y > 0f)
            {
                probeId = id;
                rect = candidate;
                found = true;
                break;
            }
        }

        if (!found)
        {
            return false;
        }

        // 脚底在建筑落地点上方（角色站在建筑身后）才能触发淡出。
        Vector2 foot = new(rect.GetCenter().X, rect.End.Y - _cellSize * 0.3f);
        UpdateOcclusion(new[] { foot });
        bool faded = _occlusionTargets.TryGetValue(probeId, out float target)
            && target < 1f;
        UpdateOcclusion(Array.Empty<Vector2>());
        return faded;
    }

    public override void _Process(double delta)
    {
        if (_views.Count == 0)
        {
            return;
        }

        float step = 6f * (float)delta;
        foreach ((int id, BuildingView view) in _views)
        {
            float target = _occlusionTargets.TryGetValue(id, out float value) ? value : 1f;
            if (!Mathf.IsEqualApprox(view.OcclusionAlpha, target))
            {
                view.SetOcclusionAlpha(Mathf.MoveToward(view.OcclusionAlpha, target, step));
            }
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
        ReturnToPool(view);
        _occlusionTargets.Remove(id);
    }

    private void ReturnToPool(BuildingView view)
    {
        if (_pool.Count < MaxPooled)
        {
            _pool.Push(view);
            return;
        }

        view.QueueFree();
    }
}
