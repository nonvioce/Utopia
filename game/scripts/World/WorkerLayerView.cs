using Funfun.Sim;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Assets;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 工人层：Worker 组件里的逻辑格坐标只作为目标位置；
/// 显示位置由 ActorView 在 _Process 里插值，静止时保持不动不抖。
/// </summary>
public partial class WorkerLayerView : Node
{
    /// <summary>空闲池上限；超过后归还的节点直接释放。</summary>
    public const int MaxPooled = 24;

    private readonly Dictionary<int, ActorView> _views = new();
    private readonly Stack<ActorView> _pool = new();
    private PackedScene _scene = null!;
    private Node2D _actorRoot = null!;
    private ISimulation? _sim;
    private IWorldView? _world;
    private float _cellSize;

    public int Count => _views.Count;

    public int PooledCount => _pool.Count;

    /// <summary>收集可见工人脚底位置，供树冠/建筑遮挡淡出判定。</summary>
    public void CollectFeet(List<Vector2> buffer)
    {
        foreach (ActorView view in _views.Values)
        {
            if (view.Visible)
            {
                buffer.Add(view.Position);
            }
        }
    }

    public override void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://scenes/world/ActorView.tscn");
    }

    public void Bind(ISimulation sim, IWorldView world, float cellSize, Node2D actorRoot)
    {
        _sim = sim;
        _world = world;
        _cellSize = cellSize;
        _actorRoot = actorRoot;
        Sync(addOnly: false);
    }

    /// <summary>按当前 Worker 实体增量对账：新雇补节点、解雇回收节点；不改任何模拟状态。</summary>
    public void Refresh()
    {
        Sync(addOnly: false);
    }

    /// <summary>读档重建时归还工人节点到对象池，并清空实体映射。</summary>
    public void SetShadowStrength(float strength)
    {
        foreach (ActorView view in _views.Values)
        {
            view.SetShadowStrength(strength);
        }
    }

    public void Clear()
    {
        foreach (ActorView view in _views.Values)
        {
            view.Visible = false;
            ReturnToPool(view);
        }

        _views.Clear();
    }

    public void OnTicked(long tick)
    {
        if (_sim is null || _world is null)
        {
            return;
        }

        // 实体增删由事件触发刷新；tick 上低频兜底一次，避免每 tick 扫 Worker 集合。
        if (tick % 30 == 0)
        {
            Sync(addOnly: true);
        }

        if (tick % 4 != 0)
        {
            return;
        }

        foreach ((int id, ActorView view) in _views)
        {
            if (!_world.TryGet(new EntityId(id), out Worker worker))
            {
                continue;
            }

            view.SetTarget(Feet(worker.GridX, worker.GridY));
            view.SetTint(worker.Activity switch
            {
                WorkerActivity.Resting => new Color(0.72f, 0.82f, 1f),
                WorkerActivity.Working => new Color(1f, 0.92f, 0.7f),
                _ => Colors.White,
            });
        }
    }

    /// <summary>只读 Worker 实体集合与模板，补/回收 actor 节点；addOnly 时不做回收。</summary>
    private void Sync(bool addOnly)
    {
        if (_sim is null || _world is null)
        {
            return;
        }

        IReadOnlyList<EntityId> workers = _world.EntitiesWith<Worker>();
        for (int i = 0; i < workers.Count; i++)
        {
            EntityId entity = workers[i];
            if (_views.ContainsKey(entity.Value))
            {
                continue;
            }

            Worker worker = _world.Get<Worker>(entity);
            ActorView view = Acquire();
            view.Configure(
                WorkerSheet(worker),
                ResourceCatalog.ActorFrameSize,
                baselinePx: ResourceCatalog.ActorBaselinePx,
                walkRow: 1,
                frameCount: 6,
                scale: WorldMetrics.Scale,
                animate: true,
                frameStride: 2);
            view.SetTarget(Feet(worker.GridX, worker.GridY), instant: true);
            _views[entity.Value] = view;
        }

        if (addOnly || workers.Count == _views.Count)
        {
            return;
        }

        var seen = new HashSet<int>();
        for (int i = 0; i < workers.Count; i++)
        {
            seen.Add(workers[i].Value);
        }

        var removed = new List<int>();
        foreach (int id in _views.Keys)
        {
            if (!seen.Contains(id))
            {
                removed.Add(id);
            }
        }

        for (int i = 0; i < removed.Count; i++)
        {
            Release(removed[i]);
        }
    }

    /// <summary>模板存在时用内容表 sprite_sheet；缺失时按句柄轮换，保证 always renderable。</summary>
    private Texture2D WorkerSheet(Worker worker)
    {
        if (_sim is not null && _sim.Content.Workers.Contains(worker.WorkerHandle))
        {
            return ResourceCatalog.Instance.WorkerSheet(_sim.Content.Workers[worker.WorkerHandle]);
        }

        return ResourceCatalog.Instance.WorkerSheet(worker.WorkerHandle);
    }

    private Vector2 Feet(int x, int y) =>
        new(x * _cellSize + _cellSize * 0.5f, (y + 1) * _cellSize);

    private ActorView Acquire()
    {
        ActorView view;
        if (_pool.Count > 0)
        {
            view = _pool.Pop();
            view.Visible = true;
        }
        else
        {
            view = _scene.Instantiate<ActorView>();
            _actorRoot.AddChild(view);
        }

        return view;
    }

    private void Release(int id)
    {
        if (!_views.Remove(id, out ActorView? view))
        {
            return;
        }

        view.Visible = false;
        ReturnToPool(view);
    }

    private void ReturnToPool(ActorView view)
    {
        if (_pool.Count < MaxPooled)
        {
            _pool.Push(view);
            return;
        }

        view.QueueFree();
    }
}
