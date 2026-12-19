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
