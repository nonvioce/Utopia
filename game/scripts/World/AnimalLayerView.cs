using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Assets;
using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.World;

/// <summary>动物层：动物实体 id → 节点，走对象池，节点挂在共享 y 排序根下。</summary>
public partial class AnimalLayerView : Node
{
    /// <summary>空闲池上限；超过后归还的节点直接释放。</summary>
    public const int MaxPooled = 40;

    private readonly Dictionary<int, ActorView> _views = new();
    private readonly Dictionary<int, int> _handles = new();
    private readonly Stack<ActorView> _pool = new();
    private PackedScene _scene = null!;
    private Node2D _actorRoot = null!;
    private ISimulation? _sim;
    private IWorldView? _world;
    private float _cellSize;

    public int Count => _views.Count;

    public int PooledCount => _pool.Count;

    public int VisibleBubbleCount
    {
        get
        {
            int count = 0;
            foreach (ActorView view in _views.Values)
            {
                if (view.BubbleVisible)
                {
                    count++;
                }
            }

            return count;
        }
    }

    public int BubbleIconReadyCount
    {
        get
        {
            int count = 0;
            foreach (ActorView view in _views.Values)
            {
                if (view.BubbleHasIcon)
                {
                    count++;
                }
            }

            return count;
        }
    }

    /// <summary>收集可见动物脚底位置，供树冠/建筑遮挡淡出判定。</summary>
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

    public int AnimatedCount => _views.Count;

    public int ShadowCount => _views.Count;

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
        Sync();
    }

    /// <summary>运行期新增动物（例如商店购买）后立即补节点，不等 20 tick 对账。</summary>
    public void Refresh() => Sync();

    /// <summary>只补当前世界里还没有节点的动物；读档重建仍走 Clear + Bind。</summary>
    private void Sync()
    {
        if (_sim is null || _world is null)
        {
            return;
        }

        foreach (EntityId entity in _world.EntitiesWith<Animal, GridPosition>())
        {
            if (!_views.ContainsKey(entity.Value))
            {
                CreateView(entity);
            }
        }
    }

    private void CreateView(EntityId entity)
    {
        ISimulation sim = _sim!;
        Animal animal = _world!.Get<Animal>(entity);
        if (!sim.Content.Animals.Contains(animal.AnimalHandle))
        {
            return;
        }

        GridPosition at = _world!.Get<GridPosition>(entity);
        AnimalDef definition = sim.Content.Animals[animal.AnimalHandle];
        ResourceCatalog assets = ResourceCatalog.Instance;
        bool cow = definition.Id == "cow";
        ActorView view = Acquire();
        view.ConfigureIdle(
            assets.AnimalTexture(definition.Id),
            assets.AnimalFrameSize(definition.Id),
            baselinePx: assets.AnimalBaselinePx(definition.Id),
            idleRow: 0,
            idleFrameCount: 2,
            scale: WorldMetrics.Scale,
            minInterval: 1.1f,
            maxInterval: 2.6f,
            shadowRadiusX: cow ? 22f : 12f,
            shadowRadiusY: cow ? 7f : 4f,
            seed: entity.Value);
        view.SetTarget(CellCenter(at), instant: true);
        view.ResetProductBubble();
        _views[entity.Value] = view;
        _handles[entity.Value] = animal.AnimalHandle;
    }

    /// <summary>
    /// 动物产出：契约事件只带 AnimalHandle，没有单只实体 id；
    /// 对当前世界所有同模板动物显示产品图标气泡。减少动效时不显示。
    /// </summary>
    public int ShowProduction(int animalHandle, int cropHandle, int units)
    {
        if (_sim is null || UiMotion.ReducedMotion)
        {
            return 0;
        }

        if (!_sim.Content.Crops.Contains(cropHandle))
        {
            return 0;
        }

        CropDef product = _sim.Content.Crops[cropHandle];
        Texture2D icon = ResourceCatalog.Instance.CropIcon(product);
        int shown = 0;
        foreach ((int id, ActorView view) in _views)
        {
            if (_handles.TryGetValue(id, out int handle)
                && handle == animalHandle
                && view.ShowProductBubble(icon))
            {
                shown++;
            }
        }

        return shown;
    }

    /// <summary>由 WorldRoot 每帧推进所有动物头顶气泡计时。</summary>
    public void Advance(float delta)
    {
        if (delta <= 0f)
        {
            return;
        }

        foreach (ActorView view in _views.Values)
        {
            view.AdvanceProductBubble(delta);
        }
    }

    /// <summary>读档重建时归还动物节点到对象池，并清空实体映射。</summary>
    public void Clear()
    {
        foreach (ActorView view in _views.Values)
        {
            view.SetSelected(false);
            view.ResetProductBubble();
            view.Visible = false;
            ReturnToPool(view);
        }

        _views.Clear();
        _handles.Clear();
    }

    public void SetShadowStrength(float strength)
    {
        foreach (ActorView view in _views.Values)
        {
            view.SetShadowStrength(strength);
        }
    }

    public void Select(int animalId)
    {
        foreach ((int id, ActorView view) in _views)
        {
            view.SetSelected(id == animalId);
        }
    }

    public void OnTicked(long tick)
    {
        if (_sim is null || _world is null || tick % 20 != 0)
        {
            return;
        }

        foreach ((int id, ActorView view) in _views)
        {
            if (_world.TryGet(new EntityId(id), out GridPosition at))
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
        view.ResetProductBubble();
        _handles.Remove(id);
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
