using System;
using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Assets;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 静态装饰：按「簇」摆放的树带、花丛、石头、木箱、篱笆与干草垛。
/// 纯视觉，不占实体 id、不参与逻辑；耕地/道路/水面/建筑足迹与所有可点实体
/// （含 1 格缓冲）不摆装饰，保证可点击地块永远不被压住。
/// </summary>
public partial class DecorView : Node2D
{
    private const float ShadowTextureRadius = 16f;
    private const float AOTextureRadius = 32f;

    private readonly List<Sprite2D> _sprites = new();
    private readonly List<Sprite2D> _shadows = new();
    private readonly List<Sprite2D> _ao = new();
    private readonly List<TreeProp> _trees = new();
    private readonly List<SeasonProp> _seasonProps = new();
    private readonly HashSet<(int X, int Y)> _occupied = new();
    private readonly HashSet<(int X, int Y)> _farmland = new();
    private readonly HashSet<(int X, int Y)> _road = new();
    private float _shadowStrength = 0.55f;
    private Rect2I _pen;
    private bool _hasPen;
    private int _seasonIndex;
    private float _cellSize = WorldMetrics.CellSize;

    public int DecorCount => _sprites.Count;

    /// <summary>树冠装饰数量；smoke 与遮挡探针读取。</summary>
    public int TreeCount => _trees.Count;

    /// <summary>当前季节索引（0 春 .. 3 冬）；smoke 只读断言。</summary>
    public int SeasonIndex => _seasonIndex;

    /// <summary>丰收季装饰总数（干草垛 + 木桶）；smoke 只读断言。</summary>
    public int SeasonAccentTotal => _seasonProps.Count;

    /// <summary>当前季节可见的丰收季装饰数；smoke 只读断言。</summary>
    public int VisibleSeasonAccentCount { get; private set; }

    /// <summary>当前目标为淡出的树数量（目标值，不等动画）。</summary>
    public int OccludedTreeCount
    {
        get
        {
            int count = 0;
            foreach (TreeProp tree in _trees)
            {
                if (tree.Target < 1f)
                {
                    count++;
                }
            }

            return count;
        }
    }

    public void Bind(
        ISimulation sim,
        IWorldView world,
        MapDef map,
        float cellSize,
        bool decorate)
    {
        Clear();
        _cellSize = cellSize;

        if (decorate)
        {
            MarkOccupied(sim, world, map);
            AddEdgeTreeBelt(map);
            AddInteriorClusters(map);
            AddSeasonAccents(map);
        }

        SetSeason(sim.Date.SeasonIndex);
        BindPen(world, map);
        QueueRedraw();
    }

