using System;
using System.Collections.Generic;
using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Rules;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 观光面板：按 Content.Tours 列出评分、发现条件、执行费与状态。
/// 发现与执行都只发信号；是否可执行只读 SimHost 的 Validate 包装，
/// 不把发现条件或冷却判定复制到表现层。
/// </summary>
public partial class TourPanel : PanelContainer
{
    /// <summary>与城镇 / 成长面板同一停靠位：固定高度，靠滚动容纳观光点。</summary>
    public const float PanelHeight = 508f;

    private const float FilterRowHeight = 56f;
    private const float SearchRowHeight = 56f;

    /// <summary>排序档：默认（内容表原序）、名称、执行费升序、执行费降序。</summary>
    public const string SortDefault = "";

    public const string SortName = "name";

    public const string SortCostAsc = "costAsc";

    public const string SortCostDesc = "costDesc";

    [Signal]
    public delegate void DiscoverRequestedEventHandler();

    [Signal]
    public delegate void TourRequestedEventHandler(string tourId);

    [Signal]
    public delegate void TourDetailRequestedEventHandler(string tourId);

    [Signal]
    public delegate void CloseRequestedEventHandler();

    [Signal]
    public delegate void NextStepRequestedEventHandler(string target);

    private sealed class Row
    {
        public string Id = string.Empty;
        public string Name = string.Empty;
        public long Cost;
        public bool Valid;
        public bool Undiscovered;
        public bool DiscoveredReady;
        public bool CoolingShown;
        public bool NameMatched;
        public Label Info = null!;
        public Button Detail = null!;
        public Button Action = null!;
    }

    private readonly List<Row> _rows = new();
    private readonly ButtonGroup _filterGroup = new() { AllowUnpress = false };
    private readonly List<Button> _filterButtons = new();
    private readonly List<string> _filterKeys = new();
    private Label _title = null!;
    private Label _goldLabel = null!;
    private VBoxContainer _list = null!;
    private HBoxContainer _filterRow = null!;
    private EmptyState _filterEmpty = null!;
    private HBoxContainer _searchRow = null!;
    private LineEdit _searchEdit = null!;
    private Button _searchClear = null!;
    private EmptyState _searchEmpty = null!;
    private Button _discoverButton = null!;
    private Button _closeButton = null!;
    private Tween? _slideTween;
    private bool _shown;
    private SimHost? _host;
    private long _gold;
    private string _filter = string.Empty;
    private bool _filterEmptyActive;
    private string _search = string.Empty;
    private bool _searchEmptyActive;
    private int _searchMatchCount;
    private int _visibleRows;
    private Button _sortButton = null!;
    private string _sort = string.Empty;

    public int RowCount => _rows.Count;

    public bool DiscoverEnabled => !_discoverButton.Disabled;

    /// <summary>归一后的名称搜索词（Trim + ToLowerInvariant）；smoke 断言。</summary>
    public string Search => _search;

    /// <summary>搜索框原始文本（LineEdit.Text）；smoke 断言。</summary>
    public string SearchText => _searchEdit?.Text ?? string.Empty;

    /// <summary>最近一次 Refresh 按名称命中的有效行数（不受状态筛选影响）。</summary>
    public int SearchMatchCount => _searchMatchCount;

    /// <summary>名称搜索非空且无有效命中行时的搜索空态标记。</summary>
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

    /// <summary>当前状态筛选；空字符串表示「全部」，其余为 undiscovered / discovered / cooldown。</summary>
    public string Filter => _filter;

    /// <summary>状态筛选按钮数（全部 / 未发现 / 已发现 / 冷却中）。</summary>
    public int FilterTabCount => _filterButtons.Count;

    public HBoxContainer FilterRowNode => _filterRow;

    public string FilterButtonTextAt(int index) =>
        index >= 0 && index < _filterButtons.Count ? _filterButtons[index].Text : string.Empty;

    public bool FilterButtonPressedAt(int index) =>
        index >= 0 && index < _filterButtons.Count && _filterButtons[index].ButtonPressed;

    public Button FilterButtonNodeAt(int index) =>
        index >= 0 && index < _filterButtons.Count ? _filterButtons[index] : null!;

