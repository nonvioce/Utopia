using System;
using System.Collections.Generic;
using Funfun.Game.Assets;
using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 工人面板：上半区按 <c>Content.Workers</c> 列出可雇模板与价格，下半区按当前 <see cref="Worker"/>
/// 实体列出在岗工人（模板名/状态/力量/装备）。所有按钮可用性走 SimHost 的 Validate 包装，
/// 点按钮只发信号，不直接执行命令、不改工人状态。
/// </summary>
public partial class WorkerPanel : PanelContainer
{
    /// <summary>与信息面板/商店同一停靠位：固定高度，不挤压底部操作栏。</summary>
    public const float PanelHeight = 452f;

    /// <summary>排序档：默认（可雇 = 内容表序 / 在岗 = 实体 id 升序）。</summary>
    public const string SortDefault = "";

    /// <summary>排序档：名称（小写序数 → 原串序数 → 原索引）。</summary>
    public const string SortName = "name";

    /// <summary>排序档：力量升序（可雇取模板初始力量，在岗取实体当前力量）。</summary>
    public const string SortPowerAsc = "powerAsc";

    /// <summary>排序档：力量降序。</summary>
    public const string SortPowerDesc = "powerDesc";

    private const float FilterRowHeight = 56f;
    private const float SearchRowHeight = 56f;

    [Signal]
    public delegate void HireRequestedEventHandler(string workerId);

    [Signal]
    public delegate void DetailRequestedEventHandler(string workerId);

    [Signal]
    public delegate void EntityDetailRequestedEventHandler(int workerId);

    [Signal]
    public delegate void FireRequestedEventHandler(int workerId);

    [Signal]
    public delegate void BuyEquipmentRequestedEventHandler(int workerId, string equipmentId);

    [Signal]
    public delegate void LocateRequestedEventHandler(int workerId);

    [Signal]
    public delegate void CloseRequestedEventHandler();

    [Signal]
    public delegate void NextStepRequestedEventHandler(string target);

    private sealed class HireRow
    {
        public string WorkerId = string.Empty;
        public bool CanHire;
        public bool NameMatched;
        public Label Info = null!;
        public Button Detail = null!;
        public Button Hire = null!;
        public string NameText = string.Empty;
        public int Power;
    }

    private sealed class WorkerRow
    {
        public int WorkerId;
        public bool OnDuty;
        public bool NameMatched;
        public Label Info = null!;
        public Button Detail = null!;
        public OptionButton Equip = null!;
        public Button Fire = null!;
        public readonly List<string> EquipmentIds = new();
        public string NameText = string.Empty;
        public int Power;
    }

    private readonly List<HireRow> _hireRows = new();
    private readonly List<WorkerRow> _workerRows = new();
    private readonly List<int> _workerIds = new();
    private readonly ButtonGroup _filterGroup = new() { AllowUnpress = false };
    private readonly List<Button> _filterButtons = new();
    private readonly List<string> _filterKeys = new();
    private Label _title = null!;
    private Label _goldLabel = null!;
    private Label _hireTitle = null!;
    private Label _workerTitle = null!;
    private HBoxContainer _filterRow = null!;
    private HBoxContainer _searchRow = null!;
    private LineEdit _searchEdit = null!;
    private Button _searchClear = null!;
    private VBoxContainer _hireBox = null!;
    private VBoxContainer _workerBox = null!;
    private ScrollContainer _scroll = null!;
    private EmptyState _hireEmpty = null!;
    private EmptyState _workerEmpty = null!;
    private EmptyState _searchEmpty = null!;
    private EmptyState _filterEmpty = null!;
    private Label _guidance = null!;
    private Button _closeButton = null!;
    private Tween? _slideTween;
    private bool _shown;
    private bool _refreshing;
    private SimHost? _host;
    private long _gold;
    private string _filter = string.Empty;
    private bool _filterEmptyActive;
    private string _search = string.Empty;
    private bool _searchEmptyActive;
    private int _searchMatchCount;
    private Button _sortButton = null!;
    private string _sort = string.Empty;

    public int HireRowCount => _hireRows.Count;

    public int WorkerRowCount => _workerRows.Count;

    /// <summary>当前状态筛选；空字符串表示「全部」，"canHire" 可雇，"onDuty" 在岗。</summary>
    public string Filter => _filter;

    /// <summary>状态筛选按钮数（全部 / 可雇 / 在岗）。</summary>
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

    /// <summary>当前排序档（"" / "name" / "powerAsc" / "powerDesc"）；smoke 断言。</summary>
    public string Sort => _sort;

