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

    /// <summary>
    /// 买地判定顺序与契约失败码一致：内容 → 已购 → 山石 → 前置地块 → 槽位/占位 → 金币。
    /// 前置关系由地图 Purchase 槽位的下标顺序隐式表达（先买前面的地块）。
    /// </summary>
    private CommandResult ValidateBuyLand(BuyLand buy)
    {
        if (!_content.LandParcels.TryGet(buy.LandId, out LandParcelDef definition, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (IsLandPurchased(handle))
        {
            return CommandResult.Fail(CommandError.AlreadyPurchased);
        }

        if (definition.Obstacle && !IsObstacleCleared(handle))
        {
            return CommandResult.Fail(CommandError.ObstacleInTheWay);
        }

        if (!TryGetPlotSlot(definition, out PlotSlotDef slot) || slot.Unlock != PlotUnlock.Purchase)
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (!IsPreviousLandPurchased(handle))
        {
            return CommandResult.Fail(CommandError.PreviousPlotMissing);
        }

        if (IsCellOccupiedForLand(slot.X, slot.Y))
        {
            return CommandResult.Fail(CommandError.CellOccupied);
        }

        return _gold < definition.Cost
            ? CommandResult.Fail(CommandError.InsufficientGold, definition.Cost - _gold)
            : CommandResult.Ok(-definition.Cost);
    }

    private CommandResult ValidateClearObstacle(ClearObstacle clear)
    {
        if (!_content.LandParcels.TryGet(clear.LandId, out LandParcelDef definition, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (!definition.Obstacle)
        {
            return CommandResult.Fail(CommandError.NoObstacle);
        }

        if (IsObstacleCleared(handle))
        {
            return CommandResult.Fail(CommandError.AlreadyCleared);
        }

        return _gold < definition.ClearCost
            ? CommandResult.Fail(CommandError.InsufficientGold, definition.ClearCost - _gold)
            : CommandResult.Ok(-definition.ClearCost);
    }

    private CommandResult BuyLandNow(BuyLand buy)
    {
        _content.LandParcels.TryGet(buy.LandId, out LandParcelDef definition, out int handle);
        TryGetPlotSlot(definition, out PlotSlotDef slot);
        EntityId plot = CreatePlotAt(slot.X, slot.Y, definition.LargeBlockPercent);
        SetLandPurchased(handle);
        SetGold(_gold - definition.Cost);
        Emit(new LandPurchased(_tick, ++_seq, handle, plot));
        return CommandResult.Ok(-definition.Cost, plot);
    }

    private CommandResult ClearObstacleNow(ClearObstacle clear)
    {
        _content.LandParcels.TryGet(clear.LandId, out LandParcelDef definition, out int handle);
        SetObstacleCleared(handle);
        SetGold(_gold - definition.ClearCost);
        Emit(new ObstacleCleared(_tick, ++_seq, handle));
        return CommandResult.Ok(-definition.ClearCost);
    }

    private CommandResult HireWorkerNow(HireWorker hire)
    {
        _content.Workers.TryGet(hire.WorkerId, out WorkerDef definition, out int handle);
        EntityId worker = SpawnWorker(definition, handle, initial: false);
        SetGold(_gold - definition.HireCost);
        Emit(new WorkerHired(_tick, ++_seq, worker, handle));
        return CommandResult.Ok(-definition.HireCost, worker);
    }

    private CommandResult FireWorkerNow(FireWorker fire)
    {
        _world.TryGet(fire.Worker, out Worker worker);
        int handle = worker.WorkerHandle;

        for (int i = _workers.Count - 1; i >= 0; i--)
        {
            if (_workers[i].Entity == fire.Worker)
            {
                _workers.RemoveAt(i);
            }
        }

        // 工人离职后清掉地块上的指定工人引用，避免 UI 长期显示一个不存在的 id。
        for (int i = 0; i < _plotIds.Count; i++)
        {
            var plot = new EntityId(_plotIds[i]);
            if (_world.TryGet(plot, out PlotPlan plan) && plan.PreferredWorker == fire.Worker)
            {
                plan.PreferredWorker = EntityId.None;
                _world.Set(plot, plan);
            }
        }

        // 作业中的工人立即离岗：dev 不维护 FieldWork 占位，销毁实体后地块自然释放。
        _world.Destroy(fire.Worker.Value);
        Emit(new WorkerFired(_tick, ++_seq, fire.Worker, handle));
        return CommandResult.Ok();
    }

    private CommandResult BuyEquipmentNow(BuyEquipment equipment)
    {
        _world.TryGet(equipment.Worker, out Worker worker);
        _content.Equipment.TryGet(equipment.EquipmentId, out EquipmentDef definition, out int handle);
        worker.EquipmentHandle = handle;
        worker.WorkBonusBp = definition.WorkBonusBp;
        _world.Set(equipment.Worker, worker);
        SetGold(_gold - definition.Cost);
        Emit(new WorkerEquipmentBought(_tick, ++_seq, equipment.Worker, handle));
        return CommandResult.Ok(-definition.Cost);
    }

    private bool TryGetPlotSlot(LandParcelDef definition, out PlotSlotDef slot)
    {
        if (definition.PlotIndex >= 0 && definition.PlotIndex < _content.Map.Plots.Count)
        {
            slot = _content.Map.Plots[definition.PlotIndex];
            return true;
        }

        slot = default!;
        return false;
    }

    /// <summary>前置地块 = 地图里排在本次槽位前一个 Purchase 槽位对应的土地。</summary>
    private bool IsPreviousLandPurchased(int handle)
    {
        LandParcelDef definition = _content.LandParcels[handle];
        int previousSlot = -1;
        for (int i = 0; i < _content.Map.Plots.Count; i++)
        {
            PlotSlotDef slot = _content.Map.Plots[i];
            if (slot.Unlock == PlotUnlock.Purchase
                && i < definition.PlotIndex
                && i > previousSlot)
            {
                previousSlot = i;
            }
        }

        if (previousSlot < 0)
        {
            return true;
        }

        for (int i = 0; i < _content.LandParcels.Count; i++)
        {
            if (_content.LandParcels[i].PlotIndex == previousSlot)
            {
                return IsLandPurchased(i);
            }
        }

        // 前一个 Purchase 槽位没有对应土地内容：视为前置地块缺失。
        return false;
    }

    private bool IsCellOccupiedForLand(int x, int y)
    {
        return IsBuildingFootprintCell(x, y)
            || _plotIdByCell.ContainsKey((x, y))
            || (TryGetTileAt(x, y, out _, out Tile tile)
                && (tile.Kind == TileKind.Road || tile.Kind == TileKind.Water));
    }

    private CommandResult ValidatePlaceBuilding(string buildingId, int x, int y)
    {
        if (!_content.Buildings.TryGet(buildingId, out BuildingDef def, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (!_rules.IsBuildingAllowed(handle))
        {
            return CommandResult.Fail(CommandError.BuildingLocked);
        }

        if (def.WidthCells <= 0 || def.HeightCells <= 0)
        {
            return CommandResult.Fail(CommandError.InvalidArgument);
        }

        CommandResult footprint = CheckFootprint(x, y, def.WidthCells, def.HeightCells);
        if (!footprint.IsSuccess)
        {
            return footprint;
        }

        return _gold < def.BuildCost
            ? CommandResult.Fail(CommandError.InsufficientGold, def.BuildCost - _gold)
            : CommandResult.Ok(-def.BuildCost);
    }

    private CommandResult CheckFootprint(int x, int y, int width, int height)
    {
        for (int yy = y; yy < y + height; yy++)
        {
            for (int xx = x; xx < x + width; xx++)
            {
                if (!_rules.IsInBounds(xx, yy))
                {
                    return CommandResult.Fail(CommandError.OutOfBounds);
                }

                if (IsReservedCell(xx, yy))
                {
                    return CommandResult.Fail(CommandError.CellReserved);
                }

                if (IsOccupiedCell(xx, yy))
                {
                    return CommandResult.Fail(CommandError.CellOccupied);
                }
            }
        }

        return CommandResult.Ok();
    }

    /// <summary>
    /// 保留格：地块槽位（含尚未购买的 Purchase 槽位）与水面；
    /// 建筑/工地/道路算占用，不算保留。
    /// </summary>
    private bool IsReservedCell(int x, int y)
    {
        if (_rules.Map.PlotSlotIndex(x, y) >= 0)
        {
            return true;
        }

        return TryGetTileAt(x, y, out _, out Tile tile) && tile.Kind == TileKind.Water;
    }

    private bool IsOccupiedCell(int x, int y)
    {
        return IsBuildingFootprintCell(x, y)
            || (TryGetTileAt(x, y, out _, out Tile tile) && tile.Kind == TileKind.Road);
    }

    private bool IsBuildingFootprintCell(int x, int y)
    {
        IReadOnlyList<EntityId> buildings = _world.EntitiesWith<Building, GridPosition>();
        for (int i = 0; i < buildings.Count; i++)
        {
            Building building = _world.Get<Building>(buildings[i]);
            if (ContainsCell(buildings[i], building.BuildingHandle, x, y))
            {
                return true;
            }
        }

        IReadOnlyList<EntityId> sites = _world.EntitiesWith<BuildingSite, GridPosition>();
        for (int i = 0; i < sites.Count; i++)
        {
            BuildingSite site = _world.Get<BuildingSite>(sites[i]);
            if (ContainsCell(sites[i], site.BuildingHandle, x, y))
            {
                return true;
            }
        }

        return false;
    }

    private bool ContainsCell(EntityId entity, int buildingHandle, int x, int y)
    {
        if (!_content.Buildings.Contains(buildingHandle)
            || !_world.TryGet(entity, out GridPosition at))
        {
            return false;
        }

        BuildingDef def = _content.Buildings[buildingHandle];
        return x >= at.X && x < at.X + def.WidthCells
            && y >= at.Y && y < at.Y + def.HeightCells;
    }

    private bool TryGetTileAt(int x, int y, out EntityId entity, out Tile tile)
    {
        entity = EntityId.None;
        tile = default;
        IReadOnlyList<EntityId> tiles = _world.EntitiesWith<Tile, GridPosition>();
        for (int i = 0; i < tiles.Count; i++)
        {
            GridPosition at = _world.Get<GridPosition>(tiles[i]);
            if (at.X == x && at.Y == y)
            {
                entity = tiles[i];
                tile = _world.Get<Tile>(tiles[i]);
                return true;
            }
        }

        return false;
    }

    private void SetTileKind(int x, int y, TileKind kind)
    {
        if (TryGetTileAt(x, y, out EntityId entity, out Tile tile))
        {
            tile.Kind = kind;
            tile.Blocked = false;
            _world.Set(entity, tile);
            return;
        }

        AddTile(x, y, kind, blocked: false);
    }
}
