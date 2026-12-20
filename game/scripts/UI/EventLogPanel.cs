using System;
using System.Collections.Generic;
using Funfun.Game.Assets;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Sim;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 事件日志：只读 Content.EventLogs 模板与 World 里的 EventLogEntry，
/// 按 Seq 降序展示最近 MaxRows 条；顶部分类 tab 按模板 Kind 过滤，
/// 搜索框按行显示文本子串过滤（与分类叠加）。
/// 文本与数值全部来自模拟层，面板不拼业务文案、不解析内容。
/// </summary>
public partial class EventLogPanel : PanelContainer
{
    /// <summary>固定面板高度（设计像素）：与图鉴等底部停靠面板一致。</summary>
    public const float PanelHeight = 324f;

    /// <summary>分类 tab 行高（设计像素）。</summary>
    public const float FilterRowHeight = 64f;

    private const int MaxRows = 20;

    // 复用 HUD 正文金与仓库/图鉴面板的灰色，不引入新配色。
    private static readonly Color TextColor = UiStyles.Ink;
    private static readonly Color MutedColor = UiStyles.Muted;

    /// <summary>
    /// Kind → tab 标签的固定映射；未收录的 Kind 原样显示，不翻译、不猜测业务含义。
    /// </summary>
    private static readonly Dictionary<string, string> KindLabels = new()
    {
        ["farm"] = "农场",
        ["market"] = "市场",
        ["animal"] = "动物",
        ["shop"] = "商店",
    };

    [Signal]
    public delegate void CloseRequestedEventHandler();

    [Signal]
    public delegate void NextStepRequestedEventHandler(string target);

    private readonly List<Label> _rows = new();
    private readonly List<Button> _filterButtons = new();
    private readonly List<string> _filterKinds = new();
    private readonly ButtonGroup _filterGroup = new() { AllowUnpress = false };
    private Tween? _slideTween;
    private bool _shown;
    private Label _title = null!;
    private Button _closeButton = null!;
    private HBoxContainer _filterRow = null!;
    private VBoxContainer _rowBox = null!;
    private EmptyState _emptyState = null!;
    private SimHost? _host;
    private string _filter = string.Empty;
    private string _search = string.Empty;
    private bool _searchEmpty;
    private LineEdit _searchEdit = null!;
    private Button _searchClear = null!;

    public bool IsOpen => _shown;

    public int RowCount => _rows.Count;

    /// <summary>首行文案（最新一条）；空表为空字符串，供 smoke/fontcheck 断言。</summary>
    public string TopText => _rows.Count > 0 ? _rows[0].Text : string.Empty;

    /// <summary>当前分类；空字符串表示「全部」。</summary>
    public string Filter => _filter;

    /// <summary>归一后的搜索词（Trim + ToLowerInvariant）；smoke 断言。</summary>
    public string ActiveSearch => _search;

    /// <summary>搜索框原始文本（LineEdit.Text）；smoke 断言。</summary>
    public string SearchText => _searchEdit is null ? string.Empty : _searchEdit.Text;

    /// <summary>当前空态是否由搜索无命中触发（世界空 > 搜索空 > 分类空）。</summary>
    public bool SearchEmpty => _searchEmpty;

    public LineEdit SearchFieldNode => _searchEdit;

    public Button SearchClearButtonNode => _searchClear;

    public bool EmptyVisible => _emptyState.Visible;

    public string EmptyMessage => _emptyState.MessageText;

    public string EmptyActionText => _emptyState.ActionText;

    public bool PressEmptyAction() => _emptyState.PressAction();

    /// <summary>分类 tab 数（含「全部」）。</summary>
    public int FilterTabCount => _filterButtons.Count;

    public override void _Ready()
    {
        _title = GetNode<Label>("LogVBox/HeaderRow/LogTitle");
        _closeButton = GetNode<Button>("LogVBox/HeaderRow/LogCloseButton");
        _filterRow = GetNode<HBoxContainer>("LogVBox/FilterRow");
        _rowBox = GetNode<VBoxContainer>("LogVBox/LogScroll/LogRows");
        _searchEdit = GetNode<LineEdit>("LogVBox/LogSearchRow/LogSearchEdit");
        _searchClear = GetNode<Button>("LogVBox/LogSearchRow/LogSearchClearButton");
        _emptyState = new EmptyState { Visible = false };
        _rowBox.AddChild(_emptyState);
        Modulate = new Color(1f, 1f, 1f, 0f);
        _closeButton.Pressed += () => EmitSignal(SignalName.CloseRequested);
        _searchEdit.TextChanged += OnSearchChanged;
        _searchEdit.TextSubmitted += OnSearchSubmitted;
        _searchClear.Pressed += ClearSearch;
    }

    public void Bind(SimHost host)
    {
        _host = host;
        _filter = string.Empty;
        _search = string.Empty;
        _searchEmpty = false;
        if (_searchEdit.Text.Length > 0)
        {
            _searchEdit.Text = string.Empty;
        }

        BuildFilterTabs();
        Refresh();
    }

