using System.Collections.Generic;
using Funfun.Sim.Content;

namespace Funfun.Game.UI;

/// <summary>
/// 城镇场所 / 投资详情浮层的纯文案源：只做定义字段的展示格式化，
/// 不换算万分比、不推导任何规则结论。面板构建、smoke 断言与字形样本共用这一份文案。
/// </summary>
public static class TownDetailText
{
    public readonly record struct DetailRow(string Label, string Value);

    public const string PlaceKindText = "场所";
    public const string InvestmentKindText = "投资";
    public const string CloseButtonText = "关闭";
    public const string EmptyDescription = "无";

    public static DetailRow[] PlaceRows(
        PlaceDef definition,
        string conditionText,
        bool opened,
        bool conditionsMet)
    {
        string description = string.IsNullOrWhiteSpace(definition.Description)
            ? EmptyDescription
            : definition.Description;
        string condition = string.IsNullOrWhiteSpace(conditionText)
            ? "无条件"
            : conditionText;
        condition += conditionsMet ? "（已满足）" : "（未满足）";
        return new[]
        {
            new DetailRow("说明", description),
            new DetailRow("开放费", definition.Cost + " 金"),
            new DetailRow("开放条件", condition),
            new DetailRow("当前状态", opened ? "已开放" : "未开放"),
            new DetailRow("效果", EffectText(definition.Effect, definition.EffectValue)),
        };
    }

    public static DetailRow[] InvestmentRows(
        InvestmentDef definition,
        int shares,
        long currentCost,
        long currentDividend)
    {
        string description = string.IsNullOrWhiteSpace(definition.Description)
            ? EmptyDescription
            : definition.Description;
        var rows = new List<DetailRow>
        {
            new DetailRow("说明", description),
            new DetailRow("首次入股", definition.Cost + " 金"),
            new DetailRow(
                "追加涨价",
                definition.CostUpPercent > 0
                    ? "每次 +" + definition.CostUpPercent + "%"
                    : "不可追加"),
            new DetailRow("月分红", definition.MonthlyDividend + " 金"),
            new DetailRow("分红波动", "±" + definition.VolatilityBp + "（万分比）"),
            new DetailRow("售价加成", "+" + definition.SellBonusBp + "（万分比）"),
            new DetailRow("当前份额", shares.ToString()),
        };
        if (shares > 0)
        {
            rows.Add(new DetailRow("当前追加价", currentCost + " 金"));
            rows.Add(new DetailRow("本月分红", currentDividend + " 金"));
        }

        return rows.ToArray();
    }

    /// <summary>场所效果映射：只做固定中文名映射，万分比不换算百分比。</summary>
    public static string PlaceEffectName(PlaceEffect effect)
    {
        return effect switch
        {
            PlaceEffect.Satisfaction => "满意度",
            PlaceEffect.SaleBonusBp => "全局售价",
            PlaceEffect.TourAppeal => "观光吸引力",
            _ => "无",
        };
    }

    private static string EffectText(PlaceEffect effect, int value)
    {
        string unit = effect == PlaceEffect.SaleBonusBp ? "（万分比）" : " 点";
        return PlaceEffectName(effect) + " +" + value + unit;
    }
}
