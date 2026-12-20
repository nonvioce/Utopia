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
    /// 底栏高度与操作行显隐的唯一口径：操作 tab 默认只留一行提示，
    /// 选中地块/建筑/动物后才展开操作行；仓库/种子/道具/建造各按自身高度。
    /// </summary>
    private void ApplyBottomLayout()
    {
        bool selected = HasSelection;
        float height;
        if (_mode == BottomMode.Build)
        {
            height = _buildPanel.CompactLayout ? BuildPanel.CompactHeight : BuildPanel.NormalHeight;
        }
        else if (_mode == BottomMode.Action)
        {
            height = BottomHintHeight;
        }
        else if (_mode == BottomMode.Seed)
        {
            // 4 列 × 180×140 的种子格两行 + 标题超过通用 258 高度，按实际内容撑开，
            // 保证网格整块落在安全区与底栏面板内。
            height = Mathf.Max(BottomContentHeight, _seedPanel.GetCombinedMinimumSize().Y);
        }
        else if (_mode == BottomMode.Items)
        {
            // 道具面板：标题 + 名称搜索行 + 类型筛选行 + 滚动区，比通用 258 多一行筛选。
            height = BottomItemHeight;
        }
        else
        {
            height = BottomContentHeight;
        }

        _panelBody.CustomMinimumSize = new Vector2(0f, height);
        _actionRow.Visible = _mode == BottomMode.Action && selected;
        _selectionHint.Visible = _mode == BottomMode.Action && !selected;
    }

    private bool HasSelection =>
        _infoPanel.PlotOpen || _infoPanel.BuildingOpen || _infoPanel.AnimalOpen;

    private void OnBuildCompactChanged(bool compact)
    {
        if (_mode == BottomMode.Build)
        {
            ApplyBottomLayout();
        }
    }
}
