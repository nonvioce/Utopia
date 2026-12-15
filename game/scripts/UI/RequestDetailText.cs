using System.Collections.Generic;
using Funfun.Sim.Content;

namespace Funfun.Game.UI;

/// <summary>
/// 委托详情浮层的纯文案源：只做定义字段与只读校验结果的展示格式化，
/// 不换算百分比、不推导收益/回本/难度。面板构建、smoke 断言与字形样本共用这一份文案。
/// </summary>
public static class RequestDetailText
{
    public readonly record struct DetailRow(string Label, string Value);

    public const string KindText = "委托";
    public const string CloseButtonText = "关闭";
    public const string EmptyText = "无";
    public const string NoRepeatText = "不复接";
    public const string AtStartText = "开局可接";

    private const string RequirementsSeparator = " · ";

    public static string RequirementText(string cropName, int units)
    {
        if (string.IsNullOrWhiteSpace(cropName) || units <= 0)
        {
            return EmptyText;
        }

        return cropName + " × " + units;
    }

    public static string RequirementsText(IReadOnlyList<string> lines)
    {
        if (lines is null)
        {
            return EmptyText;
        }

        var parts = new List<string>();
        for (int i = 0; i < lines.Count; i++)
        {
            string? line = lines[i];
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            string trimmed = line.Trim();
            if (trimmed == EmptyText)
            {
                continue;
            }

            parts.Add(trimmed);
        }

        return parts.Count == 0 ? EmptyText : string.Join(RequirementsSeparator, parts);
    }

    public static string ProgressText(int percent) => percent + "%";

    public static string MonthsText(int months) => months + " 月";

    public static string RemainingMonthsText(int remainingMonths, bool canAccept, bool completed)
    {
        if (completed)
        {
            return "已交齐";
        }

        if (canAccept)
        {
            return "未接单";
        }

        return remainingMonths > 0 ? remainingMonths + " 月" : "已到期";
    }

    public static string RewardText(long gold) => gold + " 金";

    public static string RepeatText(int repeatMonths) =>
        repeatMonths <= 0 ? NoRepeatText : repeatMonths + " 个月";

    public static string AvailabilityText(bool availableAtStart, int availableMonth) =>
        availableAtStart ? AtStartText : "第 " + availableMonth + " 月开放";

    public static string CommentText(string comment) =>
        string.IsNullOrWhiteSpace(comment) ? EmptyText : comment.Trim();

    public static string StatusText(bool canAccept, bool completed, int remainingMonths)
    {
        if (canAccept)
        {
            return "待接单";
        }

        if (completed)
        {
            return "已完成";
        }

        return remainingMonths > 0 ? "进行中" : "不可接单";
    }

    public static string AcceptStatusText(bool canAccept, string errorText)
    {
        if (canAccept)
        {
            return "可接单";
        }

        return string.IsNullOrEmpty(errorText)
            ? "不可接单"
            : "不可接单 · " + errorText;
    }

    public static string DeliverStatusText(bool canDeliver, string errorText)
    {
        if (canDeliver)
        {
            return "可交付";
        }

        return string.IsNullOrEmpty(errorText)
            ? "不可交付"
            : "不可交付 · " + errorText;
    }

    public static DetailRow[] Rows(
        RequestDef definition,
        IReadOnlyList<string> requirementLines,
        int progressPercent,
        int remainingMonths,
        bool completed,
        bool canAccept,
        string acceptError,
        bool canDeliver,
        string deliverError)
    {
        return new[]
        {
            new DetailRow("状态", StatusText(canAccept, completed, remainingMonths)),
            new DetailRow("需求", RequirementsText(requirementLines)),
            new DetailRow("进度", ProgressText(progressPercent)),
            new DetailRow(
                "剩余期限",
                RemainingMonthsText(remainingMonths, canAccept, completed)),
            new DetailRow("期限", MonthsText(definition.Months)),
            new DetailRow("奖励", RewardText(definition.RewardGold)),
            new DetailRow("复接间隔", RepeatText(definition.RepeatMonths)),
            new DetailRow(
                "上架",
                AvailabilityText(definition.AvailableAtStart, definition.AvailableMonth)),
            new DetailRow("说明", CommentText(definition.Comment)),
            new DetailRow("接单状态", AcceptStatusText(canAccept, acceptError)),
            new DetailRow("交付状态", DeliverStatusText(canDeliver, deliverError)),
        };
    }
}