    /// <summary>
    /// 可点区域/实体占用表：非草地地形、耕地、水面、道路、建筑足迹、
    /// 动物/工人/访客/采集点/车辆，统一外扩 1 格作为装饰禁区。
    /// </summary>
    private void MarkOccupied(ISimulation sim, IWorldView world, MapDef map)
    {
        _occupied.Clear();
        _farmland.Clear();
        _road.Clear();

        foreach (EntityId entity in world.EntitiesWith<Tile, GridPosition>())
        {
            GridPosition at = world.Get<GridPosition>(entity);
            TileKind kind = world.Get<Tile>(entity).Kind;
            if (kind == TileKind.Tilled)
            {
                _farmland.Add((at.X, at.Y));
                Reserve(at.X, at.Y, 1);
            }
            else if (kind == TileKind.Road)
            {
                _road.Add((at.X, at.Y));
                Reserve(at.X, at.Y, 0);
            }
            else if (kind == TileKind.Water)
            {
                Reserve(at.X, at.Y, 1);
            }
        }

        foreach (EntityId entity in world.EntitiesWith<Soil, GridPosition>())
        {
            GridPosition at = world.Get<GridPosition>(entity);
            _farmland.Add((at.X, at.Y));
            Reserve(at.X, at.Y, 1);
        }

        foreach (EntityId entity in world.EntitiesWith<Building, GridPosition>())
        {
            GridPosition at = world.Get<GridPosition>(entity);
            Building building = world.Get<Building>(entity);
            int width = 1;
            int height = 1;
            if (sim.Content.Buildings.Contains(building.BuildingHandle))
            {
                BuildingDef def = sim.Content.Buildings[building.BuildingHandle];
                width = Mathf.Max(1, def.WidthCells);
                height = Mathf.Max(1, def.HeightCells);
            }

            ReserveRect(at.X, at.Y, width, height, 1);
        }

        foreach (EntityId entity in world.EntitiesWith<BuildingSite, GridPosition>())
        {
            GridPosition at = world.Get<GridPosition>(entity);
            BuildingSite site = world.Get<BuildingSite>(entity);
            int width = 1;
            int height = 1;
            if (sim.Content.Buildings.Contains(site.BuildingHandle))
            {
                BuildingDef def = sim.Content.Buildings[site.BuildingHandle];
                width = Mathf.Max(1, def.WidthCells);
                height = Mathf.Max(1, def.HeightCells);
            }

            ReserveRect(at.X, at.Y, width, height, 1);
        }

        foreach (EntityId entity in world.EntitiesWith<Animal, GridPosition>())
        {
            GridPosition at = world.Get<GridPosition>(entity);
            Reserve(at.X, at.Y, 1);
        }

        foreach (EntityId entity in world.EntitiesWith<Worker, GridPosition>())
        {
            GridPosition at = world.Get<GridPosition>(entity);
            Reserve(at.X, at.Y, 0);
        }

        foreach (EntityId entity in world.EntitiesWith<Visitor, GridPosition>())
        {
            GridPosition at = world.Get<GridPosition>(entity);
            Reserve(at.X, at.Y, 0);
        }

        foreach (EntityId entity in world.EntitiesWith<GatherNode, GridPosition>())
        {
            GridPosition at = world.Get<GridPosition>(entity);
            Reserve(at.X, at.Y, 1);
        }

        foreach (EntityId entity in world.EntitiesWith<Vehicle>())
        {
            Vehicle vehicle = world.Get<Vehicle>(entity);
            Reserve(vehicle.GridX, vehicle.GridY, 1);
        }

        // 地图边缘一圈留空，相机贴边时不把装饰裁成半截。
        for (int x = 0; x < map.Width; x++)
        {
            Reserve(x, 0, 0);
            Reserve(x, map.Height - 1, 0);
        }

        for (int y = 0; y < map.Height; y++)
        {
            Reserve(0, y, 0);
            Reserve(map.Width - 1, y, 0);
        }
    }

    private void Reserve(int x, int y, int margin)
    {
        for (int dy = -margin; dy <= margin; dy++)
        {
            for (int dx = -margin; dx <= margin; dx++)
            {
                _occupied.Add((x + dx, y + dy));
            }
        }
    }

    private void ReserveRect(int x, int y, int width, int height, int margin)
    {
        for (int cy = y - margin; cy < y + height + margin; cy++)
        {
            for (int cx = x - margin; cx < x + width + margin; cx++)
            {
                _occupied.Add((cx, cy));
            }
        }
    }

    /// <summary>
    /// 地图边缘树带：步长 2–4 格、位置按哈希抖动，四角再补树丛；
    /// 不再用等距点阵，相机贴边时边缘是自然树墙而不是直角。
    /// </summary>
    private void AddEdgeTreeBelt(MapDef map)
    {
        AddVerticalBelt(map, 1, 11);
        AddVerticalBelt(map, map.Width - 2, 12);
        AddHorizontalBelt(map, 1, 13);
        AddHorizontalBelt(map, map.Height - 2, 14);

        AddTreeCluster(1, 1, 2);
        AddTreeCluster(map.Width - 2, 1, 2);
        AddTreeCluster(1, map.Height - 2, 2);
        AddTreeCluster(map.Width - 2, map.Height - 2, 2);
    }

    private void AddVerticalBelt(MapDef map, int x, int salt)
    {
        int y = 2;
        while (y < map.Height - 2)
        {
            int roll = Hash(x, y, salt);
            if (roll % 5 != 0)
            {
                int jitterX = x + (roll >> 8) % 2;
                int jitterY = y + (roll >> 12) % 2;
                AddTreeCluster(jitterX, jitterY, 2);
            }

            y += 2 + (roll >> 16) % 3;
        }
    }

