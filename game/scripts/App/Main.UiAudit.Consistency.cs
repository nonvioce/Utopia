using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.App;

/// <summary>
/// --uiaudit 的一致性扩展：图标尺寸、描边色、色板外颜色、间距阶梯、
/// 字号阶梯、圆角 token、阴影方向与 88 触控目标。上下文按节点路径去重，
/// 输出分类违规数与典型样例，供 design/风格审计报告留档。
/// </summary>
public partial class Main
{
    private static readonly int[] AllowedSpacing = { 0, 8, 16, 24 };
    private static readonly int[] AllowedIconSizes = { 32, 48, 64 };
    private static readonly int[] AllowedFontSizes = { 20, 24, 28, 32, 48 };
    private static readonly int[] AllowedRadii = { 0, 6, 8, 16 };

    private static readonly Color[] PaletteColors =
    {
        UiStyles.Ink,
        UiStyles.InkDeep,
        UiStyles.Panel,
        UiStyles.PanelLight,
        UiStyles.Wood,
        UiStyles.WoodDark,
        UiStyles.TextLight,
        UiStyles.Gold,
        UiStyles.Success,
        UiStyles.Warning,
        UiStyles.Danger,
        UiStyles.Info,
        UiStyles.Rare,
        UiStyles.Muted,
        UiStyles.MutedCool,
    };

    private readonly Dictionary<string, SortedSet<string>> _uiAuditFindings = new(StringComparer.Ordinal);
    private readonly HashSet<ulong> _uiAuditThemeStyleboxes = new();
    private readonly HashSet<string> _uiAuditIconSizes = new(StringComparer.Ordinal);
    private readonly HashSet<string> _uiAuditFontSizes = new(StringComparer.Ordinal);
    private readonly HashSet<string> _uiAuditSpacingValues = new(StringComparer.Ordinal);
    private readonly HashSet<string> _uiAuditRadiusValues = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SortedSet<int>> _uiAuditIconGroupSizes = new(StringComparer.Ordinal);
    private int _uiAuditIcons;
    private int _uiAuditTexts;
    private int _uiAuditSpacings;
    private int _uiAuditStyleboxesChecked;

    private void RecordFinding(string category, string where, string detail)
    {
        if (!_uiAuditFindings.TryGetValue(category, out SortedSet<string>? set))
        {
            set = new SortedSet<string>(StringComparer.Ordinal);
            _uiAuditFindings[category] = set;
        }

        string line = where + " :: " + detail;
        if (set.Add(line))
        {
            _uiAuditFailures.Add("[" + category + "] " + line);
        }
    }

    private void AuditConsistencyNode(Node node, AuditCounters counters)
    {
        string where = _hud.GetPathTo(node);
        if (node is CanvasItem canvas)
        {
            AuditModulate(where + ".modulate", canvas.Modulate);
            AuditModulate(where + ".self_modulate", canvas.SelfModulate);
        }

        if (node is ColorRect rect)
        {
            AuditSemanticColor("color_rect", where + ".color", rect.Color, allowZeroAlpha: true);
        }

        if (node is TextureRect textureRect)
        {
            AuditTextureRectIcon(textureRect, where);
        }
        else if (node is WeatherIcon weatherIcon)
        {
            AuditIconPixels(where, weatherIcon.CustomMinimumSize);
        }

        if (node is Button button && button.Icon is not null)
        {
            int maxWidth = button.GetThemeConstant("icon_max_width");
            RecordIconGroup(where, maxWidth);
            if (maxWidth != 48)
            {
                RecordFinding("icon", where, "button icon_max_width=" + maxWidth + " want=48");
            }
        }

        if (node is BoxContainer box)
        {
            AuditSpacing(where + ".separation", box.GetThemeConstant("separation"));
        }
        else if (node is FlowContainer flow)
        {
            AuditSpacing(where + ".h_separation", flow.GetThemeConstant("h_separation"));
            AuditSpacing(where + ".v_separation", flow.GetThemeConstant("v_separation"));
        }
        else if (node is GridContainer grid)
        {
            AuditSpacing(where + ".h_separation", grid.GetThemeConstant("h_separation"));
            AuditSpacing(where + ".v_separation", grid.GetThemeConstant("v_separation"));
        }
        else if (node is MarginContainer margin && node is not SafeArea)
        {
            AuditSpacing(where + ".margin_left", margin.GetThemeConstant("margin_left"));
            AuditSpacing(where + ".margin_top", margin.GetThemeConstant("margin_top"));
            AuditSpacing(where + ".margin_right", margin.GetThemeConstant("margin_right"));
            AuditSpacing(where + ".margin_bottom", margin.GetThemeConstant("margin_bottom"));
        }

        if (node is Label or BaseButton or LineEdit or ProgressBar)
        {
            AuditFontSize((Control)node, where);
        }

        if (node is InnerStroke stroke && stroke.LineColor != UiStyles.StrokeColor)
        {
            RecordFinding("stroke", where, "inner_stroke=" + ColorHex(stroke.LineColor) + " want=" + ColorHex(UiStyles.StrokeColor));
        }

        if (node is HardShadow shadow)
        {
            AuditHardShadow(shadow, where);
        }
    }

