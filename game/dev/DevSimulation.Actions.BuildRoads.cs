using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Events;
using Funfun.Sim.Rules;
using Funfun.Sim.Spatial;
using Funfun.Sim.State;
using Funfun.Sim.Time;

namespace Funfun.Game.DevSim;

/// <summary>
/// dev-only 的最小模拟：8×8 地块、钱包、时间推进、作物阶段生长、事件队列与最小命令集。
/// 只用于给表现层喂数据，不代表真实玩法规则。
/// </summary>
public sealed partial class DevSimulation : ISimulation
{

    private bool TryFindFreeOrigin(string buildingId, out int x, out int y)
    {
        x = 0;
        y = 0;
        if (!_content.Buildings.TryGet(buildingId, out BuildingDef def, out _))
        {
            return false;
        }

        for (int yy = 0; yy < _content.Map.Height; yy++)
        {
            for (int xx = 0; xx < _content.Map.Width; xx++)
            {
                if (CheckFootprint(xx, yy, def.WidthCells, def.HeightCells).IsSuccess)
                {
                    x = xx;
                    y = yy;
                    return true;
                }
            }
        }

        return false;
    }

    private CommandResult PlaceBuildingNow(string buildingId, int x, int y)
    {
        _content.Buildings.TryGet(buildingId, out BuildingDef def, out int handle);
        long cost = def.BuildCost;
        SetGold(_gold - cost);

        int entity = _world.Create();
        _world.Add(entity, new GridPosition { X = x, Y = y });
        long finishTick = _tick;
        if (def.BuildTicks > 0)
        {
            finishTick = _tick + def.BuildTicks;
            _world.Add(entity, new BuildingSite
            {
                BuildingHandle = handle,
                FinishTick = finishTick,
            });
        }
        else
        {
            _world.Add(entity, new Building { BuildingHandle = handle });
        }

        var placed = new EntityId(entity);
        Emit(new BuildingPlaced(_tick, ++_seq, placed, handle, x, y, finishTick));
        return CommandResult.Ok(-cost, placed);
    }

    /// <summary>工地到 FinishTick 后转成已建成建筑；dev 只服务表现层联调。</summary>
    private void CompleteBuildingSites()
    {
        IReadOnlyList<EntityId> sites = _world.EntitiesWith<BuildingSite, GridPosition>();
        for (int i = 0; i < sites.Count; i++)
        {
            EntityId entity = sites[i];
            _world.TryGet(entity, out BuildingSite site);
            if (_tick < site.FinishTick)
            {
                continue;
            }

            _world.Remove<BuildingSite>(entity);
            _world.Add(entity, new Building { BuildingHandle = site.BuildingHandle });
            Emit(new BuildingCompleted(_tick, ++_seq, entity, site.BuildingHandle));
        }
    }

    private CommandResult ValidateDemolish(int x, int y)
    {
        return TryFindBuildingAt(x, y, out _, out _, out _, out _)
            ? CommandResult.Ok()
            : CommandResult.Fail(CommandError.NoBuildingAtCell);
    }

    private bool TryFindBuildingAt(
        int x,
        int y,
        out EntityId entity,
        out BuildingDef definition,
        out GridPosition origin,
        out bool site)
    {
        entity = EntityId.None;
        definition = null!;
        origin = default;
        site = false;

        IReadOnlyList<EntityId> buildings = _world.EntitiesWith<Building, GridPosition>();
        for (int i = 0; i < buildings.Count; i++)
        {
            Building building = _world.Get<Building>(buildings[i]);
            if (ContainsCell(buildings[i], building.BuildingHandle, x, y))
            {
                entity = buildings[i];
                definition = _content.Buildings[building.BuildingHandle];
                origin = _world.Get<GridPosition>(buildings[i]);
                return true;
            }
        }

        IReadOnlyList<EntityId> sites = _world.EntitiesWith<BuildingSite, GridPosition>();
        for (int i = 0; i < sites.Count; i++)
        {
            BuildingSite buildingSite = _world.Get<BuildingSite>(sites[i]);
            if (ContainsCell(sites[i], buildingSite.BuildingHandle, x, y))
            {
                entity = sites[i];
                definition = _content.Buildings[buildingSite.BuildingHandle];
                origin = _world.Get<GridPosition>(sites[i]);
                site = true;
                return true;
            }
        }

        return false;
    }

