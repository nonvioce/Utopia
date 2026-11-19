using System;
using System.Collections.Generic;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using DomainWorld = SimCore.Domain.WorldCore;
using DomainFarm = SimCore.Domain.FarmCore;
using DomainEntity = SimCore.Domain.EntityCore;
using DomainBreed = SimCore.Domain.BreedCore;

namespace SimCore.Domain.AutoCore
{
    public sealed partial class AutoCore
    {
        private void TickFarm(MachineInstance machine, in MachineDto dto)
        {
            if (!machine.Owner.IsValid || !_entityQuery.IsAlive(machine.Owner)) return;
            bool hasWater = dto.WaterIntakeRadius <= 0
                || _worldQuery.NearWater(machine.Cell, dto.WaterIntakeRadius);

            // 采集器:只采面前 1 格成熟作物(矿脉/野生采集见文档的后续项)。
            if (dto.ToolTier > 0 && dto.Range <= 1 && (dto.FarmActions & MachineFarmActions.Harvest) != 0)
            {
                Cell front = FrontCell(machine);
                if (TryHarvestCrop(machine, front))
                {
                    SetState(machine, MachineState.Working);
                    return;
                }
                SetState(machine, MachineState.Idle);
                return;
            }

            bool acted = false;
            int radius = Math.Max(1, dto.FarmRadius);
            for (int p = 0; p < _farm.PlotCount; p++)
            {
                DomainFarm.PlotView plot = _farm.GetPlotAt(p);
                if (Math.Max(Math.Abs(plot.Cell.X - machine.Cell.X), Math.Abs(plot.Cell.Y - machine.Cell.Y)) > radius)
                    continue;
                if ((dto.FarmActions & MachineFarmActions.Water) != 0 && hasWater
                    && !plot.WateredToday)
                {
                    var water = new DomainFarm.WaterPayload(plot.PlotId, Fp32.FromRatio(1, 2), 1);
                    uint wh = _arena.Alloc(water);
                    _bus.Publish(SimEvent.Directed(EventIds.WaterRequest, machine.Owner, machine.Owner, Fp32.Zero, wh));
                    acted = true;
                }
                if ((dto.FarmActions & MachineFarmActions.Harvest) != 0 && plot.Mature
                    && plot.Owner == machine.Owner)
                {
                    var harvest = new DomainFarm.HarvestPayload(plot.PlotId, 1);
                    uint hh = _arena.Alloc(harvest);
                    _bus.Publish(SimEvent.Directed(EventIds.HarvestRequest, machine.Owner, machine.Owner, Fp32.Zero, hh));
                    acted = true;
                }
            }

            if ((dto.FarmActions & MachineFarmActions.Hatch) != 0 && _breed != null)
            {
                int eggs = _breed.EggCount;
                for (int i = 0; i < eggs; i++)
                {
                    DomainBreed.EggView egg = _breed.EggAt(i);
                    if (egg.Owner != machine.Owner || egg.HatchDueTick > _tick) continue;
                    if (Math.Max(Math.Abs(egg.Cell.X - machine.Cell.X), Math.Abs(egg.Cell.Y - machine.Cell.Y)) > radius)
                        continue;
                    _bus.Publish(SimEvent.Directed(EventIds.HatchRequest, egg.Egg, machine.Owner, Fp32.Zero));
                    acted = true;
                }
            }
            if (!hasWater && (dto.FarmActions & MachineFarmActions.Water) != 0)
                SetState(machine, MachineState.MissingWater, MachineStateReason.MissingWater);
            else
                SetState(machine, acted ? MachineState.Working : MachineState.Idle);
        }

        /// <summary>技能「自动收获」:玩家半径内成熟作物定期自动收获(30 tick 一次)。</summary>
        private void TickAutoHarvest()
        {
            if (!_player.IsValid || !_entityQuery.IsAlive(_player) || _tick % 30 != 0) return;
            Fp32 radiusStat = _entityQuery.GetStat(_player, StatKey.AutoHarvestRadius);
            int radius = radiusStat.ToIntFloor();
            if (radius <= 0) return;
            Cell playerCell = _entityQuery.Position(_player);
            for (int p = 0; p < _farm.PlotCount; p++)
            {
                DomainFarm.PlotView plot = _farm.GetPlotAt(p);
                if (!plot.Mature || plot.Owner != _player) continue;
                if (Math.Max(Math.Abs(plot.Cell.X - playerCell.X),
                    Math.Abs(plot.Cell.Y - playerCell.Y)) > radius) continue;
                var harvest = new DomainFarm.HarvestPayload(plot.PlotId, 1);
                uint h = _arena.Alloc(harvest);
                _bus.Publish(SimEvent.Directed(EventIds.HarvestRequest, _player, _player, Fp32.Zero, h));
            }
        }

