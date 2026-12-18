using System;
using System.Collections.Generic;
using System.Text;
using Funfun.Game.UI;
using Funfun.Sim;
using Funfun.Sim.Ecs;
using Funfun.Sim.Rules;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.App;

/// <summary>
/// 第 58 批 smoke：Android 返回键逐层关闭、与 Esc 等价、双击返回退出与退出前自动档。
/// 返回键入口直接驱动 HandleBackRequest(nowMs)，时钟可注入，不依赖真实 Android 设备。
/// </summary>
public partial class Main
{
    private const string BackExitNotice = "再按一次返回退出";

    private bool RunBackKeySmoke(out string report)
    {
        var sb = new StringBuilder();
        Dictionary<string, string?> backup = CaptureSaveSlotBackup();
        bool previousAutoSave = _autoSaveEnabled;
        double previousAutoSaveElapsed = _autoSaveElapsed;
        ISimulation sim = _simHost.Simulation;

        bool layersOk = false;
        bool escEquivOk = false;
        bool doubleExitOk = false;
        bool timeoutResetOk = false;
        bool consumedResetOk = false;
        bool otherToastResetOk = false;
        bool notifyOk = false;

        bool resumeLayerOk = false;
        bool deleteConfirmLayerOk = false;
        bool systemLayerOk = false;
        bool skillDetailLayerOk = false;
        bool skillShopLayerOk = false;
        bool bibleDetailLayerOk = false;
        bool bibleLayerOk = false;
        bool buildLayerOk = false;
        bool selectionLayerOk = false;
        bool weatherLayerOk = false;
        bool bottomPanelLayerOk = false;

        bool escSystemDeleteOk = false;
        bool escSkillOk = false;
        bool escBibleOk = false;
        bool escBuildOk = false;
        bool escSelectionOk = false;

        bool doubleFirstOk = false;
        bool doubleSecondOk = false;
        bool doubleAutoSavedOk = false;
        bool doubleNoAutoOnFirstOk = false;
        bool timeoutNoAutoOk = false;
        bool consumedNoAutoOk = false;
        bool otherToastNoAutoOk = false;
        bool notifyNoExitOk = false;
        bool resumeNotifyOk = false;
        int exitCountBefore = 0;

        try
        {
            _exitRequestedCount = 0;
            _exitAutoSaved = false;
            ResetBackExitArm();
            _autoSaveEnabled = false;
            _autoSaveElapsed = 0;
            _simHost.Realtime = false;
            CloseAllHudLayersForSmoke();
            _hud.ClearNotices();
            _saveService.Delete(SaveService.AutoSlot, out _);

            // —— 1) 逐层关闭：每按一次返回只关最上面一层 ——
            int resumeSignals = 0;
            Hud.ResumeNewGameRequestedEventHandler onResumeNewGame = () => resumeSignals++;
            _hud.ResumeNewGameRequested += onResumeNewGame;
            try
            {
                _hud.ShowResumePrompt("续档测试");
                int exitsBeforeResume = _exitRequestedCount;
                bool promptBefore = _hud.ResumePromptOpen;
                bool resumeConsumed = _hud.TryHandleBack();
                resumeLayerOk = promptBefore
                    && resumeConsumed
                    && resumeSignals == 1
                    && !_hud.ResumePromptOpen
                    && _exitRequestedCount == exitsBeforeResume;
            }
            finally
            {
                _hud.ResumeNewGameRequested -= onResumeNewGame;
            }

            // 系统面板 + 删档确认：返回只取消确认，系统面板保持打开。
            bool slotSaved = _saveService.Save(
                sim,
                out _,
                out _,
                SaveService.SlotName(0));
            RefreshSlotPanel();
            _hud.OpenSystemPanel(_saveService.DescribeSlot(SaveService.AutoSlot));
            _hud.PressDeleteSlot(0);
            bool deleteOpenBefore = _hud.DeleteConfirmOpen && _hud.SystemPanelOpen;
            bool deleteConsumed = _hud.TryHandleBack();
            deleteConfirmLayerOk = slotSaved
                && deleteOpenBefore
                && deleteConsumed
                && !_hud.DeleteConfirmOpen
                && _hud.SystemPanelOpen;
            bool systemConsumed = _hud.TryHandleBack();
            systemLayerOk = systemConsumed && !_hud.SystemPanelOpen;

            // 技能详情 + 技能商店：返回先关详情，商店保持打开；再按一次关商店。
            string skillId = FindBackKeySkillId(sim);
            _hud.OpenSkillShop();
            _hud.OpenSkillDetail(skillId);
            bool skillBefore = _hud.SkillShopOpen && _hud.SkillDetailOpen;
            bool skillDetailConsumed = _hud.TryHandleBack();
            skillDetailLayerOk = skillId.Length > 0
                && skillBefore
                && skillDetailConsumed
                && !_hud.SkillDetailOpen
                && _hud.SkillShopOpen;
            bool skillShopConsumed = _hud.TryHandleBack();
            skillShopLayerOk = skillShopConsumed && !_hud.SkillShopOpen;

            // 图鉴详情 + 图鉴：返回先关浮层，图鉴保持打开；再按一次关图鉴。
            int bibleHandle = FindBackKeyDiscoveredBible(sim);
            _hud.OpenBible();
            if (bibleHandle >= 0)
            {
                _hud.OpenBibleDetail(bibleHandle);
            }

            bool bibleBefore = _hud.BibleOpen && _hud.BibleDetailOpen;
            bool bibleDetailConsumed = _hud.TryHandleBack();
            bibleDetailLayerOk = bibleHandle >= 0
                && bibleBefore
                && bibleDetailConsumed
                && !_hud.BibleDetailOpen
                && _hud.BibleOpen;
            bool bibleConsumed = _hud.TryHandleBack();
            bibleLayerOk = bibleConsumed && !_hud.BibleOpen;

            // 建造放置模式 + 选中地块：返回只取消放置，选中保留、底栏 tab 不切走。
            int plotValue = FindBackKeyPlotValue(sim);
            _world.SelectPlot(plotValue);
            bool selectionBefore = _hud.PlotPanelOpen;
            _hud.OpenBuilds();
            _hud.PressBuildDemolish();
            _hud.PressBuildDemolish();
            bool buildBefore = selectionBefore
                && _hud.BuildModeActive
                && _world.PlacementActive
                && _hud.TabIndicatorIndex == 4;
            bool buildConsumed = _hud.TryHandleBack();
            buildLayerOk = plotValue != 0
                && buildBefore
                && buildConsumed
                && !_hud.BuildModeActive
                && !_world.PlacementActive
                && _hud.PlotPanelOpen
                && _hud.TabIndicatorIndex == 4;
            bool deselectConsumed = _hud.TryHandleBack();
            selectionLayerOk = deselectConsumed && !_hud.PlotPanelOpen;
            _world.ClearSelection();
            _hud.ClearSelection();

            // 顶栏天气详情与一个底部面板（委托）：各自单层返回关闭。
            _hud.OpenWeatherDetail();
            bool weatherConsumed = _hud.TryHandleBack();
            weatherLayerOk = weatherConsumed && !_hud.WeatherDetailOpen;
            _hud.OpenRequests();
            bool requestConsumed = _hud.TryHandleBack();
            bottomPanelLayerOk = requestConsumed && !_hud.RequestPanelOpen;

            layersOk = resumeLayerOk
                && deleteConfirmLayerOk
                && systemLayerOk
                && skillDetailLayerOk
                && skillShopLayerOk
                && bibleDetailLayerOk
                && bibleLayerOk
                && buildLayerOk
                && selectionLayerOk
                && weatherLayerOk
                && bottomPanelLayerOk;

            // —— 2) 与 Esc 等价：同一初始状态分别用 Esc 与返回入口驱动，逐次比对终态 ——
            void SetupSystemDelete()
            {
                _saveService.Save(sim, out _, out _, SaveService.SlotName(0));
                RefreshSlotPanel();
                _hud.OpenSystemPanel(_saveService.DescribeSlot(SaveService.AutoSlot));
                _hud.PressDeleteSlot(0);
            }

            void SetupSkillStack()
            {
                _hud.OpenSkillShop();
                _hud.OpenSkillDetail(skillId);
            }

            void SetupBibleStack()
            {
                _hud.OpenBible();
                if (bibleHandle >= 0)
                {
                    _hud.OpenBibleDetail(bibleHandle);
                }
            }

            void SetupBuildStack()
            {
                _world.SelectPlot(plotValue);
                _hud.OpenBuilds();
                _hud.PressBuildDemolish();
                _hud.PressBuildDemolish();
            }

            void SetupSelection() => _world.SelectPlot(plotValue);

            string escSystemDelete = RunBackKeyEscSequence(SetupSystemDelete, 2);
            string backSystemDelete = RunBackKeyBackSequence(SetupSystemDelete, 2);
            escSystemDeleteOk = escSystemDelete == backSystemDelete;

            string escSkill = RunBackKeyEscSequence(SetupSkillStack, 2);
            string backSkill = RunBackKeyBackSequence(SetupSkillStack, 2);
            escSkillOk = escSkill == backSkill;

            string escBible = RunBackKeyEscSequence(SetupBibleStack, 2);
            string backBible = RunBackKeyBackSequence(SetupBibleStack, 2);
            escBibleOk = escBible == backBible;

            string escBuild = RunBackKeyEscSequence(SetupBuildStack, 2);
            string backBuild = RunBackKeyBackSequence(SetupBuildStack, 2);
            escBuildOk = escBuild == backBuild;

            string escSelection = RunBackKeyEscSequence(SetupSelection, 1);
            string backSelection = RunBackKeyBackSequence(SetupSelection, 1);
            escSelectionOk = escSelection == backSelection;

            escEquivOk = escSystemDeleteOk
                && escSkillOk
                && escBibleOk
                && escBuildOk
                && escSelectionOk;

            // —— 3) 双击返回退出：空场景、无浮层无选中 ——
            CloseAllHudLayersForSmoke();
            _hud.ClearNotices();
            _saveService.Delete(SaveService.AutoSlot, out _);
            ResetBackExitArm();
            _autoSaveEnabled = true;
            _autoSaveElapsed = 0;

            // 3a) 第一次只弹提示，不退出、不写自动档；1.0s 内第二次退出并先写自动档。
            exitCountBefore = _exitRequestedCount;
            bool firstExitRequest = HandleBackRequest(100_000.0);
            doubleNoAutoOnFirstOk = !_saveService.HasSave(SaveService.AutoSlot);
            doubleFirstOk = !firstExitRequest
                && !ExitRequested
                && _exitRequestedCount == exitCountBefore
                && _hud.CurrentNotice == BackExitNotice
                && _hud.CurrentNoticeKind == ToastKind.Info
                && doubleNoAutoOnFirstOk;

            bool secondExitRequest = HandleBackRequest(101_000.0);
            doubleAutoSavedOk = ExitAutoSaved && _saveService.HasSave(SaveService.AutoSlot);
            doubleSecondOk = secondExitRequest
                && _exitRequestedCount == exitCountBefore + 1
                && doubleAutoSavedOk;
            doubleExitOk = doubleFirstOk && doubleSecondOk;

            // 3b) 超窗重置：2.5s 后第二次仍未退出，重新弹提示。
            CloseAllHudLayersForSmoke();
            _hud.ClearNotices();
            _saveService.Delete(SaveService.AutoSlot, out _);
            ResetBackExitArm();
            exitCountBefore = _exitRequestedCount;
            bool timeoutFirst = HandleBackRequest(200_000.0);
            _hud.ClearNotices();
            bool timeoutSecond = HandleBackRequest(202_500.0);
            timeoutNoAutoOk = !_saveService.HasSave(SaveService.AutoSlot);
            timeoutResetOk = !timeoutFirst
                && !timeoutSecond
                && _exitRequestedCount == exitCountBefore
                && _hud.CurrentNotice == BackExitNotice
                && _hud.CurrentNoticeKind == ToastKind.Info
                && timeoutNoAutoOk;

            // 3c) 被消费的返回会清掉等待：返回→开系统面板→返回关面板→再返回重新从第一次开始。
            CloseAllHudLayersForSmoke();
            _hud.ClearNotices();
            _saveService.Delete(SaveService.AutoSlot, out _);
            ResetBackExitArm();
            exitCountBefore = _exitRequestedCount;
            bool consumedFirst = HandleBackRequest(300_000.0);
            _hud.OpenSystemPanel("backkey");
            bool consumedSystemExit = HandleBackRequest(300_500.0);
            bool systemClosedByBack = !_hud.SystemPanelOpen;
            _hud.ClearNotices();
            bool consumedThird = HandleBackRequest(301_000.0);
            consumedNoAutoOk = !_saveService.HasSave(SaveService.AutoSlot);
            consumedResetOk = !consumedFirst
                && !consumedSystemExit
                && systemClosedByBack
                && !consumedThird
                && _exitRequestedCount == exitCountBefore
                && _hud.CurrentNotice == BackExitNotice
                && _hud.CurrentNoticeKind == ToastKind.Info
                && consumedNoAutoOk;

            // 3d) 等待期间弹过别的 toast：下一次返回重新从第一次开始，不得直接退出。
            CloseAllHudLayersForSmoke();
            _hud.ClearNotices();
            _saveService.Delete(SaveService.AutoSlot, out _);
            ResetBackExitArm();
            exitCountBefore = _exitRequestedCount;
            bool otherFirst = HandleBackRequest(400_000.0);
            _hud.ClearNotices();
            _hud.ShowNotice("别的提示", ToastKind.Success);
            bool otherSecond = HandleBackRequest(400_500.0);
            otherToastNoAutoOk = !_saveService.HasSave(SaveService.AutoSlot);
            otherToastResetOk = !otherFirst
                && !otherSecond
                && _exitRequestedCount == exitCountBefore
                && _hud.CurrentNotice == "别的提示"
                && _hud.HasNotice(BackExitNotice)
                && otherToastNoAutoOk;

            // 3e) Notification 入口（headless 直接派发 WM_GO_BACK）与续档提示早退守卫：
            // 返回键必须在 _autoSaveEnabled / ResumePromptOpen 早退之前处理。
            CloseAllHudLayersForSmoke();
            _hud.ClearNotices();
            _saveService.Delete(SaveService.AutoSlot, out _);
            ResetBackExitArm();
            _autoSaveEnabled = false;
            exitCountBefore = _exitRequestedCount;
            _Notification((int)Node.NotificationWMGoBackRequest);
            notifyNoExitOk = _exitRequestedCount == exitCountBefore
                && _hud.CurrentNotice == BackExitNotice
                && _hud.CurrentNoticeKind == ToastKind.Info;
            ResetBackExitArm();

            int resumeNotifySignals = 0;
            Hud.ResumeNewGameRequestedEventHandler onResumeNotify = () => resumeNotifySignals++;
            _hud.ResumeNewGameRequested += onResumeNotify;
            try
            {
                _hud.ShowResumePrompt("续档测试");
                exitCountBefore = _exitRequestedCount;
                _Notification((int)Node.NotificationWMGoBackRequest);
                resumeNotifyOk = resumeNotifySignals == 1
                    && !_hud.ResumePromptOpen
                    && _exitRequestedCount == exitCountBefore;
            }
            finally
            {
                _hud.ResumeNewGameRequested -= onResumeNotify;
            }

            notifyOk = notifyNoExitOk && resumeNotifyOk;
        }
        finally
        {
            CloseAllHudLayersForSmoke();
            _hud.ClearNotices();
            ResetBackExitArm();
            _autoSaveEnabled = previousAutoSave;
            _autoSaveElapsed = previousAutoSaveElapsed;
            _simHost.Realtime = false;
            _exitRequestedCount = 0;
            _exitAutoSaved = false;
            RestoreSaveSlotBackup(backup);
        }

        bool allOk = layersOk && escEquivOk && doubleExitOk
            && timeoutResetOk && consumedResetOk && otherToastResetOk && notifyOk;
        sb.Append("backKey: layers=").Append(layersOk)
            .Append(" resume=").Append(resumeLayerOk)
            .Append(" deleteConfirm=").Append(deleteConfirmLayerOk)
            .Append(" system=").Append(systemLayerOk)
            .Append(" skillDetail=").Append(skillDetailLayerOk)
            .Append(" skillShop=").Append(skillShopLayerOk)
            .Append(" bibleDetail=").Append(bibleDetailLayerOk)
            .Append(" bible=").Append(bibleLayerOk)
            .Append(" build=").Append(buildLayerOk)
            .Append(" selection=").Append(selectionLayerOk)
            .Append(" weather=").Append(weatherLayerOk)
            .Append(" bottomPanel=").Append(bottomPanelLayerOk);
        sb.Append('\n');
        sb.Append("backKeyEsc: systemDelete=").Append(escSystemDeleteOk)
            .Append(" skill=").Append(escSkillOk)
            .Append(" bible=").Append(escBibleOk)
            .Append(" build=").Append(escBuildOk)
            .Append(" selection=").Append(escSelectionOk)
            .Append(" allOk=").Append(escEquivOk);
        sb.Append('\n');
        sb.Append("backKeyDouble: firstToast=").Append(doubleFirstOk)
            .Append(" noAutoOnFirst=").Append(doubleNoAutoOnFirstOk)
            .Append(" secondExit=").Append(doubleSecondOk)
            .Append(" autoSaved=").Append(doubleAutoSavedOk)
            .Append(" timeoutReset=").Append(timeoutResetOk)
            .Append(" timeoutNoAuto=").Append(timeoutNoAutoOk)
            .Append(" consumedReset=").Append(consumedResetOk)
            .Append(" consumedNoAuto=").Append(consumedNoAutoOk)
            .Append(" otherToastReset=").Append(otherToastResetOk)
            .Append(" otherToastNoAuto=").Append(otherToastNoAutoOk)
            .Append(" notify=").Append(notifyOk)
            .Append(" notifyNoExit=").Append(notifyNoExitOk)
            .Append(" resumeNotify=").Append(resumeNotifyOk)
            .Append(" doubleExit=").Append(doubleExitOk)
            .Append(" allOk=").Append(allOk);
        sb.Append('\n');
        report = sb.ToString();
        return allOk;
    }

