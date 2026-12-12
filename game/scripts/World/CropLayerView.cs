using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Assets;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 作物层：地块 id → 作物精灵；精灵从对象池取还，避免反复建删节点。
/// </summary>
public partial class CropLayerView : Node2D
{
    private readonly Dictionary<int, Sprite2D> _active = new();
    private readonly Stack<Sprite2D> _pool = new();
    private ISimulation? _sim;
    private IWorldView? _world;
    private float _cellSize;

    public int ActiveCount => _active.Count;

    /// <summary>作物精灵子节点数（含池中隐藏节点）；压测用它断言节点不增长。</summary>
    public int NodeCount => GetChildCount();

    public void Bind(ISimulation sim, IWorldView world, float cellSize)
    {
        _sim = sim;
        _world = world;
        _cellSize = cellSize;
    }

    /// <summary>读档重建时把在用精灵全部还回对象池，池本身保留复用。</summary>
    public void Clear()
    {
        var active = new List<int>(_active.Keys);
        for (int i = 0; i < active.Count; i++)
        {
            Release(active[i]);
        }
    }

    public void Refresh(int plotId)
    {
        if (_sim is null || _world is null)
        {
            return;
        }

        var entity = new EntityId(plotId);
        if (!_world.TryGet(entity, out Crop crop))
        {
            Release(plotId);
            return;
        }

        if (!_world.TryGet(entity, out GridPosition position))
        {
            Release(plotId);
            return;
        }

        Sprite2D sprite = Acquire(plotId);
        CropDef definition = _sim.Content.Crops[crop.CropHandle];
        sprite.Texture = ResourceCatalog.Instance.CropTexture(definition, crop.Stage, crop.Mature);
        sprite.Position = new Vector2(position.X * _cellSize, position.Y * _cellSize);
        float scale = WorldMetrics.Scale;
        sprite.Scale = new Vector2(scale, scale);
        sprite.Modulate = crop.Mature ? new Color(1f, 1f, 0.86f) : Colors.White;
        sprite.Visible = true;
    }

    public void RefreshAll()
    {
        foreach (int plotId in _active.Keys)
        {
            Refresh(plotId);
        }
    }

    private Sprite2D Acquire(int plotId)
    {
        if (_active.TryGetValue(plotId, out Sprite2D? existing) && existing is not null)
        {
            return existing;
        }

        Sprite2D sprite;
        if (_pool.Count > 0)
        {
            sprite = _pool.Pop();
        }
        else
        {
            sprite = new Sprite2D { Centered = false, ZIndex = 2 };
            AddChild(sprite);
        }

        _active[plotId] = sprite;
        return sprite;
    }

    private void Release(int plotId)
    {
        if (!_active.Remove(plotId, out Sprite2D? sprite) || sprite is null)
        {
            return;
        }

        sprite.Visible = false;
        sprite.Texture = null;
        _pool.Push(sprite);
    }
}
