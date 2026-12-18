using System;
using System.IO;
using Funfun.Game.UI;
using Funfun.Sim;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 53 批 smoke：暂停态、面板打开不暂停、Tab 指示条、reduced motion 持久化、
    /// 金币滚动、飘字三色与确认音效。只走 Hud/AudioService 的公开入口。
    /// </summary>
    private bool RunMotionSmoke(out string detail)
    {
        ISimulation sim = _simHost.Simulation;
        bool previousMotion = UiMotion.ReducedMotion;
        UiMotion.ReducedMotion = true;

        bool pauseWas = sim.IsPaused;
        _simHost.SetPaused(true);
        bool pauseShown = _hud.PauseOverlayVisible
            && _hud.PauseRibbonText == "已暂停"
            && _hud.SpeedButtonDisabled
            && _hud.PauseButtonText == "继续";

        // 存档/系统面板打开不得改变暂停状态。
        _hud.OpenSystemPanel("motion smoke");
        bool panelKeepsPause = sim.IsPaused && _hud.SystemPanelOpen;
        _hud.CloseSystemPanel();
        _simHost.SetPaused(false);
        bool pauseCleared = !_hud.PauseOverlayVisible
            && !_hud.SpeedButtonDisabled
            && _hud.PauseButtonText == "暂停";

        _hud.OpenSystemPanel("motion smoke");
        bool panelNoPause = !sim.IsPaused && _hud.SystemPanelOpen;
        _hud.CloseSystemPanel();
        _simHost.SetPaused(pauseWas);

        // Tab 指示条索引与底栏模式一一对应。
        _hud.OpenWarehouse();
        bool tabWarehouse = _hud.TabIndicatorIndex == 1;
        _hud.OpenSeeds();
        bool tabSeed = _hud.TabIndicatorIndex == 2;
        _hud.OpenActions();
        bool tabAction = _hud.TabIndicatorIndex == 0;

        // reduced motion 开关：UI 文本、全局门控与 settings.json 往返。
        string settingsPath = _audioService.SettingsFilePath;
        string? settingsBackup = File.Exists(settingsPath)
            ? File.ReadAllText(settingsPath)
            : null;
        _hud.SetMotionPreference(true);
        bool motionOn = UiMotion.ReducedMotion
            && _hud.ReducedMotionEnabled
            && _hud.MotionText == "减少动效：开";
        _audioService.FlushSave();
        bool fileOn = _audioService.TryReadSavedReducedMotion(out bool savedOn) && savedOn;

        _hud.SetMotionPreference(false);
        bool motionOff = !UiMotion.ReducedMotion
            && !_hud.ReducedMotionEnabled
            && _hud.MotionText == "减少动效：关";
        _audioService.FlushSave();
        bool fileOff = _audioService.TryReadSavedReducedMotion(out bool savedOff) && !savedOff;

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

        // 飘字三色：成功绿、失败红、信息蓝；失败带告警图标，同一时刻只显示一条。
        _hud.ClearNotices();
        _hud.ShowNotice("成功提示", ToastKind.Success);
        bool successKind = _hud.CurrentNoticeKind == ToastKind.Success
            && _hud.CurrentNotice == "成功提示"
            && _hud.CurrentNoticeVariation == "ToastSuccess"
            && _hud.CurrentNoticeIcon == "check"
            && _hud.CurrentNoticeHasIcon;
        _hud.ClearNotices();
        _hud.ShowNotice("失败提示", ToastKind.Failure);
        bool failureKind = _hud.CurrentNoticeKind == ToastKind.Failure
            && _hud.CurrentNotice == "失败提示"
            && _hud.CurrentNoticeVariation == "ToastFailure"
            && _hud.CurrentNoticeIcon == "alert"
            && _hud.CurrentNoticeHasIcon;
        _hud.ClearNotices();
        _hud.ShowNotice("信息提示", ToastKind.Info);
        bool infoKind = _hud.CurrentNoticeKind == ToastKind.Info
            && _hud.CurrentNotice == "信息提示"
            && _hud.CurrentNoticeVariation == "ToastInfo"
            && _hud.CurrentNoticeIcon == "help"
            && _hud.CurrentNoticeHasIcon;
        _hud.ClearNotices();

        // 金币：reduced motion 立即落目标；普通模式先停在旧值，等 0.2s 动画推进。
        long gold = GoldOf(sim);
        long target = gold + 1000;
        _hud.SetGold(target);
        bool goldImmediate = _hud.GoldDisplayText == "金币 " + target;
        _hud.SetGold(gold);
        bool goldRestore = _hud.GoldDisplayText == "金币 " + gold;

        UiMotion.ReducedMotion = false;
        _hud.SetGold(target);
        bool goldRolling = _hud.GoldDisplayText == "金币 " + gold;
        UiMotion.ReducedMotion = true;
        _hud.SetGold(gold);
        bool goldSettled = _hud.GoldDisplayText == "金币 " + gold;

        bool confirmReady = _audioService.ConfirmReady;
        bool ok = pauseShown
            && panelKeepsPause
            && pauseCleared
            && panelNoPause
            && tabWarehouse
            && tabSeed
            && tabAction
            && motionOn
            && motionOff
            && fileOn
            && fileOff
            && successKind
            && failureKind
            && infoKind
            && goldImmediate
            && goldRestore
            && goldRolling
            && goldSettled
            && confirmReady;

        detail = "motion: pauseShow=" + pauseShown
            + " panelKeepsPause=" + panelKeepsPause
            + " pauseCleared=" + pauseCleared
            + " panelNoPause=" + panelNoPause
            + " tabs=" + tabWarehouse + "/" + tabSeed + "/" + tabAction
            + " reducedOn=" + motionOn + " reducedOff=" + motionOff
            + " fileOn=" + fileOn + " fileOff=" + fileOff
            + " toast=" + successKind + "/" + failureKind + "/" + infoKind
            + " toastIcons=" + _hud.CurrentNoticeIcon
            + " gold=" + goldImmediate + "/" + goldRestore + "/" + goldRolling + "/" + goldSettled
            + " confirm=" + confirmReady
            + " allOk=" + ok + "\n";
        return ok;
    }
}
