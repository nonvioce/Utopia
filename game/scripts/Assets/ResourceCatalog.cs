using Funfun.Sim.Content;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.Assets;

/// <summary>
/// 资源注册表：所有 res:// 路径集中在这里，其它脚本只按语义取图。
/// </summary>
public sealed partial class ResourceCatalog
{
    public static ResourceCatalog Instance { get; } = new();

    /// <summary>地形 TileSet 的 source id；地块类型到源/坐标的映射集中在本类。</summary>
    private const int GrassSourceId = 0;
    private const int FarmlandSourceId = 1;
    private const int RoadSourceId = 2;
    private const int WaterSourceId = 3;
    private const int Grass2SourceId = 4;
    private const int Grass3SourceId = 5;
    private const int Grass4SourceId = 6;
    private const int WaterMiddleSourceId = 7;

    /// <summary>草地变体数：Grass_1..4_Middle 四张 16×16 中段砖。</summary>
    public const int GrassVariantCount = 4;

    private readonly Dictionary<string, Texture2D> _cache = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Texture2D> _buildingCache = new(StringComparer.Ordinal);
    private TileSet? _terrainTileSet;
    private AudioStream? _bgmDay;
    private AudioStream? _bgmNight;
    private AudioStream? _rain;

    private ResourceCatalog()
    {
        Grass = Load("res://assets/tiles/grass.png");
        Grass2 = Load("res://assets/tiles/grass_2.png");
        Grass3 = Load("res://assets/tiles/grass_3.png");
        Grass4 = Load("res://assets/tiles/grass_4.png");
        WaterMiddle = Load("res://assets/tiles/water_middle.png");
        Farmland = Load("res://assets/tiles/farmland.png");
        FarmlandWet = Load("res://assets/tiles/farmland_wet.png");
        Road = Load("res://assets/tiles/road.png");
        PathBlob = Load("res://assets/tiles/path_blob.png");
        Water = Load("res://assets/tiles/water.png");
        Crops = Load("res://assets/crops/crops.png");
        Crops2 = Load("res://assets/crops/crops2.png");
        Tree = Load("res://assets/decor/tree_small.png");
        Rock = Load("res://assets/decor/rock.png");
        Flowers = Load("res://assets/decor/flowers.png");
        Barrels = Load("res://assets/decor/barrels.png");
        Fences = Load("res://assets/decor/fences.png");
        HayBales = Load("res://assets/decor/hay_bales.png");
        GrassTufts = Load("res://assets/decor/grass_tufts.png");
        FlowerTufts = Load("res://assets/decor/flower_tufts.png");
        Minecart = Load("res://assets/vehicles/minecart.png");
        Barn = Load("res://assets/buildings/barn.png");
        House = Load("res://assets/buildings/house.png");
        House2 = Load("res://assets/buildings/house2.png");
        Coop = Load("res://assets/buildings/coop.png");
        Shed = Load("res://assets/buildings/shed.png");
        Silo = Load("res://assets/buildings/silo.png");
        Windmill = Load("res://assets/buildings/windmill.png");
        Stall = Load("res://assets/buildings/stall.png");
        Farmer = Load("res://assets/actors/farmer.png");
        FarmerBuba = Load("res://assets/actors/farmer_buba.png");
        VisitorKaty = Load("res://assets/actors/visitor_katy.png");
        VisitorChloe = Load("res://assets/actors/visitor_chloe.png");
        Chicken = Load("res://assets/animals/chicken.png");
        Cow = Load("res://assets/animals/cow.png");
        Panel = Load("res://assets/ui/kit/panel_wood.png");
        PanelWood = Panel;
        PanelSteel = Load("res://assets/ui/kit/panel_steel.png");
        PanelGold = Load("res://assets/ui/kit/panel_gold.png");
        ButtonGold = Load("res://assets/ui/kit/btn_gold.png");
        ButtonCream = Load("res://assets/ui/kit/btn_cream.png");
        ButtonRed = Load("res://assets/ui/kit/btn_red.png");
        ButtonGray = Load("res://assets/ui/kit/btn_gray.png");
        Ribbon = Load("res://assets/ui/kit/ribbon.png");
        BarBackground = Load("res://assets/ui/kit/bar_bg.png");
        Icons = Load("res://assets/ui/icons.png");
        OtherIcons = Load("res://assets/ui/other_icons.png");
        ResourceIcons = Load("res://assets/ui/resources_icons.png");
        FarmingIcons = Load("res://assets/ui/farming_icons.png");
        Font = GD.Load<Font>("res://assets/fonts/FusionPixel-12px-zh_hans.woff2");
        UiTheme = GD.Load<Theme>("res://assets/ui/FunfunTheme.tres");
        ClickSound = LoadAudio("res://assets/audio/click.wav");
        HarvestSound = LoadAudio("res://assets/audio/harvest.wav");
        CoinSound = LoadAudio("res://assets/audio/coin.wav");
        FailSound = LoadAudio("res://assets/audio/fail.wav");
    }

    public Texture2D Grass { get; }

    public Texture2D Grass2 { get; }

    public Texture2D Grass3 { get; }

    public Texture2D Grass4 { get; }

    public Texture2D WaterMiddle { get; }

    public Texture2D Farmland { get; }

    public Texture2D FarmlandWet { get; }

    public Texture2D Road { get; }

    /// <summary>Cute_Fantasy 土路/草地过渡砖（7×7 blob，16px 一格）。</summary>
    public Texture2D PathBlob { get; }

    public Texture2D Water { get; }

    public Texture2D Crops { get; }

    public Texture2D Crops2 { get; }

    public Texture2D Tree { get; }

    public Texture2D Rock { get; }

    public Texture2D Flowers { get; }

    public Texture2D Barrels { get; }

    public Texture2D Fences { get; }

