using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Game.Assets;
using Funfun.Game.Sim;
using Funfun.Game.World;
using Godot;


namespace Funfun.Game.UI;

public partial class Hud : Control
{
    public void OpenWarehouse() => SetMode(BottomMode.Warehouse);

    public void OpenSeeds() => SetMode(BottomMode.Seed);

    public void OpenActions() => SetMode(BottomMode.Action);

    /// <summary>打开动物商店；与信息面板互斥，先收起当前选中详情。</summary>
    public void OpenShop()
    {
        CancelBuildMode();
        CloseItems();
        _infoPanel.Clear();
        _skillShopPanel.ClosePanel();
        CloseBible();
        CloseWorkers();
        CloseGathering();
        CloseVehicles();
        CloseGrowth();
        CloseTown();
        CloseTours();
        CloseContests();
        CloseLog();
        _shopPanel.OpenPanel();
    }

    public void CloseShop() => _shopPanel.ClosePanel();

    public void RefreshShop() => _shopPanel.Refresh();

    private void OnShopMenuPressed()
    {
        // 商店入口挂在系统面板里：先关掉模态层，再由 Main 打开底部商店。
        CloseSystemPanel();
        EmitSignal(SignalName.ShopRequested);
    }

    /// <summary>打开系统面板并刷新槽位元数据；面板打开期间挡住底层点击。</summary>
    public void OpenSystemPanel(string info)
    {
        CancelBuildMode();
        CloseItems();
        CloseShop();
        CloseRequests();
        CloseSkillShop();
        CloseBible();
        CloseWorkers();
        CloseGathering();
        CloseVehicles();
        CloseGrowth();
        CloseTown();
        CloseTours();
        CloseContests();
        CloseLog();
        SetSystemInfo(info);
        _systemOverlay.Visible = true;
    }

    public void CloseSystemPanel() => _systemOverlay.Visible = false;

    public void SetSystemInfo(string info) => _systemInfo.Text = info ?? string.Empty;

    /// <summary>读档替换模拟实例前调用：清掉选中与飘字，避免把旧世界的差额飘到新世界上。</summary>
    public void PrepareRebind()
    {
        CloseResumePrompt();
        CancelBuildMode();
        _lastGold = long.MinValue;
        _notices.Clear();
        _noticeCurrent = string.Empty;
        _noticeTimer = 0f;
        _noticeLabel.Text = string.Empty;
        CloseItems();
        CloseShop();
        CloseRequests();
        CloseSkillShop();
        CloseBible();
        CloseWorkers();
        CloseGathering();
        CloseVehicles();
        CloseGrowth();
        CloseTown();
        CloseTours();
        CloseContests();
        CloseLog();
        CloseStory();
        CloseMods();
        ClearSelection();
    }

    public string CurrentCropId => _currentCropId;