    private void AddHorizontalBelt(MapDef map, int y, int salt)
    {
        int x = 2;
        while (x < map.Width - 2)
        {
            int roll = Hash(x, y, salt);
            if (roll % 5 != 0)
            {
                int jitterX = x + (roll >> 8) % 2;
                int jitterY = y + (roll >> 12) % 2;
                AddTreeCluster(jitterX, jitterY, 2);
            }

            x += 2 + (roll >> 16) % 3;
        }
    }

    /// <summary>内部装饰簇：农田密（花/干草/篱笆），路边疏（石/木箱），其余点缀。</summary>
    private void AddInteriorClusters(MapDef map)
    {
        for (int y = 3; y < map.Height - 3; y += 3)
        {
            // 每行错开扫描起点，避免 3×3 规则点阵。
            int shift = Hash(0, y, 19) % 3;
            for (int x = 3 + shift; x < map.Width - 3; x += 3)
            {
                if (_occupied.Contains((x, y)))
                {
                    continue;
                }

                bool nearFarm = Near(_farmland, x, y, 3);
                bool nearRoad = Near(_road, x, y, 2);
                int roll = Hash(x, y, 21) % 100;
                int chance = nearFarm ? 65 : (nearRoad ? 8 : 24);
                if (roll >= chance)
                {
                    continue;
                }

                int kind = Hash(x, y, 22) % 6;
                if (nearFarm)
                {
                    switch (kind)
                    {
                        case 0:
                        case 1:
                            AddFlowerCluster(x, y, 3 + Hash(x, y, 23) % 3);
                            break;
                        case 2:
                            AddHayBale(x, y);
                            break;
                        case 3:
                            AddFenceRun(x, y);
                            break;
                        default:
                            AddGrassTufts(x, y, 2);
                            break;
                    }
                }
                else if (nearRoad)
                {
                    if (kind is 0 or 1)
                    {
                        AddRockCluster(x, y, 2);
                    }
                    else if (kind is 2 or 3)
                    {
                        AddBarrelCluster(x, y, 2);
                    }
                    else
                    {
                        AddGrassTufts(x, y, 1);
                    }
                }
                else
                {
                    switch (kind)
                    {
                        case 0:
                        case 1:
                            AddFlowerCluster(x, y, 2 + Hash(x, y, 24) % 3);
                            break;
                        case 2:
                            AddRockCluster(x, y, 2);
                            break;
                        case 3:
                            AddBarrelCluster(x, y, 2);
                            break;
                        case 4:
                            AddGrassTufts(x, y, 2);
                            break;
                        default:
                            if (Hash(x, y, 25) % 3 == 0)
                            {
                                AddTreeCluster(x, y, 2);
                            }
                            else
                            {
                                AddFlowerCluster(x, y, 2);
                            }
                            break;
                    }
                }
            }
        }
    }

