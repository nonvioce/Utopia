using Funfun.Sim;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Assets;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 游客层：VisitorArrived/Departed 事件驱动节点取还，对象池复用。
/// 位置来自 Visitor 组件的 GridX/GridY，显示插值只发生在视图层。
/// </summary>
public partial class VisitorLayerView : Node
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

    /// <summary>收集可见游客脚底位置，供树冠/建筑遮挡淡出判定。</summary>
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

        foreach (EntityId entity in world.EntitiesWith<Visitor>())
        {
            Visitor visitor = world.Get<Visitor>(entity);
            Attach(entity.Value, visitor, instant: true);
        }
    }

    /// <summary>读档重建时归还游客节点到对象池，并清空实体映射。</summary>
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

    public void OnVisitorArrived(int visitorId)
    {
        if (_sim is null || _world is null || _views.ContainsKey(visitorId))
        {
            return;
        }

        var entity = new EntityId(visitorId);
        if (_world.TryGet(entity, out Visitor visitor))
        {
            Attach(visitorId, visitor, instant: true);
        }
    }

    public void OnVisitorDeparted(int visitorId)
    {
        if (!_views.Remove(visitorId, out ActorView? view))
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

    public void OnTicked(long tick)
    {
        if (_sim is null || _world is null || tick % 4 != 0)
        {
            return;
        }

        foreach ((int id, ActorView view) in _views)
        {
            if (_world.TryGet(new EntityId(id), out Visitor visitor))
            {
                view.SetTarget(Feet(visitor.GridX, visitor.GridY));
            }
        }
    }

    private void Attach(int id, Visitor visitor, bool instant)
    {
        ActorView view = Acquire();
        view.Configure(
            ResourceCatalog.Instance.VisitorSheet(id),
            ResourceCatalog.ActorFrameSize,
            baselinePx: ResourceCatalog.ActorBaselinePx,
            walkRow: 1,
            frameCount: 6,
            scale: WorldMetrics.Scale,
            animate: true,
            frameStride: 2);
        view.SetTarget(Feet(visitor.GridX, visitor.GridY), instant);
        _views[id] = view;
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
}
