using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的工人详情部分：浮层开合与只读字段渲染，不改模拟状态。</summary>
public partial class Hud
{
    private Control _workerDetailOverlay = null!;
    private WorkerDetailPanel _workerDetailPanel = null!;
    private ColorRect _workerDetailBackdrop = null!;
    private bool _workerDetailOpen;

    public bool WorkerDetailOpen => _workerDetailOpen;

    public string WorkerDetailTitle => _workerDetailPanel.TitleText;

    public string WorkerDetailKind => _workerDetailPanel.KindText;

    public int WorkerDetailRowCount => _workerDetailPanel.RowCount;

    public string WorkerDetailRowText(int index) => _workerDetailPanel.RowTextAt(index);

    public bool WorkerDetailEnabled(string workerId) =>
        _workerPanel.WorkerDetailEnabled(workerId);

    public void PressWorkerDetail(string workerId) => _workerPanel.PressDetail(workerId);

    public void PressWorkerEntityDetail(int workerId) =>
        _workerPanel.PressEntityDetail(workerId);

    /// <summary>_Ready 期间取详情浮层节点并接线；只此一处初始化。</summary>
    private void ReadyWorkerDetail()
    {
        _workerDetailOverlay = GetNode<Control>("WorkerDetailOverlay");
        _workerDetailBackdrop = GetNode<ColorRect>(
            "WorkerDetailOverlay/WorkerDetailBackdrop");
        _workerDetailPanel = GetNode<WorkerDetailPanel>(
            "WorkerDetailOverlay/WorkerDetailPanel");
        _workerDetailOverlay.Visible = false;
        _workerDetailOpen = false;
        _workerDetailPanel.Hide();
        _workerDetailPanel.ApplyStyles();
        _workerDetailPanel.CloseRequested += CloseWorkerDetail;
        _workerDetailBackdrop.GuiInput += OnWorkerDetailBackdropInput;
        _workerPanel.DetailRequested += OpenWorkerDetail;
        _workerPanel.EntityDetailRequested += OpenWorkerEntityDetail;
    }

    /// <summary>
    /// 打开工人模板详情：只在工人面板已开时可开；定义取 Content.Workers，
    /// 已拥有时的状态取 Worker 组件；找不到内容直接返回。
    /// </summary>
    public void OpenWorkerDetail(string workerId)
    {
        if (!WorkerPanelOpen || _host is null || string.IsNullOrEmpty(workerId))
        {
            return;
        }

        ISimulation simulation = _host.Simulation;
        IContent content = simulation.Content;
        if (!content.Workers.TryGet(workerId, out WorkerDef? definition, out int handle)
            || definition is null)
        {
            return;
        }

        bool owned = false;
        Worker state = default;
        foreach (EntityId candidate in simulation.World.EntitiesWith<Worker>())
        {
            if (simulation.World.TryGet(candidate, out Worker candidateState)
                && candidateState.WorkerHandle == handle)
            {
                owned = true;
                state = candidateState;
                break;
            }
        }

        ShowWorkerDetail(content, definition, owned, state);
    }

    /// <summary>打开在岗工人详情：面板已开且实体与模板句柄都命中才开。</summary>
    public void OpenWorkerEntityDetail(int workerId)
    {
        if (!WorkerPanelOpen || _host is null)
        {
            return;
        }

        ISimulation simulation = _host.Simulation;
        IContent content = simulation.Content;
        if (!simulation.World.TryGet(new EntityId(workerId), out Worker state)
            || !content.Workers.Contains(state.WorkerHandle))
        {
            return;
        }

        WorkerDef definition = content.Workers[state.WorkerHandle];
        ShowWorkerDetail(content, definition, owned: true, state);
    }

    private void ShowWorkerDetail(
        IContent content,
        WorkerDef definition,
        bool owned,
        Worker state)
    {
        string lunchCropName = string.Empty;
        if (!string.IsNullOrEmpty(definition.LunchCrop))
        {
            lunchCropName = content.Crops.TryGet(
                    definition.LunchCrop,
                    out CropDef? crop,
                    out _)
                && crop is not null
                ? crop.Name ?? string.Empty
                : definition.LunchCrop;
        }

        bool hasEquipment = false;
        string equipmentName = string.Empty;
        int equipmentBonusBp = 0;
        if (owned
            && state.EquipmentHandle >= 0
            && content.Equipment.Contains(state.EquipmentHandle))
        {
            EquipmentDef equipment = content.Equipment[state.EquipmentHandle];
            hasEquipment = true;
            equipmentName = equipment.Name ?? string.Empty;
            equipmentBonusBp = state.WorkBonusBp;
        }

        WorkerDetailText.DetailRow[] rows = WorkerDetailText.Rows(
            definition,
            lunchCropName,
            owned,
            power: owned ? state.Power : 0,
            brain: owned ? state.Brain : 0,
            satisfaction: owned ? state.Satisfaction : 0,
            stamina: owned ? state.Stamina : 0,
            staminaMax: owned ? state.StaminaMax : 0,
            activity: owned ? state.Activity : WorkerActivity.Idle,
            task: owned ? state.Task : WorkKind.None,
            gridX: owned ? state.GridX : -1,
            gridY: owned ? state.GridY : -1,
            plotValue: owned ? state.Plot.Value : 0,
            hasEquipment: hasEquipment,
            equipmentName: equipmentName,
            equipmentBonusBp: equipmentBonusBp);

        bool first = !_workerDetailOpen;
        _workerDetailOpen = true;
        _workerDetailPanel.Show(
            definition.Name ?? string.Empty,
            WorkerDetailText.KindText,
            rows);
        _workerDetailOverlay.Visible = true;
        if (first)
        {
            UiMotionHost.For(_workerDetailOverlay).ShowOverlay(
                _workerDetailOverlay,
                _workerDetailPanel);
        }
    }

    /// <summary>关闭详情浮层与遮罩；工人面板保持原样。</summary>
    public void CloseWorkerDetail()
    {
        if (!_workerDetailOpen && !_workerDetailOverlay.Visible)
        {
            return;
        }

        _workerDetailOpen = false;
        if (_workerDetailOverlay.Visible)
        {
            UiMotionHost.For(_workerDetailOverlay).HideOverlay(
                _workerDetailOverlay,
                _workerDetailPanel,
                () =>
                {
                    _workerDetailPanel.Hide();
                    _workerDetailOverlay.Visible = false;
                });
            return;
        }

        _workerDetailPanel.Hide();
        _workerDetailOverlay.Visible = false;
    }

    /// <summary>smoke/演示用：走与点击「关闭」按钮相同的信号链路。</summary>
    public void PressWorkerDetailClose() => _workerDetailPanel.PressClose();

    /// <summary>smoke/演示用：走与点击遮罩相同的处理函数。</summary>
    public void PressWorkerDetailBackdrop() =>
        OnWorkerDetailBackdropInput(new InputEventMouseButton
        {
            Pressed = true,
            ButtonIndex = MouseButton.Left,
        });

    /// <summary>点遮罩关闭；鼠标左键与触屏都接受，不处理滚动或移动。</summary>
    private void OnWorkerDetailBackdropInput(InputEvent @event)
    {
        if ((@event is InputEventMouseButton mouse
                && mouse.Pressed
                && mouse.ButtonIndex == MouseButton.Left)
            || (@event is InputEventScreenTouch touch && touch.Pressed))
        {
            CloseWorkerDetail();
        }
    }
}
