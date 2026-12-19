using System;
using System.Collections.Generic;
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
        bool spotlightColorOk = false;
        bool spotlightMotionOk = false;
        bool spotlightOpenOk = false;
        bool spotlightStep0Ok = false;
        bool spotlightStep1Ok = false;
        bool spotlightStep2Ok = false;
        bool spotlightSkipOk = false;
        bool spotlightCompleteOk = false;
        bool spotlightCancelOk = false;
        bool morphOk = false;
        string morphDetail = string.Empty;
        bool stepProgressOk = false;
        string stepProgressDetail = string.Empty;
        bool finishOk = false; string finishDetail = string.Empty;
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

            // 0) 第 74 项：切步挖空形变（85% 进入 / 切步插值 / 次挖空扩散收拢 / 减少动效 / 关闭收口）。
            morphOk = RunOnboardingMorphSmoke(out morphDetail);

            // 0b) 第 75 项：分步进度持久化（settings v6 onboardingStep）与步骤进度点。
            stepProgressOk = RunOnboardingStepProgressSmoke(out stepProgressDetail);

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

            // 2a) 减少动效关：遮罩从 0 淡入、高亮脉冲启动；Settle 立即落终态（截图/自检口径）。
            UiMotion.ReducedMotion = false;
            _hud.CancelOnboarding();
            _hud.OpenOnboarding();
            bool motionFadeStart = _hud.OnboardingOpen
                && _hud.OnboardingSpotlightVisible
                && _hud.OnboardingSpotlightAlpha <= 0.001f
                && _hud.OnboardingSpotlightFading
                && !_hud.OnboardingHighlightPulseResting;
            _hud.SettleOnboardingMotion();
            bool motionSettled = _hud.OnboardingSpotlightVisible
                && Mathf.Abs(_hud.OnboardingSpotlightAlpha - 0.45f) <= 0.001f
                && !_hud.OnboardingSpotlightFading
                && _hud.OnboardingHighlightPulseResting;
            _hud.CancelOnboarding();
            bool motionCancel = !_hud.OnboardingSpotlightVisible
                && _hud.OnboardingSpotlightAlpha == 0f
                && _hud.OnboardingHighlightPulseResting;
            spotlightMotionOk = motionFadeStart && motionSettled && motionCancel;
            UiMotion.ReducedMotion = true;

            // 2) 引导打开与三步切换；帮助入口在引导期间隐藏。
            _audioService.SetOnboardingDone(false);
            _audioService.FlushSave();
            closedCount = 0;
            lastSkipped = true;

            int plotValue = FindBackKeyPlotValue(sim);
            _hud.OpenOnboarding();
            Control overlay = _hud.GetNode<Control>("OnboardingOverlay");
            Control spotlight = _hud.GetNode<Control>("OnboardingOverlay/OnboardingSpotlight");
            Control highlight = _hud.GetNode<Control>("OnboardingOverlay/OnboardingHighlight");

            bool SpotlightAtStep(Rect2 highlightRect, bool hasSecondary, Rect2 secondaryHighlight)
            {
                Rect2 spotRect = spotlight.GetGlobalRect();
                bool visible = spotlight.IsVisibleInTree()
                    && _hud.OnboardingSpotlightVisible
                    && spotlight.MouseFilter == Control.MouseFilterEnum.Ignore
                    && _hud.OnboardingInputPassthrough;
                bool terminal = Mathf.Abs(_hud.OnboardingSpotlightAlpha - 0.45f) <= 0.001f
                    && !_hud.OnboardingSpotlightFading
                    && _hud.OnboardingHighlightPulseResting;
                Rect2 primaryExpected = OnboardingSpotlight.CutoutFor(highlightRect, spotRect);
                Rect2 primaryCutout = _hud.OnboardingSpotlightCutoutRect;
                bool primaryOk = primaryExpected.HasArea()
                    && primaryCutout.IsEqualApprox(primaryExpected)
                    && primaryCutout.Encloses(highlightRect);
                Rect2 secondaryCutout = _hud.OnboardingSpotlightCutoutSecondaryRect;
                bool secondaryOk;
                if (hasSecondary)
                {
                    Rect2 secondaryExpected =
                        OnboardingSpotlight.CutoutFor(secondaryHighlight, spotRect);
                    secondaryOk = secondaryExpected.HasArea()
                        && secondaryCutout.IsEqualApprox(secondaryExpected)
                        && secondaryCutout.Encloses(secondaryHighlight);
                }
                else
                {
                    secondaryOk = !secondaryCutout.HasArea();
                }

                return visible && terminal && primaryOk && secondaryOk;
            }

            bool colorMatch = Mathf.Abs(_hud.OnboardingSpotlightColor.R - 0.094f) <= 0.001f
                && Mathf.Abs(_hud.OnboardingSpotlightColor.G - 0.078f) <= 0.001f
                && Mathf.Abs(_hud.OnboardingSpotlightColor.B - 0.145f) <= 0.001f
                && Mathf.Abs(_hud.OnboardingSpotlightColor.A - 0.45f) <= 0.001f
                && OnboardingSpotlight.DimColor == _hud.OnboardingSpotlightColor;
            spotlightColorOk = colorMatch;

            openOk = _hud.OnboardingOpen
                && overlay.Visible
                && highlight.Visible
                && _hud.OnboardingHighlightRect.Size.X > 0f
                && _hud.OnboardingHighlightRect.Size.Y > 0f
                && !_hud.OnboardingHighlightSecondaryVisible;
            helpHiddenDuringGuide = !_hud.OnboardingHelpEntryVisible;
            passthroughOk = _hud.OnboardingInputPassthrough;
            spotlightOpenOk = spotlight.IsVisibleInTree()
                && _hud.OnboardingSpotlightVisible
                && Mathf.Abs(_hud.OnboardingSpotlightAlpha - 0.45f) <= 0.001f
                && _hud.OnboardingHighlightPulseResting;
            spotlightStep0Ok = SpotlightAtStep(
                _hud.OnboardingHighlightRect,
                false,
                default);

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
            spotlightStep1Ok = SpotlightAtStep(
                _hud.OnboardingHighlightRect,
                false,
                default);

            _hud.PressOnboardingNext();
            step2Ok = _hud.OnboardingOpen
                && _hud.OnboardingStep == 2
                && _hud.OnboardingStepText == OnboardingText.StepLabel(2)
                && _hud.OnboardingTitleText == OnboardingText.Steps[2].Title
                && _hud.OnboardingDescriptionText == OnboardingText.Steps[2].Description
                && _hud.OnboardingHighlightSecondaryVisible
                && _hud.OnboardingHighlightSecondaryRect.Size.X > 0f;
            spotlightStep2Ok = SpotlightAtStep(
                _hud.OnboardingHighlightRect,
                true,
                _hud.OnboardingHighlightSecondaryRect);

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
            spotlightSkipOk = !spotlight.IsVisibleInTree()
                && !_hud.OnboardingSpotlightVisible
                && _hud.OnboardingSpotlightAlpha == 0f
                && !_hud.OnboardingSpotlightCutoutRect.HasArea()
                && _hud.OnboardingHighlightPulseResting;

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
            spotlightCompleteOk = !spotlight.IsVisibleInTree()
                && !_hud.OnboardingSpotlightVisible
                && _hud.OnboardingSpotlightAlpha == 0f
                && !_hud.OnboardingSpotlightCutoutRect.HasArea()
                && _hud.OnboardingHighlightPulseResting;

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
            spotlightCancelOk = !spotlight.IsVisibleInTree()
                && !_hud.OnboardingSpotlightVisible
                && _hud.OnboardingSpotlightAlpha == 0f
                && !_hud.OnboardingSpotlightCutoutRect.HasArea()
                && _hud.OnboardingHighlightPulseResting;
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
            // 第 77 项：引导收尾体验；摘掉本段订阅保持既有 closedCount 口径。
            _hud.OnboardingClosed -= onClosed; finishOk = RunOnboardingFinishSmoke(out finishDetail);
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

        bool spotlightOk = spotlightColorOk
            && spotlightMotionOk
            && spotlightOpenOk
            && spotlightStep0Ok
            && spotlightStep1Ok
            && spotlightStep2Ok
            && spotlightSkipOk
            && spotlightCompleteOk
            && spotlightCancelOk;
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
            && helpEntryOk
            && spotlightOk
            && morphOk
            && stepProgressOk && finishOk;
        report = "onboarding[smoke] steps=" + OnboardingText.StepCount
            + " file=" + settingsFileOk
            + " reload=" + reloadOk
            + " skip=" + skipOk
            + " complete=" + completeOk
            + " old_save=" + oldSaveOk
            + " passthrough=" + passthroughOk
            + " help=" + helpEntryOk
            + " spotlight=" + spotlightOk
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
            + "\n"
            + "onboardingSpotlight: color=" + spotlightColorOk
            + " motion=" + spotlightMotionOk
            + " open=" + spotlightOpenOk
            + " step0=" + spotlightStep0Ok
            + " step1=" + spotlightStep1Ok
            + " step2=" + spotlightStep2Ok
            + " skip=" + spotlightSkipOk
            + " complete=" + spotlightCompleteOk
            + " cancel=" + spotlightCancelOk
            + "\n"
            + morphDetail
            + stepProgressDetail + finishDetail;
        return ok;
    }

    /// <summary>
    /// 第 75 项 smoke：新档自动弹出从第 1 步、切步落盘/进度点跟随、模拟重启续看、
    /// 跳过/完成/老档清进度、减少动效门控与透传保持。
    /// </summary>
    private bool RunOnboardingStepProgressSmoke(out string detail)
    {
        bool prevMotion = UiMotion.ReducedMotion, prevAuto = _autoSaveEnabled;
        Dictionary<string, string?> backup = CaptureSaveSlotBackup();
        bool fresh = false, advance = false, resume = false, oldSave = false;
        bool skip = false, complete = false, reduced = false, passthrough = false;
        int closedCount = 0;
        bool lastSkipped = true;
        Hud.OnboardingClosedEventHandler onClosed = s => { closedCount++; lastSkipped = s; };
        _hud.OnboardingClosed += onClosed;
        try
        {
            _hud.CancelOnboarding(); _hud.CloseResumePrompt();
            OnboardingSpotlight spot = _hud.GetNode<OnboardingSpotlight>("OnboardingOverlay/OnboardingSpotlight");
            Control dots = _hud.GetNode<Control>("OnboardingOverlay/OnboardingCard/OnboardingVBox/OnboardingDots");
            // 1) 新档首次自动弹出：清空槽位 + done=false → MaybeShowOnboarding 从第 1 步打开。
            foreach (string slot in SaveService.AllSlots)
            {
                string path = _saveService.SlotPath(slot);
                if (File.Exists(path)) File.Delete(path);
            }
            _audioService.SetOnboardingDone(false); _audioService.SetOnboardingStep(0);
            _audioService.FlushSave(); _audioService.ReloadSettings();
            _autoSaveEnabled = true; UiMotion.ReducedMotion = false;
            _hud.CancelOnboarding(); MaybeShowOnboarding();
            fresh = _hud.OnboardingOpen && _hud.OnboardingStep == 0 && _hud.OnboardingActiveDot == 0
                && _hud.OnboardingDotCount == 3 && dots.GetChildCount() == 3
                && _hud.OnboardingStepText == OnboardingText.StepLabel(0) && _hud.OnboardingInputPassthrough;
            // 2) 切步 0→1→2：信号落盘，内存与磁盘逐步一致，进度点跟随。
            _hud.PressOnboardingNext();
            bool step1 = _hud.OnboardingStep == 1 && _hud.OnboardingActiveDot == 1
                && _hud.OnboardingStepText == OnboardingText.StepLabel(1) && _audioService.OnboardingStep == 1
                && _audioService.TryReadSavedOnboardingStep(out int s1) && s1 == 1;
            _hud.PressOnboardingNext();
            advance = step1 && _hud.OnboardingStep == 2 && _hud.OnboardingActiveDot == 2
                && _hud.OnboardingStepText == OnboardingText.StepLabel(2) && _audioService.OnboardingStep == 2
                && _audioService.TryReadSavedOnboardingStep(out int s2) && s2 == 2;
            // 3) 模拟被杀重启：Cancel 不写 settings，Reload 读盘后打开即第 3 步一次落对。
            _hud.CancelOnboarding(); _audioService.ReloadSettings();
            int reopened = 0;
            bool reloaded = _audioService.OnboardingStep == 2
                && _audioService.TryReadSavedOnboardingStep(out reopened) && reopened == 2;
            _hud.OpenOnboarding(reopened); _hud.SettleOnboardingMotion();
            Rect2 spotRect = spot.GetGlobalRect();
            resume = reloaded && _hud.OnboardingOpen && _hud.OnboardingStep == 2 && _hud.OnboardingActiveDot == 2
                && _hud.OnboardingStepText == OnboardingText.StepLabel(2)
                && _hud.OnboardingTitleText == OnboardingText.Steps[2].Title
                && _hud.OnboardingDescriptionText == OnboardingText.Steps[2].Description
                && _hud.OnboardingHighlightSecondaryVisible
                && !_hud.OnboardingSpotlightMorphing && !_hud.OnboardingSpotlightMorphTweenActive
                && _hud.OnboardingSpotlightCutoutRect == _hud.OnboardingSpotlightTargetCutoutRect
                && _hud.OnboardingSpotlightCutoutRect == OnboardingSpotlight.CutoutFor(_hud.OnboardingHighlightRect, spotRect)
                && _hud.OnboardingSpotlightCutoutSecondaryRect == _hud.OnboardingSpotlightTargetCutoutSecondaryRect
                && _hud.OnboardingSpotlightCutoutSecondaryRect
                    == OnboardingSpotlight.CutoutFor(_hud.OnboardingHighlightSecondaryRect, spotRect);
            // 4) 跳过 + 老档分支：done=true、step 归 0 落盘；老档不弹并清进度。
            closedCount = 0;
            bool stepBeforeSkip = _audioService.OnboardingStep == 2;
            _hud.PressOnboardingSkip();
            skip = stepBeforeSkip && closedCount == 1 && lastSkipped && !_hud.OnboardingOpen
                && _audioService.OnboardingDone && _audioService.OnboardingStep == 0
                && _audioService.TryReadSavedOnboardingStep(out int skipStep) && skipStep == 0
                && _audioService.TryReadSavedOnboardingDone(out bool skippedSaved) && skippedSaved
                && _hud.OnboardingHelpEntryVisible;
            string autoPath = _saveService.SlotPath(SaveService.AutoSlot);
            string? autoDir = Path.GetDirectoryName(autoPath);
            if (!string.IsNullOrEmpty(autoDir)) Directory.CreateDirectory(autoDir);
            File.WriteAllText(autoPath, "volatile");
            _audioService.SetOnboardingDone(false); _audioService.SetOnboardingStep(2);
            _audioService.FlushSave(); _audioService.ReloadSettings();
            _hud.CancelOnboarding(); MaybeShowOnboarding();
            oldSave = !_hud.OnboardingOpen && _audioService.OnboardingDone && _audioService.OnboardingStep == 0
                && _audioService.TryReadSavedOnboardingStep(out int oldStep) && oldStep == 0
                && _audioService.TryReadSavedOnboardingDone(out bool oldDone) && oldDone;
            // 5) 末步完成：done=true、step 归 0 落盘；减少动效开/关透传与收口保持。
            _audioService.SetOnboardingDone(false); _audioService.SetOnboardingStep(0);
            _audioService.FlushSave(); UiMotion.ReducedMotion = false; closedCount = 0;
            _hud.OpenOnboarding(0);
            _hud.PressOnboardingNext(); _hud.PressOnboardingNext(); _hud.PressOnboardingNext();
            complete = closedCount == 1 && !lastSkipped && !_hud.OnboardingOpen
                && _audioService.OnboardingDone && _audioService.OnboardingStep == 0
                && _audioService.TryReadSavedOnboardingStep(out int doneStep) && doneStep == 0
                && _hud.OnboardingInputPassthrough;
            UiMotion.ReducedMotion = true;
            _hud.OpenOnboarding(1); _hud.SettleOnboardingMotion();
            bool reducedDots = _hud.OnboardingActiveDot == 1
                && _hud.OnboardingStepText == OnboardingText.StepLabel(1);
            _hud.CancelOnboarding();
            reduced = reducedDots && !_hud.OnboardingSpotlightMorphing && _hud.OnboardingHighlightPulseResting;
            passthrough = _hud.OnboardingInputPassthrough && _hud.OnboardingHighlightPulseResting;
        }
        finally
        {
            _hud.OnboardingClosed -= onClosed;
            _hud.CancelOnboarding(); _hud.CloseResumePrompt();
            RestoreSaveSlotBackup(backup);
            _autoSaveEnabled = prevAuto; UiMotion.ReducedMotion = prevMotion;
        }
        bool ok = fresh && advance && resume && oldSave && skip && complete && reduced && passthrough;
        detail = "onboardingStepProgress: fresh=" + fresh + " advance=" + advance
            + " resume=" + resume + " oldSave=" + oldSave + " skip=" + skip
            + " complete=" + complete + " reduced=" + reduced
            + " passthrough=" + passthrough + " ok=" + ok + "\n";
        return ok;
    }

    private bool RunOnboardingMorphSmoke(out string detail)
    {
        bool previousMotion = UiMotion.ReducedMotion;
        OnboardingSpotlight spot = _hud.GetNode<OnboardingSpotlight>(
            "OnboardingOverlay/OnboardingSpotlight");
        Control highlight = _hud.GetNode<Control>("OnboardingOverlay/OnboardingHighlight");
        Control highlightSecondary = _hud.GetNode<Control>(
            "OnboardingOverlay/OnboardingHighlightSecondary");
        bool openMorph = false;
        bool openSettled = false;
        bool step01Start = false;
        bool mid1Ok = false;
        bool step01Settled = false;
        bool step12Start = false;
        bool step12Mid = false;
        bool step12Settled = false;
        bool backStart = false;
        bool backMid = false;
        bool backSettled = false;
        bool reducedOpen = false;
        bool reducedStep1Ok = false;
        bool reducedStep2Ok = false;
        bool skipOk = false;
        bool completeOk = false;
        bool cancelOk = false;
        try
        {
            _hud.CancelOnboarding();

            // 1) 减少动效关：打开首帧 85% 缩放进入 + 形变 Tween；settle 后逐像素一致。
            UiMotion.ReducedMotion = false;
            _hud.OpenOnboarding();
            Rect2 spotRect = spot.GetGlobalRect();
            Rect2 expected0 = OnboardingSpotlight.CutoutFor(highlight.GetGlobalRect(), spotRect);
            Rect2 target0 = _hud.OnboardingSpotlightTargetCutoutRect;
            Rect2 current0 = _hud.OnboardingSpotlightCutoutRect;
            Vector2 center0 = current0.Position + current0.Size * 0.5f;
            Vector2 targetCenter0 = expected0.Position + expected0.Size * 0.5f;
            openMorph = _hud.OnboardingSpotlightMorphing
                && _hud.OnboardingSpotlightMorphTweenActive
                && spot.MorphProgress == 0f
                && target0 == expected0
                && current0.HasArea()
                && current0 != expected0
                && expected0.Encloses(current0)
                && center0.IsEqualApprox(targetCenter0)
                && current0.Size.IsEqualApprox(expected0.Size * 0.85f);
            _hud.SettleOnboardingMotion();
            openSettled = !_hud.OnboardingSpotlightMorphing
                && !_hud.OnboardingSpotlightMorphTweenActive
                && _hud.OnboardingSpotlightCutoutRect == expected0
                && _hud.OnboardingSpotlightTargetCutoutRect == expected0
                && !_hud.OnboardingSpotlightCutoutSecondaryRect.HasArea()
                && !_hud.OnboardingSpotlightTargetCutoutSecondaryRect.HasArea()
                && !_hud.OnboardingSpotlightFading
                && _hud.OnboardingHighlightPulseResting;

            // 2) 切步 0→1：进度 0 = 上一步目标；中途在起终点之间；settle == 目标。
            Rect2 previous = expected0;
            _hud.PressOnboardingNext();
            Rect2 expected1 = OnboardingSpotlight.CutoutFor(highlight.GetGlobalRect(), spotRect);
            Rect2 target1 = _hud.OnboardingSpotlightTargetCutoutRect;
            step01Start = _hud.OnboardingStep == 1
                && _hud.OnboardingSpotlightMorphing
                && _hud.OnboardingSpotlightMorphTweenActive
                && spot.MorphProgress == 0f
                && target1 == expected1
                && target1 != previous
                && _hud.OnboardingSpotlightCutoutRect == previous;
            spot.SetMorphProgress(0.5f);
            Rect2 mid1 = _hud.OnboardingSpotlightCutoutRect;
            mid1Ok = _hud.OnboardingSpotlightMorphing
                && spot.MorphProgress == 0.5f
                && mid1.IsEqualApprox(LerpRectForSmoke(previous, target1, 0.5f))
                && RectBetween(mid1, previous, target1);
            _hud.SettleOnboardingMotion();
            step01Settled = !_hud.OnboardingSpotlightMorphing
                && !_hud.OnboardingSpotlightMorphTweenActive
                && _hud.OnboardingSpotlightCutoutRect == target1
                && _hud.OnboardingSpotlightCutoutRect == expected1;

            // 3) 切步 1→2：主挖空滑到顶栏，次挖空从 0 面积扩散。
            _hud.PressOnboardingNext();
            Rect2 expected2 = OnboardingSpotlight.CutoutFor(highlight.GetGlobalRect(), spotRect);
            Rect2 expected2Secondary = OnboardingSpotlight.CutoutFor(
                highlightSecondary.GetGlobalRect(),
                spotRect);
            Rect2 target2 = _hud.OnboardingSpotlightTargetCutoutRect;
            Rect2 target2Secondary = _hud.OnboardingSpotlightTargetCutoutSecondaryRect;
            step12Start = _hud.OnboardingStep == 2
                && _hud.OnboardingSpotlightMorphing
                && _hud.OnboardingSpotlightMorphTweenActive
                && target2 == expected2
                && target2Secondary == expected2Secondary
                && _hud.OnboardingSpotlightCutoutRect == target1
                && !_hud.OnboardingSpotlightCutoutSecondaryRect.HasArea();
            spot.SetMorphProgress(0.5f);
            Rect2 mid2 = _hud.OnboardingSpotlightCutoutRect;
            Rect2 mid2Secondary = _hud.OnboardingSpotlightCutoutSecondaryRect;
            float mid2SecondaryArea = mid2Secondary.Size.X * mid2Secondary.Size.Y;
            float target2SecondaryArea = expected2Secondary.Size.X * expected2Secondary.Size.Y;
            Vector2 mid2SecondaryCenter = mid2Secondary.Position + mid2Secondary.Size * 0.5f;
            Vector2 target2SecondaryCenter =
                expected2Secondary.Position + expected2Secondary.Size * 0.5f;
            step12Mid = _hud.OnboardingSpotlightMorphing
                && mid2.IsEqualApprox(LerpRectForSmoke(target1, target2, 0.5f))
                && RectBetween(mid2, target1, target2)
                && spot.HasSecondaryCutout
                && spot.CutoutCount == 2
                && mid2Secondary.HasArea()
                && mid2Secondary.Size.IsEqualApprox(expected2Secondary.Size * 0.5f)
                && mid2SecondaryCenter.IsEqualApprox(target2SecondaryCenter)
                && mid2SecondaryArea > 0f
                && mid2SecondaryArea < target2SecondaryArea;
            _hud.SettleOnboardingMotion();
            step12Settled = !_hud.OnboardingSpotlightMorphing
                && !_hud.OnboardingSpotlightMorphTweenActive
                && _hud.OnboardingSpotlightCutoutRect == expected2
                && _hud.OnboardingSpotlightCutoutSecondaryRect == expected2Secondary
                && _hud.OnboardingSpotlightTargetCutoutRect == expected2
                && _hud.OnboardingSpotlightTargetCutoutSecondaryRect == expected2Secondary
                && spot.HasSecondaryCutout
                && spot.CutoutCount == 2
                && _hud.OnboardingInputPassthrough;

            // 4) 从第 3 步回到第 1 步：次挖空从上一帧收拢到 0，settle 后消失。
            _hud.OpenOnboarding();
            Rect2 expectedBack = OnboardingSpotlight.CutoutFor(highlight.GetGlobalRect(), spotRect);
            backStart = _hud.OnboardingStep == 0
                && _hud.OnboardingSpotlightMorphing
                && _hud.OnboardingSpotlightMorphTweenActive
                && _hud.OnboardingSpotlightTargetCutoutRect == expectedBack
                && !_hud.OnboardingSpotlightTargetCutoutSecondaryRect.HasArea()
                && _hud.OnboardingSpotlightCutoutSecondaryRect == expected2Secondary
                && spot.HasSecondaryCutout
                && _hud.OnboardingSpotlightCutoutRect == expected2;
            spot.SetMorphProgress(0.5f);
            Rect2 backMidSecondary = _hud.OnboardingSpotlightCutoutSecondaryRect;
            float backMidArea = backMidSecondary.Size.X * backMidSecondary.Size.Y;
            backMid = _hud.OnboardingSpotlightMorphing
                && spot.HasSecondaryCutout
                && backMidSecondary.HasArea()
                && backMidSecondary.Size.IsEqualApprox(expected2Secondary.Size * 0.5f)
                && backMidArea > 0f
                && backMidArea < target2SecondaryArea;
            _hud.SettleOnboardingMotion();
            backSettled = !_hud.OnboardingSpotlightMorphing
                && !_hud.OnboardingSpotlightMorphTweenActive
                && !spot.HasSecondaryCutout
                && spot.CutoutCount == 1
                && !_hud.OnboardingSpotlightCutoutSecondaryRect.HasArea()
                && !_hud.OnboardingSpotlightTargetCutoutSecondaryRect.HasArea()
                && _hud.OnboardingSpotlightCutoutRect == expectedBack
                && _hud.OnboardingSpotlightTargetCutoutRect == expectedBack;

            // 5) 减少动效开：打开/切步立即落终态，不建 Tween。
            UiMotion.ReducedMotion = true;
            _hud.CancelOnboarding();
            _hud.OpenOnboarding();
            reducedOpen = !_hud.OnboardingSpotlightMorphing
                && !_hud.OnboardingSpotlightMorphTweenActive
                && _hud.OnboardingSpotlightCutoutRect == expectedBack
                && _hud.OnboardingSpotlightTargetCutoutRect == expectedBack;
            _hud.PressOnboardingNext();
            Rect2 reducedStep1 = OnboardingSpotlight.CutoutFor(highlight.GetGlobalRect(), spotRect);
            reducedStep1Ok = !_hud.OnboardingSpotlightMorphing
                && !_hud.OnboardingSpotlightMorphTweenActive
                && _hud.OnboardingSpotlightCutoutRect == reducedStep1
                && _hud.OnboardingSpotlightTargetCutoutRect == reducedStep1;
            _hud.PressOnboardingNext();
            Rect2 reducedStep2 = OnboardingSpotlight.CutoutFor(highlight.GetGlobalRect(), spotRect);
            Rect2 reducedStep2Secondary = OnboardingSpotlight.CutoutFor(
                highlightSecondary.GetGlobalRect(),
                spotRect);
            reducedStep2Ok = !_hud.OnboardingSpotlightMorphing
                && !_hud.OnboardingSpotlightMorphTweenActive
                && _hud.OnboardingSpotlightCutoutRect == reducedStep2
                && _hud.OnboardingSpotlightTargetCutoutRect == reducedStep2
                && _hud.OnboardingSpotlightCutoutSecondaryRect == reducedStep2Secondary
                && _hud.OnboardingSpotlightTargetCutoutSecondaryRect == reducedStep2Secondary;

            // 6) 跳过/完成/取消：形变 Tween 被杀、状态清零、挖空清空、遮罩不可见。
            UiMotion.ReducedMotion = false;
            _hud.CancelOnboarding();
            _hud.OpenOnboarding();
            bool skipTween = _hud.OnboardingSpotlightMorphTweenActive
                && _hud.OnboardingSpotlightMorphing;
            _hud.PressOnboardingSkip();
            skipOk = skipTween && MorphClosedState(_hud, spot);

            _hud.OpenOnboarding();
            bool completeTween = _hud.OnboardingSpotlightMorphTweenActive
                && _hud.OnboardingSpotlightMorphing;
            _hud.PressOnboardingNext();
            _hud.PressOnboardingNext();
            bool completeTween2 = _hud.OnboardingSpotlightMorphTweenActive;
            _hud.PressOnboardingNext();
            completeOk = completeTween && completeTween2 && MorphClosedState(_hud, spot);

            _hud.OpenOnboarding();
            bool cancelTween = _hud.OnboardingSpotlightMorphTweenActive
                && _hud.OnboardingSpotlightMorphing;
            _hud.CancelOnboarding();
            cancelOk = cancelTween && MorphClosedState(_hud, spot);
        }
        finally
        {
            _hud.CancelOnboarding();
            UiMotion.ReducedMotion = previousMotion;
        }

        bool ok = openMorph && openSettled
            && step01Start && mid1Ok && step01Settled
            && step12Start && step12Mid && step12Settled
            && backStart && backMid && backSettled
            && reducedOpen && reducedStep1Ok && reducedStep2Ok
            && skipOk && completeOk && cancelOk;
        detail = "onboardingSpotlightMorph: open=" + (openMorph && openSettled)
            + " step01=" + (step01Start && mid1Ok && step01Settled)
            + " step12=" + (step12Start && step12Mid && step12Settled)
            + " secondaryBack=" + (backStart && backMid && backSettled)
            + " reduced=" + (reducedOpen && reducedStep1Ok && reducedStep2Ok)
            + " close=" + (skipOk && completeOk && cancelOk)
            + " ok=" + ok
            + "\n";
        return ok;
    }

    private static bool MorphClosedState(Hud hud, OnboardingSpotlight spot) =>
        !hud.OnboardingSpotlightMorphTweenActive
        && !hud.OnboardingSpotlightMorphing
        && !spot.IsMorphing
        && spot.MorphProgress == 0f
        && !spot.HasPrimaryCutout
        && !spot.HasSecondaryCutout
        && spot.CutoutCount == 0
        && !hud.OnboardingSpotlightCutoutRect.HasArea()
        && !hud.OnboardingSpotlightCutoutSecondaryRect.HasArea()
        && !hud.OnboardingSpotlightTargetCutoutRect.HasArea()
        && !hud.OnboardingSpotlightTargetCutoutSecondaryRect.HasArea()
        && !hud.OnboardingSpotlightVisible
        && !spot.Visible
        && spot.MouseFilter == Control.MouseFilterEnum.Ignore;

    private static Rect2 LerpRectForSmoke(Rect2 from, Rect2 to, float t) =>
        new(from.Position.Lerp(to.Position, t), from.Size.Lerp(to.Size, t));

    private static bool RectBetween(Rect2 value, Rect2 a, Rect2 b) =>
        Between(value.Position.X, a.Position.X, b.Position.X)
        && Between(value.Position.Y, a.Position.Y, b.Position.Y)
        && Between(value.Size.X, a.Size.X, b.Size.X)
        && Between(value.Size.Y, a.Size.Y, b.Size.Y);

    private static bool Between(float value, float a, float b)
    {
        float min = Math.Min(a, b);
        float max = Math.Max(a, b);
        return value >= min - 0.01f && value <= max + 0.01f;
    }
}
