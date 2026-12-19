using System.Collections.Generic;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Sim;
using Funfun.Game.World;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 世界信息条：地块 / 建筑 / 动物三种互斥模式。
/// 只读 World/Rules 并显示按钮可用性（Validate），实际命令由 Hud 转发给 Main。
/// </summary>
public partial class InfoPanel : PanelContainer
{
    private enum Mode
    {
        None,
        Plot,
        Building,
        Animal,
    }

    /// <summary>固定面板高度（设计像素）：底栏上方停靠，不随内容伸缩挤压操作栏。</summary>
    public const float PanelHeight = 324f;

    [Signal]
    public delegate void ActionRequestedEventHandler(string action);

    [Signal]
    public delegate void TillPlotRequestedEventHandler();

    [Signal]
    public delegate void FallowPlotRequestedEventHandler();

    [Signal]
    public delegate void SetPlotPlanRequestedEventHandler(string cropId, bool enabled);

    [Signal]
    public delegate void SetPreferredWorkerRequestedEventHandler(int workerId);

    private Tween? _slideTween;
    private bool _shown;
    private bool _refreshing;

    private Label _title = null!;
    private Label _statusTag = null!;
    private Label _state = null!;
    private Label _value = null!;
    private ProgressBar _progress = null!;
    private Button _action = null!;
    private Control _plotOps = null!;
    private Button _tillButton = null!;
    private Button _fallowButton = null!;
    private OptionButton _planOption = null!;
    private OptionButton _workerOption = null!;
    private readonly List<string> _planCropIds = new();
    private readonly List<int> _workerIds = new();
    private SimHost? _host;
    private WorldRoot? _world;
    private Mode _mode;
    private string _actionKind = string.Empty;
    private int _selectedPlot;
    private int _selectedBuilding;
    private int _selectedAnimal;

    public bool PlotOpen => _mode == Mode.Plot && Visible;

    public bool BuildingOpen => _mode == Mode.Building && Visible;

    public bool AnimalOpen => _mode == Mode.Animal && Visible;

    public bool ProgressVisible => _progress.Visible;

    /// <summary>进度条当前值（0..100）；smoke 用来看百分比是否与契约换算一致。</summary>
    public double ProgressValue => _progress.Value;

    public bool StatusTagVisible => _statusTag.Visible;

    public string StatusTagText => _statusTag.Visible ? _statusTag.Text : string.Empty;

    /// <summary>标签主题变体名；smoke 断言状态语义色走主题而不是散装颜色。</summary>
    public string StatusTagVariation => _statusTag.ThemeTypeVariation;

    public string StateText => _state.Text;

    public string ValueText => _value.Text;

    public bool ActionVisible => _action.Visible;

    public bool ActionDisabled => _action.Disabled;

    public string ActionText => _action.Text;

    /// <summary>地块操作区是否可见（仅地块模式）。</summary>
    public bool PlotOpsVisible => _plotOps.Visible;

    public bool TillEnabled => _plotOps.Visible && !_tillButton.Disabled;

    public bool FallowEnabled => _plotOps.Visible && !_fallowButton.Disabled;

    public bool PlanOpsEnabled => _plotOps.Visible && !_planOption.Disabled;

    public bool WorkerOpsEnabled => _plotOps.Visible && !_workerOption.Disabled;

    public int PlanItemCount => _planOption.ItemCount;

    public int WorkerItemCount => _workerOption.ItemCount;

    public string SelectedPlanCropId
    {
        get
        {
            int index = _planOption.Selected;
            return index > 0 && index <= _planCropIds.Count ? _planCropIds[index - 1] : string.Empty;
        }
    }

    public override void _Ready()
    {
        _title = GetNode<Label>("InfoVBox/TitleRow/TitleLabel");
        _statusTag = GetNode<Label>("InfoVBox/TitleRow/StatusTag");
        _state = GetNode<Label>("InfoVBox/StateLabel");
        _value = GetNode<Label>("InfoVBox/ValueLabel");
        _progress = GetNode<ProgressBar>("InfoVBox/InfoProgress");
        _action = GetNode<Button>("InfoVBox/InfoActionButton");
        _plotOps = GetNode<Control>("InfoVBox/PlotOps");
        _tillButton = GetNode<Button>("InfoVBox/PlotOps/PlotButtonRow/TillButton");
        _fallowButton = GetNode<Button>("InfoVBox/PlotOps/PlotButtonRow/FallowButton");
        _planOption = GetNode<OptionButton>("InfoVBox/PlotOps/PlotOptionRow/PlanOption");
        _workerOption = GetNode<OptionButton>("InfoVBox/PlotOps/PlotOptionRow/WorkerOption");
        _progress.Visible = false;
        _action.Visible = false;
        _plotOps.Visible = false;
        HideStatusTag();
        Modulate = new Color(1f, 1f, 1f, 0f);
        _action.Pressed += () => EmitSignal(SignalName.ActionRequested, _actionKind);
        _tillButton.Pressed += () => PressTill();
        _fallowButton.Pressed += () => PressFallow();
        _planOption.ItemSelected += OnPlanSelected;
        _workerOption.ItemSelected += OnWorkerSelected;
    }

