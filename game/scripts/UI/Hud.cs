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
        Items,
        Build,
    }

    [Signal]
    public delegate void ActionRequestedEventHandler(string action);

    [Signal]
    public delegate void SpeedRequestedEventHandler(int speed);

    [Signal]
    public delegate void PauseRequestedEventHandler(bool paused);

    [Signal]
    public delegate void SellRequestedEventHandler(string cropId, int units);

    [Signal]
    public delegate void SystemMenuRequestedEventHandler();

    [Signal]
    public delegate void ShopRequestedEventHandler();

    [Signal]
    public delegate void RequestsRequestedEventHandler();

    [Signal]
    public delegate void AcceptRequestRequestedEventHandler(string requestId);

    [Signal]
    public delegate void DeliverRequestAllRequestedEventHandler(string requestId);

    [Signal]
    public delegate void DeliverOneRequestedEventHandler(string requestId, string cropId);

    [Signal]
    public delegate void BuyAnimalRequestedEventHandler(string animalId);

    [Signal]
    public delegate void SkillShopRequestedEventHandler();

    [Signal]
    public delegate void BuySkillRequestedEventHandler(string skillId);

    [Signal]
    public delegate void RefreshSkillShopRequestedEventHandler();

    [Signal]
    public delegate void BibleRequestedEventHandler();

    private readonly List<string> _cropIds = new();
    private readonly Queue<string> _notices = new();

    private Label _goldLabel = null!;
    private Label _dateLabel = null!;
    private Label _weatherLabel = null!;
    private Label _seasonLabel = null!;
    private Control _weatherBox = null!;
    private WeatherPanel _weatherPanel = null!;
    private Label _noticeLabel = null!;
    private Label _seedTitle = null!;
    private WeatherIcon _weatherIcon = null!;
    private Button _speedButton = null!;
    private Button _pauseButton = null!;
    private Button _menuButton = null!;
    private Button _plantButton = null!;
    private Button _waterButton = null!;
    private Button _harvestButton = null!;
    private Button _sellButton = null!;
    private Button _currentSeedButton = null!;
    private Button _actionTab = null!;
    private Button _warehouseTab = null!;
    private Button _seedTab = null!;
    private Control _actionRow = null!;
    private WarehousePanel _warehouse = null!;
    private Control _seedPanel = null!;
    private GridContainer _seedGrid = null!;
    private InfoPanel _infoPanel = null!;
    private ShopPanel _shopPanel = null!;
    private Control _systemOverlay = null!;
    private Label _systemTitle = null!;
    private Label _systemInfo = null!;
    private Button _shopButton = null!;
    private Button _closeButton = null!;
    private SimHost _host = null!;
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

    /// <summary>smoke 用：当前飘字或队列里是否出现了指定文案（不发事件、不改状态）。</summary>
    public bool HasNotice(string text) =>
        _noticeCurrent == text || _notices.Contains(text);

    public bool WarehouseOpen => _warehouse.Visible;

    public bool SeedPanelOpen => _seedPanel.Visible;

    public bool SystemPanelOpen => _systemOverlay.Visible;

    public bool InfoPanelVisible => _infoPanel.Visible;

    public bool BuildingPanelOpen => _infoPanel.BuildingOpen;

    public bool AnimalPanelOpen => _infoPanel.AnimalOpen;

    public bool PlotPanelOpen => _infoPanel.PlotOpen;

    public bool InfoProgressVisible => _infoPanel.ProgressVisible;

    public bool InfoActionVisible => _infoPanel.ActionVisible;

    public bool InfoActionDisabled => _infoPanel.ActionDisabled;

    public string InfoActionText => _infoPanel.ActionText;

    public bool ShopOpen => _shopPanel.Visible;

    public int ShopRowCount => _shopPanel.RowCount;

    public bool WeatherDetailOpen => _weatherPanel.IsOpen;

    public bool WeatherEntryClickable => _weatherBox.MouseFilter == MouseFilterEnum.Stop
        && _seasonLabel.MouseFilter == MouseFilterEnum.Stop;

    public string WeatherThisWeekText => _weatherPanel.ThisWeekText;

    public string WeatherNextWeekText => _weatherPanel.NextWeekText;

    public string WeatherSeasonText => _weatherPanel.SeasonText;

    public int WeatherCropCount => _weatherPanel.CropCount;

    public string WeatherCropText(int index) => _weatherPanel.CropTextAt(index);

    public override void _Ready()
    {
        SetProcessUnhandledInput(true);
        _goldLabel = GetNode<Label>("SafeMargin/VBox/TopBar/TopVBox/StatsRow/GoldBox/GoldLabel");
        _dateLabel = GetNode<Label>("SafeMargin/VBox/TopBar/TopVBox/StatsRow/DateLabel");
        _weatherLabel = GetNode<Label>("SafeMargin/VBox/TopBar/TopVBox/StatsRow/WeatherBox/WeatherLabel");
        _weatherIcon = GetNode<WeatherIcon>("SafeMargin/VBox/TopBar/TopVBox/StatsRow/WeatherBox/WeatherIcon");
        _seasonLabel = GetNode<Label>("SafeMargin/VBox/TopBar/TopVBox/StatsRow/SeasonLabel");
        _weatherBox = GetNode<Control>("SafeMargin/VBox/TopBar/TopVBox/StatsRow/WeatherBox");
        _weatherPanel = GetNode<WeatherPanel>("WeatherOverlay");
        _noticeLabel = GetNode<Label>("SafeMargin/VBox/NoticeLabel");
        _infoPanel = GetNode<InfoPanel>("SafeMargin/VBox/InfoSlot/InfoPanel");
        _shopPanel = GetNode<ShopPanel>("SafeMargin/VBox/InfoSlot/ShopPanel");
        _requestPanel = GetNode<RequestPanel>("SafeMargin/VBox/InfoSlot/RequestPanel");
        _skillShopPanel = GetNode<SkillShopPanel>("SafeMargin/VBox/InfoSlot/SkillShopPanel");
        _biblePanel = GetNode<BiblePanel>("SafeMargin/VBox/InfoSlot/BiblePanel");
        ReadyLog();
        ReadyOrder();
        ReadyAudio();
        ReadySlots();
        _speedButton = GetNode<Button>("SafeMargin/VBox/TopBar/TopVBox/TopRow/SpeedButton");
        _pauseButton = GetNode<Button>("SafeMargin/VBox/TopBar/TopVBox/TopRow/PauseButton");
        _menuButton = GetNode<Button>("SafeMargin/VBox/TopBar/TopVBox/TopRow/MenuButton");
        _systemOverlay = GetNode<Control>("SystemOverlay");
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
        _closeButton = GetNode<Button>(
            "SystemOverlay/SystemPanel/SystemVBox/SystemButtons/CloseButton");
        _actionRow = GetNode<Control>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ActionRow");
        _warehouse = GetNode<WarehousePanel>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel");
        _seedPanel = GetNode<Control>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/SeedPanel");
        _seedGrid = GetNode<GridContainer>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/SeedPanel/SeedGrid");
        _seedTitle = GetNode<Label>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/SeedPanel/SeedTitle");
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
        _tourPanel = GetNode<TourPanel>("SafeMargin/VBox/InfoSlot/TourPanel");
        _contestPanel = GetNode<ContestPanel>("SafeMargin/VBox/InfoSlot/ContestPanel");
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
        _biblePanel.Visible = false;
        _biblePanel.CloseRequested += CloseBible;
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

        _plantButton.Pressed += () => EmitSignal(SignalName.ActionRequested, "plant");
        _waterButton.Pressed += () => EmitSignal(SignalName.ActionRequested, "water");
        _harvestButton.Pressed += () => EmitSignal(SignalName.ActionRequested, "harvest");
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
        _closeButton.Pressed += CloseSystemPanel;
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

        _infoPanel.Bind(host, world);
        _shopPanel.Bind(host);
        _requestPanel.Bind(host);
        _skillShopPanel.Bind(host);
        _biblePanel.Bind(host);
        _logPanel.Bind(host);
        // 新开档 / 读档后未读从 0 起算，不做跨档未读。
        MarkLogsSeen();
        _warehouse.Bind(host);
        _warehouse.Refresh();
        _weatherPanel.Bind(host);
        BindItems(host);
        BindBuild(host);
        BindWorkers(host);
        BindGather(host);
        BindVehicles(host);
        BindGrowth(host);
        BindTown(host);
        BindTours(host);
        BindContests(host);
        BindStory(host);
        SetItemTarget(_selectedPlot);
        RefreshItems();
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
        RefreshOrder();
    }

    public void SetGold(long gold)
    {
        if (_lastGold != long.MinValue && gold != _lastGold)
        {
            ShowGoldFloat(gold - _lastGold);
        }

        _lastGold = gold;
        _goldLabel.Text = "金币 " + gold;
        _shopPanel.SetGold(gold);
        _requestPanel.SetGold(gold);
        _skillShopPanel.SetGold(gold);
        _itemPanel.SetGold(gold);
        _buildPanel.SetGold(gold);
        _workerPanel.SetGold(gold);
        _gatherPanel.SetGold(gold);
        _vehiclePanel.SetGold(gold);
        _growthPanel.SetGold(gold);
        if (_growthPanel.Visible)
        {
            _growthPanel.Refresh();
        }

        _townPanel.SetGold(gold);
        if (_townPanel.Visible)
        {
            _townPanel.Refresh();
        }

        _tourPanel.SetGold(gold);
        if (_tourPanel.Visible)
        {
            _tourPanel.Refresh();
        }

        _contestPanel.SetGold(gold);
        if (_contestPanel.Visible)
        {
            _contestPanel.Refresh();
        }
    }

    public void SetDate(int year, int month, int week, int hour, int minute)
    {
        _dateLabel.Text = $"Y{year + 1} M{month + 1} W{week + 1} {hour:00}:{minute:00}";
        _seasonLabel.Text = SeasonName();
        if (_weatherPanel.IsOpen)
        {
            _weatherPanel.Refresh();
        }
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
        if (_weatherPanel.IsOpen)
        {
            _weatherPanel.Refresh();
        }
    }

    public void SetSpeed(int speed)
    {
        _speed = speed;
        _speedButton.Text = "速度 " + speed + "×";
    }

    public void SetPaused(bool paused) => _pauseButton.Text = paused ? "继续" : "暂停";

    public void ShowPlot(PlotInfo info)
    {
        CancelBuildMode();
        CloseItems();
        _shopPanel.ClosePanel();
        _requestPanel.ClosePanel();
        _skillShopPanel.ClosePanel();
        _biblePanel.ClosePanel();
        _logPanel.ClosePanel();
        _workerPanel.ClosePanel();
        _growthPanel.ClosePanel();
        _townPanel.ClosePanel();
        _tourPanel.ClosePanel();
        _contestPanel.ClosePanel();
        _selectedPlot = info.IsEmpty ? 0 : info.PlotValue;
        _itemPanel.SetTargetPlot(_selectedPlot);
        _infoPanel.ShowPlot(info);
        UpdateButtons();
    }

    /// <summary>建筑信息条：委托给 InfoPanel，Hud 只负责底栏地块按钮状态。</summary>
    public void ShowBuilding(BuildingInfo info)
    {
        CancelBuildMode();
        CloseItems();
        _shopPanel.ClosePanel();
        _requestPanel.ClosePanel();
        _skillShopPanel.ClosePanel();
        _biblePanel.ClosePanel();
        _logPanel.ClosePanel();
        _workerPanel.ClosePanel();
        _growthPanel.ClosePanel();
        _townPanel.ClosePanel();
        _tourPanel.ClosePanel();
        _contestPanel.ClosePanel();
        _selectedPlot = 0;
        _itemPanel.SetTargetPlot(0);
        _infoPanel.ShowBuilding(info);
        UpdateButtons();
    }

    /// <summary>动物信息条：委托给 InfoPanel，Hud 只负责底栏地块按钮状态。</summary>
    public void ShowAnimal(AnimalInfo info)
    {
        CancelBuildMode();
        CloseItems();
        _shopPanel.ClosePanel();
        _requestPanel.ClosePanel();
        _skillShopPanel.ClosePanel();
        _biblePanel.ClosePanel();
        _logPanel.ClosePanel();
        _workerPanel.ClosePanel();
        _growthPanel.ClosePanel();
        _townPanel.ClosePanel();
        _tourPanel.ClosePanel();
        _contestPanel.ClosePanel();
        _selectedPlot = 0;
        _itemPanel.SetTargetPlot(0);
        _infoPanel.ShowAnimal(info);
        UpdateButtons();
    }

    public void ClearSelection()
    {
        CancelBuildMode();
        _selectedPlot = 0;
        _itemPanel.SetTargetPlot(0);
        _infoPanel.Clear();
        UpdateButtons();
    }

    /// <summary>smoke/演示用：走与点击按钮完全相同的信号链路。</summary>
    public void PressInfoAction() => _infoPanel.PressAction();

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
        // 订单条每 10 tick 对账一次：跨天后的剩余天数与过期状态要跟着走。
        RefreshOrder();
        _infoPanel.OnTicked();

        if (_shopPanel.Visible)
        {
            _shopPanel.Refresh();
        }

        if (_requestPanel.Visible)
        {
            _requestPanel.Refresh();
        }

        if (_skillShopPanel.Visible)
        {
            _skillShopPanel.Refresh();
        }

        if (_biblePanel.Visible)
        {
            _biblePanel.Refresh();
        }

        if (_logPanel.Visible && tick % 20 == 0)
        {
            RefreshLog();
        }

        // 面板开着也要更新：命令推进产生的新记录不能漏算（开面板那一刻已清零）。
        if (tick % 20 == 0)
        {
            RefreshLogBadge();
        }

        if (_mode == BottomMode.Warehouse && tick % 20 == 0)
        {
            RefreshWarehouse();
        }

        if (_mode == BottomMode.Items && tick % 20 == 0)
        {
            RefreshItems();
        }

        if (_mode == BottomMode.Build && tick % 20 == 0)
        {
            RefreshBuild();
        }

        if (_workerPanel.Visible && tick % 20 == 0)
        {
            RefreshWorkers();
        }

        if (_gatherPanel.Visible && tick % 20 == 0)
        {
            RefreshGathering();
        }

        if (_vehiclePanel.Visible && tick % 20 == 0)
        {
            RefreshVehicles();
        }

        if (_tourPanel.Visible && tick % 20 == 0)
        {
            RefreshTours();
        }

        if (_contestPanel.Visible && tick % 20 == 0)
        {
            RefreshContests();
        }

        if (_storyPanel.IsOpen && tick % 20 == 0)
        {
            RefreshStory();
        }
    }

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
        _biblePanel.ClosePanel();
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
        _biblePanel.ClosePanel();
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
