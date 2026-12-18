using System.Collections.Generic;
using Funfun.Game.Assets;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 车辆层：<see cref="Vehicle"/> 实体的 GridX/Y → 矿车精灵，走对象池。
/// 位置每 20 tick 兜底对账；dev 车辆恒为 Idle，正式模拟层接管移动后无需改本层。
/// </summary>
public partial class VehicleLayerView : Node
{
    /// <summary>空闲池上限；超过后归还的节点直接释放。</summary>
    public const int MaxPooled = 8;

    private readonly Dictionary<int, ActorView> _views = new();
    private readonly Stack<ActorView> _pool = new();
    private PackedScene _scene = null!;
    private Node2D _actorRoot = null!;
    private ISimulation? _sim;
    private IWorldView? _world;
    private float _cellSize;

    public int Count => _views.Count;

    public int PooledCount => _pool.Count;

    public override void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://scenes/world/ActorView.tscn");
    }

    public void Bind(ISimulation sim, IWorldView world, float cellSize, Node2D actorRoot)
    {
        Clear();
        _sim = sim;
        _world = world;
        _cellSize = cellSize;
        _actorRoot = actorRoot;
        Sync(addOnly: false);
    }

    /// <summary>买车后立即补节点；读档重建走 Clear + Bind。</summary>
    public void Refresh() => Sync(addOnly: false);

    public void Select(int vehicleValue)
    {
        foreach ((int id, ActorView view) in _views)
        {
            view.SetSelected(id == vehicleValue);
        }
    }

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
            view.SetSelected(false);
            view.Visible = false;
            ReturnToPool(view);
        }

        _views.Clear();
    }

    public void OnTicked(long tick)
    {
        if (_sim is null || _world is null || tick % 20 != 0)
        {
            return;
        }

        foreach ((int id, ActorView view) in _views)
        {
            if (_world!.TryGet(new EntityId(id), out Vehicle vehicle))
            {
                view.SetTarget(Feet(vehicle.GridX, vehicle.GridY));
            }
        }
    }

    private void Sync(bool addOnly)
    {
        if (_sim is null || _world is null)
        {
            return;
        }

        var seen = new HashSet<int>();
        IReadOnlyList<EntityId> vehicles = _world!.EntitiesWith<Vehicle>();
        for (int i = 0; i < vehicles.Count; i++)
        {
            EntityId entity = vehicles[i];
            Vehicle vehicle = _world!.Get<Vehicle>(entity);
            seen.Add(entity.Value);
            if (_views.TryGetValue(entity.Value, out ActorView? existing))
            {
                existing.SetTarget(Feet(vehicle.GridX, vehicle.GridY));
                continue;
            }

            CreateView(entity, vehicle);
        }

        if (addOnly || seen.Count == _views.Count)
        {
            return;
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

    private void CreateView(EntityId entity, Vehicle vehicle)
    {
        ResourceCatalog assets = ResourceCatalog.Instance;
        string type = _sim is not null && _sim.Content.Vehicles.Contains(vehicle.VehicleHandle)
            ? _sim.Content.Vehicles[vehicle.VehicleHandle].Type
            : string.Empty;
        int row = ResourceCatalog.VehicleIdleRow(type);
        var frame = new AtlasTexture
        {
            Atlas = assets.VehicleSheet,
            Region = new Rect2(
                0,
                row * ResourceCatalog.VehicleFrameSize.Y,
                ResourceCatalog.VehicleFrameSize.X,
                ResourceCatalog.VehicleFrameSize.Y),
        };

        ActorView view = Acquire();
        view.ConfigureStatic(
            frame,
            baselinePx: ResourceCatalog.VehicleBaselinePx,
            scale: WorldMetrics.Scale,
            shadowRadiusX: 16f,
            shadowRadiusY: 5f);
        view.SetTarget(Feet(vehicle.GridX, vehicle.GridY), instant: true);
        _views[entity.Value] = view;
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
