using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Sim;
using Funfun.Game.UI;
using Funfun.Game.World;
using Godot;

namespace Funfun.Game.App;

/// <summary>
/// 性能长跑（<c>--smoke --soak</c>）：压测规模内容连续推进 5 万 tick，
/// 用真实现表现层事件/刷新链路做命令 churn，并在 GC 后采样托管堆。
/// 断言：场景/视图/对象池节点不增长、池空闲不超过上限且总量稳定、
/// 托管堆不线性上涨、单帧世界查询不超上限、动态信号可断开、Timer/Tween 不堆积。
/// 只读/只调既有命令与信号，不重算任何游戏规则。
/// </summary>
public partial class Main
{

    /// <summary>长跑命令 churn：全走 SimHost 命令与 Validate，不直接改世界。</summary>
    private void RunSoakCommandCycle(ISimulation sim, int cycle, SoakWork work)
    {
        // 成熟收获 → 立即补种，触发 CropHarvested/CropPlanted 与作物精灵池取还。
        List<int> mature = _world.MaturePlotIds();
        int harvestBudget = Math.Min(4, mature.Count);
        for (int i = 0; i < harvestBudget; i++)
        {
            int plot = mature[i];
            if (!_simHost.TryHarvest(plot))
            {
                continue;
            }

            work.Harvest++;
            if (TryPlantAnyCrop(sim, plot))
            {
                work.Plant++;
            }
        }

        // 缺水地块浇水，触发 CropWatered 与徽标刷新。
        List<int> thirsty = _world.WaterNeededPlotIds();
        int waterBudget = Math.Min(4, thirsty.Count);
        for (int i = 0; i < waterBudget; i++)
        {
            if (_simHost.TryWater(thirsty[i]))
            {
                work.Water++;
            }
        }

        // 卖货保持仓库库存有界，并触发 GoldChanged / 金币刷新。
        SellExcessStock(sim, work);

        for (int handle = 0; handle < sim.Content.Animals.Count; handle++)
        {
            string id = sim.Content.Animals[handle].Id;
            if (_simHost.ValidateFeedAnimals(id).IsSuccess && _simHost.TryFeedAnimals(id))
            {
                work.Feed++;
            }
        }

        for (int handle = 0; handle < sim.Content.GatheringNodes.Count; handle++)
        {
            string id = sim.Content.GatheringNodes[handle].Id;
            if (_simHost.ValidateGather(id).IsSuccess && _simHost.TryGather(id))
            {
                work.Gather++;
            }
        }

        int factoryStarted = 0;
        for (int handle = 0; handle < sim.Content.FactoryRecipes.Count && factoryStarted < 2; handle++)
        {
            string id = sim.Content.FactoryRecipes[handle].Id;
            if (_simHost.ValidateStartFactoryJob(id).IsSuccess && _simHost.TryStartFactoryJob(id))
            {
                work.Factory++;
                factoryStarted++;
            }
        }

        // 对象池回池 churn：工人解雇/再雇、建筑放置/拆除。
        if (cycle % 4 == 3)
        {
            ChurnWorker(sim, work);
        }

        if (cycle % 5 == 4)
        {
            ChurnBuilding(sim, work);
        }
    }

    private bool TryPlantAnyCrop(ISimulation sim, int plot)
    {
        var entity = new EntityId(plot);
        // 偶数地块优先补种玉米（动物饲料），其余按内容顺序轮转，保证库存与事件种类覆盖。
        if (plot % 2 == 0
            && sim.Content.Crops.TryGet("corn", out CropDef? corn, out _)
            && corn is not null
            && sim.Validate(new PlantCrop(entity, corn.Id)).IsSuccess
            && _simHost.TryPlant(plot, corn.Id))
        {
            return true;
        }

        for (int handle = 0; handle < sim.Content.Crops.Count; handle++)
        {
            CropDef definition = sim.Content.Crops[handle];
            if (!definition.Plantable)
            {
                continue;
            }

            if (sim.Validate(new PlantCrop(entity, definition.Id)).IsSuccess
                && _simHost.TryPlant(plot, definition.Id))
            {
                return true;
            }
        }

        return false;
    }

    private void SellExcessStock(ISimulation sim, SoakWork work)
    {
        for (int handle = 0; handle < sim.Content.Crops.Count; handle++)
        {
            string id = sim.Content.Crops[handle].Id;
            int stock = sim.Rules.Inventory.CountUnits(handle);
            bool feedCrop = IsAnimalFeedCrop(sim, id);
            int threshold = feedCrop ? 120 : 16;
            int kept = feedCrop ? 60 : 8;
            if (stock < threshold)
            {
                continue;
            }

            int units = Math.Min(stock - kept, 20);
            if (sim.Validate(new SellCrop(id, units)).IsSuccess && _simHost.TrySell(id, units))
            {
                work.Sell++;
            }
        }
    }

