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

        if (path.Contains("/BibleRows/EmptyState", StringComparison.Ordinal))
        {
            return "bible.empty";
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


}
