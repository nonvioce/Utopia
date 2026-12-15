using Funfun.Sim.Content;

namespace Funfun.Game.UI;

/// <summary>
/// 动物详情浮层的纯文案源：只做定义字段与只读校验结果的展示格式化，
/// 不换算百分比、不推导收益/效率结论。面板构建、smoke 断言与字形样本共用这一份文案。
/// </summary>
public static class AnimalDetailText
{
    public readonly record struct DetailRow(string Label, string Value);

    public const string KindText = "动物";
    public const string CloseButtonText = "关闭";
    public const string EmptyText = "无";
    public const string ImmediateText = "立即";

    public static string ProductText(string cropName, int units)
    {
        if (string.IsNullOrWhiteSpace(cropName) || units <= 0)
        {
            return EmptyText;
        }

        return cropName + " × " + units;
    }

    public static string FeedText(string feedName, int units)
    {
        if (string.IsNullOrWhiteSpace(feedName))
        {
            return "不吃饲料";
        }

        return feedName + " × " + units;
    }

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

    public static string OwnedText(int count) => count.ToString();

    public static string StatusText(bool canBuy, string errorText)
    {
        if (canBuy)
        {
            return "可购买";
        }

        return string.IsNullOrEmpty(errorText)
            ? "不可购买"
            : "不可购买 · " + errorText;
    }

    public static DetailRow[] Rows(
        AnimalDef definition,
        string productName,
        string feedName,
        int ownedCount,
        int ticksPerHour,
        bool canBuy,
        string errorText)
    {
        return new[]
        {
            new DetailRow("产物", ProductText(productName, definition.YieldUnits)),
            new DetailRow("买价", definition.BuyCost + " 金"),
            new DetailRow("饲料", FeedText(feedName, definition.FeedUnits)),
            new DetailRow(
                "成长时长",
                DurationText(definition.GrowTicks, ticksPerHour)),
            new DetailRow(
                "产出间隔",
                DurationText(definition.ProduceTicks, ticksPerHour)),
            new DetailRow("已养", OwnedText(ownedCount)),
            new DetailRow("当前状态", StatusText(canBuy, errorText)),
        };
    }
}
