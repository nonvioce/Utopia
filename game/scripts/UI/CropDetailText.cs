using System;
using System.Collections.Generic;
using System.Globalization;
using Funfun.Sim.Content;

namespace Funfun.Game.UI;

/// <summary>
/// 作物详情浮层的纯文案源：只做 CropDef 只读字段的展示格式化，
/// 不推导收益/回本/排名，不判断当季可种。面板构建、smoke 断言与字形样本共用这一份文案。
/// </summary>
internal static class CropDetailText
{
    public readonly record struct DetailRow(string Label, string Value);

    public const string KindText = "作物";
    public const string CloseButtonText = "关闭";
    public const string NoneText = "无";
    public const string YesText = "是";
    public const string NoText = "否";
    public const string AllSeasonText = "全季";
    public const string UnlockedText = "已解锁";
    public const string LockedText = "未解锁";

    private const string ListSeparator = " · ";

    public static string BoolText(bool value) => value ? YesText : NoText;

    public static string GoldText(long gold) =>
        gold <= 0 ? NoneText : gold.ToString(CultureInfo.InvariantCulture) + " 金";

    public static string DurationText(long ticks, int ticksPerHour)
    {
        if (ticks <= 0)
        {
            return NoneText;
        }

        if (ticksPerHour > 0 && ticks % ticksPerHour == 0)
        {
            return (ticks / ticksPerHour).ToString(CultureInfo.InvariantCulture) + " 小时";
        }

        return ticks.ToString(CultureInfo.InvariantCulture) + " tick";
    }

    public static string CountText(int value) =>
        value <= 0 ? NoneText : value.ToString(CultureInfo.InvariantCulture);

    public static string SeasonsText(
        IReadOnlyList<int> seasons,
        IReadOnlyList<string> seasonNames,
        bool plantable)
    {
        if (!plantable)
        {
            return NoneText;
        }

        if (seasons is null || seasons.Count == 0)
        {
            return AllSeasonText;
        }

        var parts = new List<string>();
        for (int i = 0; i < seasons.Count; i++)
        {
            int index = seasons[i];
            if (seasonNames is null
                || index < 0
                || index >= seasonNames.Count
                || string.IsNullOrWhiteSpace(seasonNames[index]))
            {
                continue;
            }

            parts.Add(seasonNames[index].Trim());
        }

        return parts.Count == 0 ? NoneText : string.Join(ListSeparator, parts);
    }

    public static string WaterRangeText(bool plantable, int min, int max)
    {
        if (!plantable || min > max || max <= 0)
        {
            return NoneText;
        }

        return min.ToString(CultureInfo.InvariantCulture)
            + " ~ "
            + max.ToString(CultureInfo.InvariantCulture);
    }

    public static string BumperCropText(int ratio) =>
        ratio <= 0 ? NoneText : "1/" + ratio.ToString(CultureInfo.InvariantCulture);

    public static string UnlockText(bool unlocked, string unlockHint)
    {
        if (unlocked)
        {
            return UnlockedText;
        }

        return string.IsNullOrWhiteSpace(unlockHint) ? LockedText : unlockHint.Trim();
    }

    public static string TasteText(IReadOnlyList<int> taste)
    {
        if (taste is null || taste.Count == 0)
        {
            return NoneText;
        }

        var parts = new List<string>(taste.Count);
        for (int i = 0; i < taste.Count; i++)
        {
            parts.Add(taste[i].ToString(CultureInfo.InvariantCulture));
        }

        return string.Join(ListSeparator, parts);
    }

    public static DetailRow[] Rows(
        CropDef definition,
        int ticksPerHour,
        bool unlocked,
        string unlockHint,
        IReadOnlyList<string> seasonNames)
    {
        return new[]
        {
            new DetailRow("可播种", BoolText(definition.Plantable)),
            new DetailRow("种子价", GoldText(definition.SeedCost)),
            new DetailRow("基础售价", GoldText(definition.SellPrice)),
            new DetailRow("生长时长", DurationText(definition.GrowTicks, ticksPerHour)),
            new DetailRow("生长阶段", CountText(definition.StageCount)),
            new DetailRow("单次产量", CountText(definition.YieldUnits)),
            new DetailRow("最多收获", CountText(definition.MaxHarvests)),
            new DetailRow(
                "可种季节",
                SeasonsText(definition.Seasons, seasonNames, definition.Plantable)),
            new DetailRow(
                "需水区间",
                WaterRangeText(
                    definition.Plantable,
                    definition.WaterRangeMin,
                    definition.WaterRangeMax)),
            new DetailRow("丰收概率", BumperCropText(definition.BumperCropRatio)),
            new DetailRow("解锁", UnlockText(unlocked, unlockHint)),
            new DetailRow("四维口味", TasteText(definition.Taste)),
        };
    }
}
