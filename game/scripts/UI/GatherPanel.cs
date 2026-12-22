using System;
using System.Collections.Generic;
using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Rules;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 采集点面板：按 <c>Content.GatheringNodes</c> 列出每个采集点的可采 / 冷却 / 季节关闭状态。
/// 状态文案来自 <see cref="SimHost.ValidateGather"/> 与 <c>Rules.Production</c>，
/// 点按钮只发信号，不直接执行命令、不改采集点状态。
/// </summary>
public partial class GatherPanel : PanelContainer
{
    /// <summary>与委托/工人面板同一停靠位：固定高度，不挤压底部操作栏。</summary>
    public const float PanelHeight = 388f;

    private const float SearchRowHeight = 56f;

    /// <summary>排序档：默认（内容表原序）、名称、每次金币升序、每次金币降序。</summary>
    public const string SortDefault = "";

    public const string SortName = "name";

    public const string SortGoldAsc = "goldAsc";

    public const string SortGoldDesc = "goldDesc";

    [Signal]
    public delegate void GatherRequestedEventHandler(string nodeId);

    [Signal]
    public delegate void GatherDetailRequestedEventHandler(string nodeId);

    [Signal]
    public delegate void GatherAllRequestedEventHandler();

    [Signal]
    public delegate void CloseRequestedEventHandler();

    [Signal]
    public delegate void NextStepRequestedEventHandler(string target);

    private sealed class Row
    {
        public string NodeId = string.Empty;
        public string NameText = string.Empty;
        public long Gold;
        public Control Parent = null!;
        public Label Info = null!;
        public Button Detail = null!;
        public Button Gather = null!;
        public bool NameMatched;
    }

    private readonly List<Row> _rows = new();
    private readonly ButtonGroup _filterGroup = new() { AllowUnpress = false };
    private readonly List<Button> _filterButtons = new();
    private readonly List<string> _filterKeys = new();
    private Label _title = null!;
    private Label _goldLabel = null!;
    private VBoxContainer _rowBox = null!;
    private HBoxContainer _filterRow = null!;
    private Button _closeButton = null!;
    private Button _gatherAllButton = null!;
    private EmptyState _filterEmpty = null!;
    private HBoxContainer _searchRow = null!;
    private LineEdit _searchEdit = null!;
    private Button _searchClear = null!;
    private EmptyState _searchEmpty = null!;
    private Tween? _slideTween;
    private bool _shown;
    private SimHost? _host;
    private long _gold;
    private int _readyCount;
    private string _filter = string.Empty;
    private bool _filterEmptyActive;
    private string _search = string.Empty;
    private bool _searchEmptyActive;
    private int _searchMatchCount;
    private Button _sortButton = null!;
    private string _sort = string.Empty;

    public int RowCount => _rows.Count;

    public int ReadyCount => _readyCount;

    public Button GatherAllButtonNode => _gatherAllButton;

    public string GatherAllLabel => _gatherAllButton.Text;

    public bool GatherAllEnabled => _gatherAllButton.Disabled == false;

    /// <summary>当前采集点状态筛选；空字符串表示「全部」，"ready" 可采，"cooldown" 冷却，"closed" 季节关闭。</summary>
    public string Filter => _filter;

    /// <summary>状态筛选按钮数（全部 / 可采 / 冷却 / 季节关闭）。</summary>
    public int FilterTabCount => _filterButtons.Count;

    public HBoxContainer FilterRowNode => _filterRow;

    public string FilterButtonTextAt(int index) =>
        index >= 0 && index < _filterButtons.Count ? _filterButtons[index].Text : string.Empty;

    public bool FilterButtonPressedAt(int index) =>
        index >= 0 && index < _filterButtons.Count && _filterButtons[index].ButtonPressed;

    public Button FilterButtonNodeAt(int index) =>
        index >= 0 && index < _filterButtons.Count ? _filterButtons[index] : null!;

    /// <summary>状态筛选后无可见行（且非内容空）时的筛选空态标记。</summary>
    public bool FilterEmpty => _filterEmptyActive;

