using System.Collections.Generic;
using Funfun.Game.Assets;
using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 工人面板：上半区按 <c>Content.Workers</c> 列出可雇模板与价格，下半区按当前 <see cref="Worker"/>
/// 实体列出在岗工人（模板名/状态/力量/装备）。所有按钮可用性走 SimHost 的 Validate 包装，
/// 点按钮只发信号，不直接执行命令、不改工人状态。
/// </summary>
public partial class WorkerPanel : PanelContainer
{
    /// <summary>与信息面板/商店同一停靠位：固定高度，不挤压底部操作栏。</summary>
    public const float PanelHeight = 324f;

    [Signal]
    public delegate void HireRequestedEventHandler(string workerId);

    [Signal]
    public delegate void DetailRequestedEventHandler(string workerId);

    [Signal]
    public delegate void EntityDetailRequestedEventHandler(int workerId);

    [Signal]
    public delegate void FireRequestedEventHandler(int workerId);

    [Signal]
    public delegate void BuyEquipmentRequestedEventHandler(int workerId, string equipmentId);

    [Signal]
    public delegate void LocateRequestedEventHandler(int workerId);

    [Signal]
    public delegate void CloseRequestedEventHandler();

    [Signal]
    public delegate void NextStepRequestedEventHandler(string target);

    private sealed class HireRow
    {
        public string WorkerId = string.Empty;
        public Label Info = null!;
        public Button Detail = null!;
        public Button Hire = null!;
    }

    private sealed class WorkerRow
    {
        public int WorkerId;
        public Label Info = null!;
        public Button Detail = null!;
        public OptionButton Equip = null!;
        public Button Fire = null!;
        public readonly List<string> EquipmentIds = new();
    }

    private readonly List<HireRow> _hireRows = new();
    private readonly List<WorkerRow> _workerRows = new();
    private readonly List<int> _workerIds = new();
    private Label _title = null!;
    private Label _goldLabel = null!;
    private Label _hireTitle = null!;
    private Label _workerTitle = null!;
    private VBoxContainer _hireBox = null!;
    private VBoxContainer _workerBox = null!;
    private ScrollContainer _scroll = null!;
    private EmptyState _hireEmpty = null!;
    private EmptyState _workerEmpty = null!;
    private Label _guidance = null!;
    private Button _closeButton = null!;
    private Tween? _slideTween;
    private bool _shown;
    private bool _refreshing;
    private SimHost? _host;
    private long _gold;

    public int HireRowCount => _hireRows.Count;

    public int WorkerRowCount => _workerRows.Count;

    public override void _Ready()
    {
        _title = GetNode<Label>("WorkerVBox/HeaderRow/WorkerTitle");
        _goldLabel = GetNode<Label>("WorkerVBox/HeaderRow/WorkerGoldLabel");
        _closeButton = GetNode<Button>("WorkerVBox/HeaderRow/WorkerCloseButton");
        _hireTitle = GetNode<Label>("WorkerVBox/WorkerScroll/WorkerRows/HireTitle");
        _workerTitle = GetNode<Label>("WorkerVBox/WorkerScroll/WorkerRows/WorkerListTitle");
        _hireBox = GetNode<VBoxContainer>("WorkerVBox/WorkerScroll/WorkerRows/HireList");
        _workerBox = GetNode<VBoxContainer>("WorkerVBox/WorkerScroll/WorkerRows/WorkerList");
        _scroll = GetNode<ScrollContainer>("WorkerVBox/WorkerScroll");
        _guidance = PanelChrome.AddGuidance((VBoxContainer)_title.GetParent().GetParent());
        _hireEmpty = PanelChrome.MakeEmptyState(
            "home",
            "暂无可雇工人",
            "去建造",
            () => EmitSignal(SignalName.NextStepRequested, "build"));
        _hireEmpty.Visible = false;
        _hireBox.AddChild(_hireEmpty);
        _workerEmpty = PanelChrome.MakeEmptyState(
            "home",
            "还没有在岗工人，先在上面雇一位吧",
            "去雇佣",
            () => _scroll.ScrollVertical = 0);
        _workerEmpty.Visible = false;
        _workerBox.AddChild(_workerEmpty);
        Modulate = new Color(1f, 1f, 1f, 0f);
        _closeButton.Pressed += () => EmitSignal(SignalName.CloseRequested);
    }

    public void Bind(SimHost host)
    {
        _host = host;
        BuildHireRows();
        RebuildWorkerRows();
        ApplyStyles();
        Refresh();
        ApplyStyles();
    }

    public void SetGold(long gold)
    {
        _gold = gold;
        _goldLabel.Text = "金币 " + gold;
    }

