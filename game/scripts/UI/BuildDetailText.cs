using System.Collections.Generic;
using Funfun.Sim.Content;

namespace Funfun.Game.UI;

/// <summary>
/// 建筑详情浮层的纯文案源：只做 BuildingDef 只读字段的展示格式化，
/// 不推导收益/回本/性价比，不判断可建性。面板构建、smoke 断言与字形样本共用这一份文案。
/// </summary>
public static class BuildDetailText
{
    public readonly record struct DetailRow(string Label, string Value);

    public const string KindText = "建筑";
    public const string CloseButtonText = "关闭";
    public const string EmptyText = "无";
    public const string ImmediateText = "立即";
    public const string AutoWaterText = "自动浇水";

    private const string ListSeparator = " · ";

    private static readonly string[] SeasonNames = { "春", "夏", "秋", "冬" };

    public static string CommentText(string description) =>
        string.IsNullOrWhiteSpace(description) ? EmptyText : description.Trim();

    public static string GoldText(long gold) => gold + " 金";

    public static string DurationText(int ticks, int ticksPerHour)
    {
        if (ticks <= 0)
        {
            return ImmediateText;
        }

        if (ticksPerHour > 0 && ticks % ticksPerHour == 0)
        {
            return ticks / ticksPerHour + " 小时";
        }

        return ticks + " tick";
    }

    public static string SizeText(int widthCells, int heightCells) =>
        widthCells <= 0 || heightCells <= 0
            ? EmptyText
            : widthCells + " × " + heightCells;

    public static string HousingText(int housing) =>
        housing <= 0 ? EmptyText : housing.ToString();

    public static string EffectText(BuildingEffect effect) =>
        effect == BuildingEffect.AutoWater ? AutoWaterText : EmptyText;

    public static string MoveBonusText(int moveBonus) =>
        moveBonus <= 0 ? EmptyText : "+" + moveBonus + " 格";

    public static string BonusBpText(int bonusBp) =>
        bonusBp <= 0 ? EmptyText : bonusBp + "（万分比）";

    public static string CountText(int value) => value.ToString();

    public static string SeasonBonusText(IReadOnlyList<int> seasonBonusPercent)
    {
        if (seasonBonusPercent is null || seasonBonusPercent.Count == 0)
        {
            return EmptyText;
        }

        var parts = new List<string>(SeasonNames.Length);
        for (int i = 0; i < SeasonNames.Length; i++)
        {
            int value = i < seasonBonusPercent.Count ? seasonBonusPercent[i] : 0;
            parts.Add(SeasonNames[i] + " " + value + "%");
        }

        return string.Join(ListSeparator, parts);
    }

    public static string ChipItemsText(IReadOnlyList<string> names)
    {
        if (names is null || names.Count == 0)
        {
            return EmptyText;
        }

        var parts = new List<string>();
        for (int i = 0; i < names.Count; i++)
        {
            string? name = names[i];
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            parts.Add(name.Trim());
        }

        return parts.Count == 0 ? EmptyText : string.Join(ListSeparator, parts);
    }

    public static DetailRow[] Rows(
        BuildingDef definition,
        int ticksPerHour,
        IReadOnlyList<string> chipItemNames)
    {
        return new[]
        {
            new DetailRow("说明", CommentText(definition.Description)),
            new DetailRow("造价", GoldText(definition.BuildCost)),
            new DetailRow("工期", DurationText(definition.BuildTicks, ticksPerHour)),
            new DetailRow("占地", SizeText(definition.WidthCells, definition.HeightCells)),
            new DetailRow("住房", HousingText(definition.Housing)),
            new DetailRow("月维护", GoldText(definition.Upkeep)),
            new DetailRow("拆除费", GoldText(definition.Removal)),
            new DetailRow("特殊效果", EffectText(definition.Effect)),
            new DetailRow("移动加成", MoveBonusText(definition.MoveBonus)),
            new DetailRow("收获加成", BonusBpText(definition.HarvestBonusBp)),
            new DetailRow("人气", CountText(definition.Popular)),
            new DetailRow("吸引力", CountText(definition.Appeal)),
            new DetailRow("地力", CountText(definition.GroundPower)),
            new DetailRow("四季产量", SeasonBonusText(definition.SeasonBonusPercent)),
            new DetailRow("内置物件", ChipItemsText(chipItemNames)),
        };
    }
}
