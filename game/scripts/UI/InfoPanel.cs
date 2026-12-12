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

    private const float SlideDistance = 28f;
    private const float SlideSeconds = 0.15f;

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
        _title = GetNode<Label>("InfoVBox/TitleLabel");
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
        Color text = new(0.97f, 0.91f, 0.79f);
        foreach (Label label in new[] { _title, _state, _value })
        {
            label.AddThemeColorOverride("font_color", text);
        }

        UiStyles.ApplyButtonStyle(_action);
        _action.AddThemeFontSizeOverride("font_size", 28);
        // 地块操作区要塞进 324 高的信息面板：三个标签各降一档字号，按钮保持可点尺寸。
        _title.AddThemeFontSizeOverride("font_size", 30);
        _state.AddThemeFontSizeOverride("font_size", 28);
        _value.AddThemeFontSizeOverride("font_size", 26);
        UiStyles.ApplyButtonStyle(_tillButton);
        UiStyles.ApplyButtonStyle(_fallowButton);
        _tillButton.AddThemeFontSizeOverride("font_size", 26);
        _fallowButton.AddThemeFontSizeOverride("font_size", 26);
        UiStyles.ApplyCompactButtonStyle(_planOption);
        UiStyles.ApplyCompactButtonStyle(_workerOption);
        _planOption.AddThemeFontSizeOverride("font_size", 22);
        _workerOption.AddThemeFontSizeOverride("font_size", 22);
        _progress.AddThemeStyleboxOverride("background", MakeBarStyle(new Color(0.15f, 0.12f, 0.1f, 0.8f)));
        _progress.AddThemeStyleboxOverride("fill", MakeBarStyle(new Color(1f, 0.78f, 0.3f)));
    }

    public void ShowPlot(PlotInfo info)
    {
        if (info.IsEmpty)
        {
            Clear();
            return;
        }

        _mode = Mode.Plot;
        _selectedPlot = info.PlotValue;
        _selectedBuilding = 0;
        _selectedAnimal = 0;
        ShowPanel();
        _progress.Visible = false;
        _action.Visible = false;
        _actionKind = string.Empty;
        _plotOps.Visible = true;
        RefreshPlotOps(info);
        _title.Text = $"地块 ({info.X},{info.Y}) · {info.CropName}";
        if (!info.HasCrop)
        {
            _state.Text = info.Fallowed ? "空地 · 撂荒" : "空地 · 可播种";
            _value.Text = "选择作物后点「播种」";
            return;
        }

        string mature = info.Mature ? " · 已成熟" : string.Empty;
        _state.Text = $"阶段 {info.Stage + 1}/{info.StageCount}{mature} · 水分 {info.Water}";
        _value.Text = $"预计 {info.HarvestUnits} 单位 · 约 {info.SellValue} 金";
    }

    /// <summary>建筑模式：名称、状态、加工进度与「开工」按钮。</summary>
    public void ShowBuilding(BuildingInfo info)
    {
        if (info.IsEmpty)
        {
            Clear();
            return;
        }

        _mode = Mode.Building;
        _selectedPlot = 0;
        _selectedBuilding = info.BuildingValue;
        _selectedAnimal = 0;
        _plotOps.Visible = false;
        ShowPanel();
        _title.Text = $"建筑 · {info.BuildingName} ({info.X},{info.Y}) {info.WidthCells}×{info.HeightCells}";
        _progress.Visible = info.HasRecipe;
        _progress.Value = info.Progress * 100f;

        if (!info.HasRecipe)
        {
            _state.Text = "暂无可执行配方";
            _value.Text = "这栋建筑不提供加工配方";
            _actionKind = string.Empty;
            _action.Visible = false;
            return;
        }

        string percent = Mathf.RoundToInt(info.Progress * 100f) + "%";
        _state.Text = info.IsWorking
            ? $"加工中 · {info.RecipeName} · {percent}"
            : $"空闲 · 可开工 {info.RecipeName}";
        _value.Text = $"原料 {info.InputSummary} → {info.OutputName}×{info.OutputUnits}";
        _actionKind = "factory";
        _action.Visible = true;
        // 加工中不再显示「可开工」语义：文案切成加工中并禁用，进度条只表达进度。
        _action.Text = info.IsWorking ? "加工中…" : "开工";
        _action.Disabled = info.IsWorking
            || _host is null
            || !_host.CanStartFactoryJob(info.RecipeId);
    }

    /// <summary>动物模式：饥饿状态、产出周期与「喂食」按钮。</summary>
    public void ShowAnimal(AnimalInfo info)
    {
        if (info.IsEmpty)
        {
            Clear();
            return;
        }

        _mode = Mode.Animal;
        _selectedPlot = 0;
        _selectedBuilding = 0;
        _selectedAnimal = info.AnimalValue;
        _plotOps.Visible = false;
        ShowPanel();
        _title.Text = $"动物 · {info.AnimalName} ({info.X},{info.Y}) · 存栏 {info.Stock}";
        _progress.Visible = true;
        _progress.Value = info.Progress * 100f;

        if (!info.NeedsFeed)
        {
            _state.Text = "无需喂食";
            _value.Text = $"每 {info.TicksToProduce} tick 产出 {info.ProductName}×{info.YieldUnits}";
        }
        else if (info.Hungry)
        {
            _state.Text = $"饥饿 · 停止产出 · 饥饿 {info.HungryStock}/{info.Stock}";
            _value.Text = $"喂食 {info.FeedName}×{info.FeedUnits}/头 可恢复一次产出";
        }
        else
        {
            _state.Text = $"已喂食 · 剩余 {info.FeedCycles} 次产出 · 饥饿 {info.HungryStock}/{info.Stock}";
            _value.Text = $"下次产出 {info.ProductName}×{info.YieldUnits} · 还需 {info.TicksToProduce} tick";
        }

        // 喂过一轮后 FeedCycles > 0，按钮按状态禁用，避免重复点同一次喂食。
        bool canFeed = _host is not null && _host.CanFeedAnimals(info.AnimalId);
        _actionKind = info.NeedsFeed ? "feed" : string.Empty;
        _action.Text = info.Hungry ? "喂食" : "已喂食";
        _action.Visible = info.NeedsFeed;
        _action.Disabled = !info.Hungry || !canFeed;
    }

    public void Clear()
    {
        _mode = Mode.None;
        _selectedPlot = 0;
        _selectedBuilding = 0;
        _selectedAnimal = 0;
        HidePanel();
        _progress.Visible = false;
        _action.Visible = false;
        _plotOps.Visible = false;
        _actionKind = string.Empty;
    }

    /// <summary>0.15 秒从操作栏后方向上滑入并淡入；重复刷新只更新内容，不重播动画。</summary>
    private void ShowPanel()
    {
        Visible = true;
        if (_shown)
        {
            return;
        }

        _shown = true;
        RestartSlide(-PanelHeight + SlideDistance, 0f, -PanelHeight, 1f);
    }

    /// <summary>0.15 秒下滑淡出，结束后才真正隐藏，语义上的模式已立即清空。</summary>
    private void HidePanel()
    {
        if (!Visible || !_shown)
        {
            Visible = false;
            return;
        }

        _shown = false;
        RestartSlide(Position.Y, Modulate.A, -PanelHeight + SlideDistance, 0f);
    }

    private void RestartSlide(float fromY, float fromAlpha, float toY, float toAlpha)
    {
        _slideTween?.Kill();
        _slideTween = null;
        Position = new Vector2(Position.X, fromY);
        Modulate = new Color(1f, 1f, 1f, fromAlpha);

        _slideTween = CreateTween();
        _slideTween.SetParallel(true);
        _slideTween.TweenProperty(this, "position:y", toY, SlideSeconds)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        _slideTween.TweenProperty(this, "modulate:a", toAlpha, SlideSeconds);
        _slideTween.Chain().TweenCallback(Callable.From(FinishSlide));
    }

    private void FinishSlide()
    {
        _slideTween = null;
        if (_shown)
        {
            Position = new Vector2(Position.X, -PanelHeight);
            Modulate = Colors.White;
            return;
        }

        Visible = false;
        Modulate = new Color(1f, 1f, 1f, 0f);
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

    private int PlanIndexOf(string cropId)
    {
        if (string.IsNullOrEmpty(cropId))
        {
            return 0;
        }

        int i = _planCropIds.IndexOf(cropId);
        return i < 0 ? -1 : i + 1;
    }

    /// <summary>
    /// 刷新地块操作区：复耕/撂荒按钮、计划下拉、指定工人下拉。
    /// 可用性全部来自 SimHost 的 Validate 包装；刷新期间屏蔽 ItemSelected，避免回填选中项时误发命令。
    /// </summary>
    private void RefreshPlotOps(PlotInfo info)
    {
        _refreshing = true;
        _tillButton.Disabled = _host is null || !_host.CanTillPlot(info.PlotValue);
        _fallowButton.Disabled = _host is null || !_host.CanFallowPlot(info.PlotValue);

        _planOption.Clear();
        _planCropIds.Clear();
        _planOption.AddItem("计划：不启用", 0);
        _planOption.SetItemDisabled(
            0,
            _host is null || !_host.CanSetPlotPlan(info.PlotValue, string.Empty, false));
        int selectedPlan = 0;
        if (_host is not null)
        {
            IContentTable<CropDef> crops = _host.Simulation.Content.Crops;
            for (int handle = 0; handle < crops.Count; handle++)
            {
                CropDef definition = crops[handle];
                if (!definition.Plantable)
                {
                    continue;
                }

                int index = _planOption.ItemCount;
                _planOption.AddItem("计划：" + definition.Name, index);
                _planOption.SetItemDisabled(
                    index,
                    !_host.CanSetPlotPlan(info.PlotValue, definition.Id, true));
                _planCropIds.Add(definition.Id);
                if (info.PlanEnabled && info.PlanCropId == definition.Id)
                {
                    selectedPlan = index;
                }
            }

            // 契约允许把计划设成任意已知作物；非可种作物也要能显示出来，否则回填会丢状态。
            if (info.PlanEnabled
                && info.PlanCropId.Length > 0
                && _planCropIds.IndexOf(info.PlanCropId) < 0
                && crops.TryGet(info.PlanCropId, out CropDef? planned, out _)
                && planned is not null)
            {
                int index = _planOption.ItemCount;
                _planOption.AddItem("计划：" + planned.Name, index);
                _planOption.SetItemDisabled(index, true);
                _planCropIds.Add(info.PlanCropId);
                selectedPlan = index;
            }
        }

        _planOption.Disabled = _planCropIds.Count == 0;
        _planOption.Selected = selectedPlan;

        var workerIds = new List<int>();
        if (_host is not null)
        {
            foreach (EntityId entity in _host.Simulation.World.EntitiesWith<Worker>())
            {
                workerIds.Add(entity.Value);
            }
        }

        workerIds.Sort();
        _workerOption.Clear();
        _workerIds.Clear();
        _workerOption.AddItem("工人：不限定", 0);
        _workerOption.SetItemDisabled(
            0,
            _host is null || !_host.CanSetPreferredWorker(info.PlotValue, 0));
        int selectedWorker = 0;
        for (int i = 0; i < workerIds.Count; i++)
        {
            int id = workerIds[i];
            int index = _workerOption.ItemCount;
            _workerOption.AddItem("工人：" + WorkerName(id) + " #" + id, index);
            _workerOption.SetItemDisabled(
                index,
                _host is null || !_host.CanSetPreferredWorker(info.PlotValue, id));
            _workerIds.Add(id);
            if (info.PreferredWorkerId == id)
            {
                selectedWorker = index;
            }
        }

        if (info.PreferredWorkerId != 0 && !workerIds.Contains(info.PreferredWorkerId))
        {
            int index = _workerOption.ItemCount;
            _workerOption.AddItem("工人：已离职 #" + info.PreferredWorkerId, index);
            _workerOption.SetItemDisabled(index, true);
            _workerIds.Add(0);
            selectedWorker = index;
        }

        _workerOption.Disabled = _workerIds.Count == 0;
        _workerOption.Selected = selectedWorker;
        _refreshing = false;
    }

    private string WorkerName(int workerId)
    {
        if (_host is not null
            && _host.Simulation.World.TryGet(new EntityId(workerId), out Worker worker)
            && _host.Simulation.Content.Workers.Contains(worker.WorkerHandle))
        {
            return _host.Simulation.Content.Workers[worker.WorkerHandle].Name;
        }

        return "工人";
    }

    private void OnPlanSelected(long index)
    {
        if (_refreshing)
        {
            return;
        }

        int selected = (int)index;
        if (selected < 0 || selected >= _planOption.ItemCount
            || _planOption.IsItemDisabled(selected))
        {
            return;
        }

        string cropId = selected == 0 ? string.Empty : _planCropIds[selected - 1];
        EmitSignal(SignalName.SetPlotPlanRequested, cropId, selected > 0);
    }

    private void OnWorkerSelected(long index)
    {
        if (_refreshing)
        {
            return;
        }

        int selected = (int)index;
        if (selected < 0 || selected >= _workerOption.ItemCount
            || _workerOption.IsItemDisabled(selected))
        {
            return;
        }

        int workerId = selected == 0 ? 0 : _workerIds[selected - 1];
        if (workerId != 0)
        {
            EmitSignal(SignalName.SetPreferredWorkerRequested, workerId);
        }
        else if (selected == 0)
        {
            EmitSignal(SignalName.SetPreferredWorkerRequested, 0);
        }
    }

    /// <summary>smoke/演示用：走与点击按钮完全相同的信号链路。</summary>
    public void PressAction()
    {
        if (_action.Visible && !_action.Disabled)
        {
            EmitSignal(SignalName.ActionRequested, _actionKind);
        }
    }

    private static StyleBoxFlat MakeBarStyle(Color color)
    {
        return new StyleBoxFlat
        {
            BgColor = color,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
        };
    }
}
