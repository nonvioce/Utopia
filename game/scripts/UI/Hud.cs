using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Game.Assets;
using Funfun.Game.Sim;
using Funfun.Game.World;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// HUD：顶部金币/日期/天气/季节，底部操作/仓库/种子三块可切换面板。
/// 只显示与转发意图；数值取 Rules，可用性取 Validate。
/// </summary>
public partial class Hud : Control
{
    private enum BottomMode
    {
        Action,
        Warehouse,
        Seed,
    }

    [Signal]
    public delegate void ActionRequestedEventHandler(string action);

    [Signal]
    public delegate void SpeedRequestedEventHandler(int speed);

    [Signal]
    public delegate void PauseRequestedEventHandler(bool paused);

    private readonly List<string> _cropIds = new();
    private readonly Queue<string> _notices = new();

    private Label _goldLabel = null!;
    private Label _dateLabel = null!;
    private Label _weatherLabel = null!;
    private Label _seasonLabel = null!;
    private Label _noticeLabel = null!;
    private Label _infoTitle = null!;
    private Label _infoState = null!;
    private Label _infoValue = null!;
    private Label _warehouseTitle = null!;
    private Label _seedTitle = null!;
    private WeatherIcon _weatherIcon = null!;
    private Button _speedButton = null!;
    private Button _pauseButton = null!;
    private Button _plantButton = null!;
    private Button _waterButton = null!;
    private Button _harvestButton = null!;
    private Button _sellButton = null!;
    private Button _currentSeedButton = null!;
    private Button _actionTab = null!;
    private Button _warehouseTab = null!;
    private Button _seedTab = null!;
    private Control _actionRow = null!;
    private Control _warehousePanel = null!;
    private Control _seedPanel = null!;
    private GridContainer _warehouseGrid = null!;
    private GridContainer _seedGrid = null!;
    private PanelContainer _infoPanel = null!;
    private SimHost _host = null!;
    private WorldRoot _world = null!;
    private ButtonGroup _tabGroup = new();
    private BottomMode _mode = BottomMode.Action;
    private int _selectedPlot;
    private int _speed = 1;
    private float _noticeTimer;
    private string _noticeCurrent = string.Empty;
    private int _noticeTotal;
    private long _lastGold = long.MinValue;
    private string _currentCropId = string.Empty;

    public int NoticeQueueLength => _notices.Count;

    public int NoticeTotal => _noticeTotal;

    public string CurrentNotice => _noticeCurrent;

    public bool WarehouseOpen => _warehousePanel.Visible;

    public bool SeedPanelOpen => _seedPanel.Visible;