    /// <summary>排序按钮当前文案；smoke/fontcheck 断言。</summary>
    public string SortLabel => _sortButton?.Text ?? string.Empty;

    /// <summary>排序按钮节点（smoke/fontcheck 检查矩形与信号用）。</summary>
    public Button SortButtonNode => _sortButton;

    /// <summary>可雇列表视觉第 index 位（从 0 起）的模板 Id；越界 / 非行节点（内容空态）返回空串。</summary>
    public string HireIdAt(int index)
    {
        if (index < 0 || index >= _hireBox.GetChildCount())
        {
            return string.Empty;
        }

        Node child = _hireBox.GetChild(index);
        for (int i = 0; i < _hireRows.Count; i++)
        {
            if ((Control)_hireRows[i].Info.GetParent() == child)
            {
                return _hireRows[i].WorkerId;
            }
        }

        return string.Empty;
    }

    /// <summary>在岗列表视觉第 index 位（从 0 起）的实体 id；越界 / 非行节点（内容空态）返回 0。</summary>
    public int WorkerIdAt(int index)
    {
        if (index < 0 || index >= _workerBox.GetChildCount())
        {
            return 0;
        }

        Node child = _workerBox.GetChild(index);
        for (int i = 0; i < _workerRows.Count; i++)
        {
            if ((Control)_workerRows[i].Info.GetParent() == child)
            {
                return _workerRows[i].WorkerId;
            }
        }

        return 0;
    }

    /// <summary>归一后的名称搜索词（Trim + ToLowerInvariant）；smoke 断言。</summary>
    public string Search => _search;

    /// <summary>搜索框原始文本（LineEdit.Text）；smoke 断言。</summary>
    public string SearchText => _searchEdit?.Text ?? string.Empty;

    /// <summary>最近一次 Refresh 按名称命中的行数（可雇模板 + 在岗工人）。</summary>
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

    public int VisibleHireRowCount
    {
        get
        {
            int visible = 0;
            for (int i = 0; i < _hireRows.Count; i++)
            {
                if (IsRowVisible(_hireRows[i]))
                {
                    visible++;
                }
            }

            return visible;
        }
    }

    public int VisibleWorkerRowCount
    {
        get
        {
            int visible = 0;
            for (int i = 0; i < _workerRows.Count; i++)
            {
                if (IsRowVisible(_workerRows[i]))
                {
                    visible++;
                }
            }

            return visible;
        }
    }

    /// <summary>名称命中后的两段可见行合计。</summary>
    public int VisibleRowCount => VisibleHireRowCount + VisibleWorkerRowCount;

    public bool HireTitleVisible => _hireTitle.Visible;

    public bool WorkerListTitleVisible => _workerTitle.Visible;

    private static bool IsRowVisible(HireRow row) =>
        row.Info.GetParent() is Control parent && parent.Visible;

    private static bool IsRowVisible(WorkerRow row) =>
        row.Info.GetParent() is Control parent && parent.Visible;

    public bool HireRowVisible(string workerId) =>
        FindHireRow(workerId) is HireRow row && IsRowVisible(row);

    public bool WorkerRowVisible(int workerId) =>
        FindWorkerRow(workerId) is WorkerRow row && IsRowVisible(row);

