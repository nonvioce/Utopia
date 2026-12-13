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

    [Signal]
    public delegate void StartFactoryJobRequestedEventHandler(string recipeId);

    [Signal]
    public delegate void CombineRequestedEventHandler(string recipeId);

    public bool BuildPanelOpen => _buildPanel.Visible;

    public int BuildRowCount => _buildPanel.RowCount;

    public int LandRowCount => _buildPanel.LandRowCount;

    public int FactoryRecipeRowCount => _buildPanel.FactoryRecipeRowCount;

    public int CombinationRecipeRowCount => _buildPanel.CombinationRecipeRowCount;

    public bool FactoryRecipeEnabled(string recipeId) => _buildPanel.FactoryRecipeEnabled(recipeId);

    public bool CombineEnabled(string recipeId) => _buildPanel.CombineEnabled(recipeId);

    public string FactoryRecipeText(string recipeId) => _buildPanel.FactoryRecipeText(recipeId);

    public string CombinationRecipeText(string recipeId) =>
        _buildPanel.CombinationRecipeText(recipeId);

    public bool LandBuyEnabled(string landId) => _buildPanel.LandBuyEnabled(landId);

    public bool LandClearVisible(string landId) => _buildPanel.LandClearVisible(landId);

    public void PressLandBuy(string landId) => _buildPanel.PressLandBuy(landId);

    public void PressLandClear(string landId) => _buildPanel.PressLandClear(landId);

    public void PressFactoryRecipe(string recipeId) => _buildPanel.PressFactoryRecipe(recipeId);

    public void PressCombineRecipe(string recipeId) => _buildPanel.PressCombineRecipe(recipeId);

    public bool BuildModeActive => _buildPanel.ModeActive;

    public string BuildModeLabel => _buildPanel.ModeText;

    public bool BuildCompact => _buildPanel.CompactLayout;

    public bool BuildScrollVisible => _buildPanel.ScrollVisible;

    public int BuildCategoryCount => _buildPanel.CategoryCount;

    public string BuildCategoryText => _buildPanel.CategoryText;

    public string BuildSelectedCategory => _buildPanel.SelectedCategoryId;

    public string BuildSelectedCategoryLabel => _buildPanel.SelectedCategoryLabel;

    public bool BuildDangerArmed => _buildPanel.DangerArmed;

    public void SelectBuildCategory(string categoryId) => _buildPanel.SelectCategory(categoryId);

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

    /// <summary>
    /// 建造放置时半收起底栏，把地图让出来；切回其它 tab 恢复通用 258 高。
    /// 只在建造 tab 活跃时改共享 PanelBody，避免影响仓库/道具面板。
    /// </summary>
    private void ApplyBuildPanelHeight()
    {
        float height = _mode == BottomMode.Build
            ? (_buildPanel.CompactLayout ? BuildPanel.CompactHeight : BuildPanel.NormalHeight)
            : 258f;
        _panelBody.CustomMinimumSize = new Vector2(0f, height);
    }

    private void OnBuildCompactChanged(bool compact)
    {
        if (_mode == BottomMode.Build)
        {
            ApplyBuildPanelHeight();
        }
    }
}
