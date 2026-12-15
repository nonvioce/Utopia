using System;
using System.Collections.Generic;
using System.Text;
using Funfun.Sim.Content;

namespace Funfun.Game.UI;

/// <summary>
/// 加工/组合配方详情浮层的纯文案源：只做定义字段与只读校验结果的展示格式化，
/// 不换算百分比、不推导效率/收益/品质结论。面板构建、smoke 断言与字形样本共用这一份文案。
/// </summary>
public static class RecipeDetailText
{
    public readonly record struct DetailRow(string Label, string Value);

    public const string FactoryKindText = "加工";
    public const string CombinationKindText = "组合";
    public const string CloseButtonText = "关闭";
    public const string EmptyText = "无";

    public const string ElementSweet = "甜";
    public const string ElementSour = "酸";
    public const string ElementBitter = "苦";
    public const string ElementSalty = "咸";
    public const string ElementUmami = "鲜";
    public const string ElementFresh = "爽";
    public const string ElementAromatic = "香";
    public const string ElementTexture = "口感";

    /// <summary>八维元素名，顺序同 <see cref="CropDef.Elements"/>。</summary>
    public static readonly string[] ElementNames =
    {
        ElementSweet,
        ElementSour,
        ElementBitter,
        ElementSalty,
        ElementUmami,
        ElementFresh,
        ElementAromatic,
        ElementTexture,
    };

    public static string BuildingText(string buildingId, string buildingName)
    {
        if (string.IsNullOrEmpty(buildingId))
        {
            return EmptyText;
        }

        return string.IsNullOrEmpty(buildingName) ? buildingId : buildingName;
    }

    public static string InputsText(
        IReadOnlyList<FactoryInputDef> inputs,
        Func<string, string> cropName)
    {
        if (inputs is null || inputs.Count == 0)
        {
            return EmptyText;
        }

        var text = new StringBuilder();
        for (int i = 0; i < inputs.Count; i++)
        {
            FactoryInputDef input = inputs[i];
            if (input is null)
            {
                continue;
            }

            string name = cropName is null ? string.Empty : cropName(input.Crop);
            if (string.IsNullOrEmpty(name))
            {
                name = input.Crop ?? string.Empty;
            }

            if (text.Length > 0)
            {
                text.Append(" + ");
            }

            text.Append(name).Append(" × ").Append(input.Units);
        }

        return text.Length == 0 ? EmptyText : text.ToString();
    }

    public static string OutputText(string cropName, int units)
    {
        if (string.IsNullOrEmpty(cropName))
        {
            return EmptyText;
        }

        return cropName + " × " + units;
    }

    public static string DurationText(int ticks, int ticksPerHour)
    {
        if (ticksPerHour > 0 && ticks % ticksPerHour == 0)
        {
            return ticks / ticksPerHour + " 小时";
        }

        return ticks + " tick";
    }

    public static string ElementWeightsText(IReadOnlyList<int> weights)
    {
        if (weights is null || weights.Count == 0)
        {
            return EmptyText;
        }

        int count = Math.Min(weights.Count, ElementNames.Length);
        var text = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            int value = weights[i];
            if (value == 0)
            {
                continue;
            }

            if (text.Length > 0)
            {
                text.Append(" · ");
            }

            text.Append(ElementNames[i]).Append(' ').Append(value);
        }

        return text.Length == 0 ? EmptyText : text + "（万分比）";
    }

    public static string StatusText(bool canRun, string errorText)
    {
        if (canRun)
        {
            return "可开工";
        }

        return string.IsNullOrEmpty(errorText)
            ? "不可开工"
            : "不可开工 · " + errorText;
    }

    public static DetailRow[] FactoryRows(
        FactoryRecipeDef definition,
        string buildingName,
        string inputsText,
        string outputText,
        string durationText,
        string elementText,
        bool canRun,
        string errorText)
    {
        return new[]
        {
            new DetailRow("类型", FactoryKindText),
            new DetailRow("所需建筑", BuildingText(definition.Building, buildingName)),
            new DetailRow("原料", EmptyIfBlank(inputsText)),
            new DetailRow("成品", EmptyIfBlank(outputText)),
            new DetailRow("加工时长", durationText ?? string.Empty),
            new DetailRow("元素权重", EmptyIfBlank(elementText)),
            new DetailRow("说明", EmptyIfBlank(definition.Description)),
            new DetailRow("当前状态", StatusText(canRun, errorText)),
        };
    }

    public static DetailRow[] CombinationRows(
        CombinationRecipeDef definition,
        string inputsText,
        string outputText,
        bool canRun,
        string errorText)
    {
        return new[]
        {
            new DetailRow("类型", CombinationKindText),
            new DetailRow("原料", EmptyIfBlank(inputsText)),
            new DetailRow("成品", EmptyIfBlank(outputText)),
            new DetailRow("手续费", definition.GoldCost + " 金"),
            new DetailRow("说明", EmptyIfBlank(definition.Description)),
            new DetailRow("当前状态", StatusText(canRun, errorText)),
        };
    }

    private static string EmptyIfBlank(string value) =>
        string.IsNullOrWhiteSpace(value) ? EmptyText : value;
}
