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
/// 评鉴面板：按 Content.Contests 列出本月赛事、参赛作物与数量、报名费与头名奖金。
/// 「报名 / 提交」只发信号；可用性只读 SimHost 的 Validate 包装，
/// 不把阶段或库存判定复制到表现层。
/// </summary>
public partial class ContestPanel : PanelContainer
{
    /// <summary>与观光 / 城镇 / 成长面板同一停靠位：固定高度，靠滚动容纳赛事。</summary>
    public const float PanelHeight = 444f;

    private const float SearchRowHeight = 56f;

    /// <summary>排序档：默认（内容表句柄序）、名称、奖励升序、奖励降序。</summary>
    public const string SortDefault = "";

    public const string SortName = "name";

    public const string SortRewardAsc = "rewardAsc";

    public const string SortRewardDesc = "rewardDesc";

    [Signal]
    public delegate void EnterRequestedEventHandler(string contestId);

    [Signal]
    public delegate void SubmitRequestedEventHandler(string contestId);

    [Signal]
    public delegate void CloseRequestedEventHandler();

    [Signal]
    public delegate void ContestDetailRequestedEventHandler(string contestId);

    [Signal]
    public delegate void NextStepRequestedEventHandler(string target);

    private sealed class Row
    {
        public Control Box = null!;
        public string Id = string.Empty;
        public string NameText = string.Empty;
        public long Reward;
        public bool NameMatched;
        public Label Title = null!;
        public Label DetailLabel = null!;
        public Button Detail = null!;
        public Button Enter = null!;
        public Button Submit = null!;
    }

    private readonly List<Row> _rows = new();
    private Label _title = null!;
    private Label _goldLabel = null!;
    private VBoxContainer _list = null!;
    private HBoxContainer _searchRow = null!;
    private LineEdit _searchEdit = null!;
    private Button _searchClear = null!;
    private EmptyState _searchEmpty = null!;
    private Button _closeButton = null!;
    private Button _sortButton = null!;
    private Tween? _slideTween;
    private bool _shown;
    private SimHost? _host;
    private long _gold;
    private string _sort = string.Empty;
    private string _search = string.Empty;
    private bool _searchEmptyActive;
    private int _searchMatchCount;

    public int RowCount => _rows.Count;

    /// <summary>当前排序档（"" / "name" / "rewardAsc" / "rewardDesc"）；smoke 断言。</summary>
    public string Sort => _sort;

    /// <summary>排序按钮当前文案；smoke/fontcheck 断言。</summary>
    public string SortLabel => _sortButton.Text;

    /// <summary>排序按钮节点（smoke/fontcheck 检查矩形与信号用）。</summary>
    public Button SortButtonNode => _sortButton;

    /// <summary>归一后的名称搜索词（Trim + ToLowerInvariant）；smoke 断言。</summary>
    public string Search => _search;

    /// <summary>搜索框原始文本（LineEdit.Text）；smoke 断言。</summary>
    public string SearchText => _searchEdit?.Text ?? string.Empty;

    /// <summary>最近一次 Refresh 按名称命中的有效行数。</summary>
    public int SearchMatchCount => _searchMatchCount;

    /// <summary>当前名称搜索下可见行数（本面板无筛选，命中数即可见数）。</summary>
    public int VisibleRowCount => _searchMatchCount;

    /// <summary>指定赛事行根节点当前是否可见；行不存在返回 false。</summary>
    public bool RowVisible(string contestId) => FindRow(contestId) is Row row && row.Box.Visible;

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

