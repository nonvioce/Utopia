using System.Globalization;

namespace Funfun.Game.UI;

/// <summary>
/// 种子面板格子文案：只拼显示文字，不读世界、不判规则。
/// 是否解锁 / 当季 / 售价与生长 tick 均由调用方从契约读出后传入。
/// </summary>
internal static class SeedCellText
{
    public const string UnlockedText = "未解锁";
    public const string InSeasonText = "当季";
    public const string OutOfSeasonText = "非当季";

    /// <summary>种子格副行：未解锁优先，其次显示种子价与当季状态。</summary>
    public static string Sub(bool unlocked, bool inSeason, long seedCost)
    {
        if (!unlocked)
        {
            return UnlockedText;
        }

        return Gold(seedCost) + " · " + (inSeason ? InSeasonText : OutOfSeasonText);
    }

    /// <summary>种子格 Tooltip：基础信息 + 未解锁时的执照/研究提示。</summary>
    public static string Tooltip(
        string name,
        long seedCost,
        long sellPrice,
        long growTicks,
        string unlockHint)
    {
        string text = name
            + " · 种子 " + Gold(seedCost)
            + " · 售价 " + Gold(sellPrice)
            + " · 生长 " + growTicks.ToString(CultureInfo.InvariantCulture) + " tick";
        if (!string.IsNullOrEmpty(unlockHint))
        {
            text += "\n需要解锁：" + unlockHint;
        }

        return text;
    }

    private static string Gold(long value) =>
        value.ToString(CultureInfo.InvariantCulture) + " 金";
}
