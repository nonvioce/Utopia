using Funfun.Game.Sim;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的城镇部分：系统菜单入口、面板开合与场所/投资购买意图转发。</summary>
public partial class Hud
{
    private TownPanel _townPanel = null!;
    private Button _townButton = null!;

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

    public void PressPlaceOpen(string placeId) => _townPanel.PressPlaceOpen(placeId);

    public void PressInvestmentBuy(string investmentId) =>
        _townPanel.PressInvestmentBuy(investmentId);

    public void BindTown(SimHost host) => _townPanel.Bind(host);

    public void ScrollTownToInvestments() => _townPanel.ScrollToInvestments();

    public void OpenTown()
    {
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

    public void CloseTown() => _townPanel.ClosePanel();

    public void RefreshTown() => _townPanel.Refresh();

    private void OnTownMenuPressed()
    {
        // 城镇入口挂在系统面板里：先关模态层，再由 Main 打开城镇面板。
        CloseSystemPanel();
        EmitSignal(SignalName.TownRequested);
    }
}