    private static bool Near(HashSet<(int X, int Y)> cells, int x, int y, int radius)
    {
        for (int dy = -radius; dy <= radius; dy++)
        {
            for (int dx = -radius; dx <= radius; dx++)
            {
                if (cells.Contains((x + dx, y + dy)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private void AddTreeCluster(int x, int y, int radius)
    {
        int count = 1 + Hash(x, y, 31) % 3;
        for (int i = 0; i < count; i++)
        {
            int cx = x + (Hash(x, y, 32 + i) % (radius * 2 + 1)) - radius;
            int cy = y + (Hash(x, y, 35 + i) % (radius * 2 + 1)) - radius;
            if (_occupied.Contains((cx, cy)))
            {
                continue;
            }

            AddTree(cx, cy);
            Reserve(cx, cy, 1);
        }
    }

    /// <summary>
    /// 丰收季（秋）少量装饰点缀：4 个干草垛 + 2 个木桶，确定性放在未占用草地格，
    /// 避开耕地/道路/水面/建筑/实体及 1 格禁区；只切可见性，不参与任何规则。
    /// </summary>
    private void AddSeasonAccents(MapDef map)
    {
        const int autumnMask = 1 << 2;
        int placedHay = 0;
        int placedBarrel = 0;
        for (int attempt = 0; attempt < 600 && (placedHay < 4 || placedBarrel < 2); attempt++)
        {
            int x = 2 + Hash(attempt, 131, 132) % Mathf.Max(1, map.Width - 4);
            int y = 2 + Hash(attempt, 131, 133) % Mathf.Max(1, map.Height - 4);
            if (_occupied.Contains((x, y)))
            {
                continue;
            }

            bool nearFarm = Near(_farmland, x, y, 3);
            bool nearRoad = Near(_road, x, y, 2);
            if (!nearFarm && !nearRoad && attempt % 4 != 0)
            {
                continue;
            }

            if (placedHay < 4)
            {
                AddSeasonProp(
                    ResourceCatalog.Instance.HayBale(1),
                    x,
                    y,
                    autumnMask,
                    withShadow: true,
                    withAO: true);
                placedHay++;
            }
            else
            {
                int col = 3 + Hash(x, y, 91) % 2;
                AddSeasonProp(
                    ResourceCatalog.Instance.BarrelSprite(col, 0),
                    x,
                    y,
                    autumnMask,
                    withShadow: true,
                    withAO: true);
                placedBarrel++;
            }

            Reserve(x, y, 0);
        }

        // 兜底扫描：小地图或候选哈希不理想时也保证 4 草垛 + 2 木桶。
        for (int y = 2; y < map.Height - 2 && (placedHay < 4 || placedBarrel < 2); y++)
        {
            for (int x = 2; x < map.Width - 2 && (placedHay < 4 || placedBarrel < 2); x++)
            {
                if (_occupied.Contains((x, y)))
                {
                    continue;
                }

                if (placedHay < 4)
                {
                    AddSeasonProp(
                        ResourceCatalog.Instance.HayBale(1),
                        x,
                        y,
                        autumnMask,
                        withShadow: true,
                        withAO: true);
                    placedHay++;
                }
                else
                {
                    int col = 3 + Hash(x, y, 91) % 2;
                    AddSeasonProp(
                        ResourceCatalog.Instance.BarrelSprite(col, 0),
                        x,
                        y,
                        autumnMask,
                        withShadow: true,
                        withAO: true);
                    placedBarrel++;
                }

                Reserve(x, y, 0);
            }
        }
    }

    private void AddSeasonProp(
        Texture2D texture,
        int cellX,
        int cellY,
        int seasonsMask,
        bool withShadow,
        bool withAO)
    {
        int spritesBefore = _sprites.Count;
        int shadowsBefore = _shadows.Count;
        int aoBefore = _ao.Count;
        Sprite2D sprite = Add(texture, cellX, cellY, WorldMetrics.Scale, withShadow, withAO);
        var nodes = new List<CanvasItem> { sprite };
        for (int i = shadowsBefore; i < _shadows.Count; i++)
        {
            nodes.Add(_shadows[i]);
        }

        for (int i = aoBefore; i < _ao.Count; i++)
        {
            nodes.Add(_ao[i]);
        }

        if (_sprites.Count <= spritesBefore)
        {
            return;
        }

        _seasonProps.Add(new SeasonProp
        {
            Sprite = sprite,
            Nodes = nodes.ToArray(),
            SeasonsMask = seasonsMask,
        });
    }

    /// <summary>按季节切丰收季装饰可见性；只改 Visible，不增删节点。</summary>
    public void SetSeason(int seasonIndex)
    {
        _seasonIndex = ((seasonIndex % 4) + 4) % 4;
        int bit = 1 << _seasonIndex;
        int visible = 0;
        foreach (SeasonProp prop in _seasonProps)
        {
            bool show = (prop.SeasonsMask & bit) != 0;
            for (int i = 0; i < prop.Nodes.Length; i++)
            {
                prop.Nodes[i].Visible = show;
            }

            if (show)
            {
                visible++;
            }
        }

        VisibleSeasonAccentCount = visible;
    }

    /// <summary>种一棵树并登记树冠矩形，供遮挡淡出使用。</summary>
    private void AddTree(int cellX, int cellY)
    {
        Sprite2D sprite = Add(
            ResourceCatalog.Instance.TreeSprite,
            cellX,
            cellY,
            WorldMetrics.Scale,
            withShadow: true,
            withAO: true);
        Vector2 size = sprite.Texture.GetSize() * sprite.Scale;
        _trees.Add(new TreeProp
        {
            Sprite = sprite,
            Rect = new Rect2(sprite.Position, size),
        });
    }

    private void AddFlowerCluster(int x, int y, int count)
    {
        for (int i = 0; i < count; i++)
        {
            int cx = x + (Hash(x, y, 41 + i) % 3) - 1;
            int cy = y + (Hash(x, y, 47 + i) % 3) - 1;
            if (_occupied.Contains((cx, cy)))
            {
                continue;
            }

            int variant = Hash(cx, cy, 53) % 100;
            Add(ResourceCatalog.Instance.FlowerVariant(variant), cx, cy, WorldMetrics.Scale, withShadow: false);
            _occupied.Add((cx, cy));
        }
    }

    private void AddRockCluster(int x, int y, int count)
    {
        for (int i = 0; i < count; i++)
        {
            int cx = x + (Hash(x, y, 61 + i) % 3) - 1;
            int cy = y + (Hash(x, y, 67 + i) % 3) - 1;
            if (_occupied.Contains((cx, cy)))
            {
                continue;
            }

            var rock = new AtlasTexture
            {
                Atlas = ResourceCatalog.Instance.Rock,
                Region = new Rect2(Mathf.PosMod(Hash(cx, cy, 71), 8) * 16, 0, 16, 16),
            };
            Add(rock, cx, cy, WorldMetrics.Scale, withShadow: true, withAO: true);
            Reserve(cx, cy, 0);
        }
    }

    private void AddBarrelCluster(int x, int y, int count)
    {
        for (int i = 0; i < count; i++)
        {
            int cx = x + (Hash(x, y, 81 + i) % 3) - 1;
            int cy = y + (Hash(x, y, 87 + i) % 3) - 1;
            if (_occupied.Contains((cx, cy)))
            {
                continue;
            }

            int col = 3 + Hash(cx, cy, 91) % 2;
            Add(ResourceCatalog.Instance.BarrelSprite(col, 0), cx, cy, WorldMetrics.Scale, withShadow: true, withAO: true);
            _occupied.Add((cx, cy));
        }
    }

    private void AddFenceRun(int x, int y)
    {
        int length = 2 + Hash(x, y, 101) % 3;
        bool horizontal = Hash(x, y, 102) % 2 == 0;
        for (int i = 0; i < length; i++)
        {
            int cx = horizontal ? x + i : x;
            int cy = horizontal ? y : y + i;
            if (_occupied.Contains((cx, cy)))
            {
                continue;
            }

            Add(ResourceCatalog.Instance.FenceSprite(horizontal ? 1 : 0, horizontal ? 0 : 1),
                cx, cy, WorldMetrics.Scale, withShadow: false, withAO: true);
            _occupied.Add((cx, cy));
        }
    }

    private void AddHayBale(int x, int y)
    {
        if (_occupied.Contains((x, y)))
        {
            return;
        }

        Add(ResourceCatalog.Instance.HayBale(1), x, y, WorldMetrics.Scale, withShadow: true, withAO: true);
        Reserve(x, y, 0);
    }

    private void AddGrassTufts(int x, int y, int count)
    {
        for (int i = 0; i < count; i++)
        {
            int cx = x + (Hash(x, y, 111 + i) % 3) - 1;
            int cy = y + (Hash(x, y, 117 + i) % 3) - 1;
            if (_occupied.Contains((cx, cy)))
            {
                continue;
            }

            AtlasTexture tuft = Hash(cx, cy, 121) % 2 == 0
                ? ResourceCatalog.Instance.GrassTuft(Hash(cx, cy, 122))
                : ResourceCatalog.Instance.FlowerTuft(Hash(cx, cy, 123));
            Add(tuft, cx, cy, WorldMetrics.Scale, withShadow: false);
            _occupied.Add((cx, cy));
        }
    }

    private void BindPen(IWorldView world, MapDef map)
    {
        int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        foreach (EntityId entity in world.EntitiesWith<Animal, GridPosition>())
        {
            GridPosition at = world.Get<GridPosition>(entity);
            minX = Mathf.Min(minX, at.X);
            minY = Mathf.Min(minY, at.Y);
            maxX = Mathf.Max(maxX, at.X);
            maxY = Mathf.Max(maxY, at.Y);
        }

        if (minX == int.MaxValue)
        {
            _hasPen = false;
            return;
        }

        _hasPen = true;
        _pen = new Rect2I(
            Mathf.Max(1, minX - 1),
            Mathf.Max(1, minY - 1),
            Mathf.Min(map.Width - 2, maxX + 1) - Mathf.Max(1, minX - 1),
            Mathf.Min(map.Height - 2, maxY + 1) - Mathf.Max(1, minY - 1));
    }

    public override void _Draw()
    {
        if (!_hasPen)
        {
            return;
        }

        float left = _pen.Position.X * _cellSize;
        float top = _pen.Position.Y * _cellSize;
        float right = (_pen.Position.X + _pen.Size.X + 1) * _cellSize;
        float bottom = (_pen.Position.Y + _pen.Size.Y + 1) * _cellSize;

        var post = new Color(0.34f, 0.22f, 0.14f);
        var rail = new Color(0.76f, 0.58f, 0.36f);
        const float railWidth = 5f;
        float inset = 10f;

        // 上下两道横栏 + 左右两道竖栏。
        DrawLine(new Vector2(left, top + inset), new Vector2(right, top + inset), rail, railWidth);
        DrawLine(new Vector2(left, bottom - inset), new Vector2(right, bottom - inset), rail, railWidth);
        DrawLine(new Vector2(left + inset, top), new Vector2(left + inset, bottom), rail, railWidth);
        DrawLine(new Vector2(right - inset, top), new Vector2(right - inset, bottom), rail, railWidth);

        // 每格一根桩，围栏才有像素游戏的节奏。
        for (float x = left; x <= right + 1f; x += _cellSize)
        {
            DrawRect(new Rect2(x - 4f, top - 2f, 8f, 24f), post);
            DrawRect(new Rect2(x - 4f, bottom - 22f, 8f, 24f), post);
        }

        for (float y = top; y <= bottom + 1f; y += _cellSize)
        {
            DrawRect(new Rect2(left - 4f, y - 2f, 8f, 24f), post);
            DrawRect(new Rect2(right - 4f, y - 2f, 8f, 24f), post);
        }
    }

    private Sprite2D Add(Texture2D texture, int cellX, int cellY, float scale, bool withShadow, bool withAO = false)
    {
        float width = texture.GetWidth() * scale;
        float height = texture.GetHeight() * scale;
        float centerX = cellX * _cellSize + _cellSize * 0.5f;
        float feetY = (cellY + 1) * _cellSize - 2f;

        if (withShadow)
        {
            // 柔和阴影：压在脚下，半径按源图比例取。
            var shadow = new Sprite2D
            {
                Texture = ResourceCatalog.Instance.EntityShadow,
                Centered = true,
                Position = new Vector2(centerX, feetY),
                Scale = new Vector2(
                    WorldMetrics.PixelsToWorld(13f) / ShadowTextureRadius,
                    WorldMetrics.PixelsToWorld(4.5f) / ShadowTextureRadius),
                Modulate = new Color(0.07f, 0.10f, 0.06f, _shadowStrength),
            };
            AddChild(shadow);
            _shadows.Add(shadow);
        }

        if (withAO)
        {
            // 接触 AO：更小更深的椭圆，让物件「踩」在地上。
            var ao = new Sprite2D
            {
                Texture = ResourceCatalog.Instance.EntityShadow,
                Centered = true,
                Position = new Vector2(centerX, feetY + 1f),
                Scale = new Vector2(
                    WorldMetrics.PixelsToWorld(6f) / AOTextureRadius,
                    WorldMetrics.PixelsToWorld(2.2f) / AOTextureRadius),
                Modulate = new Color(0.05f, 0.07f, 0.04f, _shadowStrength * 0.55f),
            };
            AddChild(ao);
            _ao.Add(ao);
        }

        var sprite = new Sprite2D
        {
            Texture = texture,
            Centered = false,
            Position = new Vector2(
                cellX * _cellSize + (_cellSize - width) * 0.5f,
                (cellY + 1) * _cellSize - height),
            Scale = new Vector2(scale, scale),
        };
        AddChild(sprite);
        _sprites.Add(sprite);
        return sprite;
    }

    /// <summary>
    /// 用角色脚底位置更新树冠遮挡目标：树冠矩形与角色身体矩形相交时淡出。
    /// 只改 Modulate 目标，真正的插值在 <see cref="_Process"/>，避免频繁建 Tween。
    /// </summary>
    public void UpdateOcclusion(IReadOnlyList<Vector2> feet)
    {
        if (_trees.Count == 0)
        {
            return;
        }

        for (int i = 0; i < _trees.Count; i++)
        {
            TreeProp tree = _trees[i];
            tree.Target = 1f;
            for (int f = 0; f < feet.Count; f++)
            {
                if (tree.Rect.Intersects(WorldMetrics.ActorBodyRect(feet[f], _cellSize)))
                {
                    tree.Target = WorldMetrics.OccludedAlpha;
                    break;
                }
            }
        }
    }

    /// <summary>smoke 专用：把合成脚底放进首棵树的树冠，验证淡出目标确实生效。</summary>
    public bool ProbeOcclusion()
    {
        if (_trees.Count == 0)
        {
            return false;
        }

        TreeProp tree = _trees[_trees.Count / 2];
        Vector2 foot = new(tree.Rect.GetCenter().X, tree.Rect.End.Y + _cellSize * 0.3f);
        UpdateOcclusion(new[] { foot });
        bool faded = tree.Target < 1f;
        UpdateOcclusion(Array.Empty<Vector2>());
        return faded;
    }

    public override void _Process(double delta)
    {
        if (_trees.Count == 0)
        {
            return;
        }

        float step = 5f * (float)delta;
        for (int i = 0; i < _trees.Count; i++)
        {
            TreeProp tree = _trees[i];
            if (Mathf.IsEqualApprox(tree.Alpha, tree.Target))
            {
                continue;
            }

            tree.Alpha = Mathf.MoveToward(tree.Alpha, tree.Target, step);
            tree.Sprite.Modulate = new Color(1f, 1f, 1f, tree.Alpha);
        }
    }

    /// <summary>世界层统一调节阴影/AO 浓度：白天可见，夜里变淡。</summary>
    public void SetShadowStrength(float strength)
    {
        _shadowStrength = Mathf.Clamp(strength, 0f, 1f);
        foreach (Sprite2D shadow in _shadows)
        {
            shadow.Modulate = new Color(0.07f, 0.10f, 0.06f, _shadowStrength);
        }

        foreach (Sprite2D ao in _ao)
        {
            ao.Modulate = new Color(0.05f, 0.07f, 0.04f, _shadowStrength * 0.55f);
        }
    }

    private void Clear()
    {
        foreach (Sprite2D sprite in _sprites)
        {
            sprite.Visible = false;
            RemoveChild(sprite);
            sprite.QueueFree();
        }

        foreach (Sprite2D shadow in _shadows)
        {
            shadow.Visible = false;
            RemoveChild(shadow);
            shadow.QueueFree();
        }

        foreach (Sprite2D ao in _ao)
        {
            ao.Visible = false;
            RemoveChild(ao);
            ao.QueueFree();
        }

        _sprites.Clear();
        _shadows.Clear();
        _ao.Clear();
        _trees.Clear();
        _seasonProps.Clear();
        VisibleSeasonAccentCount = 0;
    }

    private sealed class SeasonProp
    {
        public Sprite2D Sprite = null!;
        public CanvasItem[] Nodes = Array.Empty<CanvasItem>();
        public int SeasonsMask;
    }

    private sealed class TreeProp
    {
        public Sprite2D Sprite = null!;
        public Rect2 Rect;
        public float Alpha = 1f;
        public float Target = 1f;
    }

    /// <summary>固定种子哈希：同一格永远得到同一结果，读档/重开不跳变。</summary>
    private static int Hash(int x, int y, int salt)
    {
        unchecked
        {
            int hash = x * 374761393 + y * 668265263 + salt * 1442695041;
            hash = (hash ^ (hash >> 13)) * 1274126177;
            return (hash ^ (hash >> 16)) & 0x7fffffff;
        }
    }
}