    public override void _Ready()
    {
        _title = GetNode<Label>("WorkerVBox/HeaderRow/WorkerTitle");
        _goldLabel = GetNode<Label>("WorkerVBox/HeaderRow/WorkerGoldLabel");
        _closeButton = GetNode<Button>("WorkerVBox/HeaderRow/WorkerCloseButton");
        _filterRow = GetNode<HBoxContainer>("WorkerVBox/WorkerFilterRow");
        _searchRow = GetNode<HBoxContainer>("WorkerVBox/WorkerSearchRow");
        _searchEdit = GetNode<LineEdit>("WorkerVBox/WorkerSearchRow/WorkerSearchEdit");
        _searchClear = GetNode<Button>("WorkerVBox/WorkerSearchRow/WorkerSearchClearButton");
        _hireTitle = GetNode<Label>("WorkerVBox/WorkerScroll/WorkerRows/HireTitle");
        _workerTitle = GetNode<Label>("WorkerVBox/WorkerScroll/WorkerRows/WorkerListTitle");
        _hireBox = GetNode<VBoxContainer>("WorkerVBox/WorkerScroll/WorkerRows/HireList");
        _workerBox = GetNode<VBoxContainer>("WorkerVBox/WorkerScroll/WorkerRows/WorkerList");
        _scroll = GetNode<ScrollContainer>("WorkerVBox/WorkerScroll");
        _guidance = PanelChrome.AddGuidance((VBoxContainer)_title.GetParent().GetParent());
        _hireEmpty = PanelChrome.MakeEmptyState(
            "home",
            "暂无可雇工人",
            "去建造",
            () => EmitSignal(SignalName.NextStepRequested, "build"));
        _hireEmpty.Visible = false;
        _hireBox.AddChild(_hireEmpty);
        _workerEmpty = PanelChrome.MakeEmptyState(
            "home",
            "还没有在岗工人，先在上面雇一位吧",
            "去雇佣",
            () => _scroll.ScrollVertical = 0);
        _workerEmpty.Visible = false;
        _workerBox.AddChild(_workerEmpty);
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
                "home",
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
                "home",
                "这一类还没有条目",
                "看全部",
                ResetFilterToAll);
            _filterEmpty.Name = "EmptyStateFilter";
            AddChild(_filterEmpty);
        }

        _searchEmpty.Visible = false;
        _filterEmpty.Visible = false;
        BuildHireRows();
        RebuildWorkerRows();
        BuildFilterButtons();
        SyncFilterButtons();
        SyncSortButton();
        ApplyStyles();
        Refresh();
        ApplyStyles();
    }

    /// <summary>切到指定状态筛选档（"" / "canHire" / "onDuty"，其余归一为 ""）。</summary>
    public void SetFilter(string? key)
    {
        key ??= string.Empty;
        if (key != "canHire" && key != "onDuty")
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

    /// <summary>工人模板名称子串匹配：空查询全通过；内容缺失行按空名不匹配处理。</summary>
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
        AddFilterButton("canHire", "可雇", 120f);
        AddFilterButton("onDuty", "在岗", 120f);
        _filterButtons[0].ButtonPressed = true;

        _sortButton = new TouchTarget
        {
            Name = "WorkerSortButton",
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
            Name = "WorkerFilterButton" + _filterButtons.Count,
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

    private bool RowMatchesFilter(HireRow row) =>
        _filter.Length == 0 || (_filter == "canHire" && row.CanHire);

    private bool RowMatchesFilter(WorkerRow row) =>
        _filter.Length == 0 || (_filter == "onDuty" && row.OnDuty);

    /// <summary>四档循环：默认 → 名称 → 力量↑ → 力量↓ → 默认。</summary>
    public void CycleSort()
    {
        string next = _sort switch
        {
            SortDefault => SortName,
            SortName => SortPowerAsc,
            SortPowerAsc => SortPowerDesc,
            _ => SortDefault,
        };
        SetSort(next);
    }

    /// <summary>
    /// 切换排序档：只改 _hireBox / _workerBox 子节点顺序，保留搜索 / 筛选 /
    /// 行文案与可用性；空值或未知模式归一为默认（可雇内容表序 / 在岗 id 升序）。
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

    /// <summary>排序键归一：Trim + 小写；仅 name / powerasc / powerdesc 有效，其余一律默认。</summary>
    private static string NormalizeSort(string? sort)
    {
        string key = (sort ?? string.Empty).Trim().ToLowerInvariant();
        return key switch
        {
            "name" => SortName,
            "powerasc" => SortPowerAsc,
            "powerdesc" => SortPowerDesc,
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
            SortPowerAsc => "力量↑",
            SortPowerDesc => "力量↓",
            _ => "默认",
        };
        string text = "排序：" + label;
        if (_sortButton.Text != text)
        {
            _sortButton.Text = text;
        }
    }

    /// <summary>
    /// 行全序比较：最终用原索引 ia.CompareTo(ib) 兜底，保证等值行顺序确定；
    /// 只读行内已显示的 NameText / Power，不重算任何规则数值。
    /// </summary>
    private int CompareRows(
        string leftName,
        int leftPower,
        string rightName,
        int rightPower,
        int ia,
        int ib)
    {
        int primary = _sort switch
        {
            SortName => string.CompareOrdinal(
                leftName.ToLowerInvariant(),
                rightName.ToLowerInvariant()),
            SortPowerAsc => leftPower.CompareTo(rightPower),
            SortPowerDesc => rightPower.CompareTo(leftPower),
            _ => 0,
        };
        if (primary != 0)
        {
            return primary;
        }

        if (_sort == SortName)
        {
            int nameTie = string.CompareOrdinal(leftName, rightName);
            if (nameTie != 0)
            {
                return nameTie;
            }
        }

        return ia.CompareTo(ib);
    }

    /// <summary>
    /// 按 _sort 分别重排 _hireBox / _workerBox 子节点顺序；_hireRows / _workerRows
    /// 保持原序（可雇内容表序 / 在岗 id 升序），不重建行、不动可见性，空态节点留在末尾。
    /// </summary>
    private void ApplySortOrder()
    {
        ApplySortOrderToList(
            _hireBox,
            _hireRows.Count,
            (ia, ib) => CompareRows(
                _hireRows[ia].NameText,
                _hireRows[ia].Power,
                _hireRows[ib].NameText,
                _hireRows[ib].Power,
                ia,
                ib),
            i => _hireRows[i].Info);
        ApplySortOrderToList(
            _workerBox,
            _workerRows.Count,
            (ia, ib) => CompareRows(
                _workerRows[ia].NameText,
                _workerRows[ia].Power,
                _workerRows[ib].NameText,
                _workerRows[ib].Power,
                ia,
                ib),
            i => _workerRows[i].Info);
    }

    private static void ApplySortOrderToList(
        VBoxContainer list,
        int count,
        Comparison<int> comparison,
        Func<int, Label> infoAt)
    {
        if (list is null || count == 0)
        {
            return;
        }

        var order = new List<int>(count);
        for (int i = 0; i < count; i++)
        {
            order.Add(i);
        }

        order.Sort(comparison);
        for (int pos = 0; pos < order.Count; pos++)
        {
            if (infoAt(order[pos]).GetParent() is Control rowRoot)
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

    /// <summary>刷新住房、金币、雇佣按钮与在岗工人行；工人集合变化时才重建行。</summary>
    public void Refresh()
    {
        // 面板关闭时不做行重建：解雇/再雇会在同一帧内改变工人实体 id，
        // 隐藏状态下重建会不断 QueueFree 旧行并实例化新行，长跑里堆积待释放节点。
        if (_host is null || (!Visible && !_shown))
        {
            return;
        }

        _goldLabel.Text = "金币 " + _gold;
        int used = _host.Simulation.Rules.Workers.HousingUsed();
        int capacity = _host.Simulation.Rules.Workers.HousingCapacity();
        _title.Text = "工人 · 住房 " + used + "/" + capacity;

        IContent content = _host.Simulation.Content;
        string guidance = string.Empty;
        _searchMatchCount = 0;
        for (int i = 0; i < _hireRows.Count; i++)
        {
            HireRow row = _hireRows[i];
            if (!content.Workers.TryGet(row.WorkerId, out WorkerDef? definition, out _)
                || definition is null)
            {
                row.Info.Text = "—";
                row.Hire.Disabled = true;
                row.CanHire = false;
                row.NameMatched = false;
                row.NameText = string.Empty;
                row.Power = 0;
                continue;
            }

            bool nameMatched = MatchesName(definition.Name, _search);
            row.NameMatched = nameMatched;
            if (nameMatched)
            {
                _searchMatchCount++;
            }

            row.Info.Text = definition.Name
                + (definition.IsRobot ? " · 机器人" : string.Empty)
                + " · 力量 " + definition.Power
                + " · " + definition.HireCost + " 金";
            CommandResult check = _host.ValidateHireWorker(definition.Id);
            row.Hire.Disabled = !check.IsSuccess;
            row.CanHire = check.IsSuccess;
            if (!check.IsSuccess
                && guidance.Length == 0
                && CommandErrorText.NeedsGuidance(check.Error))
            {
                guidance = check.Error == CommandError.HousingFull
                    ? "住房已满，先建造住宅再雇佣"
                    : CommandErrorText.Guidance(check);
            }
        }

        var ids = new List<int>();
        foreach (EntityId entity in _host.Simulation.World.EntitiesWith<Worker>())
        {
            ids.Add(entity.Value);
        }

        ids.Sort();
        if (!SameIds(ids))
        {
            _workerIds.Clear();
            _workerIds.AddRange(ids);
            RebuildWorkerRows();
        }

        for (int i = 0; i < _workerRows.Count; i++)
        {
            WorkerRow row = _workerRows[i];
            bool onDuty = false;
            bool nameMatched = false;
            if (_host.Simulation.World.TryGet(new EntityId(row.WorkerId), out Worker worker)
                && content.Workers.Contains(worker.WorkerHandle)
                && content.Workers[worker.WorkerHandle] is WorkerDef definition)
            {
                nameMatched = MatchesName(definition.Name, _search);
                onDuty = true;
            }

            row.NameMatched = nameMatched;
            if (nameMatched)
            {
                _searchMatchCount++;
            }

            UpdateWorkerRow(row, content);
            row.OnDuty = onDuty;
        }

        int visibleHires = 0;
        for (int i = 0; i < _hireRows.Count; i++)
        {
            HireRow row = _hireRows[i];
            bool visible = row.NameMatched && RowMatchesFilter(row);
            ((Control)row.Info.GetParent()).Visible = visible;
            if (visible)
            {
                visibleHires++;
            }
        }

        int visibleWorkers = 0;
        for (int i = 0; i < _workerRows.Count; i++)
        {
            WorkerRow row = _workerRows[i];
            bool visible = row.NameMatched && RowMatchesFilter(row);
            ((Control)row.Info.GetParent()).Visible = visible;
            if (visible)
            {
                visibleWorkers++;
            }
        }

        ApplySortOrder();
        bool narrowing = _filter.Length > 0 || _search.Length > 0;
        _hireTitle.Visible = !narrowing || _hireRows.Count == 0 || visibleHires > 0;
        _workerTitle.Visible = !narrowing || _workerRows.Count == 0 || visibleWorkers > 0;
        bool hasAny = _hireRows.Count + _workerRows.Count > 0;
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

        _hireEmpty.Visible = _hireRows.Count == 0;
        _workerEmpty.Visible = _workerIds.Count == 0
            && _hireRows.Count > 0
            && !_searchEmptyActive
            && !_filterEmptyActive;
        PanelChrome.SetGuidance(_guidance, guidance);
    }

    public string GuidanceText => _guidance.Text;

    public bool GuidanceVisible => _guidance.Visible;

    public bool HireEnabled(string workerId)
    {
        for (int i = 0; i < _hireRows.Count; i++)
        {
            if (_hireRows[i].WorkerId == workerId)
            {
                return !_hireRows[i].Hire.Disabled;
            }
        }

        return false;
    }

    public void PressHire(string workerId) => EmitSignal(SignalName.HireRequested, workerId);

    public bool WorkerDetailEnabled(string workerId) => true;

    public void PressDetail(string workerId) =>
        EmitSignal(SignalName.DetailRequested, workerId);

    public void PressEntityDetail(int workerId) =>
        EmitSignal(SignalName.EntityDetailRequested, workerId);

    public bool FireEnabled(int workerId) => FindWorkerRow(workerId)?.Fire.Disabled == false;

    public void PressFire(int workerId) => EmitSignal(SignalName.FireRequested, workerId);

    public void PressEquip(int workerId, string equipmentId) =>
        EmitSignal(SignalName.BuyEquipmentRequested, workerId, equipmentId);

    public void PressPortrait(int workerId) => EmitSignal(SignalName.LocateRequested, workerId);

    public string RowName(int workerId) => FindWorkerRow(workerId)?.Info.Text ?? string.Empty;

    public string RowStatus(int workerId) => StatusText(workerId);

    public string RowEquipment(int workerId)
    {
        WorkerRow? row = FindWorkerRow(workerId);
        if (row is null || _host is null || workerId == 0)
        {
            return string.Empty;
        }

        if (!_host.Simulation.World.TryGet(new EntityId(workerId), out Worker worker)
            || worker.EquipmentHandle < 0
            || !_host.Simulation.Content.Equipment.Contains(worker.EquipmentHandle))
        {
            return "无装备";
        }

        return _host.Simulation.Content.Equipment[worker.EquipmentHandle].Name;
    }

    /// <summary>0.15 秒从操作栏后方向上滑入并淡入；已打开时只刷新内容。</summary>
    public void OpenPanel()
    {
        if (_shown)
        {
            Refresh();
            return;
        }

        PanelChrome.Open(this, ref _slideTween, PanelHeight, ref _shown);
        Refresh();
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

    public void ApplyStyles()
    {
        UiStyles.ApplyLabel(_title, UiStyles.LabelTier.Body, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_goldLabel, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_hireTitle, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_workerTitle, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);
        UiStyles.ApplyCloseButton(_closeButton);

        for (int i = 0; i < _hireRows.Count; i++)
        {
            ApplyCompactLabel(_hireRows[i].Info, 20);
            UiStyles.ApplyCompactButtonStyle(_hireRows[i].Detail);
            UiStyles.ApplyCompactButtonStyle(_hireRows[i].Hire);
        }

        for (int i = 0; i < _workerRows.Count; i++)
        {
            ApplyCompactLabel(_workerRows[i].Info, 20);
            UiStyles.ApplyCompactButtonStyle(_workerRows[i].Detail);
            UiStyles.ApplyCompactButtonStyle(_workerRows[i].Fire);
        }

        UiStyles.ApplyCompactButtonStyle(_searchClear);

        for (int i = 0; i < _filterButtons.Count; i++)
        {
            UiStyles.ApplyCompactButtonStyle(_filterButtons[i]);
        }

        if (_sortButton is not null)
        {
            UiStyles.ApplyCompactButtonStyle(_sortButton);
        }
    }


}
