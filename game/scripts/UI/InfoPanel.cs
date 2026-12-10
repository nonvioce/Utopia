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

    private Tween? _slideTween;
    private bool _shown;

    private Label _title = null!;
    private Label _state = null!;
    private Label _value = null!;
    private ProgressBar _progress = null!;
    private Button _action = null!;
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

    public override void _Ready()
    {
        _title = GetNode<Label>("InfoVBox/TitleLabel");
        _state = GetNode<Label>("InfoVBox/StateLabel");
        _value = GetNode<Label>("InfoVBox/ValueLabel");
        _progress = GetNode<ProgressBar>("InfoVBox/InfoProgress");
        _action = GetNode<Button>("InfoVBox/InfoActionButton");
        _progress.Visible = false;
        _action.Visible = false;
        Modulate = new Color(1f, 1f, 1f, 0f);
        _action.Pressed += () => EmitSignal(SignalName.ActionRequested, _actionKind);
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
