using System;
using System.Collections.Generic;
using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Rules;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 成长面板：上半区执照、下半区研究树。所有状态与可用性只读
/// <c>Rules.Unlocks</c> 与 SimHost 的 Validate 包装；点按钮只发信号，
/// 不直接执行命令、不把解锁判定复制到表现层。
/// </summary>
public partial class GrowthPanel : PanelContainer
{
    /// <summary>与工人 / 车库面板同一停靠位：固定高度，靠滚动容纳执照 + 研究。</summary>
    public const float PanelHeight = 508f;

    private const float FilterRowHeight = 56f;
    private const float SearchRowHeight = 56f;

    /// <summary>排序档：默认（内容表 / 研究树原序）、名称、费用升序、费用降序。</summary>
    public const string SortDefault = "";

    public const string SortName = "name";

    public const string SortCostAsc = "costAsc";

    public const string SortCostDesc = "costDesc";

    [Signal]
    public delegate void BuyLicenseRequestedEventHandler(string licenseId);

    [Signal]
    public delegate void BuyResearchRequestedEventHandler(string researchId);

    [Signal]
    public delegate void LicenseDetailRequestedEventHandler(string licenseId);

    [Signal]
    public delegate void ResearchDetailRequestedEventHandler(string researchId);

    [Signal]
    public delegate void CloseRequestedEventHandler();

    [Signal]
    public delegate void NextStepRequestedEventHandler(string target);

    private sealed class Row
    {
        public string Id = string.Empty;
        public string NameText = string.Empty;
        public long Cost;
        public bool Research;
        public bool Done;
        public bool CanBuy;
        public bool NameMatched;
        public Label Info = null!;
        public Button Detail = null!;
        public Button Action = null!;
    }

    private readonly List<Row> _licenseRows = new();
    private readonly List<Row> _researchRows = new();
    private readonly ButtonGroup _filterGroup = new() { AllowUnpress = false };
    private readonly List<Button> _filterButtons = new();
    private readonly List<string> _filterKeys = new();
    private Label _title = null!;
    private Label _goldLabel = null!;
    private Label _licenseTitle = null!;
    private Label _researchTitle = null!;
    private ScrollContainer _scroll = null!;
    private VBoxContainer _licenseList = null!;
    private VBoxContainer _researchList = null!;
    private HBoxContainer _filterRow = null!;
    private EmptyState _filterEmpty = null!;
    private HBoxContainer _searchRow = null!;
    private LineEdit _searchEdit = null!;
    private Button _searchClear = null!;
    private EmptyState _searchEmpty = null!;
    private Label _guidance = null!;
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
    private Button _sortButton = null!;
    private string _sort = string.Empty;

    public int LicenseRowCount => _licenseRows.Count;

    public int ResearchRowCount => _researchRows.Count;

    /// <summary>当前状态筛选；空字符串表示「全部」，"buy" 可买，"done" 已完成。</summary>
    public string Filter => _filter;

    /// <summary>状态筛选按钮数（全部 / 可买 / 已完成）。</summary>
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

    /// <summary>当前排序档（"" / "name" / "costAsc" / "costDesc"）；smoke 断言。</summary>
    public string Sort => _sort;

    /// <summary>排序按钮当前文案；smoke / fontcheck 断言。</summary>
    public string SortLabel => _sortButton?.Text ?? string.Empty;

    /// <summary>排序按钮节点（smoke / fontcheck 检查矩形与信号用）。</summary>
    public Button SortButtonNode => _sortButton;

    /// <summary>视觉第 index 位（从 0 起）的执照 Id；越界 / 非行节点（内容空态）返回空串。</summary>
    public string LicenseIdAt(int index)
    {
        if (index < 0 || index >= _licenseList.GetChildCount())
        {
            return string.Empty;
        }

        Node child = _licenseList.GetChild(index);
        for (int i = 0; i < _licenseRows.Count; i++)
        {
            if ((Control)_licenseRows[i].Info.GetParent() == child)
            {
                return _licenseRows[i].Id;
            }
        }

        return string.Empty;
    }

    /// <summary>视觉第 index 位（从 0 起）的研究 Id；越界 / 非行节点（内容空态）返回空串。</summary>
    public string ResearchIdAt(int index)
    {
        if (index < 0 || index >= _researchList.GetChildCount())
        {
            return string.Empty;
        }

        Node child = _researchList.GetChild(index);
        for (int i = 0; i < _researchRows.Count; i++)
        {
            if ((Control)_researchRows[i].Info.GetParent() == child)
            {
                return _researchRows[i].Id;
            }
        }

        return string.Empty;
    }

