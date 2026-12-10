using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.Assets;

/// <summary>
/// 资源注册表：所有 res:// 路径集中在这里，其它脚本只按语义取图。
/// </summary>
public sealed class ResourceCatalog
{
    public static ResourceCatalog Instance { get; } = new();

    private readonly Dictionary<string, Texture2D> _cache = new(StringComparer.Ordinal);

    private ResourceCatalog()
    {
        Grass = Load("res://assets/tiles/grass.png");
        Farmland = Load("res://assets/tiles/farmland.png");
        FarmlandWet = Load("res://assets/tiles/farmland_wet.png");
        Road = Load("res://assets/tiles/road.png");
        Water = Load("res://assets/tiles/water.png");
        Crops = Load("res://assets/crops/crops.png");
        Crops2 = Load("res://assets/crops/crops2.png");
        Tree = Load("res://assets/decor/tree_small.png");
        Flowers = Load("res://assets/decor/flowers.png");
        Barn = Load("res://assets/buildings/barn.png");
        House = Load("res://assets/buildings/house.png");
        Farmer = Load("res://assets/actors/farmer.png");
        Panel = Load("res://assets/ui/panel.png");
        Icons = Load("res://assets/ui/icons.png");
        OtherIcons = Load("res://assets/ui/other_icons.png");
        ResourceIcons = Load("res://assets/ui/resources_icons.png");
        Font = GD.Load<Font>("res://assets/fonts/FusionPixel-12px-zh_hans.woff2");
        UiTheme = GD.Load<Theme>("res://assets/ui/FunfunTheme.tres");
    }

    public Texture2D Grass { get; }

    public Texture2D Farmland { get; }

    public Texture2D FarmlandWet { get; }

    public Texture2D Road { get; }

    public Texture2D Water { get; }

    public Texture2D Crops { get; }

    public Texture2D Crops2 { get; }

    public Texture2D Tree { get; }

    public Texture2D Flowers { get; }

    public Texture2D Barn { get; }

    public Texture2D House { get; }

    public Texture2D Farmer { get; }

    public Texture2D Panel { get; }

    public Texture2D Icons { get; }

    public Texture2D OtherIcons { get; }

    public Texture2D ResourceIcons { get; }

    public Font Font { get; }

    /// <summary>全局 UI 主题：默认字体固定为随仓库分发的 FusionPixel 中文像素字体。</summary>
    public Theme UiTheme { get; }

    public AtlasTexture Region(Texture2D atlas, int column, int row, int size = 16)
    {
        return new AtlasTexture
        {
            Atlas = atlas,
            Region = new Rect2(column * size, row * size, size, size),
        };
    }

    public Texture2D FarmlandTile => Region(Farmland, 1, 1);

    public Texture2D FarmlandWetTile => Region(FarmlandWet, 1, 1);

    public Texture2D RoadTile => Region(Road, 1, 2);

    public Texture2D WaterTile => Region(Water, 1, 2);

    public AtlasTexture GoldIcon => Region(ResourceIcons, 4, 1);

    public AtlasTexture TreeSprite => Region(Tree, 1, 0, 32);

    public AtlasTexture FlowerSprite => Region(Flowers, 0, 0);

    public AtlasTexture FarmerSprite => Region(Farmer, 0, 0, 64);

    public Texture2D CropTexture(CropDef definition, int stage, bool mature)
    {
        if (definition.SpriteRow < 0)
        {
            return Region(Crops, 0, 0);
        }

        int column;
        if (mature)
        {
            column = definition.StageFrames.Count > 0
                ? definition.StageFrames[definition.StageFrames.Count - 1]
                : 6;
        }
        else if (definition.StageFrames.Count > 0)
        {
            int index = Mathf.Clamp(stage, 0, definition.StageFrames.Count - 1);
            column = definition.StageFrames[index];
        }
        else
        {
            column = Mathf.Clamp(stage + 1, 1, 6);
        }

        Texture2D atlas = definition.SpriteSheet.Contains("crops2", StringComparison.Ordinal) ? Crops2 : Crops;
        return Region(atlas, column, definition.SpriteRow);
    }

    private Texture2D Load(string path)
    {
        if (_cache.TryGetValue(path, out Texture2D? cached) && cached is not null)
        {
            return cached;
        }

        var texture = GD.Load<Texture2D>(path);
        _cache[path] = texture;
        return texture;
    }
}