    public void Bind(SimHost host, WorldRoot world)
    {
        _host = host;
        _world = world;
    }

    /// <summary>HUD 主题统一入口：字体、颜色、按钮与进度条样式。</summary>
    public void ApplyStyles()
    {
        // 地块操作区要塞进 324 高的信息面板：标题/状态用正文 28，数值用 24。
        UiStyles.ApplyLabel(_title, UiStyles.LabelTier.Body, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_state, UiStyles.LabelTier.Body, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_value, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        UiStyles.ApplyTag(_statusTag, UiStyles.TagTone.Muted);
        UiStyles.ApplyEllipsis(_title);
        UiStyles.ApplyEllipsis(_state);
        UiStyles.ApplyEllipsis(_value);
        UiStyles.ApplyDenseButtonStyle(_action);
        UiStyles.ApplyDenseButtonStyle(_tillButton);
        UiStyles.ApplyDenseButtonStyle(_fallowButton);
        UiStyles.ApplyCompactButtonStyle(_planOption);
        UiStyles.ApplyCompactButtonStyle(_workerOption);
        _progress.ThemeTypeVariation = "KitProgress";
    }


    /// <summary>0.15 秒从操作栏后方向上滑入并淡入；重复刷新只更新内容，不重播动画。</summary>
    private void ShowPanel()
    {
        Visible = true;
        if (_shown)
        {
            return;
        }

        PanelChrome.Open(this, ref _slideTween, PanelHeight, ref _shown);
    }

    /// <summary>0.15 秒下滑淡出，结束后才真正隐藏，语义上的模式已立即清空。</summary>
    private void HidePanel()
    {
        if (!Visible || !_shown)
        {
            Visible = false;
            return;
        }

        PanelChrome.Close(this, ref _slideTween, PanelHeight, ref _shown);
    }


    /// <summary>每 10 tick 按当前模式重新读取 World；面板打开不改变相机 Fit。</summary>
    public void OnTicked()
    {
        if (_world is null)
        {
            return;
        }

        // 下拉展开时不要重建选项，否则每 10 tick 的只读对账会把弹层关掉。
        if (_plotOps.Visible
            && (_planOption.GetPopup().Visible || _workerOption.GetPopup().Visible))
        {
            return;
        }

        switch (_mode)
        {
            case Mode.Plot when _selectedPlot != 0:
                ShowPlot(_world.GetPlotInfo(_selectedPlot));
                break;

            case Mode.Building when _selectedBuilding != 0:
                ShowBuilding(_world.GetBuildingInfo(_selectedBuilding));
                break;

            case Mode.Animal when _selectedAnimal != 0:
                ShowAnimal(_world.GetAnimalInfo(_selectedAnimal));
                break;
        }
    }

    /// <summary>smoke/演示用：与点按钮同一条信号链路；按钮 disabled 时什么也不做。</summary>
    public void PressTill()
    {
        if (TillEnabled)
        {
            EmitSignal(SignalName.TillPlotRequested);
        }
    }

    public void PressFallow()
    {
        if (FallowEnabled)
        {
            EmitSignal(SignalName.FallowPlotRequested);
        }
    }

    /// <summary>选择种植计划：空字符串表示不启用；选项 disabled 时忽略。</summary>
    public void SelectPlan(string cropId)
    {
        if (_host is null)
        {
            return;
        }

        int index = PlanIndexOf(cropId);
        if (index < 0 || index >= _planOption.ItemCount || _planOption.IsItemDisabled(index))
        {
            return;
        }

        _planOption.Selected = index;
        EmitSignal(
            SignalName.SetPlotPlanRequested,
            cropId,
            index > 0);
    }

    public void SelectPreferredWorker(int workerId)
    {
        int index = workerId == 0 ? 0 : _workerIds.IndexOf(workerId) + 1;
        if (index <= 0 || index >= _workerOption.ItemCount
            || _workerOption.IsItemDisabled(index))
        {
            return;
        }

        _workerOption.Selected = index;
        EmitSignal(SignalName.SetPreferredWorkerRequested, workerId);
    }


    /// <summary>smoke/演示用：走与点击按钮完全相同的信号链路。</summary>
    public void PressAction()
    {
        if (_action.Visible && !_action.Disabled)
        {
            EmitSignal(SignalName.ActionRequested, _actionKind);
        }
    }

}