    public Texture2D HayBales { get; }

    public Texture2D GrassTufts { get; }

    public Texture2D FlowerTufts { get; }

    public Texture2D Minecart { get; }

    public Texture2D Barn { get; }

    public Texture2D House { get; }

    public Texture2D House2 { get; }

    public Texture2D Coop { get; }

    public Texture2D Shed { get; }

    public Texture2D Silo { get; }

    public Texture2D Windmill { get; }

    public Texture2D Stall { get; }

    public Texture2D Farmer { get; }

    public Texture2D FarmerBuba { get; }

    public Texture2D VisitorKaty { get; }

    public Texture2D VisitorChloe { get; }

    public Texture2D Chicken { get; }

    public Texture2D Cow { get; }

    public Texture2D Panel { get; }

    /// <summary>9-slice UI 套件（3x 最近邻切片，来源 Cute_Fantasy_UI.zip）。</summary>
    public Texture2D PanelWood { get; }

    public Texture2D PanelSteel { get; }

    public Texture2D PanelGold { get; }

    public Texture2D ButtonGold { get; }

    public Texture2D ButtonCream { get; }

    public Texture2D ButtonRed { get; }

    public Texture2D ButtonGray { get; }

    public Texture2D Ribbon { get; }

    public Texture2D BarBackground { get; }

    public Texture2D Icons { get; }

    public Texture2D OtherIcons { get; }

    public Texture2D ResourceIcons { get; }

    public Texture2D FarmingIcons { get; }

    public Font Font { get; }

    /// <summary>全局 UI 主题：默认字体固定为随仓库分发的 FusionPixel 中文像素字体。</summary>
    public Theme UiTheme { get; }

    /// <summary>Kenney RPG Audio（CC0）四条短音效；资源路径只在这里出现。</summary>
    public AudioStream ClickSound { get; }

    public AudioStream HarvestSound { get; }

    public AudioStream CoinSound { get; }

    public AudioStream FailSound { get; }

    /// <summary>BGM/雨声显示名：设置面板与 smoke 共用，文案不散落在脚本里。</summary>
    public const string BgmDayDisplayName = "白昼 · Sunny";

    public const string BgmNightDisplayName = "夜晚 · Peaceful";

    public const string AmbientRainDisplayName = "雨声";

    /// <summary>白昼 BGM：懒加载；音量 0/静音时不应被触碰。</summary>
    public AudioStream BgmDaySound => _bgmDay ??= LoadAudio("res://assets/audio/bgm_day.wav");

    /// <summary>夜晚 BGM：懒加载。</summary>
    public AudioStream BgmNightSound => _bgmNight ??= LoadAudio("res://assets/audio/bgm_night.wav");

    /// <summary>雨天环境音：懒加载。</summary>
    public AudioStream RainSound => _rain ??= LoadAudio("res://assets/audio/rain.wav");

    public bool IsBgmDayLoaded => _bgmDay is not null;

    public bool IsBgmNightLoaded => _bgmNight is not null;

    public bool IsRainLoaded => _rain is not null;

    public void ReleaseBgmDay() => _bgmDay = null;

    public void ReleaseBgmNight() => _bgmNight = null;

    public void ReleaseBgm()
    {
        _bgmDay = null;
        _bgmNight = null;
    }

    public void ReleaseRain() => _rain = null;

    public AtlasTexture Region(Texture2D atlas, int column, int row, int size = 16)
    {
        return new AtlasTexture
        {
            Atlas = atlas,
            Region = new Rect2(column * size, row * size, size, size),
        };
    }

    private static AtlasTexture Crop(Texture2D atlas, int x, int y, int width, int height)
    {
        return new AtlasTexture
        {
            Atlas = atlas,
            Region = new Rect2(x, y, width, height),
        };
    }

    public Texture2D FarmlandWetTile => Region(FarmlandWet, 1, 1);

    public Texture2D WaterTile => Region(Water, 1, 2);

    public AtlasTexture GoldIcon => Region(ResourceIcons, 4, 1);

    /// <summary>
    /// Cute_Fantasy_UI 3x 图标（48×48）：空态/Toast/面板入口统一按语义键取图，
    /// 脚本里不出现散落的 res://assets/ui/kit 路径。
    /// </summary>
    public Texture2D KitIcon(string key) => key switch
    {
        "alert" => Load("res://assets/ui/kit/icon_alert.png"),
        "check" => Load("res://assets/ui/kit/icon_check.png"),
        "help" => Load("res://assets/ui/kit/icon_help.png"),
        "bag" => Load("res://assets/ui/kit/icon_bag.png"),
        "gift" => Load("res://assets/ui/kit/icon_gift.png"),
        "log" => Load("res://assets/ui/kit/icon_log.png"),
        "star" => Load("res://assets/ui/kit/icon_star.png"),
        "book" => Load("res://assets/ui/kit/icon_book.png"),
        "home" => Load("res://assets/ui/kit/icon_home.png"),
        "seed" => Load("res://assets/ui/kit/icon_seed.png"),
        "wrench" => Load("res://assets/ui/kit/icon_wrench.png"),
        "crown" => Load("res://assets/ui/kit/icon_crown.png"),
        "coin" => Load("res://assets/ui/kit/icon_coin.png"),
        "trophy" => Load("res://assets/ui/kit/icon_trophy.png"),
        "gear" => Load("res://assets/ui/kit/icon_gear.png"),
        "chat" => Load("res://assets/ui/kit/icon_chat.png"),
        _ => Load("res://assets/ui/kit/icon_help.png"),
    };


    private Texture2D LoadSheet(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return Crops;
        }

        Texture2D texture = Load(path);
        return texture ?? Crops;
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

    private static AudioStream LoadAudio(string path) => GD.Load<AudioStream>(path);
}