    public string SelectedWarehouseCropId => _warehouse.SelectedCropId;

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey key || !key.Pressed || key.Echo)
        {
            return;
        }

        // 续档提示是启动时最高层模态：Esc 等同「开始新游戏」。
        if (_resumeOverlay.Visible)
        {
            if (key.Keycode == Key.Escape)
            {
                EmitSignal(SignalName.ResumeNewGameRequested);
            }

            return;
        }

        // 天气/季节详情是顶栏浮层：Esc 只关它，不穿透到选中或暂停。
        if (_weatherPanel.IsOpen && key.Keycode == Key.Escape)
        {
            CloseWeatherDetail();
            return;
        }

        // 剧情弹窗盖在系统面板之上：Esc 先关它。
        if (_storyPanel.IsOpen && key.Keycode == Key.Escape)
        {
            CloseStory();
            return;
        }

        // mod 面板是独立模态层：Esc 只关它。
        if (ModsOpen && key.Keycode == Key.Escape)
        {
            CloseMods();
            return;
        }

        // 系统面板是模态层：Esc 只关面板，不会穿透去取消选中或暂停。
        if (_systemOverlay.Visible)
        {
            if (key.Keycode == Key.Escape)
            {
                CloseSystemPanel();
            }

            return;
        }

        if (_skillShopPanel.Visible && key.Keycode == Key.Escape)
        {
            CloseSkillShop();
            return;
        }

        // 条目详情盖在图鉴面板之上：Esc 先关浮层，图鉴保持打开。
        if (BibleDetailOpen && key.Keycode == Key.Escape)
        {
            CloseBibleDetail();
            return;
        }

        if (_biblePanel.Visible && key.Keycode == Key.Escape)
        {
            CloseBible();
            return;
        }

        if (_logPanel.Visible && key.Keycode == Key.Escape)
        {
            CloseLog();
            return;
        }

        if (_requestPanel.Visible && key.Keycode == Key.Escape)
        {
            CloseRequests();
            return;
        }

        if (_workerPanel.Visible && key.Keycode == Key.Escape)
        {
            CloseWorkers();
            return;
        }

        if (_gatherPanel.Visible && key.Keycode == Key.Escape)
        {
            CloseGathering();
            return;
        }

        if (_vehiclePanel.Visible && key.Keycode == Key.Escape)
        {
            CloseVehicles();
            return;
        }

        if (_growthPanel.Visible && key.Keycode == Key.Escape)
        {
            CloseGrowth();
            return;
        }

        if (_townPanel.Visible && key.Keycode == Key.Escape)
        {
            CloseTown();
            return;
        }

        if (_tourPanel.Visible && key.Keycode == Key.Escape)
        {
            CloseTours();
            return;
        }

        if (_contestPanel.Visible && key.Keycode == Key.Escape)
        {
            CloseContests();
            return;
        }

        if (_shopPanel.Visible && key.Keycode == Key.Escape)
        {
            CloseShop();
            return;
        }

        // 建造放置模式：Esc 只退出放置，不再穿透去取消世界选中。
        if (BuildModeActive && key.Keycode == Key.Escape)
        {
            CancelBuildMode();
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
        // 离开建造 tab 就结束放置模式：高亮不能留在世界层，避免点了别的面板还以为是建造。
        if (_mode == BottomMode.Build && mode != BottomMode.Build)
        {
            _buildPanel.Cancel();
        }

        _mode = mode;
        // 底部面板与委托/技能商店/图鉴互斥：切 tab 时先收起底部浮层。
        _requestPanel.ClosePanel();
        _skillShopPanel.ClosePanel();
        CloseBible();
        _logPanel.ClosePanel();
        CloseGathering();
        CloseVehicles();
        CloseGrowth();
        CloseTown();
        CloseTours();
        CloseContests();
        _actionRow.Visible = mode == BottomMode.Action;
        _warehouse.Visible = mode == BottomMode.Warehouse;
        _seedPanel.Visible = mode == BottomMode.Seed;
        _itemPanel.Visible = mode == BottomMode.Items;
        _buildPanel.Visible = mode == BottomMode.Build;
        _actionTab.ButtonPressed = mode == BottomMode.Action;
        _warehouseTab.ButtonPressed = mode == BottomMode.Warehouse;
        _seedTab.ButtonPressed = mode == BottomMode.Seed;
        _itemTab.ButtonPressed = mode == BottomMode.Items;
        _buildTab.ButtonPressed = mode == BottomMode.Build;
        ApplyBuildPanelHeight();

        if (mode == BottomMode.Warehouse)
        {
            _warehouse.Refresh();
        }
        else if (mode == BottomMode.Items)
        {
            _itemPanel.SetTargetPlot(_selectedPlot);
            _itemPanel.Refresh();
        }
        else if (mode == BottomMode.Build)
        {
            _buildPanel.Refresh();
        }
    }

    /// <summary>仓库子面板入口：Main/smoke 只通过 Hud 调，不直接摸子节点。</summary>
    public void RefreshWarehouse() => _warehouse.Refresh();

    public void SelectWarehouseCrop(string cropId) => _warehouse.SelectCrop(cropId);

    public void SellSelected(int units) => _warehouse.SellSelected(units);

    public int SelectedWarehouseStock() => _warehouse.SelectedStock();

    public int SelectedWarehouseQuantity => _warehouse.SelectedQuantity;

    public string WarehouseQuantityText => _warehouse.QuantityText;

    public void SetWarehouseQuantity(int units) => _warehouse.SetQuantity(units);

    public void PressWarehouseSell() => _warehouse.PressSell();

    public void PressWarehouseQuantityOne() => _warehouse.PressQuantityOne();

    public void PressWarehouseQuantityTen() => _warehouse.PressQuantityTen();

    public void PressWarehouseQuantityAll() => _warehouse.PressQuantityAll();

    public void OpenWeatherDetail() => _weatherPanel.Open();

    public void CloseWeatherDetail() => _weatherPanel.Close();

    /// <summary>smoke/demo 入口：走与顶栏点击相同的开合逻辑。</summary>
    public void PressWeatherEntry() => _weatherPanel.Toggle();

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
            _goldLabel, _dateLabel, _weatherLabel, _seasonLabel, _orderLabel,
            _seedTitle, _systemTitle, _systemInfo,
        })
        {
            label.AddThemeColorOverride("font_color", text);
        }

        _systemTitle.AddThemeFontSizeOverride("font_size", 36);
        _systemInfo.AddThemeFontSizeOverride("font_size", 24);
        _orderLabel.AddThemeFontSizeOverride("font_size", 26);
        _orderButton.AddThemeFontSizeOverride("font_size", 26);
        ApplySlotTheme(text);

        _noticeLabel.AddThemeColorOverride("font_color", new Color(1f, 0.83f, 0.38f));
        _noticeLabel.AddThemeFontSizeOverride("font_size", 38);

        // 顶栏比底栏多留一圈内边距，Logo 与统计行都不贴边。
        GetNode<PanelContainer>("SafeMargin/VBox/TopBar")
            .AddThemeStyleboxOverride("panel", UiStyles.MakePanelStyle(30, 20, 30, 20));
        foreach (PanelContainer panel in new[]
        {
            _infoPanel,
            _shopPanel,
            _requestPanel,
            _skillShopPanel,
            _biblePanel,
            _logPanel,
            _workerPanel,
            GetNode<PanelContainer>("SafeMargin/VBox/ActionBar"),
        })
        {
            panel.AddThemeStyleboxOverride("panel", UiStyles.MakePanelStyle(24, 16, 24, 16));
        }

        GetNode<PanelContainer>("SystemOverlay/SystemPanel")
            .AddThemeStyleboxOverride("panel", UiStyles.MakePanelStyle(44, 36, 44, 36));
        GetNode<PanelContainer>("ResumeOverlay/ResumePanel")
            .AddThemeStyleboxOverride("panel", UiStyles.MakePanelStyle(44, 36, 44, 36));

        foreach (Button button in new[]
        {
            _speedButton, _pauseButton, _logButton, _storyButton, _menuButton, _plantButton, _waterButton, _harvestButton,
            _sellButton, _currentSeedButton, _orderButton, _actionTab, _warehouseTab, _seedTab, _itemTab, _buildTab,
            _shopButton, _requestButton, _skillShopButton, _bibleButton, _workerButton,
            _closeButton,
        })
        {
            UiStyles.ApplyButtonStyle(button);
        }

        foreach (Button slotButton in _slotSaves)
        {
            UiStyles.ApplyButtonStyle(slotButton);
        }

        foreach (Button slotButton in _slotLoads)
        {
            UiStyles.ApplyButtonStyle(slotButton);
        }

        foreach (Button slotButton in _slotDeletes)
        {
            UiStyles.ApplyButtonStyle(slotButton);
        }

        UiStyles.ApplyButtonStyle(_autoLoadButton);
        UiStyles.ApplyButtonStyle(_resumeContinueButton);
        UiStyles.ApplyButtonStyle(_resumeNewGameButton);

        _actionTab.AddThemeFontSizeOverride("font_size", 26);
        _warehouseTab.AddThemeFontSizeOverride("font_size", 26);
        _seedTab.AddThemeFontSizeOverride("font_size", 26);
        _itemTab.AddThemeFontSizeOverride("font_size", 26);
        _buildTab.AddThemeFontSizeOverride("font_size", 26);
        _infoPanel.ApplyStyles();
        _shopPanel.ApplyStyles();
        _requestPanel.ApplyStyles();
        _skillShopPanel.ApplyStyles();
        _biblePanel.ApplyStyles();
        _logPanel.ApplyStyles();
        ApplyLogBadgeStyle();
        _warehouse.ApplyStyles();
        _itemPanel.ApplyStyles();
        _buildPanel.ApplyStyles();
        _workerPanel.ApplyStyles();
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

    /// <summary>
    /// 信息面板上沿的屏幕 Y：面板固定高度、底边贴在操作栏上方，
    /// 相机据此把选中物抬到面板之上，不让底栏盖住建筑/动物。
    /// </summary>
    public float GetInfoPanelTop()
    {
        Control actionBar = GetNode<Control>("SafeMargin/VBox/ActionBar");
        return Mathf.Max(0f, actionBar.GlobalPosition.Y - InfoPanel.PanelHeight);
    }
}