    private static bool IsAnimalFeedCrop(ISimulation sim, string cropId)
    {
        for (int handle = 0; handle < sim.Content.Animals.Count; handle++)
        {
            if (string.Equals(sim.Content.Animals[handle].FeedCrop, cropId, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private void ChurnWorker(ISimulation sim, SoakWork work)
    {
        int victim = 0;
        foreach (EntityId entity in sim.World.EntitiesWith<Worker>())
        {
            victim = entity.Value;
            break;
        }

        if (victim == 0 || !_simHost.TryFireWorker(victim))
        {
            return;
        }

        work.Fire++;
        for (int handle = 0; handle < sim.Content.Workers.Count; handle++)
        {
            string id = sim.Content.Workers[handle].Id;
            if (!_simHost.CanHireWorker(id))
            {
                continue;
            }

            if (_simHost.TryHireWorker(id))
            {
                work.Hire++;
            }

            break;
        }
    }

    private void ChurnBuilding(ISimulation sim, SoakWork work)
    {
        var before = new HashSet<int>();
        foreach (EntityId entity in sim.World.EntitiesWith<Building>())
        {
            before.Add(entity.Value);
        }

        bool placed = false;
        for (int handle = 0; handle < sim.Content.Buildings.Count && !placed; handle++)
        {
            string id = sim.Content.Buildings[handle].Id;
            if (!_simHost.CanPlaceBuildingAtNextFree(id))
            {
                continue;
            }

            if (_simHost.TryPlaceBuildingAtNextFree(id))
            {
                work.Build++;
                placed = true;
            }
        }

        if (!placed)
        {
            return;
        }

        int newEntity = 0;
        foreach (EntityId entity in sim.World.EntitiesWith<Building>())
        {
            if (!before.Contains(entity.Value))
            {
                newEntity = entity.Value;
                break;
            }
        }

        if (newEntity != 0
            && sim.World.TryGet(new EntityId(newEntity), out GridPosition at)
            && _simHost.TryDemolishBuilding(at.X, at.Y))
        {
            work.Demolish++;
        }
    }

    private static int ReadSoakTicks()
    {
        int ticks = SoakDefaultTicks;
        foreach (string value in OS.GetCmdlineUserArgs())
        {
            if (!value.StartsWith("--soak-ticks=", StringComparison.Ordinal))
            {
                continue;
            }

            if (int.TryParse(value.Substring("--soak-ticks=".Length), out int parsed) && parsed > 0)
            {
                ticks = parsed;
            }
        }

        return ticks;
    }

    /// <summary>逐 tick 固定步：模拟推进 + 真实世界/HUD 帧回调（1 tick = 1 帧 20Hz）。</summary>
    private double RunSoakTicks(
        ISimulation sim,
        int ticks,
        double stepDelta)
    {
        var stopwatch = Stopwatch.StartNew();
        for (int i = 0; i < ticks; i++)
        {
            _simHost.StepTicks(1);
            _world._Process(stepDelta);
            _hud._Process(stepDelta);
        }

        stopwatch.Stop();
        return stopwatch.Elapsed.TotalMilliseconds;
    }

    private void RunSoakCommandCycleWithProbe(
        ISimulation sim,
        int cycle,
        SoakWork work,
        double stepDelta)
    {
        int connectionsBefore = CountSignalConnections(_simHost);
        int probeHits = 0;
        Callable probe = Callable.From<long>(tick => probeHits++);
        Error connected = _simHost.Connect(SimHost.SignalName.Ticked, probe);
        int connectionsDuring = CountSignalConnections(_simHost);
        try
        {
            RunSoakCommandCycle(sim, cycle, work);
        }
        finally
        {
            _simHost.Disconnect(SimHost.SignalName.Ticked, probe);
        }

        int connectionsAfter = CountSignalConnections(_simHost);
        int hitsAtDisconnect = probeHits;
        // 断开后再推一次 0 tick：仅发 Ticked，已断开的探针不得再收到回调。
        _simHost.StepTicks(0);
        bool silentAfterDisconnect = probeHits == hitsAtDisconnect;
        work.ProbeCycles++;
        work.ProbeHits += probeHits;
        if (connected != Error.Ok
            || connectionsDuring != connectionsBefore + 1
            || connectionsAfter != connectionsBefore
            || !silentAfterDisconnect)
        {
            work.ProbeLeaks++;
            GD.PushError("soak 动态信号探针异常：cycle=" + cycle
                + " connect=" + connected
                + " conns=" + connectionsBefore + "/" + connectionsDuring + "/" + connectionsAfter
                + " hits=" + hitsAtDisconnect + "/" + probeHits);
        }
    }
}
