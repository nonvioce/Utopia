using System.Collections.Generic;
using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的加工/组合配方详情部分：浮层开合与只读字段渲染，不改模拟状态。</summary>
public partial class Hud
{
    private Control _recipeDetailOverlay = null!;
    private RecipeDetailPanel _recipeDetailPanel = null!;
    private ColorRect _recipeDetailBackdrop = null!;
    private bool _recipeDetailOpen;

    public bool RecipeDetailOpen => _recipeDetailOpen;

    public string RecipeDetailTitle => _recipeDetailPanel.TitleText;

    public string RecipeDetailKind => _recipeDetailPanel.KindText;

    public int RecipeDetailRowCount => _recipeDetailPanel.RowCount;

    public string RecipeDetailRowText(int index) => _recipeDetailPanel.RowTextAt(index);

    public bool FactoryRecipeDetailEnabled(string recipeId) =>
        _buildPanel.FactoryRecipeDetailEnabled(recipeId);

    public bool CombinationRecipeDetailEnabled(string recipeId) =>
        _buildPanel.CombinationRecipeDetailEnabled(recipeId);

    public void PressFactoryRecipeDetail(string recipeId) =>
        _buildPanel.PressFactoryRecipeDetail(recipeId);

    public void PressCombinationRecipeDetail(string recipeId) =>
        _buildPanel.PressCombinationRecipeDetail(recipeId);

    /// <summary>_Ready 期间取详情浮层节点并接线；只此一处初始化。</summary>
    private void ReadyRecipeDetail()
    {
        _recipeDetailOverlay = GetNode<Control>("RecipeDetailOverlay");
        _recipeDetailBackdrop = GetNode<ColorRect>(
            "RecipeDetailOverlay/RecipeDetailBackdrop");
        _recipeDetailPanel = GetNode<RecipeDetailPanel>(
            "RecipeDetailOverlay/RecipeDetailPanel");
        _recipeDetailOverlay.Visible = false;
        _recipeDetailOpen = false;
        _recipeDetailPanel.Hide();
        _recipeDetailPanel.ApplyStyles();
        _recipeDetailPanel.CloseRequested += CloseRecipeDetail;
        _recipeDetailBackdrop.GuiInput += OnRecipeDetailBackdropInput;
        _buildPanel.FactoryDetailRequested += OpenFactoryRecipeDetail;
        _buildPanel.CombineDetailRequested += OpenCombinationRecipeDetail;
    }

    /// <summary>
    /// 打开加工配方详情：只在建造面板已开时可开；定义取 Content.FactoryRecipes，
    /// 当前状态取 ValidateStartFactoryJob，找不到内容直接返回，不弹空浮层。
    /// </summary>
    public void OpenFactoryRecipeDetail(string recipeId)
    {
        if (!BuildPanelOpen || _host is null || string.IsNullOrEmpty(recipeId))
        {
            return;
        }

        ISimulation simulation = _host.Simulation;
        IContent content = simulation.Content;
        if (!content.FactoryRecipes.TryGet(recipeId, out FactoryRecipeDef? recipe, out _)
            || recipe is null)
        {
            return;
        }

        string buildingName = content.Buildings.TryGet(
                recipe.Building,
                out BuildingDef? building,
                out _)
            && building is not null
            ? building.Name ?? string.Empty
            : string.Empty;
        string inputsText = RecipeDetailText.InputsText(
            recipe.Inputs,
            cropId => CropName(content, cropId));
        string outputText = RecipeDetailText.OutputText(
            CropName(content, recipe.OutputCrop),
            recipe.OutputUnits);
        string durationText = RecipeDetailText.DurationText(
            recipe.DurationTicks,
            simulation.Calendar.TicksPerHour);
        string elementText = RecipeDetailText.ElementWeightsText(recipe.ElementWeights);
        CommandResult check = _host.ValidateStartFactoryJob(recipe.Id);
        bool canRun = check.IsSuccess;
        string errorText = canRun ? string.Empty : CommandErrorText.Describe(check);
        RecipeDetailText.DetailRow[] rows = RecipeDetailText.FactoryRows(
            recipe,
            buildingName,
            inputsText,
            outputText,
            durationText,
            elementText,
            canRun,
            errorText);

        ShowRecipeDetail(recipe.Name ?? string.Empty, RecipeDetailText.FactoryKindText, rows);
    }