    public override void _Ready()
    {
        SetProcessUnhandledInput(true);
        _goldLabel = GetNode<Label>("SafeMargin/VBox/TopBar/TopVBox/StatsRow/GoldBox/GoldLabel");
        _dateLabel = GetNode<Label>("SafeMargin/VBox/TopBar/TopVBox/StatsRow/DateLabel");
        _weatherLabel = GetNode<Label>("SafeMargin/VBox/TopBar/TopVBox/StatsRow/WeatherBox/WeatherLabel");
        _weatherIcon = GetNode<WeatherIcon>("SafeMargin/VBox/TopBar/TopVBox/StatsRow/WeatherBox/WeatherIcon");
        _seasonLabel = GetNode<Label>("SafeMargin/VBox/TopBar/TopVBox/StatsRow/SeasonLabel");
        _noticeLabel = GetNode<Label>("SafeMargin/VBox/NoticeLabel");
        _infoPanel = GetNode<PanelContainer>("SafeMargin/VBox/InfoPanel");
        _infoTitle = GetNode<Label>("SafeMargin/VBox/InfoPanel/InfoVBox/TitleLabel");
        _infoState = GetNode<Label>("SafeMargin/VBox/InfoPanel/InfoVBox/StateLabel");
        _infoValue = GetNode<Label>("SafeMargin/VBox/InfoPanel/InfoVBox/ValueLabel");
        _speedButton = GetNode<Button>("SafeMargin/VBox/TopBar/TopVBox/TopRow/SpeedButton");
        _pauseButton = GetNode<Button>("SafeMargin/VBox/TopBar/TopVBox/TopRow/PauseButton");
        _actionRow = GetNode<Control>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ActionRow");
        _warehousePanel = GetNode<Control>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel");
        _seedPanel = GetNode<Control>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/SeedPanel");
        _warehouseGrid = GetNode<GridContainer>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel/WarehouseGrid");
        _seedGrid = GetNode<GridContainer>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/SeedPanel/SeedGrid");
        _warehouseTitle = GetNode<Label>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel/WarehouseTitle");
        _seedTitle = GetNode<Label>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/SeedPanel/SeedTitle");
        _currentSeedButton = GetNode<Button>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ActionRow/CurrentSeedButton");
        _plantButton = GetNode<Button>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ActionRow/PlantButton");
        _waterButton = GetNode<Button>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ActionRow/WaterButton");
        _harvestButton = GetNode<Button>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ActionRow/HarvestButton");
        _sellButton = GetNode<Button>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ActionRow/SellButton");
        _actionTab = GetNode<Button>("SafeMargin/VBox/ActionBar/BottomVBox/TabsRow/ActionTab");
        _warehouseTab = GetNode<Button>("SafeMargin/VBox/ActionBar/BottomVBox/TabsRow/WarehouseTab");
        _seedTab = GetNode<Button>("SafeMargin/VBox/ActionBar/BottomVBox/TabsRow/SeedTab");

        ApplyTheme();
        _infoPanel.Visible = false;
        _warehousePanel.Visible = false;
        _seedPanel.Visible = false;

        _tabGroup.AllowUnpress = false;
        _actionTab.ButtonGroup = _tabGroup;
        _warehouseTab.ButtonGroup = _tabGroup;
        _seedTab.ButtonGroup = _tabGroup;

        _actionTab.Pressed += () => SetMode(BottomMode.Action);
        _warehouseTab.Pressed += () => SetMode(BottomMode.Warehouse);
        _seedTab.Pressed += () => SetMode(BottomMode.Seed);
        _currentSeedButton.Pressed += () => SetMode(BottomMode.Seed);

        _plantButton.Pressed += () => EmitSignal(SignalName.ActionRequested, "plant");
        _waterButton.Pressed += () => EmitSignal(SignalName.ActionRequested, "water");
        _harvestButton.Pressed += () => EmitSignal(SignalName.ActionRequested, "harvest");
        _sellButton.Pressed += () => EmitSignal(SignalName.ActionRequested, "sell");
        _speedButton.Pressed += OnSpeedPressed;
        _pauseButton.Pressed += OnPausePressed;
    }

    public override void _Process(double delta)
    {
        if (_noticeTimer <= 0f)
        {
            return;
        }

        _noticeTimer -= (float)delta;
        if (_noticeTimer <= 0f)
        {
            ShowNextNotice();
        }
    }

    public void Bind(SimHost host, WorldRoot world)
    {
        _host = host;
        _world = world;

        _cropIds.Clear();
        IContentTable<CropDef> crops = host.Simulation.Content.Crops;
        for (int i = 0; i < crops.Count; i++)
        {
            if (crops[i].Plantable)
            {
                _cropIds.Add(crops[i].Id);
            }
        }

        if (_cropIds.Count > 0)
        {
            _currentCropId = _cropIds[0];
        }

        BuildSeedGrid();
        UpdateSeedButton();
        SetSpeed(host.Simulation.Speed);
        SetPaused(host.Simulation.IsPaused);
        SetDate(
            host.Simulation.Date.Year,
            host.Simulation.Date.Month,
            host.Simulation.Date.WeekOfMonth,
            host.Simulation.Date.Hour,
            host.Simulation.Date.Minute);
        UpdateButtons();
    }

