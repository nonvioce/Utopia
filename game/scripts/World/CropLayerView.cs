using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Assets;
using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 作物层：地块 id → 作物精灵；精灵从对象池取还，避免反复建删节点。
/// 附带阶段弹跳与成熟淡金闪两组短动画，状态按 plotId 存，全部受减少动效门控。
/// </summary>
public partial class CropLayerView : Node2D
{
    public const float StageBounceSeconds = 0.12f;
    public const float MatureFlashSeconds = 0.45f;
    public const float BounceStartFactor = 0.84f;
    public const float BouncePeakFactor = 1.12f;

    /// <summary>空闲精灵池上限；超过后归还的精灵直接释放。</summary>
    public const int MaxPooled = 96;

    private static readonly Color MatureTint = new(1f, 1f, 0.86f);
    private static readonly Color FlashTint = new(1f, 0.96f, 0.62f);

    private struct CropAnimState
    {
        public float BounceLeft;
        public float FlashLeft;
        public bool Flashed;
    }

    private readonly Dictionary<int, Sprite2D> _active = new();
    private readonly Dictionary<int, CropAnimState> _states = new();
    private readonly List<int> _advanceScratch = new();
    private readonly Stack<Sprite2D> _pool = new();
    private ISimulation? _sim;
    private IWorldView? _world;
    private float _cellSize;
    private int _stageBounceTriggered;
    private int _matureFlashTriggered;

    public int ActiveCount => _active.Count;

    public int PooledCount => _pool.Count;

    public int StageBounceTriggeredCount => _stageBounceTriggered;

    public int MatureFlashTriggeredCount => _matureFlashTriggered;

    public int ActiveBounceCount
    {
        get
        {
            int count = 0;
            foreach (CropAnimState state in _states.Values)
            {
                if (state.BounceLeft > 0f)
                {
                    count++;
                }
            }

            return count;
        }
    }

    public int ActiveFlashCount
    {
        get
        {
            int count = 0;
            foreach (CropAnimState state in _states.Values)
            {
                if (state.FlashLeft > 0f)
                {
                    count++;
                }
            }

            return count;
        }
    }

    public float CropScaleOf(int plotId) =>
        _active.TryGetValue(plotId, out Sprite2D? sprite) && sprite is not null
            ? sprite.Scale.X
            : WorldMetrics.Scale;

    public Color CropModulateOf(int plotId) =>
        _active.TryGetValue(plotId, out Sprite2D? sprite) && sprite is not null
            ? sprite.Modulate
            : Colors.White;

    public bool IsBouncing(int plotId) =>
        _states.TryGetValue(plotId, out CropAnimState state) && state.BounceLeft > 0f;

    public bool IsFlashing(int plotId) =>
        _states.TryGetValue(plotId, out CropAnimState state) && state.FlashLeft > 0f;

    public bool HasFlashed(int plotId) =>
        _states.TryGetValue(plotId, out CropAnimState state) && state.Flashed;

    /// <summary>smoke 用：当前显示金色四角提示的作物精灵数。</summary>
    public int VisibleMatureMarkerCount
    {
        get
        {
            int count = 0;
            foreach (Sprite2D sprite in _active.Values)
            {
                for (int i = 0; i < sprite.GetChildCount(); i++)
                {
                    if (sprite.GetChild(i) is MatureMarker marker && marker.Visible)
                    {
                        count++;
                        break;
                    }
                }
            }

            return count;
        }
    }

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

