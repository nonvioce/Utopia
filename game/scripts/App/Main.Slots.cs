using System;
using Funfun.Game.UI;
using Funfun.Sim;
using Godot;

namespace Funfun.Game.App;

/// <summary>
/// Main 的存档槽位部分：三档手动存读删、slot_auto 自动存档、启动续档提示。
/// 存档文本只由模拟层生成/解析；这里只负责文件槽位、节流与 UI 刷新。
/// </summary>
public partial class Main
{
    private const double AutoSaveIntervalSeconds = 300.0;

    private bool _autoSaveEnabled;
    private double _autoSaveElapsed;

    /// <summary>真实时间累计到 5 分钟就写一次自动档；截图/自测/续档提示期间不写。</summary>
    private void UpdateAutoSaveClock(double delta)
    {
        if (!_autoSaveEnabled || _hud.ResumePromptOpen)
        {
            return;
        }

        _autoSaveElapsed += delta;
        if (_autoSaveElapsed < AutoSaveIntervalSeconds)
        {
            return;
        }

        _autoSaveElapsed = 0;
        AutoSaveNow(showNotice: true);
    }

    /// <summary>写 slot_auto；退出、自动计时与 smoke 共用同一条落盘链路。</summary>
    private bool AutoSaveNow(bool showNotice)
    {
        if (_saveService.Save(
            _simHost.Simulation,
            out SaveFileInfo info,
            out string error,
            SaveService.AutoSlot))
        {
            if (_hud.SystemPanelOpen)
            {
                RefreshSlotPanel();
            }

            if (showNotice)
            {
                _hud.ShowNotice("已自动存档 · " + info.Date, ToastKind.Success);
            }

            return true;
        }

        if (showNotice)
        {
            _hud.ShowNotice("自动存档失败：" + error, ToastKind.Failure);
        }

        return false;
    }

    /// <summary>退出/切后台时补一次自动档；截图、自测与续档提示期间不写。</summary>
    public override void _Notification(int what)
    {
        if (!_autoSaveEnabled || _hud.ResumePromptOpen)
        {
            return;
        }

        if (what == NotificationWMCloseRequest || what == NotificationApplicationPaused)
        {
            AutoSaveNow(showNotice: false);
        }
    }

    /// <summary>启动时若有自动档，先停真实时钟并弹续档提示，避免玩家读提示时农场继续跑。</summary>
    private void MaybeShowResumePrompt()
    {
        if (!_autoSaveEnabled || !_saveService.HasSave(SaveService.AutoSlot))
        {
            return;
        }

        _simHost.Realtime = false;
        _hud.ShowResumePrompt(_saveService.DescribeSlot(SaveService.AutoSlot));
    }

    private void OnResumeAutoSaveRequested()
    {
        TryLoadSlot(SaveService.AutoSlot, closeSystem: false);
        _hud.CloseResumePrompt();
        if (_autoSaveEnabled)
        {
            _simHost.Realtime = true;
        }
    }

    private void OnResumeNewGameRequested()
    {
        _hud.CloseResumePrompt();
        _autoSaveElapsed = 0;
        if (_autoSaveEnabled)
        {
            _simHost.Realtime = true;
        }
    }

    private void OnSaveSlotRequested(string slot)
    {
        if (_saveService.Save(_simHost.Simulation, out SaveFileInfo info, out string error, slot))
        {
            RefreshSlotPanel();
            _audioService.PlayConfirm();
            _hud.ShowNotice("已保存到" + SaveService.SlotLabel(slot)
                + " · tick " + info.Tick + " · " + info.Date, ToastKind.Success);
        }
        else
        {
            _hud.ShowNotice("保存失败：" + error, ToastKind.Failure);
        }
    }

    private void OnLoadSlotRequested(string slot) => TryLoadSlot(slot, closeSystem: true);

    private void OnDeleteSlotRequested(string slot)
    {
        if (_saveService.Delete(slot, out string error))
        {
            RefreshSlotPanel();
            _audioService.PlayConfirm();
            _hud.ShowNotice("已删除" + SaveService.SlotLabel(slot), ToastKind.Success);
        }
        else
        {
            _hud.ShowNotice("删除失败：" + error, ToastKind.Failure);
        }
    }

    private void OnAutoLoadRequested() => TryLoadSlot(SaveService.AutoSlot, closeSystem: true);

    /// <summary>
    /// 读槽位并替换唯一模拟实例。失败只播报，不改当前世界；成功后关闭面板并刷新槽位元数据。
    /// </summary>
    private bool TryLoadSlot(string slot, bool closeSystem)
    {
        if (_content is null)
        {
            _hud.ShowNotice("读档失败：内容未就绪。", ToastKind.Failure);
            return false;
        }

        SimulationLoadResult result = _saveService.Load(
            _content,
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            slot);
        if (!result.IsSuccess || result.Simulation is null)
        {
            _hud.ShowNotice("读档失败：" + result.Message, ToastKind.Failure);
            return false;
        }

        ApplyLoadedSimulation(result.Simulation);
        _autoSaveElapsed = 0;
        RefreshSlotPanel();
        if (closeSystem)
        {
            _hud.CloseSystemPanel();
        }

        _audioService.PlayConfirm();
        _hud.ShowNotice("已读取" + SaveService.SlotLabel(slot)
            + " · tick " + result.Simulation.Tick, ToastKind.Success);
        return true;
    }

    /// <summary>把三档手动槽位与自动档元数据交给 Hud；只读宿主元数据，不解析存档文本。</summary>
    private void RefreshSlotPanel()
    {
        var summaries = new string[SaveService.SlotCount];
        var hasSave = new bool[SaveService.SlotCount];
        for (int i = 0; i < SaveService.SlotCount; i++)
        {
            string slot = SaveService.SlotName(i);
            summaries[i] = _saveService.DescribeSlot(slot);
            hasSave[i] = _saveService.HasSave(slot);
        }

        _hud.RefreshSlots(
            summaries,
            hasSave,
            _saveService.DescribeSlot(SaveService.AutoSlot),
            _saveService.HasSave(SaveService.AutoSlot));
    }
}