        /// <summary>采集器:面前 1 格的成熟作物收获到机器输出缓冲(归机器主人地块)。</summary>
        private bool TryHarvestCrop(MachineInstance machine, Cell cell)
        {
            int plotId = _farm.PlotIdAtCell(cell);
            if (plotId == 0) return false;
            for (int p = 0; p < _farm.PlotCount; p++)
            {
                DomainFarm.PlotView plot = _farm.GetPlotAt(p);
                if (plot.PlotId != plotId) continue;
                if (!plot.Mature || plot.Owner != machine.Owner) return false;
                var harvest = new DomainFarm.HarvestPayload(plot.PlotId, 1);
                uint hh = _arena.Alloc(harvest);
                _bus.Publish(SimEvent.Directed(EventIds.HarvestRequest, machine.Owner, machine.Owner, Fp32.Zero, hh));
                return true;
            }
            return false;
        }

        private void TickSpawner(MachineInstance machine, in MachineDto dto)
        {
            if (dto.SpawnRaceRef == 0 || !machine.Owner.IsValid) return;
            if (_spawned.TryGetValue(machine.Id, out HashSet<EntityId>? alive))
            {
                alive.RemoveWhere(e => !_world.Exists(e));
                machine.SpawnedAlive = alive.Count;
            }
            if (dto.SpawnMax <= 0 || machine.SpawnedAlive >= dto.SpawnMax)
            {
                SetState(machine, MachineState.Idle);
                return;
            }
            if (!Calendar.IsNight(_tick))
            {
                SetState(machine, MachineState.Idle);
                return;
            }
            Cell spawn = FindSpawnCell(machine.Cell);
            if (spawn.X == int.MinValue) return;
            uint correlation = 0x80000000u | machine.Id;
            var spec = new DomainEntity.SpawnSpecPayload(dto.SpawnRaceRef, 0, spawn, machine.Owner, correlation);
            uint h = _arena.Alloc(spec);
            _bus.Publish(SimEvent.Directed(EventIds.SpawnRequest, default, machine.Owner, Fp32.Zero, h));
            SetState(machine, MachineState.Working);
        }

        private Cell FindSpawnCell(Cell center)
        {
            Span<Cell> neighbors = stackalloc Cell[8];
            int n = GridMath.Neighbors8(center, neighbors);
            for (int i = 0; i < n; i++)
            {
                Cell c = neighbors[i];
                if (!_worldQuery.IsCellLoaded(c)) continue;
                if (DomainWorld.WorldCore.IsBlocked(_worldQuery.GetBlock(c))) continue;
                if (_machineAtCell.ContainsKey(c)) continue;
                return c;
            }
            return new Cell(int.MinValue, int.MinValue);
        }

        public void OnEntitySpawned(in SimEvent ev)
        {
            var p = _arena.GetRef<DomainEntity.SpawnPayload>(ev.Payload);
            uint correlation = p.CorrelationRef;
            if ((correlation & 0x80000000u) == 0) return;
            uint machineId = correlation & 0x7FFFFFFFu;
            if (!_machines.TryGetValue(machineId, out MachineInstance? machine)) return;
            EntityId id = ev.Target;
            if (!_world.Exists(id)) return;
            if (!_world.Has<CompAI>(id))
            {
                Cell spawnCell = _world.Has<CompPosition>(id) ? _world.Get<CompPosition>(id).Cell : default;
                _world.Add(id, new CompAI
                {
                    BrainRef = 0, ScheduleState = 0,
                    HomeX = (short)spawnCell.X, HomeY = (short)spawnCell.Y,
                });
            }
            if (!_world.Has<CompDespawnRule>(id))
                _world.Add(id, new CompDespawnRule { RuleRef = 0, DespawnTick = _tick + (ulong)SimClock.TicksPerDay });
            // 掉落表按 race id 约定推导(race:goblin → loot:goblin),不再把所有刷怪塔都写成哥布林。
            uint loot = 0;
            if (_content.TryGetRace(p.RaceRef, out RaceDto race)
                && race.StringId.StartsWith("race:", StringComparison.Ordinal))
                loot = _content.LootTableIdOf("loot:" + race.StringId.Substring("race:".Length));
            if (loot != 0 && !_world.Has<CompLoot>(id))
            {
                var comp = new CompLoot();
                comp.DropTableRefs[0] = loot;
                comp.Count = 1;
                _world.Add(id, in comp);
            }
            if (!_spawned.TryGetValue(machineId, out HashSet<EntityId>? set))
                _spawned[machineId] = set = new HashSet<EntityId>();
            if (set.Add(id)) machine.SpawnedAlive++;
        }

        public void OnEntityDied(in SimEvent ev)
        {
            EntityId id = ev.Target;
            foreach (KeyValuePair<uint, HashSet<EntityId>> kv in _spawned)
            {
                if (!kv.Value.Remove(id)) continue;
                if (_machines.TryGetValue(kv.Key, out MachineInstance? machine))
                    machine.SpawnedAlive = Math.Max(0, machine.SpawnedAlive - 1);
                return;
            }
        }

    }
}
