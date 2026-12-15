using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的采集部分：系统菜单入口、面板开合、采集意图转发与只读详情浮层。</summary>
public partial class Hud
{
    private GatherPanel _gatherPanel = null!;
    private Button _gatherButton = null!;
    private Control _gatherDetailOverlay = null!;
    private GatherDetailPanel _gatherDetailPanel = null!;
    private ColorRect _gatherDetailBackdrop = null!;
    private bool _gatherDetailOpen;

    [Signal]
    public delegate void GatherRequestedEventHandler();

    [Signal]
    public delegate void GatherNodeRequestedEventHandler(string nodeId);

    public bool GatherPanelOpen => _gatherPanel.Visible;

    public int GatherRowCount => _gatherPanel.RowCount;

    public string GatherRowText(string nodeId) => _gatherPanel.RowText(nodeId);

    public bool GatherEnabled(string nodeId) => _gatherPanel.GatherEnabled(nodeId);

    public bool GatherDetailEnabled(string nodeId) => _gatherPanel.GatherDetailEnabled(nodeId);

    public bool GatherDetailOpen => _gatherDetailOpen;

    public string GatherDetailTitle => _gatherDetailPanel.TitleText;

    public string GatherDetailKind => _gatherDetailPanel.KindText;

    public int GatherDetailRowCount => _gatherDetailPanel.RowCount;

    public string GatherDetailRowText(int index) => _gatherDetailPanel.RowTextAt(index);

    public void PressGather(string nodeId) => _gatherPanel.PressGather(nodeId);

    public void PressGatherDetail(string nodeId) => _gatherPanel.PressGatherDetail(nodeId);

    public void BindGather(SimHost host) => _gatherPanel.Bind(host);

    /// <summary>_Ready 期间取详情浮层节点并接线；只此一处初始化。</summary>
    private void ReadyGatherDetail()
    {
        _gatherDetailOverlay = GetNode<Control>("GatherDetailOverlay");
        _gatherDetailBackdrop = GetNode<ColorRect>("GatherDetailOverlay/GatherDetailBackdrop");
        _gatherDetailPanel = GetNode<GatherDetailPanel>("GatherDetailOverlay/GatherDetailPanel");
        _gatherDetailOverlay.Visible = false;
        _gatherDetailOpen = false;
        _gatherDetailPanel.Hide();
        _gatherDetailPanel.ApplyStyles();
        _gatherDetailPanel.CloseRequested += CloseGatherDetail;
        _gatherDetailBackdrop.GuiInput += OnGatherDetailBackdropInput;
        _gatherPanel.GatherDetailRequested += OpenGatherDetail;
    }

    public void OpenGathering()
    {
        CloseGatherDetail();
        CloseRecipeDetail();
        CloseBuildDetail();
        CloseCropDetail();
        CancelBuildMode();
        CloseItems();
        _infoPanel.Clear();
        CloseShop();
        CloseRequests();
        CloseSkillShop();
        CloseBible();
        CloseWorkers();
        CloseVehicles();
        CloseGrowth();
        CloseTown();
        CloseTours();
        CloseContests();
        CloseLog();
        HidePlotTag();
        _gatherPanel.OpenPanel();
    }

    public void CloseGathering()
    {
        CloseGatherDetail();
        _gatherPanel.ClosePanel();
    }

    public void RefreshGathering() => _gatherPanel.Refresh();

    /// <summary>
    /// 打开采集点详情：只在采集面板已开时可开；可用性/错误码取 ValidateGather，
    /// 剩余次数与再生 tick 取 Rules.Production，找不到内容直接返回，不弹空浮层。
    /// </summary>
    public void OpenGatherDetail(string nodeId)
    {
        if (!GatherPanelOpen || _host is null || string.IsNullOrEmpty(nodeId))
        {
            return;
        }

        ISimulation simulation = _host.Simulation;
        IContent content = simulation.Content;
        if (!content.GatheringNodes.TryGet(
                nodeId,
                out GatheringNodeDef? definition,
                out int handle)
            || definition is null)
        {
            return;
        }

        CommandResult check = _host.ValidateGather(definition.Id);
        bool canGather = check.IsSuccess;
        bool seasonClosed = check.Error == CommandError.SeasonClosed;
        int remaining = simulation.Rules.Production.NodeRemaining(handle);
        long ticksUntilRegrow = check.Error == CommandError.NodeNotReady
            ? simulation.Rules.Production.NodeTicksUntilRegrow(handle)
            : -1;
        string errorText = !check.IsSuccess
            && !seasonClosed
            && check.Error != CommandError.NodeNotReady
            ? CommandErrorText.Describe(check)
            : string.Empty;
        string cropName = string.Empty;
        if (!string.IsNullOrEmpty(definition.Crop)
            && content.Crops.TryGet(definition.Crop, out CropDef? crop, out _)
            && crop is not null)
        {
            cropName = crop.Name ?? string.Empty;
        }

        string cropText = GatherDetailText.CropText(definition.Crop, cropName);
        string seasonsText = GatherDetailText.SeasonsText(
            definition.Seasons,
            content.Calendar.Seasons);
        GatherDetailText.DetailRow[] rows = GatherDetailText.Rows(
            definition,
            cropText,
            seasonsText,
            canGather,
            remaining,
            seasonClosed,
            ticksUntilRegrow,
            errorText);

        bool first = !_gatherDetailOpen;
        _gatherDetailOpen = true;
        _gatherDetailPanel.Show(definition, rows);
        _gatherDetailOverlay.Visible = true;
        if (first)
        {
            UiMotionHost.For(_gatherDetailOverlay).ShowOverlay(
                _gatherDetailOverlay,
                _gatherDetailPanel);
        }
    }

    /// <summary>关闭详情浮层与遮罩；采集面板保持原样。</summary>
    public void CloseGatherDetail()
    {
        if (!_gatherDetailOpen && !_gatherDetailOverlay.Visible)
        {
            return;
        }

        _gatherDetailOpen = false;
        if (_gatherDetailOverlay.Visible)
        {
            UiMotionHost.For(_gatherDetailOverlay).HideOverlay(
                _gatherDetailOverlay,
                _gatherDetailPanel,
                () =>
                {
                    _gatherDetailPanel.Hide();
                    _gatherDetailOverlay.Visible = false;
                });
            return;
        }

        _gatherDetailPanel.Hide();
        _gatherDetailOverlay.Visible = false;
    }

    /// <summary>smoke/演示用：走与点击「关闭」按钮相同的信号链路。</summary>
    public void PressGatherDetailClose() => _gatherDetailPanel.PressClose();

    /// <summary>smoke/演示用：走与点击遮罩相同的处理函数。</summary>
    public void PressGatherDetailBackdrop() =>
        OnGatherDetailBackdropInput(new InputEventMouseButton
        {
            Pressed = true,
            ButtonIndex = MouseButton.Left,
        });

    /// <summary>点遮罩关闭；鼠标左键与触屏都接受，不处理滚动或移动。</summary>
    private void OnGatherDetailBackdropInput(InputEvent @event)
    {
        if ((@event is InputEventMouseButton mouse
                && mouse.Pressed
                && mouse.ButtonIndex == MouseButton.Left)
            || (@event is InputEventScreenTouch touch && touch.Pressed))
        {
            CloseGatherDetail();
        }
    }

    private void OnGatherMenuPressed()
    {
        // 采集入口挂在系统面板里：先关模态层，再由 Main 打开采集面板。
        CloseSystemPanel();
        EmitSignal(SignalName.GatherRequested);
    }
}
