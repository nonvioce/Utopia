using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Assets;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 静态地形：单节点 TileMapLayer，草地铺底，再按 Tile 实体写道路/水面/耕地。
/// 图集切片和「地块类型 → tile」映射都在 <see cref="ResourceCatalog"/>；
/// 这里只负责把模拟层只读的 Tile 数据落成图块，不参与任何规则判断。
/// </summary>
public partial class TerrainView : TileMapLayer
{
    /// <summary>地图外多铺几格草，相机缩到最小或竖屏留白时也不会看到纯黑背景。</summary>
    public const int BackdropMarginCells = 6;

    private readonly Dictionary<(int X, int Y), TileKind> _tiles = new();
    private IWorldView? _world;
    private MapDef? _map;
    private float _scale = WorldMetrics.Scale;
    /// <summary>地形子树节点数：TileMapLayer 自身一个节点，替代逐格 sprite。</summary>
    public int NodeCount => GetChildCount() + 1;

    /// <summary>实际写入的图块数（含地图外草地背景）。</summary>
    public int TileCount => GetUsedCells().Count;

    /// <summary>本次重建用到的草地变体位集（bit0..3）；smoke 断言四种都参与。</summary>
    public int GrassVariantsUsed { get; private set; }

    /// <summary>本次重建用到的道路掩码位集；smoke 断言四向过渡都出现。</summary>
    public int RoadMaskCoverage { get; private set; }

    /// <summary>本次重建用到的耕地掩码位集；smoke 断言地块四边过渡都出现。</summary>
    public int FarmlandMaskCoverage { get; private set; }

    public static int ExpectedTileCount(MapDef map) =>
        (map.Width + BackdropMarginCells * 2) * (map.Height + BackdropMarginCells * 2);

    public override void _Ready()
    {
        TileSet = ResourceCatalog.Instance.TerrainTileSet;
        TextureFilter = TextureFilterEnum.Nearest;
        Scale = new Vector2(_scale, _scale);
    }

    public void Bind(ISimulation sim, IWorldView world, MapDef map, float cellSize)
    {
        _world = world;
        _map = map;
        _scale = cellSize / WorldMetrics.SourceTile;
        Scale = new Vector2(_scale, _scale);

        _tiles.Clear();
        foreach (EntityId entity in world.EntitiesWith<Tile, GridPosition>())
        {
            GridPosition at = world.Get<GridPosition>(entity);
            Tile tile = world.Get<Tile>(entity);
            _tiles[(at.X, at.Y)] = tile.Kind;
        }

        Rebuild();
    }

    private void Rebuild()
    {
        Clear();
        if (_map is null)
        {
            return;
        }

        ResourceCatalog assets = ResourceCatalog.Instance;
        GrassVariantsUsed = 0;
        RoadMaskCoverage = 0;
        FarmlandMaskCoverage = 0;
        int first = -BackdropMarginCells;
        int lastX = _map.Width + BackdropMarginCells;
        int lastY = _map.Height + BackdropMarginCells;
        for (int y = first; y < lastY; y++)
        {
            for (int x = first; x < lastX; x++)
            {
                // 没有 Tile 实体的格就是普通草地；一个格只写一块，不做叠绘。
                TileKind kind = _tiles.TryGetValue((x, y), out TileKind value)
                    ? value
                    : TileKind.Grass;
                (int sourceId, Vector2I coords) = kind switch
                {
                    TileKind.Road => RoadCell(x, y, assets),
                    TileKind.Water => assets.WaterShoreTile(WaterMask(x, y)),
                    TileKind.Tilled => FarmlandCell(x, y, assets),
                    // 草地四变体：位置哈希加权决定；贴着道路/水面/耕地的邻格
                    // 退回基色草地，与过渡砖自带的草色一致，接缝不出现色差毛边。
                    _ => GrassCell(x, y, assets),
                };
                SetCell(new Vector2I(x, y), sourceId, coords);
            }
        }
    }

