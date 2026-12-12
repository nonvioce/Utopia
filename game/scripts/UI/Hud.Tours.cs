using Funfun.Game.Sim;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的观光部分：系统菜单入口、面板开合与发现/执行意图转发。</summary>
public partial class Hud
{
    private TourPanel _tourPanel = null!;
    private Button _tourButton = null!;

    [Signal]
    public delegate void ToursRequestedEventHandler();

    [Signal]
    public delegate void DiscoverToursRequestedEventHandler();

    [Signal]
    public delegate void ExecuteTourRequestedEventHandler(string tourId);

    public bool ToursPanelOpen => _tourPanel.Visible;

    public int TourRowCount => _tourPanel.RowCount;

    public bool TourDiscoverEnabled => _tourPanel.DiscoverEnabled;

    public string TourRowText(string tourId) => _tourPanel.TourRowText(tourId);

    public bool TourActionEnabled(string tourId) => _tourPanel.TourActionEnabled(tourId);

    public void PressTourDiscover() => _tourPanel.PressDiscover();

    public void PressTourExecute(string tourId) => _tourPanel.PressTour(tourId);

    public void BindTours(SimHost host) => _tourPanel.Bind(host);

    public void OpenTours()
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
        CloseTown();
        CloseContests();
        CloseLog();
        SetMode(BottomMode.Action);
        _tourPanel.OpenPanel();
    }

    public void CloseTours() => _tourPanel.ClosePanel();

    public void RefreshTours() => _tourPanel.Refresh();

    private void OnToursMenuPressed()
    {
        // 观光入口挂在系统面板里：先关模态层，再由 Main 打开观光面板。
        CloseSystemPanel();
        EmitSignal(SignalName.ToursRequested);
    }
}