    /// <summary>状态筛选空态节点当前是否显示。</summary>
    public bool FilterEmptyVisible => _filterEmpty is not null && _filterEmpty.Visible;

    public string FilterEmptyText => _filterEmpty?.MessageText ?? string.Empty;

    public string FilterEmptyActionText => _filterEmpty?.ActionText ?? string.Empty;

    public Button FilterEmptyActionNode =>
        _filterEmpty?.GetNodeOrNull<Button>("Action")!;

    /// <summary>归一后的名称搜索词（Trim + ToLowerInvariant）；smoke 断言。</summary>
    public string Search => _search;

    /// <summary>搜索框原始文本（LineEdit.Text）；smoke 断言。</summary>
    public string SearchText => _searchEdit?.Text ?? string.Empty;

    /// <summary>最近一次 Refresh 只按名称命中的行数（不含状态筛选）。</summary>
    public int SearchMatchCount => _searchMatchCount;

    /// <summary>名称搜索非空且无命中行时的搜索空态标记。</summary>
    public bool SearchEmpty => _searchEmptyActive;

    /// <summary>搜索空态节点当前是否显示。</summary>
    public bool SearchEmptyVisible => _searchEmpty is not null && _searchEmpty.Visible;

    public string SearchEmptyText => _searchEmpty?.MessageText ?? string.Empty;

    public string SearchEmptyActionText => _searchEmpty?.ActionText ?? string.Empty;

    public Button SearchEmptyActionNode =>
        _searchEmpty?.GetNodeOrNull<Button>("Action")!;

    public LineEdit SearchFieldNode => _searchEdit;

    public Button SearchClearButtonNode => _searchClear;

    public HBoxContainer SearchRowNode => _searchRow;

    /// <summary>当前排序档（"" / "name" / "goldAsc" / "goldDesc"）；smoke 断言。</summary>
    public string Sort => _sort;

    /// <summary>排序按钮当前文案；smoke/fontcheck 断言。</summary>
    public string SortLabel => _sortButton?.Text ?? string.Empty;

    /// <summary>排序按钮节点（smoke/fontcheck 检查矩形与信号用）。</summary>
    public Button SortButtonNode => _sortButton;

