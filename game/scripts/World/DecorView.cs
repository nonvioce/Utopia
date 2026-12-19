using System;
using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Assets;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 静态装饰：按「簇」摆放的树带、花丛、石头、木箱、篱笆与干草垛。
/// 纯视觉，不占实体 id、不参与逻辑；耕地/道路/水面/建筑足迹与所有可点实体
/// （含 1 格缓冲）不摆装饰，保证可点击地块永远不被压住。
/// </summary>
public partial class DecorView : Node2D
{
    private const float ShadowTextureRadius = 16f;
    private const float AOTextureRadius = 32f;

    private readonly List<Sprite2D> _sprites = new();
    private readonly List<Sprite2D> _shadows = new();
    private readonly List<Sprite2D> _ao = new();
    private readonly List<TreeProp> _trees = new();
    private readonly List<SeasonProp> _seasonProps = new();
    private readonly HashSet<(int X, int Y)> _occupied = new();
    private readonly HashSet<(int X, int Y)> _farmland = new();
    private readonly HashSet<(int X, int Y)> _road = new();
    private float _shadowStrength = 0.55f;
    private Rect2I _pen;
    private bool _hasPen;
    private int _seasonIndex;
    private float _cellSize = WorldMetrics.CellSize;

    public int DecorCount => _sprites.Count;

    /// <summary>树冠装饰数量；smoke 与遮挡探针读取。</summary>
    public int TreeCount => _trees.Count;

    /// <summary>当前季节索引（0 春 .. 3 冬）；smoke 只读断言。</summary>
    public int SeasonIndex => _seasonIndex;

    /// <summary>丰收季装饰总数（干草垛 + 木桶）；smoke 只读断言。</summary>
    public int SeasonAccentTotal => _seasonProps.Count;

    /// <summary>当前季节可见的丰收季装饰数；smoke 只读断言。</summary>
    public int VisibleSeasonAccentCount { get; private set; }

    /// <summary>当前目标为淡出的树数量（目标值，不等动画）。</summary>
    public int OccludedTreeCount
    {
        get
        {
            int count = 0;
            foreach (TreeProp tree in _trees)
            {
                if (tree.Target < 1f)
                {
                    count++;
                }
            }

            return count;
        }
    }

    public void Bind(
        ISimulation sim,
        IWorldView world,
        MapDef map,
        float cellSize,
        bool decorate)
    {
        Clear();
        _cellSize = cellSize;

        if (decorate)
        {
            MarkOccupied(sim, world, map);
            AddEdgeTreeBelt(map);
            AddInteriorClusters(map);
            AddSeasonAccents(map);
        }

        SetSeason(sim.Date.SeasonIndex);
        BindPen(world, map);
        QueueRedraw();
    }


    private void BindPen(IWorldView world, MapDef map)
    {
        int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        foreach (EntityId entity in world.EntitiesWith<Animal, GridPosition>())
        {
            GridPosition at = world.Get<GridPosition>(entity);
            minX = Mathf.Min(minX, at.X);
            minY = Mathf.Min(minY, at.Y);
            maxX = Mathf.Max(maxX, at.X);
            maxY = Mathf.Max(maxY, at.Y);
        }

        if (minX == int.MaxValue)
        {
            _hasPen = false;
            return;
        }

        _hasPen = true;
        _pen = new Rect2I(
            Mathf.Max(1, minX - 1),
            Mathf.Max(1, minY - 1),
            Mathf.Min(map.Width - 2, maxX + 1) - Mathf.Max(1, minX - 1),
            Mathf.Min(map.Height - 2, maxY + 1) - Mathf.Max(1, minY - 1));
    }

    public override void _Draw()
    {
        if (!_hasPen)
        {
            return;
        }

        float left = _pen.Position.X * _cellSize;
        float top = _pen.Position.Y * _cellSize;
        float right = (_pen.Position.X + _pen.Size.X + 1) * _cellSize;
        float bottom = (_pen.Position.Y + _pen.Size.Y + 1) * _cellSize;

        var post = new Color(0.34f, 0.22f, 0.14f);
        var rail = new Color(0.76f, 0.58f, 0.36f);
        const float railWidth = 5f;
        float inset = 10f;

        // 上下两道横栏 + 左右两道竖栏。
        DrawLine(new Vector2(left, top + inset), new Vector2(right, top + inset), rail, railWidth);
        DrawLine(new Vector2(left, bottom - inset), new Vector2(right, bottom - inset), rail, railWidth);
        DrawLine(new Vector2(left + inset, top), new Vector2(left + inset, bottom), rail, railWidth);
        DrawLine(new Vector2(right - inset, top), new Vector2(right - inset, bottom), rail, railWidth);

        // 每格一根桩，围栏才有像素游戏的节奏。
        for (float x = left; x <= right + 1f; x += _cellSize)
        {
            DrawRect(new Rect2(x - 4f, top - 2f, 8f, 24f), post);
            DrawRect(new Rect2(x - 4f, bottom - 22f, 8f, 24f), post);
        }

        for (float y = top; y <= bottom + 1f; y += _cellSize)
        {
            DrawRect(new Rect2(left - 4f, y - 2f, 8f, 24f), post);
            DrawRect(new Rect2(right - 4f, y - 2f, 8f, 24f), post);
        }
    }