    /// <summary>
    /// 打开组合配方详情：只在建造面板已开时可开；定义取 Content.CombinationRecipes，
    /// 当前状态取 ValidateCombine，找不到内容直接返回，不弹空浮层。
    /// </summary>
    public void OpenCombinationRecipeDetail(string recipeId)
    {
        if (!BuildPanelOpen || _host is null || string.IsNullOrEmpty(recipeId))
        {
            return;
        }

        ISimulation simulation = _host.Simulation;
        IContent content = simulation.Content;
        if (!content.CombinationRecipes.TryGet(
                recipeId,
                out CombinationRecipeDef? recipe,
                out _)
            || recipe is null)
        {
            return;
        }

        string inputsText = RecipeDetailText.InputsText(
            recipe.Inputs,
            cropId => CropName(content, cropId));
        string outputText = RecipeDetailText.OutputText(
            CropName(content, recipe.OutputCrop),
            recipe.OutputUnits);
        CommandResult check = _host.ValidateCombine(recipe.Id);
        bool canRun = check.IsSuccess;
        string errorText = canRun ? string.Empty : CommandErrorText.Describe(check);
        RecipeDetailText.DetailRow[] rows = RecipeDetailText.CombinationRows(
            recipe,
            inputsText,
            outputText,
            canRun,
            errorText);

        ShowRecipeDetail(
            recipe.Name ?? string.Empty,
            RecipeDetailText.CombinationKindText,
            rows);
    }

    private void ShowRecipeDetail(
        string title,
        string kind,
        IReadOnlyList<RecipeDetailText.DetailRow> rows)
    {
        bool first = !_recipeDetailOpen;
        _recipeDetailOpen = true;
        _recipeDetailPanel.Show(title, kind, rows);
        _recipeDetailOverlay.Visible = true;
        if (first)
        {
            UiMotionHost.For(_recipeDetailOverlay).ShowOverlay(
                _recipeDetailOverlay,
                _recipeDetailPanel);
        }
    }

    /// <summary>关闭详情浮层与遮罩；建造面板保持原样。</summary>
    public void CloseRecipeDetail()
    {
        if (!_recipeDetailOpen && !_recipeDetailOverlay.Visible)
        {
            return;
        }

        _recipeDetailOpen = false;
        if (_recipeDetailOverlay.Visible)
        {
            UiMotionHost.For(_recipeDetailOverlay).HideOverlay(
                _recipeDetailOverlay,
                _recipeDetailPanel,
                () =>
                {
                    _recipeDetailPanel.Hide();
                    _recipeDetailOverlay.Visible = false;
                });
            return;
        }

        _recipeDetailPanel.Hide();
        _recipeDetailOverlay.Visible = false;
    }

    /// <summary>smoke/演示用：走与点击「关闭」按钮相同的信号链路。</summary>
    public void PressRecipeDetailClose() => _recipeDetailPanel.PressClose();

    /// <summary>smoke/演示用：走与点击遮罩相同的处理函数。</summary>
    public void PressRecipeDetailBackdrop() =>
        OnRecipeDetailBackdropInput(new InputEventMouseButton
        {
            Pressed = true,
            ButtonIndex = MouseButton.Left,
        });

    /// <summary>点遮罩关闭；鼠标左键与触屏都接受，不处理滚动或移动。</summary>
    private void OnRecipeDetailBackdropInput(InputEvent @event)
    {
        if ((@event is InputEventMouseButton mouse
                && mouse.Pressed
                && mouse.ButtonIndex == MouseButton.Left)
            || (@event is InputEventScreenTouch touch && touch.Pressed))
        {
            CloseRecipeDetail();
        }
    }

    private static string CropName(IContent content, string cropId)
    {
        return content.Crops.TryGet(cropId, out CropDef? crop, out _)
            && crop is not null
            && !string.IsNullOrEmpty(crop.Name)
            ? crop.Name
            : cropId;
    }
}
