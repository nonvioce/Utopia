using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Funfun.Game.UI;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>smoke 启动前快照全部存档文件；结束时原样恢复，不污染本机 user://。</summary>
    private Dictionary<string, string?> CaptureSaveSlotBackup()
    {
        var backup = new Dictionary<string, string?>();
        foreach (string slot in SaveService.AllSlots)
        {
            string path = _saveService.SlotPath(slot);
            backup[slot] = File.Exists(path) ? File.ReadAllText(path) : null;
        }

        return backup;
    }

    private void RestoreSaveSlotBackup(Dictionary<string, string?> backup)
    {
        foreach (KeyValuePair<string, string?> pair in backup)
        {
            string path = _saveService.SlotPath(pair.Key);
            string? directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            if (pair.Value is null)
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            else
            {
                File.WriteAllText(path, pair.Value);
            }
        }
    }

    /// <summary>
    /// 第 36 批 smoke：写满三档 → 读回 → 删除 → 自动档 → 5 分钟计时 → 续档提示。
    /// 存档文本仍由模拟层生成/解析；本方法只验证槽位文件与 HUD 状态。
    /// </summary>
    private bool RunSlotSmoke(ISimulation activeSim, out string report)
    {
        var sb = new StringBuilder();
        bool filledOk = false;
        bool infoOk = false;
        bool loadOk = false;
        bool deleteOk = false;
        bool uiOk = false;
        bool autoOk = false;
        bool clockOk = false;
        bool promptOk = false;
        bool confirmOk = false;
        bool confirmFirstOk = false;
        bool confirmCancelOk = false;
        bool confirmBackdropOk = false;
        bool confirmEscOk = false;
        bool confirmCloseOk = false;
        bool confirmSwitchOk = false;
        bool confirmActionOk = false;
        bool confirmArmedOk = false;
        int deleteSignals = 0;
        Hud.DeleteSlotRequestedEventHandler? deleteCounter = null;
        int filledCount = 0;
        var ticks = new long[SaveService.SlotCount];
        var golds = new long[SaveService.SlotCount];
        var dates = new string[SaveService.SlotCount];
        string detail = string.Empty;

        if (_factory is null || _content is null)
        {
            report = "slots: factory/content unavailable allOk=False\n";
            return false;
        }

        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        try
        {
            _hud.CloseResumePrompt();
            _hud.CloseSystemPanel();
            for (int i = 0; i < SaveService.SlotCount; i++)
            {
                _saveService.Delete(SaveService.SlotName(i), out _);
            }

            _saveService.Delete(SaveService.AutoSlot, out _);

            // 1) 写满三档：不同 tick、不同金币，方便断言元数据确实来自对应文件。
            string baseline = activeSim.Save();
            for (int i = 0; i < SaveService.SlotCount; i++)
            {
                ISimulation copy = activeSim;
                if (i > 0)
                {
                    SimulationLoadResult loaded = _factory.Load(_content, baseline, now);
                    if (!loaded.IsSuccess || loaded.Simulation is null)
                    {
                        detail = "baseLoadFail=" + loaded.Message;
                        break;
                    }

                    copy = loaded.Simulation;
                    copy.Step(20 * i);
                    copy.Execute(new GrantGold(1000L * i));
                }

                string slot = SaveService.SlotName(i);
                if (!_saveService.Save(copy, out SaveFileInfo info, out string error, slot))
                {
                    detail = "saveFail=" + slot + ":" + error;
                    break;
                }

                ticks[i] = info.Tick;
                golds[i] = info.Gold;
                dates[i] = info.Date;
                filledCount++;
            }

            filledOk = filledCount == SaveService.SlotCount;

            // 2) 元数据：三档都有保存时间 / 金币 / 日期；空档文案只在删除后出现。
            infoOk = filledOk;
            for (int i = 0; i < SaveService.SlotCount && infoOk; i++)
            {
                string slot = SaveService.SlotName(i);
                string described = _saveService.DescribeSlot(slot);
                infoOk = _saveService.HasSave(slot)
                    && _saveService.ReadInfo(slot) is { } info
                    && info.Tick == ticks[i]
                    && info.Gold == golds[i]
                    && info.SavedAtUnixMs > 0
                    && described.Contains("保存时间", StringComparison.Ordinal)
                    && described.Contains("金币 " + golds[i], StringComparison.Ordinal)
                    && described.Contains(dates[i], StringComparison.Ordinal);
            }

            // 3) 读回：逐档 tick / 金币必须与写入时一致。
            loadOk = filledOk;
            for (int i = 0; i < SaveService.SlotCount && loadOk; i++)
            {
                SimulationLoadResult result = _saveService.Load(
                    _content,
                    now,
                    SaveService.SlotName(i));
                loadOk = result.IsSuccess
                    && result.Simulation is not null
                    && result.Simulation.Tick == ticks[i]
                    && GoldOf(result.Simulation) == golds[i];
            }

            // 4) 删除：删掉第 2 档后文件消失、读档失败、面板回到空档。
            string deletedSlot = SaveService.SlotName(1);
            long deletedTick = ticks[1];
            deleteOk = _saveService.Delete(deletedSlot, out string deleteError)
                && deleteError.Length == 0
                && !_saveService.HasSave(deletedSlot)
                && _saveService.ReadInfo(deletedSlot) is null
                && _saveService.DescribeSlot(deletedSlot).Contains("空档", StringComparison.Ordinal);
            SimulationLoadResult afterDelete = _saveService.Load(_content, now, deletedSlot);
            deleteOk &= !afterDelete.IsSuccess && deletedTick >= 0;

            // 5) HUD：三行、已存槽可读可删、空档禁用；按真实按钮链路保存/删除一次。
            RefreshSlotPanel();
            _hud.OpenSystemPanel(_saveService.DescribeSlot(SaveService.AutoSlot));
            uiOk = _hud.SlotRowCount == SaveService.SlotCount
                && _hud.SlotSummary(0).Contains("保存时间", StringComparison.Ordinal)
                && _hud.SlotSummary(2).Contains("保存时间", StringComparison.Ordinal)
                && _hud.SlotSummary(1).Contains("空档", StringComparison.Ordinal)
                && _hud.SlotSaveEnabled(0)
                && _hud.SlotLoadEnabled(0)
                && _hud.SlotDeleteEnabled(0)
                && !_hud.SlotLoadEnabled(1)
                && !_hud.SlotDeleteEnabled(1);
            _hud.CloseSystemPanel();

            _hud.PressSaveSlot(0);
            uiOk &= _saveService.HasSave(SaveService.SlotName(0))
                && _hud.SlotSummary(0).Contains("保存时间", StringComparison.Ordinal);

            // 5a) 删档二次确认：首点不删、取消不删、确认才删；关闭面板/切槽位会收起浮层。
            string slot0 = SaveService.SlotName(0);
            string summaryBeforeDelete = _hud.SlotSummary(0);
            deleteCounter = _ => deleteSignals++;
            _hud.DeleteSlotRequested += deleteCounter;
            _hud.OpenSystemPanel(_saveService.DescribeSlot(SaveService.AutoSlot));
            Control deleteOverlay = _hud.GetNode<Control>("DeleteConfirmOverlay");

            _hud.PressDeleteSlot(0);
            confirmFirstOk = _hud.DeleteConfirmOpen
                && deleteOverlay.Visible
                && _hud.DeleteConfirmSlotIndex == 0
                && _hud.DeleteConfirmTitle == "删除槽位 1？"
                && _hud.DeleteConfirmInfo == "删除后不可恢复"
                && _saveService.HasSave(slot0)
                && _hud.SlotSummary(0) == summaryBeforeDelete
                && _hud.SlotDeleteEnabled(0)
                && deleteSignals == 0;

            _hud.PressCancelDelete();
            confirmCancelOk = !_hud.DeleteConfirmOpen
                && !deleteOverlay.Visible
                && _saveService.HasSave(slot0)
                && _hud.SlotSummary(0) == summaryBeforeDelete
                && _hud.SlotDeleteEnabled(0)
                && deleteSignals == 0;

            _hud.PressDeleteSlot(0);
            _hud.PressDeleteConfirmBackdrop();
            confirmBackdropOk = !_hud.DeleteConfirmOpen
                && !deleteOverlay.Visible
                && _saveService.HasSave(slot0)
                && deleteSignals == 0;

            _hud.PressDeleteSlot(0);
            _hud._UnhandledInput(new InputEventKey { Keycode = Key.Escape, Pressed = true });
            confirmEscOk = !_hud.DeleteConfirmOpen
                && !deleteOverlay.Visible
                && _hud.SystemPanelOpen
                && _saveService.HasSave(slot0)
                && deleteSignals == 0;

            _hud.PressDeleteSlot(0);
            _hud.CloseSystemPanel();
            confirmCloseOk = !_hud.DeleteConfirmOpen
                && !deleteOverlay.Visible
                && !_hud.SystemPanelOpen
                && _saveService.HasSave(slot0)
                && deleteSignals == 0;

            _hud.OpenSystemPanel(_saveService.DescribeSlot(SaveService.AutoSlot));
            _hud.PressDeleteSlot(0);
            _hud.PressDeleteSlot(2);
            confirmSwitchOk = _hud.DeleteConfirmOpen
                && _hud.DeleteConfirmSlotIndex == 2
                && _hud.DeleteConfirmTitle == "删除槽位 3？"
                && _saveService.HasSave(slot0)
                && _saveService.HasSave(SaveService.SlotName(2))
                && deleteSignals == 0;

            _hud.PressSaveSlot(0);
            confirmActionOk = !_hud.DeleteConfirmOpen
                && !deleteOverlay.Visible
                && _saveService.HasSave(slot0)
                && deleteSignals == 0;

            _hud.PressDeleteSlot(0);
            confirmArmedOk = _hud.DeleteConfirmOpen
                && _hud.DeleteConfirmSlotIndex == 0
                && _hud.DeleteConfirmTitle == "删除槽位 1？";
            _hud.PressConfirmDelete();
            uiOk &= !_saveService.HasSave(SaveService.SlotName(0))
                && _hud.SlotSummary(0).Contains("空档", StringComparison.Ordinal);
            confirmOk = confirmFirstOk
                && confirmCancelOk
                && confirmBackdropOk
                && confirmEscOk
                && confirmCloseOk
                && confirmSwitchOk
                && confirmActionOk
                && confirmArmedOk
                && !_hud.DeleteConfirmOpen
                && !deleteOverlay.Visible
                && deleteSignals == 1
                && !_hud.SlotDeleteEnabled(0)
                && !_hud.SlotLoadEnabled(0);

            // 6) 自动档：写 slot_auto 后可读回，HUD 自动档入口启用。
            autoOk = AutoSaveNow(showNotice: false)
                && _saveService.HasSave(SaveService.AutoSlot)
                && _saveService.ReadInfo(SaveService.AutoSlot) is { } autoInfo
                && autoInfo.Tick == activeSim.Tick
                && autoInfo.Gold == GoldOf(activeSim);
            SimulationLoadResult autoLoad = _saveService.Load(
                _content,
                now,
                SaveService.AutoSlot);
            autoOk &= autoLoad.IsSuccess
                && autoLoad.Simulation is not null
                && autoLoad.Simulation.Tick == activeSim.Tick
                && GoldOf(autoLoad.Simulation) == GoldOf(activeSim);
            RefreshSlotPanel();
            autoOk &= _hud.AutoLoadEnabled
                && _hud.AutoSummary.Contains("保存时间", StringComparison.Ordinal);

            // 7) 5 分钟计时：299 秒不写，补 1 秒后写；只测表现层计时，不动模拟规则。
            _saveService.Delete(SaveService.AutoSlot, out _);
            _autoSaveEnabled = true;
            _autoSaveElapsed = 0;
            UpdateAutoSaveClock(AutoSaveIntervalSeconds - 1.0);
            bool clockWaiting = !_saveService.HasSave(SaveService.AutoSlot);
            UpdateAutoSaveClock(1.0);
            clockOk = clockWaiting && _saveService.HasSave(SaveService.AutoSlot);
            _autoSaveEnabled = false;

            // 8) 续档提示：自动档文案可展示，按钮可关闭，关闭后不残留模态层。
            _hud.ShowResumePrompt(_saveService.DescribeSlot(SaveService.AutoSlot));
            bool promptOpen = _hud.ResumePromptOpen
                && _hud.GetNode<Label>(
                    "ResumeOverlay/ResumePanel/ResumeVBox/ResumeInfo")
                    .Text.Contains("保存时间", StringComparison.Ordinal);
            _hud.PressResumeNewGame();
            promptOk = promptOpen && !_hud.ResumePromptOpen;
        }
        finally
        {
            _autoSaveEnabled = false;
            _autoSaveElapsed = 0;
            if (deleteCounter is not null)
            {
                _hud.DeleteSlotRequested -= deleteCounter;
            }

            _hud.CloseResumePrompt();
            _hud.CloseSystemPanel();
            for (int i = 0; i < SaveService.SlotCount; i++)
            {
                _saveService.Delete(SaveService.SlotName(i), out _);
            }

            _saveService.Delete(SaveService.AutoSlot, out _);
        }

        bool allOk = filledOk && infoOk && loadOk && deleteOk && uiOk
            && confirmOk && autoOk && clockOk && promptOk;
        sb.Append("slots: rows=").Append(SaveService.SlotCount)
            .Append(" filled=").Append(filledCount).Append('/').Append(SaveService.SlotCount)
            .Append(" info=").Append(infoOk)
            .Append(" load=").Append(loadOk)
            .Append(" delete=").Append(deleteOk)
            .Append(" ui=").Append(uiOk)
            .Append(" confirm=").Append(confirmOk)
            .Append(" auto=").Append(autoOk)
            .Append(" clock=").Append(clockOk)
            .Append(" prompt=").Append(promptOk)
            .Append(" allOk=").Append(allOk).Append('\n');
        sb.Append("slotDetail: s1=").Append(ticks[0]).Append('/').Append(golds[0])
            .Append(" s2=").Append(ticks[1]).Append('/').Append(golds[1])
            .Append(" s3=").Append(ticks[2]).Append('/').Append(golds[2]);
        if (detail.Length > 0)
        {
            sb.Append(" detail=").Append(detail);
        }

        sb.Append('\n');
        sb.Append("deleteConfirm: first=").Append(confirmFirstOk)
            .Append(" cancel=").Append(confirmCancelOk)
            .Append(" backdrop=").Append(confirmBackdropOk)
            .Append(" esc=").Append(confirmEscOk)
            .Append(" closePanel=").Append(confirmCloseOk)
            .Append(" switchSlot=").Append(confirmSwitchOk)
            .Append(" slotAction=").Append(confirmActionOk)
            .Append(" armed=").Append(confirmArmedOk)
            .Append(" signals=").Append(deleteSignals);

        sb.Append('\n');
        report = sb.ToString();
        return allOk;
    }
}