    public void SetGold(long gold)
    {
        if (_lastGold != long.MinValue && gold != _lastGold)
        {
            ShowGoldFloat(gold - _lastGold);
        }

        _lastGold = gold;
        _goldLabel.Text = "金币 " + gold;
    }

    public void SetDate(int year, int month, int week, int hour, int minute)
    {
        _dateLabel.Text = $"Y{year + 1} M{month + 1} W{week + 1} {hour:00}:{minute:00}";
        _seasonLabel.Text = SeasonName();
    }

    public void SetWeather(int weatherHandle)
    {
        if (_host is null || weatherHandle < 0 || !_host.Simulation.Content.Weathers.Contains(weatherHandle))
        {
            _weatherLabel.Text = "天气 --";
            _weatherIcon.SetWeather("unknown");
            return;
        }

        WeatherDef definition = _host.Simulation.Content.Weathers[weatherHandle];
        _weatherLabel.Text = "天气 " + definition.Name;
        _weatherIcon.SetWeather(definition.Id);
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
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        _noticeTotal++;
        if (_noticeTimer > 0f)
        {
            _notices.Enqueue(text);
            return;
        }

        ShowNoticeNow(text);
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

        if (_mode == BottomMode.Warehouse && tick % 20 == 0)
        {
            RefreshWarehouse();
        }
    }

    public void OpenWarehouse() => SetMode(BottomMode.Warehouse);

    public void OpenSeeds() => SetMode(BottomMode.Seed);

    public void OpenActions() => SetMode(BottomMode.Action);

    public string CurrentCropId => _currentCropId;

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

    /// <summary>底部三块面板切换：只改可见性，不触发相机 Fit。</summary>
    private void SetMode(BottomMode mode)
    {
        _mode = mode;
        _actionRow.Visible = mode == BottomMode.Action;
        _warehousePanel.Visible = mode == BottomMode.Warehouse;
        _seedPanel.Visible = mode == BottomMode.Seed;
        _actionTab.ButtonPressed = mode == BottomMode.Action;
        _warehouseTab.ButtonPressed = mode == BottomMode.Warehouse;
        _seedTab.ButtonPressed = mode == BottomMode.Seed;

        if (mode == BottomMode.Warehouse)
        {
            RefreshWarehouse();
        }
    }

    private void RefreshWarehouse()
    {
        ClearChildren(_warehouseGrid);
        if (_host is null)
        {
            return;
        }

        IContentTable<CropDef> crops = _host.Simulation.Content.Crops;
        for (int i = 0; i < crops.Count; i++)
        {
            CropDef definition = crops[i];
            int units = _host.Simulation.Rules.Inventory.CountUnits(i);
            _warehouseGrid.AddChild(MakeItemCell(definition, units));
        }
    }

    private Control MakeItemCell(CropDef definition, int units)
    {
        // 固定高度，保证「操作/仓库/种子」三块面板切换时底栏不改变高度。
        var cell = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(108, 108),
            Alignment = BoxContainer.AlignmentMode.Center,
        };

        var icon = new TextureRect
        {
            Texture = ResourceCatalog.Instance.CropIcon(definition),
            CustomMinimumSize = new Vector2(52, 52),
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        };
        cell.AddChild(icon);

        var name = new Label
        {
            Text = definition.Name,
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.Off,
        };
        name.AddThemeFontSizeOverride("font_size", 22);
        cell.AddChild(name);

        var count = new Label
        {
            Text = "×" + units,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        count.AddThemeFontSizeOverride("font_size", 24);
        count.AddThemeColorOverride("font_color", units > 0
            ? new Color(1f, 0.9f, 0.55f)
            : new Color(0.72f, 0.68f, 0.62f));
        cell.AddChild(count);
        return cell;
    }

