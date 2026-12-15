using System;
using System.Collections.Generic;
using Funfun.Sim.Content;

namespace Funfun.Game.UI;

/// <summary>
/// 观光点详情浮层的纯文案源：只做定义字段与只读状态的展示格式化，
/// 不换算百分比、不推导评分/奖励/掉率结论。面板构建、smoke 断言与字形样本共用这一份文案。
/// </summary>
public static class TourDetailText
{
    public readonly record struct DetailRow(string Label, string Value);

    public const string KindText = "观光";
    public const string CloseButtonText = "关闭";
    public const string EmptyText = "无";

    public static DetailRow[] Rows(
        TourDef definition,
        string characterName,
        string conditionText,
        bool discovered,
        bool onCooldown,
        int currentScore,
        int execNum,
        int bestScore,
        string dropText)
    {
        string character = string.IsNullOrWhiteSpace(characterName)
            ? EmptyText
            : characterName;
        string condition = string.IsNullOrWhiteSpace(conditionText)
            ? "无条件"
            : conditionText;
        string drops = string.IsNullOrWhiteSpace(dropText)
            ? EmptyText
            : dropText;
        string money = definition.MoneyMin == 0 && definition.MoneyMax == 0
            ? EmptyText
            : definition.MoneyMin + "–" + definition.MoneyMax + " 金";
        string research = definition.ResearchMin == 0 && definition.ResearchMax == 0
            ? EmptyText
            : definition.ResearchMin + "–" + definition.ResearchMax;

        string status;
        if (!discovered)
        {
            status = "未发现";
        }
        else
        {
            status = onCooldown ? "冷却中" : "已发现";
            if (execNum > 0)
            {
                status += " · 已执行 " + execNum + " 次 · 最佳 " + bestScore;
            }
        }

        return new[]
        {
            new DetailRow("当前评分", currentScore.ToString()),
            new DetailRow("主持角色", character),
            new DetailRow("到访人数", definition.Num + " 人"),
            new DetailRow("评分基数", definition.ScoreBase.ToString()),
            new DetailRow("吸引力", definition.Appeal.ToString()),
            new DetailRow("人气", definition.Popular.ToString()),
            new DetailRow("执行费", definition.ExecCost + " 金"),
            new DetailRow("冷却月数", definition.CooldownMonths + " 个月"),
            new DetailRow("发现条件", condition),
            new DetailRow("金币奖励", money),
            new DetailRow("研究点奖励", research),
            new DetailRow("道具掉落", drops),
            new DetailRow("当前状态", status),
        };
    }

    /// <summary>掉落表逐项拼接为「名称（最多阈值%）」，只做字段展示，不解释概率。</summary>
    public static string DropText(IReadOnlyList<TourDropDef> drops, Func<string, string> itemName)
    {
        if (drops is null || drops.Count == 0)
        {
            return string.Empty;
        }

        var parts = new List<string>(drops.Count);
        for (int i = 0; i < drops.Count; i++)
        {
            TourDropDef drop = drops[i];
            if (drop is null)
            {
                continue;
            }

            parts.Add(itemName(drop.ItemId) + "（最多 " + drop.ThresholdPercent + "%）");
        }

        return string.Join("、", parts);
    }
}
