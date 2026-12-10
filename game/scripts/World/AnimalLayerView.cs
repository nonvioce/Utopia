using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Assets;
using Godot;

namespace Funfun.Game.World;

/// <summary>动物层：动物实体 id → 节点，走对象池，节点挂在共享 y 排序根下。</summary>
public partial class AnimalLayerView : Node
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

        foreach (EntityId entity in sim.World.EntitiesWith<Animal, GridPosition>())
        {
            Animal animal = sim.World.Get<Animal>(entity);
            GridPosition at = sim.World.Get<GridPosition>(entity);
            if (!sim.Content.Animals.Contains(animal.AnimalHandle))
            {
                continue;
            }

            AnimalDef definition = sim.Content.Animals[animal.AnimalHandle];
            ResourceCatalog assets = ResourceCatalog.Instance;
            ActorView view = Acquire();
            view.Configure(
                assets.AnimalTexture(definition.Id),
                assets.AnimalFrameSize(definition.Id),
                baselinePx: assets.AnimalBaselinePx(definition.Id),
                walkRow: 0,
                frameCount: 1,
                scale: WorldMetrics.Scale,
                animate: false);
            view.SetTarget(CellCenter(at), instant: true);
            _views[entity.Value] = view;
        }
    }

    public void OnTicked(long tick)
    {
        if (_sim is null || tick % 20 != 0)
        {
            return;
        }

        foreach ((int id, ActorView view) in _views)
        {
            if (_sim.World.TryGet(new EntityId(id), out GridPosition at))
            {
                view.SetTarget(CellCenter(at));
            }
        }
    }

    private Vector2 CellCenter(GridPosition at) =>
        new(at.X * _cellSize + _cellSize * 0.5f, (at.Y + 1) * _cellSize);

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
