using System.Collections.Generic;
using System.Text;
using Funfun.Game.UI;
using Funfun.Sim;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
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
