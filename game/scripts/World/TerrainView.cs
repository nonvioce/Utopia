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
                (int sourceId, Vector2I coords) = kind == TileKind.Road
                    ? assets.RoadTile(RoadMask(x, y))
                    : assets.TerrainTile(kind);
                SetCell(new Vector2I(x, y), sourceId, coords);
            }
        }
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
}
