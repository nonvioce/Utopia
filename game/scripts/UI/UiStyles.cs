using Funfun.Game.Assets;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// HUD 与子面板共用的样式工厂。颜色、字号、九宫格参数全部来自
/// assets/ui/FunfunTheme.tres 与 3x UI 套件；这里只保留语义色和少量
/// 主题变体切换，不再在节点上散装写颜色/边框。
/// </summary>
internal static class UiStyles
{
    // 12 语义色（design/42-视觉规范.md §2）。取样自 Cute_Fantasy_UI 切片。
    public static readonly Color Ink = new(0.247f, 0.157f, 0.196f);
    public static readonly Color InkDeep = new(0.094f, 0.078f, 0.145f);
    public static readonly Color Panel = new(0.894f, 0.651f, 0.447f);
    public static readonly Color PanelLight = new(0.965f, 0.792f, 0.624f);
    public static readonly Color Wood = new(0.722f, 0.435f, 0.314f);
    public static readonly Color WoodDark = new(0.455f, 0.247f, 0.224f);
    public static readonly Color TextLight = new(1f, 0.957f, 0.722f);
    public static readonly Color Gold = new(0.996f, 0.682f, 0.204f);
    public static readonly Color Success = new(0.243f, 0.537f, 0.282f);
    public static readonly Color Warning = new(0.969f, 0.463f, 0.133f);
    public static readonly Color Danger = new(0.894f, 0.231f, 0.267f);
    public static readonly Color Info = new(0f, 0.584f, 0.914f);
    public static readonly Color Rare = new(0.710f, 0.314f, 0.533f);
    // 浅色面板上的次级文字：用深木色而不是浅灰蓝，保证 4.5:1 以上对比。
    public static readonly Color Muted = WoodDark;
    public static readonly Color MutedCool = new(0.545f, 0.608f, 0.706f);

    /// <summary>普通按钮走主题默认（米色次按钮）；这里保持 API 兼容。</summary>
    public static void ApplyButtonStyle(Button button)
    {
        // 密集区（槽位/系统菜单）用 Body 档 28；主行动按钮不调本方法，走主题 32。
        button.AddThemeFontSizeOverride("font_size", 28);
    }

    /// <summary>信息密集列表里的小按钮：切 CompactButton 变体，收紧内边距。</summary>
    public static void ApplyCompactButtonStyle(Button button)
    {
        button.ThemeTypeVariation = "CompactButton";
    }

    /// <summary>危险操作（拆除/拆路/删档）：红底浅字 + 主题危险变体。</summary>
    public static void ApplyDangerButtonStyle(Button button)
    {
        button.ThemeTypeVariation = "DangerButton";
    }

    /// <summary>主行动按钮：金色，强调可推进的操作。</summary>
    public static void ApplyPrimaryButtonStyle(Button button)
    {
        button.ThemeTypeVariation = "PrimaryButton";
    }

    /// <summary>面板标题：丝带底 + 墨色字，统一卡片头。</summary>
    public static void ApplyHeaderLabel(Label label)
    {
        label.ThemeTypeVariation = "RibbonTitle";
        label.AddThemeFontSizeOverride("font_size", 32);
    }

    /// <summary>稀有度标签取色：复用锁定色板，不引入新颜色。</summary>
    public static Color RarityColor(SkillRarity rarity)
    {
        return rarity switch
        {
            SkillRarity.Rare => Info,
            SkillRarity.Legendary => Gold,
            _ => Ink,
        };
    }

    /// <summary>
    /// 稀有度文字压在浅色面板上：保留信息蓝/强调金，但加深色描边，
    /// 避免金色文字在暖米底上糊成一片。
    /// </summary>
    public static void ApplyRarityLabel(Label label, SkillRarity rarity)
    {
        label.AddThemeColorOverride("font_color", RarityColor(rarity));
        label.AddThemeColorOverride("font_outline_color", Ink);
        label.AddThemeConstantOverride("outline_size", 3);
    }

    /// <summary>兼容旧调用：列表选中态用高光米色 + 墨色描边。</summary>
    public static StyleBoxFlat MakeButtonBox(Color color)
    {
        return new StyleBoxFlat
        {
            BgColor = color,
            BorderColor = Ink,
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
            BorderColor = Ink,
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
            ContentMarginLeft = 6,
            ContentMarginTop = 2,
            ContentMarginRight = 6,
            ContentMarginBottom = 2,
        };
    }

    /// <summary>木框九宫格面板；角区 24/24/24/33，中心纯色。</summary>
    public static StyleBoxTexture MakePanelStyle(
        int left = 24,
        int top = 16,
        int right = 24,
        int bottom = 16)
    {
        return new StyleBoxTexture
        {
            Texture = ResourceCatalog.Instance.PanelWood,
            TextureMarginLeft = 24,
            TextureMarginTop = 24,
            TextureMarginRight = 24,
            TextureMarginBottom = 33,
            ContentMarginLeft = left,
            ContentMarginTop = top,
            ContentMarginRight = right,
            ContentMarginBottom = bottom,
        };
    }

    /// <summary>金色卡片：强调/提示/Toast 用，仍走同一套九宫格参数。</summary>
    public static StyleBoxTexture MakeGoldPanelStyle(
        int left = 24,
        int top = 16,
        int right = 24,
        int bottom = 16)
    {
        return new StyleBoxTexture
        {
            Texture = ResourceCatalog.Instance.PanelGold,
            TextureMarginLeft = 24,
            TextureMarginTop = 24,
            TextureMarginRight = 24,
            TextureMarginBottom = 33,
            ContentMarginLeft = left,
            ContentMarginTop = top,
            ContentMarginRight = right,
            ContentMarginBottom = bottom,
        };
    }

    /// <summary>信息芯片：钢蓝框 + 48px 图标 + 数值。</summary>
    public static StyleBoxTexture MakeChipStyle()
    {
        return new StyleBoxTexture
        {
            Texture = ResourceCatalog.Instance.PanelSteel,
            TextureMarginLeft = 24,
            TextureMarginTop = 24,
            TextureMarginRight = 24,
            TextureMarginBottom = 33,
            ContentMarginLeft = 16,
            ContentMarginTop = 8,
            ContentMarginRight = 16,
            ContentMarginBottom = 8,
        };
    }
}
