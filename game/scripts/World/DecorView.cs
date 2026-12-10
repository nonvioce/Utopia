using Funfun.Sim.Content;
using Funfun.Game.Assets;
using Godot;

namespace Funfun.Game.World;

/// <summary>静态装饰：树、花、谷仓、房屋；纯视觉，不参与逻辑，不占实体 id。</summary>
public partial class DecorView : Node2D
{
    private readonly List<Sprite2D> _sprites = new();

    public void Bind(MapDef map, float cellSize)
    {
        Clear();

        Add(ResourceCatalog.Instance.TreeSprite, new Vector2(0.1f, 0.2f), cellSize, 1.5f);
        Add(ResourceCatalog.Instance.TreeSprite, new Vector2(9.05f, 0.15f), cellSize, 1.5f);
        Add(ResourceCatalog.Instance.TreeSprite, new Vector2(0.05f, 8.85f), cellSize, 1.5f);
        Add(ResourceCatalog.Instance.TreeSprite, new Vector2(9.0f, 8.8f), cellSize, 1.5f);
        Add(ResourceCatalog.Instance.FlowerSprite, new Vector2(0.1f, 3.1f), cellSize, 1.5f);
        Add(ResourceCatalog.Instance.FlowerSprite, new Vector2(9.05f, 6.1f), cellSize, 1.5f);

        Sprite2D barn = Add(ResourceCatalog.Instance.Barn, new Vector2(7.7f, -0.35f), cellSize, 0.45f);
        barn.ZIndex = -1;
        Sprite2D house = Add(ResourceCatalog.Instance.House, new Vector2(-0.1f, 6.9f), cellSize, 0.5f);
        house.ZIndex = -1;
    }

    private Sprite2D Add(Texture2D texture, Vector2 cell, float cellSize, float scale)
    {
        var sprite = new Sprite2D
        {
            Texture = texture,
            Centered = false,
            Position = cell * cellSize,
            Scale = new Vector2(scale, scale),
        };
        AddChild(sprite);
        _sprites.Add(sprite);
        return sprite;
    }

    private void Clear()
    {
        foreach (Sprite2D sprite in _sprites)
        {
            sprite.QueueFree();
        }

        _sprites.Clear();
    }
}