    private (int SourceId, Vector2I Coords) RoadCell(int x, int y, ResourceCatalog assets)
    {
        int mask = RoadMask(x, y);
        RoadMaskCoverage |= 1 << mask;
        return assets.RoadTile(mask);
    }

    private (int SourceId, Vector2I Coords) FarmlandCell(int x, int y, ResourceCatalog assets)
    {
        int mask = FarmlandMask(x, y);
        FarmlandMaskCoverage |= 1 << mask;
        return assets.FarmlandTile(mask);
    }

    private (int SourceId, Vector2I Coords) GrassCell(int x, int y, ResourceCatalog assets)
    {
        int variant = IsTransitionGrass(x, y) ? 0 : GrassVariant(x, y);
        GrassVariantsUsed |= 1 << variant;
        return assets.GrassTile(variant);
    }

    /// <summary>四邻接掩码：N=1、E=2、S=4、W=8；该侧是草地（含地图外）就置位。</summary>
    private int RoadMask(int x, int y)
    {
        int mask = 0;
        if (IsGrass(x, y - 1))
        {
            mask |= 1;
        }

        if (IsGrass(x + 1, y))
        {
            mask |= 2;
        }

        if (IsGrass(x, y + 1))
        {
            mask |= 4;
        }

        if (IsGrass(x - 1, y))
        {
            mask |= 8;
        }

        return mask;
    }

    private bool IsGrass(int x, int y) =>
        !_tiles.TryGetValue((x, y), out TileKind kind) || kind == TileKind.Grass;

    /// <summary>水岸四邻接掩码：N=1、E=2、S=4、W=8；该侧不是水就置位。</summary>
    private int WaterMask(int x, int y)
    {
        int mask = 0;
        if (!IsWater(x, y - 1))
        {
            mask |= 1;
        }

        if (!IsWater(x + 1, y))
        {
            mask |= 2;
        }

        if (!IsWater(x, y + 1))
        {
            mask |= 4;
        }

        if (!IsWater(x - 1, y))
        {
            mask |= 8;
        }

        return mask;
    }

    private bool IsWater(int x, int y) =>
        _tiles.TryGetValue((x, y), out TileKind kind) && kind == TileKind.Water;

    /// <summary>耕地四邻接掩码：N=1、E=2、S=4、W=8；该侧不是耕地就置位。</summary>
    private int FarmlandMask(int x, int y)
    {
        int mask = 0;
        if (!IsTilled(x, y - 1))
        {
            mask |= 1;
        }

        if (!IsTilled(x + 1, y))
        {
            mask |= 2;
        }

        if (!IsTilled(x, y + 1))
        {
            mask |= 4;
        }

        if (!IsTilled(x - 1, y))
        {
            mask |= 8;
        }

        return mask;
    }

    private bool IsTilled(int x, int y) =>
        _tiles.TryGetValue((x, y), out TileKind kind) && kind == TileKind.Tilled;

    /// <summary>
    /// 草地与道路/水面/耕地相接时用基色砖：path_blob 与 water 的过渡边自带
    /// grass.png 的草色，邻格若是其它变体会在格线上出现一条色差毛边。
    /// </summary>
    private bool IsTransitionGrass(int x, int y)
    {
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0)
                {
                    continue;
                }

                if (_tiles.TryGetValue((x + dx, y + dy), out TileKind kind)
                    && kind != TileKind.Grass)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// 加权位置哈希 → 草地变体 0..3。基色/近色占大头，高对比的橄榄绿与青绿
    /// 只做稀疏散点；两轮混淆保证不会退化成 (x + 3y) mod 4 的斜条纹。
    /// </summary>
    private static int GrassVariant(int x, int y)
    {
        unchecked
        {
            uint hash = (uint)x * 374761393u + (uint)y * 668265263u;
            hash ^= hash >> 13;
            hash *= 1274126177u;
            hash ^= hash >> 16;
            int roll = (int)(hash % 100u);
            if (roll < 55)
            {
                return 0;
            }

            if (roll < 90)
            {
                return 1;
            }

            return roll < 96 ? 2 : 3;
        }
    }
}
