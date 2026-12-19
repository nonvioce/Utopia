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

    public Snapshot CaptureSnapshot() => new(_tick, 0, _world.EntityCount, string.Empty);

    private void BuildWorld(long gold)
    {
        _gold = gold;

        _walletId = _world.Create();
        _world.Add(_walletId, new Wallet { Gold = gold });
        _clockId = _world.Create();
        _world.Add(_clockId, new SimClock { Tick = _tick, EventSeq = 0 });

        // 只有 Initial 槽位开局就是耕地；Purchase 槽位在 BuyLand 成功时才创建 Soil。
        foreach (PlotSlotDef slot in _content.Map.Plots)
        {
            if (slot.Unlock == PlotUnlock.Initial)
            {
                CreatePlotAt(slot.X, slot.Y, largeBlockPercent: 0);
            }
        }

        BuildLandStates();
        BuildProgressStates();

        foreach (GridPoint road in _content.Map.InitialRoads)
        {
            AddTile(road.X, road.Y, TileKind.Road, blocked: false);
        }

        foreach (MapBlockDef block in _content.Map.Blocks)
        {
            for (int y = block.Y; y < block.Y + block.Height; y++)
            {
                for (int x = block.X; x < block.X + block.Width; x++)
                {
                    AddTile(x, y, TileKind.Water, blocked: true);
                }
            }
        }

        BuildBuildings();
        BuildAnimals();
        BuildInventory();
        BuildWorkers();
        BuildVisitors();
        BuildWeather();
        InitializeSkillShop();
        BuildBibles();
        BuildGatherNodes();

        if (_content.IsStress)
        {
            PlantStressCrops();
        }
        else
        {
            // 开局预种 8 株，保证第一帧就有作物可见。
            for (int i = 0; i < 8; i++)
            {
                int plotId = _plotIds[(i + 1) * 7 % _plotIds.Count];
                if (_world.Has<Crop>(new EntityId(plotId)))
                {
                    continue;
                }

                int cropHandle = i % 4;
                _world.Add(plotId, new Crop
                {
                    CropHandle = cropHandle,
                    PlantedTick = _tick,
                    Stage = i % 3,
                    StageProgress = 0,
                    Mature = false,
                    Harvests = 0,
                    Water = 50,
                    WateredFromTick = _tick,
                    WateredUntilTick = _tick + StageTicks,
                    BonusPrice = 0,
                    BonusQuantity = 0,
                });
                AppendLog(LogTrigger.CropPlanted, 1);
            }

            // 再补两株成熟作物，首帧就能看到收获态。
            for (int i = 0; i < 2; i++)
            {
                int plotId = _plotIds[(i + 3) * 11 % _plotIds.Count];
                if (_world.Has<Crop>(new EntityId(plotId)))
                {
                    continue;
                }

                _world.Add(plotId, new Crop
                {
                    CropHandle = (i + 2) % 4,
                    PlantedTick = _tick,
                    Stage = 3,
                    StageProgress = RuleUnits.ProgressPerTick,
                    Mature = true,
                    Harvests = 0,
                    Water = 70,
                    WateredFromTick = _tick,
                    WateredUntilTick = _tick + StageTicks,
                    BonusPrice = 0,
                    BonusQuantity = 0,
                });
                AppendLog(LogTrigger.CropPlanted, 1);
            }
        }
    }
}
