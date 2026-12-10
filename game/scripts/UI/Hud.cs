using Funfun.Sim.Content;
using Funfun.Game.Assets;
using Funfun.Game.Sim;
using Funfun.Game.World;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// HUD：金币/日期/天气/速度/暂停、地块信息条与操作按钮。
/// 只显示与转发意图；数值取 Rules，可用性取 Validate。
/// </summary>
public partial class Hud : Control
{
    [Signal]
    public delegate void ActionRequestedEventHandler(string action);

    [Signal]
    public delegate void SpeedRequestedEventHandler(int speed);

    [Signal]
    public delegate void PauseRequestedEventHandler(bool paused);

    private readonly List<string> _cropIds = new();

    private Label _goldLabel = null!;
    private Label _dateLabel = null!;
    private Label _weatherLabel = null!;
    private Label _noticeLabel = null!;
    private Label _infoTitle = null!;
    private Label _infoState = null!;
    private Label _infoValue = null!;
    private Button _speedButton = null!;
    private Button _pauseButton = null!;
    private Button _plantButton = null!;
    private Button _waterButton = null!;
    private Button _harvestButton = null!;
    private Button _sellButton = null!;
    private OptionButton _cropOption = null!;
    private PanelContainer _infoPanel = null!;
    private SimHost _host = null!;
    private WorldRoot _world = null!;
    private int _selectedPlot;
    private int _speed = 1;
    private float _noticeTimer;

    public override void _Ready()
    {
        SetProcessUnhandledInput(true);
        _goldLabel = GetNode<Label>("SafeMargin/VBox/TopBar/TopVBox/StatsRow/GoldLabel");
        _dateLabel = GetNode<Label>("SafeMargin/VBox/TopBar/TopVBox/StatsRow/DateLabel");
        _weatherLabel = GetNode<Label>("SafeMargin/VBox/TopBar/TopVBox/StatsRow/WeatherLabel");
        _noticeLabel = GetNode<Label>("SafeMargin/VBox/NoticeLabel");
        _infoPanel = GetNode<PanelContainer>("SafeMargin/VBox/InfoPanel");
        _infoTitle = GetNode<Label>("SafeMargin/VBox/InfoPanel/InfoVBox/TitleLabel");
        _infoState = GetNode<Label>("SafeMargin/VBox/InfoPanel/InfoVBox/StateLabel");
        _infoValue = GetNode<Label>("SafeMargin/VBox/InfoPanel/InfoVBox/ValueLabel");
        _speedButton = GetNode<Button>("SafeMargin/VBox/TopBar/TopVBox/TopRow/SpeedButton");
        _pauseButton = GetNode<Button>("SafeMargin/VBox/TopBar/TopVBox/TopRow/PauseButton");
        _cropOption = GetNode<OptionButton>("SafeMargin/VBox/ActionBar/ActionRow/CropOption");
        _plantButton = GetNode<Button>("SafeMargin/VBox/ActionBar/ActionRow/PlantButton");
        _waterButton = GetNode<Button>("SafeMargin/VBox/ActionBar/ActionRow/WaterButton");
        _harvestButton = GetNode<Button>("SafeMargin/VBox/ActionBar/ActionRow/HarvestButton");
        _sellButton = GetNode<Button>("SafeMargin/VBox/ActionBar/ActionRow/SellButton");

        ApplyTheme();
        _infoPanel.Visible = false;

        _plantButton.Pressed += () => EmitSignal(SignalName.ActionRequested, "plant");
        _waterButton.Pressed += () => EmitSignal(SignalName.ActionRequested, "water");
        _harvestButton.Pressed += () => EmitSignal(SignalName.ActionRequested, "harvest");
        _sellButton.Pressed += () => EmitSignal(SignalName.ActionRequested, "sell");
        _speedButton.Pressed += OnSpeedPressed;
        _pauseButton.Pressed += OnPausePressed;
    }

    public override void _Process(double delta)
    {
        if (_noticeTimer <= 0)
        {
            return;
        }

        _noticeTimer -= (float)delta;
        if (_noticeTimer <= 0)
        {
            _noticeLabel.Text = string.Empty;
        }
    }

    public void Bind(SimHost host, WorldRoot world)
    {
        _host = host;
        _world = world;

        _cropIds.Clear();
        _cropOption.Clear();
        IContentTable<CropDef> crops = host.Simulation.Content.Crops;
        for (int i = 0; i < crops.Count; i++)
        {
            CropDef definition = crops[i];
            if (!definition.Plantable)
            {
                continue;
            }

            _cropIds.Add(definition.Id);
            _cropOption.AddItem(definition.Name, _cropIds.Count - 1);
        }

        if (_cropOption.ItemCount > 0)
        {
            _cropOption.Selected = 0;
        }

        SetSpeed(host.Simulation.Speed);
        SetPaused(host.Simulation.IsPaused);
        SetGold(host.Simulation.Content.NewGame.Gold);
        UpdateButtons();
    }

