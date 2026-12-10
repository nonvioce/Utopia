using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Assets;
using Godot;

namespace Funfun.Game.World;

/// <summary>静态地形：草地铺底，再叠道路/水面/耕地；只在绑定时重绘。</summary>
public partial class TerrainView : Node2D
{
    /// <summary>地图外多铺几格草，相机缩到最小或竖屏留白时也不会看到纯黑背景。</summary>
    private const int BackdropMarginCells = 6;

    private readonly Dictionary<(int X, int Y), TileKind> _tiles = new();
    private MapDef? _map;
    private float _cellSize = 48f;

    public void Bind(ISimulation sim, MapDef map, float cellSize)
    {
        _map = map;
        _cellSize = cellSize;
        _tiles.Clear();
        foreach (EntityId entity in sim.World.EntitiesWith<Tile, GridPosition>())
        {
            GridPosition at = sim.World.Get<GridPosition>(entity);
            Tile tile = sim.World.Get<Tile>(entity);
            _tiles[(at.X, at.Y)] = tile.Kind;
        }

        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_map is null)
        {
            return;
        }

        ResourceCatalog assets = ResourceCatalog.Instance;
        var region = new Rect2(0, 0, 16, 16);
        int first = -BackdropMarginCells;
        int lastX = _map.Width + BackdropMarginCells;
        int lastY = _map.Height + BackdropMarginCells;
        for (int y = first; y < lastY; y++)
        {
            for (int x = first; x < lastX; x++)
            {
                var cell = new Rect2(x * _cellSize, y * _cellSize, _cellSize, _cellSize);
                DrawTextureRectRegion(assets.Grass, cell, region, Colors.White);

                if (!_tiles.TryGetValue((x, y), out TileKind kind))
                {
                    continue;
                }

                Texture2D? overlay = kind switch
                {
                    TileKind.Road => assets.RoadTile,
                    TileKind.Water => assets.WaterTile,
                    TileKind.Tilled => assets.FarmlandTile,
                    _ => null,
                };
                if (overlay is AtlasTexture atlas)
                {
                    DrawTextureRectRegion(atlas.Atlas, cell, atlas.Region, Colors.White);
                }
            }
        }
    }
}
