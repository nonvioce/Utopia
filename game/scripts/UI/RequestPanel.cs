using System.Collections.Generic;
using System.Text;
using Funfun.Game.Sim;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 委托面板：名称、需求、期限与奖励全部来自 Content.Requests；
/// 进度与剩余月数只调 Rules.Economy，按钮可用性只走 SimHost 的 Validate 包装。
/// </summary>
public partial class RequestPanel : PanelContainer
{
    /// <summary>固定面板高度（设计像素）：与信息面板/商店一致，底部停靠、不挤压操作栏。</summary>
    public const float PanelHeight = 324f;

    /// <summary>排序档：默认（内容表原序）、名称、奖励升序、奖励降序。</summary>
    public const string SortDefault = "";

    public const string SortName = "name";

    public const string SortRewardAsc = "rewardAsc";

    public const string SortRewardDesc = "rewardDesc";

    [Signal]
    public delegate void AcceptRequestedEventHandler(string requestId);

    [Signal]
    public delegate void DeliverAllRequestedEventHandler(string requestId);

    [Signal]
    public delegate void DeliverOneRequestedEventHandler(string requestId, string cropId);

    [Signal]
    public delegate void CloseRequestedEventHandler();

    [Signal]
    public delegate void RequestDetailRequestedEventHandler(string requestId);

    [Signal]
    public delegate void NextStepRequestedEventHandler(string target);

    private sealed class CropRow
    {
        public string CropId = string.Empty;
        public int RequiredUnits;
        public Label Progress = null!;
        public Button HandIn = null!;
    }

    private sealed class Row
    {
        public VBoxContainer Box = null!;
        public string RequestId = string.Empty;
        public int RequestHandle;
        public string Name = string.Empty;
        public long Reward;
        public Label Info = null!;
        public Label Status = null!;
        public Button Action = null!;
        public Button Detail = null!;
        public readonly List<CropRow> Crops = new();
    }

    private readonly List<Row> _rows = new();
    private readonly ButtonGroup _filterGroup = new() { AllowUnpress = false };
    private readonly List<Button> _filterButtons = new();
    private readonly List<string> _filterKeys = new();
    private Tween? _slideTween;
    private bool _shown;
    private Label _title = null!;
    private Label _goldLabel = null!;
    private VBoxContainer _rowBox = null!;
    private HBoxContainer _searchRow = null!;
    private Button _closeButton = null!;
    private Button _sortButton = null!;
    private LineEdit _searchEdit = null!;
    private Button _searchClear = null!;
    private EmptyState _searchEmpty = null!;
    private EmptyState _filterEmpty = null!;
    private SimHost? _host;
    private long _gold;
    private string _search = string.Empty;
    private bool _searchEmptyActive;
    private string _filter = string.Empty;
    private bool _filterEmptyActive;
    private string _sort = string.Empty;
    private int _searchMatchCount;

    public bool IsOpen => _shown;

    public int RowCount => _rows.Count;

    /// <summary>当前接单状态筛选；空字符串表示「全部」，"pending" 待接单，"accepted" 已接单。</summary>
    public string Filter => _filter;

    /// <summary>状态筛选按钮数（全部 / 待接单 / 已接单）。</summary>
    public int FilterTabCount => _filterButtons.Count;

    public EmptyState FilterEmptyNode => _filterEmpty;

    public Button FilterEmptyActionNode =>
        _filterEmpty?.GetNodeOrNull<Button>("Action")!;

    public string FilterButtonTextAt(int index) =>
        index >= 0 && index < _filterButtons.Count ? _filterButtons[index].Text : string.Empty;

    public bool FilterButtonPressedAt(int index) =>
        index >= 0 && index < _filterButtons.Count && _filterButtons[index].ButtonPressed;

    public Button FilterButtonNodeAt(int index) =>
        index >= 0 && index < _filterButtons.Count ? _filterButtons[index] : null!;

    /// <summary>按名称命中的委托数（不含状态筛选）；smoke 断言用。</summary>
    public int SearchMatchCount => _searchMatchCount;

    /// <summary>状态筛选后无可见行（且非内容空/搜索空）时的筛选空态标记。</summary>
    public bool FilterEmpty => _filterEmptyActive;

    /// <summary>状态筛选空态节点当前是否显示。</summary>
    public bool FilterEmptyVisible => _filterEmpty is not null && _filterEmpty.Visible;

    public string FilterEmptyText => _filterEmpty?.MessageText ?? string.Empty;

    public string FilterEmptyActionText => _filterEmpty?.ActionText ?? string.Empty;