    private CommandResult DemolishBuildingNow(int x, int y)
    {
        if (!TryFindBuildingAt(x, y, out EntityId entity, out BuildingDef def, out GridPosition origin, out bool site))
        {
            return CommandResult.Fail(CommandError.NoBuildingAtCell);
        }

        long goldDelta = site
            ? def.BuildCost * _content.Tuning.Land.BuildRefundPercent / 100
            : -def.Removal;
        SetGold(_gold + goldDelta);
        _world.Destroy(entity.Value);
        _content.Buildings.TryGetHandle(def.Id, out int handle);
        Emit(new BuildingDemolished(_tick, ++_seq, handle, origin.X, origin.Y, goldDelta));
        return CommandResult.Ok(goldDelta);
    }

    /// <summary>铺路几何校验：不看金币，供 Any 扫描与逐格校验复用。</summary>
    private CommandResult ValidatePlaceRoad(int x, int y)
    {
        if (!_rules.IsInBounds(x, y))
        {
            return CommandResult.Fail(CommandError.OutOfBounds);
        }

        if (IsReservedCell(x, y))
        {
            return CommandResult.Fail(CommandError.CellReserved);
        }

        if (IsBuildingFootprintCell(x, y))
        {
            return CommandResult.Fail(CommandError.CellOccupied);
        }

        if (TryGetTileAt(x, y, out _, out Tile tile))
        {
            if (tile.Kind == TileKind.Road)
            {
                return CommandResult.Fail(CommandError.CellOccupied);
            }

            if (tile.Kind == TileKind.Water)
            {
                return CommandResult.Fail(CommandError.CellReserved);
            }

            if (tile.Kind != TileKind.Grass)
            {
                return CommandResult.Fail(CommandError.NotGrass);
            }
        }

        long cost = _content.Constants.RoadCost;
        return _gold < cost
            ? CommandResult.Fail(CommandError.InsufficientGold, cost - _gold)
            : CommandResult.Ok(-cost);
    }

    private CommandResult ValidateRemoveRoad(int x, int y)
    {
        return TryGetTileAt(x, y, out _, out Tile tile) && tile.Kind == TileKind.Road
            ? CommandResult.Ok(-_content.Constants.RoadRemovalCost)
            : CommandResult.Fail(CommandError.NotARoad);
    }

    private bool TryFindRoadCell(out int x, out int y)
    {
        for (int yy = 0; yy < _content.Map.Height; yy++)
        {
            for (int xx = 0; xx < _content.Map.Width; xx++)
            {
                if (!_rules.IsInBounds(xx, yy)
                    || IsReservedCell(xx, yy)
                    || IsBuildingFootprintCell(xx, yy))
                {
                    continue;
                }

                if (!TryGetTileAt(xx, yy, out _, out Tile tile) || tile.Kind == TileKind.Grass)
                {
                    x = xx;
                    y = yy;
                    return true;
                }
            }
        }

        x = 0;
        y = 0;
        return false;
    }

    private bool TryFindRemoveRoadCell(out int x, out int y)
    {
        for (int yy = 0; yy < _content.Map.Height; yy++)
        {
            for (int xx = 0; xx < _content.Map.Width; xx++)
            {
                if (TryGetTileAt(xx, yy, out _, out Tile tile) && tile.Kind == TileKind.Road)
                {
                    x = xx;
                    y = yy;
                    return true;
                }
            }
        }

        x = 0;
        y = 0;
        return false;
    }

    private CommandResult PlaceRoadNow(int x, int y)
    {
        long cost = _content.Constants.RoadCost;
        SetGold(_gold - cost);
        SetTileKind(x, y, TileKind.Road);
        Emit(new RoadPlaced(_tick, ++_seq, x, y));
        return CommandResult.Ok(-cost);
    }

    private CommandResult RemoveRoadNow(int x, int y)
    {
        long cost = _content.Constants.RoadRemovalCost;
        SetGold(_gold - cost);
        SetTileKind(x, y, TileKind.Grass);
        Emit(new RoadRemoved(_tick, ++_seq, x, y, -cost));
        return CommandResult.Ok(-cost);
    }

    private void SetGold(long gold)
    {
        _gold = gold;
        _world.Set(_walletId, new Wallet { Gold = gold });
        _world.Set(_clockId, new SimClock { Tick = _tick, EventSeq = _seq });
    }

    private int StockOf(string cropId) => _barn.TryGetValue(cropId, out int units) ? units : 0;

    private bool SeasonAllows(CropDef def)
    {
        if (def.Seasons.Count == 0)
        {
            return true;
        }

        int season = _calendar.Resolve(_tick).SeasonIndex;
        for (int i = 0; i < def.Seasons.Count; i++)
        {
            if (def.Seasons[i] == season)
            {
                return true;
            }
        }

        return false;
    }

    private void Emit(ISimEvent simEvent)
    {
        _events.Add(simEvent);
        _world.Set(_clockId, new SimClock { Tick = _tick, EventSeq = _seq });
    }
}
