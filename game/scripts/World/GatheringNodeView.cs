using System.Collections.Generic;
using Funfun.Game.Assets;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 采集点层：按 <c>Content.GatheringNodes</c> 的 X/Y 摆静态树木 / 山石。
/// 坐标只来自内容表，状态只来自 <see cref="GatherNode"/>；本层不判断能否采集。
/// </summary>
public partial class GatheringNodeView : Node
{
    private readonly Dictionary<int, ActorView> _views = new();
    private readonly Stack<ActorView> _pool = new();
    private PackedScene _scene = null!;
    private Node2D _actorRoot = null!;
    private ISimulation? _sim;
    private IWorldView? _world;
    private float _cellSize;

    public int Count => _views.Count;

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
        Sync();
    }

    /// <summary>只读内容表补齐缺失节点；内容表在会话内不变，通常一次建满。</summary>
    public void Refresh() => Sync();

    public void Select(int entityValue)
    {
        int selectedHandle = -1;
        if (_sim is not null
            && _world is not null
            && entityValue != 0
            && _world.TryGet(new EntityId(entityValue), out GatherNode node))
        {
            selectedHandle = node.NodeHandle;
        }

        foreach ((int handle, ActorView view) in _views)
        {
            view.SetSelected(handle == selectedHandle);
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
            _pool.Push(view);
        }

        _views.Clear();
    }

    private void Sync()
    {
        if (_sim is null)
        {
            return;
        }

        IContentTable<GatheringNodeDef> nodes = _sim.Content.GatheringNodes;
        for (int handle = 0; handle < nodes.Count; handle++)
        {
            if (!_views.ContainsKey(handle))
            {
                CreateView(handle, nodes[handle]);
            }
        }
    }

    private void CreateView(int handle, GatheringNodeDef definition)
    {
        bool tree = definition.Kind == GatheringKind.Tree;
        ResourceCatalog assets = ResourceCatalog.Instance;
        ActorView view = Acquire();
        view.ConfigureStatic(
            tree ? assets.GatheringTreeSprite : assets.RockSprite,
            baselinePx: tree ? 32 : 16,
            scale: WorldMetrics.Scale,
            shadowRadiusX: tree ? 22f : 14f,
            shadowRadiusY: tree ? 7f : 5f);
        view.SetTarget(Feet(definition.X, definition.Y), instant: true);
        _views[handle] = view;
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