    public int VisibleLicenseRowCount
    {
        get
        {
            int visible = 0;
            for (int i = 0; i < _licenseRows.Count; i++)
            {
                if (IsRowVisible(_licenseRows[i]))
                {
                    visible++;
                }
            }

            return visible;
        }
    }

    public int VisibleResearchRowCount
    {
        get
        {
            int visible = 0;
            for (int i = 0; i < _researchRows.Count; i++)
            {
                if (IsRowVisible(_researchRows[i]))
                {
                    visible++;
                }
            }

            return visible;
        }
    }

    /// <summary>状态筛选后的两段可见行合计。</summary>
    public int VisibleRowCount => VisibleLicenseRowCount + VisibleResearchRowCount;

    public bool LicenseTitleVisible => _licenseTitle.Visible;

    public bool ResearchTitleVisible => _researchTitle.Visible;

    private static bool IsRowVisible(Row row) =>
        row.Info.GetParent() is Control parent && parent.Visible;

    public bool LicenseRowVisible(string licenseId) =>
        FindRow(_licenseRows, licenseId) is Row row && IsRowVisible(row);

    public bool ResearchRowVisible(string researchId) =>
        FindRow(_researchRows, researchId) is Row row && IsRowVisible(row);

    public override void _Ready()
    {
        _title = GetNode<Label>("GrowthVBox/HeaderRow/GrowthTitle");
        _goldLabel = GetNode<Label>("GrowthVBox/HeaderRow/GrowthGoldLabel");
        _closeButton = GetNode<Button>("GrowthVBox/HeaderRow/GrowthCloseButton");
        _filterRow = GetNode<HBoxContainer>("GrowthVBox/GrowthFilterRow");
        _searchRow = GetNode<HBoxContainer>("GrowthVBox/GrowthSearchRow");
        _searchEdit = GetNode<LineEdit>("GrowthVBox/GrowthSearchRow/GrowthSearchEdit");
        _searchClear = GetNode<Button>("GrowthVBox/GrowthSearchRow/GrowthSearchClearButton");
        _scroll = GetNode<ScrollContainer>("GrowthVBox/GrowthScroll");
        _licenseTitle = GetNode<Label>("GrowthVBox/GrowthScroll/GrowthRows/LicenseTitle");
        _licenseList = GetNode<VBoxContainer>("GrowthVBox/GrowthScroll/GrowthRows/LicenseList");
        _researchTitle = GetNode<Label>("GrowthVBox/GrowthScroll/GrowthRows/ResearchTitle");
        _researchList = GetNode<VBoxContainer>("GrowthVBox/GrowthScroll/GrowthRows/ResearchList");
        _guidance = PanelChrome.AddGuidance((VBoxContainer)_title.GetParent().GetParent());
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
        _sort = string.Empty;
        _filterEmptyActive = false;
        _search = string.Empty;
        _searchEmptyActive = false;
        _searchMatchCount = 0;
        if (_searchEdit is not null && _searchEdit.Text.Length > 0)
        {
            _searchEdit.Text = string.Empty;
        }

        if (_searchEmpty is null)
        {
            _searchEmpty = PanelChrome.MakeEmptyState(
                "crown",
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
                "crown",
                "这一类还没有条目",
                "看全部",
                ResetFilterToAll);
            _filterEmpty.Name = "EmptyStateFilter";
            AddChild(_filterEmpty);
        }

        _searchEmpty.Visible = false;
        _filterEmpty.Visible = false;
        BuildRows();
        BuildFilterButtons();
        SyncFilterButtons();
        SyncSortButton();
        ApplyStyles();
        Refresh();
    }

