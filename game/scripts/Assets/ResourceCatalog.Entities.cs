using Funfun.Sim.Content;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.Assets;

/// <summary>
/// 资源注册表：所有 res:// 路径集中在这里，其它脚本只按语义取图。
/// </summary>
public sealed partial class ResourceCatalog
{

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
}
