using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的评鉴详情部分：浮层开合与只读字段渲染，不改模拟状态。</summary>
public partial class Hud
{
    private Control _contestDetailOverlay = null!;
    private ContestDetailPanel _contestDetailPanel = null!;
    private ColorRect _contestDetailBackdrop = null!;
    private bool _contestDetailOpen;

    public bool ContestDetailOpen => _contestDetailOpen;

    public string ContestDetailTitle => _contestDetailPanel.TitleText;

    public string ContestDetailKind => _contestDetailPanel.KindText;

    public int ContestDetailRowCount => _contestDetailPanel.RowCount;

    public string ContestDetailRowText(int index) => _contestDetailPanel.RowTextAt(index);

    public bool ContestDetailEnabled(string contestId) =>
        _contestPanel.ContestDetailEnabled(contestId);

    public void PressContestDetail(string contestId) =>
        _contestPanel.PressContestDetail(contestId);

    /// <summary>_Ready 期间取详情浮层节点并接线；只此一处初始化。</summary>
    private void ReadyContestDetail()
    {
        InitDetailOverlay(
            "Contest",
            ref _contestDetailOverlay,
            ref _contestDetailBackdrop,
            ref _contestDetailPanel);
        _contestDetailPanel.CloseRequested += CloseContestDetail;
        _contestDetailBackdrop.GuiInput += OnContestDetailBackdropInput;
        _contestPanel.ContestDetailRequested += OpenContestDetail;
    }

    /// <summary>
    /// 打开评鉴详情：只在评鉴面板已开时可开；定义取 Content.Contests，
    /// 报名/提交状态取 ValidateEnterContest / ValidateSubmitContest，
    /// 找不到内容直接返回，不弹空浮层。
    /// </summary>
    public void OpenContestDetail(string contestId)
    {
        if (!ContestsPanelOpen || _host is null || string.IsNullOrEmpty(contestId))
        {
            return;
        }

        ISimulation simulation = _host.Simulation;
        IContent content = simulation.Content;
        if (!content.Contests.TryGet(contestId, out ContestDef? definition, out _)
            || definition is null)
        {
            return;
        }

        string cropName = CropNameOrId(content, definition.Crop);
        CommandResult enter = _host.ValidateEnterContest(definition.Id);
        CommandResult submit = _host.ValidateSubmitContest(definition.Id);
        bool canEnter = enter.IsSuccess;
        string enterError = canEnter ? string.Empty : CommandErrorText.Describe(enter);
        bool canSubmit = submit.IsSuccess;
        string submitError = canSubmit ? string.Empty : CommandErrorText.Describe(submit);
        DetailRow[] rows = ContestDetailText.Rows(
            definition,
            cropName,
            canEnter,
            enterError,
            canSubmit,
            submitError);

        _contestDetailPanel.Show(
            definition.Name ?? string.Empty,
            ContestDetailText.KindText,
            rows);
        ShowDetailOverlay(_contestDetailOverlay, _contestDetailPanel, ref _contestDetailOpen);
    }

    /// <summary>关闭详情浮层与遮罩；评鉴面板保持原样。</summary>
    public void CloseContestDetail() =>
        HideDetailOverlay(_contestDetailOverlay, _contestDetailPanel, ref _contestDetailOpen);

    /// <summary>smoke/演示用：走与点击「关闭」按钮相同的信号链路。</summary>
    public void PressContestDetailClose() => _contestDetailPanel.PressClose();

    /// <summary>smoke/演示用：走与点击遮罩相同的处理函数。</summary>
    public void PressContestDetailBackdrop() =>
        OnContestDetailBackdropInput(BackdropClickEvent());

    /// <summary>点遮罩关闭；鼠标左键与触屏都接受，不处理滚动或移动。</summary>
    private void OnContestDetailBackdropInput(InputEvent @event) =>
        HandleDetailBackdrop(@event, CloseContestDetail);
}