    /// <summary>刷新住房、金币、雇佣按钮与在岗工人行；工人集合变化时才重建行。</summary>
    public void Refresh()
    {
        // 面板关闭时不做行重建：解雇/再雇会在同一帧内改变工人实体 id，
        // 隐藏状态下重建会不断 QueueFree 旧行并实例化新行，长跑里堆积待释放节点。
        if (_host is null || (!Visible && !_shown))
        {
            return;
        }

        _goldLabel.Text = "金币 " + _gold;
        int used = _host.Simulation.Rules.Workers.HousingUsed();
        int capacity = _host.Simulation.Rules.Workers.HousingCapacity();
        _title.Text = "工人 · 住房 " + used + "/" + capacity;

        IContent content = _host.Simulation.Content;
        string guidance = string.Empty;
        for (int i = 0; i < _hireRows.Count; i++)
        {
            HireRow row = _hireRows[i];
            if (!content.Workers.TryGet(row.WorkerId, out WorkerDef? definition, out _)
                || definition is null)
            {
                row.Info.Text = "—";
                row.Hire.Disabled = true;
                continue;
            }

            row.Info.Text = definition.Name
                + (definition.IsRobot ? " · 机器人" : string.Empty)
                + " · 力量 " + definition.Power
                + " · " + definition.HireCost + " 金";
            CommandResult check = _host.ValidateHireWorker(definition.Id);
            row.Hire.Disabled = !check.IsSuccess;
            if (!check.IsSuccess
                && guidance.Length == 0
                && CommandErrorText.NeedsGuidance(check.Error))
            {
                guidance = check.Error == CommandError.HousingFull
                    ? "住房已满，先建造住宅再雇佣"
                    : CommandErrorText.Guidance(check);
            }
        }

        var ids = new List<int>();
        foreach (EntityId entity in _host.Simulation.World.EntitiesWith<Worker>())
        {
            ids.Add(entity.Value);
        }

        ids.Sort();
        if (!SameIds(ids))
        {
            _workerIds.Clear();
            _workerIds.AddRange(ids);
            RebuildWorkerRows();
        }

        for (int i = 0; i < _workerRows.Count; i++)
        {
            UpdateWorkerRow(_workerRows[i], content);
        }

        _hireEmpty.Visible = _hireRows.Count == 0;
        _workerEmpty.Visible = _workerIds.Count == 0 && _hireRows.Count > 0;
        PanelChrome.SetGuidance(_guidance, guidance);
    }

    public string GuidanceText => _guidance.Text;

    public bool GuidanceVisible => _guidance.Visible;

    public bool HireEnabled(string workerId)
    {
        for (int i = 0; i < _hireRows.Count; i++)
        {
            if (_hireRows[i].WorkerId == workerId)
            {
                return !_hireRows[i].Hire.Disabled;
            }
        }

        return false;
    }

    public void PressHire(string workerId) => EmitSignal(SignalName.HireRequested, workerId);

    public bool WorkerDetailEnabled(string workerId) => true;

    public void PressDetail(string workerId) =>
        EmitSignal(SignalName.DetailRequested, workerId);

    public void PressEntityDetail(int workerId) =>
        EmitSignal(SignalName.EntityDetailRequested, workerId);

    public bool FireEnabled(int workerId) => FindWorkerRow(workerId)?.Fire.Disabled == false;

    public void PressFire(int workerId) => EmitSignal(SignalName.FireRequested, workerId);

    public void PressEquip(int workerId, string equipmentId) =>
        EmitSignal(SignalName.BuyEquipmentRequested, workerId, equipmentId);

    public void PressPortrait(int workerId) => EmitSignal(SignalName.LocateRequested, workerId);

    public string RowName(int workerId) => FindWorkerRow(workerId)?.Info.Text ?? string.Empty;

    public string RowStatus(int workerId) => StatusText(workerId);

    public string RowEquipment(int workerId)
    {
        WorkerRow? row = FindWorkerRow(workerId);
        if (row is null || _host is null || workerId == 0)
        {
            return string.Empty;
        }

        if (!_host.Simulation.World.TryGet(new EntityId(workerId), out Worker worker)
            || worker.EquipmentHandle < 0
            || !_host.Simulation.Content.Equipment.Contains(worker.EquipmentHandle))
        {
            return "无装备";
        }

        return _host.Simulation.Content.Equipment[worker.EquipmentHandle].Name;
    }

    /// <summary>0.15 秒从操作栏后方向上滑入并淡入；已打开时只刷新内容。</summary>
    public void OpenPanel()
    {
        if (_shown)
        {
            Refresh();
            return;
        }

        PanelChrome.Open(this, ref _slideTween, PanelHeight, ref _shown);
        Refresh();
    }

    public void ClosePanel()
    {
        if (!Visible || !_shown)
        {
            Visible = false;
            return;
        }

        PanelChrome.Close(this, ref _slideTween, PanelHeight, ref _shown);
    }

    public void ApplyStyles()
    {
        UiStyles.ApplyLabel(_title, UiStyles.LabelTier.Body, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_goldLabel, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_hireTitle, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_workerTitle, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);
        UiStyles.ApplyCloseButton(_closeButton);

        for (int i = 0; i < _hireRows.Count; i++)
        {
            ApplyCompactLabel(_hireRows[i].Info, 20);
            UiStyles.ApplyCompactButtonStyle(_hireRows[i].Detail);
            UiStyles.ApplyCompactButtonStyle(_hireRows[i].Hire);
        }

        for (int i = 0; i < _workerRows.Count; i++)
        {
            ApplyCompactLabel(_workerRows[i].Info, 20);
            UiStyles.ApplyCompactButtonStyle(_workerRows[i].Detail);
            UiStyles.ApplyCompactButtonStyle(_workerRows[i].Fire);
        }
    }


}
