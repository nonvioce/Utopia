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

}
