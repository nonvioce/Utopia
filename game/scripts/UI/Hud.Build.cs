using Funfun.Game.Sim;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的建造部分：底部第 5 个 tab、面板开合与放置模式意图转发。</summary>
public partial class Hud
{
    private BuildPanel _buildPanel = null!;
    private Button _buildTab = null!;

    [Signal]
    public delegate void BuildRequestedEventHandler(string buildingId);

    [Signal]
    public delegate void BuildRoadRequestedEventHandler();

    [Signal]
    public delegate void BuildRemoveRoadRequestedEventHandler();

    [Signal]
    public delegate void BuildDemolishRequestedEventHandler();

    [Signal]
    public delegate void BuildCancelRequestedEventHandler();

    [Signal]
    public delegate void BuyLandRequestedEventHandler(string landId);

    [Signal]
    public delegate void ClearLandObstacleRequestedEventHandler(string landId);

    public bool BuildPanelOpen => _buildPanel.Visible;

    public int BuildRowCount => _buildPanel.RowCount;

    public int LandRowCount => _buildPanel.LandRowCount;

    public bool LandBuyEnabled(string landId) => _buildPanel.LandBuyEnabled(landId);

    public bool LandClearVisible(string landId) => _buildPanel.LandClearVisible(landId);

    public void PressLandBuy(string landId) => _buildPanel.PressLandBuy(landId);

    public void PressLandClear(string landId) => _buildPanel.PressLandClear(landId);

    public bool BuildModeActive => _buildPanel.ModeActive;

    public string BuildModeLabel => _buildPanel.ModeText;

    public bool BuildRowEnabled(string buildingId) => _buildPanel.BuildEnabled(buildingId);

    public void BindBuild(SimHost host) => _buildPanel.Bind(host);

    public void OpenBuilds() => SetMode(BottomMode.Build);

    public void RefreshBuild() => _buildPanel.Refresh();

    public void PressBuildBuilding(string buildingId) => _buildPanel.PressBuilding(buildingId);

    public void PressBuildRoad() => _buildPanel.PressRoad();

    public void PressBuildRemoveRoad() => _buildPanel.PressRemoveRoad();

    public void PressBuildDemolish() => _buildPanel.PressDemolish();

    /// <summary>只结束放置模式；只有模式真的在跑时才发 BuildCancelRequested。</summary>
    public void CancelBuildMode() => _buildPanel.Cancel();
}
