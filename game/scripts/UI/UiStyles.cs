using Funfun.Game.Assets;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.UI;

/// <summary>HUD 与子面板共用的小样式工厂；只组装 Godot 样式资源，不碰游戏状态。</summary>
internal static class UiStyles
{
    public static void ApplyButtonStyle(Button button)
    {
        button.AddThemeFontSizeOverride("font_size", 30);
        button.AddThemeColorOverride("font_color", new Color(0.22f, 0.13f, 0.08f));
        // 禁用态也要能读清：底色别压太暗，文字保持接近实色而不是半透明灰。
        button.AddThemeColorOverride("font_disabled_color", new Color(0.24f, 0.17f, 0.11f, 0.92f));
        button.AddThemeStyleboxOverride("normal", MakeButtonBox(new Color(0.93f, 0.78f, 0.55f)));
        button.AddThemeStyleboxOverride("hover", MakeButtonBox(new Color(1f, 0.86f, 0.62f)));
        button.AddThemeStyleboxOverride("pressed", MakeButtonBox(new Color(0.82f, 0.66f, 0.44f)));
        button.AddThemeStyleboxOverride("disabled", MakeButtonBox(new Color(0.78f, 0.70f, 0.61f)));
    }

    /// <summary>
    /// 信息密集列表里的小按钮：同一套配色，但收紧内边距，避免 6 行道具把
    /// 258 高的 PanelBody 撑出滚动区。
    /// </summary>
    public static void ApplyCompactButtonStyle(Button button)
    {
        button.AddThemeFontSizeOverride("font_size", 16);
        button.AddThemeColorOverride("font_color", new Color(0.22f, 0.13f, 0.08f));
        button.AddThemeColorOverride("font_disabled_color", new Color(0.24f, 0.17f, 0.11f, 0.92f));
        button.AddThemeStyleboxOverride("normal", MakeCompactButtonBox(new Color(0.93f, 0.78f, 0.55f)));
        button.AddThemeStyleboxOverride("hover", MakeCompactButtonBox(new Color(1f, 0.86f, 0.62f)));
        button.AddThemeStyleboxOverride("pressed", MakeCompactButtonBox(new Color(0.82f, 0.66f, 0.44f)));
        button.AddThemeStyleboxOverride("disabled", MakeCompactButtonBox(new Color(0.78f, 0.70f, 0.61f)));
    }

    /// <summary>危险操作（拆除/拆路）：深红底 + 浅色字，和普通建造按钮明确分开。</summary>
    public static void ApplyDangerButtonStyle(Button button)
    {
        button.AddThemeFontSizeOverride("font_size", 16);
        button.AddThemeColorOverride("font_color", new Color(1f, 0.93f, 0.86f));
        button.AddThemeColorOverride("font_disabled_color", new Color(0.80f, 0.66f, 0.60f));
        button.AddThemeStyleboxOverride("normal", MakeDangerButtonBox(new Color(0.46f, 0.13f, 0.11f)));
        button.AddThemeStyleboxOverride("hover", MakeDangerButtonBox(new Color(0.60f, 0.17f, 0.13f)));
        button.AddThemeStyleboxOverride("pressed", MakeDangerButtonBox(new Color(0.34f, 0.09f, 0.08f)));
        button.AddThemeStyleboxOverride("disabled", MakeDangerButtonBox(new Color(0.30f, 0.20f, 0.18f)));
    }

    /// <summary>
    /// 稀有度标签取色：复用 HUD 已有的正文金、按钮边框金与飘字黄，不引入新配色。
    /// </summary>
    public static Color RarityColor(SkillRarity rarity)
    {
        return rarity switch
        {
            SkillRarity.Rare => new Color(0.93f, 0.78f, 0.55f),
            SkillRarity.Legendary => new Color(1f, 0.83f, 0.38f),
            _ => new Color(0.97f, 0.91f, 0.79f),
        };
    }

    public static StyleBoxFlat MakeButtonBox(Color color)
    {
        return new StyleBoxFlat
        {
            BgColor = color,
            BorderColor = new Color(0.35f, 0.22f, 0.13f),
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 3,
            CornerRadiusTopLeft = 10,
            CornerRadiusTopRight = 10,
            CornerRadiusBottomLeft = 10,
            CornerRadiusBottomRight = 10,
            ContentMarginLeft = 12,
            ContentMarginTop = 8,
            ContentMarginRight = 12,
            ContentMarginBottom = 8,
        };
    }

    public static StyleBoxFlat MakeCompactButtonBox(Color color)
    {
        return new StyleBoxFlat
        {
            BgColor = color,
            BorderColor = new Color(0.35f, 0.22f, 0.13f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
            ContentMarginLeft = 4,
            ContentMarginTop = 1,
            ContentMarginRight = 4,
            ContentMarginBottom = 1,
        };
    }

    private static StyleBoxFlat MakeDangerButtonBox(Color color)
    {
        return new StyleBoxFlat
        {
            BgColor = color,
            BorderColor = new Color(0.20f, 0.06f, 0.05f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
            ContentMarginLeft = 4,
            ContentMarginTop = 1,
            ContentMarginRight = 4,
            ContentMarginBottom = 1,
        };
    }

    public static StyleBoxTexture MakePanelStyle(
        int left = 24,
        int top = 14,
        int right = 24,
        int bottom = 14)
    {
        return new StyleBoxTexture
        {
            Texture = ResourceCatalog.Instance.Panel,
            TextureMarginLeft = 6,
            TextureMarginTop = 6,
            TextureMarginRight = 6,
            TextureMarginBottom = 6,
            ContentMarginLeft = left,
            ContentMarginTop = top,
            ContentMarginRight = right,
            ContentMarginBottom = bottom,
        };
    }
}
