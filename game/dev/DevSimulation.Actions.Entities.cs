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

    /// <summary>在畜栏范围里按「先 y 后 x」找第一块没被动物或建筑占用的格子。</summary>
    private bool TryFindPenCell(out GridPoint cell)
    {
        var occupied = new HashSet<(int X, int Y)>();
        foreach (EntityId entity in _world.EntitiesWith<Animal, GridPosition>())
        {
            GridPosition at = _world.Get<GridPosition>(entity);
            occupied.Add((at.X, at.Y));
        }

        foreach (EntityId entity in _world.EntitiesWith<Building, GridPosition>())
        {
            Building building = _world.Get<Building>(entity);
            if (!_content.Buildings.Contains(building.BuildingHandle))
            {
                continue;
            }

            BuildingDef definition = _content.Buildings[building.BuildingHandle];
            GridPosition at = _world.Get<GridPosition>(entity);
            for (int y = at.Y; y < at.Y + definition.HeightCells; y++)
            {
                for (int x = at.X; x < at.X + definition.WidthCells; x++)
                {
                    occupied.Add((x, y));
                }
            }
        }

        for (int y = PenTop; y <= PenBottom; y++)
        {
            for (int x = PenLeft; x <= PenRight; x++)
            {
                if (!occupied.Contains((x, y)))
                {
                    cell = new GridPoint(x, y);
                    return true;
                }
            }
        }

        cell = default;
        return false;
    }

    private int CountAnimals(int handle)
    {
        int count = 0;
        IReadOnlyList<EntityId> animals = _world.EntitiesWith<Animal>();
        for (int i = 0; i < animals.Count; i++)
        {
            if (_world.Get<Animal>(animals[i]).AnimalHandle == handle)
            {
                count++;
            }
        }

        return count;
    }

    private bool TryFindBuilding(string buildingId, out GridPosition origin, out EntityId entity)
    {
        origin = default;
        entity = EntityId.None;
        if (!_content.Buildings.TryGetHandle(buildingId, out int handle))
        {
            return false;
        }

        IReadOnlyList<EntityId> buildings = _world.EntitiesWith<Building, GridPosition>();
        for (int i = 0; i < buildings.Count; i++)
        {
            Building building = _world.Get<Building>(buildings[i]);
            if (building.BuildingHandle != handle)
            {
                continue;
            }

            origin = _world.Get<GridPosition>(buildings[i]);
            entity = buildings[i];
            return true;
        }

        return false;
    }

    private EntityId? ActiveJobAt(GridPosition origin)
    {
        for (int i = 0; i < _jobs.Count; i++)
        {
            EntityId jobEntity = _jobs[i];
            if (_world.TryGet(jobEntity, out FactoryJob job)
                && _world.TryGet(jobEntity, out GridPosition at)
                && !job.Done
                && at.X == origin.X && at.Y == origin.Y)
            {
                return jobEntity;
            }
        }

        return null;
    }

    private void Plant(PlantCrop plant)
    {
        _content.Crops.TryGet(plant.CropId, out CropDef def, out int handle);
        SetGold(_gold - def.SeedCost);
        _world.Add(plant.Plot, new Crop
        {
            CropHandle = handle,
            PlantedTick = _tick,
            Stage = 0,
            StageProgress = 0,
            Mature = false,
            Harvests = 0,
            Water = _content.Constants.InitialWater,
            WateredFromTick = _tick,
            WateredUntilTick = _tick + _content.Constants.WaterWindowTicks,
            BonusPrice = 0,
            BonusQuantity = 0,
        });
        Emit(new CropPlanted(_tick, ++_seq, plant.Plot, handle, false));
        AppendLog(LogTrigger.CropPlanted, 1);
    }

    private void Water(WaterPlot water)
    {
        _world.TryGet(water.Plot, out Crop crop);
        long until = _tick + _content.Constants.WaterWindowTicks;
        crop.WateredFromTick = _tick;
        crop.WateredUntilTick = until;
        _world.Set(water.Plot, crop);
        Emit(new CropWatered(_tick, ++_seq, water.Plot, crop.CropHandle, until, WaterSource.Manual));
    }

    /// <summary>
    /// 手动登记图鉴：一次命令内累计 <paramref name="count"/> 次，只发一条事件，
    /// FirstTime 取登记前的 Discovered。
    /// </summary>
    private CommandResult DiscoverBible(DiscoverBibleEntry discover)
    {
        _content.Bibles.TryGet(discover.BibleId, out BibleDef _, out int handle);
        if (!TryRegisterBible(handle, discover.Count, out EntityId entity, out bool firstTime, out int total))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        Emit(new BibleDiscovered(_tick, ++_seq, handle, firstTime, total));
        // 契约未定义 DiscoverBibleEntry 的成功字段：Entity 指向条目实体，Amount 保持 0。
        return CommandResult.Ok(entity: entity);
    }

    /// <summary>按「Kind + Target」自动登记一次；同一目标只登记第一条图鉴定义。</summary>
    private void RegisterBibleFor(string kind, string target)
    {
        for (int handle = 0; handle < _content.Bibles.Count; handle++)
        {
            BibleDef def = _content.Bibles[handle];
            if (def.Kind != kind || def.Target != target)
            {
                continue;
            }

            if (TryRegisterBible(handle, 1, out _, out bool firstTime, out int total))
            {
                Emit(new BibleDiscovered(_tick, ++_seq, handle, firstTime, total));
            }

            return;
        }
    }

    private bool TryRegisterBible(
        int handle,
        int count,
        out EntityId entity,
        out bool firstTime,
        out int total)
    {
        entity = EntityId.None;
        firstTime = false;
        total = 0;
        if (count <= 0 || !_world.TryFind<BibleEntry>(handle, out entity))
        {
            return false;
        }

        BibleEntry entry = _world.Get<BibleEntry>(entity);
        firstTime = !entry.Discovered;
        entry.Discovered = true;
        entry.Count += count;
        total = entry.Count;
        _world.Set(entity, entry);
        return true;
    }

    /// <summary>追加持久日志：按触发器找模板，缺失静默返回，超上限淘汰最旧。</summary>
    private void AppendLog(LogTrigger trigger, long value)
    {
        int handle = -1;
        for (int i = 0; i < _content.EventLogs.Count && handle < 0; i++)
        {
            handle = _content.EventLogs[i].Trigger == trigger ? i : -1;
        }

        AppendLogEntry(handle, value);
    }

    /// <summary>系统/调试入口：按日志模板 id 直接追加一条记录。</summary>
    private CommandResult AppendEventLogNow(AppendEventLog append)
    {
        _content.EventLogs.TryGetHandle(append.LogId, out int handle);
        AppendLogEntry(handle, append.Value);
        return CommandResult.Ok();
    }

    private void AppendLogEntry(int handle, long value)
    {
        if (handle < 0) return;
        _world.Add(_world.Create(), new EventLogEntry
        {
            LogHandle = handle,
            DayIndex = _calendar.DayIndex(_tick),
            Seq = ++_logSeq,
            Value = value,
        });
        if (_world.Count<EventLogEntry>() > MaxLogEntries)
        {
            EntityId oldest = _world.EntitiesWith<EventLogEntry>()
                .OrderBy(id => _world.Get<EventLogEntry>(id).Seq)
                .First();
            _world.Destroy(oldest.Value);
        }

        Emit(new EventLogAppended(_tick, ++_seq, handle, value));
    }
}