    private void CloseAllHudLayersForSmoke()
    {
        _hud.CloseResumePrompt();
        _hud.CancelDeleteConfirm();
        _hud.CloseSystemPanel();
        _hud.CloseWeatherDetail();
        _hud.CloseStory();
        _hud.CloseMods();
        _hud.CloseHelp();
        _hud.CloseSkillDetail();
        _hud.CloseSkillShop();
        _hud.CloseBibleDetail();
        _hud.CloseBible();
        _hud.CloseLog();
        _hud.CloseRequestDetail();
        _hud.CloseRequests();
        _hud.CloseWorkerDetail();
        _hud.CloseWorkers();
        _hud.CloseGatherDetail();
        _hud.CloseGathering();
        _hud.CloseVehicleDetail();
        _hud.CloseVehicles();
        _hud.CloseGrowthDetail();
        _hud.CloseGrowth();
        _hud.CloseTownDetail();
        _hud.CloseTown();
        _hud.CloseTourDetail();
        _hud.CloseTours();
        _hud.CloseContestDetail();
        _hud.CloseContests();
        _hud.CloseAnimalDetail();
        _hud.CloseRecipeDetail();
        _hud.CloseBuildDetail();
        _hud.CloseCropDetail();
        _hud.CloseItemDetail();
        _hud.CloseShop();
        _hud.CancelBuildMode();
        _hud.OpenActions();
        _world.ClearSelection();
        _hud.ClearSelection();
    }