    /// <summary>状态筛选后无可见行（且内容表非空）时的筛选空态标记。</summary>
    public bool FilterEmpty => _filterEmptyActive;

    /// <summary>筛选空态节点当前是否显示。</summary>
    public bool FilterEmptyVisible => _filterEmpty is not null && _filterEmpty.Visible;

    public string FilterEmptyText => _filterEmpty?.MessageText ?? string.Empty;

    public string FilterEmptyActionText => _filterEmpty?.ActionText ?? string.Empty;

    public Button FilterEmptyActionNode =>
        _filterEmpty?.GetNodeOrNull<Button>("Action")!;

    /// <summary>当前筛选下可见的行根节点数；行数恒为内容表条数。</summary>
    public int VisibleRowCount => _visibleRows;

    public bool RowVisible(string tourId) =>
        FindRow(tourId) is Row row
        && row.Info.GetParent() is Control parent
        && parent.Visible;

    /// <summary>当前排序档（"" / "name" / "costAsc" / "costDesc"）；smoke 断言。</summary>
    public string Sort => _sort;

    /// <summary>排序按钮当前文案；smoke/fontcheck 断言。</summary>
    public string SortLabel => _sortButton?.Text ?? string.Empty;

    /// <summary>排序按钮节点（smoke/fontcheck 检查矩形与信号用）。</summary>
    public Button SortButtonNode => _sortButton;

