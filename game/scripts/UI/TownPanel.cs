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
/// 城镇面板：上半区场所、下半区投资。开放条件、已开放与已入股状态只读
/// <c>Rules.Unlocks</c> / <c>Rules.Economy</c> 与契约状态组件；
/// 按钮可用性全部来自 SimHost 的 Validate 包装，点按钮只发信号。
/// </summary>
public partial class TownPanel : PanelContainer
{
    /// <summary>与成长 / 工人 / 车库面板同一停靠位：固定高度，靠滚动容纳场所 + 投资。</summary>
    public const float PanelHeight = 444f;

    private const float SearchRowHeight = 56f;

    [Signal]
    public delegate void OpenPlaceRequestedEventHandler(string placeId);

    [Signal]
    public delegate void BuyInvestmentRequestedEventHandler(string investmentId);

    [Signal]
    public delegate void PlaceDetailRequestedEventHandler(string placeId);

    [Signal]
    public delegate void InvestmentDetailRequestedEventHandler(string investmentId);

    [Signal]
    public delegate void CloseRequestedEventHandler();

    [Signal]
    public delegate void NextStepRequestedEventHandler(string target);

    private sealed class Row
    {
        public string Id = string.Empty;
        public bool NameMatched;
        public Label Info = null!;
        public Button Detail = null!;
        public Button Action = null!;
    }

    private readonly List<Row> _placeRows = new();
    private readonly List<Row> _investmentRows = new();
    private Label _title = null!;
    private Label _goldLabel = null!;
    private Label _placeTitle = null!;
    private Label _investmentTitle = null!;
    private ScrollContainer _scroll = null!;
    private VBoxContainer _placeList = null!;
    private VBoxContainer _investmentList = null!;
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
    private string _search = string.Empty;
    private bool _searchEmptyActive;
    private int _searchMatchCount;

    public int PlaceRowCount => _placeRows.Count;

    public int InvestmentRowCount => _investmentRows.Count;

    /// <summary>归一后的名称搜索词（Trim + ToLowerInvariant）；smoke 断言。</summary>
    public string Search => _search;

    /// <summary>搜索框原始文本（LineEdit.Text）；smoke 断言。</summary>
    public string SearchText => _searchEdit?.Text ?? string.Empty;

    /// <summary>最近一次 Refresh 按名称命中的行数（场所 + 投资）。</summary>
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

    public int VisiblePlaceRowCount
    {
        get
        {
            int visible = 0;
            for (int i = 0; i < _placeRows.Count; i++)
            {
                if (IsRowVisible(_placeRows[i]))
                {
                    visible++;
                }
            }

            return visible;
        }
    }

    public int VisibleInvestmentRowCount
    {
        get
        {
            int visible = 0;
            for (int i = 0; i < _investmentRows.Count; i++)
            {
                if (IsRowVisible(_investmentRows[i]))
                {
                    visible++;
                }
            }

            return visible;
        }
    }

    /// <summary>名称命中后的两段可见行合计。</summary>
    public int VisibleRowCount => VisiblePlaceRowCount + VisibleInvestmentRowCount;

    public bool PlaceTitleVisible => _placeTitle.Visible;

    public bool InvestmentTitleVisible => _investmentTitle.Visible;

    private static bool IsRowVisible(Row row) =>
        row.Info.GetParent() is Control parent && parent.Visible;

    public bool PlaceRowVisible(string placeId) =>
        FindRow(_placeRows, placeId) is Row row && IsRowVisible(row);

    public bool InvestmentRowVisible(string investmentId) =>
        FindRow(_investmentRows, investmentId) is Row row && IsRowVisible(row);