    private Sprite2D Add(Texture2D texture, int cellX, int cellY, float scale, bool withShadow, bool withAO = false)
    {
        float width = texture.GetWidth() * scale;
        float height = texture.GetHeight() * scale;
        float centerX = cellX * _cellSize + _cellSize * 0.5f;
        float feetY = (cellY + 1) * _cellSize - 2f;

        if (withShadow)
        {
            // 柔和阴影：压在脚下，半径按源图比例取。
            var shadow = new Sprite2D
            {
                Texture = ResourceCatalog.Instance.EntityShadow,
                Centered = true,
                Position = new Vector2(centerX, feetY),
                Scale = new Vector2(
                    WorldMetrics.PixelsToWorld(13f) / ShadowTextureRadius,
                    WorldMetrics.PixelsToWorld(4.5f) / ShadowTextureRadius),
                Modulate = new Color(0.07f, 0.10f, 0.06f, _shadowStrength),
            };
            AddChild(shadow);
            _shadows.Add(shadow);
        }

        if (withAO)
        {
            // 接触 AO：更小更深的椭圆，让物件「踩」在地上。
            var ao = new Sprite2D
            {
                Texture = ResourceCatalog.Instance.EntityShadow,
                Centered = true,
                Position = new Vector2(centerX, feetY + 1f),
                Scale = new Vector2(
                    WorldMetrics.PixelsToWorld(6f) / AOTextureRadius,
                    WorldMetrics.PixelsToWorld(2.2f) / AOTextureRadius),
                Modulate = new Color(0.05f, 0.07f, 0.04f, _shadowStrength * 0.55f),
            };
            AddChild(ao);
            _ao.Add(ao);
        }

        var sprite = new Sprite2D
        {
            Texture = texture,
            Centered = false,
            Position = new Vector2(
                cellX * _cellSize + (_cellSize - width) * 0.5f,
                (cellY + 1) * _cellSize - height),
            Scale = new Vector2(scale, scale),
        };
        AddChild(sprite);
        _sprites.Add(sprite);
        return sprite;
    }

    /// <summary>
    /// 用角色脚底位置更新树冠遮挡目标：树冠矩形与角色身体矩形相交时淡出。
    /// 只改 Modulate 目标，真正的插值在 <see cref="_Process"/>，避免频繁建 Tween。
    /// </summary>
    public void UpdateOcclusion(IReadOnlyList<Vector2> feet)
    {
        if (_trees.Count == 0)
        {
            return;
        }

        for (int i = 0; i < _trees.Count; i++)
        {
            TreeProp tree = _trees[i];
            tree.Target = 1f;
            for (int f = 0; f < feet.Count; f++)
            {
                if (tree.Rect.Intersects(WorldMetrics.ActorBodyRect(feet[f], _cellSize)))
                {
                    tree.Target = WorldMetrics.OccludedAlpha;
                    break;
                }
            }
        }
    }

    /// <summary>smoke 专用：把合成脚底放进首棵树的树冠，验证淡出目标确实生效。</summary>
    public bool ProbeOcclusion()
    {
        if (_trees.Count == 0)
        {
            return false;
        }

        TreeProp tree = _trees[_trees.Count / 2];
        Vector2 foot = new(tree.Rect.GetCenter().X, tree.Rect.End.Y + _cellSize * 0.3f);
        UpdateOcclusion(new[] { foot });
        bool faded = tree.Target < 1f;
        UpdateOcclusion(Array.Empty<Vector2>());
        return faded;
    }

    public override void _Process(double delta)
    {
        if (_trees.Count == 0)
        {
            return;
        }

        float step = 5f * (float)delta;
        for (int i = 0; i < _trees.Count; i++)
        {
            TreeProp tree = _trees[i];
            if (Mathf.IsEqualApprox(tree.Alpha, tree.Target))
            {
                continue;
            }

            tree.Alpha = Mathf.MoveToward(tree.Alpha, tree.Target, step);
            tree.Sprite.Modulate = new Color(1f, 1f, 1f, tree.Alpha);
        }
    }

    /// <summary>世界层统一调节阴影/AO 浓度：白天可见，夜里变淡。</summary>
    public void SetShadowStrength(float strength)
    {
        _shadowStrength = Mathf.Clamp(strength, 0f, 1f);
        foreach (Sprite2D shadow in _shadows)
        {
            shadow.Modulate = new Color(0.07f, 0.10f, 0.06f, _shadowStrength);
        }

        foreach (Sprite2D ao in _ao)
        {
            ao.Modulate = new Color(0.05f, 0.07f, 0.04f, _shadowStrength * 0.55f);
        }
    }

    private void Clear()
    {
        foreach (Sprite2D sprite in _sprites)
        {
            sprite.Visible = false;
            RemoveChild(sprite);
            sprite.QueueFree();
        }

        foreach (Sprite2D shadow in _shadows)
        {
            shadow.Visible = false;
            RemoveChild(shadow);
            shadow.QueueFree();
        }

        foreach (Sprite2D ao in _ao)
        {
            ao.Visible = false;
            RemoveChild(ao);
            ao.QueueFree();
        }

        _sprites.Clear();
        _shadows.Clear();
        _ao.Clear();
        _trees.Clear();
        _seasonProps.Clear();
        VisibleSeasonAccentCount = 0;
    }

    private sealed class SeasonProp
    {
        public Sprite2D Sprite = null!;
        public CanvasItem[] Nodes = Array.Empty<CanvasItem>();
        public int SeasonsMask;
    }

    private sealed class TreeProp
    {
        public Sprite2D Sprite = null!;
        public Rect2 Rect;
        public float Alpha = 1f;
        public float Target = 1f;
    }

    /// <summary>固定种子哈希：同一格永远得到同一结果，读档/重开不跳变。</summary>
    private static int Hash(int x, int y, int salt)
    {
        unchecked
        {
            int hash = x * 374761393 + y * 668265263 + salt * 1442695041;
            hash = (hash ^ (hash >> 13)) * 1274126177;
            return (hash ^ (hash >> 16)) & 0x7fffffff;
        }
    }
}