    /// <summary>切到指定状态筛选档（"" / "buy" / "done"，其余归一为 ""）。</summary>
    public void SetFilter(string key)
    {
        key ??= string.Empty;
        if (key != "buy" && key != "done")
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

    /// <summary>执照 / 研究名称子串匹配：空查询全通过；内容缺失行按空名不匹配处理。</summary>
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
        AddFilterButton("buy", "可买", 120f);
        AddFilterButton("done", "已完成", 144f);
        _filterButtons[0].ButtonPressed = true;

        _sortButton = new TouchTarget
        {
            Name = "GrowthSortButton",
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
            Name = "GrowthFilterButton" + _filterButtons.Count,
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
    /// 切换排序档：只改 _licenseList / _researchList 子节点顺序，保留搜索 / 筛选 /
    /// 行文案与可用性；空值或未知模式归一为默认（内容表 / 研究树原序）。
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
    /// 只读内容表既有 Name / Cost，不重算任何规则数值。
    /// </summary>
    private int CompareLicenseRows(int ia, int ib) => CompareRows(_licenseRows, ia, ib);

    private int CompareResearchRows(int ia, int ib) => CompareRows(_researchRows, ia, ib);

    private int CompareRows(List<Row> rows, int ia, int ib)
    {
        Row left = rows[ia];
        Row right = rows[ib];
        int primary = _sort switch
        {
            SortName => string.CompareOrdinal(
                left.NameText.ToLowerInvariant(),
                right.NameText.ToLowerInvariant()),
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
            int nameTie = string.CompareOrdinal(left.NameText, right.NameText);
            if (nameTie != 0)
            {
                return nameTie;
            }
        }

        return ia.CompareTo(ib);
    }

    /// <summary>
    /// 按 _sort 分别重排 _licenseList / _researchList 子节点顺序；_licenseRows /
    /// _researchRows 保持原序，不重建行、不动可见性。
    /// </summary>
    private void ApplySortOrder()
    {
        ApplySortOrderToList(_licenseList, _licenseRows, CompareLicenseRows);
        ApplySortOrderToList(_researchList, _researchRows, CompareResearchRows);
    }

    private static void ApplySortOrderToList(
        VBoxContainer list,
        List<Row> rows,
        Comparison<int> comparison)
    {
        if (list is null || rows.Count == 0)
        {
            return;
        }

        var order = new List<int>(rows.Count);
        for (int i = 0; i < rows.Count; i++)
        {
            order.Add(i);
        }

        order.Sort(comparison);
        for (int pos = 0; pos < order.Count; pos++)
        {
            if (rows[order[pos]].Info.GetParent() is Control rowRoot)
            {
                list.MoveChild(rowRoot, pos);
            }
        }
    }

    public void SetGold(long gold)
    {
        _gold = gold;
        _goldLabel.Text = "金币 " + gold;
    }

    /// <summary>重读规则与研究树；按钮可用性全部来自 Validate，不在面板里判金币。</summary>
    public void Refresh()
    {
        if (_host is null)
        {
            return;
        }

        _goldLabel.Text = "金币 " + _gold;
        ISimulation simulation = _host.Simulation;
        IUnlockRules unlocks = simulation.Rules.Unlocks;
        int licensesUnlocked = 0;
        _searchMatchCount = 0;
        string guidance = string.Empty;
        for (int i = 0; i < _licenseRows.Count; i++)
        {
            Row row = _licenseRows[i];
            if (!simulation.Content.Licenses.TryGet(
                    row.Id,
                    out LicenseDef? definition,
                    out int handle)
                || definition is null)
            {
                row.Info.Text = "—";
                row.Action.Disabled = true;
                row.Done = false;
                row.CanBuy = false;
                row.NameMatched = false;
                row.NameText = string.Empty;
                row.Cost = 0;
                ((Control)row.Info.GetParent()).Visible = false;
                continue;
            }

            bool nameMatched = MatchesName(definition.Name, _search);
            row.NameMatched = nameMatched;
            row.NameText = definition.Name ?? string.Empty;
            row.Cost = definition.Cost;
            if (nameMatched)
            {
                _searchMatchCount++;
            }

            bool unlocked = unlocks.IsLicenseUnlocked(handle);
            if (unlocked)
            {
                licensesUnlocked++;
            }

            row.Info.Text = definition.Name
                + " · " + CoverageText(simulation.Content, definition)
                + " · " + (unlocked ? "已解锁" : definition.Cost + " 金");
            row.Action.Text = unlocked ? "已解锁" : "购买";
            CommandResult licenseCheck = _host.ValidateBuyLicense(definition.Id);
            row.Action.Disabled = unlocked || !licenseCheck.IsSuccess;
            row.Done = unlocked;
            row.CanBuy = !unlocked && licenseCheck.IsSuccess;
            if (!unlocked
                && !licenseCheck.IsSuccess
                && guidance.Length == 0
                && CommandErrorText.NeedsGuidance(licenseCheck.Error))
            {
                guidance = CommandErrorText.Guidance(licenseCheck);
            }
        }

        int researchDone = 0;
        for (int i = 0; i < _researchRows.Count; i++)
        {
            Row row = _researchRows[i];
            if (!simulation.Content.Research.TryGet(
                    row.Id,
                    out ResearchDef? definition,
                    out int handle)
                || definition is null)
            {
                row.Info.Text = "—";
                row.Action.Disabled = true;
                row.Done = false;
                row.CanBuy = false;
                row.NameMatched = false;
                row.NameText = string.Empty;
                row.Cost = 0;
                ((Control)row.Info.GetParent()).Visible = false;
                continue;
            }

            bool nameMatched = MatchesName(definition.Name, _search);
            row.NameMatched = nameMatched;
            row.NameText = definition.Name ?? string.Empty;
            row.Cost = definition.Cost;
            if (nameMatched)
            {
                _searchMatchCount++;
            }

            bool done = unlocks.IsResearchUnlocked(handle);
            bool prerequisiteMet = unlocks.IsResearchPrerequisiteMet(handle);
            if (done)
            {
                researchDone++;
            }

            row.Info.Text = ResearchIndent(simulation.Content, handle)
                + definition.Name
                + " · " + PrerequisiteText(simulation.Content, definition, prerequisiteMet)
                + " · " + EffectText(simulation.Content, definition)
                + " · " + (done ? "已完成" : definition.Cost + " 金");
            row.Action.Text = done ? "已完成" : "研究";
            CommandResult researchCheck = _host.ValidateBuyResearch(definition.Id);
            row.Action.Disabled = done || !researchCheck.IsSuccess;
            row.Done = done;
            row.CanBuy = !done && researchCheck.IsSuccess;
            if (!done
                && !researchCheck.IsSuccess
                && guidance.Length == 0
                && CommandErrorText.NeedsGuidance(researchCheck.Error))
            {
                guidance = CommandErrorText.Guidance(researchCheck);
            }
        }

        int visibleLicenses = 0;
        for (int i = 0; i < _licenseRows.Count; i++)
        {
            Row row = _licenseRows[i];
            bool visible = row.NameMatched && RowMatchesFilter(row);
            ((Control)row.Info.GetParent()).Visible = visible;
            if (visible)
            {
                visibleLicenses++;
            }
        }

        int visibleResearch = 0;
        for (int i = 0; i < _researchRows.Count; i++)
        {
            Row row = _researchRows[i];
            bool visible = row.NameMatched && RowMatchesFilter(row);
            ((Control)row.Info.GetParent()).Visible = visible;
            if (visible)
            {
                visibleResearch++;
            }
        }

        ApplySortOrder();

        bool narrowing = _filter.Length > 0 || _search.Length > 0;
        _licenseTitle.Visible = !narrowing || _licenseRows.Count == 0 || visibleLicenses > 0;
        _researchTitle.Visible = !narrowing || _researchRows.Count == 0 || visibleResearch > 0;
        bool hasAny = _licenseRows.Count + _researchRows.Count > 0;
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

        _title.Text = "成长 · 执照 " + licensesUnlocked + "/" + _licenseRows.Count
            + " · 研究 " + researchDone + "/" + _researchRows.Count;
        PanelChrome.SetGuidance(_guidance, guidance);
    }

    private bool RowMatchesFilter(Row row) =>
        _filter.Length == 0
        || (_filter == "done" && row.Done)
        || (_filter == "buy" && row.CanBuy);

    public string GuidanceText => _guidance.Text;

    public bool GuidanceVisible => _guidance.Visible;

    public string LicenseRowText(string licenseId) => FindRow(_licenseRows, licenseId)?.Info.Text ?? string.Empty;

    public string ResearchRowText(string researchId) => FindRow(_researchRows, researchId)?.Info.Text ?? string.Empty;

    public bool LicenseBuyEnabled(string licenseId) =>
        FindRow(_licenseRows, licenseId)?.Action.Disabled == false;

    public bool ResearchBuyEnabled(string researchId) =>
        FindRow(_researchRows, researchId)?.Action.Disabled == false;

    public void PressLicenseBuy(string licenseId)
    {
        if (FindRow(_licenseRows, licenseId) is not null)
        {
            EmitSignal(SignalName.BuyLicenseRequested, licenseId);
        }
    }

    public void PressResearchBuy(string researchId)
    {
        if (FindRow(_researchRows, researchId) is not null)
        {
            EmitSignal(SignalName.BuyResearchRequested, researchId);
        }
    }

    public bool LicenseDetailEnabled(string licenseId) =>
        FindRow(_licenseRows, licenseId) is not null;

    public bool ResearchDetailEnabled(string researchId) =>
        FindRow(_researchRows, researchId) is not null;

    public void PressLicenseDetail(string licenseId)
    {
        if (FindRow(_licenseRows, licenseId) is not null)
        {
            EmitSignal(SignalName.LicenseDetailRequested, licenseId);
        }
    }

    public void PressResearchDetail(string researchId)
    {
        if (FindRow(_researchRows, researchId) is not null)
        {
            EmitSignal(SignalName.ResearchDetailRequested, researchId);
        }
    }

    /// <summary>研究区滚到标题位置；截图模式用，不改变任何游戏状态。</summary>
    public void ScrollToResearch()
    {
        _scroll.ScrollVertical = (int)_researchTitle.Position.Y;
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


}