    public override void _Ready()
    {
        _title = GetNode<Label>("TownVBox/HeaderRow/TownTitle");
        _goldLabel = GetNode<Label>("TownVBox/HeaderRow/TownGoldLabel");
        _closeButton = GetNode<Button>("TownVBox/HeaderRow/TownCloseButton");
        _searchRow = GetNode<HBoxContainer>("TownVBox/TownSearchRow");
        _searchEdit = GetNode<LineEdit>("TownVBox/TownSearchRow/TownSearchEdit");
        _searchClear = GetNode<Button>("TownVBox/TownSearchRow/TownSearchClearButton");
        _scroll = GetNode<ScrollContainer>("TownVBox/TownScroll");
        _placeTitle = GetNode<Label>("TownVBox/TownScroll/TownRows/PlaceTitle");
        _placeList = GetNode<VBoxContainer>("TownVBox/TownScroll/TownRows/PlaceList");
        _investmentTitle = GetNode<Label>("TownVBox/TownScroll/TownRows/InvestmentTitle");
        _investmentList = GetNode<VBoxContainer>("TownVBox/TownScroll/TownRows/InvestmentList");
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

        _searchEmpty.Visible = false;
        BuildRows();
        ApplyStyles();
        Refresh();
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

    /// <summary>场所 / 投资名称子串匹配：空查询全通过；内容缺失行按空名不匹配处理。</summary>
    private static bool MatchesName(string? name, string normalizedSearch) =>
        normalizedSearch.Length == 0
        || (name ?? string.Empty).ToLowerInvariant()
            .Contains(normalizedSearch, StringComparison.Ordinal);

    public void SetGold(long gold)
    {
        _gold = gold;
        _goldLabel.Text = "金币 " + gold;
    }

    /// <summary>重读场所与投资；按钮可用性全部来自 Validate，不在面板里判金币。</summary>
    public void Refresh()
    {
        if (_host is null)
        {
            return;
        }

        _goldLabel.Text = "金币 " + _gold;
        ISimulation simulation = _host.Simulation;
        IUnlockRules unlocks = simulation.Rules.Unlocks;
        IEconomyRules economy = simulation.Rules.Economy;
        int monthIndex = simulation.Date.Year * 12 + simulation.Date.Month;
        int opened = 0;
        _searchMatchCount = 0;
        string guidance = string.Empty;
        for (int i = 0; i < _placeRows.Count; i++)
        {
            Row row = _placeRows[i];
            if (!simulation.Content.Places.TryGet(row.Id, out PlaceDef? definition, out int handle)
                || definition is null)
            {
                row.Info.Text = "—";
                row.Action.Disabled = true;
                row.NameMatched = false;
                continue;
            }

            bool nameMatched = MatchesName(definition.Name, _search);
            row.NameMatched = nameMatched;
            if (nameMatched)
            {
                _searchMatchCount++;
            }

            bool isOpened = unlocks.IsPlaceOpened(handle);
            bool conditionsMet = unlocks.ArePlaceConditionsMet(handle);
            if (isOpened)
            {
                opened++;
            }

            string condition = string.IsNullOrEmpty(definition.TermExplain)
                ? ConditionText(simulation.Content, definition)
                : definition.TermExplain;
            row.Info.Text = definition.Name
                + " · " + condition
                + (conditionsMet ? "（已满足）" : "（未满足）")
                + " · " + (isOpened ? "已开放" : definition.Cost + " 金");
            row.Action.Text = isOpened ? "已开放" : "开放";
            CommandResult placeCheck = _host.ValidateOpenPlace(definition.Id);
            row.Action.Disabled = isOpened || !placeCheck.IsSuccess;
            if (!isOpened
                && !placeCheck.IsSuccess
                && guidance.Length == 0
                && CommandErrorText.NeedsGuidance(placeCheck.Error))
            {
                guidance = CommandErrorText.Guidance(placeCheck);
            }
        }

        int invested = 0;
        for (int i = 0; i < _investmentRows.Count; i++)
        {
            Row row = _investmentRows[i];
            if (!simulation.Content.Investments.TryGet(
                    row.Id,
                    out InvestmentDef? definition,
                    out int handle)
                || definition is null)
            {
                row.Info.Text = "—";
                row.Action.Disabled = true;
                row.NameMatched = false;
                continue;
            }

            bool nameMatched = MatchesName(definition.Name, _search);
            row.NameMatched = nameMatched;
            if (nameMatched)
            {
                _searchMatchCount++;
            }

            int shares = SharesOf(simulation, handle);
            long cost = economy.InvestmentCost(handle);
            long dividend = economy.InvestmentDividend(handle, monthIndex);
            if (shares > 0)
            {
                invested++;
                row.Info.Text = definition.Name
                    + " · 份额 " + shares
                    + " · 月分红 " + dividend + " 金"
                    + (definition.CostUpPercent > 0
                        ? " · 追加 " + cost + " 金"
                        : " · 已满额");
                row.Action.Text = definition.CostUpPercent > 0 ? "追加" : "已满额";
            }
            else
            {
                row.Info.Text = definition.Name
                    + " · 未入股"
                    + " · 首次 " + cost + " 金"
                    + " · 月分红 " + definition.MonthlyDividend + " 金";
                row.Action.Text = "入股";
            }

            CommandResult investmentCheck = _host.ValidatePurchaseInvestment(definition.Id);
            row.Action.Disabled = !investmentCheck.IsSuccess;
            if (!investmentCheck.IsSuccess
                && guidance.Length == 0
                && CommandErrorText.NeedsGuidance(investmentCheck.Error))
            {
                guidance = CommandErrorText.Guidance(investmentCheck);
            }
        }

        int visiblePlaces = 0;
        for (int i = 0; i < _placeRows.Count; i++)
        {
            Row row = _placeRows[i];
            bool visible = row.NameMatched;
            ((Control)row.Info.GetParent()).Visible = visible;
            if (visible)
            {
                visiblePlaces++;
            }
        }

        int visibleInvestments = 0;
        for (int i = 0; i < _investmentRows.Count; i++)
        {
            Row row = _investmentRows[i];
            bool visible = row.NameMatched;
            ((Control)row.Info.GetParent()).Visible = visible;
            if (visible)
            {
                visibleInvestments++;
            }
        }

        bool narrowing = _search.Length > 0;
        _placeTitle.Visible = !narrowing || _placeRows.Count == 0 || visiblePlaces > 0;
        _investmentTitle.Visible = !narrowing
            || _investmentRows.Count == 0
            || visibleInvestments > 0;
        bool hasAny = _placeRows.Count + _investmentRows.Count > 0;
        bool searchEmpty = hasAny && _search.Length > 0 && _searchMatchCount == 0;
        _searchEmptyActive = searchEmpty;
        if (_searchEmpty is not null)
        {
            _searchEmpty.Visible = searchEmpty;
        }

        _title.Text = "城镇 · 场所 " + opened + "/" + _placeRows.Count
            + " · 投资 " + invested + "/" + _investmentRows.Count;
        PanelChrome.SetGuidance(_guidance, guidance);
    }

    public string GuidanceText => _guidance.Text;

    public bool GuidanceVisible => _guidance.Visible;

    public string PlaceRowText(string placeId) =>
        FindRow(_placeRows, placeId)?.Info.Text ?? string.Empty;

    public string InvestmentRowText(string investmentId) =>
        FindRow(_investmentRows, investmentId)?.Info.Text ?? string.Empty;

    public bool PlaceOpenEnabled(string placeId) =>
        FindRow(_placeRows, placeId)?.Action.Disabled == false;

    public bool InvestmentBuyEnabled(string investmentId) =>
        FindRow(_investmentRows, investmentId)?.Action.Disabled == false;

    /// <summary>行内详情按钮永远可看，只要该行存在就不禁用。</summary>
    public bool PlaceDetailEnabled(string placeId) => FindRow(_placeRows, placeId) is not null;

    public bool InvestmentDetailEnabled(string investmentId) =>
        FindRow(_investmentRows, investmentId) is not null;

    public void PressPlaceOpen(string placeId)
    {
        if (FindRow(_placeRows, placeId) is not null)
        {
            EmitSignal(SignalName.OpenPlaceRequested, placeId);
        }
    }

    public void PressInvestmentBuy(string investmentId)
    {
        if (FindRow(_investmentRows, investmentId) is not null)
        {
            EmitSignal(SignalName.BuyInvestmentRequested, investmentId);
        }
    }

    public void PressPlaceDetail(string placeId)
    {
        if (FindRow(_placeRows, placeId) is not null)
        {
            EmitSignal(SignalName.PlaceDetailRequested, placeId);
        }
    }

    public void PressInvestmentDetail(string investmentId)
    {
        if (FindRow(_investmentRows, investmentId) is not null)
        {
            EmitSignal(SignalName.InvestmentDetailRequested, investmentId);
        }
    }

    /// <summary>投资区滚到标题位置；截图模式用，不改变任何游戏状态。</summary>
    public void ScrollToInvestments()
    {
        _scroll.ScrollVertical = (int)_investmentTitle.Position.Y;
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
