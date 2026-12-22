using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的城镇部分：系统菜单入口、面板开合、场所/投资购买意图与只读详情浮层。</summary>
public partial class Hud
{
    private TownPanel _townPanel = null!;
    private Button _townButton = null!;
    private Control _townDetailOverlay = null!;
    private TownDetailPanel _townDetailPanel = null!;
    private ColorRect _townDetailBackdrop = null!;
    private bool _townDetailOpen;

    [Signal]
    public delegate void TownRequestedEventHandler();

    [Signal]
    public delegate void OpenPlaceRequestedEventHandler(string placeId);

    [Signal]
    public delegate void BuyInvestmentRequestedEventHandler(string investmentId);

    public bool TownPanelOpen => _townPanel.Visible;

    public int PlaceRowCount => _townPanel.PlaceRowCount;

    public int InvestmentRowCount => _townPanel.InvestmentRowCount;

    public string PlaceRowText(string placeId) => _townPanel.PlaceRowText(placeId);

    public string InvestmentRowText(string investmentId) =>
        _townPanel.InvestmentRowText(investmentId);

    public bool PlaceOpenEnabled(string placeId) => _townPanel.PlaceOpenEnabled(placeId);

    public bool InvestmentBuyEnabled(string investmentId) =>
        _townPanel.InvestmentBuyEnabled(investmentId);

    public bool PlaceDetailEnabled(string placeId) => _townPanel.PlaceDetailEnabled(placeId);

    public bool InvestmentDetailEnabled(string investmentId) =>
        _townPanel.InvestmentDetailEnabled(investmentId);

    public string TownSearch => _townPanel.Search;

    public string TownSearchText => _townPanel.SearchText;

    public int TownSearchMatchCount => _townPanel.SearchMatchCount;

    public bool TownSearchEmpty => _townPanel.SearchEmpty;

    public bool TownSearchEmptyVisible => _townPanel.SearchEmptyVisible;

    public string TownSearchEmptyText => _townPanel.SearchEmptyText;

    public string TownSearchEmptyActionText => _townPanel.SearchEmptyActionText;

    public Button TownSearchEmptyActionNode => _townPanel.SearchEmptyActionNode;

    public LineEdit TownSearchField => _townPanel.SearchFieldNode;

    public Button TownSearchClearButton => _townPanel.SearchClearButtonNode;

    public HBoxContainer TownSearchRowNode => _townPanel.SearchRowNode;

    public string TownFilter => _townPanel.Filter;

    public int TownFilterTabs => _townPanel.FilterTabCount;

    public string TownFilterTextAt(int index) => _townPanel.FilterButtonTextAt(index);

    public bool TownFilterPressedAt(int index) => _townPanel.FilterButtonPressedAt(index);

    public Button TownFilterButtonAt(int index) => _townPanel.FilterButtonNodeAt(index);

    public HBoxContainer TownFilterRowNode => _townPanel.FilterRowNode;

    public bool TownFilterEmpty => _townPanel.FilterEmpty;

    public bool TownFilterEmptyVisible => _townPanel.FilterEmptyVisible;

    public string TownFilterEmptyText => _townPanel.FilterEmptyText;

    public string TownFilterEmptyActionText => _townPanel.FilterEmptyActionText;

    public Button TownFilterEmptyActionNode => _townPanel.FilterEmptyActionNode;

    public string TownSort => _townPanel.Sort;

    public string TownSortLabel => _townPanel.SortLabel;

    public Button TownSortButtonNode => _townPanel.SortButtonNode;

    public string TownPlaceIdAt(int index) => _townPanel.PlaceIdAt(index);

    public string TownInvestmentIdAt(int index) => _townPanel.InvestmentIdAt(index);

    public int VisiblePlaceRowCount => _townPanel.VisiblePlaceRowCount;

    public int VisibleInvestmentRowCount => _townPanel.VisibleInvestmentRowCount;

    public int TownVisibleRowCount => _townPanel.VisibleRowCount;

    public bool PlaceRowVisible(string placeId) => _townPanel.PlaceRowVisible(placeId);

    public bool InvestmentRowVisible(string investmentId) =>
        _townPanel.InvestmentRowVisible(investmentId);

    public bool PlaceTitleVisible => _townPanel.PlaceTitleVisible;

    public bool InvestmentTitleVisible => _townPanel.InvestmentTitleVisible;

    public void SetTownSearch(string text) => _townPanel.SetSearch(text);

    public void ClearTownSearch() => _townPanel.ClearSearch();

    public void PressTownSearchClear() => _townPanel.PressSearchClear();

    public void SetTownFilter(string? key) => _townPanel.SetFilter(key);

    public void ResetTownFilter() => _townPanel.ResetFilterToAll();

    public void PressTownFilter(int index) => _townPanel.PressFilter(index);

    public void PressTownFilterEmptyAction() => _townPanel.PressFilterEmptyAction();

    public void SetTownSort(string? sort) => _townPanel.SetSort(sort);

    public void CycleTownSort() => _townPanel.CycleSort();

    public bool TownDetailOpen => _townDetailOpen;

    public string TownDetailTitle => _townDetailPanel.TitleText;

    public string TownDetailKind => _townDetailPanel.KindText;

    public int TownDetailRowCount => _townDetailPanel.RowCount;

