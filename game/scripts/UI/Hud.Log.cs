using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Sim;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的事件日志部分：面板引用、开合互斥、分类筛选与未读红点。</summary>
public partial class Hud
{
    private EventLogPanel _logPanel = null!;
    private Button _logButton = null!;
    private PanelContainer _logBadge = null!;
    private Label _logBadgeLabel = null!;
    private long _lastSeenSeq;
    private int _unreadCount;

    [Signal]
    public delegate void LogRequestedEventHandler();

    /// <summary>逻辑开合状态（淡出动画期间 Visible 仍为 true，断言用这个）。</summary>
    public bool LogOpen => _logPanel.IsOpen;

    public int LogRowCount => _logPanel.RowCount;

    public string LogTopText => _logPanel.TopText;

    /// <summary>上次打开日志之后新增的记录条数（未读红点）。</summary>
    public int UnreadCount => _unreadCount;

    public bool UnreadVisible => _logBadge.Visible;

    public string UnreadText => _logBadgeLabel.Text;

    public string LogFilter => _logPanel.Filter;

    public bool LogEmptyVisible => _logPanel.EmptyVisible;

    public string LogEmptyMessage => _logPanel.EmptyMessage;

    public string LogEmptyActionText => _logPanel.EmptyActionText;

    public bool PressLogEmptyAction() => _logPanel.PressEmptyAction();

    public int LogFilterTabs => _logPanel.FilterTabCount;

    /// <summary>归一后的日志搜索词（Trim + ToLowerInvariant）；smoke/fontcheck 断言。</summary>
    public string LogSearch => _logPanel.ActiveSearch;

    /// <summary>搜索框原始文本（LineEdit.Text）；smoke 断言。</summary>
    public string LogSearchText => _logPanel.SearchText;

    /// <summary>当前空态是否由日志搜索无命中触发；smoke/fontcheck 断言。</summary>
    public bool LogSearchEmpty => _logPanel.SearchEmpty;

    public LineEdit LogSearchField => _logPanel.SearchFieldNode;

    public Button LogSearchClearButton => _logPanel.SearchClearButtonNode;

    /// <summary>按行显示文本搜索日志；只读过滤，不发命令、不写盘。</summary>
    public void SetLogSearch(string text) => _logPanel.SetSearch(text);

    public void ClearLogSearch() => _logPanel.ClearSearch();

    public void PressLogSearchClear() => _logPanel.PressSearchClear();

    /// <summary>_Ready 期间从场景树取日志面板与未读红点节点，只此一处初始化。</summary>
    private void ReadyLog()
    {
        _logPanel = GetNode<EventLogPanel>("SafeMargin/VBox/InfoSlot/LogPanel");
        _logButton = GetNode<Button>("SafeMargin/VBox/TopBar/TopVBox/TopRow/LogButton");
        _logBadge = GetNode<PanelContainer>(
            "SafeMargin/VBox/TopBar/TopVBox/TopRow/LogButton/LogBadge");
        _logBadgeLabel = _logBadge.GetNode<Label>("LogBadgeLabel");
        _logBadge.Visible = false;
    }

    /// <summary>未读红点文字：白字压红底（红底来自 Hud.tscn 的 StyleBoxFlat）。</summary>
    private void ApplyLogBadgeStyle()
    {
        _logBadgeLabel.ThemeTypeVariation = "BadgeLabel";
    }

    /// <summary>打开日志；与信息/仓库/商店/委托/技能/图鉴面板互斥。打开即视为已读。</summary>
    public void OpenLog()
    {
        _infoPanel.Clear();
        _shopPanel.ClosePanel();
        _requestPanel.ClosePanel();
        _skillShopPanel.ClosePanel();
        CloseBible();
        SetMode(BottomMode.Action);
        _logPanel.OpenPanel();
        MarkLogsSeen();
    }

    public void CloseLog() => _logPanel.ClosePanel();

    public void RefreshLog() => _logPanel.Refresh();

    /// <summary>切换日志分类；未读水位不受筛选影响。</summary>
    public void SetLogFilter(string kind)
    {
        _logPanel.SetFilter(kind);
        RefreshLogBadge();
    }

    /// <summary>
    /// 未读 = Seq 大于上次已读水位的记录条数。只读 EventLogEntry.Seq，
    /// 不解析文本、不算业务数值；打开面板或读档后从 0 起算。
    /// </summary>
    public void RefreshLogBadge()
    {
        if (_host is null)
        {
            return;
        }

        int unread = CountLogsAfter(_lastSeenSeq);
        _unreadCount = unread;
        _logBadgeLabel.Text = unread > 9 ? "9+" : unread.ToString();
        _logBadge.Visible = unread > 0;
    }

    /// <summary>把当前最大 Seq 记为已读水位，红点清零隐藏。</summary>
    public void MarkLogsSeen()
    {
        _lastSeenSeq = MaxLogSeq();
        _unreadCount = 0;
        _logBadge.Visible = false;
        _logBadgeLabel.Text = string.Empty;
    }

    private long MaxLogSeq()
    {
        if (_host is null)
        {
            return 0;
        }

        long max = 0;
        foreach (EntityId entity in _host.Simulation.World.EntitiesWith<EventLogEntry>())
        {
            if (_host.Simulation.World.TryGet(entity, out EventLogEntry entry) && entry.Seq > max)
            {
                max = entry.Seq;
            }
        }

        return max;
    }

    private int CountLogsAfter(long seq)
    {
        if (_host is null)
        {
            return 0;
        }

        int count = 0;
        foreach (EntityId entity in _host.Simulation.World.EntitiesWith<EventLogEntry>())
        {
            if (_host.Simulation.World.TryGet(entity, out EventLogEntry entry) && entry.Seq > seq)
            {
                count++;
            }
        }

        return count;
    }

    private void OnLogMenuPressed()
    {
        CloseSystemPanel();
        EmitSignal(SignalName.LogRequested);
    }
}
