using System;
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
    /// <summary>空闲池上限；超过后归还的节点直接释放。</summary>
    public const int MaxPooled = 16;

    private readonly Dictionary<int, ActorView> _views = new();
    private readonly HashSet<int> _trees = new();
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

    /// <summary>当前目标为淡出的采集树数量；smoke 探针读取。</summary>
    public int OccludedTreeCount
    {
        get
        {
            int count = 0;
            foreach (int handle in _trees)
            {
                if (_views.TryGetValue(handle, out ActorView? view) && view.OcclusionTarget < 1f)
                {
                    count++;
                }
            }

            return count;
        }
    }

    /// <summary>采集树冠遮住身后角色时淡出；山石不参与。</summary>
    public void UpdateOcclusion(IReadOnlyList<Vector2> feet)
    {
        foreach (int handle in _trees)
        {
            if (!_views.TryGetValue(handle, out ActorView? view))
            {
                continue;
            }

            bool fade = false;
            if (feet.Count > 0)
            {
                Rect2 canopy = view.SpriteWorldRect;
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

            view.SetOcclusionTarget(fade ? WorldMetrics.OccludedAlpha : 1f);
        }
    }

    /// <summary>smoke 专用：合成脚底放进首棵采集树树冠，验证淡出目标生效后恢复。</summary>
    public bool ProbeOcclusion()
    {
        foreach (int handle in _trees)
        {
            if (!_views.TryGetValue(handle, out ActorView? view))
            {
                continue;
            }

            Rect2 canopy = view.SpriteWorldRect;
            if (canopy.Size.X <= 0f || canopy.Size.Y <= 0f)
            {
                continue;
            }

            // 脚底在树冠落地点上方（角色站在树后）才能触发淡出。
            Vector2 foot = new(canopy.GetCenter().X, canopy.End.Y - _cellSize * 0.3f);
            UpdateOcclusion(new[] { foot });
            bool faded = view.OcclusionTarget < 1f;
            UpdateOcclusion(Array.Empty<Vector2>());
            return faded;
        }

        return false;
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
        _trees.Clear();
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
        if (tree)
        {
            _trees.Add(handle);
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
