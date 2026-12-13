using Funfun.Game.Sim;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的采集部分：系统菜单入口、面板开合与采集意图转发。</summary>
public partial class Hud
{
    private GatherPanel _gatherPanel = null!;
    private Button _gatherButton = null!;

    [Signal]
    public delegate void GatherRequestedEventHandler();

    [Signal]
    public delegate void GatherNodeRequestedEventHandler(string nodeId);

    public bool GatherPanelOpen => _gatherPanel.Visible;

    public int GatherRowCount => _gatherPanel.RowCount;

    public string GatherRowText(string nodeId) => _gatherPanel.RowText(nodeId);

    public bool GatherEnabled(string nodeId) => _gatherPanel.GatherEnabled(nodeId);

    public void PressGather(string nodeId) => _gatherPanel.PressGather(nodeId);

    public void BindGather(SimHost host) => _gatherPanel.Bind(host);

    public void OpenGathering()
    {
        CancelBuildMode();
        CloseItems();
        _infoPanel.Clear();
        CloseShop();
        CloseRequests();
        CloseSkillShop();
        CloseBible();
        CloseWorkers();
        CloseVehicles();
        CloseGrowth();
        CloseTown();
        CloseTours();
        CloseContests();
        CloseLog();
        HidePlotTag();
        _gatherPanel.OpenPanel();
    }

    public void CloseGathering() => _gatherPanel.ClosePanel();

    public void RefreshGathering() => _gatherPanel.Refresh();

    private void OnGatherMenuPressed()
    {
        // 采集入口挂在系统面板里：先关模态层，再由 Main 打开采集面板。
        CloseSystemPanel();
        EmitSignal(SignalName.GatherRequested);
    }
}
