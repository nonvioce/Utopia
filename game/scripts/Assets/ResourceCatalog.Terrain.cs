using Funfun.Sim.Content;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.Assets;

/// <summary>
/// 资源注册表：所有 res:// 路径集中在这里，其它脚本只按语义取图。
/// </summary>
public sealed partial class ResourceCatalog
{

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

}
