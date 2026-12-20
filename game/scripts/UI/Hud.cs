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

    /// <summary>道具面板高度：标题 + 搜索行 + 类型筛选行 + 滚动区。</summary>
    private const float BottomItemHeight = 322f;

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





}
