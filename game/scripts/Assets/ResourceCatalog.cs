using Funfun.Sim.Content;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.Assets;

/// <summary>
/// 资源注册表：所有 res:// 路径集中在这里，其它脚本只按语义取图。
/// </summary>
public sealed class ResourceCatalog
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

    /// <summary>
    /// 地形专用 TileSet：每张图集一个 source，tile 尺寸 16×16。
    /// 草地只有一张整图；耕地/道路/水面取源图里可平铺的中心块。
    /// </summary>
    public TileSet TerrainTileSet => _terrainTileSet ??= BuildTerrainTileSet();

    /// <summary>地块类型 → TileSet source + 图集坐标，表现层其它地方不再硬编码。</summary>
    public (int SourceId, Vector2I Coords) TerrainTile(TileKind kind) => kind switch
    {
        TileKind.Tilled => FarmlandTile(0),
        TileKind.Road => RoadTile(0),
        TileKind.Water => WaterShoreTile(0),
        _ => GrassTile(0),
    };

    /// <summary>草地变体：四张中段砖由位置哈希选择，避免大片重复。</summary>
    public (int SourceId, Vector2I Coords) GrassTile(int variant)
    {
        int index = Mathf.PosMod(variant, GrassVariantCount);
        int sourceId = index switch
        {
            1 => Grass2SourceId,
            2 => Grass3SourceId,
            3 => Grass4SourceId,
            _ => GrassSourceId,
        };
        return (sourceId, Vector2I.Zero);
    }

    /// <summary>
    /// 水岸过渡：掩码位 N=1/E=2/S=4/W=8，邻接非水时置位。
    /// 3×3 池塘切片：左上(0,0) 上(1,0) 右上(2,0) / 左(0,1) 中(1,1) 右(2,1)
    /// / 左下(0,2) 下(1,2) 右下(2,2)。四面环水用独立水面中心砖。
    /// </summary>
    public (int SourceId, Vector2I Coords) WaterShoreTile(int mask)
    {
        if (mask == 0)
        {
            return (WaterMiddleSourceId, Vector2I.Zero);
        }

        Vector2I coords = mask switch
        {
            1 => new Vector2I(1, 0),          // 上方是草：上边
            2 => new Vector2I(2, 1),          // 右侧是草：右边
            4 => new Vector2I(1, 2),          // 下方是草：下边
            8 => new Vector2I(0, 1),          // 左侧是草：左边
            1 | 2 => new Vector2I(2, 0),      // 上+右：右上角
            1 | 8 => new Vector2I(0, 0),      // 上+左：左上角
            4 | 2 => new Vector2I(2, 2),      // 下+右：右下角
            4 | 8 => new Vector2I(0, 2),      // 下+左：左下角
            _ => new Vector2I(1, 1),          // 窄水道/对角：退回水中心
        };
        return (WaterSourceId, coords);
    }

    /// <summary>
    /// 土路四邻接掩码 → blob 图块坐标。掩码位：N=1、E=2、S=4、W=8，
    /// 置位表示该侧邻接草地，需要画草地过渡边。表按 path_blob.png 每个 tile
    /// 四边实际路径开口逐格采样得到（16 项全部核对），TerrainView 只查表。
    /// 15（四侧都是草）在源包里没有孤立小土块，退回四面全开的中心砖，
    /// 宁可画一块完整沙地，也不再用竖直路心硬切。
    /// </summary>
    public (int SourceId, Vector2I Coords) RoadTile(int mask)
    {
        Vector2I coords = RoadTileCoords[Mathf.Clamp(mask, 0, RoadTileCoords.Length - 1)];
        return (RoadSourceId, coords);
    }

    private static readonly Vector2I[] RoadTileCoords =
    {
        new(4, 4),  // 0000 四面接路（中心）
        new(3, 0),  // 0001 N 草（上边）
        new(4, 1),  // 0010 E 草（右边）
        new(6, 2),  // 0011 N+E 草（右上角）
        new(1, 4),  // 0100 S 草（下边）
        new(5, 6),  // 0101 N+S 草（横向路）
        new(5, 5),  // 0110 E+S 草（右下角）
        new(6, 1),  // 0111 N+E+S 草（向西开口）
        new(0, 3),  // 1000 W 草（左边）
        new(3, 3),  // 1001 N+W 草（左上角）
        new(6, 5),  // 1010 E+W 草（纵向路）
        new(0, 1),  // 1011 N+E+W 草（向南开口）
        new(2, 6),  // 1100 S+W 草（左下角）
        new(1, 0),  // 1101 N+S+W 草（向东开口）
        new(1, 6),  // 1110 E+S+W 草（向北开口）
        new(4, 4),  // 1111 孤立单格：完整沙地，不做直砖硬切
    };

    /// <summary>
    /// 耕地四邻接掩码 → farmland.png 图块坐标。掩码语义同土路：置位表示该侧
    /// 不是耕地，需要土色过渡边。内部 (2,1) 为无重复边线的纯土砖；四边与
    /// 四角取图集外缘的圆角砖，成片耕地因此有自然的土色收边，而不是每格
    /// 一条同向边线拼成的网格。
    /// </summary>
    public (int SourceId, Vector2I Coords) FarmlandTile(int mask)
    {
        Vector2I coords = FarmlandTileCoords[Mathf.Clamp(mask, 0, FarmlandTileCoords.Length - 1)];
        return (FarmlandSourceId, coords);
    }

    /// <summary>耕地边角掩码 → 可直接给 Sprite2D 用的 16×16 图块（PlotView 专用）。</summary>
    public AtlasTexture FarmlandTexture(int mask)
    {
        (_, Vector2I coords) = FarmlandTile(mask);
        return Region(Farmland, coords.X, coords.Y);
    }

    private static readonly Vector2I[] FarmlandTileCoords =
    {
        new(2, 1),  // 0000 内部：纯土，无重复边线
        new(2, 0),  // 0001 N 草地：上边
        new(3, 1),  // 0010 E 草地：右边
        new(3, 0),  // 0011 N+E 草地：右上角
        new(2, 2),  // 0100 S 草地：下边
        new(2, 3),  // 0101 N+S 草地：竖向窄条
        new(3, 2),  // 0110 E+S 草地：右下角
        new(3, 3),  // 0111 N+E+S 草地：向西开口
        new(1, 1),  // 1000 W 草地：左边
        new(1, 0),  // 1001 N+W 草地：左上角
        new(0, 2),  // 1010 E+W 草地：横向窄条
        new(0, 1),  // 1011 N+E+W 草地：向南开口
        new(1, 2),  // 1100 S+W 草地：左下角
        new(1, 3),  // 1101 N+S+W 草地：向东开口
        new(0, 3),  // 1110 E+S+W 草地：向北开口
        new(0, 0),  // 1111 孤立单格：四角圆角土块
    };

    private TileSet BuildTerrainTileSet()
    {
        var tileSet = new TileSet { TileSize = new Vector2I(16, 16) };
        AddTerrainSource(tileSet, GrassSourceId, Grass, new Vector2I(0, 0));
        AddTerrainSource(tileSet, Grass2SourceId, Grass2, new Vector2I(0, 0));
        AddTerrainSource(tileSet, Grass3SourceId, Grass3, new Vector2I(0, 0));
        AddTerrainSource(tileSet, Grass4SourceId, Grass4, new Vector2I(0, 0));
        AddTerrainSourceGrid(tileSet, FarmlandSourceId, Farmland, new Vector2I(7, 8));
        AddTerrainSourceGrid(tileSet, RoadSourceId, PathBlob, new Vector2I(7, 7));
        AddTerrainSourceGrid(tileSet, WaterSourceId, Water, new Vector2I(3, 5));
        AddTerrainSource(tileSet, WaterMiddleSourceId, WaterMiddle, new Vector2I(0, 0));
        return tileSet;
    }

    private static void AddTerrainSource(TileSet tileSet, int sourceId, Texture2D texture, Vector2I coords)
    {
        var source = new TileSetAtlasSource
        {
            Texture = texture,
            TextureRegionSize = new Vector2I(16, 16),
        };
        source.CreateTile(coords);
        tileSet.AddSource(source, sourceId);
    }

    private static void AddTerrainSourceGrid(TileSet tileSet, int sourceId, Texture2D texture, Vector2I tiles)
    {
        var source = new TileSetAtlasSource
        {
            Texture = texture,
            TextureRegionSize = new Vector2I(16, 16),
        };
        for (int y = 0; y < tiles.Y; y++)
        {
            for (int x = 0; x < tiles.X; x++)
            {
                source.CreateTile(new Vector2I(x, y));
            }
        }

        tileSet.AddSource(source, sourceId);
    }

    // 树图集 96×64：第 1 行才是完整树冠，第 0 行是裁掉的碎片。
    public AtlasTexture TreeSprite => Region(Tree, 1, 1, 32);

    /// <summary>采集点树木沿用同一棵树，世界层用更大的缩放与树干格对齐。</summary>
    public AtlasTexture GatheringTreeSprite => TreeSprite;

    /// <summary>采集点山石：Cute_Fantasy 岩石动画图集的第一帧。</summary>
    public AtlasTexture RockSprite => Region(Rock, 0, 0, 16);

    public AtlasTexture FlowerSprite => Region(Flowers, 0, 0);

    /// <summary>花色变体：10×10 切片，按 (col,row) 取一朵。</summary>
    public AtlasTexture FlowerVariant(int index)
    {
        int col = Mathf.PosMod(index, 10);
        int row = Mathf.PosMod(index / 10, 10);
        return Region(Flowers, col, row);
    }

    /// <summary>草丛细节：8 帧 16×16，取一帧当静态装饰。</summary>
    public AtlasTexture GrassTuft(int frame) => Region(GrassTufts, Mathf.PosMod(frame, 8), 0);

    /// <summary>花丛细节：8 帧 16×16。</summary>
    public AtlasTexture FlowerTuft(int frame) => Region(FlowerTufts, Mathf.PosMod(frame, 8), 0);

    /// <summary>木桶/木箱：6×4 切片，取 16×16 一格。</summary>
    public AtlasTexture BarrelSprite(int col, int row) => Region(Barrels, Mathf.PosMod(col, 6), Mathf.PosMod(row, 4));

    /// <summary>篱笆：4×4 切片（横/竖/栅格）。</summary>
    public AtlasTexture FenceSprite(int col, int row) => Region(Fences, Mathf.PosMod(col, 4), Mathf.PosMod(row, 4));

    /// <summary>干草垛：3 帧，取 0–2。</summary>
    public AtlasTexture HayBale(int frame) => Region(HayBales, Mathf.PosMod(frame, 3), 0);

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

        Texture2D atlas = LoadSheet(definition.SpriteSheet);
        return Region(atlas, column, definition.SpriteRow);
    }

    /// <summary>作物的成品图标（图集最后一列），仓库/种子面板用。</summary>
    public Texture2D CropIcon(CropDef definition)
    {
        if (definition.SpriteRow < 0)
        {
            return Region(Crops, 0, 0);
        }

        int column = definition.StageFrames.Count > 0
            ? definition.StageFrames[definition.StageFrames.Count - 1]
            : 6;
        Texture2D atlas = LoadSheet(definition.SpriteSheet);
        return Region(atlas, column, definition.SpriteRow);
    }

    /// <summary>
    /// 种子面板图标：来自 Cute_Fantasy_Icons_Farming 图集。
    /// 图集每行是「成品图、种子袋」交替排列，这里按作物取成品图。
    /// </summary>
    public Texture2D? SeedIcon(string cropId) => cropId switch
    {
        "tomato" => Region(FarmingIcons, 0, 1),
        "carrot" => Region(FarmingIcons, 2, 1),
        "pumpkin" => Region(FarmingIcons, 0, 3),
        "corn" => Region(FarmingIcons, 0, 4),
        _ => null,
    };

    /// <summary>
    /// 内容 id → 建筑贴图。只裁内容区域（去掉源图透明留白），
    /// 缩放统一由 <see cref="Funfun.Game.World.WorldMetrics.Scale"/> 决定，不在这里适配占地。
    /// 未知 id 返回谷仓，避免出现空贴图。
    /// </summary>
    public Texture2D BuildingTexture(string id)
    {
        if (_buildingCache.TryGetValue(id, out Texture2D? cached) && cached is not null)
        {
            return cached;
        }

        Texture2D texture = id switch
        {
            // 裁剪参数来自源图实际内容包围盒（Cute_Fantasy 源图 16px 一格）。
            "house_a" => Crop(House, 13, 1, 70, 114),
            "house_b" => Crop(House2, 13, 1, 120, 114),
            "workshop" => ComposeWindmill(),
            "coop" => Crop(Coop, 13, 9, 54, 117),
            "barn" => Crop(Barn, 13, 14, 102, 117),
            "warehouse" => Crop(Shed, 13, 6, 70, 93),
            "granary" => Crop(Silo, 9, 8, 31, 69),
            "shop" => Crop(Stall, 1, 10, 46, 38),
            _ => Crop(Barn, 13, 14, 102, 117),
        };
        _buildingCache[id] = texture;
        return texture;
    }

    /// <summary>
    /// 风车源图把塔身和叶片拆成两块：塔身 (11,0,43,111)，叶片 (69,14,54,54)。
    /// 合成一张贴图后再统一缩放，避免出现「塔边漂着一组叶片」。
    /// </summary>
    private Texture2D ComposeWindmill()
    {
        Image sheet = Windmill.GetImage();
        Image canvas = Image.CreateEmpty(60, 118, false, Image.Format.Rgba8);
        canvas.Fill(new Color(0f, 0f, 0f, 0f));
        canvas.BlendRect(sheet, new Rect2I(69, 14, 54, 54), new Vector2I(3, 0));
        canvas.BlendRect(sheet, new Rect2I(11, 0, 43, 111), new Vector2I(8, 7));
        return ImageTexture.CreateFromImage(canvas);
    }

    /// <summary>风车塔身（源图内容包围盒），叶片单独旋转。</summary>
    public Texture2D WindmillTower => Crop(Windmill, 11, 0, 43, 111);

    /// <summary>风车叶片：54×54，枢轴在叶片图中心。</summary>
    public Texture2D WindmillBlades => Crop(Windmill, 69, 14, 54, 54);

    private Texture2D? _entityShadow;

    /// <summary>
    /// 统一硬边像素椭圆阴影：32×32 纯色实心圆，节点用 Sprite2D 非等比缩放成椭圆。
    /// 建筑 / 树 / 角色共用同一张，颜色由 Modulate 控制；不做径向渐变，
    /// 避免 16-bit 像素画面里出现模糊软边。
    /// </summary>
    public Texture2D EntityShadow => _entityShadow ??= CreateEntityShadow();

    private static Texture2D CreateEntityShadow()
    {
        const int size = 32;
        const float radius = size * 0.5f;
        Image image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        image.Fill(new Color(0f, 0f, 0f, 0f));
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f - radius) / radius;
                float dy = (y + 0.5f - radius) / radius;
                if (dx * dx + dy * dy <= 1f)
                {
                    image.SetPixel(x, y, new Color(1f, 1f, 1f, 0.72f));
                }
            }
        }

        return ImageTexture.CreateFromImage(image);
    }

    private Texture2D? _smokePuff;

    /// <summary>烟囱烟团：运行时生成 16×16 软圆，缩放淡出用。</summary>
    public Texture2D SmokePuff => _smokePuff ??= CreateSmokePuff();

    private static Texture2D CreateSmokePuff()
    {
        Image image = Image.CreateEmpty(16, 16, false, Image.Format.Rgba8);
        for (int y = 0; y < 16; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                float dx = x + 0.5f - 8f;
                float dy = y + 0.5f - 8f;
                float distance = Mathf.Sqrt(dx * dx + dy * dy) / 8f;
                float alpha = Mathf.Clamp(1f - distance, 0f, 1f);
                alpha = alpha * alpha * (3f - 2f * alpha);
                image.SetPixel(x, y, new Color(1f, 1f, 1f, alpha * 0.85f));
            }
        }

        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>内容 id → 动物图集。</summary>
    public Texture2D AnimalTexture(string id) => id == "cow" ? Cow : Chicken;

    /// <summary>动物单帧尺寸：两种动物图集都是 32×32 一格。</summary>
    public Vector2I AnimalFrameSize(string id) => new(32, 32);

    /// <summary>动物帧内脚底到帧顶的源图像素（帧底部有留白）。</summary>
    public int AnimalBaselinePx(string id) => id == "cow" ? 27 : 24;

    /// <summary>车辆图集：Cute_Fantasy 矿车图（16px 一格、每行 2 帧待机）。</summary>
    public Texture2D VehicleSheet => Minecart;

    public static Vector2I VehicleFrameSize => new(16, 16);

    /// <summary>车辆帧内脚底到帧顶的源图像素。</summary>
    public const int VehicleBaselinePx = 16;

    /// <summary>车型 → 图集行；手推车用橙色货斗，马车用绿色货斗。</summary>
    public static int VehicleIdleRow(string type) => type == "wagon" ? 4 : 2;

    /// <summary>工人图集（按实体顺序轮换，避免所有工人长得一样）。</summary>
    public Texture2D WorkerSheet(int index) => index % 2 == 0 ? Farmer : FarmerBuba;

    /// <summary>按工人模板取图集：优先内容表里的 sprite_sheet，缺失时按句柄轮换。</summary>
    public Texture2D WorkerSheet(WorkerDef definition)
    {
        if (!string.IsNullOrEmpty(definition.SpriteSheet))
        {
            Texture2D? texture = Load(definition.SpriteSheet);
            if (texture is not null)
            {
                return texture;
            }
        }

        return WorkerSheet(definition.SpriteRow >= 0 ? definition.SpriteRow : 0);
    }

    /// <summary>工人头像：模板图集的第一帧（64×64）。</summary>
    public AtlasTexture WorkerPortrait(WorkerDef definition) =>
        Region(WorkerSheet(definition), 0, 0, 64);

    /// <summary>游客图集。</summary>
    public Texture2D VisitorSheet(int index) => index % 2 == 0 ? VisitorKaty : VisitorChloe;

    /// <summary>人物图集单帧尺寸。</summary>
    public static Vector2I ActorFrameSize => new(64, 64);

    /// <summary>人物帧内脚底到帧顶的源图像素（帧 64 高，角色脚底在 y=41）。</summary>
    public const int ActorBaselinePx = 41;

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