        _states.Clear();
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
        ApplyState(sprite, GetState(plotId), crop.Mature);
        SetMatureMarker(sprite, crop.Mature);
        sprite.Visible = true;
    }

    /// <summary>阶段切换：0.12s 弹跳缩放（0.84 → 1.12 → 1.0）；减少动效时不启动。</summary>
    public bool StartStageBounce(int plotId)
    {
        if (UiMotion.ReducedMotion || !_active.TryGetValue(plotId, out Sprite2D? sprite) || sprite is null)
        {
            return false;
        }

        CropAnimState state = GetState(plotId);
        state.BounceLeft = StageBounceSeconds;
        _states[plotId] = state;
        _stageBounceTriggered++;
        ApplyState(sprite, state, sprite.Texture is not null && IsMatureSprite(plotId));
        return true;
    }

    /// <summary>成熟：每个作物生命周期只播一次淡金闪烁；减少动效时不启动。</summary>
    public bool StartMatureFlash(int plotId)
    {
        if (UiMotion.ReducedMotion || !_active.TryGetValue(plotId, out Sprite2D? sprite) || sprite is null)
        {
            return false;
        }

        CropAnimState state = GetState(plotId);
        if (state.Flashed)
        {
            return false;
        }

        state.Flashed = true;
        state.FlashLeft = MatureFlashSeconds;
        _states[plotId] = state;
        _matureFlashTriggered++;
        ApplyState(sprite, state, mature: true);
        return true;
    }

    /// <summary>由 WorldRoot 每帧推进阶段弹跳与成熟闪；smoke 可用固定步长直接调用。</summary>
    public void Advance(float delta)
    {
        if (delta <= 0f || _states.Count == 0)
        {
            return;
        }

        _advanceScratch.Clear();
        _advanceScratch.AddRange(_states.Keys);
        for (int i = 0; i < _advanceScratch.Count; i++)
        {
            int plotId = _advanceScratch[i];
            CropAnimState state = _states[plotId];
            if (state.BounceLeft <= 0f && state.FlashLeft <= 0f)
            {
                continue;
            }

            if (state.BounceLeft > 0f)
            {
                state.BounceLeft = Mathf.Max(0f, state.BounceLeft - delta);
            }

            if (state.FlashLeft > 0f)
            {
                state.FlashLeft = Mathf.Max(0f, state.FlashLeft - delta);
            }

            _states[plotId] = state;
            if (_active.TryGetValue(plotId, out Sprite2D? sprite) && sprite is not null)
            {
                bool mature = state.Flashed || IsMatureSprite(plotId);
                ApplyState(sprite, state, mature);
            }
        }
    }

    private CropAnimState GetState(int plotId) =>
        _states.TryGetValue(plotId, out CropAnimState state) ? state : default;

    private bool IsMatureSprite(int plotId)
    {
        if (_sim is null || _world is null)
        {
            return false;
        }

        var entity = new EntityId(plotId);
        return _world.TryGet(entity, out Crop crop) && crop.Mature;
    }

    private static void ApplyState(Sprite2D sprite, CropAnimState state, bool mature)
    {
        float baseScale = WorldMetrics.Scale;
        float factor = 1f;
        if (state.BounceLeft > 0f)
        {
            float t = 1f - Mathf.Clamp(state.BounceLeft / StageBounceSeconds, 0f, 1f);
            factor = t < 0.5f
                ? Mathf.Lerp(BounceStartFactor, BouncePeakFactor, t * 2f)
                : Mathf.Lerp(BouncePeakFactor, 1f, (t - 0.5f) * 2f);
        }

        sprite.Scale = new Vector2(baseScale * factor, baseScale * factor);
        Color tint = mature ? MatureTint : Colors.White;
        if (state.FlashLeft > 0f)
        {
            float p = 1f - Mathf.Clamp(state.FlashLeft / MatureFlashSeconds, 0f, 1f);
            float eased = 1f - (1f - p) * (1f - p);
            tint = FlashTint.Lerp(MatureTint, eased);
        }

        sprite.Modulate = tint;
    }

    /// <summary>成熟提示角标挂在精灵下，跟对象池一起复用；非成熟时只隐藏不建删。</summary>
    private static void SetMatureMarker(Sprite2D sprite, bool mature)
    {
        MatureMarker? marker = null;
        for (int i = 0; i < sprite.GetChildCount(); i++)
        {
            if (sprite.GetChild(i) is MatureMarker existing)
            {
                marker = existing;
                break;
            }
        }

        if (marker is null)
        {
            marker = new MatureMarker();
            sprite.AddChild(marker);
        }

        marker.Visible = mature;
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
        float baseScale = WorldMetrics.Scale;
        sprite.Scale = new Vector2(baseScale, baseScale);
        sprite.Modulate = Colors.White;
        _states.Remove(plotId);
        if (_pool.Count < MaxPooled)
        {
            _pool.Push(sprite);
            return;
        }

        sprite.QueueFree();
    }
}
