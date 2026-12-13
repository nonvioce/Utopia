using Funfun.Game.Sim;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的车库部分：系统菜单入口、面板开合与购买/升级意图转发。</summary>
public partial class Hud
{
    private VehiclePanel _vehiclePanel = null!;
    private Button _vehicleButton = null!;

    [Signal]
    public delegate void VehiclesRequestedEventHandler();

    [Signal]
    public delegate void BuyVehicleRequestedEventHandler(string vehicleId);

    [Signal]
    public delegate void UpgradeVehicleRequestedEventHandler(int vehicleValue);

    public bool VehiclePanelOpen => _vehiclePanel.Visible;

    public int VehicleRowCount => _vehiclePanel.RowCount;

    public string VehicleRowText(string vehicleId) => _vehiclePanel.RowText(vehicleId);

    public bool VehicleBuyEnabled(string vehicleId) => _vehiclePanel.BuyEnabled(vehicleId);

    public bool VehicleUpgradeEnabled(string vehicleId) => _vehiclePanel.UpgradeEnabled(vehicleId);

    public int OwnedVehicleValue(string vehicleId) => _vehiclePanel.OwnedValue(vehicleId);

    public void PressBuyVehicle(string vehicleId) => _vehiclePanel.PressBuy(vehicleId);

    public void PressUpgradeVehicle(string vehicleId) => _vehiclePanel.PressUpgrade(vehicleId);

    public void BindVehicles(SimHost host) => _vehiclePanel.Bind(host);

    public void OpenVehicles()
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
        CloseGrowth();
        CloseTown();
        CloseTours();
        CloseContests();
        CloseLog();
        HidePlotTag();
        _vehiclePanel.OpenPanel();
    }

    public void CloseVehicles() => _vehiclePanel.ClosePanel();

    public void RefreshVehicles() => _vehiclePanel.Refresh();

    private void OnVehicleMenuPressed()
    {
        // 车库入口挂在系统面板里：先关模态层，再由 Main 打开车库面板。
        CloseSystemPanel();
        EmitSignal(SignalName.VehiclesRequested);
    }
}
