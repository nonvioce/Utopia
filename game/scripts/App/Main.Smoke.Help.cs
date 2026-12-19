using System.Collections.Generic;
using System.IO;
using System.Text;
using Funfun.Game.UI;
using Funfun.Sim;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 71 批 smoke：帮助内「重看新手引导」按钮、直接隐藏帮助并回到第 1 步、
    /// 3 步完成/跳过/老档重看、Esc 与返回键优先级（含 Echo 忽略）、不碰模拟状态。
    /// </summary>
    private bool RunHelpReplaySmoke(out string report)
    {
        ISimulation sim = _simHost.Simulation;
        string settingsPath = _audioService.SettingsFilePath;
        string? settingsBackup = File.Exists(settingsPath)
            ? File.ReadAllText(settingsPath)
            : null;
        bool pausedBefore = sim.IsPaused;
        int speedBefore = sim.Speed;
        long tickBefore = sim.Tick;
        long goldBefore = GoldOf(sim);
        int stockBefore = TotalStock(sim);
        int selectionBefore = _world.SelectedPlot;
        int tabBefore = _hud.TabIndicatorIndex;
        bool helpOpenBefore = _hud.HelpOpen;

        bool buttonOk = false;
        bool replayOpenOk = false;
        bool completeOk = false;
        bool skipOk = false;
        bool oldSaveOk = false;
        bool reopenOk = false;
        bool echoOk = false;
        bool backKeyOk = false;
        bool simUnchanged = false;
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
            _hud.CloseStory();
            _hud.CloseWeatherDetail();

            Control helpOverlay = _hud.GetNode<Control>("HelpOverlay");
            Control onboardingOverlay = _hud.GetNode<Control>("OnboardingOverlay");
            Button replayButton = _hud.GetNode<Button>(
                "HelpOverlay/HelpPanel/HelpVBox/HelpFooterRow/ReplayOnboardingButton");

            // 1) 帮助内按钮文本/可见性 → 点击后帮助直接隐藏、引导回到第 1 步。
            _audioService.SetOnboardingDone(false);
            _audioService.FlushSave();
            closedCount = 0;
            lastSkipped = true;
            _hud.OpenHelp();
            buttonOk = _hud.HelpOpen
                && helpOverlay.Visible
                && replayButton.IsVisibleInTree()
                && replayButton.Text == HelpText.ReplayOnboardingText
                && _hud.HelpReplayButtonText == HelpText.ReplayOnboardingText
                && _hud.HelpReplayButtonVisible;
            _hud.PressHelpReplayOnboarding();
            // 重复触发保持幂等：仍停在第 1 步、帮助保持隐藏、不重复发关闭信号。
            _hud.PressHelpReplayOnboarding();
            replayOpenOk = !_hud.HelpOpen
                && !_hud.HelpOverlayVisible
                && !helpOverlay.Visible
                && _hud.OnboardingOpen
                && onboardingOverlay.Visible
                && _hud.OnboardingStep == 0
                && !_hud.OnboardingHelpEntryVisible
                && closedCount == 0;

            // 2) Next×3 完成：走既有 OnboardingClosed 链路，落盘 true，入口恢复可见。
            _hud.PressOnboardingNext();
            _hud.PressOnboardingNext();
            _hud.PressOnboardingNext();
            completeOk = closedCount == 1
                && !lastSkipped
                && !_hud.OnboardingOpen
                && !onboardingOverlay.Visible
                && _audioService.OnboardingDone
                && _audioService.TryReadSavedOnboardingDone(out bool doneSaved)
                && doneSaved
                && _hud.OnboardingHelpEntryVisible
                && !_hud.HelpOpen;

            // 3) 引导关闭后常驻「?」入口可再次打开帮助，重看按钮仍在。
            _hud.PressHelpEntry();
            bool reopened = _hud.HelpOpen
                && helpOverlay.Visible
                && replayButton.IsVisibleInTree();
            _hud.PressHelpClose();
            reopenOk = reopened && !_hud.HelpOpen && !_hud.HelpOverlayVisible;

            // 4) Skip 分支：skipped=true，落盘 true，入口恢复。
            _audioService.SetOnboardingDone(false);
            _audioService.FlushSave();
            closedCount = 0;
            lastSkipped = false;
            _hud.OpenHelp();
            _hud.PressHelpReplayOnboarding();
            bool skipStart = !_hud.HelpOpen
                && _hud.OnboardingOpen
                && _hud.OnboardingStep == 0;
            _hud.PressOnboardingSkip();
            skipOk = skipStart
                && closedCount == 1
                && lastSkipped
                && !_hud.OnboardingOpen
                && !onboardingOverlay.Visible
                && _audioService.OnboardingDone
                && _audioService.TryReadSavedOnboardingDone(out bool skippedSaved)
                && skippedSaved
                && _hud.OnboardingHelpEntryVisible;

            // 5) 老档（done=true）同样可重看，完成后保持 true。
            _audioService.SetOnboardingDone(true);
            _audioService.FlushSave();
            closedCount = 0;
            lastSkipped = true;
            _hud.OpenHelp();
            _hud.PressHelpReplayOnboarding();
            bool oldStart = !_hud.HelpOpen
                && _hud.OnboardingOpen
                && _hud.OnboardingStep == 0
                && _audioService.OnboardingDone;
            _hud.PressOnboardingNext();
            _hud.PressOnboardingNext();
            _hud.PressOnboardingNext();
            oldSaveOk = oldStart
                && closedCount == 1
                && !lastSkipped
                && !_hud.OnboardingOpen
                && _audioService.OnboardingDone
                && _audioService.TryReadSavedOnboardingDone(out bool oldSaved)
                && oldSaved
                && _hud.OnboardingHelpEntryVisible;

            // 6) Echo 不关引导；Esc/返回键先关引导，再关系统面板。
            _audioService.SetOnboardingDone(true);
            _audioService.FlushSave();
            closedCount = 0;
            lastSkipped = false;
            _hud.OpenHelp();
            _hud.PressHelpReplayOnboarding();
            bool guideBeforeEcho = _hud.OnboardingOpen;
            _hud._UnhandledInput(new InputEventKey
            {
                Keycode = Key.Escape,
                Pressed = true,
                Echo = true,
            });
            echoOk = guideBeforeEcho
                && _hud.OnboardingOpen
                && closedCount == 0;
            _hud.OpenSystemPanel("help replay smoke");
            bool systemAndGuide = _hud.SystemPanelOpen && _hud.OnboardingOpen;
            _hud._UnhandledInput(new InputEventKey
            {
                Keycode = Key.Escape,
                Pressed = true,
            });
            bool guideClosedFirst = systemAndGuide
                && !_hud.OnboardingOpen
                && _hud.SystemPanelOpen
                && closedCount == 1
                && lastSkipped
                && _hud.OnboardingHelpEntryVisible
                && _audioService.OnboardingDone;
            bool secondConsumed = _hud.TryHandleBack();
            backKeyOk = guideClosedFirst
                && secondConsumed
                && !_hud.SystemPanelOpen;

            simUnchanged = sim.Tick == tickBefore
                && GoldOf(sim) == goldBefore
                && TotalStock(sim) == stockBefore
                && sim.Speed == speedBefore
                && sim.IsPaused == pausedBefore
                && _world.SelectedPlot == selectionBefore
                && _hud.TabIndicatorIndex == tabBefore;
        }
        finally
        {
            _hud.OnboardingClosed -= onClosed;
            _hud.CancelOnboarding();
            _hud.CloseHelp();
            _hud.CloseSystemPanel();
            _hud.CloseMods();
            _hud.CloseStory();
            _hud.CloseWeatherDetail();
            if (settingsBackup is not null)
            {
                File.WriteAllText(settingsPath, settingsBackup);
            }
            else if (File.Exists(settingsPath))
            {
                File.Delete(settingsPath);
            }

            _audioService.ReloadSettings();
            if (helpOpenBefore)
            {
                _hud.OpenHelp();
            }
        }

        bool ok = buttonOk
            && replayOpenOk
            && completeOk
            && skipOk
            && oldSaveOk
            && reopenOk
            && echoOk
            && backKeyOk
            && simUnchanged;
        report = "helpReplay[smoke] button=" + buttonOk
            + " open=" + replayOpenOk
            + " complete=" + completeOk
            + " skip=" + skipOk
            + " old_save=" + oldSaveOk
            + " reopen=" + reopenOk
            + " echo=" + echoOk
            + " back=" + backKeyOk
            + " sim=" + simUnchanged
            + " ok=" + ok + "\n"
            + "helpReplayDetail: button=" + buttonOk
            + " helpClosed=" + replayOpenOk
            + " onboardingStep0=" + replayOpenOk
            + " entryVisible=" + _hud.OnboardingHelpEntryVisible
            + " closedCount=" + closedCount
            + "\n";
        return ok;
    }

    /// <summary>
    /// 系统面板帮助入口与帮助浮层 smoke：入口信号→打开、四段内容、三条关闭路径、
    /// 与 Mod 互斥、不改模拟状态。
    /// </summary>
    private bool RunHelpSmoke(out string report)
    {
        ISimulation sim = _simHost.Simulation;
        _hud.CloseSystemPanel();
        _hud.CloseMods();
        _hud.CloseStory();
        _hud.CloseWeatherDetail();
        Control overlay = _hud.GetNode<Control>("HelpOverlay");
        VBoxContainer rows = _hud.GetNode<VBoxContainer>(
            "HelpOverlay/HelpPanel/HelpVBox/HelpScroll/HelpRows");

        bool initialOk = !_hud.HelpOpen && !_hud.HelpOverlayVisible && !overlay.Visible;

        // 选中地块 + 停留在底栏「仓库」tab + 暂停，验证帮助不改状态、返回只关帮助。
        int plotValue = FindBackKeyPlotValue(sim);
        _world.SelectPlot(plotValue);
        _hud.OpenWarehouse();
        bool pausedRestore = sim.IsPaused;
        _simHost.SetPaused(true);
        int speedBefore = sim.Speed;
        long tickBefore = sim.Tick;
        int selectionBefore = _world.SelectedPlot;
        int tabBefore = _hud.TabIndicatorIndex;
        bool pausedBefore = sim.IsPaused;
        bool pauseOverlayBefore = _hud.PauseOverlayVisible;

        // 系统面板点「帮助」按钮：走 Pressed → HelpRequested → Main.Wiring → OpenHelp。
        _hud.OpenSystemPanel("help smoke");
        bool systemBefore = _hud.SystemPanelOpen;
        _hud.PressHelpButton();
        bool openOk = systemBefore
            && _hud.HelpOpen
            && !_hud.SystemPanelOpen
            && _hud.HelpOverlayVisible
            && overlay.Visible;

        bool simUnchanged = sim.IsPaused == pausedBefore
            && sim.Speed == speedBefore
            && sim.Tick == tickBefore
            && _world.SelectedPlot == selectionBefore
            && _hud.PauseOverlayVisible == pauseOverlayBefore
            && _hud.TabIndicatorIndex == tabBefore;

        int expectedRows = 0;
        var rowTexts = new HashSet<string>();
        var titles = new StringBuilder();
        for (int i = 0; i < HelpText.Sections.Length; i++)
        {
            HelpText.HelpSection section = HelpText.Sections[i];
            expectedRows += 1 + section.Rows.Length;
            if (i > 0)
            {
                titles.Append(" / ");
            }

            titles.Append(section.Title);
        }

        int labelCount = 0;
        for (int i = 0; i < rows.GetChildCount(); i++)
        {
            if (rows.GetChild(i) is Label label)
            {
                rowTexts.Add(label.Text);
                labelCount++;
            }
        }

        bool countsOk = _hud.HelpSectionCount == HelpText.Sections.Length
            && _hud.HelpRowCount == expectedRows
            && labelCount == expectedRows;
        bool firstTitleOk = rows.GetChildCount() > 0
            && rows.GetChild(0) is Label firstLabel
            && firstLabel.Text == HelpText.Sections[0].Title;
        bool titlesOk = true;
        for (int i = 0; i < HelpText.Sections.Length; i++)
        {
            titlesOk &= rowTexts.Contains(HelpText.Sections[i].Title);
        }

        // 关闭路径 1：右上角「关闭」按钮。
        _hud.PressHelpClose();
        bool closeBtnOk = !_hud.HelpOpen && !_hud.HelpOverlayVisible && !overlay.Visible;

        // 关闭路径 2：返回键；选中、底栏 tab、暂停态都不被误关。
        _hud.OpenHelp();
        bool reopenedBack = _hud.HelpOpen && overlay.Visible;
        bool backConsumed = _hud.TryHandleBack();
        bool backOk = reopenedBack
            && backConsumed
            && !_hud.HelpOpen
            && !_hud.HelpOverlayVisible
            && !overlay.Visible
            && _world.SelectedPlot == selectionBefore
            && _hud.TabIndicatorIndex == tabBefore
            && sim.IsPaused == pausedBefore
            && _hud.PauseOverlayVisible == pauseOverlayBefore;

        // 关闭路径 3：点遮罩。
        _hud.OpenHelp();
        bool reopenedDim = _hud.HelpOpen && overlay.Visible;
        _hud.PressHelpBackdrop();
        bool dimOk = reopenedDim
            && !_hud.HelpOpen
            && !_hud.HelpOverlayVisible
            && !overlay.Visible;

        // 互斥：帮助打开后开 Mod 只留 Mod；反向同理。
        _hud.OpenHelp();
        _hud.OpenMods();
        bool modsWins = !_hud.HelpOpen
            && !_hud.HelpOverlayVisible
            && !overlay.Visible
            && _hud.ModsOpen;
        _hud.CloseMods();
        _hud.OpenMods();
        _hud.OpenHelp();
        bool helpWins = _hud.HelpOpen
            && _hud.HelpOverlayVisible
            && overlay.Visible
            && !_hud.ModsOpen;
        _hud.CloseHelp();

        // 恢复进入前的暂停与底栏状态，避免污染后续 smoke。
        _simHost.SetPaused(pausedRestore);
        _world.ClearSelection();
        _hud.ClearSelection();
        _hud.OpenActions();
        _hud.CloseHelp();
        _hud.CloseMods();
        _hud.CloseSystemPanel();

        bool mutexOk = modsWins && helpWins;
        bool ok = initialOk && openOk && simUnchanged
            && countsOk && firstTitleOk && titlesOk
            && closeBtnOk && backOk && dimOk && mutexOk;
        report = "help[smoke] sections=" + _hud.HelpSectionCount
            + " rows=" + _hud.HelpRowCount
            + " close_btn=" + closeBtnOk
            + " back=" + backOk
            + " dim=" + dimOk
            + " ok=" + ok + "\n"
            + "helpDetail: initial=" + initialOk
            + " open=" + openOk
            + " counts=" + countsOk
            + " first_title=" + firstTitleOk
            + " titles=" + titlesOk
            + " sim=" + simUnchanged
            + " mutex=" + mutexOk + "\n"
            + "helpTitles: " + titles + "\n";
        return ok;
    }
}
