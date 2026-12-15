using System.Collections.Generic;
using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的委托详情部分：浮层开合与只读字段渲染，不改模拟状态。</summary>
public partial class Hud
{
    private Control _requestDetailOverlay = null!;
    private RequestDetailPanel _requestDetailPanel = null!;
    private ColorRect _requestDetailBackdrop = null!;
    private bool _requestDetailOpen;

    public bool RequestDetailOpen => _requestDetailOpen;

    public string RequestDetailTitle => _requestDetailPanel.TitleText;

    public string RequestDetailKind => _requestDetailPanel.KindText;

    public int RequestDetailRowCount => _requestDetailPanel.RowCount;

    public string RequestDetailRowText(int index) => _requestDetailPanel.RowTextAt(index);

    public bool RequestDetailEnabled(string requestId) =>
        _requestPanel.RequestDetailEnabled(requestId);

    public void PressRequestDetail(string requestId) =>
        _requestPanel.PressRequestDetail(requestId);

    /// <summary>_Ready 期间取详情浮层节点并接线；只此一处初始化。</summary>
    private void ReadyRequestDetail()
    {
        _requestDetailOverlay = GetNode<Control>("RequestDetailOverlay");
        _requestDetailBackdrop = GetNode<ColorRect>(
            "RequestDetailOverlay/RequestDetailBackdrop");
        _requestDetailPanel = GetNode<RequestDetailPanel>(
            "RequestDetailOverlay/RequestDetailPanel");
        _requestDetailOverlay.Visible = false;
        _requestDetailOpen = false;
        _requestDetailPanel.Hide();
        _requestDetailPanel.ApplyStyles();
        _requestDetailPanel.CloseRequested += CloseRequestDetail;
        _requestDetailBackdrop.GuiInput += OnRequestDetailBackdropInput;
        _requestPanel.RequestDetailRequested += OpenRequestDetail;
    }

    /// <summary>
    /// 打开委托详情：只在委托面板已开时可开；定义取 Content.Requests，
    /// 进度/剩余月/完成状态取 Rules.Economy，接单/交付状态取 Validate 包装，
    /// 找不到内容直接返回，不弹空浮层。
    /// </summary>
    public void OpenRequestDetail(string requestId)
    {
        if (!RequestPanelOpen || _host is null || string.IsNullOrEmpty(requestId))
        {
            return;
        }

        ISimulation simulation = _host.Simulation;
        IContent content = simulation.Content;
        if (!content.Requests.TryGet(requestId, out RequestDef? definition, out int handle)
            || definition is null)
        {
            return;
        }

        var requirementLines = new List<string>();
        for (int i = 0; i < definition.Requirements.Count; i++)
        {
            RequestRequirementDef requirement = definition.Requirements[i];
            requirementLines.Add(
                RequestDetailText.RequirementText(
                    CropNameOrId(content, requirement.Crop),
                    requirement.Units));
        }

        int progressPercent = simulation.Rules.Economy.RequestProgressPercent(handle);
        int remainingMonths = simulation.Rules.Economy.RequestRemainingMonths(handle);
        bool completed = simulation.Rules.Economy.IsRequestCompleted(handle);
        CommandResult accept = _host.ValidateAcceptRequest(definition.Id);
        bool canAccept = accept.IsSuccess;
        string acceptError = canAccept ? string.Empty : CommandErrorText.Describe(accept);
        CommandResult deliver = _host.ValidateDeliverRequestAll(definition.Id);
        bool canDeliver = deliver.IsSuccess;
        string deliverError = canDeliver ? string.Empty : CommandErrorText.Describe(deliver);
        RequestDetailText.DetailRow[] rows = RequestDetailText.Rows(
            definition,
            requirementLines,
            progressPercent,
            remainingMonths,
            completed,
            canAccept,
            acceptError,
            canDeliver,
            deliverError);

        bool first = !_requestDetailOpen;
        _requestDetailOpen = true;
        _requestDetailPanel.Show(
            definition.Name ?? string.Empty,
            RequestDetailText.KindText,
            rows);
        _requestDetailOverlay.Visible = true;
        if (first)
        {
            UiMotionHost.For(_requestDetailOverlay).ShowOverlay(
                _requestDetailOverlay,
                _requestDetailPanel);
        }
    }

    /// <summary>关闭详情浮层与遮罩；委托面板保持原样。</summary>
    public void CloseRequestDetail()
    {
        if (!_requestDetailOpen && !_requestDetailOverlay.Visible)
        {
            return;
        }

        _requestDetailOpen = false;
        if (_requestDetailOverlay.Visible)
        {
            UiMotionHost.For(_requestDetailOverlay).HideOverlay(
                _requestDetailOverlay,
                _requestDetailPanel,
                () =>
                {
                    _requestDetailPanel.Hide();
                    _requestDetailOverlay.Visible = false;
                });
            return;
        }

        _requestDetailPanel.Hide();
        _requestDetailOverlay.Visible = false;
    }

    /// <summary>smoke/演示用：走与点击「关闭」按钮相同的信号链路。</summary>
    public void PressRequestDetailClose() => _requestDetailPanel.PressClose();

    /// <summary>smoke/演示用：走与点击遮罩相同的处理函数。</summary>
    public void PressRequestDetailBackdrop() =>
        OnRequestDetailBackdropInput(new InputEventMouseButton
        {
            Pressed = true,
            ButtonIndex = MouseButton.Left,
        });

    /// <summary>点遮罩关闭；鼠标左键与触屏都接受，不处理滚动或移动。</summary>
    private void OnRequestDetailBackdropInput(InputEvent @event)
    {
        if ((@event is InputEventMouseButton mouse
                && mouse.Pressed
                && mouse.ButtonIndex == MouseButton.Left)
            || (@event is InputEventScreenTouch touch && touch.Pressed))
        {
            CloseRequestDetail();
        }
    }
}
