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