    private void RecordIconGroup(string where, int size)
    {
        string group = IconGroupOf(where);
        if (group.Length == 0)
        {
            return;
        }

        if (!_uiAuditIconGroupSizes.TryGetValue(group, out SortedSet<int>? sizes))
        {
            sizes = new SortedSet<int>();
            _uiAuditIconGroupSizes[group] = sizes;
        }

        sizes.Add(size);
    }

    private static string IconGroupOf(string path)
    {
        if (path.Contains("/TopBar/", StringComparison.Ordinal))
        {
            return "topbar";
        }

        if (path.Contains("/TabsRow/", StringComparison.Ordinal))
        {
            return "bottom.tabs";
        }

        if (path.Contains("/SeedGrid/", StringComparison.Ordinal))
        {
            return "seed.grid";
        }

        if (path.Contains("/WarehouseGrid/", StringComparison.Ordinal))
        {
            return "warehouse.grid";
        }

        if (path.Contains("/BibleRows/", StringComparison.Ordinal))
        {
            return "bible.rows";
        }

        if (path.Contains("/WorkerPanel/", StringComparison.Ordinal))
        {
            return "worker.rows";
        }

        return string.Empty;
    }

    private void AuditIconGroups()
    {
        foreach (KeyValuePair<string, SortedSet<int>> pair in _uiAuditIconGroupSizes)
        {
            if (pair.Value.Count > 1)
            {
                RecordFinding(
                    "icon",
                    "group:" + pair.Key,
                    "mixed_sizes=" + string.Join("/", pair.Value) + " want=single size per layer");
            }
        }
    }

    private string IconGroupSummary()
    {
        var keys = new List<string>(_uiAuditIconGroupSizes.Keys);
        keys.Sort(StringComparer.Ordinal);
        var parts = new List<string>();
        foreach (string key in keys)
        {
            parts.Add(key + "=" + string.Join("/", _uiAuditIconGroupSizes[key]));
        }

        return string.Join(",", parts);
    }

    private void AuditTextureRectIcon(TextureRect icon, string where)
    {
        if (icon.Texture is null && icon.CustomMinimumSize.X <= 0f)
        {
            return;
        }

        Vector2 size = icon.CustomMinimumSize;
        if (size.X <= 0f || size.Y <= 0f)
        {
            size = icon.Size;
        }

        AuditIconPixels(where, size);
    }

    private void AuditIconPixels(string where, Vector2 rawSize)
    {
        if (rawSize.X <= 0f || rawSize.Y <= 0f)
        {
            return;
        }

        _uiAuditIcons++;
        int width = Mathf.RoundToInt(rawSize.X);
        int height = Mathf.RoundToInt(rawSize.Y);
        _uiAuditIconSizes.Add(width + "x" + height);
        RecordIconGroup(where, width);
        if (width != height || Array.IndexOf(AllowedIconSizes, width) < 0)
        {
            RecordFinding("icon", where, "size=" + width + "x" + height + " want=32/48/64");
        }
    }

    private void AuditFontSize(Control control, string where)
    {
        _uiAuditTexts++;
        int size = control.GetThemeFontSize("font_size");
        _uiAuditFontSizes.Add(size.ToString(CultureInfo.InvariantCulture));
        if (Array.IndexOf(AllowedFontSizes, size) < 0)
        {
            RecordFinding("font_size", where, "font_size=" + size + " want=20/24/28/32/48");
        }
    }

