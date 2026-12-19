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
    private enum BottomMode
    {
        Action,
        Warehouse,
        Seed,
        Items,
        Build,
    }

    /// <summary>操作栏未选中时的高度：5 个 tab + 一行提示，默认底栏 ≤ 屏幕 18%。</summary>
    private const float BottomHintHeight = 126f;

    /// <summary>仓库/种子/道具等内容面板的通用高度。</summary>
    private const float BottomContentHeight = 258f;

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

    [Signal]
    public delegate void ModsRequestedEventHandler();

    [Signal]
    public delegate void HelpRequestedEventHandler();

    /// <summary>待播飘字队列上限：长跑中产出提示源源不断时丢弃最旧的，防止队列无限堆积。</summary>
    public const int MaxNoticeQueue = 24;

    public static int SoakDebugMask;

    public static int SoakProcessMask;

    public string DebugVisiblePanels()
    {
        return "mode=" + _mode
            + " shop=" + _shopPanel.Visible
            + " request=" + _requestPanel.Visible
            + " skillShop=" + _skillShopPanel.Visible
            + " bible=" + _biblePanel.Visible
            + " log=" + _logPanel.Visible
            + " worker=" + _workerPanel.Visible
            + " gather=" + _gatherPanel.Visible
            + " vehicle=" + _vehiclePanel.Visible
            + " tour=" + _tourPanel.Visible
            + " contest=" + _contestPanel.Visible
            + " story=" + _storyPanel.IsOpen;
    }

    private readonly List<string> _cropIds = new();
    private readonly Queue<(string Text, ToastKind Kind)> _notices = new();

    private Label _goldLabel = null!;
    private Label _dateLabel = null!;
    private Label _weatherLabel = null!;
    private Label _seasonLabel = null!;
    private Control _weatherBox = null!;
    private WeatherPanel _weatherPanel = null!;
    private Toast _noticeLabel = null!;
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
    private Label _selectionHint = null!;
    private Control _panelBody = null!;
    private WarehousePanel _warehouse = null!;
    private Control _seedPanel = null!;
    private GridContainer _seedGrid = null!;
    private InfoPanel _infoPanel = null!;
    private ShopPanel _shopPanel = null!;
    private Control _systemOverlay = null!;
    private Control _systemPanel = null!;
    private Label _systemTitle = null!;
    private Label _systemInfo = null!;
    private Control _pauseOverlay = null!;
    private Label _pauseRibbon = null!;
    private ColorRect _tabIndicator = null!;
    private Tween? _tabTween;
    private int _tabIndicatorIndex;
    private bool _systemOpen;
    private Tween? _goldTween;
    private long _goldShown;
    private Button _shopButton = null!;
    private Button _closeButton = null!;
    private SimHost _host = null!;
    private ButtonGroup _tabGroup = new();
    private BottomMode _mode = BottomMode.Action;
    private int _selectedPlot;
    private int _speed = 1;
    private float _noticeTimer;
    private string _noticeCurrent = string.Empty;
    private ToastKind _noticeCurrentKind = ToastKind.Info;
    private bool _noticeMuted;
    private int _noticeTotal;
    private long _lastGold = long.MinValue;
    private string _currentCropId = string.Empty;
    private int _seedGridSeasonIndex = -1;
    private string _seedGridUnlockSignature = string.Empty;
    private EmptyState? _seedEmpty;
    private readonly Dictionary<string, (TouchTarget Button, Label Sub)> _seedCells = new();

    public int NoticeQueueLength => _notices.Count;

    public int NoticeTotal => _noticeTotal;

    public string CurrentNotice => _noticeCurrent;

    /// <summary>当前飘字语义色；smoke 用于确认失败提示走红色变体。</summary>
    public ToastKind CurrentNoticeKind => _noticeCurrentKind;

    /// <summary>当前飘字图标语义键（alert/check/help）；smoke/fontcheck 断言用。</summary>
    public string CurrentNoticeIcon => _noticeLabel.IconKey;

    /// <summary>当前飘字主题变体名；smoke 断言按类型配色。</summary>
    public string CurrentNoticeVariation => _noticeLabel.VariationName;

    public bool CurrentNoticeHasIcon => _noticeLabel.HasIcon;

    /// <summary>smoke 用：当前飘字或队列里是否出现了指定文案（不发事件、不改状态）。</summary>
    public bool HasNotice(string text)
    {
        if (_noticeCurrent == text)
        {
            return true;
        }

        foreach ((string queuedText, ToastKind _) in _notices)
        {
            if (queuedText == text)
            {
                return true;
            }
        }

        return false;
    }

    public bool WarehouseOpen => _warehouse.Visible;

    public bool SeedPanelOpen => _seedPanel.Visible;

    public bool SystemPanelOpen => _systemOpen;

    public bool PauseOverlayVisible => _pauseOverlay.Visible;

    public string PauseRibbonText => _pauseRibbon.Text;

    public bool SpeedButtonDisabled => _speedButton.Disabled;

    public string PauseButtonText => _pauseButton.Text;

    /// <summary>smoke/演示用：当前底栏模式对应的 tab 索引。</summary>
    public int TabIndicatorIndex => _tabIndicatorIndex;

    public int TabIndicatorX => _tabIndicator is null ? 0 : Mathf.RoundToInt(_tabIndicator.Position.X);

    public int TabIndicatorWidth => _tabIndicator is null ? 0 : Mathf.RoundToInt(_tabIndicator.Size.X);

    public string GoldDisplayText => _goldLabel.Text;

    public bool InfoPanelVisible => _infoPanel.Visible;

    public bool BuildingPanelOpen => _infoPanel.BuildingOpen;

    public bool AnimalPanelOpen => _infoPanel.AnimalOpen;

    public bool PlotPanelOpen => _infoPanel.PlotOpen;

    public bool InfoProgressVisible => _infoPanel.ProgressVisible;

    public double InfoProgressValue => _infoPanel.ProgressValue;

    public bool InfoStatusTagVisible => _infoPanel.StatusTagVisible;

    public string InfoStatusTagText => _infoPanel.StatusTagText;

    public string InfoStatusTagVariation => _infoPanel.StatusTagVariation;

    public string InfoStateText => _infoPanel.StateText;

    public string InfoValueText => _infoPanel.ValueText;

    public bool InfoActionVisible => _infoPanel.ActionVisible;

    public bool InfoActionDisabled => _infoPanel.ActionDisabled;

    public string InfoActionText => _infoPanel.ActionText;

    public bool ShopOpen => _shopPanel.Visible;

    public int ShopRowCount => _shopPanel.RowCount;

    public bool WeatherDetailOpen => _weatherPanel.IsOpen;

    /// <summary>顶栏单行天气文案；多字名只显示首字，完整名在 Tooltip / WeatherPanel。</summary>
    public string WeatherLabelText => _weatherLabel.Text;

    /// <summary>天气入口的 Tooltip，始终写完整天气名。</summary>
    public string WeatherChipTooltip => _weatherBox.TooltipText;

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
        ApplyBottomLayout();
        ScheduleTabIndicator(animate: false);
        RefreshOrder();
        RefreshHarvestBadge();
        RefreshFeedBadge();
        RefreshWaterBadge();
        RefreshOpportunities();
    }

    public void SetGold(long gold)
    {
        bool first = _lastGold == long.MinValue;
        if (!first && gold != _lastGold)
        {
            ShowGoldFloat(gold - _lastGold);
        }

        _lastGold = gold;
        AnimateGold(gold, first);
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

    /// <summary>顶栏金币 0.2s 滚动；首次绑定与 reduced motion 直接写目标值。</summary>
    private void AnimateGold(long target, bool first)
    {
        _goldTween?.Kill();
        _goldTween = null;
        if (first || UiMotion.ReducedMotion || _goldShown == target)
        {
            _goldShown = target;
            _goldLabel.Text = "金币 " + target;
            return;
        }

        long from = _goldShown;
        _goldTween = CreateTween();
        _goldTween.TweenMethod(
                Callable.From<double>(value =>
                {
                    _goldShown = (long)Math.Round(value);
                    _goldLabel.Text = "金币 " + _goldShown;
                }),
                from,
                target,
                0.2f)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        _goldTween.TweenCallback(Callable.From(() =>
        {
            _goldShown = target;
            _goldLabel.Text = "金币 " + target;
            _goldTween = null;
        }));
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
            ApplyWeatherName(null);
            _weatherIcon.SetWeather("unknown");
            if (_weatherPanel.IsOpen)
            {
                _weatherPanel.Refresh();
            }

            return;
        }

        WeatherDef definition = _host.Simulation.Content.Weathers[weatherHandle];
        ApplyWeatherName(definition.Name);
        _weatherIcon.SetWeather(definition.Id);
        if (_weatherPanel.IsOpen)
        {
            _weatherPanel.Refresh();
        }
    }

    /// <summary>
    /// fontcheck 用：只改顶栏单行天气显示，不读世界、不改模拟状态、不动天气图标。
    /// 结束后可调 <see cref="RefreshWeather"/> 从当前模拟恢复现场。
    /// </summary>
    public void PreviewWeatherName(string name)
    {
        ApplyWeatherName(name);
    }

    /// <summary>从当前模拟重读天气并恢复顶栏文案/图标；不预测天气、不改状态。</summary>
    public void RefreshWeather()
    {
        if (_host is not null
            && _host.Simulation.World.TryFirst<WeatherState>(out EntityId weather))
        {
            SetWeather(_host.Simulation.World.Get<WeatherState>(weather).WeatherHandle);
            return;
        }

        ApplyWeatherName(null);
        _weatherIcon.SetWeather("unknown");
        if (_weatherPanel.IsOpen)
        {
            _weatherPanel.Refresh();
        }
    }

    /// <summary>顶栏天气单行只显示首字；完整名始终进 Tooltip，WeatherPanel 不受影响。</summary>
    private void ApplyWeatherName(string? name)
    {
        _weatherLabel.Text = "天气 " + TopBarText.WeatherInline(name);
        _weatherBox.TooltipText = TopBarText.WeatherTooltip(name);
    }

    public void SetSpeed(int speed)
    {
        _speed = speed;
        _speedButton.Text = "速度 " + speed + "×";
    }

    public void SetPaused(bool paused)
    {
        _pauseButton.Text = paused ? "继续" : "暂停";
        _speedButton.Disabled = paused;
        _pauseOverlay.Visible = paused;
    }

    public void ShowPlot(PlotInfo info)
    {
        CancelBuildMode();
        CloseItems();
        _shopPanel.ClosePanel();
        _requestPanel.ClosePanel();
        _skillShopPanel.ClosePanel();
        CloseBible();
        _logPanel.ClosePanel();
        _workerPanel.ClosePanel();
        CloseGrowthDetail();
        CloseItemDetail();
        _growthPanel.ClosePanel();
        _townPanel.ClosePanel();
        _tourPanel.ClosePanel();
        _contestPanel.ClosePanel();
        _selectedPlot = info.IsEmpty ? 0 : info.PlotValue;
        _itemPanel.SetTargetPlot(_selectedPlot);
        _infoPanel.ShowPlot(info);
        ShowPlotTag(info);
        ApplyBottomLayout();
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
        CloseBible();
        _logPanel.ClosePanel();
        _workerPanel.ClosePanel();
        CloseGrowthDetail();
        CloseItemDetail();
        _growthPanel.ClosePanel();
        _townPanel.ClosePanel();
        _tourPanel.ClosePanel();
        _contestPanel.ClosePanel();
        _selectedPlot = 0;
        _itemPanel.SetTargetPlot(0);
        _infoPanel.ShowBuilding(info);
        HidePlotTag();
        ApplyBottomLayout();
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
        CloseBible();
        _logPanel.ClosePanel();
        _workerPanel.ClosePanel();
        CloseGrowthDetail();
        CloseItemDetail();
        _growthPanel.ClosePanel();
        _townPanel.ClosePanel();
        _tourPanel.ClosePanel();
        _contestPanel.ClosePanel();
        _selectedPlot = 0;
        _itemPanel.SetTargetPlot(0);
        _infoPanel.ShowAnimal(info);
        HidePlotTag();
        ApplyBottomLayout();
        UpdateButtons();
    }

    public void ClearSelection()
    {
        CancelBuildMode();
        _selectedPlot = 0;
        _itemPanel.SetTargetPlot(0);
        _infoPanel.Clear();
        HidePlotTag();
        ApplyBottomLayout();
        UpdateButtons();
    }

    /// <summary>smoke/演示用：走与点击按钮完全相同的信号链路。</summary>
    public void PressInfoAction() => _infoPanel.PressAction();

    public void ShowNotice(string text) => ShowNotice(text, ToastKind.Info);

    /// <summary>按语义色入队飘字；批量操作用 Failure 只报一条，不刷屏。</summary>
    public void ShowNotice(string text, ToastKind kind)
    {
        if (_noticeMuted || string.IsNullOrEmpty(text))
        {
            return;
        }

        _noticeTotal++;
        if (_noticeTimer > 0f)
        {
            if (_notices.Count >= MaxNoticeQueue)
            {
                _notices.Dequeue();
            }

            _notices.Enqueue((text, kind));
            return;
        }

        ShowNoticeNow(text, kind);
    }

    /// <summary>批量命令期间屏蔽逐条飘字，结束后只由调用方补汇总与失败提示。</summary>
    public void BeginNoticeBatch() => _noticeMuted = true;

    public void EndNoticeBatch() => _noticeMuted = false;

    public void OnTicked(long tick)
    {
        if (tick % 10 != 0)
        {
            return;
        }

        if (SoakDebugMask == -1)
        {
            return;
        }

        if ((SoakDebugMask & 1) == 0) UpdateButtons();
        // 订单条每 10 tick 对账一次：跨天后的剩余天数与过期状态要跟着走。
        if ((SoakDebugMask & 2) == 0) RefreshOrder();
        if ((SoakDebugMask & 4) == 0) RefreshHarvestBadge();
        if ((SoakDebugMask & 8) == 0) RefreshFeedBadge();
        if ((SoakDebugMask & 16) == 0) RefreshWaterBadge();
        if ((SoakDebugMask & 32) == 0) RefreshOpportunities();
        if ((SoakDebugMask & 64) == 0) RefreshSeedGridIfNeeded();
        if ((SoakDebugMask & 128) == 0) _infoPanel.OnTicked();
        if ((SoakDebugMask & 256) == 0) ApplyBottomLayout();
        if ((SoakDebugMask & 512) == 0) RefreshPlotTagFromWorld();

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
        if (tick % 20 == 0 && (SoakDebugMask & 1024) == 0)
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

    /// <summary>底栏切换后重排金色指示条；布局未完成时 deferred 会再对齐一次。</summary>
    private void ScheduleTabIndicator(bool animate)
    {
        Callable.From(() => UpdateTabIndicator(animate)).CallDeferred();
    }

    /// <summary>Container 布局/安全区变化后把指示条重新贴回当前 tab。</summary>
    private void SyncTabIndicator()
    {
        if (_tabIndicator is null || _tabTween is not null)
        {
            return;
        }

        Button? tab = TabForMode(_mode);
        if (tab is null || tab.Size.X <= 0f)
        {
            return;
        }

        float targetX = Mathf.Round(tab.Position.X);
        float targetWidth = Mathf.Round(tab.Size.X);
        if (Mathf.IsEqualApprox(_tabIndicator.Position.X, targetX)
            && Mathf.IsEqualApprox(_tabIndicator.Size.X, targetWidth))
        {
            return;
        }

        _tabIndicator.Size = new Vector2(targetWidth, 4f);
        _tabIndicator.Position = new Vector2(targetX, 0f);
    }

    /// <summary>指示条宽度贴当前 tab，X 用 0.1s cubic ease-out 滑动并逐帧取整。</summary>
    private void UpdateTabIndicator(bool animate)
    {
        Button? tab = TabForMode(_mode);
        if (tab is null)
        {
            return;
        }

        float width = Mathf.Round(tab.Size.X);
        if (width <= 0f)
        {
            return;
        }

        _tabIndicator.Size = new Vector2(width, 4f);
        float targetX = Mathf.Round(tab.Position.X);
        if (!animate || UiMotion.ReducedMotion)
        {
            _tabTween?.Kill();
            _tabTween = null;
            _tabIndicator.Position = new Vector2(targetX, 0f);
            return;
        }

        if (Mathf.IsEqualApprox(_tabIndicator.Position.X, targetX))
        {
            return;
        }

        _tabTween?.Kill();
        float from = _tabIndicator.Position.X;
        _tabTween = CreateTween();
        _tabTween.TweenMethod(
                Callable.From<float>(x => _tabIndicator.Position = new Vector2(Mathf.Round(x), 0f)),
                from,
                targetX,
                0.1f)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        _tabTween.TweenCallback(Callable.From(() =>
        {
            _tabIndicator.Position = new Vector2(targetX, 0f);
            _tabTween = null;
        }));
    }

    private Button? TabForMode(BottomMode mode) => mode switch
    {
        BottomMode.Action => _actionTab,
        BottomMode.Warehouse => _warehouseTab,
        BottomMode.Seed => _seedTab,
        BottomMode.Items => _itemTab,
        BottomMode.Build => _buildTab,
        _ => null,
    };
}
