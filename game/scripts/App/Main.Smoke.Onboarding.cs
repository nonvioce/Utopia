using System;
using System.IO;
using Funfun.Game.UI;
using Funfun.Sim;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 58 批 smoke：新手引导三步文案与高亮切换、settings.json 读写往返、
    /// 跳过/完成落盘、老档不弹判定、不阻塞输入（不碰模拟状态）、「?」入口复用帮助浮层。
    /// </summary>
    private bool RunOnboardingSmoke(out string report)
    {
        ISimulation sim = _simHost.Simulation;
        bool previousMotion = UiMotion.ReducedMotion;
        UiMotion.ReducedMotion = true;

        string settingsPath = _audioService.SettingsFilePath;
        string? settingsBackup = File.Exists(settingsPath)
            ? File.ReadAllText(settingsPath)
            : null;
        bool pausedBefore = sim.IsPaused;
        int speedBefore = sim.Speed;
        long tickBefore = sim.Tick;
        long goldBefore = GoldOf(sim);
        int selectionBefore = _world.SelectedPlot;
        int tabBefore = _hud.TabIndicatorIndex;
        bool helpOpenBefore = _hud.HelpOpen;

        bool settingsFileOk = false;
        bool reloadOk = false;
        bool openOk = false;
        bool textsOk = false;
        bool step0Ok = false;
        bool step1Ok = false;
        bool step2Ok = false;
        bool passthroughOk = false;
        bool interactiveOk = false;
        bool simUnchanged = false;
        bool skipOk = false;
        bool completeOk = false;
        bool oldSaveOk = false;
        bool hasAnySaveOk = false;
        bool helpEntryOk = false;
        bool helpHiddenDuringGuide = false;
        int closedCount = 0;
        bool lastSkipped = true;

        Hud.OnboardingClosedEventHandler onClosed = skipped =>
        {
            closedCount++;
            lastSkipped = skipped;
        };

        _hud.OnboardingClosed += onClosed;
        try
        {
            _hud.CancelOnboarding();
            _hud.CloseHelp();
            _hud.CloseSystemPanel();
            _hud.CloseMods();
            _hud.OpenActions();
            _hud.ClearSelection();
            _world.ClearSelection();

            // 1) settings.json 读写往返：false → 落盘读回 false → true → reload 后仍 true。
            _audioService.SetOnboardingDone(false);
            _audioService.FlushSave();
            bool fileFalseOk = _audioService.TryReadSavedOnboardingDone(out bool savedFalse)
                && !savedFalse;
            _audioService.SetOnboardingDone(true);
            _audioService.FlushSave();
            bool fileTrueOk = _audioService.TryReadSavedOnboardingDone(out bool savedTrue)
                && savedTrue;
            _audioService.ReloadSettings();
            reloadOk = _audioService.OnboardingDone;
            settingsFileOk = fileFalseOk && fileTrueOk && reloadOk;

            // 2) 引导打开与三步切换；帮助入口在引导期间隐藏。
            _audioService.SetOnboardingDone(false);
            _audioService.FlushSave();
            closedCount = 0;
            lastSkipped = true;

            int plotValue = FindBackKeyPlotValue(sim);
            _hud.OpenOnboarding();
            Control overlay = _hud.GetNode<Control>("OnboardingOverlay");
            Control highlight = _hud.GetNode<Control>("OnboardingOverlay/OnboardingHighlight");
            openOk = _hud.OnboardingOpen
                && overlay.Visible
                && highlight.Visible
                && _hud.OnboardingHighlightRect.Size.X > 0f
                && _hud.OnboardingHighlightRect.Size.Y > 0f
                && !_hud.OnboardingHighlightSecondaryVisible;
            helpHiddenDuringGuide = !_hud.OnboardingHelpEntryVisible;
            passthroughOk = _hud.OnboardingInputPassthrough;

            textsOk = _hud.OnboardingNextText == OnboardingText.NextButtonText
                && _hud.OnboardingSkipText == OnboardingText.SkipButtonText;
            step0Ok = _hud.OnboardingStep == 0
                && _hud.OnboardingStepText == OnboardingText.StepLabel(0)
                && _hud.OnboardingTitleText == OnboardingText.Steps[0].Title
                && _hud.OnboardingDescriptionText == OnboardingText.Steps[0].Description;

            _hud.PressOnboardingNext();
            step1Ok = _hud.OnboardingOpen
                && _hud.OnboardingStep == 1
                && _hud.OnboardingStepText == OnboardingText.StepLabel(1)
                && _hud.OnboardingTitleText == OnboardingText.Steps[1].Title
                && _hud.OnboardingDescriptionText == OnboardingText.Steps[1].Description
                && !_hud.OnboardingHighlightSecondaryVisible;

            _hud.PressOnboardingNext();
            step2Ok = _hud.OnboardingOpen
                && _hud.OnboardingStep == 2
                && _hud.OnboardingStepText == OnboardingText.StepLabel(2)
                && _hud.OnboardingTitleText == OnboardingText.Steps[2].Title
                && _hud.OnboardingDescriptionText == OnboardingText.Steps[2].Description
                && _hud.OnboardingHighlightSecondaryVisible
                && _hud.OnboardingHighlightSecondaryRect.Size.X > 0f;

            // 3) 不阻塞输入：引导打开时仍可选中地块、切底栏；模拟状态不变。
            if (plotValue != 0)
            {
                _world.SelectPlot(plotValue);
            }

            _hud.OpenSeeds();
            bool seedWhileGuide = _hud.SeedPanelOpen && _hud.TabIndicatorIndex == 2;
            bool selectionWhileGuide = plotValue == 0 || _world.SelectedPlot == plotValue;
            _hud.OpenActions();
            interactiveOk = seedWhileGuide && selectionWhileGuide && _hud.OnboardingOpen;
            simUnchanged = sim.Tick == tickBefore
                && sim.Speed == speedBefore
                && sim.IsPaused == pausedBefore
                && GoldOf(sim) == goldBefore;

            // 4) 跳过：信号 skipped=true，HUD 关闭，settings 落盘 true，帮助入口恢复。
            _hud.PressOnboardingSkip();
            skipOk = closedCount == 1
                && lastSkipped
                && !_hud.OnboardingOpen
                && !overlay.Visible
                && _hud.OnboardingHelpEntryVisible
                && _audioService.OnboardingDone
                && _audioService.TryReadSavedOnboardingDone(out bool skippedSaved)
                && skippedSaved;

            // 5) 完成：重置后连续下一步到第 3 步收尾，skipped=false 并落盘 true。
            _audioService.SetOnboardingDone(false);
            _audioService.FlushSave();
            closedCount = 0;
            lastSkipped = true;
            _hud.OpenOnboarding();
            _hud.PressOnboardingNext();
            _hud.PressOnboardingNext();
            _hud.PressOnboardingNext();
            completeOk = closedCount == 1
                && !lastSkipped
                && !_hud.OnboardingOpen
                && !overlay.Visible
                && _audioService.OnboardingDone
                && _audioService.TryReadSavedOnboardingDone(out bool doneSaved)
                && doneSaved;

            // 6) 老档判定：纯函数四组合 + HasAnySave 与槽位文件存在性一致。
            oldSaveOk = OnboardingText.ShouldShow(false, false)
                && !OnboardingText.ShouldShow(true, false)
                && !OnboardingText.ShouldShow(false, true)
                && !OnboardingText.ShouldShow(true, true);
            bool anyFile = false;
            for (int i = 0; i < SaveService.AllSlots.Count; i++)
            {
                anyFile |= File.Exists(_saveService.SlotPath(SaveService.AllSlots[i]));
            }

            hasAnySaveOk = _saveService.HasAnySave() == anyFile;

            // 7) 「?」入口：无引导时可见，走既有 HelpRequested → OpenHelp 复用帮助浮层。
            _hud.CancelOnboarding();
            _hud.CloseHelp();
            _hud.CloseSystemPanel();
            bool entryVisible = _hud.OnboardingHelpEntryVisible;
            _hud.PressHelpEntry();
            bool opened = _hud.HelpOpen
                && _hud.HelpOverlayVisible
                && _hud.GetNode<Control>("HelpOverlay").Visible;
            _hud.PressHelpClose();
            bool closed = !_hud.HelpOpen && !_hud.HelpOverlayVisible;
            helpEntryOk = entryVisible && opened && closed && !_hud.OnboardingOpen;
        }
        finally
        {
            _hud.OnboardingClosed -= onClosed;
            _hud.CancelOnboarding();
            _hud.CloseHelp();
            _hud.CloseSystemPanel();
            _hud.CloseMods();
            _hud.OpenActions();
            _hud.ClearSelection();
            _world.ClearSelection();
            if (selectionBefore != 0)
            {
                _world.SelectPlot(selectionBefore);
            }

            if (_hud.TabIndicatorIndex != tabBefore)
            {
                switch (tabBefore)
                {
                    case 0:
                        _hud.OpenActions();
                        break;
                    case 1:
                        _hud.OpenWarehouse();
                        break;
                    case 2:
                        _hud.OpenSeeds();
                        break;
                    case 3:
                        _hud.OpenItems();
                        break;
                    case 4:
                        _hud.OpenBuilds();
                        break;
                }
            }

            if (settingsBackup is not null)
            {
                File.WriteAllText(settingsPath, settingsBackup);
            }
            else if (File.Exists(settingsPath))
            {
                File.Delete(settingsPath);
            }

            _audioService.ReloadSettings();
            _hud.BindMotion(_audioService.ReducedMotion);
            UiMotion.ReducedMotion = previousMotion;
            if (helpOpenBefore)
            {
                _hud.OpenHelp();
            }
        }

        bool ok = settingsFileOk
            && reloadOk
            && openOk
            && textsOk
            && step0Ok
            && step1Ok
            && step2Ok
            && passthroughOk
            && interactiveOk
            && simUnchanged
            && skipOk
            && completeOk
            && oldSaveOk
            && hasAnySaveOk
            && helpHiddenDuringGuide
            && helpEntryOk;
        report = "onboarding[smoke] steps=" + OnboardingText.StepCount
            + " file=" + settingsFileOk
            + " reload=" + reloadOk
            + " skip=" + skipOk
            + " complete=" + completeOk
            + " old_save=" + oldSaveOk
            + " passthrough=" + passthroughOk
            + " help=" + helpEntryOk
            + " ok=" + ok + "\n"
            + "onboardingDetail: open=" + openOk
            + " texts=" + textsOk
            + " step0=" + step0Ok
            + " step1=" + step1Ok
            + " step2=" + step2Ok
            + " interactive=" + interactiveOk
            + " sim=" + simUnchanged
            + " hasAnySave=" + hasAnySaveOk
            + " helpHidden=" + helpHiddenDuringGuide
            + " closedCount=" + closedCount
            + "\n";
        return ok;
    }
}
