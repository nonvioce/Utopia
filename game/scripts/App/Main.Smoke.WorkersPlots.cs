using System;
using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 25 / 26 批 smoke：工人雇佣 / 解雇 / 装备、复耕 / 撂荒 / 种植计划 / 指定工人。
    /// 由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs。
    /// </summary>
    private bool RunWorkersPlotsSmoke(out string report)
    {
        // —— 第 25 批：工人雇佣 / 解雇 / 装备（面板信号 → Validate → Execute → 节点增量）——
        bool workerPanelOk = false;
        bool workerHireOk = false;
        bool workerEquipOk = false;
        bool workerFireOk = false;
        bool workerInvalidOk = false;
        bool workerSaveOk = false;
        int workerRows = 0;
        int workerHireRows = 0;
        int workerCountBefore = 0;
        int workerCountAfterHire = 0;
        int workerCountAfterFire = 0;
        int worldWorkersBefore = 0;
        int worldWorkersAfterHire = 0;
        int worldWorkersAfterFire = 0;
        int housingBefore = 0;
        int housingAfterHire = 0;
        int housingAfterFire = 0;
        long workerGoldBefore = 0;
        long workerGoldAfterHire = 0;
        long workerGoldAfterEquip = 0;
        long workerHireCost = 0;
        long workerEquipCost = 0;
        int workerHiredEvents = 0;
        int workerEquipEvents = 0;
        int workerFiredEvents = 0;
        int hiredWorkerId = 0;
        int hiredWorkerHandle = -1;
        int workerEquipHandle = -1;
        int workerEquipBonus = 0;
        string workerHireId = string.Empty;
        string workerEquipId = string.Empty;
        string workerRowName = string.Empty;
        string workerRowStatus = string.Empty;
        string workerRowEquip = string.Empty;
        CommandResult workerHireUnknown = CommandResult.Fail(CommandError.UnknownContent);
        CommandResult workerFireNonWorker = CommandResult.Fail(CommandError.NotAWorker);
        CommandResult workerEquipNonWorker = CommandResult.Fail(CommandError.NotAWorker);
        CommandResult workerEquipUnknown = CommandResult.Fail(CommandError.UnknownContent);
        CommandResult workerEquipAgain = CommandResult.Fail(CommandError.AlreadyEquipped);
        CommandResult workerHousingFull = CommandResult.Fail(CommandError.HousingFull);

        ISimulation workerSim = _simHost.Simulation;
        _hud.OpenWorkers();
        workerRows = _hud.WorkerRowCount;
        workerHireRows = _hud.WorkerHireRowCount;
        workerPanelOk = _hud.WorkerPanelOpen
            && workerHireRows == workerSim.Content.Workers.Count
            && workerRows == workerSim.Rules.Workers.WorkerCount();

        for (int handle = 0; handle < workerSim.Content.Workers.Count && workerHireId.Length == 0; handle++)
        {
            WorkerDef definition = workerSim.Content.Workers[handle];
            if (definition.IsRobot)
            {
                continue;
            }

            if (workerSim.Validate(new HireWorker(definition.Id)).IsSuccess
                && _hud.WorkerHireEnabled(definition.Id))
            {
                workerHireId = definition.Id;
                hiredWorkerHandle = handle;
            }
        }

        if (workerHireId.Length > 0)
        {
            WorkerDef definition = workerSim.Content.Workers[hiredWorkerHandle];
            workerHireCost = definition.HireCost;
            workerCountBefore = workerSim.World.Count<Worker>();
            worldWorkersBefore = _world.WorkerCount;
            housingBefore = workerSim.Rules.Workers.HousingUsed();
            workerGoldBefore = GoldOf(workerSim);
            var workerIdsBefore = new HashSet<int>();
            foreach (EntityId entity in workerSim.World.EntitiesWith<Worker>())
            {
                workerIdsBefore.Add(entity.Value);
            }

            void OnWorkerHired(int workerId, int workerHandle) => workerHiredEvents++;
            _simHost.WorkerHired += OnWorkerHired;
            _hud.PressWorkerHire(workerHireId);
            _simHost.WorkerHired -= OnWorkerHired;

            workerCountAfterHire = workerSim.World.Count<Worker>();
            worldWorkersAfterHire = _world.WorkerCount;
            housingAfterHire = workerSim.Rules.Workers.HousingUsed();
            workerGoldAfterHire = GoldOf(workerSim);

            foreach (EntityId entity in workerSim.World.EntitiesWith<Worker>())
            {
                if (!workerIdsBefore.Contains(entity.Value))
                {
                    hiredWorkerId = entity.Value;
                }
            }

            workerRowName = _hud.WorkerRowName(hiredWorkerId);
            workerRowStatus = _hud.WorkerRowStatus(hiredWorkerId);
            workerHireOk = hiredWorkerId != 0
                && workerHiredEvents == 1
                && workerCountAfterHire == workerCountBefore + 1
                && worldWorkersAfterHire == worldWorkersBefore + 1
                && housingAfterHire == housingBefore + 1
                && workerGoldBefore - workerGoldAfterHire == workerHireCost
                && workerRowName.Contains(definition.Name)
                && workerRowStatus.Length > 0
                && _hud.WorkerRowCount == workerCountAfterHire;

            for (int handle = 0; handle < workerSim.Content.Equipment.Count && workerEquipId.Length == 0; handle++)
            {
                EquipmentDef equipment = workerSim.Content.Equipment[handle];
                if (workerSim.Validate(new BuyEquipment(
                        new EntityId(hiredWorkerId),
                        equipment.Id)).IsSuccess)
                {
                    workerEquipId = equipment.Id;
                    workerEquipHandle = handle;
                    workerEquipCost = equipment.Cost;
                    workerEquipBonus = equipment.WorkBonusBp;
                }
            }

            if (workerEquipId.Length > 0)
            {
                workerHousingFull = workerSim.Validate(new HireWorker(workerHireId));
                workerHireUnknown = workerSim.Validate(new HireWorker("no_such_worker"));
                workerEquipUnknown = workerSim.Validate(new BuyEquipment(
                    new EntityId(hiredWorkerId), "no_such_equipment"));

                int nonWorkerPlot = FindEmptyPlotValue(workerSim);
                workerFireNonWorker = workerSim.Validate(new FireWorker(new EntityId(nonWorkerPlot)));
                workerEquipNonWorker = workerSim.Validate(new BuyEquipment(
                    new EntityId(nonWorkerPlot), workerEquipId));

                void OnWorkerEquip(int workerId, int equipmentHandle) => workerEquipEvents++;
                _simHost.WorkerEquipmentBought += OnWorkerEquip;
                _hud.PressWorkerEquip(hiredWorkerId, workerEquipId);
                _simHost.WorkerEquipmentBought -= OnWorkerEquip;

                workerGoldAfterEquip = GoldOf(workerSim);
                bool equipped = workerSim.World.TryGet(new EntityId(hiredWorkerId), out Worker equippedWorker)
                    && equippedWorker.EquipmentHandle == workerEquipHandle
                    && equippedWorker.WorkBonusBp == workerEquipBonus;
                workerRowEquip = _hud.WorkerRowEquipment(hiredWorkerId);
                workerEquipOk = equipped
                    && workerEquipEvents == 1
                    && workerGoldAfterHire - workerGoldAfterEquip == workerEquipCost
                    && workerRowEquip.Length > 0
                    && workerRowEquip != "无装备";

                workerEquipAgain = workerSim.Validate(new BuyEquipment(
                    new EntityId(hiredWorkerId), workerEquipId));

                if (_factory is not null && _content is not null)
                {
                    SimulationLoadResult workerLoaded = _factory.Load(
                        _content,
                        workerSim.Save(),
                        DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    if (workerLoaded.IsSuccess && workerLoaded.Simulation is not null)
                    {
                        ISimulation loaded = workerLoaded.Simulation;
                        bool loadedEquip = false;
                        foreach (EntityId entity in loaded.World.EntitiesWith<Worker>())
                        {
                            Worker saved = loaded.World.Get<Worker>(entity);
                            if (saved.EquipmentHandle == workerEquipHandle
                                && saved.WorkBonusBp == workerEquipBonus)
                            {
                                loadedEquip = true;
                            }
                        }

                        workerSaveOk = loaded.World.Count<Worker>() == workerCountAfterHire
                            && loadedEquip;
                    }
                }

                void OnWorkerFired(int workerId, int workerHandle) => workerFiredEvents++;
                _simHost.WorkerFired += OnWorkerFired;
                _hud.PressWorkerFire(hiredWorkerId);
                _simHost.WorkerFired -= OnWorkerFired;

                workerCountAfterFire = workerSim.World.Count<Worker>();
                worldWorkersAfterFire = _world.WorkerCount;
                housingAfterFire = workerSim.Rules.Workers.HousingUsed();
                workerFireOk = workerFiredEvents == 1
                    && !workerSim.World.Has<Worker>(new EntityId(hiredWorkerId))
                    && workerCountAfterFire == workerCountBefore
                    && worldWorkersAfterFire == worldWorkersBefore
                    && housingAfterFire == housingBefore
                    && _hud.WorkerRowCount == workerCountAfterFire;
            }

            workerInvalidOk = workerHireUnknown.Error == CommandError.UnknownContent
                && workerHousingFull.Error == CommandError.HousingFull
                && workerEquipUnknown.Error == CommandError.UnknownContent
                && workerEquipAgain.Error == CommandError.AlreadyEquipped
                && workerFireNonWorker.Error == CommandError.NotAWorker
                && workerEquipNonWorker.Error == CommandError.NotAWorker;
        }

        bool workerAllOk = workerPanelOk
            && workerHireOk
            && workerEquipOk
            && workerFireOk
            && workerInvalidOk
            && workerSaveOk;

        // —— 第 26 批：复耕 / 撂荒 / 种植计划 / 指定工人 ——
        ISimulation plotSim = _simHost.Simulation;
        int plotOpsPlot = FindEmptyPlotValue(plotSim);
        bool plotOpsPanelOk = false;
        bool plotFallowOk = false;
        bool plotTillOk = false;
        bool plotPlanOk = false;
        bool plotWorkerOk = false;
        bool plotSaveOk = false;
        bool plotOpsInvalidOk = false;
        int plotFallowEvents = 0;
        int plotTillEvents = 0;
        int plotPlanPlantedEvents = 0;
        long plotGoldBeforeFallow = 0;
        long plotGoldAfterFallow = 0;
        long plotGoldAfterTill = 0;
        long plotGoldBeforePlan = 0;
        long plotGoldAfterPlan = 0;
        long plotTickBeforePlan = 0;
        long plotTickAfterPlan = 0;
        long plotTillCost = plotSim.Content.Constants.TillCost;
        long plotSeedCost = 0;
        string plotPlanCropId = string.Empty;
        int plotPlanCropHandle = -1;
        int plotPreferredWorkerId = 0;
        int plotPlanItemCount = 0;
        int plotWorkerItemCount = 0;
        int plotExpectedPlanItems = 1;
        for (int handle = 0; handle < plotSim.Content.Crops.Count; handle++)
        {
            if (plotSim.Content.Crops[handle].Plantable)
            {
                plotExpectedPlanItems++;
            }
        }

        CommandResult plotFallowAgain = CommandResult.Fail(CommandError.None);
        CommandResult plotTillAgain = CommandResult.Fail(CommandError.None);
        CommandResult plotPlantFallowed = CommandResult.Fail(CommandError.None);
        CommandResult plotTillNotAPlot = CommandResult.Fail(CommandError.None);
        CommandResult plotPlanUnknown = CommandResult.Fail(CommandError.None);
        CommandResult plotWorkerNonWorker = CommandResult.Fail(CommandError.None);
        int plotPlanCropCandidates = 0;
        int plotWorkersBeforePlan = 0;
        bool plotPanelOpen = false;
        bool plotInfoEmpty = true;
        bool plotTillFlag = false;
        bool plotFallowFlag = false;
        bool plotHasSoil = false;
        bool plotProbeFallowed = false;
        CommandResult plotProbeFallow = CommandResult.Fail(CommandError.None);
        CommandResult plotProbeTill = CommandResult.Fail(CommandError.None);

        if (plotOpsPlot != 0)
        {
            for (int handle = 0; handle < plotSim.Content.Crops.Count; handle++)
            {
                CropDef definition = plotSim.Content.Crops[handle];
                if (!definition.Plantable)
                {
                    continue;
                }

                plotPlanCropCandidates++;
                if (plotPlanCropId.Length == 0
                    && plotSim.Validate(new SetPlotPlan(new EntityId(plotOpsPlot), definition.Id, true)).IsSuccess
                    && plotSim.Validate(new PlantCrop(new EntityId(plotOpsPlot), definition.Id)).IsSuccess)
                {
                    plotPlanCropId = definition.Id;
                    plotPlanCropHandle = handle;
                    plotSeedCost = definition.SeedCost;
                }
            }

            plotHasSoil = plotSim.World.TryGet(new EntityId(plotOpsPlot), out Soil probeSoil);
            plotProbeFallowed = plotHasSoil && probeSoil.Fallowed;
            plotProbeFallow = plotSim.Validate(new FallowPlot(new EntityId(plotOpsPlot)));
            plotProbeTill = plotSim.Validate(new TillPlot(new EntityId(plotOpsPlot)));
            _world.SelectPlot(plotOpsPlot);
            plotInfoEmpty = _world.GetPlotInfo(plotOpsPlot).IsEmpty;
            _hud.ShowPlot(_world.GetPlotInfo(plotOpsPlot));
            plotPanelOpen = _hud.PlotPanelOpen;
            plotTillFlag = _hud.PlotTillEnabled;
            plotFallowFlag = _hud.PlotFallowEnabled;
            plotPlanItemCount = _hud.PlotPlanItemCount;
            plotWorkerItemCount = _hud.PlotWorkerItemCount;
            plotOpsPanelOk = _hud.PlotPanelOpen
                && !_hud.PlotTillEnabled
                && _hud.PlotFallowEnabled
                && _hud.PlotPlanOpsEnabled
                && _hud.PlotWorkerOpsEnabled
                && plotPlanItemCount == plotExpectedPlanItems
                && plotWorkerItemCount == plotSim.Rules.Workers.WorkerCount() + 1;

            plotGoldBeforeFallow = GoldOf(plotSim);
            void OnPlotFallowed(int plotId) => plotFallowEvents++;
            _simHost.PlotFallowed += OnPlotFallowed;
            _hud.PressFallowPlot();
            _simHost.PlotFallowed -= OnPlotFallowed;
            plotGoldAfterFallow = GoldOf(plotSim);
            bool fallowed = plotSim.World.TryGet(new EntityId(plotOpsPlot), out Soil fallowSoil)
                && fallowSoil.Fallowed;
            plotFallowAgain = plotSim.Validate(new FallowPlot(new EntityId(plotOpsPlot)));
            plotPlantFallowed = plotSim.Validate(new PlantCrop(new EntityId(plotOpsPlot), plotPlanCropId));
            plotFallowOk = fallowed
                && plotFallowEvents == 1
                && plotGoldAfterFallow == plotGoldBeforeFallow
                && !_hud.PlotFallowEnabled
                && _hud.PlotTillEnabled
                && plotFallowAgain.Error == CommandError.PlotFallowed
                && plotPlantFallowed.Error == CommandError.PlotFallowed;

            void OnPlotTilled(int plotId) => plotTillEvents++;
            _simHost.PlotTilled += OnPlotTilled;
            _hud.PressTillPlot();
            _simHost.PlotTilled -= OnPlotTilled;
            plotGoldAfterTill = GoldOf(plotSim);
            bool tilled = plotSim.World.TryGet(new EntityId(plotOpsPlot), out Soil tillSoil)
                && !tillSoil.Fallowed;
            plotTillAgain = plotSim.Validate(new TillPlot(new EntityId(plotOpsPlot)));
            plotTillNotAPlot = plotSim.Validate(new TillPlot(new EntityId(999999)));
            plotTillOk = tilled
                && plotTillEvents == 1
                && plotGoldBeforeFallow - plotGoldAfterTill == plotTillCost
                && _hud.PlotTillEnabled == false
                && _hud.PlotFallowEnabled
                && plotTillAgain.Error == CommandError.PlotNotFallowed
                && plotTillNotAPlot.Error == CommandError.NotAPlot;

            if (plotPlanCropId.Length > 0)
            {
                int firstWorker = 0;
                var workerValues = new List<int>();
                foreach (EntityId entity in plotSim.World.EntitiesWith<Worker>())
                {
                    workerValues.Add(entity.Value);
                }

                workerValues.Sort();
                if (workerValues.Count > 0)
                {
                    firstWorker = workerValues[0];
                }

                plotWorkersBeforePlan = workerValues.Count;
                plotGoldBeforePlan = GoldOf(plotSim);
                plotTickBeforePlan = plotSim.Tick;

                void OnPlanPlanted(int plotId, int cropHandle)
                {
                    if (plotId == plotOpsPlot && cropHandle == plotPlanCropHandle)
                    {
                        plotPlanPlantedEvents++;
                    }
                }

                _hud.SelectPlotPlan(plotPlanCropId);
                if (firstWorker != 0)
                {
                    _hud.SelectPreferredWorker(firstWorker);
                    plotPreferredWorkerId = firstWorker;
                }

                bool planWritten = plotSim.World.TryGet(new EntityId(plotOpsPlot), out PlotPlan plan)
                    && plan.Enabled
                    && plan.CropHandle == plotPlanCropHandle
                    && (firstWorker == 0 || plan.PreferredWorker.Value == firstWorker);

                _simHost.CropPlanted += OnPlanPlanted;
                for (int step = 0; step < 180; step++)
                {
                    if (plotSim.World.Has<Crop>(new EntityId(plotOpsPlot)))
                    {
                        break;
                    }

                    _simHost.StepTicks(1);
                }

                _simHost.CropPlanted -= OnPlanPlanted;
                plotGoldAfterPlan = GoldOf(plotSim);
                plotTickAfterPlan = plotSim.Tick;
                long crossedDays = (plotTickAfterPlan / plotSim.Calendar.TicksPerDay)
                    - (plotTickBeforePlan / plotSim.Calendar.TicksPerDay);
                bool sowed = plotSim.World.TryGet(new EntityId(plotOpsPlot), out Crop plannedCrop)
                    && plannedCrop.CropHandle == plotPlanCropHandle;
                bool byWorker = false;
                if (sowed && firstWorker != 0)
                {
                    foreach (EntityId entity in plotSim.World.EntitiesWith<Worker>())
                    {
                        if (entity.Value == firstWorker
                            && plotSim.World.TryGet(entity, out Worker sowedWorker)
                            && sowedWorker.Plot.Value == plotOpsPlot
                            && sowedWorker.Task == WorkKind.Sow)
                        {
                            byWorker = true;
                        }
                    }
                }

                plotPlanOk = planWritten
                    && sowed
                    && byWorker
                    && plotPlanPlantedEvents == 1
                    // dev 每跨一天发 10 金；把跨日收入扣掉后，金币差必须正好是种子费。
                    && plotGoldBeforePlan - plotGoldAfterPlan == plotSeedCost - crossedDays * 10
                    && plotSim.World.TryGet(new EntityId(plotOpsPlot), out PlotPlan stillPlan)
                    && stillPlan.Enabled;
                plotWorkerOk = firstWorker != 0
                    && plotSim.World.TryGet(new EntityId(plotOpsPlot), out PlotPlan workerPlan)
                    && workerPlan.PreferredWorker.Value == firstWorker
                    && plotSim.World.Has<Worker>(workerPlan.PreferredWorker)
                    && _hud.PlotWorkerItemCount == plotWorkersBeforePlan + 1;

                if (_factory is not null && _content is not null)
                {
                    SimulationLoadResult plotLoaded = _factory.Load(
                        _content,
                        plotSim.Save(),
                        DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    if (plotLoaded.IsSuccess && plotLoaded.Simulation is not null)
                    {
                        plotSaveOk = plotLoaded.Simulation.World.TryGet(
                                new EntityId(plotOpsPlot),
                                out PlotPlan loadedPlan)
                            && loadedPlan.Enabled
                            && loadedPlan.CropHandle == plotPlanCropHandle
                            && !loadedPlan.PreferredWorker.IsNone
                            && plotLoaded.Simulation.World.Has<Worker>(loadedPlan.PreferredWorker);
                    }
                }
            }

            plotPlanUnknown = plotSim.Validate(
                new SetPlotPlan(new EntityId(plotOpsPlot), "no_such_crop", true));
            plotWorkerNonWorker = plotSim.Validate(
                new SetPreferredWorker(new EntityId(plotOpsPlot), new EntityId(plotOpsPlot)));
            plotOpsInvalidOk = plotPlanUnknown.Error == CommandError.UnknownContent
                && plotWorkerNonWorker.Error == CommandError.NotAWorker;
        }

        bool plotOpsAllOk = plotOpsPlot != 0
            && plotOpsPanelOk
            && plotFallowOk
            && plotTillOk
            && plotPlanOk
            && plotWorkerOk
            && plotSaveOk
            && plotOpsInvalidOk;
        string workersPlotsReport = "workers: rows=" + workerRows + " hireRows=" + workerHireRows
            + "/" + workerSim.Content.Workers.Count
            + " panelOk=" + workerPanelOk
            + " hire=" + workerHireId + " cost=" + workerHireCost
            + " count=" + workerCountBefore + "->" + workerCountAfterHire
            + " world=" + worldWorkersBefore + "->" + worldWorkersAfterHire
            + " housing=" + housingBefore + "->" + housingAfterHire
            + " gold=" + workerGoldBefore + "->" + workerGoldAfterHire
            + " events=" + workerHiredEvents
            + " row=" + workerRowName + "/" + workerRowStatus
            + " hireOk=" + workerHireOk + "\n"
            + "workersEquip: id=" + workerEquipId + " cost=" + workerEquipCost
            + " bonusBp=" + workerEquipBonus
            + " gold=" + workerGoldAfterHire + "->" + workerGoldAfterEquip
            + " events=" + workerEquipEvents
            + " label=" + workerRowEquip
            + " equipOk=" + workerEquipOk + " saveOk=" + workerSaveOk + "\n"
            + "workersFire: count=" + workerCountAfterHire + "->" + workerCountAfterFire
            + " world=" + worldWorkersAfterHire + "->" + worldWorkersAfterFire
            + " housing=" + housingAfterHire + "->" + housingAfterFire
            + " events=" + workerFiredEvents
            + " fireOk=" + workerFireOk + "\n"
            + "workersInvalid: hireUnknown=" + workerHireUnknown.Error
            + " housingFull=" + workerHousingFull.Error
            + " equipUnknown=" + workerEquipUnknown.Error
            + " equipAgain=" + workerEquipAgain.Error
            + " fireNonWorker=" + workerFireNonWorker.Error
            + " equipNonWorker=" + workerEquipNonWorker.Error
            + " invalidOk=" + workerInvalidOk
            + " allOk=" + workerAllOk + "\n"
            + "plotOps: plot=" + plotOpsPlot
            + " infoEmpty=" + plotInfoEmpty
            + " soil=" + plotHasSoil + " fallowed=" + plotProbeFallowed
            + " probeFallow=" + plotProbeFallow.Error + " probeTill=" + plotProbeTill.Error
            + " panelOpen=" + plotPanelOpen
            + " till=" + plotTillFlag + " fallow=" + plotFallowFlag
            + " panelOk=" + plotOpsPanelOk
            + " planItems=" + plotPlanItemCount + "/" + plotExpectedPlanItems
            + " workerItems=" + plotWorkerItemCount
            + " candidates=" + plotPlanCropCandidates + "\n"
            + "plotFallow: events=" + plotFallowEvents
            + " gold=" + plotGoldBeforeFallow + "->" + plotGoldAfterFallow
            + " again=" + plotFallowAgain.Error
            + " plantBlocked=" + plotPlantFallowed.Error
            + " ok=" + plotFallowOk + "\n"
            + "plotTill: events=" + plotTillEvents
            + " cost=" + plotTillCost
            + " gold=" + plotGoldAfterFallow + "->" + plotGoldAfterTill
            + " again=" + plotTillAgain.Error
            + " notAPlot=" + plotTillNotAPlot.Error
            + " ok=" + plotTillOk + "\n"
            + "plotPlan: crop=" + plotPlanCropId + " seedCost=" + plotSeedCost
            + " planted=" + plotPlanPlantedEvents
            + " gold=" + plotGoldBeforePlan + "->" + plotGoldAfterPlan
            + " worker=" + plotPreferredWorkerId
            + " planOk=" + plotPlanOk + " workerOk=" + plotWorkerOk + "\n"
            + "plotPlanInvalid: unknown=" + plotPlanUnknown.Error
            + " nonWorker=" + plotWorkerNonWorker.Error
            + " invalidOk=" + plotOpsInvalidOk
            + " saveOk=" + plotSaveOk
            + " allOk=" + plotOpsAllOk + "\n";
        report = workersPlotsReport;
        return workerAllOk && plotOpsAllOk;
    }
}
