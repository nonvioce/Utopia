using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Assets;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 静态装饰：边缘树木、花丛、畜栏围栏。纯视觉，不占实体 id、不参与逻辑。
/// 树木/花按统一比例尺（源图 16px → 世界 48px）落位，底部对齐格子底边。
/// 围栏范围由动物实际格坐标推出，保证动物始终被围在栏内。
/// </summary>
public partial class DecorView : Node2D
{
    private const float ShadowTextureRadius = 32f;

    private readonly List<Sprite2D> _sprites = new();
    private readonly List<Sprite2D> _shadows = new();
    private float _shadowStrength = 0.55f;
    private Rect2I _pen;
    private bool _hasPen;
    private float _cellSize = WorldMetrics.CellSize;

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
            // 地图四角/边缘的树带，给纯草地边缘一层过渡。
            int[,] trees =
            {
                { 1, 1 }, { 2, 1 }, { 1, 3 }, { 6, 1 }, { 8, 1 },
                { 1, 16 }, { 2, 17 }, { 6, 19 }, { 6, 22 }, { 7, 24 },
                { 11, 28 }, { 13, 29 }, { 16, 29 }, { 19, 28 }, { 21, 29 },
                { 26, 3 }, { 25, 7 }, { 26, 12 }, { 25, 16 }, { 26, 21 }, { 25, 25 },
                { 24, 20 }, { 22, 23 }, { 21, 26 }, { 3, 4 }, { 20, 26 },
            };
            for (int i = 0; i < trees.GetLength(0); i++)
            {
                Add(ResourceCatalog.Instance.TreeSprite, trees[i, 0], trees[i, 1], WorldMetrics.Scale, withShadow: true);
            }

            int[,] flowers =
            {
                { 3, 2 }, { 6, 3 }, { 12, 2 }, { 4, 16 }, { 7, 21 },
                { 12, 28 }, { 14, 29 }, { 17, 28 }, { 20, 29 }, { 5, 4 },
                { 23, 6 }, { 26, 9 }, { 23, 16 }, { 24, 24 }, { 22, 28 },
            };
            for (int i = 0; i < flowers.GetLength(0); i++)
            {
                Add(ResourceCatalog.Instance.FlowerSprite, flowers[i, 0], flowers[i, 1], WorldMetrics.Scale);
            }
        }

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

    private void Add(Texture2D texture, int cellX, int cellY, float scale, bool withShadow = false)
    {
        float width = texture.GetWidth() * scale;
        float height = texture.GetHeight() * scale;
        if (withShadow)
        {
            // 树影先加，树贴图后加，保证阴影压在树根下面；
            // 半径按源图树冠比例取，树干不会被一团黑饼盖住。
            var shadow = new Sprite2D
            {
                Texture = ResourceCatalog.Instance.SoftShadow,
                Centered = true,
                Position = new Vector2(cellX * _cellSize + _cellSize * 0.5f, (cellY + 1) * _cellSize - 2f),
                Scale = new Vector2(
                    WorldMetrics.PixelsToWorld(13f) / ShadowTextureRadius,
                    WorldMetrics.PixelsToWorld(4.5f) / ShadowTextureRadius),
                Modulate = new Color(0.07f, 0.10f, 0.06f, _shadowStrength),
            };
            AddChild(shadow);
            _shadows.Add(shadow);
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
    }

    /// <summary>世界层统一调节树影浓度：白天可见，夜里变淡。</summary>
    public void SetShadowStrength(float strength)
    {
        _shadowStrength = Mathf.Clamp(strength, 0f, 1f);
        foreach (Sprite2D shadow in _shadows)
        {
            shadow.Modulate = new Color(0.07f, 0.10f, 0.06f, _shadowStrength);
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

        _sprites.Clear();
        _shadows.Clear();
    }
}