    public void SetGold(long gold) => _goldLabel.Text = "金币 " + gold;

    public void SetDate(int year, int month, int week, int hour, int minute) =>
        _dateLabel.Text = $"Y{year + 1} M{month + 1} W{week + 1} {hour:00}:{minute:00}";

    public void SetWeather(int weatherHandle)
    {
        if (_host is null || weatherHandle < 0 || !_host.Simulation.Content.Weathers.Contains(weatherHandle))
        {
            _weatherLabel.Text = "天气 --";
            return;
        }

        _weatherLabel.Text = "天气 " + _host.Simulation.Content.Weathers[weatherHandle].Name;
    }

    public void SetSpeed(int speed)
    {
        _speed = speed;
        _speedButton.Text = "速度 " + speed + "×";
    }

    public void SetPaused(bool paused) => _pauseButton.Text = paused ? "继续" : "暂停";

    public void ShowPlot(PlotInfo info)
    {
        if (info.IsEmpty)
        {
            _selectedPlot = 0;
            _infoPanel.Visible = false;
            UpdateButtons();
            return;
        }

        _selectedPlot = info.PlotValue;
        _infoPanel.Visible = true;
        _infoTitle.Text = $"地块 ({info.X},{info.Y}) · {info.CropName}";
        if (!info.HasCrop)
        {
            _infoState.Text = info.Fallowed ? "空地 · 撂荒" : "空地 · 可播种";
            _infoValue.Text = "选择作物后点「播种」";
        }
        else
        {
            string mature = info.Mature ? " · 已成熟" : string.Empty;
            _infoState.Text = $"阶段 {info.Stage + 1}/{info.StageCount}{mature} · 水分 {info.Water}";
            _infoValue.Text = $"预计 {info.HarvestUnits} 单位 · 约 {info.SellValue} 金";
        }

        UpdateButtons();
    }

    public void ClearSelection()
    {
        _selectedPlot = 0;
        _infoPanel.Visible = false;
        UpdateButtons();
    }

    public void ShowNotice(string text)
    {
        _noticeLabel.Text = text;
        _noticeTimer = 2.4f;
    }

    public void OnTicked(long tick)
    {
        if (tick % 10 != 0)
        {
            return;
        }

        UpdateButtons();
        if (_selectedPlot != 0 && _world is not null)
        {
            ShowPlot(_world.GetPlotInfo(_selectedPlot));
        }
    }

    public string CurrentCropId =>
        _cropIds.Count == 0 ? string.Empty : _cropIds[Mathf.Clamp(_cropOption.Selected, 0, _cropIds.Count - 1)];

    private void UpdateButtons()
    {
        if (_host is null)
        {
            return;
        }

        bool hasPlot = _selectedPlot != 0;
        string cropId = CurrentCropId;
        _plantButton.Disabled = !hasPlot || string.IsNullOrEmpty(cropId) || !_host.CanPlant(_selectedPlot, cropId);
        _waterButton.Disabled = !hasPlot || !_host.CanWater(_selectedPlot);
        _harvestButton.Disabled = !hasPlot || !_host.CanHarvest(_selectedPlot);
        _sellButton.Disabled = string.IsNullOrEmpty(cropId) || !_host.CanSell(cropId, 1);
        _cropOption.Disabled = !hasPlot;
    }

    private void OnSpeedPressed()
    {
        if (_host is null)
        {
            return;
        }

        IReadOnlyList<int> options = _host.SpeedOptions;
        if (options.Count == 0)
        {
            return;
        }

        int index = 0;
        for (int i = 0; i < options.Count; i++)
        {
            if (options[i] == _speed)
            {
                index = i;
                break;
            }
        }

        EmitSignal(SignalName.SpeedRequested, options[(index + 1) % options.Count]);
    }

    private void OnPausePressed()
    {
        if (_host is not null)
        {
            EmitSignal(SignalName.PauseRequested, !_host.Simulation.IsPaused);
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey key || !key.Pressed || key.Echo)
        {
            return;
        }

        switch (key.Keycode)
        {
            case Key.Space:
                OnPausePressed();
                break;

            case Key.Escape:
                EmitSignal(SignalName.ActionRequested, "deselect");
                break;

            case Key.Key1:
            case Key.Key2:
            case Key.Key3:
                SelectSpeedByKey(key.Keycode);
                break;
        }
    }

