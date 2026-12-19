using System.Collections.Generic;
using System.Text;
using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// BuildPanel 的加工/组合配方部分：只读内容表组行，按钮可用性全部走 SimHost 的 Validate 包。
/// 点按钮只发信号，命令由 Main 统一执行。
/// </summary>
public partial class BuildPanel
{
    private sealed class RecipeRow
    {
        public HBoxContainer Parent = null!;
        public string RecipeId = string.Empty;
        public Label Name = null!;
        public Label Flow = null!;
        public Label Extra = null!;
        public Button Detail = null!;
        public Button Action = null!;
    }

    [Signal]
    public delegate void StartFactoryJobRequestedEventHandler(string recipeId);

    [Signal]
    public delegate void CombineRequestedEventHandler(string recipeId);

    [Signal]
    public delegate void FactoryDetailRequestedEventHandler(string recipeId);

    [Signal]
    public delegate void CombineDetailRequestedEventHandler(string recipeId);

    private readonly List<RecipeRow> _factoryRows = new();
    private readonly List<RecipeRow> _combineRows = new();
    private VBoxContainer _factoryBox = null!;
    private VBoxContainer _combineBox = null!;
    private Label _factoryTitle = null!;
    private Label _combineTitle = null!;

    public int FactoryRecipeRowCount => _factoryRows.Count;

    public int CombinationRecipeRowCount => _combineRows.Count;

    public bool FactoryRecipeEnabled(string recipeId) =>
        FindRecipeRow(_factoryRows, recipeId)?.Action.Disabled == false;

    public bool CombineEnabled(string recipeId) =>
        FindRecipeRow(_combineRows, recipeId)?.Action.Disabled == false;

    public string FactoryRecipeText(string recipeId) =>
        RecipeText(FindRecipeRow(_factoryRows, recipeId));

    public string CombinationRecipeText(string recipeId) =>
        RecipeText(FindRecipeRow(_combineRows, recipeId));

    public void PressFactoryRecipe(string recipeId) => PressRecipe(_factoryRows, recipeId, true);

    public void PressCombineRecipe(string recipeId) => PressRecipe(_combineRows, recipeId, false);

    public bool FactoryRecipeDetailEnabled(string recipeId) =>
        FindRecipeRow(_factoryRows, recipeId) is not null;

    public bool CombinationRecipeDetailEnabled(string recipeId) =>
        FindRecipeRow(_combineRows, recipeId) is not null;

    public void PressFactoryRecipeDetail(string recipeId) =>
        PressRecipeDetail(_factoryRows, recipeId, true);

    public void PressCombinationRecipeDetail(string recipeId) =>
        PressRecipeDetail(_combineRows, recipeId, false);

    private void BuildCraftRows()
    {
        const string root = "BuildScroll/BuildContent/";
        _factoryTitle = GetNode<Label>(root + "FactoryTitle");
        _combineTitle = GetNode<Label>(root + "CombineTitle");
        _factoryBox = GetNode<VBoxContainer>(root + "FactoryRows");
        _combineBox = GetNode<VBoxContainer>(root + "CombineRows");
        ClearRecipeBox(_factoryBox, _factoryRows);
        ClearRecipeBox(_combineBox, _combineRows);
        if (_host is null)
        {
            return;
        }

        IContentTable<FactoryRecipeDef> factories = _host.Simulation.Content.FactoryRecipes;
        var ids = new List<string>(factories.Count);
        for (int handle = 0; handle < factories.Count; handle++)
        {
            ids.Add(factories[handle].Id);
        }

        ids.Sort(System.StringComparer.Ordinal);
        for (int i = 0; i < ids.Count; i++)
        {
            RecipeRow row = MakeRecipeRow(ids[i], factory: true);
            _factoryRows.Add(row);
            _factoryBox.AddChild(row.Parent);
        }

        IContentTable<CombinationRecipeDef> combinations = _host.Simulation.Content.CombinationRecipes;
        ids = new List<string>(combinations.Count);
        for (int handle = 0; handle < combinations.Count; handle++)
        {
            ids.Add(combinations[handle].Id);
        }

        ids.Sort(System.StringComparer.Ordinal);
        for (int i = 0; i < ids.Count; i++)
        {
            RecipeRow row = MakeRecipeRow(ids[i], factory: false);
            _combineRows.Add(row);
            _combineBox.AddChild(row.Parent);
        }

        if (factories.Count == 0)
        {
            _factoryEmpty = PanelChrome.MakeEmptyState(
                "gear",
                "还没有加工配方",
                "去种地",
                () => EmitSignal(SignalName.NextStepRequested, "seeds"));
            _factoryBox.AddChild(_factoryEmpty);
        }
        else
        {
            _factoryEmpty = null;
        }

        if (combinations.Count == 0)
        {
            _combineEmpty = PanelChrome.MakeEmptyState(
                "gear",
                "还没有组合配方",
                "去种地",
                () => EmitSignal(SignalName.NextStepRequested, "seeds"));
            _combineBox.AddChild(_combineEmpty);
        }
        else
        {
            _combineEmpty = null;
        }
    }