    /// <summary>视觉第 index 位的赛事 Id；越界或该位是空态节点返回空串。</summary>
    public string ContestIdAt(int index)
    {
        if (_list is null || index < 0 || index >= _list.GetChildCount())
        {
            return string.Empty;
        }

        Node child = _list.GetChild(index);
        for (int i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].Box == child)
            {
                return _rows[i].Id;
            }
        }

        return string.Empty;
    }

    public override void _Ready()
    {
        _title = GetNode<Label>("ContestVBox/HeaderRow/ContestTitle");
        _goldLabel = GetNode<Label>("ContestVBox/HeaderRow/ContestGoldLabel");
        _closeButton = GetNode<Button>("ContestVBox/HeaderRow/ContestCloseButton");
        _sortButton = GetNode<Button>("ContestVBox/HeaderRow/ContestSortButton");
        _searchRow = GetNode<HBoxContainer>("ContestVBox/ContestSearchRow");
        _searchEdit = GetNode<LineEdit>("ContestVBox/ContestSearchRow/ContestSearchEdit");
        _searchClear = GetNode<Button>("ContestVBox/ContestSearchRow/ContestSearchClearButton");
        _list = GetNode<VBoxContainer>("ContestVBox/ContestScroll/ContestRows/ContestList");
        Modulate = new Color(1f, 1f, 1f, 0f);
        _closeButton.Pressed += () => EmitSignal(SignalName.CloseRequested);
        _sortButton.Pressed += CycleSort;
        _searchEdit.TextChanged += OnSearchChanged;
        _searchEdit.TextSubmitted += OnSearchSubmitted;
        _searchClear.Pressed += ClearSearch;
        SyncSortButton();
    }

    public void Bind(SimHost host)
    {
        _host = host;
        _sort = string.Empty;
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
                "trophy",
                "没有匹配的条目",
                "清除搜索",
                ClearSearch);
            _searchEmpty.Name = "EmptyStateSearch";
            _searchEmpty.Visible = false;
            AddChild(_searchEmpty);
        }

        _searchEmpty.Visible = false;
        SyncSortButton();
        BuildRows();
        ApplyStyles();
        Refresh();
    }

    public void SetGold(long gold)
    {
        _gold = gold;
        _goldLabel.Text = "金币 " + gold;
    }

    /// <summary>重读赛事状态；阶段、得分、名次、奖金全部取契约状态，按钮可用性取 Validate。</summary>
    public void Refresh()
    {
        if (_host is null)
        {
            return;
        }

        _goldLabel.Text = "金币 " + _gold;
        ISimulation simulation = _host.Simulation;
        IContestRules contests = simulation.Rules.Contests;
        int openCount = 0;
        int judgedCount = 0;
        _searchMatchCount = 0;
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            if (!simulation.Content.Contests.TryGet(
                    row.Id,
                    out ContestDef? definition,
                    out int handle)
                || definition is null)
            {
                row.Title.Text = "—";
                row.DetailLabel.Text = string.Empty;
                row.Enter.Disabled = true;
                row.Submit.Disabled = true;
                row.NameText = string.Empty;
                row.Reward = 0;
                row.NameMatched = _search.Length == 0;
                row.Box.Visible = row.NameMatched;
                continue;
            }

            row.NameText = definition.Name ?? string.Empty;
            row.Reward = definition.PrizeGold;
            bool nameMatched = MatchesName(row.NameText, _search);
            row.NameMatched = nameMatched;
            if (nameMatched)
            {
                _searchMatchCount++;
            }

            row.Box.Visible = nameMatched;
            ContestState state = StateOf(simulation, handle);
            bool open = contests.IsOpen(handle);
            bool entered = contests.IsEntered(handle);
            bool judged = contests.IsJudged(handle);
            if (open)
            {
                openCount++;
            }

            if (judged)
            {
                judgedCount++;
            }

            string phase = judged ? "已评" : entered ? "已报名" : open ? "开放" : "未开放";
            row.Title.Text = definition.Name + " · " + phase;
            string cropName = simulation.Content.Crops.TryGet(
                    definition.Crop,
                    out CropDef? crop,
                    out _)
                && crop is not null
                    ? crop.Name
                    : definition.Crop;
            string detail = "参赛 " + cropName + "×" + Math.Max(0, definition.RequiredUnits)
                + " · 报名费 " + definition.EntryFee + " 金"
                + " · 头名 " + definition.PrizeGold + " 金";
            if (entered)
            {
                detail += " · 已付 " + definition.EntryFee + " 金";
            }

            if (judged)
            {
                int total = Math.Max(1, state.RivalCount + 1);
                detail += " · 得分 " + state.Score
                    + " · 名次 " + state.Rank + "/" + total
                    + " · 奖金 " + state.PrizeGold + " 金";
                if (state.Won)
                {
                    detail += " · 夺冠";
                }
            }

            row.DetailLabel.Text = detail;
            row.Enter.Disabled = !_host.CanEnterContest(definition.Id);
            row.Submit.Disabled = !_host.CanSubmitContest(definition.Id);
            // 按钮置灰由 Validate 决定；文案只反映阶段，不代替拒绝原因。
            row.Submit.Text = judged ? "已评" : "提交";
        }

        ApplySortOrder();
        bool searchEmpty = _rows.Count > 0 && _search.Length > 0 && _searchMatchCount == 0;
        _searchEmptyActive = searchEmpty;
        if (_searchEmpty is not null)
        {
            _searchEmpty.Visible = searchEmpty;
        }

        _title.Text = "评鉴 · 开放 " + openCount + " · 已评 " + judgedCount
            + " / 共 " + _rows.Count + " 场";
    }

    public string ContestRowText(string contestId) =>
        FindRow(contestId) is { } row ? row.Title.Text + " · " + row.DetailLabel.Text : string.Empty;

    public bool ContestEnterEnabled(string contestId) =>
        FindRow(contestId)?.Enter.Disabled == false;

    public bool ContestSubmitEnabled(string contestId) =>
        FindRow(contestId)?.Submit.Disabled == false;

    public bool ContestDetailEnabled(string contestId) =>
        FindRow(contestId) is not null;

    public void PressContestDetail(string contestId)
    {
        if (FindRow(contestId) is null)
        {
            return;
        }

        EmitSignal(SignalName.ContestDetailRequested, contestId);
    }

    public void PressContestEnter(string contestId)
    {
        Row? row = FindRow(contestId);
        if (row is not null && !row.Enter.Disabled)
        {
            EmitSignal(SignalName.EnterRequested, contestId);
        }
    }

    public void PressContestSubmit(string contestId)
    {
        Row? row = FindRow(contestId);
        if (row is not null && !row.Submit.Disabled)
        {
            EmitSignal(SignalName.SubmitRequested, contestId);
        }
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

    /// <summary>赛事名称子串匹配：空查询全通过；内容缺失行按空名不匹配处理。</summary>
    private static bool MatchesName(string? name, string normalizedSearch) =>
        normalizedSearch.Length == 0
        || (name ?? string.Empty).ToLowerInvariant()
            .Contains(normalizedSearch, StringComparison.Ordinal);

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
    /// 切换排序档：只改 _list 子节点顺序，保留行文案与可用性；
    /// 空值或未知模式归一为默认（内容表句柄序）。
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
    /// 只读内容表既有 Name / PrizeGold，不重算任何规则数值。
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
            int nameTie = string.CompareOrdinal(left.NameText, right.NameText);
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
            _list.MoveChild(_rows[order[pos]].Box, pos);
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
        for (int handle = 0; handle < content.Contests.Count; handle++)
        {
            ContestDef definition = content.Contests[handle];
            _list.AddChild(MakeRow(definition.Id));
        }

        if (content.Contests.Count == 0)
        {
            _list.AddChild(PanelChrome.MakeEmptyState(
                "trophy",
                "这个月还没有开放赛事",
                "去种地",
                () => EmitSignal(SignalName.NextStepRequested, "seeds")));
        }
    }

    private HBoxContainer MakeRow(string id)
    {
        var parent = new HBoxContainer { CustomMinimumSize = new Vector2(0, 76) };
        parent.AddThemeConstantOverride("separation", 8);

        var info = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.Center,
        };
        info.AddThemeConstantOverride("separation", 0);
        var title = new Label
        {
            ClipText = true,
            VerticalAlignment = VerticalAlignment.Center,
        };
        UiStyles.ApplyEllipsis(title);
        var detail = new Label
        {
            ClipText = true,
            VerticalAlignment = VerticalAlignment.Center,
        };
        UiStyles.ApplyEllipsis(detail);
        info.AddChild(title);
        info.AddChild(detail);

        var actions = new HBoxContainer();
        actions.AddThemeConstantOverride("separation", 8);
        var detailButton = new TouchTarget { Text = "详情", CustomMinimumSize = new Vector2(88, 48) };
        var enter = new TouchTarget { Text = "报名", CustomMinimumSize = new Vector2(88, 48) };
        var submit = new TouchTarget { Text = "提交", CustomMinimumSize = new Vector2(88, 48) };
        detailButton.Pressed += () => EmitSignal(SignalName.ContestDetailRequested, id);
        enter.Pressed += () => EmitSignal(SignalName.EnterRequested, id);
        submit.Pressed += () => EmitSignal(SignalName.SubmitRequested, id);
        actions.AddChild(detailButton);
        actions.AddChild(enter);
        actions.AddChild(submit);

        parent.AddChild(info);
        parent.AddChild(actions);
        _rows.Add(new Row
        {
            Box = parent,
            Id = id,
            NameText = string.Empty,
            Reward = 0,
            Title = title,
            DetailLabel = detail,
            Detail = detailButton,
            Enter = enter,
            Submit = submit,
        });
        return parent;
    }

    /// <summary>显示用的本月得分/名次/奖金；从不参与可用性判定。</summary>
    private static ContestState StateOf(ISimulation simulation, int contestHandle)
    {
        IReadOnlyList<EntityId> entities = simulation.World.EntitiesWith<ContestState>();
        for (int i = 0; i < entities.Count; i++)
        {
            ContestState state = simulation.World.Get<ContestState>(entities[i]);
            if (state.ContestHandle == contestHandle)
            {
                return state;
            }
        }

        return default;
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
        UiStyles.ApplyLabel(_title, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_goldLabel, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        UiStyles.ApplyCloseButton(_closeButton);
        UiStyles.ApplyDenseButtonStyle(_sortButton);
        UiStyles.ApplyCompactButtonStyle(_searchClear);

        for (int i = 0; i < _rows.Count; i++)
        {
            UiStyles.ApplyLabel(_rows[i].Title, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);
            UiStyles.ApplyLabel(_rows[i].DetailLabel, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);
            UiStyles.ApplyCompactButtonStyle(_rows[i].Detail);
            UiStyles.ApplyCompactButtonStyle(_rows[i].Enter);
            UiStyles.ApplyCompactButtonStyle(_rows[i].Submit);
        }
    }

}
