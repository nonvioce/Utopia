using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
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

    public override void _Ready()
    {
        SetProcessUnhandledInput(true);
        // UI 纹理统一最近邻；子节点继承，避免图标/九宫格被线性过滤糊掉。
        TextureFilter = CanvasItem.TextureFilterEnum.Nearest;
        _goldLabel = GetNode<Label>("SafeMargin/VBox/TopBar/TopVBox/StatsRow/GoldChip/Row/Value");
        _dateLabel = GetNode<Label>("SafeMargin/VBox/TopBar/TopVBox/StatsRow/DateChip/Row/Value");
        _weatherLabel = GetNode<Label>("SafeMargin/VBox/TopBar/TopVBox/StatsRow/WeatherChip/Row/WeatherLabel");
        _weatherIcon = GetNode<WeatherIcon>("SafeMargin/VBox/TopBar/TopVBox/StatsRow/WeatherChip/Row/WeatherIcon");
        _seasonLabel = GetNode<Label>("SafeMargin/VBox/TopBar/TopVBox/StatsRow/SeasonChip/Row/Value");
        _weatherBox = GetNode<Control>("SafeMargin/VBox/TopBar/TopVBox/StatsRow/WeatherChip");
        _weatherPanel = GetNode<WeatherPanel>("WeatherOverlay");
        _noticeLabel = GetNode<Toast>("SafeMargin/VBox/NoticeLabel");
        _infoPanel = GetNode<InfoPanel>("SafeMargin/VBox/InfoSlot/InfoPanel");
        _shopPanel = GetNode<ShopPanel>("SafeMargin/VBox/InfoSlot/ShopPanel");
        _requestPanel = GetNode<RequestPanel>("SafeMargin/VBox/InfoSlot/RequestPanel");
        _skillShopPanel = GetNode<SkillShopPanel>("SafeMargin/VBox/InfoSlot/SkillShopPanel");
        _biblePanel = GetNode<BiblePanel>("SafeMargin/VBox/InfoSlot/BiblePanel");
        ReadyBibles();
        ReadyLog();
        ReadyOrder();
        ReadyHarvest();
        ReadyFeed();
        ReadyWater();
        ReadyOpportunities();
        ReadyAudio();
        ReadyMotion();
        ReadySlots();
        ReadyMods();
        ReadyHelp();
        ReadyShortcuts();
        ReadyOnboarding();
        _speedButton = GetNode<Button>("SafeMargin/VBox/TopBar/TopVBox/TopRow/SpeedButton");
        _pauseButton = GetNode<Button>("SafeMargin/VBox/TopBar/TopVBox/TopRow/PauseButton");
        _menuButton = GetNode<Button>("SafeMargin/VBox/TopBar/TopVBox/TopRow/MenuButton");
        _tabIndicator = GetNode<ColorRect>(
            "SafeMargin/VBox/ActionBar/BottomVBox/TabIndicatorRail/TabIndicator");
        _pauseOverlay = GetNode<Control>("PauseOverlay");
        _pauseRibbon = GetNode<Label>("PauseOverlay/PauseRibbon");
        _systemOverlay = GetNode<Control>("SystemOverlay");
        _systemPanel = GetNode<Control>("SystemOverlay/SystemPanel");
        _systemTitle = GetNode<Label>("SystemOverlay/SystemPanel/SystemVBox/SystemTitle");
        _systemInfo = GetNode<Label>("SystemOverlay/SystemPanel/SystemVBox/SystemInfo");
        _shopButton = GetNode<Button>(
            "SystemOverlay/SystemPanel/SystemVBox/SystemButtons/ShopButton");
        _requestButton = GetNode<Button>(
            "SystemOverlay/SystemPanel/SystemVBox/SystemButtons/RequestButton");
        _skillShopButton = GetNode<Button>(
            "SystemOverlay/SystemPanel/SystemVBox/SystemButtons/SkillShopButton");
        _bibleButton = GetNode<Button>(
            "SystemOverlay/SystemPanel/SystemVBox/SystemButtons/BibleButton");
        _modsButton = GetNode<Button>(
            "SystemOverlay/SystemPanel/SystemVBox/SystemButtons/ModsButton");
        _closeButton = GetNode<Button>(
            "SystemOverlay/SystemPanel/SystemVBox/SystemButtons/CloseButton");
        _actionRow = GetNode<Control>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ActionRow");
        _selectionHint = GetNode<Label>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/SelectionHint");
        _panelBody = GetNode<Control>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody");
        _warehouse = GetNode<WarehousePanel>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel");
        _seedPanel = GetNode<Control>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/SeedPanel");
        _seedGrid = GetNode<GridContainer>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/SeedPanel/SeedGrid");
        _seedTitle = GetNode<Label>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/SeedPanel/SeedHeader/SeedTitle");
        _currentSeedButton = GetNode<Button>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ActionRow/CurrentSeedButton");
        _plantButton = GetNode<Button>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ActionRow/PlantButton");
        _waterButton = GetNode<Button>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ActionRow/WaterButton");
        _harvestButton = GetNode<Button>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ActionRow/HarvestButton");
        _sellButton = GetNode<Button>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ActionRow/SellButton");
        _actionTab = GetNode<Button>("SafeMargin/VBox/ActionBar/BottomVBox/TabsRow/ActionTab");
        _warehouseTab = GetNode<Button>("SafeMargin/VBox/ActionBar/BottomVBox/TabsRow/WarehouseTab");
        _seedTab = GetNode<Button>("SafeMargin/VBox/ActionBar/BottomVBox/TabsRow/SeedTab");
        _itemTab = GetNode<Button>("SafeMargin/VBox/ActionBar/BottomVBox/TabsRow/ItemTab");
        _itemPanel = GetNode<ItemPanel>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ItemPanel");
        _buildTab = GetNode<Button>("SafeMargin/VBox/ActionBar/BottomVBox/TabsRow/BuildTab");
        _buildPanel = GetNode<BuildPanel>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel");
        _workerPanel = GetNode<WorkerPanel>("SafeMargin/VBox/InfoSlot/WorkerPanel");
        _gatherPanel = GetNode<GatherPanel>("SafeMargin/VBox/InfoSlot/GatherPanel");
        _vehiclePanel = GetNode<VehiclePanel>("SafeMargin/VBox/InfoSlot/VehiclePanel");
        _growthPanel = GetNode<GrowthPanel>("SafeMargin/VBox/InfoSlot/GrowthPanel");
        _townPanel = GetNode<TownPanel>("SafeMargin/VBox/InfoSlot/TownPanel");
        ReadyTownDetail();
        _tourPanel = GetNode<TourPanel>("SafeMargin/VBox/InfoSlot/TourPanel");
        ReadyTourDetail();
        ReadyGatherDetail();
        ReadyVehicleDetail();
        ReadyWorkerDetail();
        ReadyRecipeDetail();
        ReadyAnimalDetail();
        _contestPanel = GetNode<ContestPanel>("SafeMargin/VBox/InfoSlot/ContestPanel");
        ReadyContestDetail();
        ReadyRequestDetail();
        ReadyBuildDetail();
        ReadyCropDetail();
        ReadyGrowthDetail();
        ReadyItemDetail();
        _storyPanel = GetNode<StoryPanel>("StoryOverlay");
        _workerButton = GetNode<Button>(
            "SystemOverlay/SystemPanel/SystemVBox/SystemButtons/WorkerButton");
        _gatherButton = GetNode<Button>(
            "SystemOverlay/SystemPanel/SystemVBox/SystemButtons/GatherButton");
        _vehicleButton = GetNode<Button>(
            "SystemOverlay/SystemPanel/SystemVBox/SystemButtons/VehicleButton");
        _growthButton = GetNode<Button>(
            "SystemOverlay/SystemPanel/SystemVBox/SystemButtons/GrowthButton");
        _townButton = GetNode<Button>(
            "SystemOverlay/SystemPanel/SystemVBox/SystemButtons/TownButton");
        _tourButton = GetNode<Button>(
            "SystemOverlay/SystemPanel/SystemVBox/SystemButtons/TourButton");
        _contestButton = GetNode<Button>(
            "SystemOverlay/SystemPanel/SystemVBox/SystemButtons/ContestButton");
        _storyButton = GetNode<Button>(
            "SafeMargin/VBox/TopBar/TopVBox/TopRow/StoryButton");

        ApplyTheme();
        ApplyBottomLayout();
        UiChrome.Attach(this);
        ReadyPlotTag();
        ReadyWeather();
        ReadySkills();
        _infoPanel.Visible = false;
        _infoPanel.ActionRequested += action => EmitSignal(SignalName.ActionRequested, action);
        ReadyPlotOps();
        _shopPanel.Visible = false;
        _shopPanel.BuyRequested += animalId => EmitSignal(SignalName.BuyAnimalRequested, animalId);
        _shopPanel.CloseRequested += CloseShop;
        _requestPanel.Visible = false;
        _requestPanel.AcceptRequested += requestId => EmitSignal(SignalName.AcceptRequestRequested, requestId);
        _requestPanel.DeliverAllRequested += requestId => EmitSignal(SignalName.DeliverRequestAllRequested, requestId);
        _requestPanel.DeliverOneRequested += (requestId, cropId) =>
            EmitSignal(SignalName.DeliverOneRequested, requestId, cropId);
        _requestPanel.CloseRequested += CloseRequests;
        _skillShopPanel.Visible = false;
        _skillShopPanel.BuyRequested += skillId => EmitSignal(SignalName.BuySkillRequested, skillId);
        _skillShopPanel.RefreshRequested += () => EmitSignal(SignalName.RefreshSkillShopRequested);
        _skillShopPanel.CloseRequested += CloseSkillShop;
        _logPanel.Visible = false;
        _logPanel.CloseRequested += CloseLog;
        _warehouse.Visible = false;
        _seedPanel.Visible = false;
        _itemPanel.Visible = false;
        _itemPanel.ItemBuyRequested += itemId => EmitSignal(SignalName.ItemBuyRequested, itemId);
        _itemPanel.ItemUseRequested += itemId => EmitSignal(SignalName.ItemUseRequested, itemId);
        _itemPanel.ItemUseAtRequested += (itemId, plotValue) =>
            EmitSignal(SignalName.ItemUseAtRequested, itemId, plotValue);
        _buildPanel.Visible = false;
        _buildPanel.BuildRequested += buildingId => EmitSignal(SignalName.BuildRequested, buildingId);
        _buildPanel.RoadRequested += () => EmitSignal(SignalName.BuildRoadRequested);
        _buildPanel.RemoveRoadRequested += () => EmitSignal(SignalName.BuildRemoveRoadRequested);
        _buildPanel.DemolishRequested += () => EmitSignal(SignalName.BuildDemolishRequested);
        _buildPanel.CancelRequested += () => EmitSignal(SignalName.BuildCancelRequested);
        _buildPanel.CompactChanged += OnBuildCompactChanged;
        _buildPanel.BuyLandRequested += landId => EmitSignal(SignalName.BuyLandRequested, landId);
        _buildPanel.ClearObstacleRequested += landId =>
            EmitSignal(SignalName.ClearLandObstacleRequested, landId);
        _buildPanel.StartFactoryJobRequested += recipeId =>
            EmitSignal(SignalName.StartFactoryJobRequested, recipeId);
        _buildPanel.CombineRequested += recipeId =>
            EmitSignal(SignalName.CombineRequested, recipeId);
        _workerPanel.Visible = false;
        _workerPanel.HireRequested += workerId => EmitSignal(SignalName.HireWorkerRequested, workerId);
        _workerPanel.FireRequested += workerId => EmitSignal(SignalName.FireWorkerRequested, workerId);
        _workerPanel.BuyEquipmentRequested += (workerId, equipmentId) =>
            EmitSignal(SignalName.BuyEquipmentRequested, workerId, equipmentId);
        _workerPanel.LocateRequested += workerId => EmitSignal(SignalName.WorkerLocateRequested, workerId);
        _workerPanel.CloseRequested += CloseWorkers;
        _workerButton.Pressed += OnWorkerMenuPressed;
        _gatherButton.Pressed += OnGatherMenuPressed;
        _vehicleButton.Pressed += OnVehicleMenuPressed;
        _gatherPanel.Visible = false;
        _gatherPanel.GatherRequested += nodeId =>
            EmitSignal(SignalName.GatherNodeRequested, nodeId);
        _gatherPanel.CloseRequested += CloseGathering;
        _vehiclePanel.Visible = false;
        _vehiclePanel.BuyRequested += vehicleId =>
            EmitSignal(SignalName.BuyVehicleRequested, vehicleId);
        _vehiclePanel.UpgradeRequested += vehicleValue =>
            EmitSignal(SignalName.UpgradeVehicleRequested, vehicleValue);
        _vehiclePanel.CloseRequested += CloseVehicles;
        _growthButton.Pressed += OnGrowthMenuPressed;
        _growthPanel.Visible = false;
        _growthPanel.BuyLicenseRequested += licenseId =>
            EmitSignal(SignalName.BuyLicenseRequested, licenseId);
        _growthPanel.BuyResearchRequested += researchId =>
            EmitSignal(SignalName.BuyResearchRequested, researchId);
        _growthPanel.CloseRequested += CloseGrowth;
        _townButton.Pressed += OnTownMenuPressed;
        _townPanel.Visible = false;
        _townPanel.OpenPlaceRequested += placeId =>
            EmitSignal(SignalName.OpenPlaceRequested, placeId);
        _townPanel.BuyInvestmentRequested += investmentId =>
            EmitSignal(SignalName.BuyInvestmentRequested, investmentId);
        _townPanel.CloseRequested += CloseTown;
        _tourButton.Pressed += OnToursMenuPressed;
        _tourPanel.Visible = false;
        _tourPanel.DiscoverRequested += () => EmitSignal(SignalName.DiscoverToursRequested);
        _tourPanel.TourRequested += tourId =>
            EmitSignal(SignalName.ExecuteTourRequested, tourId);
        _tourPanel.CloseRequested += CloseTours;
        _contestButton.Pressed += OnContestMenuPressed;
        _contestPanel.Visible = false;
        _contestPanel.EnterRequested += contestId =>
            EmitSignal(SignalName.EnterContestRequested, contestId);
        _contestPanel.SubmitRequested += contestId =>
            EmitSignal(SignalName.SubmitContestRequested, contestId);
        _contestPanel.CloseRequested += CloseContests;
        _storyButton.Pressed += OnStoryButtonPressed;
        _storyPanel.ChoiceRequested += (storyId, choiceIndex) =>
            EmitSignal(SignalName.StoryChoiceRequested, storyId, choiceIndex);
        _storyPanel.CloseRequested += CloseStory;
        _storyPanel.Visible = false;
        _systemOverlay.Visible = false;
        _systemOpen = false;
        _pauseOverlay.Visible = false;
        _pauseRibbon.Text = "已暂停";
        _tabIndicator.Color = UiStyles.Gold;
        Callable.From(() => UpdateTabIndicator(false)).CallDeferred();

        _tabGroup.AllowUnpress = false;
        _actionTab.ButtonGroup = _tabGroup;
        _warehouseTab.ButtonGroup = _tabGroup;
        _seedTab.ButtonGroup = _tabGroup;
        _itemTab.ButtonGroup = _tabGroup;
        _buildTab.ButtonGroup = _tabGroup;

        _actionTab.Pressed += () => SetMode(BottomMode.Action);
        _warehouseTab.Pressed += () => SetMode(BottomMode.Warehouse);
        _seedTab.Pressed += () => SetMode(BottomMode.Seed);
        _itemTab.Pressed += () => SetMode(BottomMode.Items);
        _buildTab.Pressed += () => SetMode(BottomMode.Build);
        _currentSeedButton.Pressed += () => SetMode(BottomMode.Seed);

        ReadyPlotActions();
        _sellButton.Pressed += () => EmitSignal(SignalName.ActionRequested, "sell");
        _warehouse.SellRequested += (cropId, units) => EmitSignal(SignalName.SellRequested, cropId, units);
        _speedButton.Pressed += OnSpeedPressed;
        _pauseButton.Pressed += OnPausePressed;
        _logButton.Pressed += OnLogMenuPressed;
        _menuButton.Pressed += () => EmitSignal(SignalName.SystemMenuRequested);
        _shopButton.Pressed += OnShopMenuPressed;
        _requestButton.Pressed += OnRequestMenuPressed;
        _skillShopButton.Pressed += OnSkillShopMenuPressed;
        _bibleButton.Pressed += OnBibleMenuPressed;
        _modsButton.Pressed += OnModsMenuPressed;
        _closeButton.Pressed += CloseSystemPanel;
        _warehouse.NextStepRequested += OnNextStepRequested;
        _shopPanel.NextStepRequested += OnNextStepRequested;
        _requestPanel.NextStepRequested += OnNextStepRequested;
        _skillShopPanel.NextStepRequested += OnNextStepRequested;
        _biblePanel.NextStepRequested += OnNextStepRequested;
        _logPanel.NextStepRequested += OnNextStepRequested;
        _workerPanel.NextStepRequested += OnNextStepRequested;
        _gatherPanel.NextStepRequested += OnNextStepRequested;
        _vehiclePanel.NextStepRequested += OnNextStepRequested;
        _growthPanel.NextStepRequested += OnNextStepRequested;
        _townPanel.NextStepRequested += OnNextStepRequested;
        _tourPanel.NextStepRequested += OnNextStepRequested;
        _contestPanel.NextStepRequested += OnNextStepRequested;
        _itemPanel.NextStepRequested += OnNextStepRequested;
        _buildPanel.NextStepRequested += OnNextStepRequested;
        _weatherPanel.NextStepRequested += OnNextStepRequested;
    }

    /// <summary>顶栏天气/季节是浮层入口；图标与子标签不拦截鼠标。</summary>
    private void ReadyWeather()
    {
        _weatherBox.MouseFilter = MouseFilterEnum.Stop;
        _weatherLabel.MouseFilter = MouseFilterEnum.Ignore;
        _seasonLabel.MouseFilter = MouseFilterEnum.Stop;
        _weatherBox.GuiInput += OnWeatherEntryInput;
        _seasonLabel.GuiInput += OnWeatherEntryInput;
        _weatherPanel.ApplyStyles();
        _weatherPanel.Visible = false;
    }

    private void OnWeatherEntryInput(InputEvent @event)
    {
        if ((@event is InputEventMouseButton mouse
                && mouse.Pressed
                && mouse.ButtonIndex == MouseButton.Left)
            || (@event is InputEventScreenTouch touch && touch.Pressed))
        {
            _weatherPanel.Toggle();
            AcceptEvent();
        }
    }

    public override void _Process(double delta)
    {
        if (SoakProcessMask == -1)
        {
            return;
        }

        if ((SoakProcessMask & 1) == 0)
        {
            AdvancePlotActionGesture((float)delta);
        }

        if ((SoakProcessMask & 2) == 0)
        {
            SyncTabIndicator();
        }

        if ((SoakProcessMask & 4) == 0)
        {
            UpdatePlotTagPosition();
        }

        if ((SoakProcessMask & 8) == 0)
        {
            SyncOnboardingLayout();
        }

        if ((SoakProcessMask & 32) == 0)
        {
            AdvanceOnboardingTypewriter((float)delta);
        }

        if ((SoakProcessMask & 16) != 0)
        {
            return;
        }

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
}