    /// <summary>视觉第 index 位（从 0 起）的采集点 Id；越界或该位是空态节点返回空串。</summary>
    public string GatherRowIdAt(int index)
    {
        if (_rowBox is null || index < 0 || index >= _rowBox.GetChildCount())
        {
            return string.Empty;
        }

        Node child = _rowBox.GetChild(index);
        for (int i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].Parent == child)
            {
                return _rows[i].NodeId;
            }
        }

        return string.Empty;
    }

    /// <summary>状态筛选后的可见行数。</summary>
    public int VisibleRowCount
    {
        get
        {
            int visible = 0;
            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].Parent.Visible)
                {
                    visible++;
                }
            }

            return visible;
        }
    }

    /// <summary>断言入口：某采集点行（外层容器）当前是否可见。</summary>
    public bool RowVisible(string nodeId) => FindRow(nodeId)?.Parent.Visible ?? false;

    public override void _Ready()
    {
        _title = GetNode<Label>("GatherVBox/HeaderRow/GatherTitle");
        _goldLabel = GetNode<Label>("GatherVBox/HeaderRow/GatherGoldLabel");
        _gatherAllButton = GetNode<Button>("GatherVBox/HeaderRow/GatherAllButton");
        _closeButton = GetNode<Button>("GatherVBox/HeaderRow/GatherCloseButton");
        _rowBox = GetNode<VBoxContainer>("GatherVBox/GatherScroll/GatherRows");
        _filterRow = GetNode<HBoxContainer>("GatherVBox/GatherFilterRow");
        _searchRow = GetNode<HBoxContainer>("GatherVBox/GatherSearchRow");
        _searchEdit = GetNode<LineEdit>("GatherVBox/GatherSearchRow/GatherSearchEdit");
        _searchClear = GetNode<Button>("GatherVBox/GatherSearchRow/GatherSearchClearButton");
        Modulate = new Color(1f, 1f, 1f, 0f);
        UiStyles.ApplyDenseButtonStyle(_gatherAllButton);
        _gatherAllButton.Pressed += () => EmitSignal(SignalName.GatherAllRequested);
        _closeButton.Pressed += () => EmitSignal(SignalName.CloseRequested);
        _searchEdit.TextChanged += OnSearchChanged;
        _searchEdit.TextSubmitted += OnSearchSubmitted;
        _searchClear.Pressed += ClearSearch;
        BuildFilterButtons();
    }

    public void Bind(SimHost host)
    {
        _host = host;
        _filter = string.Empty;
        _filterEmptyActive = false;
        _search = string.Empty;
        _sort = string.Empty;
        _searchEmptyActive = false;
        _searchMatchCount = 0;
        SyncFilterButtons();
        SyncSortButton();
        if (_searchEdit is not null && _searchEdit.Text.Length > 0)
        {
            _searchEdit.Text = string.Empty;
        }

        if (_searchEmpty is null)
        {
            _searchEmpty = PanelChrome.MakeEmptyState(
                "seed",
                "没有匹配的条目",
                "清除搜索",
                ClearSearch);
            _searchEmpty.Name = "EmptyStateSearch";
            _searchEmpty.Visible = false;
            AddChild(_searchEmpty);
        }

        if (_filterEmpty is null)
        {
            _filterEmpty = PanelChrome.MakeEmptyState(
                "seed",
                "这一类还没有采集点",
                "看全部",
                ResetFilterToAll);
            _filterEmpty.Name = "EmptyStateFilter";
            AddChild(_filterEmpty);
        }

        _searchEmpty.Visible = false;
        _filterEmpty.Visible = false;
        BuildRows();
        ApplyStyles();
        Refresh();
    }

    /// <summary>切到指定状态筛选档（"" / "ready" / "cooldown" / "closed"，其余归一为 ""）。</summary>
    public void SetFilter(string key)
    {
        key ??= string.Empty;
        if (key != "ready" && key != "cooldown" && key != "closed")
        {
            key = string.Empty;
        }

        if (key == _filter)
        {
            SyncFilterButtons();
            return;
        }

        _filter = key;
        SyncFilterButtons();
        Refresh();
    }

    /// <summary>状态筛选复位回「全部」。</summary>
    public void ResetFilterToAll() => SetFilter(string.Empty);

    /// <summary>走某个筛选按钮的 Pressed 真实信号链路。</summary>
    public void PressFilter(int index)
    {
        if (index < 0 || index >= _filterButtons.Count)
        {
            return;
        }

        _filterButtons[index].EmitSignal(Button.SignalName.Pressed);
    }

    /// <summary>走筛选空态「看全部」按钮的 Pressed 真实信号链路。</summary>
    public void PressFilterEmptyAction()
    {
        FilterEmptyActionNode?.EmitSignal(Button.SignalName.Pressed);
    }

    /// <summary>按名称搜索：归一后值变化才刷新；只改表现层可见性，不写盘、不发命令。</summary>
    public void SetSearch(string text)
    {
        string raw = text ?? string.Empty;
        if (_searchEdit is not null)
        {
            _searchEdit.Text = raw;
        }

        SyncSearchFrom(raw);
    }

    /// <summary>清空搜索词（等同输入空串），走 SetSearch 同一刷新路径。</summary>
    public void ClearSearch() => SetSearch(string.Empty);

    /// <summary>走搜索清除按钮 Pressed 真实信号链路清空搜索。</summary>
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

    /// <summary>搜索词归一：两侧去空白 + 小写（不区分大小写子串匹配）。</summary>
    private static string NormalizeSearch(string? text) =>
        (text ?? string.Empty).Trim().ToLowerInvariant();

    /// <summary>采集点名称子串匹配：空查询全通过；内容名称为空按不命中处理。</summary>
    private static bool MatchesName(string? name, string normalizedSearch) =>
        normalizedSearch.Length == 0
        || (name ?? string.Empty).ToLowerInvariant()
            .Contains(normalizedSearch, StringComparison.Ordinal);

    private void BuildFilterButtons()
    {
        if (_filterButtons.Count > 0)
        {
            return;
        }

        AddFilterButton(string.Empty, "全部", 88f);
        AddFilterButton("ready", "可采", 120f);
        AddFilterButton("cooldown", "冷却", 120f);
        AddFilterButton("closed", "季节关闭", 144f);
        _filterButtons[0].ButtonPressed = true;

        _sortButton = new TouchTarget
        {
            Name = "GatherSortButton",
            Text = "排序：默认",
            CustomMinimumSize = new Vector2(170f, 56f),
            ClipText = true,
        };
        UiStyles.ApplyCompactButtonStyle(_sortButton);
        _sortButton.Pressed += CycleSort;
        _filterRow.AddChild(_sortButton);
        SyncSortButton();
    }

    private void AddFilterButton(string key, string label, float width)
    {
        var button = new TouchTarget
        {
            Text = label,
            ToggleMode = true,
            ButtonGroup = _filterGroup,
            CustomMinimumSize = new Vector2(width, 56f),
            ClipText = true,
        };
        UiStyles.ApplyCompactButtonStyle(button);
        button.Pressed += () => SetFilter(key);
        _filterRow.AddChild(button);
        _filterButtons.Add(button);
        _filterKeys.Add(key);
    }

    private void SyncFilterButtons()
    {
        for (int i = 0; i < _filterButtons.Count; i++)
        {
            bool pressed = _filterKeys[i] == _filter;
            if (_filterButtons[i].ButtonPressed != pressed)
            {
                _filterButtons[i].ButtonPressed = pressed;
            }
        }
    }

    /// <summary>四档循环：默认 → 名称 → 金币↑ → 金币↓ → 默认。</summary>
    public void CycleSort()
    {
        string next = _sort switch
        {
            SortDefault => SortName,
            SortName => SortGoldAsc,
            SortGoldAsc => SortGoldDesc,
            _ => SortDefault,
        };
        SetSort(next);
    }

    /// <summary>
    /// 切换排序档：只改 _rowBox 子节点顺序，保留搜索 / 筛选 / 行文案与可用性；
    /// 空值或未知模式归一为默认（内容表原序）。
    /// </summary>
    public void SetSort(string? sort)
    {
        string normalized = NormalizeSort(sort);
        if (normalized == _sort)
        {
            SyncSortButton();
            return;
        }

        _sort = normalized;
        SyncSortButton();
        Refresh();
    }

    /// <summary>排序键归一：Trim + 小写；仅 name / goldasc / golddesc 有效，其余一律默认。</summary>
    private static string NormalizeSort(string? sort)
    {
        string key = (sort ?? string.Empty).Trim().ToLowerInvariant();
        return key switch
        {
            "name" => SortName,
            "goldasc" => SortGoldAsc,
            "golddesc" => SortGoldDesc,
            _ => SortDefault,
        };
    }

    private void SyncSortButton()
    {
        if (_sortButton is null)
        {
            return;
        }

        string label = _sort switch
        {
            SortName => "名称",
            SortGoldAsc => "金币↑",
            SortGoldDesc => "金币↓",
            _ => "默认",
        };
        string text = "排序：" + label;
        if (_sortButton.Text != text)
        {
            _sortButton.Text = text;
        }
    }

    /// <summary>
    /// 行全序比较：最终用原内容索引 ia.CompareTo(ib) 兜底，保证等值行顺序确定；
    /// 只读内容表既有 Name / GatherGold，不重算任何规则数值。
    /// </summary>
    private int CompareRows(int ia, int ib)
    {
        Row left = _rows[ia];
        Row right = _rows[ib];
        int primary = _sort switch
        {
            SortName => string.CompareOrdinal(
                left.NameText.ToLowerInvariant(),
                right.NameText.ToLowerInvariant()),
            SortGoldAsc => left.Gold.CompareTo(right.Gold),
            SortGoldDesc => right.Gold.CompareTo(left.Gold),
            _ => 0,
        };
        if (primary != 0)
        {
            return primary;
        }

        if (_sort == SortName)
        {
            int nameTie = string.CompareOrdinal(left.NameText, right.NameText);
            if (nameTie != 0)
            {
                return nameTie;
            }
        }

        return ia.CompareTo(ib);
    }

    /// <summary>按 _sort 重排 _rowBox 子节点顺序；_rows 保持内容表原序，不重建行、不动可见性。</summary>
    private void ApplySortOrder()
    {
        if (_rowBox is null || _rows.Count == 0)
        {
            return;
        }

        var order = new List<int>(_rows.Count);
        for (int i = 0; i < _rows.Count; i++)
        {
            order.Add(i);
        }

        order.Sort(CompareRows);
        for (int pos = 0; pos < order.Count; pos++)
        {
            _rowBox.MoveChild(_rows[order[pos]].Parent, pos);
        }
    }

    public void SetGold(long gold)
    {
        _gold = gold;
        _goldLabel.Text = "金币 " + gold;
    }

    /// <summary>按 Validate 与只读规则重读每一行；不缓存本地可用性判断。</summary>
    public void Refresh()
    {
        if (_host is null)
        {
            return;
        }

        _goldLabel.Text = "金币 " + _gold;
        IContent content = _host.Simulation.Content;
        int ready = 0;
        _searchMatchCount = 0;
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            if (!content.GatheringNodes.TryGet(row.NodeId, out GatheringNodeDef? definition, out int handle)
                || definition is null)
            {
                row.Info.Text = "—";
                row.Gather.Disabled = true;
                row.NameMatched = false;
                row.Parent.Visible = false;
                continue;
            }

            row.NameMatched = MatchesName(definition.Name, _search);
            if (row.NameMatched)
            {
                _searchMatchCount++;
            }

            CommandResult check = _host.ValidateGather(definition.Id);
            if (check.IsSuccess)
            {
                ready++;
            }

            string state = RowState(check);
            row.Parent.Visible = row.NameMatched
                && (_filter.Length == 0 || state == _filter);
            row.Info.Text = definition.Name
                + " · " + GatherDetailText.KindTextOf(definition.Kind)
                + " · " + StateText(check, definition, handle);
            row.Gather.Disabled = !check.IsSuccess;
        }

        ApplySortOrder();
        _readyCount = ready;
        _title.Text = "采集 · 可采 " + ready + "/" + _rows.Count;
        _gatherAllButton.Disabled = _readyCount == 0;
        bool hasAny = _rows.Count > 0;
        bool searchEmpty = hasAny && _search.Length > 0 && _searchMatchCount == 0;
        _searchEmptyActive = searchEmpty;
        _filterEmptyActive = hasAny && _searchMatchCount > 0 && VisibleRowCount == 0;
        if (_searchEmpty is not null)
        {
            _searchEmpty.Visible = searchEmpty;
        }

        if (_filterEmpty is not null)
        {
            _filterEmpty.Visible = !searchEmpty && _filterEmptyActive;
        }
    }

    private static string RowState(CommandResult check)
    {
        if (check.IsSuccess)
        {
            return "ready";
        }

        return check.Error == CommandError.SeasonClosed ? "closed" : "cooldown";
    }

    public bool GatherEnabled(string nodeId) => FindRow(nodeId)?.Gather.Disabled == false;

    /// <summary>行内详情按钮永远可看，不随采集可用性禁用。</summary>
    public bool GatherDetailEnabled(string nodeId) => true;

    public void PressGather(string nodeId) => EmitSignal(SignalName.GatherRequested, nodeId);

    public void PressGatherDetail(string nodeId) =>
        EmitSignal(SignalName.GatherDetailRequested, nodeId);

    /// <summary>smoke/演示用：走与点击「全部采集」完全相同的按下信号链路。</summary>
    public void PressGatherAll() => _gatherAllButton.EmitSignal(Button.SignalName.Pressed);

    public string RowText(string nodeId) => FindRow(nodeId)?.Info.Text ?? string.Empty;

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

    public void ClosePanel()
    {
        if (!Visible || !_shown)
        {
            Visible = false;
            return;
        }

        PanelChrome.Close(this, ref _slideTween, PanelHeight, ref _shown);
    }

    private string StateText(CommandResult check, GatheringNodeDef definition, int handle)
    {
        if (check.IsSuccess)
        {
            int remaining = _host!.Simulation.Rules.Production.NodeRemaining(handle);
            return "可采 " + remaining + "/" + definition.MaxUnits;
        }

        if (check.Error == CommandError.SeasonClosed)
        {
            return "季节关闭";
        }

        if (check.Error == CommandError.NodeNotReady)
        {
            long ticks = _host!.Simulation.Rules.Production.NodeTicksUntilRegrow(handle);
            return ticks >= 0 ? "冷却 " + ticks + " tick" : "已采空";
        }

        return CommandErrorText.Describe(check);
    }

    private void BuildRows()
    {
        foreach (Node child in _rowBox.GetChildren())
        {
            _rowBox.RemoveChild(child);
            child.QueueFree();
        }

        _rows.Clear();
        if (_host is null)
        {
            return;
        }

        IContentTable<GatheringNodeDef> nodes = _host.Simulation.Content.GatheringNodes;
        for (int handle = 0; handle < nodes.Count; handle++)
        {
            _rowBox.AddChild(MakeRow(nodes[handle]));
        }

        if (nodes.Count == 0)
        {
            _rowBox.AddChild(PanelChrome.MakeEmptyState(
                "seed",
                "附近没有可采集的点",
                "去种地",
                () => EmitSignal(SignalName.NextStepRequested, "seeds")));
        }
    }

    private HBoxContainer MakeRow(GatheringNodeDef definition)
    {
        var parent = new HBoxContainer { CustomMinimumSize = new Vector2(0, 52) };
        parent.AddThemeConstantOverride("separation", 8);

        var info = new Label
        {
            CustomMinimumSize = new Vector2(0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        UiStyles.ApplyEllipsis(info);
        string nodeId = definition.Id;
        var detail = new TouchTarget { Text = "详情", CustomMinimumSize = new Vector2(96, 48) };
        detail.Pressed += () => EmitSignal(SignalName.GatherDetailRequested, nodeId);
        var gather = new TouchTarget { Text = "采集", CustomMinimumSize = new Vector2(104, 48) };
        gather.Pressed += () => PressGather(nodeId);

        parent.AddChild(info);
        parent.AddChild(detail);
        parent.AddChild(gather);
        _rows.Add(new Row
        {
            NodeId = nodeId,
            NameText = definition.Name ?? string.Empty,
            Gold = definition.GatherGold,
            Parent = parent,
            Info = info,
            Detail = detail,
            Gather = gather,
        });
        return parent;
    }

    private Row? FindRow(string nodeId)
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].NodeId == nodeId)
            {
                return _rows[i];
            }
        }

        return null;
    }

    private void ApplyStyles()
    {
        Color text = UiStyles.Ink;
        UiStyles.ApplyLabel(_title, UiStyles.LabelTier.Body, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_goldLabel, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        UiStyles.ApplyDenseButtonStyle(_gatherAllButton);
        UiStyles.ApplyCloseButton(_closeButton);
        UiStyles.ApplyCompactButtonStyle(_searchClear);
        if (_sortButton is not null)
        {
            UiStyles.ApplyCompactButtonStyle(_sortButton);
        }

        for (int i = 0; i < _rows.Count; i++)
        {
            UiStyles.ApplyLabel(_rows[i].Info, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);
            UiStyles.ApplyCompactButtonStyle(_rows[i].Detail);
            UiStyles.ApplyCompactButtonStyle(_rows[i].Gather);
        }

        for (int i = 0; i < _filterButtons.Count; i++)
        {
            UiStyles.ApplyCompactButtonStyle(_filterButtons[i]);
        }
    }

}