    private string RunBackKeyEscSequence(Action setup, int presses)
    {
        CloseAllHudLayersForSmoke();
        setup();
        var snap = new StringBuilder(BackKeyHudSnapshot(_hud));
        for (int i = 0; i < presses; i++)
        {
            _hud._UnhandledInput(new InputEventKey { Keycode = Key.Escape, Pressed = true });
            snap.Append('|').Append(BackKeyHudSnapshot(_hud));
        }

        return snap.ToString();
    }

    private string RunBackKeyBackSequence(Action setup, int presses)
    {
        CloseAllHudLayersForSmoke();
        setup();
        var snap = new StringBuilder(BackKeyHudSnapshot(_hud));
        for (int i = 0; i < presses; i++)
        {
            _hud.TryHandleBack();
            snap.Append('|').Append(BackKeyHudSnapshot(_hud));
        }

        return snap.ToString();
    }

    private static string BackKeyHudSnapshot(Hud hud)
    {
        return "resume=" + hud.ResumePromptOpen
            + " system=" + hud.SystemPanelOpen
            + " delete=" + hud.DeleteConfirmOpen
            + " skill=" + hud.SkillShopOpen
            + " skillDetail=" + hud.SkillDetailOpen
            + " bible=" + hud.BibleOpen
            + " bibleDetail=" + hud.BibleDetailOpen
            + " weather=" + hud.WeatherDetailOpen
            + " story=" + hud.StoryPanelOpen
            + " mods=" + hud.ModsOpen
            + " log=" + hud.LogOpen
            + " requests=" + hud.RequestPanelOpen
            + " shop=" + hud.ShopOpen
            + " build=" + hud.BuildModeActive
            + " plot=" + hud.PlotPanelOpen
            + " tab=" + hud.TabIndicatorIndex;
    }

    private static string FindBackKeySkillId(ISimulation sim)
    {
        ISkillRules rules = sim.Rules.Skills;
        for (int slot = 0; slot < rules.ShopSlotCount; slot++)
        {
            int handle = rules.ShopSkillAt(slot);
            if (handle >= 0 && sim.Content.Skills.Contains(handle))
            {
                return sim.Content.Skills[handle].Id;
            }
        }

        return string.Empty;
    }

    private static int FindBackKeyDiscoveredBible(ISimulation sim)
    {
        for (int handle = 0; handle < sim.Content.Bibles.Count; handle++)
        {
            if (TryReadBible(sim, handle, out BibleEntry entry) && entry.Discovered)
            {
                return handle;
            }
        }

        return -1;
    }

    private static int FindBackKeyPlotValue(ISimulation sim)
    {
        int value = FindEmptyPlotValue(sim);
        if (value != 0)
        {
            return value;
        }

        // 全田都有作物时退到第一块地，仍只读实体 id，不改世界。
        return sim.World.TryFirst<Soil>(out EntityId soil) ? soil.Value : 0;
    }
}
