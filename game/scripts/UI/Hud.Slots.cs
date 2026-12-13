using System;
using System.Collections.Generic;
using Funfun.Game.App;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// Hud 的存档槽位部分：系统面板三行手动槽位、自动档入口与启动续档提示。
/// 只负责显示元数据与转发点击意图；落盘/读盘全部由 Main → SaveService 完成。
/// </summary>
public partial class Hud
{
    [Signal]
    public delegate void SaveSlotRequestedEventHandler(string slot);

    [Signal]
    public delegate void LoadSlotRequestedEventHandler(string slot);

    [Signal]
    public delegate void DeleteSlotRequestedEventHandler(string slot);

    [Signal]
    public delegate void AutoLoadRequestedEventHandler();

    [Signal]
    public delegate void ResumeAutoSaveRequestedEventHandler();

    [Signal]
    public delegate void ResumeNewGameRequestedEventHandler();

    private readonly Label[] _slotInfos = new Label[SaveService.SlotCount];
    private readonly Button[] _slotSaves = new Button[SaveService.SlotCount];
    private readonly Button[] _slotLoads = new Button[SaveService.SlotCount];
    private readonly Button[] _slotDeletes = new Button[SaveService.SlotCount];
    private Label _autoInfo = null!;
    private Button _autoLoadButton = null!;
    private Control _resumeOverlay = null!;
    private Label _resumeTitle = null!;
    private Label _resumeInfo = null!;
    private Button _resumeContinueButton = null!;
    private Button _resumeNewGameButton = null!;

    public int SlotRowCount => SaveService.SlotCount;

    public bool ResumePromptOpen => _resumeOverlay.Visible;

    public string AutoSummary => _autoInfo.Text;

    public bool AutoLoadEnabled => !_autoLoadButton.Disabled;

    public string SlotSummary(int index) => _slotInfos[index].Text;

    public bool SlotSaveEnabled(int index) => !_slotSaves[index].Disabled;

    public bool SlotLoadEnabled(int index) => !_slotLoads[index].Disabled;

    public bool SlotDeleteEnabled(int index) => !_slotDeletes[index].Disabled;

    private void ReadySlots()
    {
        for (int i = 0; i < SaveService.SlotCount; i++)
        {
            int index = i;
            string row = "SystemOverlay/SystemPanel/SystemVBox/SlotGrid/Slot" + (i + 1);
            _slotInfos[i] = GetNode<Label>(row + "Info");
            _slotSaves[i] = GetNode<Button>(row + "Save");
            _slotLoads[i] = GetNode<Button>(row + "Load");
            _slotDeletes[i] = GetNode<Button>(row + "Delete");
            _slotSaves[i].Pressed += () => PressSaveSlot(index);
            _slotLoads[i].Pressed += () => PressLoadSlot(index);
            _slotDeletes[i].Pressed += () => PressDeleteSlot(index);
        }

        _autoInfo = GetNode<Label>("SystemOverlay/SystemPanel/SystemVBox/AutoRow/AutoInfo");
        _autoLoadButton = GetNode<Button>(
            "SystemOverlay/SystemPanel/SystemVBox/AutoRow/AutoLoadButton");
        _autoLoadButton.Pressed += PressAutoLoad;

        _resumeOverlay = GetNode<Control>("ResumeOverlay");
        _resumeTitle = GetNode<Label>("ResumeOverlay/ResumePanel/ResumeVBox/ResumeTitle");
        _resumeInfo = GetNode<Label>("ResumeOverlay/ResumePanel/ResumeVBox/ResumeInfo");
        _resumeContinueButton = GetNode<Button>(
            "ResumeOverlay/ResumePanel/ResumeVBox/ResumeButtons/ContinueButton");
        _resumeNewGameButton = GetNode<Button>(
            "ResumeOverlay/ResumePanel/ResumeVBox/ResumeButtons/NewGameButton");
        _resumeContinueButton.Pressed +=
            () => EmitSignal(SignalName.ResumeAutoSaveRequested);
        _resumeNewGameButton.Pressed +=
            () => EmitSignal(SignalName.ResumeNewGameRequested);
        _resumeOverlay.Visible = false;
    }

    /// <summary>
    /// 回填三行槽位与自动档的状态。Main 负责读 SaveService 并拼好两行文案；
    /// Hud 不碰文件、不解析存档，只按 hasSave 控制读取/删除按钮。
    /// </summary>
    public void RefreshSlots(
        IReadOnlyList<string> summaries,
        IReadOnlyList<bool> hasSave,
        string autoSummary,
        bool hasAuto)
    {
        for (int i = 0; i < SaveService.SlotCount; i++)
        {
            bool has = i < hasSave.Count && hasSave[i];
            _slotInfos[i].Text = i < summaries.Count ? summaries[i] : "槽位\n空档";
            _slotSaves[i].Disabled = false;
            _slotLoads[i].Disabled = !has;
            _slotDeletes[i].Disabled = !has;
        }

        _autoInfo.Text = autoSummary ?? string.Empty;
        _autoLoadButton.Disabled = !hasAuto;
        _systemInfo.Text = autoSummary ?? string.Empty;
    }

    public void ShowResumePrompt(string info)
    {
        _resumeInfo.Text = info ?? string.Empty;
        _resumeOverlay.Visible = true;
    }

    public void CloseResumePrompt() => _resumeOverlay.Visible = false;

    public void PressSaveSlot(int index)
    {
        if (index < 0 || index >= SaveService.SlotCount)
        {
            return;
        }

        EmitSignal(SignalName.SaveSlotRequested, SaveService.SlotName(index));
    }

    public void PressLoadSlot(int index)
    {
        if (index < 0 || index >= SaveService.SlotCount || _slotLoads[index].Disabled)
        {
            return;
        }

        EmitSignal(SignalName.LoadSlotRequested, SaveService.SlotName(index));
    }

    public void PressDeleteSlot(int index)
    {
        if (index < 0 || index >= SaveService.SlotCount || _slotDeletes[index].Disabled)
        {
            return;
        }

        EmitSignal(SignalName.DeleteSlotRequested, SaveService.SlotName(index));
    }

    public void PressAutoLoad()
    {
        if (!_autoLoadButton.Disabled)
        {
            EmitSignal(SignalName.AutoLoadRequested);
        }
    }

    public void PressResumeContinue() => EmitSignal(SignalName.ResumeAutoSaveRequested);

    public void PressResumeNewGame() => EmitSignal(SignalName.ResumeNewGameRequested);

    /// <summary>槽位区字号固定 24：两行元数据必须在 60px 行高内、不挤爆 660 宽面板。</summary>
    private void ApplySlotTheme(Color text)
    {
        foreach (Label label in _slotInfos)
        {
            label.AddThemeColorOverride("font_color", text);
            label.AddThemeFontSizeOverride("font_size", 24);
        }

        foreach (string titlePath in new[]
        {
            "SystemOverlay/SystemPanel/SystemVBox/SaveTitle",
            "SystemOverlay/SystemPanel/SystemVBox/AudioTitle",
        })
        {
            GetNode<Label>(titlePath).AddThemeColorOverride("font_color", text);
        }

        _autoInfo.AddThemeColorOverride("font_color", text);
        _autoInfo.AddThemeFontSizeOverride("font_size", 24);
        _resumeTitle.AddThemeColorOverride("font_color", text);
        _resumeTitle.AddThemeFontSizeOverride("font_size", 48);
        _resumeInfo.AddThemeColorOverride("font_color", text);
        _resumeInfo.AddThemeFontSizeOverride("font_size", 26);
    }
}