    /// <summary>HUD 主题统一入口：标题与关闭按钮；分类 tab 在建立时各自套样式。</summary>
    public void ApplyStyles()
    {
        UiStyles.ApplyLabel(_title, UiStyles.LabelTier.Body, UiStyles.LabelRole.Ink);
        UiStyles.ApplyCloseButton(_closeButton);
        UiStyles.ApplyCompactButtonStyle(_searchClear);
    }

    /// <summary>
    /// 切换分类：空字符串表示「全部」。同步按下态但不触发 Pressed，
    /// 避免按钮回调和 SetFilter 互相递归；内容为空表时照常重建。
    /// </summary>
    public void SetFilter(string kind)
    {
        kind ??= string.Empty;
        if (kind == _filter)
        {
            SyncFilterButtons();
            return;
        }

        _filter = kind;
        SyncFilterButtons();
        Refresh();
    }

    /// <summary>按行显示文本搜索：归一后值变化才刷新；只改表现层可见集合，不写盘、不发命令。</summary>
    public void SetSearch(string text)
    {
        string raw = text ?? string.Empty;
        _searchEdit.Text = raw;
        SyncSearchFrom(raw);
    }

    /// <summary>清空搜索词（等同输入空串），走 SetSearch 同一刷新路径。</summary>
    public void ClearSearch() => SetSearch(string.Empty);

    /// <summary>走 SearchClearButton.Pressed 真实信号链路清空搜索。</summary>
    public void PressSearchClear() => _searchClear.EmitSignal(Button.SignalName.Pressed);

    private void OnSearchChanged(string newText) => SyncSearchFrom(newText);

    private void OnSearchSubmitted(string newText) => SyncSearchFrom(newText);

    private void SyncSearchFrom(string? text)
    {
        string normalized = NormalizeSearch(text);
        if (normalized == _search)
        {
            return;
        }

        _search = normalized;
        Refresh();
    }

    /// <summary>过滤后未截断的条数（供 smoke 使用）。</summary>
    public int FilteredTotal()
    {
        if (_host is null)
        {
            return 0;
        }

        IReadOnlyList<EntityId> entities = _host.Simulation.World.EntitiesWith<EventLogEntry>();
        int total = 0;
        for (int i = 0; i < entities.Count; i++)
        {
            if (_host.Simulation.World.TryGet(entities[i], out EventLogEntry entry)
                && (_filter.Length == 0 || ResolveKind(entry) == _filter)
                && MatchesSearch(RowText(entry), _search))
            {
                total++;
            }
        }

        return total;
    }

    /// <summary>重新读取日志实体并按 Seq 降序重建行；每次清空重建，不累积旧行。</summary>
    public void Refresh()
    {
        ClearRows();
        if (_host is null)
        {
            return;
        }

        IReadOnlyList<EntityId> entities = _host.Simulation.World.EntitiesWith<EventLogEntry>();
        var entries = new List<EventLogEntry>(entities.Count);
        for (int i = 0; i < entities.Count; i++)
        {
            if (_host.Simulation.World.TryGet(entities[i], out EventLogEntry entry))
            {
                entries.Add(entry);
            }
        }

        entries.Sort((a, b) => b.Seq.CompareTo(a.Seq));
        if (entries.Count == 0)
        {
            _searchEmpty = false;
            ConfigureEmpty("还没有记录，去地里忙活一下吧", "去种地", "seeds", null);
            return;
        }

        List<EventLogEntry> byKind = entries;
        if (_filter.Length > 0)
        {
            byKind = new List<EventLogEntry>();
            for (int i = 0; i < entries.Count; i++)
            {
                if (ResolveKind(entries[i]) == _filter)
                {
                    byKind.Add(entries[i]);
                }
            }
        }

        List<EventLogEntry> visible = byKind;
        if (_search.Length > 0)
        {
            visible = new List<EventLogEntry>();
            for (int i = 0; i < byKind.Count; i++)
            {
                if (MatchesSearch(RowText(byKind[i]), _search))
                {
                    visible.Add(byKind[i]);
                }
            }
        }

        if (visible.Count == 0)
        {
            // 空态优先级：世界空 > 搜索空 > 分类空。
            _searchEmpty = _search.Length > 0;
            if (_searchEmpty)
            {
                ConfigureEmpty("没有匹配的记录", "清除搜索", string.Empty, ClearSearch);
            }
            else
            {
                ConfigureEmpty("这一类还没有记录", "看全部", string.Empty, () => SetFilter(string.Empty));
            }

            return;
        }

        _searchEmpty = false;
        int count = Math.Min(MaxRows, visible.Count);
        for (int i = 0; i < count; i++)
        {
            AddRow(RowText(visible[i]), TextColor);
        }
    }

    /// <summary>0.15 秒从操作栏后方向上滑入并淡入；已打开时只刷新内容。</summary>
    public void OpenPanel()
    {
        Refresh();
        if (_shown)
        {
            return;
        }

        PanelChrome.Open(this, ref _slideTween, PanelHeight, ref _shown);
    }

