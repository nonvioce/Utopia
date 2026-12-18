using System.Globalization;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 顶栏文案格式化（第 57 批）：只拼显示文字，不读世界、不判规则。
/// 徽标计数超过 99 后统一收成「99+」，保证任意非负计数的自然宽不超过「999」态；
/// 天气名单行只保留首字，完整名始终保留在 Tooltip 与 WeatherPanel。
/// </summary>
internal static class TopBarText
{
    public const int CompactCountLimit = 99;
    public const string CompactOverflowText = "99+";

    public static int NonNegative(int count) => Mathf.Max(0, count);

    /// <summary>徽标里的计数：0–99 原样，100 及以上固定「99+」，宽度与 999 态对齐。</summary>
    public static string Count(int count)
    {
        int value = NonNegative(count);
        return value > CompactCountLimit
            ? CompactOverflowText
            : value.ToString(CultureInfo.InvariantCulture);
    }

    public static string HarvestBadge(int count) => "收" + Count(count);

    public static string HarvestTooltip(int count) =>
        "待收获 " + NonNegative(count).ToString(CultureInfo.InvariantCulture) + " 块地";

    public static string WaterBadge(int count) => "浇" + Count(count);

    public static string WaterTooltip(int count) =>
        "待浇水 " + NonNegative(count).ToString(CultureInfo.InvariantCulture) + " 块地";

    public static string FeedBadge(int count) => "喂" + Count(count);

    public static string FeedTooltip(int typeCount, int headCount) =>
        "待喂食 " + NonNegative(typeCount).ToString(CultureInfo.InvariantCulture)
        + " 种 · 共 " + NonNegative(headCount).ToString(CultureInfo.InvariantCulture)
        + " 头饥饿动物";

    /// <summary>顶栏单行天气：1 个文本元素原样，多字名只留首字；完整名在 Tooltip。</summary>
    public static string WeatherInline(string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return "--";
        }

        int[] elements = StringInfo.ParseCombiningCharacters(name);
        return elements.Length <= 1 ? name! : name!.Substring(0, elements[1]);
    }

    public static string WeatherTooltip(string? name) =>
        "天气 " + (string.IsNullOrEmpty(name) ? "--" : name);
}
