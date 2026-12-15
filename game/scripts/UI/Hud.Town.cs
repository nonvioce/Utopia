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
        _townDetailOverlay = GetNode<Control>("TownDetailOverlay");
        _townDetailBackdrop = GetNode<ColorRect>("TownDetailOverlay/TownDetailBackdrop");
        _townDetailPanel = GetNode<TownDetailPanel>("TownDetailOverlay/TownDetailPanel");
        _townDetailOverlay.Visible = false;
        _townDetailOpen = false;
        _townDetailPanel.Hide();
        _townDetailPanel.ApplyStyles();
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

        bool first = !_townDetailOpen;
        _townDetailOpen = true;
        _townDetailPanel.ShowPlace(definition, condition, opened, conditionsMet);
        _townDetailOverlay.Visible = true;
        if (first)
        {
            UiMotionHost.For(_townDetailOverlay).ShowOverlay(
                _townDetailOverlay,
                _townDetailPanel);
        }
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

        bool first = !_townDetailOpen;
        _townDetailOpen = true;
        _townDetailPanel.ShowInvestment(definition, shares, currentCost, currentDividend);
        _townDetailOverlay.Visible = true;
        if (first)
        {
            UiMotionHost.For(_townDetailOverlay).ShowOverlay(
                _townDetailOverlay,
                _townDetailPanel);
        }
    }

    /// <summary>关闭详情浮层与遮罩；城镇面板保持原样。</summary>
    public void CloseTownDetail()
    {
        if (!_townDetailOpen && !_townDetailOverlay.Visible)
        {
            return;
        }

        _townDetailOpen = false;
        if (_townDetailOverlay.Visible)
        {
            UiMotionHost.For(_townDetailOverlay).HideOverlay(
                _townDetailOverlay,
                _townDetailPanel,
                () =>
                {
                    _townDetailPanel.Hide();
                    _townDetailOverlay.Visible = false;
                });
            return;
        }

        _townDetailPanel.Hide();
        _townDetailOverlay.Visible = false;
    }

    /// <summary>smoke/演示用：走与点击「关闭」按钮相同的信号链路。</summary>
    public void PressTownDetailClose() => _townDetailPanel.PressClose();

    /// <summary>smoke/演示用：走与点击遮罩相同的处理函数。</summary>
    public void PressTownDetailBackdrop() =>
        OnTownDetailBackdropInput(new InputEventMouseButton
        {
            Pressed = true,
            ButtonIndex = MouseButton.Left,
        });

    /// <summary>点遮罩关闭；鼠标左键与触屏都接受，不处理滚动或移动。</summary>
    private void OnTownDetailBackdropInput(InputEvent @event)
    {
        if ((@event is InputEventMouseButton mouse
                && mouse.Pressed
                && mouse.ButtonIndex == MouseButton.Left)
            || (@event is InputEventScreenTouch touch && touch.Pressed))
        {
            CloseTownDetail();
        }
    }

    private void OnTownMenuPressed()
    {
        // 城镇入口挂在系统面板里：先关模态层，再由 Main 打开城镇面板。
        CloseSystemPanel();
        EmitSignal(SignalName.TownRequested);
    }
}