    /// <summary>0.15 秒下滑淡出，结束后才真正隐藏。</summary>
    public void ClosePanel()
    {
        if (!Visible || !_shown)
        {
            Visible = false;
            return;
        }

        PanelChrome.Close(this, ref _slideTween, PanelHeight, ref _shown);
    }

    /// <summary>
    /// tab 必须等 Bind 拿到内容表后才能建：第一个固定「全部」，其余按
    /// Content.EventLogs 的声明顺序收集首次出现的非空 Kind。
    /// </summary>
    private void BuildFilterTabs()
    {
        foreach (Node child in _filterRow.GetChildren())
        {
            _filterRow.RemoveChild(child);
            child.QueueFree();
        }

        _filterButtons.Clear();
        _filterKinds.Clear();
        if (_host is null)
        {
            return;
        }

        AddFilterButton(string.Empty, "全部");

        IContentTable<EventLogDef> defs = _host.Simulation.Content.EventLogs;
        for (int i = 0; i < defs.Count; i++)
        {
            string kind = defs[i].Kind ?? string.Empty;
            if (kind.Length == 0 || _filterKinds.Contains(kind))
            {
                continue;
            }

            AddFilterButton(kind, KindLabels.TryGetValue(kind, out string? label) ? label : kind);
        }

        _filterButtons[0].ButtonPressed = true;
    }

    private void AddFilterButton(string kind, string label)
    {
        var button = new TouchTarget
        {
            Text = label,
            ToggleMode = true,
            ButtonGroup = _filterGroup,
            CustomMinimumSize = new Vector2(120f, FilterRowHeight),
            ClipText = true,
        };
        UiStyles.ApplyDenseButtonStyle(button);
        button.Pressed += () => SetFilter(kind);
        _filterRow.AddChild(button);
        _filterButtons.Add(button);
        _filterKinds.Add(kind);
    }

    private void SyncFilterButtons()
    {
        for (int i = 0; i < _filterButtons.Count; i++)
        {
            bool pressed = _filterKinds[i] == _filter;
            if (_filterButtons[i].ButtonPressed != pressed)
            {
                _filterButtons[i].ButtonPressed = pressed;
            }
        }
    }

    private string ResolveKind(EventLogEntry entry)
    {
        if (_host is null)
        {
            return string.Empty;
        }

        IContentTable<EventLogDef> defs = _host.Simulation.Content.EventLogs;
        if (!defs.Contains(entry.LogHandle))
        {
            return string.Empty;
        }

        return defs[entry.LogHandle].Kind ?? string.Empty;
    }

    private string ResolveText(EventLogEntry entry)
    {
        if (_host is null)
        {
            return string.Empty;
        }

        IContentTable<EventLogDef> defs = _host.Simulation.Content.EventLogs;
        if (!defs.Contains(entry.LogHandle))
        {
            return "记录 #" + entry.Seq;
        }

        EventLogDef definition = defs[entry.LogHandle];
        string text = string.IsNullOrEmpty(definition.Text) ? definition.Name : definition.Text;
        return (text ?? string.Empty).Replace("{0}", entry.Value.ToString());
    }

    /// <summary>日志行完整显示文本；AddRow 与搜索共用，保证「搜到的就是看到的」。</summary>
    private string RowText(EventLogEntry entry) =>
        "第 " + (entry.DayIndex + 1) + " 天 · " + ResolveText(entry);

    /// <summary>搜索词归一：两侧去空白 + 小写（不区分大小写子串匹配）。</summary>
    private static string NormalizeSearch(string? text) =>
        (text ?? string.Empty).Trim().ToLowerInvariant();

    /// <summary>行文本子串匹配：空查询全通过；不匹配 Kind/tab 标签。</summary>
    private static bool MatchesSearch(string rowText, string normalizedQuery)
    {
        if (normalizedQuery.Length == 0)
        {
            return true;
        }

        return rowText.ToLowerInvariant()
            .Contains(normalizedQuery, StringComparison.Ordinal);
    }

    private void ConfigureEmpty(string message, string actionText, string target, System.Action? localAction)
    {
        _emptyState.Configure(
            ResourceCatalog.Instance.KitIcon("log"),
            message,
            actionText,
            localAction ?? (() => EmitSignal(SignalName.NextStepRequested, target)));
        _rowBox.MoveChild(_emptyState, _rowBox.GetChildCount() - 1);
    }

    private void AddRow(string text, Color color)
    {
        var label = new Label
        {
            Text = text,
            ClipText = true,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        UiStyles.ApplyStateLabel(label, color);
        UiStyles.ApplyEllipsis(label);
        _rowBox.AddChild(label);
        _rows.Add(label);
    }

    private void ClearRows()
    {
        foreach (Node child in _rowBox.GetChildren())
        {
            if (child == _emptyState)
            {
                continue;
            }

            _rowBox.RemoveChild(child);
            child.QueueFree();
        }

        _rows.Clear();
        _emptyState.Visible = false;
    }

}
