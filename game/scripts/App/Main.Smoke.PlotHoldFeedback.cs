using System;
using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Game.UI;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 81 批 smoke：底栏长按的蓄力节拍音、满格触发确认音与轻触觉、屏幕震动开关门控。
    /// 全部走真实 BeginPlotActionHold / AdvancePlotActionHold / EndPlotActionHold / PressPlotAction
    /// 与已接线的 OnPlotActionChainRequested；每段重新绑定 fresh sim 并选好地块。
    /// </summary>
    private bool RunPlotHoldFeedbackSmoke(out string detail)
    {
        if (_factory is null || _content is null)
        {
            detail = "plotHoldFeedback: factoryUnavailable ok=False\n";
            return false;
        }

        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        bool readyOk = _audioService.HoldTickReady
            && _audioService.HoldTickOnSfxBus
            && _audioService.HoldDoneReady
            && _audioService.HoldDoneOnSfxBus;
        bool tickedOk = false;
        bool chunkedOk = false;
        bool triggerOk = false;
        bool hapticOk = false;
        bool trailingSilentOk = false;
        bool releasedSilentOk = false;
        bool singleTapSilentOk = false;
        bool shakeOffNoHapticOk = false;
        bool previousShake = _audioService.ScreenShakeEnabled;

        try
        {
            // —— 1) 长按播种：0.5→step 2 只响一声；0.8→step 3 再响一声；满格只响确认音 + 轻触觉 ——
            ISimulation sim = QuickFreshSim(now);
            string cropId = _hud.CurrentCropId;
            if (!string.IsNullOrEmpty(cropId)
                && sim.Content.Crops.TryGet(cropId, out CropDef? seedDef, out _)
                && seedDef is not null
                && seedDef.SeedCost > 0)
            {
                List<int> empties = QuickEmptySameStatePlots(sim);
                if (empties.Count >= 1)
                {
                    QuickSetGold(sim, seedDef.SeedCost * 3);
                    _simHost.StepTicks(0);
                    _world.SelectPlot(empties[0]);
                    _hud.SetScreenShakePreference(true);
                    int beforeTick = _audioService.HoldTickPlayCount;
                    int beforeDone = _audioService.HoldDonePlayCount;
                    int beforeHaptic = HapticRequestCount;
                    bool began = _hud.BeginPlotActionHold("plant");
                    tickedOk = began
                        && _audioService.HoldTickPlayCount == beforeTick
                        && _audioService.HoldDonePlayCount == beforeDone
                        && HapticRequestCount == beforeHaptic;

                    _hud.AdvancePlotActionHold(Hud.HoldTriggerSeconds * 0.5f);
                    bool halfOk = _audioService.HoldTickPlayCount == beforeTick + 1
                        && _audioService.HoldDonePlayCount == beforeDone
                        && HapticRequestCount == beforeHaptic;

                    _hud.AdvancePlotActionHold(Hud.HoldTriggerSeconds * 0.1f);
                    bool stillHalfOk = _audioService.HoldTickPlayCount == beforeTick + 1
                        && _audioService.HoldDonePlayCount == beforeDone;

                    _hud.AdvancePlotActionHold(Hud.HoldTriggerSeconds * 0.2f);
                    bool threeQuarterOk = _audioService.HoldTickPlayCount == beforeTick + 2;

                    _hud.AdvancePlotActionHold(Hud.HoldTriggerSeconds * 0.15f);
                    bool stillThreeQuarterOk = _audioService.HoldTickPlayCount == beforeTick + 2
                        && _audioService.HoldDonePlayCount == beforeDone
                        && HapticRequestCount == beforeHaptic;
                    chunkedOk = halfOk && stillHalfOk && threeQuarterOk && stillThreeQuarterOk
                        && _hud.PlotActionHoldTickStep == 3
                        && 2 < Hud.PlotActionHoldTickSteps;

                    _hud.AdvancePlotActionHold(Hud.HoldTriggerSeconds * 0.1f);
                    hapticOk = HapticRequestCount == beforeHaptic + 1;
                    triggerOk = _audioService.HoldDonePlayCount == beforeDone + 1
                        && _audioService.HoldTickPlayCount == beforeTick + 2
                        && hapticOk
                        && Math.Abs(_hud.PlotActionHoldProgressValue("plant") - 1.0) <= 0.0001;

                    _hud.AdvancePlotActionHold(Hud.HoldTriggerSeconds);
                    _hud.AdvancePlotActionHold(Hud.HoldTriggerSeconds);
                    trailingSilentOk = _audioService.HoldTickPlayCount == beforeTick + 2
                        && _audioService.HoldDonePlayCount == beforeDone + 1
                        && HapticRequestCount == beforeHaptic + 1;
                    _hud.EndPlotActionHold("plant");
                }
            }

            // —— 2) 松手静音：未满 25% 推进（0.09s < 0.1125s）不发声 ——
            ISimulation simRel = QuickFreshSim(now);
            _simHost.StepTicks(160);
            List<int> dryRel = QuickDryPlots(simRel);
            if (dryRel.Count >= 1)
            {
                _world.SelectPlot(dryRel[0]);
                string relAction = HoldAvailableAction();
                if (relAction.Length > 0)
                {
                    int tickBeforeRel = _audioService.HoldTickPlayCount;
                    int doneBeforeRel = _audioService.HoldDonePlayCount;
                    int hapticBeforeRel = HapticRequestCount;
                    bool beganRel = _hud.BeginPlotActionHold(relAction);
                    _hud.AdvancePlotActionHold(Hud.HoldTriggerSeconds * 0.2f);
                    bool midSilent = _audioService.HoldTickPlayCount == tickBeforeRel
                        && _audioService.HoldDonePlayCount == doneBeforeRel
                        && HapticRequestCount == hapticBeforeRel;
                    _hud.EndPlotActionHold(relAction);
                    releasedSilentOk = beganRel && midSilent
                        && _audioService.HoldTickPlayCount == tickBeforeRel
                        && _audioService.HoldDonePlayCount == doneBeforeRel
                        && HapticRequestCount == hapticBeforeRel;
                }
            }

            // —— 3) 单击静音：轻点只走既有按钮点击音，不经长按反馈 ——
            ISimulation simTap = QuickFreshSim(now);
            _simHost.StepTicks(160);
            List<int> dryTap = QuickDryPlots(simTap);
            if (dryTap.Count >= 1)
            {
                _world.SelectPlot(dryTap[0]);
                string tapAction = HoldAvailableAction();
                if (tapAction.Length > 0)
                {
                    int tickBeforeTap = _audioService.HoldTickPlayCount;
                    int doneBeforeTap = _audioService.HoldDonePlayCount;
                    int hapticBeforeTap = HapticRequestCount;
                    bool tapped = _hud.PressPlotAction(tapAction);
                    singleTapSilentOk = tapped
                        && _audioService.HoldTickPlayCount == tickBeforeTap
                        && _audioService.HoldDonePlayCount == doneBeforeTap
                        && HapticRequestCount == hapticBeforeTap;
                }
            }

            // —— 4) 屏幕震动关：确认音照响，不请求触觉 ——
            _hud.SetScreenShakePreference(false);
            ISimulation simOff = QuickFreshSim(now);
            _simHost.StepTicks(160);
            List<int> dryOff = QuickDryPlots(simOff);
            if (dryOff.Count >= 1)
            {
                _world.SelectPlot(dryOff[0]);
                string offAction = HoldAvailableAction();
                if (offAction.Length > 0)
                {
                    int offTick = _audioService.HoldTickPlayCount;
                    int offDone = _audioService.HoldDonePlayCount;
                    int offHaptic = HapticRequestCount;
                    bool beganOff = _hud.BeginPlotActionHold(offAction);
                    _hud.AdvancePlotActionHold(Hud.HoldTriggerSeconds * 1.1f);
                    _hud.EndPlotActionHold(offAction);
                    shakeOffNoHapticOk = beganOff
                        && _audioService.HoldDonePlayCount == offDone + 1
                        && _audioService.HoldTickPlayCount == offTick
                        && HapticRequestCount == offHaptic;
                }
            }
        }
        finally
        {
            _hud.EndPlotActionHold("plant");
            _hud.EndPlotActionHold("water");
            _hud.EndPlotActionHold("harvest");
            _hud.ClearPlotActionHoldPreview();
            _hud.SetScreenShakePreference(previousShake);
        }

        bool ok = readyOk && tickedOk && chunkedOk && triggerOk && hapticOk
            && trailingSilentOk && releasedSilentOk && singleTapSilentOk && shakeOffNoHapticOk;
        detail = "plotHoldFeedback: ready=" + readyOk
            + " ticked=" + tickedOk
            + " chunked=" + chunkedOk
            + " trigger=" + triggerOk
            + " haptic=" + hapticOk
            + " trailingSilent=" + trailingSilentOk
            + " releasedSilent=" + releasedSilentOk
            + " singleTapSilent=" + singleTapSilentOk
            + " shakeOffNoHaptic=" + shakeOffNoHapticOk
            + " ok=" + ok + "\n";
        return ok;
    }

    /// <summary>smoke 用：底栏当前可用的首个主行动按钮（water → plant → harvest）。</summary>
    private string HoldAvailableAction()
    {
        string[] actions = { "water", "plant", "harvest" };
        for (int i = 0; i < actions.Length; i++)
        {
            if (_hud.PlotActionButtonEnabled(actions[i]))
            {
                return actions[i];
            }
        }

        return string.Empty;
    }
}
