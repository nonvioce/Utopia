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
}
