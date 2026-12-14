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
    private Control _resumePanel = null!;
    private Label _resumeTitle = null!;
    private Label _resumeInfo = null!;
    private Button _resumeContinueButton = null!;
    private Button _resumeNewGameButton = null!;
    private bool _resumeOpen;
    private Control _deleteConfirmOverlay = null!;
    private ColorRect _deleteConfirmBackdrop = null!;
    private PanelContainer _deleteConfirmPanel = null!;
    private Label _deleteConfirmTitle = null!;
    private Label _deleteConfirmInfo = null!;
    private Button _deleteConfirmCancelButton = null!;
    private Button _deleteConfirmDeleteButton = null!;
    private bool _deleteConfirmOpen;
    private int _deleteConfirmIndex = -1;

    public int SlotRowCount => SaveService.SlotCount;

    public bool ResumePromptOpen => _resumeOpen;

    public bool DeleteConfirmOpen => _deleteConfirmOpen;

    public int DeleteConfirmSlotIndex => _deleteConfirmIndex;

    public string DeleteConfirmTitle => _deleteConfirmTitle?.Text ?? string.Empty;

    public string DeleteConfirmInfo => _deleteConfirmInfo?.Text ?? string.Empty;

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
        _resumePanel = GetNode<Control>("ResumeOverlay/ResumePanel");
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
        _resumeOpen = false;

        _deleteConfirmOverlay = GetNode<Control>("DeleteConfirmOverlay");
        _deleteConfirmBackdrop = GetNode<ColorRect>("DeleteConfirmOverlay/DeleteConfirmBackdrop");
        _deleteConfirmPanel = GetNode<PanelContainer>("DeleteConfirmOverlay/DeleteConfirmPanel");
        _deleteConfirmTitle = GetNode<Label>(
            "DeleteConfirmOverlay/DeleteConfirmPanel/DeleteConfirmVBox/DeleteConfirmTitle");
        _deleteConfirmInfo = GetNode<Label>(
            "DeleteConfirmOverlay/DeleteConfirmPanel/DeleteConfirmVBox/DeleteConfirmInfo");
        _deleteConfirmCancelButton = GetNode<Button>(
            "DeleteConfirmOverlay/DeleteConfirmPanel/DeleteConfirmVBox/DeleteConfirmButtons/CancelButton");
        _deleteConfirmDeleteButton = GetNode<Button>(
            "DeleteConfirmOverlay/DeleteConfirmPanel/DeleteConfirmVBox/DeleteConfirmButtons/DeleteButton");
        _deleteConfirmCancelButton.Pressed += CancelDeleteConfirm;
        _deleteConfirmDeleteButton.Pressed += PressConfirmDelete;
        _deleteConfirmBackdrop.GuiInput += OnDeleteConfirmBackdropInput;
        _deleteConfirmOverlay.Visible = false;
        _deleteConfirmOpen = false;
        _deleteConfirmIndex = -1;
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

        if (_deleteConfirmOpen
            && (_deleteConfirmIndex < 0
                || _deleteConfirmIndex >= SaveService.SlotCount
                || _deleteConfirmIndex >= hasSave.Count
                || !hasSave[_deleteConfirmIndex]))
        {
            CancelDeleteConfirm();
        }
    }

    public void ShowResumePrompt(string info)
    {
        _resumeInfo.Text = info ?? string.Empty;
        if (_resumeOpen)
        {
            return;
        }

        _resumeOpen = true;
        UiMotionHost.For(_resumeOverlay).ShowOverlay(_resumeOverlay, _resumePanel);
    }

    public void CloseResumePrompt()
    {
        if (!_resumeOpen && !_resumeOverlay.Visible)
        {
            return;
        }

        _resumeOpen = false;
        if (_resumeOverlay.Visible)
        {
            UiMotionHost.For(_resumeOverlay).HideOverlay(_resumeOverlay, _resumePanel);
            return;
        }

        _resumeOverlay.Visible = false;
    }

    public void PressSaveSlot(int index)
    {
        if (index < 0 || index >= SaveService.SlotCount)
        {
            return;
        }

        CancelDeleteConfirm();
        EmitSignal(SignalName.SaveSlotRequested, SaveService.SlotName(index));
    }

    public void PressLoadSlot(int index)
    {
        if (index < 0 || index >= SaveService.SlotCount || _slotLoads[index].Disabled)
        {
            return;
        }

        CancelDeleteConfirm();
        EmitSignal(SignalName.LoadSlotRequested, SaveService.SlotName(index));
    }

    /// <summary>
    /// 首点只进入确认态，不发 DeleteSlotRequested；确认浮层里再点「删除」才真正删除。
    /// 已打开时再点别的槽位只切换目标并刷新标题，不把两个槽位的确认混在一起。
    /// </summary>
    public void PressDeleteSlot(int index)
    {
        if (index < 0 || index >= SaveService.SlotCount || _slotDeletes[index].Disabled)
        {
            return;
        }

        if (_deleteConfirmOpen)
        {
            if (index == _deleteConfirmIndex)
            {
                return;
            }

            _deleteConfirmIndex = index;
            UpdateDeleteConfirmText();
            return;
        }

        OpenDeleteConfirm(index);
    }

    /// <summary>smoke/演示用：走与确认按钮相同的公开入口，确认后发出删除信号。</summary>
    public void PressConfirmDelete()
    {
        if (!_deleteConfirmOpen
            || _deleteConfirmIndex < 0
            || _deleteConfirmIndex >= SaveService.SlotCount
            || _slotDeletes[_deleteConfirmIndex].Disabled)
        {
            return;
        }

        string slot = SaveService.SlotName(_deleteConfirmIndex);
        CancelDeleteConfirm();
        EmitSignal(SignalName.DeleteSlotRequested, slot);
    }

    /// <summary>smoke/演示用：与点击「取消」按钮相同的取消路径。</summary>
    public void PressCancelDelete() => CancelDeleteConfirm();

    /// <summary>取消确认：不打文件、不发删除信号、不刷新槽位。</summary>
    public void CancelDeleteConfirm()
    {
        if (!_deleteConfirmOpen && !_deleteConfirmOverlay.Visible)
        {
            _deleteConfirmIndex = -1;
            return;
        }

        _deleteConfirmOpen = false;
        _deleteConfirmIndex = -1;
        if (_deleteConfirmOverlay.Visible)
        {
            UiMotionHost.For(_deleteConfirmOverlay).HideOverlay(
                _deleteConfirmOverlay,
                _deleteConfirmPanel,
                () => _deleteConfirmOverlay.Visible = false);
            return;
        }

        _deleteConfirmOverlay.Visible = false;
    }

    /// <summary>smoke/演示用：走与点击遮罩相同的取消路径。</summary>
    public void PressDeleteConfirmBackdrop() =>
        OnDeleteConfirmBackdropInput(new InputEventMouseButton
        {
            Pressed = true,
            ButtonIndex = MouseButton.Left,
        });

    public void PressAutoLoad()
    {
        if (!_autoLoadButton.Disabled)
        {
            CancelDeleteConfirm();
            EmitSignal(SignalName.AutoLoadRequested);
        }
    }

    private void OpenDeleteConfirm(int index)
    {
        _deleteConfirmIndex = index;
        _deleteConfirmOpen = true;
        UpdateDeleteConfirmText();
        _deleteConfirmOverlay.Visible = true;
        UiMotionHost.For(_deleteConfirmOverlay).ShowOverlay(
            _deleteConfirmOverlay,
            _deleteConfirmPanel);
    }

    private void UpdateDeleteConfirmText()
    {
        string slot = SaveService.SlotName(_deleteConfirmIndex);
        _deleteConfirmTitle.Text = "删除" + SaveService.SlotLabel(slot) + "？";
        _deleteConfirmInfo.Text = "删除后不可恢复";
    }

    private void OnDeleteConfirmBackdropInput(InputEvent @event)
    {
        if ((@event is InputEventMouseButton mouse
                && mouse.Pressed
                && mouse.ButtonIndex == MouseButton.Left)
            || (@event is InputEventScreenTouch touch && touch.Pressed))
        {
            CancelDeleteConfirm();
        }
    }

    public void PressResumeContinue() => EmitSignal(SignalName.ResumeAutoSaveRequested);

    public void PressResumeNewGame() => EmitSignal(SignalName.ResumeNewGameRequested);

    /// <summary>槽位区字号固定 24：两行元数据必须在 60px 行高内、不挤爆 660 宽面板。</summary>
    private void ApplySlotTheme()
    {
        foreach (Label label in _slotInfos)
        {
            UiStyles.ApplyLabel(label, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        }

        // 音频分组标题由 ReadyAudio 切 Gold（SectionTitle 语义），这里不要覆盖成 Ink。
        UiStyles.ApplyLabel(
            GetNode<Label>("SystemOverlay/SystemPanel/SystemVBox/SaveTitle"),
            UiStyles.LabelTier.Caption,
            UiStyles.LabelRole.Ink);

        UiStyles.ApplyLabel(_autoInfo, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_resumeTitle, UiStyles.LabelTier.Heading, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_resumeInfo, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_deleteConfirmTitle, UiStyles.LabelTier.Heading, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_deleteConfirmInfo, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
    }
}
