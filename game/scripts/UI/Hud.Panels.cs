using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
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
        ApplyBottomLayout();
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

    public void CloseShop()
    {
        CloseAnimalDetail();
        _shopPanel.ClosePanel();
    }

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
        CancelDeleteConfirm();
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
        bool first = !_systemOpen;
        _systemOpen = true;
        _systemOverlay.Visible = true;
        if (first)
        {
            UiMotionHost.For(_systemOverlay).ShowOverlay(_systemOverlay, _systemPanel);
        }

        RefreshOpportunities();
    }

    public void CloseSystemPanel()
    {
        CancelDeleteConfirm();
        if (!_systemOpen && !_systemOverlay.Visible)
        {
            return;
        }

        _systemOpen = false;
        if (_systemOverlay.Visible)
        {
            UiMotionHost.For(_systemOverlay).HideOverlay(_systemOverlay, _systemPanel);
            return;
        }

        _systemOverlay.Visible = false;
    }

    public void SetSystemInfo(string info) => _systemInfo.Text = info ?? string.Empty;

    /// <summary>读档替换模拟实例前调用：清掉选中与飘字，避免把旧世界的差额飘到新世界上。</summary>
    public void PrepareRebind()
    {
        CloseResumePrompt();
        CancelBuildMode();
        _lastGold = long.MinValue;
        _goldTween?.Kill();
        _goldTween = null;
        _goldShown = 0;
        _notices.Clear();
        _noticeCurrent = string.Empty;
        _noticeCurrentKind = ToastKind.Info;
        _noticeTimer = 0f;
        _noticeLabel.ResetToast();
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
        CancelOnboarding();
        ClearSelection();
    }

    public string CurrentCropId => _currentCropId;

    public int SeedCellCount => _seedGrid.GetChildCount();

    public int SeedGridColumns => _seedGrid.Columns;

    public string SeedTitleText => _seedTitle.Text;

    public string CurrentSeedButtonText => _currentSeedButton.Text;

    public Button? SeedCellButton(string cropId) =>
        _seedCells.TryGetValue(cropId, out (TouchTarget Button, Label Sub) cell) ? cell.Button : null;

    public string SeedCellSubText(string cropId) =>
        _seedCells.TryGetValue(cropId, out (TouchTarget Button, Label Sub) cell) ? cell.Sub.Text : string.Empty;

    public string SeedCellTooltip(string cropId) =>
        _seedCells.TryGetValue(cropId, out (TouchTarget Button, Label Sub) cell)
            ? cell.Button.TooltipText
            : string.Empty;

    public bool SeedCellDisabled(string cropId) =>
        _seedCells.TryGetValue(cropId, out (TouchTarget Button, Label Sub) cell) && cell.Button.Disabled;

    public string SelectedWarehouseCropId => _warehouse.SelectedCropId;

    /// <summary>
    /// 唯一「返回」层级判定：Android 返回键与桌面 Esc 共用。
    /// 返回 true 表示消费并关掉某一层（或取消选中）；false 表示当前没有层可关。
    /// </summary>
    public bool TryHandleBack()
    {
        // 续档提示是启动时最高层模态：返回与 Esc 都等同「开始新游戏」。
        if (_resumeOverlay.Visible)
        {
            EmitSignal(SignalName.ResumeNewGameRequested);
            return true;
        }

        // 天气/季节详情是顶栏浮层：只关它，不穿透到选中或暂停。
        if (_weatherPanel.IsOpen)
        {
            CloseWeatherDetail();
            return true;
        }

        // 剧情弹窗盖在系统面板之上：先关它。
        if (_storyPanel.IsOpen)
        {
            CloseStory();
            return true;
        }

        // mod 面板是独立模态层：只关它。
        if (ModsOpen)
        {
            CloseMods();
            return true;
        }

        // 帮助浮层是独立模态层：只关它，不穿透到选中或底栏。
        if (HelpOpen)
        {
            CloseHelp();
            return true;
        }

        // 删档确认叠在系统面板之上：先取消确认，系统面板保持打开。
        if (_deleteConfirmOverlay.Visible)
        {
            CancelDeleteConfirm();
            return true;
        }

        // 系统面板是模态层：只关面板，不穿透去取消选中或暂停。
        if (_systemOverlay.Visible)
        {
            CloseSystemPanel();
            return true;
        }

        // 技能详情浮在技能商店之上：先关详情，商店保持打开。
        if (SkillDetailOpen)
        {
            CloseSkillDetail();
            return true;
        }

        if (_skillShopPanel.Visible)
        {
            CloseSkillShop();
            return true;
        }

        // 城镇详情盖在城镇面板之上：先关浮层，城镇保持打开。
        if (TownDetailOpen)
        {
            CloseTownDetail();
            return true;
        }

        // 观光详情盖在观光面板之上：先关浮层，观光保持打开。
        if (TourDetailOpen)
        {
            CloseTourDetail();
            return true;
        }

        // 条目详情盖在图鉴面板之上：先关浮层，图鉴保持打开。
        if (BibleDetailOpen)
        {
            CloseBibleDetail();
            return true;
        }

        if (_biblePanel.Visible)
        {
            CloseBible();
            return true;
        }

        if (_logPanel.Visible)
        {
            CloseLog();
            return true;
        }

        // 委托详情盖在委托面板之上：先关浮层，委托面板保持打开。
        if (RequestDetailOpen)
        {
            CloseRequestDetail();
            return true;
        }

        if (_requestPanel.Visible)
        {
            CloseRequests();
            return true;
        }

        // 工人详情盖在工人面板之上：先关浮层，工人面板保持打开。
        if (WorkerDetailOpen)
        {
            CloseWorkerDetail();
            return true;
        }

        if (_workerPanel.Visible)
        {
            CloseWorkers();
            return true;
        }

        // 采集详情盖在采集面板之上：先关浮层，采集保持打开。
        if (GatherDetailOpen)
        {
            CloseGatherDetail();
            return true;
        }

        if (_gatherPanel.Visible)
        {
            CloseGathering();
            return true;
        }

        // 车辆详情盖在车库面板之上：先关浮层，车库保持打开。
        if (VehicleDetailOpen)
        {
            CloseVehicleDetail();
            return true;
        }

        if (_vehiclePanel.Visible)
        {
            CloseVehicles();
            return true;
        }

        // 成长详情盖在成长面板之上：先关浮层，成长面板保持打开。
        if (GrowthDetailOpen)
        {
            CloseGrowthDetail();
            return true;
        }

        if (_growthPanel.Visible)
        {
            CloseGrowth();
            return true;
        }

        if (_townPanel.Visible)
        {
            CloseTown();
            return true;
        }

        if (_tourPanel.Visible)
        {
            CloseTours();
            return true;
        }

        // 评鉴详情盖在评鉴面板之上：先关浮层，评鉴面板保持打开。
        if (ContestDetailOpen)
        {
            CloseContestDetail();
            return true;
        }

        if (_contestPanel.Visible)
        {
            CloseContests();
            return true;
        }

        // 动物详情盖在动物商店之上：先关浮层，商店保持打开。
        if (AnimalDetailOpen)
        {
            CloseAnimalDetail();
            return true;
        }

        if (_shopPanel.Visible)
        {
            CloseShop();
            return true;
        }

        // 配方详情盖在建造面板之上：先关浮层，建造 tab 保持打开。
        if (RecipeDetailOpen)
        {
            CloseRecipeDetail();
            return true;
        }

        // 建筑详情盖在建造面板之上：先关浮层，建造 tab 保持打开。
        if (BuildDetailOpen)
        {
            CloseBuildDetail();
            return true;
        }

        // 作物详情盖在种子面板之上：先关浮层，种子面板保持打开。
        if (CropDetailOpen)
        {
            CloseCropDetail();
            return true;
        }

        // 道具详情盖在道具面板之上：先关浮层，道具面板保持打开。
        if (ItemDetailOpen)
        {
            CloseItemDetail();
            return true;
        }

        // 建造放置模式：只退出放置，不穿透去取消世界选中。
        if (BuildModeActive)
        {
            CancelBuildMode();
            return true;
        }

        // 所有层都关完后还有世界选中：取消选中。
        if (HasSelection)
        {
            EmitSignal(SignalName.ActionRequested, "deselect");
            return true;
        }

        return false;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey key || !key.Pressed || key.Echo)
        {
            return;
        }

        // 续档提示是启动时最高层模态：Esc 等同「开始新游戏」，其它键一律吞掉。
        if (_resumeOverlay.Visible)
        {
            if (key.Keycode == Key.Escape)
            {
                TryHandleBack();
            }

            return;
        }

        // 系统面板/删档确认是模态层：Esc 逐层关闭，其它键一律吞掉。
        if (_deleteConfirmOverlay.Visible || _systemOverlay.Visible)
        {
            if (key.Keycode == Key.Escape)
            {
                TryHandleBack();
            }

            return;
        }

        // Esc 与 Android 返回键走同一份层级判定，避免两套顺序漂移。
        if (key.Keycode == Key.Escape)
        {
            TryHandleBack();
            return;
        }

        // 第 61 批：H 收获、W 浇水、P 播种、B 建造；浮层打开时不穿透。
        if (TryHandleShortcutKey(key.Keycode))
        {
            return;
        }

        switch (key.Keycode)
        {
            case Key.Space:
                OnPausePressed();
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

        // 离开操作 tab 即取消已武装的连续地块操作，避免隐藏按钮仍在吃后续点击。
        if (_mode == BottomMode.Action && mode != BottomMode.Action)
        {
            CancelPlotActionContinuation();
        }

        CloseRecipeDetail();
        CloseAnimalDetail();
        CloseContestDetail();
        CloseRequestDetail();
        CloseBuildDetail();
        CloseCropDetail();
        CloseGrowthDetail();
        CloseItemDetail();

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
        _tabIndicatorIndex = (int)mode;
        ScheduleTabIndicator(animate: true);
        if (mode == BottomMode.Seed)
        {
            RefreshSeedGridIfNeeded();
        }

        ApplyBottomLayout();

        Control? content = mode switch
        {
            BottomMode.Warehouse => _warehouse,
            BottomMode.Seed => _seedPanel,
            BottomMode.Items => _itemPanel,
            BottomMode.Build => _buildPanel,
            _ => null,
        };
        if (content is not null)
        {
            UiMotionHost.For(content).ShowPanel(content);
        }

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

    public string WarehouseFilter => _warehouse.ActiveFilter;

    public string WarehouseSort => _warehouse.ActiveSort;

    public string WarehouseFilterOptionText => _warehouse.FilterOptionText;

    public string WarehouseSortOptionText => _warehouse.SortOptionText;

    public int WarehouseCellCount => _warehouse.CellCount;

    public string WarehouseCellOrderText => _warehouse.CellOrderText;

    public string WarehouseCellPriceText(string cropId) => _warehouse.CellPriceText(cropId);

    public string WarehouseCellCountText(string cropId) => _warehouse.CellCountText(cropId);

    public void SetWarehouseFilter(string filter) => _warehouse.SetFilter(filter);

    public void SetWarehouseSort(string sort) => _warehouse.SetSort(sort);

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

    public string ShopGuidanceText => _shopPanel.GuidanceText;

    public bool ShopGuidanceVisible => _shopPanel.GuidanceVisible;

    public string ItemGuidanceText => _itemPanel.GuidanceText;

    public bool ItemGuidanceVisible => _itemPanel.GuidanceVisible;

    public string BuildGuidanceText => _buildPanel.GuidanceText;

    public bool BuildGuidanceVisible => _buildPanel.GuidanceVisible;

    /// <summary>空态/引导按钮的统一下一步入口：先收起互斥面板，再切到目标 tab/入口。</summary>
    private void OnNextStepRequested(string target)
    {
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
        CloseMods();
        CloseWeatherDetail();
        switch (target)
        {
            case "seeds":
                OpenSeeds();
                break;
            case "warehouse":
                OpenWarehouse();
                break;
            case "build":
                OpenBuilds();
                break;
            case "actions":
                OpenActions();
                break;
            case "shop":
                EmitSignal(SignalName.ShopRequested);
                break;
        }
    }

    public void OpenWeatherDetail() => _weatherPanel.Open();

    public void CloseWeatherDetail() => _weatherPanel.Close();

    /// <summary>smoke/demo 入口：走与顶栏点击相同的开合逻辑。</summary>
    public void PressWeatherEntry() => _weatherPanel.Toggle();

    private void BuildSeedGrid()
    {
        ClearChildren(_seedGrid);
        _seedCells.Clear();
        UpdateSeedTitle();
        if (_host is null)
        {
            _seedGridSeasonIndex = -1;
            _seedGridUnlockSignature = string.Empty;
            return;
        }

        ISimulation simulation = _host.Simulation;
        int seasonIndex = simulation.Date.SeasonIndex;
        IContentTable<CropDef> crops = simulation.Content.Crops;
        var group = new ButtonGroup { AllowUnpress = false };
        for (int i = 0; i < crops.Count; i++)
        {
            CropDef definition = crops[i];
            if (!definition.Plantable)
            {
                continue;
            }

            if (!crops.TryGetHandle(definition.Id, out int handle))
            {
                continue;
            }

            bool unlocked = simulation.Rules.Unlocks.IsCropAllowed(handle);
            bool inSeason = simulation.Rules.Crops.IsPlantable(handle, seasonIndex);
            string unlockHint = unlocked ? string.Empty : UnlockHint(simulation, definition);
            var button = new TouchTarget
            {
                ToggleMode = true,
                ButtonGroup = group,
                ButtonPressed = definition.Id == _currentCropId,
                Disabled = !unlocked,
                CustomMinimumSize = new Vector2(180, 140),
                ClipContents = true,
                TooltipText = SeedCellText.Tooltip(
                    definition.Name,
                    definition.SeedCost,
                    definition.SellPrice,
                    definition.GrowTicks,
                    unlockHint),
            };
            string cropId = definition.Id;
            button.Pressed += () =>
            {
                if (button.Disabled)
                {
                    return;
                }

                SelectSeed(cropId);
            };

            // 触控热区仍由 TouchTarget 保证；按钮内部用纵向内容承载主行与副行。
            var content = new VBoxContainer
            {
                Alignment = BoxContainer.AlignmentMode.Center,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            content.AddThemeConstantOverride("separation", 0);
            button.AddChild(content);
            content.SetAnchorsPreset(LayoutPreset.FullRect);

            var icon = new TextureRect
            {
                Name = "Icon",
                Texture = ResourceCatalog.Instance.SeedIcon(definition.Id)
                    ?? ResourceCatalog.Instance.CropIcon(definition),
                CustomMinimumSize = new Vector2(48, 48),
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            content.AddChild(icon);

            var nameLabel = new Label
            {
                Name = "Name",
                Text = definition.Name,
                HorizontalAlignment = HorizontalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.Off,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            UiStyles.ApplyLabel(nameLabel, UiStyles.LabelTier.Heading, UiStyles.LabelRole.Ink);
            UiStyles.ApplyEllipsis(nameLabel);
            content.AddChild(nameLabel);

            var subLabel = new Label
            {
                Name = "Sub",
                Text = SeedCellText.Sub(unlocked, inSeason, definition.SeedCost),
                HorizontalAlignment = HorizontalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.Off,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            UiStyles.ApplyLabel(subLabel, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Muted);
            UiStyles.ApplyEllipsis(subLabel);
            content.AddChild(subLabel);

            _seedCells[cropId] = (button, subLabel);
            _seedGrid.AddChild(button);
        }

        if (_seedEmpty is null)
        {
            _seedEmpty = PanelChrome.MakeEmptyState(
                "seed",
                "当前没有可播种的作物",
                "去商店",
                () => EmitSignal(SignalName.ShopRequested));
            _seedEmpty.Visible = false;
            _seedPanel.AddChild(_seedEmpty);
        }

        _seedEmpty.Visible = _seedGrid.GetChildCount() == 0;
        _seedGridSeasonIndex = seasonIndex;
        _seedGridUnlockSignature = SeedUnlockSignature(simulation);
    }

    /// <summary>强制重建种子格与标题；执照/研究状态变化或 smoke 需要当场刷新时调用。</summary>
    public void RefreshSeedGrid()
    {
        BuildSeedGrid();
        if (_mode == BottomMode.Seed)
        {
            ApplyBottomLayout();
        }
    }

    /// <summary>季节或解锁状态变化时才重建，避免每个 tick 重复建节点。</summary>
    public void RefreshSeedGridIfNeeded()
    {
        if (_host is null)
        {
            return;
        }

        ISimulation simulation = _host.Simulation;
        int seasonIndex = simulation.Date.SeasonIndex;
        if (seasonIndex == _seedGridSeasonIndex
            && string.Equals(SeedUnlockSignature(simulation), _seedGridUnlockSignature, StringComparison.Ordinal))
        {
            return;
        }

        RefreshSeedGrid();
    }

    private static string SeedUnlockSignature(ISimulation simulation)
    {
        var signature = new StringBuilder();
        IContentTable<CropDef> crops = simulation.Content.Crops;
        for (int i = 0; i < crops.Count; i++)
        {
            CropDef definition = crops[i];
            if (!definition.Plantable || !crops.TryGetHandle(definition.Id, out int handle))
            {
                continue;
            }

            signature.Append(simulation.Rules.Unlocks.IsCropAllowed(handle) ? '1' : '0');
        }

        return signature.ToString();
    }

    /// <summary>未解锁提示：只查契约内容表；无执照与研究时保留「未解锁」语义。</summary>
    private static string UnlockHint(ISimulation simulation, CropDef definition)
    {
        IContentTable<LicenseDef> licenses = simulation.Content.Licenses;
        for (int i = 0; i < licenses.Count; i++)
        {
            LicenseDef license = licenses[i];
            if (license.Kind != LicenseKind.Crop)
            {
                continue;
            }

            foreach (string target in license.Targets)
            {
                if (string.Equals(target, definition.Id, StringComparison.Ordinal))
                {
                    return license.Name
                        + "（" + license.Cost.ToString(CultureInfo.InvariantCulture) + " 金）";
                }
            }
        }

        if (!string.IsNullOrEmpty(definition.RequiresResearch)
            && simulation.Content.Research.TryGet(
                definition.RequiresResearch,
                out ResearchDef? research,
                out _)
            && research is not null)
        {
            return "需研究 " + research.Name;
        }

        return SeedCellText.UnlockedText;
    }

    private void UpdateSeedTitle() =>
        _seedTitle.Text = "选择种子 · " + SeasonName() + "（按株扣费）";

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
            _currentSeedButton.Text = "种子 " + definition.Name + " · "
                + definition.SeedCost.ToString(CultureInfo.InvariantCulture) + " 金";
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
        bool canPlant = hasPlot && !string.IsNullOrEmpty(cropId)
            && _host.CanPlant(_selectedPlot, cropId);
        bool canWater = hasPlot && _host.CanWater(_selectedPlot);
        bool canHarvest = hasPlot && _host.CanHarvest(_selectedPlot);
        // 常规可用性只看 Validate；只有已武装的连续队列期间，对应按钮保持可按以接受连点。
        _plantButton.Disabled = !canPlant && !ContinuationAllows("plant");
        _waterButton.Disabled = !canWater && !ContinuationAllows("water");
        _harvestButton.Disabled = !canHarvest && !ContinuationAllows("harvest");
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
        title.CustomMinimumSize = new Vector2(0f, 72f);
        title.VerticalAlignment = VerticalAlignment.Center;
        UiStyles.ApplyHeaderLabel(title);

        // 正文颜色由主题统一给 ink；这里只处理少量需要强调的 HUD 数值字号。
        UiStyles.ApplyLabel(_systemTitle, UiStyles.LabelTier.Heading, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_systemInfo, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_orderTitle, UiStyles.LabelTier.Body, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_orderMeta, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_selectionHint, UiStyles.LabelTier.Body, UiStyles.LabelRole.Muted);
        UiStyles.ApplyEllipsis(_orderTitle);
        UiStyles.ApplyEllipsis(_orderMeta);
        UiStyles.ApplyEllipsis(_selectionHint);
        ApplySlotTheme();

        // 种子按钮的动态图标来自 16px 内容图集：整数 3x 展开到 48，保持像素锐利。
        _currentSeedButton.ExpandIcon = true;
        _currentSeedButton.AddThemeConstantOverride("icon_max_width", 48);

        // 系统/读档浮层比普通卡片多留一圈内边距；普通面板全部走主题 CardPanel。
        GetNode<PanelContainer>("SystemOverlay/SystemPanel")
            .AddThemeStyleboxOverride("panel", UiStyles.MakePanelStyle(36, 28, 36, 28));
        GetNode<PanelContainer>("ResumeOverlay/ResumePanel")
            .AddThemeStyleboxOverride("panel", UiStyles.MakePanelStyle(36, 28, 36, 28));
        GetNode<PanelContainer>("DeleteConfirmOverlay/DeleteConfirmPanel")
            .AddThemeStyleboxOverride("panel", UiStyles.MakePanelStyle(36, 28, 36, 28));

        // 主行动按钮保持 32px 主题字号；槽位/系统按钮用 28 避免密集区溢出。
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
        UiStyles.ApplyButtonStyle(_deleteConfirmCancelButton);
        UiStyles.ApplyDangerButtonStyle(_deleteConfirmDeleteButton);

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

        // 场景内静态按钮/单行裁切标签统一升级为省略号，长文案不撑破布局。
        UiStyles.ApplyEllipsisToSceneTree(this);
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
