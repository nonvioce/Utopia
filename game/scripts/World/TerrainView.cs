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
        for (int y = 0; y < _map.Height; y++)
        {
            for (int x = 0; x < _map.Width; x++)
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