    private void BuildSeedGrid()
    {
        ClearChildren(_seedGrid);
        if (_host is null)
        {
            return;
        }

        IContentTable<CropDef> crops = _host.Simulation.Content.Crops;
        var group = new ButtonGroup { AllowUnpress = false };
        for (int i = 0; i < crops.Count; i++)
        {
            CropDef definition = crops[i];
            if (!definition.Plantable)
            {
                continue;
            }

            var button = new Button
            {
                Text = definition.Name,
                Icon = ResourceCatalog.Instance.SeedIcon(definition.Id)
                    ?? ResourceCatalog.Instance.CropIcon(definition),
                ExpandIcon = true,
                ToggleMode = true,
                ButtonGroup = group,
                ButtonPressed = definition.Id == _currentCropId,
                CustomMinimumSize = new Vector2(180, 140),
                IconAlignment = HorizontalAlignment.Center,
            };
            string cropId = definition.Id;
            button.Pressed += () => SelectSeed(cropId);
            _seedGrid.AddChild(button);
        }
    }

    private void SelectSeed(string cropId)
    {
        _currentCropId = cropId;
        UpdateSeedButton();
        UpdateButtons();
        SetMode(BottomMode.Action);
    }

    private void UpdateSeedButton()
    {
        if (_host is null || string.IsNullOrEmpty(_currentCropId))
        {
            _currentSeedButton.Text = "种子";
            return;
        }

        if (_host.Simulation.Content.Crops.TryGet(_currentCropId, out CropDef? definition, out _)
            && definition is not null)
        {
            _currentSeedButton.Text = "种子 " + definition.Name;
            _currentSeedButton.Icon = ResourceCatalog.Instance.SeedIcon(definition.Id)
                ?? ResourceCatalog.Instance.CropIcon(definition);
        }
    }

    private void ShowNextNotice()
    {
        if (_notices.Count > 0)
        {
            ShowNoticeNow(_notices.Dequeue());
            return;
        }

        _noticeCurrent = string.Empty;
        _noticeLabel.Text = string.Empty;
    }

    private void ShowNoticeNow(string text)
    {
        _noticeCurrent = text;
        _noticeLabel.Text = text;
        _noticeTimer = 2.2f;
    }