    public int VisibleRowCount
    {
        get
        {
            int visible = 0;
            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].Box.Visible)
                {
                    visible++;
                }
            }

            return visible;
        }
    }

    /// <summary>归一后的搜索词（Trim + ToLowerInvariant）；smoke 断言。</summary>
    public string ActiveSearch => _search;

    /// <summary>搜索框原始文本（LineEdit.Text）；smoke 断言。</summary>
    public string SearchText => _searchEdit?.Text ?? string.Empty;

    /// <summary>搜索词非空且无可见行时的搜索空态标记。</summary>
    public bool SearchEmpty => _searchEmptyActive;

    /// <summary>搜索空态节点当前是否显示。</summary>
    public bool SearchEmptyVisible => _searchEmpty is not null && _searchEmpty.Visible;

    public string SearchEmptyText => _searchEmpty?.MessageText ?? string.Empty;

    public string SearchEmptyActionText => _searchEmpty?.ActionText ?? string.Empty;

    public LineEdit SearchFieldNode => _searchEdit;

    public Button SearchClearButtonNode => _searchClear;

    /// <summary>当前排序档（"" / "name" / "rewardAsc" / "rewardDesc"）；smoke 断言。</summary>
    public string Sort => _sort;

    /// <summary>排序按钮当前文案；smoke/fontcheck 断言。</summary>
    public string SortLabel => _sortButton.Text;

    /// <summary>排序按钮节点（smoke/fontcheck 检查矩形与信号用）。</summary>
    public Button SortButtonNode => _sortButton;

    /// <summary>视觉第 index 位（从 0 起）的委托 Id；越界或该位是空态节点返回空串。</summary>
    public string RowRequestIdAt(int index)
    {
        if (_rowBox is null || index < 0 || index >= _rowBox.GetChildCount())
        {
            return string.Empty;
        }

        Node child = _rowBox.GetChild(index);
        for (int i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].Box == child)
            {
                return _rows[i].RequestId;
            }
        }

        return string.Empty;
    }

    /// <summary>断言入口：某委托行（外层 box）当前是否可见。</summary>
    public bool RowVisible(string requestId) => FindRow(requestId)?.Box.Visible ?? false;

    /// <summary>需求行总数（每条委托的每种需求作物各一行）。</summary>
    public int CropRowCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _rows.Count; i++)
            {
                count += _rows[i].Crops.Count;
            }

            return count;
        }
    }

    /// <summary>断言入口：某需求行「交 1」按钮当前是否可用（只读控件状态，不重算规则）。</summary>
    public bool HandInEnabled(string requestId, string cropId)
    {
        return TryFindCropRow(requestId, cropId, out CropRow? crop) && !crop!.HandIn.Disabled;
    }

    /// <summary>断言入口：某需求行左侧进度文案（如「胡萝卜 3/6」）。</summary>
    public string HandInText(string requestId, string cropId)
    {
        return TryFindCropRow(requestId, cropId, out CropRow? crop) ? crop!.Progress.Text : string.Empty;
    }

    private Row? FindRow(string requestId)
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            if (string.Equals(row.RequestId, requestId, System.StringComparison.Ordinal))
            {
                return row;
            }
        }

        return null;
    }

    public bool RequestDetailEnabled(string requestId) => FindRow(requestId) is not null;

    public void PressRequestDetail(string requestId)
    {
        if (FindRow(requestId) is null)
        {
            return;
        }

        EmitSignal(SignalName.RequestDetailRequested, requestId);
    }

    private bool TryFindCropRow(string requestId, string cropId, out CropRow? crop)
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            if (!string.Equals(row.RequestId, requestId, System.StringComparison.Ordinal))
            {
                continue;
            }

            for (int j = 0; j < row.Crops.Count; j++)
            {
                if (string.Equals(row.Crops[j].CropId, cropId, System.StringComparison.Ordinal))
                {
                    crop = row.Crops[j];
                    return true;
                }
            }
        }

        crop = null;
        return false;
    }

    public override void _Ready()
    {
        _title = GetNode<Label>("RequestVBox/HeaderRow/RequestTitle");
        _goldLabel = GetNode<Label>("RequestVBox/HeaderRow/RequestGoldLabel");
        _closeButton = GetNode<Button>("RequestVBox/HeaderRow/RequestCloseButton");
        _sortButton = GetNode<Button>("RequestVBox/HeaderRow/RequestSortButton");
        _rowBox = GetNode<VBoxContainer>("RequestVBox/RequestScroll/RequestRows");
        _searchRow = GetNode<HBoxContainer>("RequestVBox/RequestSearchRow");
        _searchEdit = GetNode<LineEdit>("RequestVBox/RequestSearchRow/RequestSearchEdit");
        _searchClear = GetNode<Button>("RequestVBox/RequestSearchRow/RequestSearchClearButton");
        Modulate = new Color(1f, 1f, 1f, 0f);
        _closeButton.Pressed += () => EmitSignal(SignalName.CloseRequested);
        _sortButton.Pressed += CycleSort;
        _searchEdit.TextChanged += OnSearchChanged;
        _searchEdit.TextSubmitted += OnSearchSubmitted;
        _searchClear.Pressed += ClearSearch;
        BuildFilterButtons();
        SyncSortButton();
    }

    public void Bind(SimHost host)
    {
        _host = host;
        _search = string.Empty;
        _searchEmptyActive = false;
        _filter = string.Empty;
        _filterEmptyActive = false;
        _sort = string.Empty;
        SyncFilterButtons();
        SyncSortButton();
        if (_searchEdit is not null && _searchEdit.Text.Length > 0)
        {
            _searchEdit.Text = string.Empty;
        }

        if (_searchEmpty is null)
        {
            _searchEmpty = PanelChrome.MakeEmptyState(
                "log",
                "没有匹配的委托",
                "清除搜索",
                ClearSearch);
            _searchEmpty.Name = "EmptyStateSearch";
            AddChild(_searchEmpty);
        }

        if (_filterEmpty is null)
        {
            _filterEmpty = PanelChrome.MakeEmptyState(
                "log",
                "这一类还没有委托",
                "看全部",
                ResetFilterToAll);
            _filterEmpty.Name = "EmptyStateFilter";
            AddChild(_filterEmpty);
        }

        _searchEmpty.Visible = false;
        _filterEmpty.Visible = false;
        BuildRows();
        Refresh();
    }

    /// <summary>切到指定状态筛选档（"" / "pending" / "accepted"，其余归一为 ""）。</summary>
    public void SetFilter(string key)
    {
        key ??= string.Empty;
        if (key != "pending" && key != "accepted")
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

    /// <summary>状态筛选复位回「全部」，不清搜索词。</summary>
    public void ResetFilterToAll() => SetFilter(string.Empty);

    /// <summary>四档循环：默认 → 名称 → 奖励↑ → 奖励↓ → 默认。</summary>
    public void CycleSort()
    {
        string next = _sort switch
        {
            SortDefault => SortName,
            SortName => SortRewardAsc,
            SortRewardAsc => SortRewardDesc,
            _ => SortDefault,
        };
        SetSort(next);
    }

    /// <summary>
    /// 切换排序档：只改 _rowBox 子节点顺序，保留搜索 / 状态筛选 / 行文案与可用性；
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

    /// <summary>排序键归一：Trim + 小写；仅 name / rewardasc / rewarddesc 有效，其余一律默认。</summary>
    private static string NormalizeSort(string? sort)
    {
        string key = (sort ?? string.Empty).Trim().ToLowerInvariant();
        return key switch
        {
            "name" => SortName,
            "rewardasc" => SortRewardAsc,
            "rewarddesc" => SortRewardDesc,
            _ => SortDefault,
        };
    }

    private void SyncSortButton()
    {
        string label = _sort switch
        {
            SortName => "名称",
            SortRewardAsc => "奖励↑",
            SortRewardDesc => "奖励↓",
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
    /// 只读内容表既有 Name / RewardGold，不重算任何规则数值。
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
            SortRewardAsc => left.Reward.CompareTo(right.Reward),
            SortRewardDesc => right.Reward.CompareTo(left.Reward),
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
            _rowBox.MoveChild(_rows[order[pos]].Box, pos);
        }
    }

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

    private void BuildFilterButtons()
    {
        if (_filterButtons.Count > 0)
        {
            return;
        }

        AddFilterButton(string.Empty, "全部", 88f);
        AddFilterButton("pending", "待接单", 120f);
        AddFilterButton("accepted", "已接单", 120f);
        _filterButtons[0].ButtonPressed = true;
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
        _searchRow.AddChild(button);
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

    /// <summary>按委托名搜索：归一后值变化才刷新；只改表现层可见性，不写盘、不发命令。</summary>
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

    /// <summary>HUD 主题统一入口：标题、金币、关闭按钮与搜索清除按钮。</summary>
    public void ApplyStyles()
    {
        UiStyles.ApplyPanelChrome(_title, _goldLabel, _closeButton);
        UiStyles.ApplyDenseButtonStyle(_sortButton);
        UiStyles.ApplyCompactButtonStyle(_searchClear);
        for (int i = 0; i < _filterButtons.Count; i++)
        {
            UiStyles.ApplyCompactButtonStyle(_filterButtons[i]);
        }
    }

    public void SetGold(long gold)
    {
        _gold = gold;
        _goldLabel.Text = "金币 " + gold;
    }

    /// <summary>刷新需求进度、剩余月数与按钮；金币数值只显示，不参与规则判断。</summary>
    public void Refresh()
    {
        if (_host is null)
        {
            return;
        }

        _goldLabel.Text = "金币 " + _gold;
        IContent content = _host.Simulation.Content;
        int searchMatches = 0;
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            if (!content.Requests.Contains(row.RequestHandle))
            {
                row.Box.Visible = _search.Length == 0 && _filter.Length == 0;
                continue;
            }

            RequestDef definition = content.Requests[row.RequestHandle];
            bool matched = MatchesName(definition.Name, _search);
            if (matched)
            {
                searchMatches++;
            }

            int progress = _host.Simulation.Rules.Economy.RequestProgressPercent(row.RequestHandle);
            int remainingMonths = _host.Simulation.Rules.Economy.RequestRemainingMonths(row.RequestHandle);
            bool completed = _host.Simulation.Rules.Economy.IsRequestCompleted(row.RequestHandle);
            row.Info.Text = BuildInfo(content, definition, row.RequestHandle);

            bool canAccept = _host.CanAcceptRequest(definition.Id);
            bool canDeliver = _host.CanDeliverRequestAll(definition.Id);
            string text;
            bool disabled;
            if (canAccept)
            {
                text = "接单";
                disabled = false;
            }
            else if (canDeliver)
            {
                text = "交付";
                disabled = false;
            }
            else if (completed)
            {
                text = "已完成";
                disabled = true;
            }
            else if (remainingMonths == 0)
            {
                text = "已过期";
                disabled = true;
            }
            else
            {
                text = "缺货";
                disabled = true;
            }

            row.Action.Text = text;
            row.Action.Disabled = disabled;
            row.Status.Text = canAccept
                ? "待接单"
                : completed
                    ? "进度 100%"
                    : remainingMonths > 0
                        ? "进度 " + progress + "% · 剩 " + remainingMonths + " 月"
                        : "进度 " + progress + "%";

            // 每条需求作物一行：进度数字与可用性都从 Rules/Validate 取，不在表现层判库存。
            for (int r = 0; r < row.Crops.Count; r++)
            {
                CropRow crop = row.Crops[r];
                int cropHandle = CropHandleOf(content, crop.CropId);
                int remaining = cropHandle >= 0
                    ? _host.Simulation.Rules.Economy.RequestRemaining(row.RequestHandle, cropHandle)
                    : crop.RequiredUnits;
                int delivered = Math.Clamp(crop.RequiredUnits - remaining, 0, crop.RequiredUnits);
                crop.Progress.Text = CropName(content, crop.CropId) + " " + delivered + "/" + crop.RequiredUnits;
                crop.HandIn.Disabled = !_host.CanDeliverRequest(row.RequestId, crop.CropId, 1);
            }

            bool pending = canAccept;
            bool statusOk = _filter.Length == 0 || (_filter == "pending" ? pending : !pending);
            row.Box.Visible = matched && statusOk;
        }

        ApplySortOrder();
        int visible = VisibleRowCount;
        _searchMatchCount = searchMatches;
        bool searchedEmpty = _rows.Count > 0 && _search.Length > 0 && searchMatches == 0;
        _searchEmptyActive = searchedEmpty;
        _filterEmptyActive = _rows.Count > 0 && visible == 0 && !searchedEmpty;
        if (_searchEmpty is null)
        {
            _searchEmpty = PanelChrome.MakeEmptyState(
                "log",
                "没有匹配的委托",
                "清除搜索",
                ClearSearch);
            _searchEmpty.Name = "EmptyStateSearch";
            AddChild(_searchEmpty);
        }

        if (_filterEmpty is null)
        {
            _filterEmpty = PanelChrome.MakeEmptyState(
                "log",
                "这一类还没有委托",
                "看全部",
                ResetFilterToAll);
            _filterEmpty.Name = "EmptyStateFilter";
            AddChild(_filterEmpty);
        }

        _searchEmpty.Visible = _searchEmptyActive;
        _filterEmpty.Visible = _filterEmptyActive;
    }

    /// <summary>搜索词归一：两侧去空白 + 小写（不区分大小写子串匹配）。</summary>
    private static string NormalizeSearch(string? text) =>
        (text ?? string.Empty).Trim().ToLowerInvariant();

    /// <summary>委托名子串匹配：空查询全通过。</summary>
    private static bool MatchesName(string name, string normalizedSearch) =>
        normalizedSearch.Length == 0
        || name.ToLowerInvariant().Contains(normalizedSearch, System.StringComparison.Ordinal);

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


}
