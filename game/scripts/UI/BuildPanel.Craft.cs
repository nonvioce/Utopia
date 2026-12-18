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

    private static void ResetRow(RecipeRow row)
    {
        row.Name.Text = "—";
        row.Flow.Text = string.Empty;
        row.Extra.Text = string.Empty;
        row.Action.Disabled = true;
    }

    private string FlowText(
        IContent content,
        IReadOnlyList<FactoryInputDef> inputs,
        string outputCrop,
        int outputUnits)
    {
        var text = new StringBuilder();
        for (int i = 0; i < inputs.Count; i++)
        {
            if (i > 0)
            {
                text.Append(" + ");
            }

            FactoryInputDef input = inputs[i];
            text.Append(CropName(content, input.Crop)).Append('×').Append(input.Units);
        }

        text.Append(" → ").Append(CropName(content, outputCrop)).Append('×').Append(outputUnits);
        return text.ToString();
    }

    private static string CropName(IContent content, string cropId)
    {
        return content.Crops.TryGet(cropId, out CropDef? crop, out _) && crop is not null
            ? crop.Name
            : cropId;
    }

    /// <summary>时长按游戏内小时展示；不能整除时回退到 tick，避免表现层自己编时间。</summary>
    private string DurationText(int ticks)
    {
        if (_host is not null)
        {
            int perHour = _host.Simulation.Calendar.TicksPerHour;
            if (perHour > 0 && ticks % perHour == 0)
            {
                return ticks / perHour + " 小时";
            }
        }

        return ticks + " tick";
    }

    private void ApplyCraftStyles()
    {
        // Hud.ApplyTheme 会在 Build 之前先调一次；配方节点在 Bind 时才取，先跳过。
        if (_factoryTitle is null)
        {
            return;
        }

        Color text = UiStyles.Ink;
        Color muted = UiStyles.Muted;
        UiStyles.ApplyLabel(GetNode<Label>("BuildScroll/BuildContent/BuildingTitle"), UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_factoryTitle, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_combineTitle, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);

        ApplyRecipeRowStyles(_factoryRows, text, muted);
        ApplyRecipeRowStyles(_combineRows, text, muted);
    }

    private static void ApplyRecipeRowStyles(List<RecipeRow> rows, Color text, Color muted)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            RecipeRow row = rows[i];
            UiStyles.ApplyLabel(row.Name, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);
            UiStyles.ApplyLabel(row.Flow, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Muted);
            UiStyles.ApplyLabel(row.Extra, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Gold);
            UiStyles.ApplyCompactButtonStyle(row.Detail);
            UiStyles.ApplyCompactButtonStyle(row.Action);
        }
    }

    private void PressRecipe(List<RecipeRow> rows, string recipeId, bool factory)
    {
        RecipeRow? row = FindRecipeRow(rows, recipeId);
        if (row is null || row.Action.Disabled)
        {
            return;
        }

        if (factory)
        {
            EmitSignal(SignalName.StartFactoryJobRequested, recipeId);
        }
        else
        {
            EmitSignal(SignalName.CombineRequested, recipeId);
        }
    }

    private void PressRecipeDetail(List<RecipeRow> rows, string recipeId, bool factory)
    {
        RecipeRow? row = FindRecipeRow(rows, recipeId);
        if (row is null)
        {
            return;
        }

        if (factory)
        {
            EmitSignal(SignalName.FactoryDetailRequested, recipeId);
        }
        else
        {
            EmitSignal(SignalName.CombineDetailRequested, recipeId);
        }
    }

    private static RecipeRow? FindRecipeRow(List<RecipeRow> rows, string recipeId)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i].RecipeId == recipeId)
            {
                return rows[i];
            }
        }

        return null;
    }

    private static string RecipeText(RecipeRow? row)
    {
        return row is null
            ? string.Empty
            : row.Name.Text + "|" + row.Flow.Text + "|" + row.Extra.Text;
    }
}
