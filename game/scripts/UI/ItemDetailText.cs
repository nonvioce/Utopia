using System;
using System.Globalization;
using Funfun.Sim.Content;

namespace Funfun.Game.UI;

/// <summary>
/// 道具详情浮层的纯文案源：只格式化契约定义的只读字段，
/// 不推导「够不够用 / 值不值 / 回本」，也不在表现层判金币是否足够。
/// </summary>
internal static class ItemDetailText
{
    public readonly record struct DetailRow(string Label, string Value);

    public const string KindText = "道具";
    public const string NoneText = "无";
    public const string UnlimitedText = "不限";
    public const string ZeroText = "0";

    public static string GoldText(long price) =>
        price <= 0
            ? NoneText
            : price.ToString(CultureInfo.InvariantCulture) + " 金";

    public static string UnitsText(int units) =>
        units <= 0
            ? ZeroText
            : units.ToString(CultureInfo.InvariantCulture);

    public static string CapText(int haveMax) =>
        haveMax <= 0 ? UnlimitedText : UnitsText(haveMax);

    public static string TextOrNone(string? text) =>
        string.IsNullOrWhiteSpace(text) ? NoneText : text.Trim();

    public static string EffectText(ItemKind kind, int value) =>
        kind switch
        {
            ItemKind.Water => "浇水",
            ItemKind.Work => "工量+" + value.ToString(CultureInfo.InvariantCulture),
            ItemKind.Price => "加价+" + value.ToString(CultureInfo.InvariantCulture) + "/单位",
            ItemKind.Quantity => "增产+" + value.ToString(CultureInfo.InvariantCulture),
            _ => kind.ToString(),
        };

    public static DetailRow[] Rows(ItemDef definition, int units) =>
        new[]
        {
            new DetailRow("效果", EffectText(definition.Kind, definition.Value)),
            new DetailRow("说明", TextOrNone(definition.Description)),
            new DetailRow("购买价", GoldText(definition.Price)),
            new DetailRow("当前持有", UnitsText(units)),
            new DetailRow("持有上限", CapText(definition.HaveMax)),
            new DetailRow("开局持有", UnitsText(definition.Have)),
        };
}
