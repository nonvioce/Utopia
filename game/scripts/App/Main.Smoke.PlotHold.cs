using System;
using System.Collections.Generic;
using System.Globalization;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Sim;
using Funfun.Game.UI;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 76 批 smoke：底栏长按 0.45s 的按住进度条反馈。
    /// 全部走真实 BeginPlotActionHold / AdvancePlotActionHold / EndPlotActionHold 链路，
    /// 断言进度值、阈值前不动作、越过阈值触发既有连续队列、松手/轻点/预览清理不残留。
    /// </summary>
    private bool RunPlotHoldSmoke(out string detail)
    {
        if (_factory is null || _content is null)
        {
            detail = "plotHoldProgress: factoryUnavailable ok=False\n";
            return false;
        }

        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        int nodeCount = _hud.PlotActionHoldProgressCount;
        bool nodesOk = nodeCount == 3;
        bool hiddenOk = !HoldVisible("plant") && !HoldVisible("water") && !HoldVisible("harvest")
            && HoldValueNear("plant", 0.0)
            && HoldValueNear("water", 0.0)
            && HoldValueNear("harvest", 0.0);
        bool startOk = false;
        bool midOk = false;
        bool fullOk = false;
        bool firedOk = false;
        bool releasedOk = false;
        bool clearedOk = false;
        bool previewOk = false;
        bool othersVisible = false;
        double midValue = 0.0;

        // —— 1) 长按播种：进度 0→0.5→1，阈值后走既有队列，松手收起 ——
        ISimulation sim = QuickFreshSim(now);
        string cropId = _hud.CurrentCropId;
        if (!string.IsNullOrEmpty(cropId)
            && sim.Content.Crops.TryGet(cropId, out CropDef? seedDef, out _)
            && seedDef is not null
            && seedDef.SeedCost > 0)
        {
            long seedCost = seedDef.SeedCost;
            List<int> empties = QuickEmptySameStatePlots(sim);
            if (empties.Count >= 4)
            {
                QuickSetGold(sim, seedCost * 3);
                _simHost.StepTicks(0);
                int origin = empties[0];
                _world.SelectPlot(origin);
                var planted = new List<int>();
                int chainSignals = 0;
                SimHost.CropPlantedEventHandler onPlanted = (plot, handle) => planted.Add(plot);
                Hud.PlotActionChainRequestedEventHandler onChain = action =>
                {
                    if (action == "plant")
                    {
                        chainSignals++;
                    }
                };
                _simHost.CropPlanted += onPlanted;
                _hud.PlotActionChainRequested += onChain;
                try
                {
                    bool began = _hud.BeginPlotActionHold("plant");
                    bool othersHiddenStart = !HoldVisible("water") && !HoldVisible("harvest");
                    othersVisible |= !othersHiddenStart;
                    startOk = began
                        && HoldVisible("plant")
                        && HoldValueNear("plant", 0.0)
                        && othersHiddenStart;

                    _hud.AdvancePlotActionHold(Hud.HoldTriggerSeconds * 0.5f);
                    midValue = _hud.PlotActionHoldProgressValue("plant");
                    bool othersHiddenMid = !HoldVisible("water") && !HoldVisible("harvest");
                    othersVisible |= !othersHiddenMid;
                    midOk = Math.Abs(midValue - 0.5) <= 0.02
                        && midValue < 1.0
                        && planted.Count == 0
                        && chainSignals == 0
                        && GoldOf(sim) == seedCost * 3
                        && !QuickHasCrop(sim, origin)
                        && othersHiddenMid;

                    _hud.AdvancePlotActionHold(Hud.HoldTriggerSeconds * 0.6f);
                    bool fullValueOk = HoldValueNear("plant", 1.0);
                    bool chainOk = planted.Count == 3
                        && planted[0] == origin
                        && planted[1] == empties[1]
                        && planted[2] == empties[2]
                        && !QuickHasCrop(sim, empties[3])
                        && GoldOf(sim) == 0
                        && !_hud.PlotActionContinuationActive
                        && !_hud.PlotActionButtonEnabled("plant");
                    firedOk = chainSignals == 1 && chainOk;
                    fullOk = fullValueOk && firedOk;

                    _hud.EndPlotActionHold("plant");
                    releasedOk = !HoldVisible("plant")
                        && HoldValueNear("plant", 0.0)
                        && !HoldVisible("water")
                        && !HoldVisible("harvest")
                        && HoldValueNear("water", 0.0)
                        && HoldValueNear("harvest", 0.0);
                }
                finally
                {
                    _simHost.CropPlanted -= onPlanted;
                    _hud.PlotActionChainRequested -= onChain;
                }
            }
        }

        // —— 2) 轻点不残留 + 预览只做表现不触发命令 ——
        ISimulation simTap = QuickFreshSim(now);
        _simHost.StepTicks(160);
        List<int> dry = QuickDryPlots(simTap);
        if (dry.Count >= 1)
        {
            _world.SelectPlot(dry[0]);
            bool tapped = _hud.PressPlotAction("water");
            bool tapCleared = tapped
                && QuickPlotWet(simTap, dry[0])
                && !HoldVisible("plant")
                && !HoldVisible("water")
                && !HoldVisible("harvest")
                && HoldValueNear("plant", 0.0)
                && HoldValueNear("water", 0.0)
                && HoldValueNear("harvest", 0.0);
            clearedOk = tapCleared;

            List<int> dryBeforePreview = QuickDryPlots(simTap);
            long goldBeforePreview = GoldOf(simTap);
            _hud.ShowPlotActionHoldPreview("water", 0.6f);
            bool previewShown = HoldVisible("water")
                && Math.Abs(_hud.PlotActionHoldProgressValue("water") - 0.6) <= 0.001
                && !HoldVisible("plant")
                && !HoldVisible("harvest");
            bool previewNoSideEffect = GoldOf(simTap) == goldBeforePreview
                && QuickSameList(QuickDryPlots(simTap), dryBeforePreview);
            _hud.ClearPlotActionHoldPreview();
            bool previewCleared = !HoldVisible("plant")
                && !HoldVisible("water")
                && !HoldVisible("harvest")
                && HoldValueNear("plant", 0.0)
                && HoldValueNear("water", 0.0)
                && HoldValueNear("harvest", 0.0);
            previewOk = previewShown && previewNoSideEffect && previewCleared;
        }

        bool ok = nodesOk && hiddenOk && startOk && midOk && fullOk && firedOk
            && releasedOk && clearedOk && !othersVisible && previewOk;
        detail = "plotHoldProgress: nodes=" + nodeCount
            + " hidden=" + hiddenOk
            + " start=" + startOk
            + " mid=" + midOk
            + " midValue=" + midValue.ToString("0.###", CultureInfo.InvariantCulture)
            + " full=" + fullOk
            + " fired=" + firedOk
            + " released=" + releasedOk
            + " cleared=" + clearedOk
            + " others=" + othersVisible
            + " ok=" + ok + "\n";
        return ok;
    }

    private bool HoldVisible(string action) => _hud.PlotActionHoldProgressVisible(action);

    private bool HoldValueNear(string action, double expected) =>
        Math.Abs(_hud.PlotActionHoldProgressValue(action) - expected) <= 0.0001;
}
