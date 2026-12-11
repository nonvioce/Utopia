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
    private readonly Dictionary<int, ActorView> _views = new();
    private readonly Stack<ActorView> _pool = new();
    private PackedScene _scene = null!;
    private Node2D _actorRoot = null!;
    private ISimulation? _sim;
    private float _cellSize;

    public int Count => _views.Count;

    public override void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://scenes/world/ActorView.tscn");
    }

    public void Bind(ISimulation sim, float cellSize, Node2D actorRoot)
    {
        _sim = sim;
        _cellSize = cellSize;
        _actorRoot = actorRoot;

        int index = 0;
        foreach (EntityId entity in sim.World.EntitiesWith<Worker>())
        {
            Worker worker = sim.World.Get<Worker>(entity);
            ResourceCatalog assets = ResourceCatalog.Instance;
            ActorView view = Acquire();
            view.Configure(
                assets.WorkerSheet(index),
                ResourceCatalog.ActorFrameSize,
                baselinePx: ResourceCatalog.ActorBaselinePx,
                walkRow: 1,
                frameCount: 6,
                scale: WorldMetrics.Scale,
                animate: true,
                frameStride: 2);
            view.SetTarget(Feet(worker.GridX, worker.GridY), instant: true);
            _views[entity.Value] = view;
            index++;
        }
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
            _pool.Push(view);
        }

        _views.Clear();
    }

    public void OnTicked(long tick)
    {
        if (_sim is null || tick % 4 != 0)
        {
            return;
        }

        foreach ((int id, ActorView view) in _views)
        {
            if (!_sim.World.TryGet(new EntityId(id), out Worker worker))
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
        _pool.Push(view);
    }
}
