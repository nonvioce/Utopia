using Funfun.Sim.Content;

namespace Funfun.Game.UI;

/// <summary>
/// 评鉴详情浮层的纯文案源：只做定义字段与只读校验结果的展示格式化，
/// 不换算百分比、不推导名次/胜率/收益。面板构建、smoke 断言与字形样本共用这一份文案。
/// </summary>
public static class ContestDetailText
{
    public readonly record struct DetailRow(string Label, string Value);

    public const string KindText = "评鉴";
    public const string CloseButtonText = "关闭";
    public const string EmptyText = "无";

    public static string StockText(string cropName, int units)
    {
        if (string.IsNullOrWhiteSpace(cropName) || units <= 0)
        {
            return EmptyText;
        }

        return cropName + " × " + units;
    }

    public static string GoldText(long gold) => gold + " 金";

    public static string PlacePrizeText(int secondBp, int thirdBp) =>
        "亚军 " + secondBp + " · 季军 " + thirdBp + "（万分比）";

    public static string QualityBonusText(int bp) => bp + "（万分比）";

    public static string NumberText(int value) => value.ToString();

    public static string ChampionBonusText(int pricePercent, int popularPercent) =>
        "售价 " + pricePercent + "% · 人气 " + popularPercent + "%";

    public static string RivalsText(int count, int baseScore, int spread) =>
        count + " 人 · 底分 " + baseScore + " · 浮动 " + spread;

    public static string TypeText(ContestType type)
    {
        return type switch
        {
            ContestType.TasteSum => "四维口味之和",
            ContestType.TasteSumAlt => "四维口味之和",
            ContestType.Taste0 => "鲜味",
            ContestType.Taste1 => "食感",
            ContestType.Taste2 => "香气",
            ContestType.Taste3 => "外观",
            ContestType.Element0 => "元素·甜",
            ContestType.Element1 => "元素·酸",
            ContestType.Element2 => "元素·苦",
            ContestType.Element3 => "元素·咸",
            ContestType.Element4 => "元素·鲜",
            ContestType.Element5 => "元素·爽",
            ContestType.Element6 => "元素·香",
            ContestType.Element7 => "元素·口感",
            _ => type.ToString(),
        };
    }

    public static string EnterStatusText(bool canEnter, string errorText)
    {
        if (canEnter)
        {
            return "可报名";
        }

        return string.IsNullOrEmpty(errorText)
            ? "不可报名"
            : "不可报名 · " + errorText;
    }

    public static string SubmitStatusText(bool canSubmit, string errorText)
    {
        if (canSubmit)
        {
            return "可提交";
        }

        return string.IsNullOrEmpty(errorText)
            ? "不可提交"
            : "不可提交 · " + errorText;
    }

    public static DetailRow[] Rows(
        ContestDef definition,
        string cropName,
        bool canEnter,
        string enterError,
        bool canSubmit,
        string submitError)
    {
        return new[]
        {
            new DetailRow("参赛", StockText(cropName, definition.RequiredUnits)),
            new DetailRow("报名费", GoldText(definition.EntryFee)),
            new DetailRow("头名奖金", GoldText(definition.PrizeGold)),
            new DetailRow(
                "二三名奖金",
                PlacePrizeText(definition.SecondPrizeBp, definition.ThirdPrizeBp)),
            new DetailRow("每单位得分", NumberText(definition.ScorePerUnit)),
            new DetailRow("品质加成", QualityBonusText(definition.QualityBonusBp)),
            new DetailRow("获奖线", NumberText(definition.MinScore)),
            new DetailRow(
                "夺冠加成",
                ChampionBonusText(
                    definition.PriceBonusPercent,
                    definition.PopularBonusPercent)),
            new DetailRow(
                "对手",
                RivalsText(
                    definition.RivalCount,
                    definition.RivalBaseScore,
                    definition.RivalSpread)),
            new DetailRow("计分方式", TypeText(definition.Type)),
            new DetailRow("报名状态", EnterStatusText(canEnter, enterError)),
            new DetailRow("提交状态", SubmitStatusText(canSubmit, submitError)),
        };
    }
}
