using System.Collections.Generic;
using Funfun.Sim.Content;

namespace Funfun.Game.UI;

/// <summary>
/// 采集点详情浮层的纯文案源：只做定义字段与只读状态的展示格式化，
/// 不换算百分比、不推导掉率/收益结论。面板构建、smoke 断言与字形样本共用这一份文案。
/// </summary>
public static class GatherDetailText
{
    public readonly record struct DetailRow(string Label, string Value);

    public const string KindText = "采集";
    public const string CloseButtonText = "关闭";
    public const string EmptyText = "无";

    public static string KindTextOf(GatheringKind kind) =>
        kind == GatheringKind.Tree ? "树木" : "山石";

    public static string CropText(string cropId, string cropName)
    {
        if (string.IsNullOrWhiteSpace(cropId))
        {
            return "仅金币";
        }

        return string.IsNullOrWhiteSpace(cropName) ? cropId : cropName;
    }

    public static string SeasonsText(
        IReadOnlyList<int> seasons,
        IReadOnlyList<SeasonDef> calendar)
    {
        if (seasons is null || seasons.Count == 0)
        {
            return "全季开放";
        }

        var parts = new List<string>(seasons.Count);
        for (int i = 0; i < seasons.Count; i++)
        {
            int index = seasons[i];
            string name = calendar is not null
                && index >= 0
                && index < calendar.Count
                && calendar[index] is not null
                ? calendar[index].Name ?? string.Empty
                : string.Empty;
            parts.Add(string.IsNullOrEmpty(name) ? "--" : name);
        }

        return string.Join("、", parts);
    }

    public static string RegrowText(int regrowTicks) =>
        regrowTicks == 0 ? "不再生" : regrowTicks + " tick";

    public static DetailRow[] Rows(
        GatheringNodeDef definition,
        string cropText,
        string seasonsText,
        bool canGather,
        int remaining,
        bool seasonClosed,
        long ticksUntilRegrow,
        string errorText)
    {
        string crop = string.IsNullOrWhiteSpace(cropText)
            ? EmptyText
            : cropText;
        string seasons = string.IsNullOrWhiteSpace(seasonsText)
            ? EmptyText
            : seasonsText;

        string status;
        if (canGather)
        {
            status = "可采 " + remaining + "/" + definition.MaxUnits;
        }
        else if (seasonClosed)
        {
            status = "季节关闭";
        }
        else if (!string.IsNullOrWhiteSpace(errorText))
        {
            status = errorText;
        }
        else if (ticksUntilRegrow >= 0)
        {
            status = "冷却 " + ticksUntilRegrow + " tick";
        }
        else
        {
            status = "已采空";
        }

        return new[]
        {
            new DetailRow("类型", KindTextOf(definition.Kind)),
            new DetailRow("产出物品", crop),
            new DetailRow("每次金币", definition.GatherGold + " 金"),
            new DetailRow("每轮次数", definition.MaxUnits + " 次"),
            new DetailRow("再生间隔", RegrowText(definition.RegrowTicks)),
            new DetailRow("开放季节", seasons),
            new DetailRow(
                "位置",
                "第 " + definition.X + " 列 · 第 " + definition.Y + " 行"),
            new DetailRow("当前状态", status),
        };
    }
}