    private void ShowGoldFloat(long delta)
    {
        if (delta == 0)
        {
            return;
        }

        var label = new Label
        {
            Text = (delta > 0 ? "+" : string.Empty) + delta,
            ZIndex = 100,
            MouseFilter = MouseFilterEnum.Ignore,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        label.AddThemeFontSizeOverride("font_size", 40);
        label.AddThemeColorOverride("font_color", delta > 0
            ? new Color(0.55f, 1f, 0.55f)
            : new Color(1f, 0.45f, 0.4f));
        AddChild(label);

        // 金币栏正下方飘落，水平方向与金币对齐，不会盖住右侧日期。
        Vector2 start = _goldLabel.GlobalPosition - GlobalPosition
            + new Vector2(0f, _goldLabel.Size.Y + 2f);
        label.Position = start;
        Tween tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(label, "position", start + new Vector2(0f, 54f), 1.1f);
        tween.TweenProperty(label, "modulate:a", 0f, 1.1f);
        tween.Chain().TweenCallback(Callable.From(label.QueueFree));
    }

    private string SeasonName()
    {
        if (_host is null)
        {
            return "季节 --";
        }

        int season = _host.Simulation.Date.SeasonIndex;
        IReadOnlyList<SeasonDef> seasons = _host.Simulation.Content.Calendar.Seasons;
        if (season < 0 || season >= seasons.Count)
        {
            return "季节 --";
        }

        string name = seasons[season].Name;
        return name.EndsWith("季", System.StringComparison.Ordinal) ? name : name + "季";
    }

    private void UpdateButtons()
    {
        if (_host is null)
        {
            return;
        }

        bool hasPlot = _selectedPlot != 0;
        string cropId = _currentCropId;
        _plantButton.Disabled = !hasPlot || string.IsNullOrEmpty(cropId) || !_host.CanPlant(_selectedPlot, cropId);
        _waterButton.Disabled = !hasPlot || !_host.CanWater(_selectedPlot);
        _harvestButton.Disabled = !hasPlot || !_host.CanHarvest(_selectedPlot);
        _sellButton.Disabled = string.IsNullOrEmpty(cropId) || !_host.CanSell(cropId, 1);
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

    private static void ClearChildren(Node parent)
    {
        foreach (Node child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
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
        // Logo 行固定高度 + 垂直居中：像素字体上下留白不同，不固定会在贴顶时切字。
        title.CustomMinimumSize = new Vector2(0f, 64f);
        title.VerticalAlignment = VerticalAlignment.Center;
        title.AddThemeFontSizeOverride("font_size", 40);
        title.AddThemeColorOverride("font_color", new Color(1f, 0.88f, 0.62f));

        Color text = new(0.97f, 0.91f, 0.79f);
        foreach (Label label in new[]
        {
            _goldLabel, _dateLabel, _weatherLabel, _seasonLabel,
            _infoTitle, _infoState, _infoValue, _warehouseTitle, _seedTitle,
        })
        {
            label.AddThemeColorOverride("font_color", text);
        }

        _noticeLabel.AddThemeColorOverride("font_color", new Color(1f, 0.83f, 0.38f));
        _noticeLabel.AddThemeFontSizeOverride("font_size", 38);

        // 顶栏比底栏多留一圈内边距，Logo 与统计行都不贴边。
        GetNode<PanelContainer>("SafeMargin/VBox/TopBar")
            .AddThemeStyleboxOverride("panel", MakePanelStyle(30, 20, 30, 20));
        foreach (PanelContainer panel in new[]
        {
            _infoPanel,
            GetNode<PanelContainer>("SafeMargin/VBox/ActionBar"),
        })
        {
            panel.AddThemeStyleboxOverride("panel", MakePanelStyle(24, 16, 24, 16));
        }

        foreach (Button button in new[]
        {
            _speedButton, _pauseButton, _plantButton, _waterButton, _harvestButton,
            _sellButton, _currentSeedButton, _actionTab, _warehouseTab, _seedTab,
        })
        {
            ApplyButtonStyle(button);
        }

        _actionTab.AddThemeFontSizeOverride("font_size", 26);
        _warehouseTab.AddThemeFontSizeOverride("font_size", 26);
        _seedTab.AddThemeFontSizeOverride("font_size", 26);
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

    private static StyleBoxTexture MakePanelStyle(
        int left = 24,
        int top = 14,
        int right = 24,
        int bottom = 14)
    {
        return new StyleBoxTexture
        {
            Texture = ResourceCatalog.Instance.Panel,
            TextureMarginLeft = 6,
            TextureMarginTop = 6,
            TextureMarginRight = 6,
            TextureMarginBottom = 6,
            ContentMarginLeft = left,
            ContentMarginTop = top,
            ContentMarginRight = right,
            ContentMarginBottom = bottom,
        };
    }

    private static void ApplyButtonStyle(Button button)
    {
        button.AddThemeFontSizeOverride("font_size", 30);
        button.AddThemeColorOverride("font_color", new Color(0.22f, 0.13f, 0.08f));
        // 禁用态也要能读清：底色别压太暗，文字保持接近实色而不是半透明灰。
        button.AddThemeColorOverride("font_disabled_color", new Color(0.24f, 0.17f, 0.11f, 0.92f));
        button.AddThemeStyleboxOverride("normal", MakeButtonBox(new Color(0.93f, 0.78f, 0.55f)));
        button.AddThemeStyleboxOverride("hover", MakeButtonBox(new Color(1f, 0.86f, 0.62f)));
        button.AddThemeStyleboxOverride("pressed", MakeButtonBox(new Color(0.82f, 0.66f, 0.44f)));
        button.AddThemeStyleboxOverride("disabled", MakeButtonBox(new Color(0.78f, 0.70f, 0.61f)));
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
            ContentMarginLeft = 12,
            ContentMarginTop = 8,
            ContentMarginRight = 12,
            ContentMarginBottom = 8,
        };
    }
}