    private void SelectSpeedByKey(Key code)
    {
        if (_host is null)
        {
            return;
        }

        int index = (int)code - (int)Key.Key1;
        IReadOnlyList<int> options = _host.SpeedOptions;
        if (index >= 0 && index < options.Count)
        {
            EmitSignal(SignalName.SpeedRequested, options[index]);
        }
    }

    private void ApplyTheme()
    {
        // 字体统一走 FunfunTheme.tres（FusionPixel 中文像素字体）。这里只在场景没挂
        // 主题时兜底，绝不回退到 SystemFont —— 系统字体缺中文时截图会变成「囗」。
        if (Theme is null)
        {
            Theme = ResourceCatalog.Instance.UiTheme
                ?? new Theme { DefaultFont = ResourceCatalog.Instance.Font, DefaultFontSize = 32 };
        }

        Label title = GetNode<Label>("SafeMargin/VBox/TopBar/TopVBox/TopRow/TitleLabel");
        title.AddThemeFontSizeOverride("font_size", 44);
        title.AddThemeColorOverride("font_color", new Color(1f, 0.88f, 0.62f));

        Color text = new(0.97f, 0.91f, 0.79f);
        foreach (Label label in new[] { _goldLabel, _dateLabel, _weatherLabel, _infoTitle, _infoState, _infoValue })
        {
            label.AddThemeColorOverride("font_color", text);
        }

        _noticeLabel.AddThemeColorOverride("font_color", new Color(1f, 0.83f, 0.38f));
        _noticeLabel.AddThemeFontSizeOverride("font_size", 38);

        foreach (PanelContainer panel in new[]
        {
            GetNode<PanelContainer>("SafeMargin/VBox/TopBar"),
            _infoPanel,
            GetNode<PanelContainer>("SafeMargin/VBox/ActionBar"),
        })
        {
            panel.AddThemeStyleboxOverride("panel", MakePanelStyle());
        }

        foreach (Button button in new[] { _speedButton, _pauseButton, _plantButton, _waterButton, _harvestButton, _sellButton })
        {
            ApplyButtonStyle(button);
        }

        _cropOption.AddThemeFontSizeOverride("font_size", 30);
    }

    /// <summary>
    /// 顶栏底边 / 底栏上边到屏幕边缘的留白（设计分辨率下的像素）。
    /// 相机据此计算可视区，保证农场不会被 HUD 盖住。
    /// </summary>
    public (float Top, float Bottom) GetSafeBand()
    {
        float viewportHeight = GetViewportRect().Size.Y;
        Control topBar = GetNode<Control>("SafeMargin/VBox/TopBar");
        Control actionBar = GetNode<Control>("SafeMargin/VBox/ActionBar");
        float top = Mathf.Max(0f, topBar.GlobalPosition.Y + topBar.Size.Y);
        float bottom = Mathf.Max(0f, viewportHeight - actionBar.GlobalPosition.Y);
        return (top, bottom);
    }

    private static StyleBoxTexture MakePanelStyle()
    {
        return new StyleBoxTexture
        {
            Texture = ResourceCatalog.Instance.Panel,
            TextureMarginLeft = 6,
            TextureMarginTop = 6,
            TextureMarginRight = 6,
            TextureMarginBottom = 6,
            ContentMarginLeft = 24,
            ContentMarginTop = 14,
            ContentMarginRight = 24,
            ContentMarginBottom = 14,
        };
    }

    private static void ApplyButtonStyle(Button button)
    {
        button.AddThemeFontSizeOverride("font_size", 30);
        button.AddThemeColorOverride("font_color", new Color(0.22f, 0.13f, 0.08f));
        button.AddThemeColorOverride("font_disabled_color", new Color(0.36f, 0.28f, 0.22f, 0.55f));
        button.AddThemeStyleboxOverride("normal", MakeButtonBox(new Color(0.93f, 0.78f, 0.55f)));
        button.AddThemeStyleboxOverride("hover", MakeButtonBox(new Color(1f, 0.86f, 0.62f)));
        button.AddThemeStyleboxOverride("pressed", MakeButtonBox(new Color(0.82f, 0.66f, 0.44f)));
        button.AddThemeStyleboxOverride("disabled", MakeButtonBox(new Color(0.72f, 0.64f, 0.56f, 0.65f)));
    }

    private static StyleBoxFlat MakeButtonBox(Color color)
    {
        return new StyleBoxFlat
        {
            BgColor = color,
            BorderColor = new Color(0.35f, 0.22f, 0.13f),
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 3,
            CornerRadiusTopLeft = 10,
            CornerRadiusTopRight = 10,
            CornerRadiusBottomLeft = 10,
            CornerRadiusBottomRight = 10,
            ContentMarginLeft = 16,
            ContentMarginTop = 10,
            ContentMarginRight = 16,
            ContentMarginBottom = 10,
        };
    }
}
