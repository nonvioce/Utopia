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

    private bool IsSeasonOpen(GatheringNodeDef definition) =>
        definition.Seasons.Count == 0 || definition.Seasons.Contains(Date.SeasonIndex);

    private CommandResult ValidateGather(Gather gather)
    {
        if (!_content.GatheringNodes.TryGet(gather.NodeId, out GatheringNodeDef definition, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (!string.IsNullOrEmpty(definition.Crop)
            && !_content.Crops.TryGetHandle(definition.Crop, out _))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (!IsSeasonOpen(definition))
        {
            return CommandResult.Fail(CommandError.SeasonClosed);
        }

        if (!_world.TryFind<GatherNode>(handle, out EntityId node)
            || _world.Get<GatherNode>(node).Remaining <= 0)
        {
            return CommandResult.Fail(CommandError.NodeNotReady);
        }

        return CommandResult.Ok(
            definition.GatherGold,
            node,
            string.IsNullOrEmpty(definition.Crop) ? 0 : 1);
    }

    /// <summary>采一次：扣次数、产物入仓、加金币；采空后按内容表排再生。</summary>
    private CommandResult GatherNow(Gather gather)
    {
        _content.GatheringNodes.TryGet(gather.NodeId, out GatheringNodeDef definition, out int handle);
        _world.TryFind<GatherNode>(handle, out EntityId entity);
        GatherNode node = _world.Get<GatherNode>(entity);

        int cropHandle = -1;
        int units = 0;
        if (!string.IsNullOrEmpty(definition.Crop)
            && _content.Crops.TryGetHandle(definition.Crop, out cropHandle))
        {
            units = _content.Tuning.Gather.UnitsPerGather;
            AddToBarn(definition.Crop, units);
        }

        node.Remaining--;
        if (node.Remaining <= 0)
        {
            node.RegrowTick = definition.RegrowTicks > 0 ? _tick + definition.RegrowTicks : 0;
        }

        _world.Set(entity, node);
        SetGold(_gold + definition.GatherGold);
        Emit(new Gathered(_tick, ++_seq, handle, cropHandle, units, definition.GatherGold));
        AppendLog(LogTrigger.Gathered, units);
        return CommandResult.Ok(definition.GatherGold, entity, units);
    }

    private CommandResult ValidateBuyVehicle(BuyVehicle buy)
    {
        if (!_content.Vehicles.TryGet(buy.VehicleId, out VehicleDef definition, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        foreach (EntityId entity in _world.EntitiesWith<Vehicle>())
        {
            if (_world.Get<Vehicle>(entity).VehicleHandle == handle)
            {
                return CommandResult.Fail(CommandError.AlreadyOwned);
            }
        }

        if (!TryFindGarageCell(out _))
        {
            return CommandResult.Fail(CommandError.CellOccupied);
        }

        return _gold < definition.BuyCost
            ? CommandResult.Fail(CommandError.InsufficientGold, definition.BuyCost - _gold)
            : CommandResult.Ok(-definition.BuyCost);
    }

    private CommandResult BuyVehicleNow(BuyVehicle buy)
    {
        _content.Vehicles.TryGet(buy.VehicleId, out VehicleDef definition, out int handle);
        if (!TryFindGarageCell(out GridPoint cell))
        {
            return CommandResult.Fail(CommandError.CellOccupied);
        }

        int entity = _world.Create();
        _world.Add(entity, new Vehicle
        {
            VehicleHandle = handle,
            Level = 1,
            Phase = VehiclePhase.Idle,
            GridX = cell.X,
            GridY = cell.Y,
            HomeX = cell.X,
            HomeY = cell.Y,
            TargetX = cell.X,
            TargetY = cell.Y,
            CargoCropHandle = -1,
            CargoUnits = 0,
            CargoQuality = 0,
            CargoPriceBonus = 0,
            MoveCreditBp = 0,
        });

        SetGold(_gold - definition.BuyCost);
        Emit(new VehicleBought(_tick, ++_seq, new EntityId(entity), handle));
        AppendLog(LogTrigger.VehicleBought, 1);
        return CommandResult.Ok(-definition.BuyCost, new EntityId(entity));
    }

    private CommandResult ValidateUpgradeVehicle(UpgradeVehicle upgrade)
    {
        if (!_world.TryGet(upgrade.Vehicle, out Vehicle vehicle)
            || !_content.Vehicles.Contains(vehicle.VehicleHandle))
        {
            return CommandResult.Fail(CommandError.NotAVehicle);
        }

        VehicleDef definition = _content.Vehicles[vehicle.VehicleHandle];
        if (vehicle.Level >= Math.Max(1, definition.MaxLevel))
        {
            return CommandResult.Fail(CommandError.MaxLevel);
        }

        long cost = definition.UpgradeCost * Math.Max(1, vehicle.Level);
        return _gold < cost
            ? CommandResult.Fail(CommandError.InsufficientGold, cost - _gold)
            : CommandResult.Ok(-cost, amount: vehicle.Level + 1);
    }

    private CommandResult UpgradeVehicleNow(UpgradeVehicle upgrade)
    {
        _world.TryGet(upgrade.Vehicle, out Vehicle vehicle);
        VehicleDef definition = _content.Vehicles[vehicle.VehicleHandle];
        long cost = definition.UpgradeCost * Math.Max(1, vehicle.Level);

        vehicle.Level++;
        _world.Set(upgrade.Vehicle, vehicle);
        SetGold(_gold - cost);
        Emit(new VehicleUpgraded(_tick, ++_seq, upgrade.Vehicle, vehicle.Level));
        AppendLog(LogTrigger.VehicleUpgraded, vehicle.Level);
        return CommandResult.Ok(-cost, upgrade.Vehicle, vehicle.Level);
    }

    /// <summary>车库格按声明顺序分配：已购车辆数就是下一个空位下标。</summary>
    private bool TryFindGarageCell(out GridPoint cell)
    {
        int used = _world.Count<Vehicle>();
        IReadOnlyList<GridPoint> garages = _content.Map.Garages;
        if (used >= 0 && used < garages.Count)
        {
            cell = garages[used];
            return true;
        }

        cell = default;
        return false;
    }

    private void AddToBarn(string cropId, int units, int quality = -1)
    {
        int current = StockOf(cropId);
        int next = current + units;
        _barn[cropId] = next;
        if (!_content.Crops.TryGetHandle(cropId, out int cropHandle))
        {
            return;
        }

        if (_barnSlotIds.TryGetValue(cropId, out int slotId))
        {
            int keptQuality = quality >= 0
                ? quality
                : _world.TryGet(new EntityId(slotId), out BarnSlot old)
                    ? old.Quality
                    : 0;
            _world.Set(slotId, new BarnSlot
            {
                CropHandle = cropHandle,
                Units = next,
                Quality = keptQuality,
                PriceBonus = 0,
            });
            return;
        }

        // 新产物第一次入仓时补一个 BarnSlot 实体，保证 Rules.Inventory 与存档能看见。
        int entity = _world.Create();
        _world.Add(entity, new BarnSlot
        {
            CropHandle = cropHandle,
            Units = next,
            Quality = quality >= 0 ? quality : 0,
            PriceBonus = 0,
        });
        _barnSlotIds[cropId] = entity;
    }

    /// <summary>当前库存摞的品质；没有库存时为 0。只服务 dev 的组合品质透传。</summary>
    private int QualityOf(string cropId)
    {
        return _barnSlotIds.TryGetValue(cropId, out int slotId)
            && _world.TryGet(new EntityId(slotId), out BarnSlot slot)
            ? slot.Quality
            : 0;
    }
}
