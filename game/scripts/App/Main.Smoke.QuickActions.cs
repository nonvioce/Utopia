using System;
using System.Collections.Generic;
using System.Text;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Sim;
using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 61 批 smoke：连续播种/浇水/收获、失败即停、不越界与状态一致、
    /// 顶栏一键浇水徽标、H/W/P/B/Esc 快捷键与系统面板快捷键表。
    /// 全部通过真实 SimHost 命令与 World 组件断言，不直接写状态。
    /// </summary>
    private bool RunQuickActionsSmoke(out string detail)
    {
        if (_factory is null || _content is null)
        {
            detail = "quickActions: factoryUnavailable\n";
            return false;
        }

        var sb = new StringBuilder();
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        bool plantRapidOk = false;
        bool plantTimeoutOk = false;
        bool plantLongOk = false;
        bool harvestRapidFailOk = false;
        bool harvestLongOk = false;
        bool waterBadgeOk = false;
        bool waterRapidOk = false;
        bool waterLongOk = false;
        bool shortcutOk = false;
        string plantDetail = string.Empty;
        string harvestDetail = string.Empty;
        string waterDetail = string.Empty;
        string shortcutDetail = string.Empty;

        // —— 1) 播种连点：金币只够 2 次，第 3 次失败即停；事件/id 不越界不重复 ——
        ISimulation simA = QuickFreshSim(now);
        string cropId = _hud.CurrentCropId;
        if (!string.IsNullOrEmpty(cropId)
            && simA.Content.Crops.TryGet(cropId, out CropDef? seedDef, out _)
            && seedDef is not null)
        {
            long seedCost = seedDef.SeedCost;
            List<int> empties = QuickEmptySameStatePlots(simA);
            if (seedCost > 0 && empties.Count >= 4)
            {
                QuickSetGold(simA, seedCost * 2);
                _simHost.StepTicks(0);
                int origin = empties[0];
                _world.SelectPlot(origin);
                var planted = new List<int>();
                SimHost.CropPlantedEventHandler onPlanted = (plot, handle) => planted.Add(plot);
                _simHost.CropPlanted += onPlanted;
                try
                {
                    bool enabledBefore = _hud.PlotActionButtonEnabled("plant")
                        && !_hud.PlotActionContinuationActive;
                    bool tap1 = _hud.PressPlotAction("plant");
                    bool afterTap1 = tap1
                        && QuickHasCrop(simA, origin)
                        && GoldOf(simA) == seedCost
                        && planted.Count == 1
                        && planted[0] == origin
                        && _hud.PlotActionContinuationActive
                        && _hud.PlotActionContinuationAction == "plant"
                        && _hud.PlotActionContinuationRemaining == empties.Count - 1
                        && _hud.PlotActionButtonEnabled("plant");

                    bool tap2 = _hud.PressPlotAction("plant");
                    bool afterTap2 = tap2
                        && QuickHasCrop(simA, empties[1])
                        && GoldOf(simA) == 0
                        && planted.Count == 2
                        && planted[1] == empties[1]
                        && _hud.PlotActionContinuationActive
                        && _hud.PlotActionContinuationRemaining == empties.Count - 2;

                    bool tap3 = _hud.PressPlotAction("plant");
                    bool untouched = true;
                    for (int i = 2; i < empties.Count; i++)
                    {
                        if (QuickHasCrop(simA, empties[i]))
                        {
                            untouched = false;
                            break;
                        }
                    }

                    List<int> soilIds = QuickSoilIds(simA);
                    bool afterTap3 = tap3
                        && planted.Count == 2
                        && untouched
                        && !_hud.PlotActionContinuationActive
                        && !_hud.PlotActionButtonEnabled("plant")
                        && QuickUnique(planted)
                        && QuickSubset(planted, soilIds)
                        && QuickUnique(empties);
                    plantRapidOk = enabledBefore && afterTap1 && afterTap2 && afterTap3;

                    // 连点窗口超时：取消队列，按钮恢复 Validate 判定（已种地块不可再播）。
                    ISimulation simT = QuickFreshSim(now);
                    QuickSetGold(simT, seedCost * 3);
                    _simHost.StepTicks(0);
                    List<int> emptiesT = QuickEmptySameStatePlots(simT);
                    if (emptiesT.Count >= 2)
                    {
                        var plantedT = new List<int>();
                        SimHost.CropPlantedEventHandler onPlantedT = (plot, handle) => plantedT.Add(plot);
                        _simHost.CropPlanted += onPlantedT;
                        try
                        {
                            _world.SelectPlot(emptiesT[0]);
                            bool tapA = _hud.PressPlotAction("plant");
                            UpdatePlotActionContinuation(RapidTapWindowSeconds + 0.05f);
                            bool afterTimeout = tapA
                                && plantedT.Count == 1
                                && !_hud.PlotActionContinuationActive
                                && !_hud.PlotActionButtonEnabled("plant");
                            bool tapAfterTimeout = _hud.PressPlotAction("plant");
                            plantTimeoutOk = afterTimeout
                                && !tapAfterTimeout
                                && plantedT.Count == 1;
                        }
                        finally
                        {
                            _simHost.CropPlanted -= onPlantedT;
                        }
                    }

                    // 长按：按同状态队列顺序串行，金币耗尽处停止；抬手不补发单块。
                    ISimulation simB = QuickFreshSim(now);
                    QuickSetGold(simB, seedCost * 3);
                    _simHost.StepTicks(0);
                    List<int> emptiesB = QuickEmptySameStatePlots(simB);
                    if (emptiesB.Count >= 4)
                    {
                        var plantedB = new List<int>();
                        SimHost.CropPlantedEventHandler onPlantedB = (plot, handle) => plantedB.Add(plot);
                        _simHost.CropPlanted += onPlantedB;
                        try
                        {
                            int originB = emptiesB[0];
                            _world.SelectPlot(originB);
                            bool began = _hud.BeginPlotActionHold("plant");
                            _hud.AdvancePlotActionHold(Hud.HoldTriggerSeconds - 0.02f);
                            bool beforeThreshold = plantedB.Count == 0;
                            _hud.AdvancePlotActionHold(0.03f);
                            bool afterChain = began
                                && plantedB.Count == 3
                                && plantedB[0] == originB
                                && plantedB[1] == emptiesB[1]
                                && plantedB[2] == emptiesB[2]
                                && !QuickHasCrop(simB, emptiesB[3])
                                && GoldOf(simB) == 0
                                && !_hud.PlotActionContinuationActive
                                && !_hud.PlotActionButtonEnabled("plant");
                            _hud.EndPlotActionHold("plant");
                            _hud.EmitPlotActionPressedForSmoke("plant");
                            bool noReplay = plantedB.Count == 3 && GoldOf(simB) == 0;
                            plantLongOk = beforeThreshold && afterChain && noReplay;
                        }
                        finally
                        {
                            _simHost.CropPlanted -= onPlantedB;
                        }
                    }

                    plantDetail = "plantRapid: cost=" + seedCost + " empties=" + empties.Count
                        + " rapid=" + plantRapidOk + " timeout=" + plantTimeoutOk
                        + " long=" + plantLongOk;
                }
                finally
                {
                    _simHost.CropPlanted -= onPlanted;
                }
            }
        }

        // —— 2) 收获连点：外部先收掉下一目标 → 连点失败即停，后续成熟地块不动 ——
        ISimulation simC = QuickFreshSim(now);
        _simHost.StepTicks(600);
        _simHost.StepTicks(0);
        List<int> matureC = QuickMaturePlots(simC);
        if (matureC.Count >= 3)
        {
            int m0 = matureC[0];
            int m1 = matureC[1];
            int m2 = matureC[2];
            long goldBefore = GoldOf(simC);
            int stockBefore = TotalStock(simC);
            int cropsBefore = simC.World.Count<Crop>();
            var harvested = new List<int>();
            int harvestUnits = 0;
            SimHost.CropHarvestedEventHandler onHarvested = (plot, handle, units, quality) =>
            {
                harvested.Add(plot);
                harvestUnits += units;
            };
            _simHost.CropHarvested += onHarvested;
            try
            {
                _world.SelectPlot(m0);
                bool tap1 = _hud.PressPlotAction("harvest");
                bool afterTap1 = tap1
                    && harvested.Count == 1
                    && harvested[0] == m0
                    && QuickHasCrop(simC, m0) == false
                    && GoldOf(simC) == goldBefore
                    && _hud.PlotActionContinuationActive
                    && _hud.PlotActionContinuationRemaining == matureC.Count - 1
                    && _hud.PlotActionButtonEnabled("harvest");

                // 外部状态变化让队列里的下一个目标失效。
                bool external = _simHost.TryHarvest(m1);
                bool afterExternal = external
                    && harvested.Count == 2
                    && harvested[1] == m1
                    && _hud.PlotActionContinuationActive;
                bool tap2 = _hud.PressPlotAction("harvest");
                bool stopped = tap2
                    && harvested.Count == 2
                    && QuickHasCrop(simC, m2)
                    && QuickMaturePlot(simC, m2)
                    && !_hud.PlotActionContinuationActive
                    && !_hud.PlotActionButtonEnabled("harvest")
                    && _world.MaturePlotCount() == matureC.Count - 2
                    && simC.World.Count<Crop>() == cropsBefore - 2
                    && GoldOf(simC) == goldBefore
                    && TotalStock(simC) - stockBefore == harvestUnits
                    && QuickUnique(harvested)
                    && QuickSubset(harvested, QuickSoilIds(simC));
                harvestRapidFailOk = afterTap1 && afterExternal && stopped;
            }
            finally
            {
                _simHost.CropHarvested -= onHarvested;
            }
        }

        // —— 3) 收获长按：一次清空同状态成熟地块，事件数/库存/选中状态一致 ——
        ISimulation simD = QuickFreshSim(now);
        _simHost.StepTicks(600);
        _simHost.StepTicks(0);
        List<int> matureD = QuickMaturePlots(simD);
        if (matureD.Count >= 2)
        {
            long goldBefore = GoldOf(simD);
            int stockBefore = TotalStock(simD);
            var harvestedD = new List<int>();
            int unitsD = 0;
            SimHost.CropHarvestedEventHandler onHarvestedD = (plot, handle, units, quality) =>
            {
                harvestedD.Add(plot);
                unitsD += units;
            };
            _simHost.CropHarvested += onHarvestedD;
            try
            {
                int originD = matureD[0];
                _world.SelectPlot(originD);
                bool began = _hud.BeginPlotActionHold("harvest");
                _hud.AdvancePlotActionHold(Hud.HoldTriggerSeconds + 0.02f);
                _hud.EndPlotActionHold("harvest");
                bool afterChain = began
                    && harvestedD.Count == matureD.Count
                    && QuickUnique(harvestedD)
                    && QuickSubset(harvestedD, QuickSoilIds(simD))
                    && QuickSameSet(harvestedD, matureD)
                    && harvestedD[0] == originD
                    && _world.MaturePlotCount() == 0
                    && !_hud.PlotActionContinuationActive
                    && !_hud.PlotActionButtonEnabled("harvest")
                    && GoldOf(simD) == goldBefore
                    && TotalStock(simD) - stockBefore == unitsD;
                int eventsAfter = harvestedD.Count;
                int stockAfter = TotalStock(simD);
                _hud.EmitPlotActionPressedForSmoke("harvest");
                bool noReplay = harvestedD.Count == eventsAfter && TotalStock(simD) == stockAfter;
                harvestLongOk = afterChain && noReplay;
            }
            finally
            {
                _simHost.CropHarvested -= onHarvestedD;
            }
        }

        harvestDetail = "harvest: rapidFail=" + harvestRapidFailOk + " long=" + harvestLongOk;

        // —— 4) 顶栏一键浇水徽标：无缺水隐藏 → 出现计数 → 点按全部补水 → 隐藏 ——
        ISimulation simE = QuickFreshSim(now);
        _hud.RefreshWaterBadge();
        bool hiddenAtStart = !_hud.WaterBadgeVisible
            && _hud.WaterBadgeCount == 0
            && _world.WaterNeededPlotCount() == 0
            && !_hud.WaterBadgeInteractable;
        _simHost.StepTicks(160);
        _hud.RefreshWaterBadge();
        List<int> dryE = QuickDryPlots(simE);
        List<int> matureE = QuickMaturePlots(simE);
        List<int> worldDry = _world.WaterNeededPlotIds();
        string expectedText = TopBarText.WaterBadge(dryE.Count);
        string expectedTip = TopBarText.WaterTooltip(dryE.Count);
        bool badgeShown = dryE.Count >= 1
            && QuickSameList(worldDry, dryE)
            && _hud.WaterBadgeVisible
            && _hud.WaterBadgeInteractable
            && _hud.WaterBadgeCount == dryE.Count
            && _hud.WaterBadgeText == expectedText
            && _hud.WaterBadgeTooltip == expectedTip;
        int stockBeforeE = TotalStock(simE);
        long goldBeforeE = GoldOf(simE);
        var matureWaterBefore = new Dictionary<int, long>();
        for (int i = 0; i < matureE.Count; i++)
        {
            if (simE.World.TryGet<Crop>(new EntityId(matureE[i]), out Crop mc))
            {
                matureWaterBefore[matureE[i]] = mc.WateredUntilTick;
            }
        }

        var wateredE = new List<int>();
        SimHost.CropWateredEventHandler onWateredE = (plot, handle) => wateredE.Add(plot);
        _simHost.CropWatered += onWateredE;
        try
        {
            _hud.PressWaterBadge();
            bool wateredAll = wateredE.Count == dryE.Count
                && QuickSameSet(wateredE, dryE)
                && QuickUnique(wateredE)
                && QuickSubset(wateredE, QuickSoilIds(simE));
            bool allWet = true;
            for (int i = 0; i < dryE.Count; i++)
            {
                allWet &= QuickPlotWet(simE, dryE[i]);
            }

            bool matureUntouched = true;
            foreach (KeyValuePair<int, long> pair in matureWaterBefore)
            {
                matureUntouched &= simE.World.TryGet<Crop>(new EntityId(pair.Key), out Crop mc)
                    && mc.WateredUntilTick == pair.Value;
            }

            int eventCountAfter = wateredE.Count;
            int stockAfterE = TotalStock(simE);
            long goldAfterE = GoldOf(simE);
            _hud.PressWaterBadge();
            bool repeatOk = wateredE.Count == eventCountAfter
                && TotalStock(simE) == stockAfterE
                && GoldOf(simE) == goldAfterE;
            waterBadgeOk = hiddenAtStart
                && badgeShown
                && wateredAll
                && allWet
                && matureUntouched
                && !_hud.WaterBadgeVisible
                && _hud.WaterBadgeCount == 0
                && !_hud.WaterBadgeInteractable
                && stockAfterE == stockBeforeE
                && goldAfterE == goldBeforeE
                && _hud.HasNotice("浇水 " + dryE.Count + " 块地")
                && repeatOk;
        }
        finally
        {
            _simHost.CropWatered -= onWateredE;
        }

        // —— 5) 连续浇水：连点逐块消费、长按一次清空，只作用于缺水未成熟地块 ——
        ISimulation simF = QuickFreshSim(now);
        _simHost.StepTicks(160);
        List<int> dryF = QuickDryPlots(simF);
        if (dryF.Count >= 3)
        {
            var wateredF = new List<int>();
            SimHost.CropWateredEventHandler onWateredF = (plot, handle) => wateredF.Add(plot);
            _simHost.CropWatered += onWateredF;
            try
            {
                _world.SelectPlot(dryF[0]);
                bool tap1 = _hud.PressPlotAction("water");
                bool afterTap1 = tap1
                    && wateredF.Count == 1
                    && wateredF[0] == dryF[0]
                    && QuickPlotWet(simF, dryF[0])
                    && _hud.PlotActionContinuationActive
                    && _hud.PlotActionContinuationAction == "water"
                    && _hud.PlotActionContinuationRemaining == dryF.Count - 1;
                bool tap2 = _hud.PressPlotAction("water");
                bool afterTap2 = tap2
                    && wateredF.Count == 2
                    && wateredF[1] == dryF[1]
                    && QuickPlotWet(simF, dryF[1])
                    && !QuickPlotWet(simF, dryF[2])
                    && QuickUnique(wateredF)
                    && _hud.PlotActionContinuationActive
                    && _hud.PlotActionContinuationRemaining == dryF.Count - 2;
                waterRapidOk = afterTap1 && afterTap2;
            }
            finally
            {
                _simHost.CropWatered -= onWateredF;
            }
        }

        ISimulation simG = QuickFreshSim(now);
        _simHost.StepTicks(160);
        List<int> dryG = QuickDryPlots(simG);
        List<int> matureG = QuickMaturePlots(simG);
        if (dryG.Count >= 2)
        {
            var matureWaterBeforeG = new Dictionary<int, long>();
            for (int i = 0; i < matureG.Count; i++)
            {
                if (simG.World.TryGet<Crop>(new EntityId(matureG[i]), out Crop mc))
                {
                    matureWaterBeforeG[matureG[i]] = mc.WateredUntilTick;
                }
            }

            var wateredG = new List<int>();
            SimHost.CropWateredEventHandler onWateredG = (plot, handle) => wateredG.Add(plot);
            _simHost.CropWatered += onWateredG;
            try
            {
                _world.SelectPlot(dryG[0]);
                bool began = _hud.BeginPlotActionHold("water");
                _hud.AdvancePlotActionHold(Hud.HoldTriggerSeconds + 0.02f);
                _hud.EndPlotActionHold("water");
                bool allWet = true;
                for (int i = 0; i < dryG.Count; i++)
                {
                    allWet &= QuickPlotWet(simG, dryG[i]);
                }

                bool matureUntouched = true;
                foreach (KeyValuePair<int, long> pair in matureWaterBeforeG)
                {
                    matureUntouched &= simG.World.TryGet<Crop>(new EntityId(pair.Key), out Crop mc)
                        && mc.WateredUntilTick == pair.Value;
                }

                waterLongOk = began
                    && wateredG.Count == dryG.Count
                    && QuickSameSet(wateredG, dryG)
                    && QuickUnique(wateredG)
                    && QuickSubset(wateredG, QuickSoilIds(simG))
                    && allWet
                    && matureUntouched
                    && !_hud.PlotActionContinuationActive;
                int eventsBefore = wateredG.Count;
                _hud.EmitPlotActionPressedForSmoke("water");
                waterLongOk &= wateredG.Count == eventsBefore;
            }
            finally
            {
                _simHost.CropWatered -= onWateredG;
            }
        }

        waterDetail = "water: badge=" + waterBadgeOk + " rapid=" + waterRapidOk
            + " long=" + waterLongOk;

        // —— 5.5) 按住进度条反馈：放在 keys 段之前，保持既有 simH 为终态 ——
        bool plotHoldOk = RunPlotHoldSmoke(out string plotHoldDetail);
        bool plotHoldFeedbackOk = RunPlotHoldFeedbackSmoke(out string plotHoldFeedbackDetail);

        // —— 6) 键盘快捷键：P/W/H/B/Esc、Echo/无选中/模态遮蔽与系统面板快捷键表 ——
        ISimulation simH = QuickFreshSim(now);
        _simHost.StepTicks(160);
        _simHost.StepTicks(0);
        string keyCrop = _hud.CurrentCropId;
        int emptyP = QuickFindPlantablePlot(simH, keyCrop);
        bool pOk = false;
        bool wOk = false;
        bool hOk = false;
        bool bOk = false;
        bool echoOk = false;
        bool modalOk = false;
        bool escOk = false;
        bool tableOk = false;
        bool noSelectionOk = false;
        if (emptyP != 0)
        {
            int cropsBeforeP = simH.World.Count<Crop>();
            long goldBeforeP = GoldOf(simH);
            _world.SelectPlot(emptyP);
            SendSmokeKey(Key.P);
            pOk = simH.World.Has<Crop>(new EntityId(emptyP))
                && simH.World.Count<Crop>() == cropsBeforeP + 1
                && GoldOf(simH) < goldBeforeP;

            List<int> dryH = QuickDryPlots(simH);
            if (dryH.Count > 0)
            {
                _world.SelectPlot(dryH[0]);
                SendSmokeKey(Key.W);
                wOk = QuickPlotWet(simH, dryH[0]);
            }

            List<int> matureH = QuickMaturePlots(simH);
            if (matureH.Count > 0)
            {
                int stockBeforeH = TotalStock(simH);
                int matureCountBeforeH = matureH.Count;
                _world.SelectPlot(matureH[0]);
                SendSmokeKey(Key.H);
                hOk = !simH.World.Has<Crop>(new EntityId(matureH[0]))
                    && TotalStock(simH) > stockBeforeH
                    && _world.MaturePlotCount() == matureCountBeforeH - 1;
            }

            // Echo 键不重复触发；无选中时按键无副作用。
            int emptyEcho = QuickFindPlantablePlot(simH, keyCrop);
            if (emptyEcho != 0)
            {
                _world.SelectPlot(emptyEcho);
                int cropsBeforeEcho = simH.World.Count<Crop>();
                long goldBeforeEcho = GoldOf(simH);
                SendSmokeKey(Key.P, echo: true);
                echoOk = simH.World.Count<Crop>() == cropsBeforeEcho
                    && GoldOf(simH) == goldBeforeEcho
                    && !simH.World.Has<Crop>(new EntityId(emptyEcho));
            }

            _world.ClearSelection();
            _hud.ClearSelection();
            int cropsBeforeNone = simH.World.Count<Crop>();
            long goldBeforeNone = GoldOf(simH);
            SendSmokeKey(Key.P);
            SendSmokeKey(Key.W);
            SendSmokeKey(Key.H);
            noSelectionOk = simH.World.Count<Crop>() == cropsBeforeNone
                && GoldOf(simH) == goldBeforeNone;
        }

        _hud.OpenActions();
        SendSmokeKey(Key.B);
        bOk = _hud.BuildPanelOpen && !_hud.BuildModeActive && _hud.TabIndicatorIndex == 4;

        _hud.OpenActions();
        _hud.OpenHelp();
        SendSmokeKey(Key.B);
        bool helpBlocksBuild = _hud.HelpOpen && !_hud.BuildPanelOpen && _hud.TabIndicatorIndex == 0;
        SendSmokeKey(Key.Escape);
        bool helpClosedByEsc = !_hud.HelpOpen;
        _hud.OpenWeatherDetail();
        SendSmokeKey(Key.Escape);
        bool weatherClosedByEsc = !_hud.WeatherDetailOpen;
        _hud.OpenActions();
        _hud.OpenSystemPanel("shortcut smoke");
        tableOk = _hud.ShortcutTableReady
            && _hud.ShortcutTableText == Hud.ShortcutTableExpected
            && _hud.ShortcutTableText.Contains("H 收获", StringComparison.Ordinal)
            && _hud.ShortcutTableText.Contains("W 浇水", StringComparison.Ordinal)
            && _hud.ShortcutTableText.Contains("P 播种", StringComparison.Ordinal)
            && _hud.ShortcutTableText.Contains("B 建造", StringComparison.Ordinal)
            && _hud.ShortcutTableText.Contains("Esc 关闭浮层", StringComparison.Ordinal);
        bool systemBefore = _hud.SystemPanelOpen;
        int cropsBeforeModal = simH.World.Count<Crop>();
        long goldBeforeModal = GoldOf(simH);
        SendSmokeKey(Key.P);
        SendSmokeKey(Key.W);
        SendSmokeKey(Key.H);
        SendSmokeKey(Key.B);
        bool modalSunk = systemBefore
            && _hud.SystemPanelOpen
            && simH.World.Count<Crop>() == cropsBeforeModal
            && GoldOf(simH) == goldBeforeModal
            && _hud.TabIndicatorIndex == 0;
        SendSmokeKey(Key.Escape);
        bool systemClosedByEsc = !_hud.SystemPanelOpen;
        modalOk = helpBlocksBuild && modalSunk;
        escOk = helpClosedByEsc && weatherClosedByEsc && systemClosedByEsc;
        shortcutOk = pOk && wOk && hOk && bOk && echoOk && modalOk && escOk && tableOk
            && noSelectionOk;
        shortcutDetail = "keys: p=" + pOk + " w=" + wOk + " h=" + hOk + " b=" + bOk
            + " echo=" + echoOk + " noSel=" + noSelectionOk
            + " modal=" + modalOk + " esc=" + escOk + " table=" + tableOk;

        bool ok = plantRapidOk && plantTimeoutOk && plantLongOk
            && harvestRapidFailOk && harvestLongOk
            && waterBadgeOk && waterRapidOk && waterLongOk
            && shortcutOk && plotHoldOk && plotHoldFeedbackOk;
        sb.Append("quickActions: ").Append(plantDetail).Append('\n');
        sb.Append("quickChain: ").Append(harvestDetail).Append('\n');
        sb.Append("quickWater: ").Append(waterDetail).Append('\n');
        sb.Append("quickKeys: ").Append(shortcutDetail)
            .Append(" allOk=").Append(ok).Append('\n');
        sb.Append(plotHoldDetail);
        sb.Append(plotHoldFeedbackDetail);
        detail = sb.ToString();
        return ok;
    }

    private ISimulation QuickFreshSim(long now)
    {
        ISimulation sim = _factory!.CreateNew(_content!, new NewGameOptions(now));
        ApplyLoadedSimulation(sim);
        // 先结算新档首帧事件（如剧情上架弹窗），再统一收起所有浮层。
        _simHost.StepTicks(0);
        CloseAllHudLayersForSmoke();
        _hud.ClearNotices();
        _hud.OpenActions();
        return _simHost.Simulation;
    }

    private static bool QuickSetGold(ISimulation sim, long target)
    {
        long delta = target - GoldOf(sim);
        if (delta == 0)
        {
            return true;
        }

        return sim.Execute(new GrantGold(delta)).IsSuccess;
    }

    private static List<int> QuickSoilIds(ISimulation sim)
    {
        var ids = new List<int>();
        foreach (EntityId entity in sim.World.EntitiesWith<Soil>())
        {
            ids.Add(entity.Value);
        }

        ids.Sort();
        return ids;
    }

    private static List<int> QuickEmptySameStatePlots(ISimulation sim)
    {
        var ids = new List<int>();
        foreach (EntityId entity in sim.World.EntitiesWith<Soil>())
        {
            if (!sim.World.Get<Soil>(entity).Fallowed && !sim.World.Has<Crop>(entity))
            {
                ids.Add(entity.Value);
            }
        }

        ids.Sort();
        return ids;
    }

    private static List<int> QuickMaturePlots(ISimulation sim)
    {
        var ids = new List<int>();
        foreach (EntityId entity in sim.World.EntitiesWith<Soil>())
        {
            if (sim.World.TryGet(entity, out Crop crop) && crop.Mature)
            {
                ids.Add(entity.Value);
            }
        }

        ids.Sort();
        return ids;
    }

    private static List<int> QuickDryPlots(ISimulation sim)
    {
        var ids = new List<int>();
        foreach (EntityId entity in sim.World.EntitiesWith<Soil>())
        {
            if (sim.World.TryGet(entity, out Crop crop)
                && !crop.Mature
                && crop.WateredUntilTick <= sim.Tick)
            {
                ids.Add(entity.Value);
            }
        }

        ids.Sort();
        return ids;
    }

    private static int QuickFindPlantablePlot(ISimulation sim, string cropId)
    {
        foreach (int plot in QuickEmptySameStatePlots(sim))
        {
            if (sim.Validate(new PlantCrop(new EntityId(plot), cropId)).IsSuccess)
            {
                return plot;
            }
        }

        return 0;
    }

    private static bool QuickHasCrop(ISimulation sim, int plotId) =>
        sim.World.Has<Crop>(new EntityId(plotId));

    private static bool QuickMaturePlot(ISimulation sim, int plotId) =>
        sim.World.TryGet(new EntityId(plotId), out Crop crop) && crop.Mature;

    private static bool QuickPlotWet(ISimulation sim, int plotId) =>
        sim.World.TryGet(new EntityId(plotId), out Crop crop) && crop.WateredUntilTick > sim.Tick;

    private static bool QuickUnique(List<int> ids)
    {
        var seen = new HashSet<int>();
        for (int i = 0; i < ids.Count; i++)
        {
            if (!seen.Add(ids[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool QuickSubset(List<int> ids, List<int> allowed)
    {
        var set = new HashSet<int>(allowed);
        for (int i = 0; i < ids.Count; i++)
        {
            if (!set.Contains(ids[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool QuickSameSet(List<int> a, List<int> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        return QuickSubset(a, b) && QuickSubset(b, a);
    }

    private static bool QuickSameList(List<int> a, List<int> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        for (int i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i])
            {
                return false;
            }
        }

        return true;
    }

    private void SendSmokeKey(Key key, bool echo = false)
    {
        _hud._UnhandledInput(new InputEventKey
        {
            Keycode = key,
            Pressed = true,
            Echo = echo,
        });
    }
}
