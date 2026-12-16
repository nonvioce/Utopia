using System.Collections.Generic;
using System.Globalization;
using Funfun.Sim.Content;

namespace Funfun.Game.UI;

/// <summary>
/// 成长（执照 / 研究）详情浮层的纯文案源：只格式化契约定义的只读字段，
/// 不推导收益/回本/是否值得购买，也不在表现层判金币是否足够。
/// </summary>
internal static class GrowthDetailText
{
    public readonly record struct DetailRow(string Label, string Value);

    public const string KindLicense = "执照";
    public const string KindResearch = "研究";
    public const string CloseButtonText = "关闭";
    public const string NoneText = "无";
    public const string YesText = "是";
    public const string NoText = "否";
    public const string NoPrereqText = "无前置";
    public const string PrereqMetText = "已满足";
    public const string PrereqUnmetText = "未满足";
    public const string DoneText = "已完成";
    public const string TodoText = "未完成";
    public const string UnlockedText = "已解锁";
    public const string LockedText = "未解锁";

    private const string ListSeparator = "、";

    public static string BoolText(bool value) => value ? YesText : NoText;

    public static string GoldText(long cost) =>
        cost <= 0 ? NoneText : cost.ToString(CultureInfo.InvariantCulture) + " 金";

    public static string TextOrNone(string? text) =>
        string.IsNullOrWhiteSpace(text) ? NoneText : text.Trim();

    public static string LicenseKindText(LicenseKind kind) => kind switch
    {
        LicenseKind.Crop => "作物执照",
        LicenseKind.Building => "建筑执照",
        LicenseKind.Recipe => "配方执照",
        _ => kind.ToString(),
    };

    public static string TargetsText(IReadOnlyList<string>? names)
    {
        if (names is null || names.Count == 0)
        {
            return NoneText;
        }

        var parts = new List<string>(names.Count);
        for (int i = 0; i < names.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(names[i]))
            {
                continue;
            }

            parts.Add(names[i].Trim());
        }

        return parts.Count == 0 ? NoneText : string.Join(ListSeparator, parts);
    }

    public static string Percent(int bp) =>
        (bp / 100.0).ToString("+0.#;-0.#;0", CultureInfo.InvariantCulture) + "%";

    public static string ResearchEffectText(
        ResearchEffect effect,
        int value,
        string targetName)
    {
        return effect switch
        {
            ResearchEffect.SellBp => "全局售价 " + Percent(value),
            ResearchEffect.CropSellBp => (string.IsNullOrWhiteSpace(targetName)
                    ? "作物"
                    : targetName.Trim())
                + "售价 " + Percent(value),
            ResearchEffect.UnlockCrop => "解锁作物 "
                + (string.IsNullOrWhiteSpace(targetName) ? NoneText : targetName.Trim()),
            _ => effect.ToString(),
        };
    }

    public static DetailRow[] LicenseRows(
        LicenseDef definition,
        IReadOnlyList<string> targetNames,
        bool unlocked)
    {
        return new[]
        {
            new DetailRow("类别", LicenseKindText(definition.Kind)),
            new DetailRow("说明", TextOrNone(definition.Description)),
            new DetailRow("覆盖内容", TargetsText(targetNames)),
            new DetailRow("购买价", GoldText(definition.Cost)),
            new DetailRow("开局解锁", BoolText(definition.UnlockedByDefault)),
            new DetailRow("当前状态", unlocked ? UnlockedText : LockedText),
        };
    }

    public static DetailRow[] ResearchRows(
        ResearchDef definition,
        bool done,
        bool prereqMet,
        string prereqName,
        string targetName)
    {
        bool hasPrereq = !string.IsNullOrWhiteSpace(definition.Requires);
        return new[]
        {
            new DetailRow("说明", TextOrNone(definition.Description)),
            new DetailRow(
                "研究效果",
                ResearchEffectText(definition.Effect, definition.Value, targetName)),
            new DetailRow("研究费", GoldText(definition.Cost)),
            new DetailRow(
                "前置研究",
                hasPrereq
                    ? (string.IsNullOrWhiteSpace(prereqName) ? NoneText : prereqName.Trim())
                    : NoPrereqText),
            new DetailRow(
                "前置状态",
                hasPrereq ? (prereqMet ? PrereqMetText : PrereqUnmetText) : NoPrereqText),
            new DetailRow("当前状态", done ? DoneText : TodoText),
        };
    }
}