    private static void ClearRecipeBox(VBoxContainer box, List<RecipeRow> rows)
    {
        for (int i = box.GetChildCount() - 1; i >= 0; i--)
        {
            Node child = box.GetChild(i);
            box.RemoveChild(child);
            child.QueueFree();
        }

        rows.Clear();
    }

    private RecipeRow MakeRecipeRow(string recipeId, bool factory)
    {
        var parent = new HBoxContainer
        {
            CustomMinimumSize = new Vector2(0, 30),
        };
        parent.AddThemeConstantOverride("separation", 8);

        var row = new RecipeRow
        {
            RecipeId = recipeId,
            Name = MakeLabel(150, 18),
            Flow = MakeLabel(0, 17),
            Extra = MakeLabel(96, 16),
            Detail = new TouchTarget
            {
                Text = "详情",
                CustomMinimumSize = new Vector2(56, 30),
            },
            Action = new TouchTarget
            {
                Text = factory ? "开工" : "组合",
                CustomMinimumSize = new Vector2(76, 30),
            },
        };
        row.Name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.Flow.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.Extra.HorizontalAlignment = HorizontalAlignment.Right;
        row.Detail.Pressed += () =>
        {
            if (factory)
            {
                EmitSignal(SignalName.FactoryDetailRequested, recipeId);
            }
            else
            {
                EmitSignal(SignalName.CombineDetailRequested, recipeId);
            }
        };
        row.Action.Pressed += () =>
        {
            if (factory)
            {
                PressFactoryRecipe(recipeId);
            }
            else
            {
                PressCombineRecipe(recipeId);
            }
        };

        parent.AddChild(row.Name);
        parent.AddChild(row.Flow);
        parent.AddChild(row.Extra);
        parent.AddChild(row.Detail);
        parent.AddChild(row.Action);
        row.Parent = parent;
        return row;
    }

    /// <summary>每次刷新都重读内容与 Validate，不在表现层缓存原料或金币判断。</summary>
    private void RefreshCraft(IContent content)
    {
        if (_host is null)
        {
            return;
        }

        for (int i = 0; i < _factoryRows.Count; i++)
        {
            RecipeRow row = _factoryRows[i];
            if (!content.FactoryRecipes.TryGet(row.RecipeId, out FactoryRecipeDef? recipe, out _)
                || recipe is null)
            {
                ResetRow(row);
                continue;
            }

            row.Name.Text = recipe.Name;
            row.Flow.Text = FlowText(content, recipe.Inputs, recipe.OutputCrop, recipe.OutputUnits);
            row.Extra.Text = DurationText(recipe.DurationTicks);
            row.Action.Disabled = !_host.CanStartFactoryJob(recipe.Id);
        }

        for (int i = 0; i < _combineRows.Count; i++)
        {
            RecipeRow row = _combineRows[i];
            if (!content.CombinationRecipes.TryGet(row.RecipeId, out CombinationRecipeDef? recipe, out _)
                || recipe is null)
            {
                ResetRow(row);
                continue;
            }

            row.Name.Text = recipe.Name;
            row.Flow.Text = FlowText(content, recipe.Inputs, recipe.OutputCrop, recipe.OutputUnits);
            row.Extra.Text = recipe.GoldCost + " 金";
            row.Action.Disabled = !_host.CanCombine(recipe.Id);
        }
    }

}