    private void AuditSpacing(string where, int value)
    {
        _uiAuditSpacings++;
        _uiAuditSpacingValues.Add(value.ToString(CultureInfo.InvariantCulture));
        if (Array.IndexOf(AllowedSpacing, value) < 0)
        {
            RecordFinding("spacing", where, "value=" + value + " want=0/8/16/24");
        }
    }

    private void AuditModulate(string where, Color color)
    {
        if (color.A <= 0.001f)
        {
            return;
        }

        if (IsNeutral(color))
        {
            return;
        }

        AuditSemanticColor("modulate", where, color, allowZeroAlpha: false);
    }

    private void AuditSemanticColor(string kind, string where, Color color, bool allowZeroAlpha)
    {
        if (allowZeroAlpha && color.A <= 0.001f)
        {
            return;
        }

        if (IsPalette(color) || IsNeutral(color))
        {
            return;
        }

        RecordFinding("palette", where, kind + "=" + ColorHex(color));
    }

    private static bool IsPalette(Color color)
    {
        foreach (Color allowed in PaletteColors)
        {
            if (Mathf.Abs(color.R - allowed.R) <= 0.012f
                && Mathf.Abs(color.G - allowed.G) <= 0.012f
                && Mathf.Abs(color.B - allowed.B) <= 0.012f)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>无彩色（白/灰亮度系数）只用于 modulate 或禁用降亮，不算引入新色相。</summary>
    private static bool IsNeutral(Color color)
    {
        if (color.R < 0.7f || color.R > 1.15f)
        {
            return false;
        }

        float max = Mathf.Max(color.R, Mathf.Max(color.G, color.B));
        float min = Mathf.Min(color.R, Mathf.Min(color.G, color.B));
        return max - min <= 0.035f;
    }

    private void AuditStyleBoxConsistency(string where, StyleBox box)
    {
        _uiAuditStyleboxesChecked++;
        switch (box)
        {
            case StyleBoxFlat flat:
                AuditFlatStyleBox(where, flat);
                break;

            case StyleBoxTexture texture:
                // modulate_color 只做半透明/亮度系数；带色相的 tint 必须落回色板。
                Color tint = texture.ModulateColor;
                if (tint.A > 0.001f && !IsNeutral(tint))
                {
                    AuditSemanticColor("stylebox_modulate", where, tint, allowZeroAlpha: false);
                }

                break;

            case StyleBoxLine line:
                AuditSemanticColor("stylebox_line", where + ".color", line.Color, allowZeroAlpha: false);
                break;
        }
    }

    private void AuditFlatStyleBox(string where, StyleBoxFlat flat)
    {
        AuditSemanticColor("stylebox_bg", where + ".bg_color", flat.BgColor, allowZeroAlpha: true);

        bool hasBorder = flat.BorderWidthLeft > 0 || flat.BorderWidthTop > 0
            || flat.BorderWidthRight > 0 || flat.BorderWidthBottom > 0;
        if (hasBorder)
        {
            AuditSemanticColor("stylebox_border", where + ".border_color", flat.BorderColor, allowZeroAlpha: false);
            if (!IsStrokeToken(flat.BorderColor))
            {
                RecordFinding("stroke", where, "border_color=" + ColorHex(flat.BorderColor) + " want=wood_dark/ink/gold");
            }
        }

        if (flat.ShadowSize > 0)
        {
            AuditSemanticColor("stylebox_shadow", where + ".shadow_color", flat.ShadowColor, allowZeroAlpha: false);
        }

        Vector2 offset = flat.ShadowOffset;
        if (Mathf.Abs(offset.X) > 0.001f || Mathf.Abs(offset.Y) > 0.001f)
        {
            if (offset.X < 0f || offset.Y < 0f || Mathf.Abs(offset.X - offset.Y) > 0.001f)
            {
                RecordFinding("shadow", where, "shadow_offset=" + offset + " want=0 or +x/+y equal");
            }
        }

        int tl = flat.CornerRadiusTopLeft;
        int tr = flat.CornerRadiusTopRight;
        int br = flat.CornerRadiusBottomRight;
        int bl = flat.CornerRadiusBottomLeft;
        _uiAuditRadiusValues.Add(tl + "/" + tr + "/" + br + "/" + bl);
        if (tl != tr || tr != br || br != bl || Array.IndexOf(AllowedRadii, tl) < 0)
        {
            RecordFinding("corner", where, "radius=" + tl + "/" + tr + "/" + br + "/" + bl + " want=0/6/8/16 equal");
        }
    }

    private static bool IsStrokeToken(Color color)
    {
        return Near(color, UiStyles.WoodDark) || Near(color, UiStyles.Ink) || Near(color, UiStyles.Gold);
    }

    private static bool Near(Color a, Color b)
    {
        return Mathf.Abs(a.R - b.R) <= 0.012f
            && Mathf.Abs(a.G - b.G) <= 0.012f
            && Mathf.Abs(a.B - b.B) <= 0.012f;
    }

    private void AuditHardShadow(HardShadow shadow, string where)
    {
        // 硬阴影恒为右下 2px：装饰节点必须比目标向右下多 2px，且不能反向。
        if (shadow.Target is not Control target || !target.IsVisibleInTree())
        {
            return;
        }

        Rect2 targetRect = target.GetGlobalRect();
        Rect2 shadowRect = shadow.GetGlobalRect();
        bool rightDown = Mathf.Abs(shadowRect.Position.X - targetRect.Position.X) <= 0.5f
            && Mathf.Abs(shadowRect.Position.Y - targetRect.Position.Y) <= 0.5f
            && Mathf.Abs(shadowRect.Size.X - (targetRect.Size.X + UiStyles.HardShadowOffset)) <= 0.5f
            && Mathf.Abs(shadowRect.Size.Y - (targetRect.Size.Y + UiStyles.HardShadowOffset)) <= 0.5f;
        if (!rightDown)
        {
            RecordFinding("shadow", where, "hard_shadow_rect=" + shadowRect + " target=" + targetRect + " want=+2,+2");
        }
    }

    private void AuditThemeConsistency(Theme theme, StringBuilder report)
    {
        AuditIconGroups();
        string[] types;
        try
        {
            types = theme.GetTypeList();
        }
        catch (Exception ex)
        {
            ReportFinding("palette", "theme", "GetTypeList failed: " + ex.Message);
            types = Array.Empty<string>();
        }

        foreach (string type in types)
        {
            string[] colors = theme.GetColorList(type);
            for (int i = 0; i < colors.Length; i++)
            {
                Color color = theme.GetColor(colors[i], type);
                AuditSemanticColor("theme_color", "theme:" + type + ":" + colors[i], color, allowZeroAlpha: true);
            }

            string[] fontSizes = theme.GetFontSizeList(type);
            for (int i = 0; i < fontSizes.Length; i++)
            {
                int size = theme.GetFontSize(fontSizes[i], type);
                if (Array.IndexOf(AllowedFontSizes, size) < 0)
                {
                    RecordFinding("font_size", "theme:" + type + ":" + fontSizes[i], "font_size=" + size + " want=20/24/28/32/48");
                }
            }

            string[] styles = theme.GetStyleboxList(type);
            for (int i = 0; i < styles.Length; i++)
            {
                StyleBox? box = theme.GetStylebox(styles[i], type);
                if (box is null || !_uiAuditThemeStyleboxes.Add(box.GetInstanceId()))
                {
                    continue;
                }

                AuditStyleBoxConsistency("theme:" + type + ":" + styles[i], box);
            }
        }

        report.AppendLine(
            "theme_consistency: types=" + types.Length
            + " styleboxes=" + _uiAuditThemeStyleboxes.Count
            + " checked=" + _uiAuditStyleboxesChecked);
    }

    private void ReportFinding(string category, string where, string detail)
    {
        RecordFinding(category, where, detail);
    }

    /// <summary>
    /// 真实开合动效路径：隐藏浮层打开时有不会把面板 Offset 吞掉，
    /// 天气浮层必须保持 760×860 且完整落在 1080×1920 内（截图门禁同口径）。
    /// </summary>
    private async Task<bool> AuditOverlayMotionAsync(StringBuilder report)
    {
        bool previous = UiMotion.ReducedMotion;
        UiMotion.ReducedMotion = false;
        _hud.OpenWeatherDetail();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control panel = _hud.GetNode<Control>("WeatherOverlay/WeatherPanel");
        Rect2 rect = panel.GetGlobalRect();
        Vector2 viewport = GetViewport().GetVisibleRect().Size;
        bool sizeOk = Mathf.Abs(rect.Size.X - 760f) <= 1f && Mathf.Abs(rect.Size.Y - 860f) <= 1f;
        bool fits = rect.Position.X >= -0.5f && rect.Position.Y >= -0.5f
            && rect.End.X <= viewport.X + 0.5f && rect.End.Y <= viewport.Y + 0.5f;
        bool ok = sizeOk && fits;
        if (!ok)
        {
            RecordFinding(
                "layout",
                "WeatherOverlay/WeatherPanel",
                "rect=" + rect.Position.X.ToString("0.#", CultureInfo.InvariantCulture) + ","
                + rect.Position.Y.ToString("0.#", CultureInfo.InvariantCulture) + " "
                + rect.Size.X.ToString("0.#", CultureInfo.InvariantCulture) + "x"
                + rect.Size.Y.ToString("0.#", CultureInfo.InvariantCulture) + " want=760x860 in viewport");
        }

        report.AppendLine(
            "overlay_motion: weather_rect=" + rect.Position.X.ToString("0.#", CultureInfo.InvariantCulture)
            + "," + rect.Position.Y.ToString("0.#", CultureInfo.InvariantCulture)
            + " " + rect.Size.X.ToString("0.#", CultureInfo.InvariantCulture)
            + "x" + rect.Size.Y.ToString("0.#", CultureInfo.InvariantCulture)
            + " size_ok=" + sizeOk + " fits=" + fits + " ok=" + ok);
        _hud.CloseWeatherDetail();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        UiMotion.ReducedMotion = previous;
        return ok;
    }

    private void AppendConsistencySummary(StringBuilder report)
    {
        report.AppendLine(
            "consistency: icons=" + _uiAuditIcons
            + " icon_sizes=[" + string.Join(",", SortSizes(_uiAuditIconSizes)) + "]"
            + " texts=" + _uiAuditTexts
            + " font_sizes=[" + string.Join(",", SortInts(_uiAuditFontSizes)) + "]"
            + " spacings=" + _uiAuditSpacings
            + " spacing_values=[" + string.Join(",", SortInts(_uiAuditSpacingValues)) + "]"
            + " styleboxes=" + _uiAuditStyleboxesChecked
            + " radii=[" + string.Join(",", SortRadii(_uiAuditRadiusValues)) + "]"
            + " icon_groups=[" + IconGroupSummary() + "]");

        string[] categories =
        {
            "palette", "stroke", "icon", "spacing", "font_size", "corner", "shadow", "layout", "touch",
        };
        var parts = new List<string>();
        int total = 0;
        foreach (string category in categories)
        {
            int count = _uiAuditFindings.TryGetValue(category, out SortedSet<string>? set) ? set.Count : 0;
            total += count;
            parts.Add(category + "=" + count);
        }

        report.AppendLine("violations: " + string.Join(" ", parts) + " total=" + total);
        foreach (string category in categories)
        {
            if (!_uiAuditFindings.TryGetValue(category, out SortedSet<string>? set) || set.Count == 0)
            {
                continue;
            }

            int shown = 0;
            foreach (string line in set)
            {
                if (shown >= 8)
                {
                    break;
                }

                report.AppendLine("  " + category + ": " + line);
                shown++;
            }
        }
    }

    private static List<string> SortSizes(IEnumerable<string> values)
    {
        var list = new List<string>(values);
        list.Sort(StringComparer.Ordinal);
        return list;
    }

    private static List<string> SortInts(IEnumerable<string> values)
    {
        var list = new List<int>();
        foreach (string value in values)
        {
            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
            {
                list.Add(parsed);
            }
        }

        list.Sort();
        var text = new List<string>();
        foreach (int value in list)
        {
            text.Add(value.ToString(CultureInfo.InvariantCulture));
        }

        return text;
    }

    private static List<string> SortRadii(IEnumerable<string> values)
    {
        var list = new List<string>(values);
        list.Sort(StringComparer.Ordinal);
        return list;
    }

    private static string ColorHex(Color color)
    {
        return "#" + Mathf.RoundToInt(color.R * 255f).ToString("X2", CultureInfo.InvariantCulture)
            + Mathf.RoundToInt(color.G * 255f).ToString("X2", CultureInfo.InvariantCulture)
            + Mathf.RoundToInt(color.B * 255f).ToString("X2", CultureInfo.InvariantCulture)
            + "/" + color.A.ToString("0.##", CultureInfo.InvariantCulture);
    }
}
