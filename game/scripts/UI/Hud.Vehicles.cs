using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的车库部分：系统菜单入口、面板开合与购买/升级意图转发。</summary>
public partial class Hud
{
    private VehiclePanel _vehiclePanel = null!;
    private Button _vehicleButton = null!;
    private Control _vehicleDetailOverlay = null!;
    private VehicleDetailPanel _vehicleDetailPanel = null!;
    private ColorRect _vehicleDetailBackdrop = null!;
    private bool _vehicleDetailOpen;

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

    public bool VehicleDetailOpen => _vehicleDetailOpen;

    public string VehicleDetailTitle => _vehicleDetailPanel.TitleText;

    public string VehicleDetailKind => _vehicleDetailPanel.KindText;

    public int VehicleDetailRowCount => _vehicleDetailPanel.RowCount;

    public string VehicleDetailRowText(int index) => _vehicleDetailPanel.RowTextAt(index);

    public bool VehicleDetailEnabled(string vehicleId) =>
        _vehiclePanel.VehicleDetailEnabled(vehicleId);

    public void PressBuyVehicle(string vehicleId) => _vehiclePanel.PressBuy(vehicleId);

    public void PressUpgradeVehicle(string vehicleId) => _vehiclePanel.PressUpgrade(vehicleId);

    public void PressVehicleDetail(string vehicleId) => _vehiclePanel.PressVehicleDetail(vehicleId);

    public void BindVehicles(SimHost host) => _vehiclePanel.Bind(host);

    /// <summary>_Ready 期间取详情浮层节点并接线；只此一处初始化。</summary>
    private void ReadyVehicleDetail()
    {
        _vehicleDetailOverlay = GetNode<Control>("VehicleDetailOverlay");
        _vehicleDetailBackdrop = GetNode<ColorRect>(
            "VehicleDetailOverlay/VehicleDetailBackdrop");
        _vehicleDetailPanel = GetNode<VehicleDetailPanel>(
            "VehicleDetailOverlay/VehicleDetailPanel");
        _vehicleDetailOverlay.Visible = false;
        _vehicleDetailOpen = false;
        _vehicleDetailPanel.Hide();
        _vehicleDetailPanel.ApplyStyles();
        _vehicleDetailPanel.CloseRequested += CloseVehicleDetail;
        _vehicleDetailBackdrop.GuiInput += OnVehicleDetailBackdropInput;
        _vehiclePanel.VehicleDetailRequested += OpenVehicleDetail;
    }

    public void OpenVehicles()
    {
        CloseVehicleDetail();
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

    public void CloseVehicles()
    {
        CloseVehicleDetail();
        _vehiclePanel.ClosePanel();
    }

    public void RefreshVehicles() => _vehiclePanel.Refresh();

    /// <summary>
    /// 打开车辆详情：只在车库面板已开时可开；定义取 Content.Vehicles，已拥有时的
    /// 等级/状态/位置取 Vehicle 组件、载重与升级费取 Rules.Production；找不到内容直接返回。
    /// </summary>
    public void OpenVehicleDetail(string vehicleId)
    {
        if (!VehiclePanelOpen || _host is null || string.IsNullOrEmpty(vehicleId))
        {
            return;
        }

        ISimulation simulation = _host.Simulation;
        IContent content = simulation.Content;
        if (!content.Vehicles.TryGet(vehicleId, out VehicleDef? definition, out int handle)
            || definition is null)
        {
            return;
        }

        bool owned = false;
        EntityId entity = default;
        foreach (EntityId candidate in simulation.World.EntitiesWith<Vehicle>())
        {
            if (simulation.World.Get<Vehicle>(candidate).VehicleHandle == handle)
            {
                owned = true;
                entity = candidate;
                break;
            }
        }

        int level = 0;
        int capacity = 0;
        long upgradeCost = -1;
        VehiclePhase phase = VehiclePhase.Idle;
        int gridX = -1;
        int gridY = -1;
        if (owned)
        {
            Vehicle state = simulation.World.Get<Vehicle>(entity);
            level = state.Level;
            phase = state.Phase;
            gridX = state.GridX;
            gridY = state.GridY;
            capacity = simulation.Rules.Production.VehicleCapacity(entity);
            upgradeCost = simulation.Rules.Production.VehicleUpgradeCost(entity);
        }

        VehicleDetailText.DetailRow[] rows = VehicleDetailText.Rows(
            definition,
            owned,
            level,
            capacity,
            upgradeCost,
            phase,
            gridX,
            gridY);

        bool first = !_vehicleDetailOpen;
        _vehicleDetailOpen = true;
        _vehicleDetailPanel.Show(definition, rows);
        _vehicleDetailOverlay.Visible = true;
        if (first)
        {
            UiMotionHost.For(_vehicleDetailOverlay).ShowOverlay(
                _vehicleDetailOverlay,
                _vehicleDetailPanel);
        }
    }

    /// <summary>关闭详情浮层与遮罩；车库面板保持原样。</summary>
    public void CloseVehicleDetail()
    {
        if (!_vehicleDetailOpen && !_vehicleDetailOverlay.Visible)
        {
            return;
        }

        _vehicleDetailOpen = false;
        if (_vehicleDetailOverlay.Visible)
        {
            UiMotionHost.For(_vehicleDetailOverlay).HideOverlay(
                _vehicleDetailOverlay,
                _vehicleDetailPanel,
                () =>
                {
                    _vehicleDetailPanel.Hide();
                    _vehicleDetailOverlay.Visible = false;
                });
            return;
        }

        _vehicleDetailPanel.Hide();
        _vehicleDetailOverlay.Visible = false;
    }

    /// <summary>smoke/演示用：走与点击「关闭」按钮相同的信号链路。</summary>
    public void PressVehicleDetailClose() => _vehicleDetailPanel.PressClose();

    /// <summary>smoke/演示用：走与点击遮罩相同的处理函数。</summary>
    public void PressVehicleDetailBackdrop() =>
        OnVehicleDetailBackdropInput(new InputEventMouseButton
        {
            Pressed = true,
            ButtonIndex = MouseButton.Left,
        });

    /// <summary>点遮罩关闭；鼠标左键与触屏都接受，不处理滚动或移动。</summary>
    private void OnVehicleDetailBackdropInput(InputEvent @event)
    {
        if ((@event is InputEventMouseButton mouse
                && mouse.Pressed
                && mouse.ButtonIndex == MouseButton.Left)
            || (@event is InputEventScreenTouch touch && touch.Pressed))
        {
            CloseVehicleDetail();
        }
    }

    private void OnVehicleMenuPressed()
    {
        // 车库入口挂在系统面板里：先关模态层，再由 Main 打开车库面板。
        CloseSystemPanel();
        EmitSignal(SignalName.VehiclesRequested);
    }
}