    public string TownDetailRowText(int index) => _townDetailPanel.RowTextAt(index);

    public void PressPlaceOpen(string placeId) => _townPanel.PressPlaceOpen(placeId);

    public void PressInvestmentBuy(string investmentId) =>
        _townPanel.PressInvestmentBuy(investmentId);

    public void PressPlaceDetail(string placeId) => _townPanel.PressPlaceDetail(placeId);

    public void PressInvestmentDetail(string investmentId) =>
        _townPanel.PressInvestmentDetail(investmentId);

    public void BindTown(SimHost host) => _townPanel.Bind(host);

    public void ScrollTownToInvestments() => _townPanel.ScrollToInvestments();

    /// <summary>_Ready 期间取详情浮层节点并接线；只此一处初始化。</summary>
    private void ReadyTownDetail()
    {
        InitDetailOverlay(
            "Town",
            ref _townDetailOverlay,
            ref _townDetailBackdrop,
            ref _townDetailPanel);
        _townDetailPanel.CloseRequested += CloseTownDetail;
        _townDetailBackdrop.GuiInput += OnTownDetailBackdropInput;
        _townPanel.PlaceDetailRequested += OpenTownDetailPlace;
        _townPanel.InvestmentDetailRequested += OpenTownDetailInvestment;
    }

    public void OpenTown()
    {
        CloseTownDetail();
        CancelBuildMode();
        CloseItems();
        _infoPanel.Clear();
        CloseShop();
        CloseRequests();
        CloseSkillShop();
        CloseBible();
        CloseWorkers();
        CloseGathering();
        CloseVehicles();
        CloseGrowth();
        CloseTours();
        CloseContests();
        CloseLog();
        SetMode(BottomMode.Action);
        _townPanel.OpenPanel();
    }

    public void CloseTown()
    {
        CloseTownDetail();
        _townPanel.ClosePanel();
    }

    public void RefreshTown() => _townPanel.Refresh();

    /// <summary>
    /// 打开场所详情：只在城镇面板已开时可开；条件/开放判定全部读规则，
    /// 找不到内容直接返回，不弹空浮层。
    /// </summary>
    public void OpenTownDetailPlace(string placeId)
    {
        if (!TownPanelOpen || _host is null || string.IsNullOrEmpty(placeId))
        {
            return;
        }

        ISimulation simulation = _host.Simulation;
        if (!simulation.Content.Places.TryGet(placeId, out PlaceDef? definition, out int handle)
            || definition is null)
        {
            return;
        }

        bool opened = simulation.Rules.Unlocks.IsPlaceOpened(handle);
        bool conditionsMet = simulation.Rules.Unlocks.ArePlaceConditionsMet(handle);
        string condition = string.IsNullOrEmpty(definition.TermExplain)
            ? TownPanel.ConditionText(simulation.Content, definition)
            : definition.TermExplain;

        _townDetailPanel.ShowPlace(definition, condition, opened, conditionsMet);
        ShowDetailOverlay(_townDetailOverlay, _townDetailPanel, ref _townDetailOpen);
    }

    /// <summary>
    /// 打开投资详情：份额读契约 InvestmentState，追加价与本月分红全部来自 Rules.Economy。
    /// </summary>
    public void OpenTownDetailInvestment(string investmentId)
    {
        if (!TownPanelOpen || _host is null || string.IsNullOrEmpty(investmentId))
        {
            return;
        }

        ISimulation simulation = _host.Simulation;
        if (!simulation.Content.Investments.TryGet(
                investmentId,
                out InvestmentDef? definition,
                out int handle)
            || definition is null)
        {
            return;
        }

        int shares = TownPanel.SharesOf(simulation, handle);
        long currentCost = simulation.Rules.Economy.InvestmentCost(handle);
        int monthIndex = simulation.Date.Year * 12 + simulation.Date.Month;
        long currentDividend = simulation.Rules.Economy.InvestmentDividend(handle, monthIndex);

        _townDetailPanel.ShowInvestment(definition, shares, currentCost, currentDividend);
        ShowDetailOverlay(_townDetailOverlay, _townDetailPanel, ref _townDetailOpen);
    }

    /// <summary>关闭详情浮层与遮罩；城镇面板保持原样。</summary>
    public void CloseTownDetail() =>
        HideDetailOverlay(_townDetailOverlay, _townDetailPanel, ref _townDetailOpen);

    /// <summary>smoke/演示用：走与点击「关闭」按钮相同的信号链路。</summary>
    public void PressTownDetailClose() => _townDetailPanel.PressClose();

    /// <summary>smoke/演示用：走与点击遮罩相同的处理函数。</summary>
    public void PressTownDetailBackdrop() =>
        OnTownDetailBackdropInput(BackdropClickEvent());

    /// <summary>点遮罩关闭；鼠标左键与触屏都接受，不处理滚动或移动。</summary>
    private void OnTownDetailBackdropInput(InputEvent @event) =>
        HandleDetailBackdrop(@event, CloseTownDetail);

    private void OnTownMenuPressed()
    {
        // 城镇入口挂在系统面板里：先关模态层，再由 Main 打开城镇面板。
        CloseSystemPanel();
        EmitSignal(SignalName.TownRequested);
    }
}