    /// <summary>视觉第 index 位（从 0 起）的观光点 Id；越界或该位是空态节点返回空串。</summary>
    public string TourRowIdAt(int index)
    {
        if (_list is null || index < 0 || index >= _list.GetChildCount())
        {
            return string.Empty;
        }

        Node child = _list.GetChild(index);
        for (int i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].Info.GetParent() == child)
            {
                return _rows[i].Id;
            }
        }

        return string.Empty;
    }

    public override void _Ready()
    {
        _title = GetNode<Label>("TourVBox/HeaderRow/TourTitle");
        _goldLabel = GetNode<Label>("TourVBox/HeaderRow/TourGoldLabel");
        _discoverButton = GetNode<Button>("TourVBox/HeaderRow/TourDiscoverButton");
        _closeButton = GetNode<Button>("TourVBox/HeaderRow/TourCloseButton");
        _filterRow = GetNode<HBoxContainer>("TourVBox/TourFilterRow");
        _searchRow = GetNode<HBoxContainer>("TourVBox/TourSearchRow");
        _searchEdit = GetNode<LineEdit>("TourVBox/TourSearchRow/TourSearchEdit");
        _searchClear = GetNode<Button>("TourVBox/TourSearchRow/TourSearchClearButton");
        _list = GetNode<VBoxContainer>("TourVBox/TourScroll/TourRows/TourList");
        Modulate = new Color(1f, 1f, 1f, 0f);
        _discoverButton.Pressed += () => EmitSignal(SignalName.DiscoverRequested);
        _closeButton.Pressed += () => EmitSignal(SignalName.CloseRequested);
        _searchEdit.TextChanged += OnSearchChanged;
        _searchEdit.TextSubmitted += OnSearchSubmitted;
        _searchClear.Pressed += ClearSearch;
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
        if (_searchEdit is not null && _searchEdit.Text.Length > 0)
        {
            _searchEdit.Text = string.Empty;
        }

        if (_searchEmpty is null)
        {
            _searchEmpty = PanelChrome.MakeEmptyState(
                "star",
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
                "star",
                "这一类还没有条目",
                "看全部",
                ResetFilterToAll);
            _filterEmpty.Name = "EmptyStateFilter";
            AddChild(_filterEmpty);
            _filterEmpty.Visible = false;
        }

        _searchEmpty.Visible = false;
        BuildRows();
        BuildFilterButtons();
        SyncFilterButtons();
        SyncSortButton();
        ApplyStyles();
        Refresh();
    }

    /// <summary>切到指定状态筛选档（"" / "undiscovered" / "discovered" / "cooldown"，其余归一为 ""）。</summary>
    public void SetFilter(string? key)
    {
        key ??= string.Empty;
        if (key != "undiscovered" && key != "discovered" && key != "cooldown")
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

    /// <summary>观光点名称子串匹配：空查询全通过；内容缺失行按空名不匹配处理。</summary>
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
        AddFilterButton("undiscovered", "未发现", 144f);
        AddFilterButton("discovered", "已发现", 144f);
        AddFilterButton("cooldown", "冷却中", 144f);
        _filterButtons[0].ButtonPressed = true;

        _sortButton = new TouchTarget
        {
            Name = "TourSortButton",
            Text = "排序：默认",
            CustomMinimumSize = new Vector2(170f, FilterRowHeight),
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
            Name = "TourFilterButton" + _filterButtons.Count,
            Text = label,
            ToggleMode = true,
            ButtonGroup = _filterGroup,
            CustomMinimumSize = new Vector2(width, FilterRowHeight),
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

    /// <summary>空筛选全通过；否则内容缺失行不匹配，按未发现 / 已发现且未冷却 / 冷却中三档判定。</summary>
    private bool RowMatchesFilter(Row row)
    {
        if (_filter.Length == 0)
        {
            return true;
        }

        if (!row.Valid)
        {
            return false;
        }

        return (_filter == "undiscovered" && row.Undiscovered)
            || (_filter == "discovered" && row.DiscoveredReady)
            || (_filter == "cooldown" && row.CoolingShown);
    }

    /// <summary>四档循环：默认 → 名称 → 费用↑ → 费用↓ → 默认。</summary>
    public void CycleSort()
    {
        string next = _sort switch
        {
            SortDefault => SortName,
            SortName => SortCostAsc,
            SortCostAsc => SortCostDesc,
            _ => SortDefault,
        };
        SetSort(next);
    }

    /// <summary>
    /// 切换排序档：只改 _list 子节点顺序，保留搜索 / 筛选 / 行文案与可用性；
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

    /// <summary>排序键归一：Trim + 小写；仅 name / costasc / costdesc 有效，其余一律默认。</summary>
    private static string NormalizeSort(string? sort)
    {
        string key = (sort ?? string.Empty).Trim().ToLowerInvariant();
        return key switch
        {
            "name" => SortName,
            "costasc" => SortCostAsc,
            "costdesc" => SortCostDesc,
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
            SortCostAsc => "费用↑",
            SortCostDesc => "费用↓",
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
    /// 只读内容表既有 Name / ExecCost，不重算任何规则数值。
    /// </summary>
    private int CompareRows(int ia, int ib)
    {
        Row left = _rows[ia];
        Row right = _rows[ib];
        int primary = _sort switch
        {
            SortName => string.CompareOrdinal(
                left.Name.ToLowerInvariant(),
                right.Name.ToLowerInvariant()),
            SortCostAsc => left.Cost.CompareTo(right.Cost),
            SortCostDesc => right.Cost.CompareTo(left.Cost),
            _ => 0,
        };
        if (primary != 0)
        {
            return primary;
        }

        if (_sort == SortName)
        {
            int nameTie = string.CompareOrdinal(left.Name, right.Name);
            if (nameTie != 0)
            {
                return nameTie;
            }
        }

        return ia.CompareTo(ib);
    }

    /// <summary>按 _sort 重排 _list 子节点顺序；_rows 保持内容表原序，不重建行、不动可见性。</summary>
    private void ApplySortOrder()
    {
        if (_list is null || _rows.Count == 0)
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
            if (_rows[order[pos]].Info.GetParent() is Control rowRoot)
            {
                _list.MoveChild(rowRoot, pos);
            }
        }
    }

    public void SetGold(long gold)
    {
        _gold = gold;
        _goldLabel.Text = "金币 " + gold;
    }

    /// <summary>重读观光点状态；评分 / 发现 / 冷却全部取 Rules.Tours，按钮可用性取 Validate。</summary>
    public void Refresh()
    {
        if (_host is null)
        {
            return;
        }

        _goldLabel.Text = "金币 " + _gold;
        ISimulation simulation = _host.Simulation;
        ITourRules tours = simulation.Rules.Tours;
        int discovered = tours.FoundCount();
        int finished = tours.FinishedCount();
        _searchMatchCount = 0;
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            if (!simulation.Content.Tours.TryGet(row.Id, out TourDef? definition, out int handle)
                || definition is null)
            {
                row.Info.Text = "—";
                row.Action.Disabled = true;
                row.Valid = false;
                row.Undiscovered = false;
                row.DiscoveredReady = false;
                row.CoolingShown = false;
                row.NameMatched = _search.Length == 0;
                continue;
            }

            bool nameMatched = MatchesName(definition.Name, _search);
            row.NameMatched = nameMatched;
            if (nameMatched)
            {
                _searchMatchCount++;
            }

            bool isDiscovered = tours.IsTourDiscovered(handle);
            bool cooldown = tours.IsTourOnCooldown(handle);
            row.Valid = true;
            row.Undiscovered = !isDiscovered;
            row.DiscoveredReady = isDiscovered && !cooldown;
            row.CoolingShown = isDiscovered && cooldown;
            TourState state = StateOf(simulation, handle);
            string status;
            if (!isDiscovered)
            {
                status = "未发现";
            }
            else
            {
                string history = state.ExecNum > 0
                    ? "已执行 " + state.ExecNum + " 次 · 最佳 " + state.BestScore
                    : "已发现";
                status = cooldown ? "冷却中 · " + history : history;
            }

            row.Info.Text = definition.Name
                + " · 评分 " + tours.TourScore(handle)
                + " · " + ConditionText(simulation.Content, definition)
                + " · 执行 " + definition.ExecCost + " 金 · " + status;
            row.Action.Text = !isDiscovered ? "未发现" : cooldown ? "冷却中" : "观光";
            row.Action.Disabled = !isDiscovered || cooldown || !_host.CanExecuteTour(definition.Id);
        }

        int visible = 0;
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            bool show = row.NameMatched && RowMatchesFilter(row);
            if (row.Info.GetParent() is Control rowRoot && rowRoot.Visible != show)
            {
                rowRoot.Visible = show;
            }

            if (show)
            {
                visible++;
            }
        }

        ApplySortOrder();
        _visibleRows = visible;
        bool hasAny = _rows.Count > 0;
        bool searchEmpty = hasAny && _search.Length > 0 && _searchMatchCount == 0;
        _searchEmptyActive = searchEmpty;
        _filterEmptyActive = hasAny && _searchMatchCount > 0 && visible == 0;
        if (_searchEmpty is not null)
        {
            _searchEmpty.Visible = searchEmpty;
        }

        if (_filterEmpty is not null)
        {
            _filterEmpty.Visible = !searchEmpty && _filterEmptyActive;
        }

        _title.Text = "观光 · 已发现 " + discovered + "/" + _rows.Count
            + " · 已执行 " + finished + "/" + _rows.Count;
        _discoverButton.Disabled = _rows.Count == 0 || discovered >= _rows.Count;
    }

    public string TourRowText(string tourId) =>
        FindRow(tourId)?.Info.Text ?? string.Empty;

    public bool TourActionEnabled(string tourId) =>
        FindRow(tourId)?.Action.Disabled == false;

    /// <summary>行内详情按钮永远可看，只要该行存在就不禁用。</summary>
    public bool TourDetailEnabled(string tourId) => FindRow(tourId) is not null;

    public void PressTour(string tourId)
    {
        if (FindRow(tourId) is not null)
        {
            EmitSignal(SignalName.TourRequested, tourId);
        }
    }

    public void PressTourDetail(string tourId)
    {
        if (FindRow(tourId) is not null)
        {
            EmitSignal(SignalName.TourDetailRequested, tourId);
        }
    }

    public void PressDiscover()
    {
        if (!_discoverButton.Disabled)
        {
            EmitSignal(SignalName.DiscoverRequested);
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

    public void ClosePanel()
    {
        if (!Visible || !_shown)
        {
            Visible = false;
            return;
        }

        PanelChrome.Close(this, ref _slideTween, PanelHeight, ref _shown);
    }

    private void BuildRows()
    {
        foreach (Node child in _list.GetChildren())
        {
            _list.RemoveChild(child);
            child.QueueFree();
        }

        _rows.Clear();
        if (_host is null)
        {
            return;
        }

        IContent content = _host.Simulation.Content;
        for (int handle = 0; handle < content.Tours.Count; handle++)
        {
            TourDef definition = content.Tours[handle];
            _list.AddChild(MakeRow(definition));
        }

        if (content.Tours.Count == 0)
        {
            _list.AddChild(PanelChrome.MakeEmptyState(
                "star",
                "还没有发现观光点",
                "去建造",
                () => EmitSignal(SignalName.NextStepRequested, "build")));
        }
    }

    private HBoxContainer MakeRow(TourDef definition)
    {
        string id = definition.Id;
        var parent = new HBoxContainer { CustomMinimumSize = new Vector2(0, 54) };
        parent.AddThemeConstantOverride("separation", 8);

        var info = new Label
        {
            CustomMinimumSize = new Vector2(0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        UiStyles.ApplyEllipsis(info);
        var detail = new TouchTarget { Text = "详情", CustomMinimumSize = new Vector2(96, 48) };
        detail.Pressed += () => EmitSignal(SignalName.TourDetailRequested, id);
        var action = new TouchTarget { Text = "观光", CustomMinimumSize = new Vector2(112, 48) };
        action.Pressed += () => EmitSignal(SignalName.TourRequested, id);

        parent.AddChild(info);
        parent.AddChild(detail);
        parent.AddChild(action);
        _rows.Add(new Row
        {
            Id = id,
            Name = definition.Name ?? string.Empty,
            Cost = definition.ExecCost,
            Info = info,
            Detail = detail,
            Action = action,
        });
        return parent;
    }

    /// <summary>显示用的执行次数与最佳评分；从不参与可用性判定。</summary>
    internal static TourState StateOf(ISimulation simulation, int tourHandle)
    {
        IReadOnlyList<EntityId> entities = simulation.World.EntitiesWith<TourState>();
        for (int i = 0; i < entities.Count; i++)
        {
            TourState state = simulation.World.Get<TourState>(entities[i]);
            if (state.TourHandle == tourHandle)
            {
                return state;
            }
        }

        return default;
    }

    public static string ConditionText(IContent content, TourDef definition)
    {
        var parts = new List<string>();
        if (definition.MinBuildings > 0)
        {
            parts.Add("建筑 " + definition.MinBuildings + " 栋");
        }

        if (!string.IsNullOrEmpty(definition.DiscoverBuilding))
        {
            parts.Add(content.Buildings.TryGet(
                    definition.DiscoverBuilding,
                    out BuildingDef? building,
                    out _)
                && building is not null
                    ? building.Name
                    : definition.DiscoverBuilding);
        }

        if (!string.IsNullOrEmpty(definition.DiscoverCrop))
        {
            parts.Add("仓库有 " + (content.Crops.TryGet(
                    definition.DiscoverCrop,
                    out CropDef? crop,
                    out _)
                && crop is not null
                    ? crop.Name
                    : definition.DiscoverCrop));
        }

        return parts.Count == 0 ? "无条件" : "发现：" + string.Join("、", parts);
    }

    private Row? FindRow(string id)
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            if (string.Equals(_rows[i].Id, id, StringComparison.Ordinal))
            {
                return _rows[i];
            }
        }

        return null;
    }

    private void ApplyStyles()
    {
        UiStyles.ApplyLabel(_title, UiStyles.LabelTier.Body, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_goldLabel, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        UiStyles.ApplyCloseButton(_closeButton);
        UiStyles.ApplyCompactButtonStyle(_discoverButton);
        UiStyles.ApplyCompactButtonStyle(_searchClear);
        if (_sortButton is not null)
        {
            UiStyles.ApplyCompactButtonStyle(_sortButton);
        }

        for (int i = 0; i < _filterButtons.Count; i++)
        {
            UiStyles.ApplyCompactButtonStyle(_filterButtons[i]);
        }

        for (int i = 0; i < _rows.Count; i++)
        {
            UiStyles.ApplyLabel(_rows[i].Info, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);
            UiStyles.ApplyCompactButtonStyle(_rows[i].Detail);
            UiStyles.ApplyCompactButtonStyle(_rows[i].Action);
        }
    }

}
