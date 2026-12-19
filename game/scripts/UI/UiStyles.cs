using Funfun.Game.Assets;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// HUD 与子面板共用的样式入口。颜色、字号、九宫格参数全部来自
/// assets/ui/FunfunTheme.tres 的类型变体；这里只做变体选择，不再在节点上
/// 写 font_color / font_size override。
/// </summary>
internal static class UiStyles
{
    /// <summary>字号阶梯（design/42 §4）：20 密集 / 24 列表 / 28 正文 / 32 标题。</summary>
    public enum LabelTier
    {
        Dense,
        Caption,
        Body,
        Heading,
    }

    /// <summary>语义颜色角色；对应主题里的 Label&lt;Tier&gt;&lt;Role&gt; 变体。</summary>
    public enum LabelRole
    {
        Ink,
        Muted,
        Gold,
        Success,
        Danger,
        Info,
        Light,
    }

    /// <summary>一次切到「字号档 × 颜色角色」变体，杜绝逐节点 font_size/font_color。</summary>
    public static void ApplyLabel(Label label, LabelTier tier, LabelRole role)
    {
        label.ThemeTypeVariation = "Label" + tier + role;
    }

    /// <summary>把语义色映射到变体角色；未知颜色返回 null，由调用方保留一次性 override。</summary>
    public static LabelRole? RoleForColor(Color color)
    {
        if (color == Ink)
        {
            return LabelRole.Ink;
        }

        if (color == Muted)
        {
            return LabelRole.Muted;
        }

        if (color == Gold)
        {
            return LabelRole.Gold;
        }

        if (color == Success)
        {
            return LabelRole.Success;
        }

        if (color == Danger)
        {
            return LabelRole.Danger;
        }

        if (color == Info)
        {
            return LabelRole.Info;
        }

        if (color == TextLight)
        {
            return LabelRole.Light;
        }

        return null;
    }

    /// <summary>状态文字（成功/失败/信息/金币）按颜色切变体；未知颜色才落一次 override。</summary>
    public static void ApplyStateLabel(Label label, Color color, LabelTier tier = LabelTier.Caption)
    {
        LabelRole? role = RoleForColor(color);
        if (role is null)
        {
            ApplyLabel(label, tier, LabelRole.Ink);
            label.AddThemeColorOverride("font_color", color);
            return;
        }

        ApplyLabel(label, tier, role.Value);
    }

    // 12 语义色（design/42-视觉规范.md §2）。世界层与确有语义差异的绘制仍用它。
    public static readonly Color Ink = new(0.247f, 0.157f, 0.196f);
    public static readonly Color InkDeep = new(0.094f, 0.078f, 0.145f);

    /// <summary>
    /// 全屏浮层遮罩色：InkDeep 45%（与 Hud.tscn 各 DetailOverlay Backdrop 同值）；
    /// 引导聚光遮罩复用同一 token，不新增色板外颜色。
    /// </summary>
    public static readonly Color OverlayBackdrop = new(InkDeep, 0.45f);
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
    // 浅色面板上的次级文字：墨水色加深档（#53373A），在 95% 卡片底上仍 >4.8:1；
    // 原 wood_dark #743F39 在面板上只有 3.98:1。
    public static readonly Color Muted = new(0.325f, 0.216f, 0.227f);
    public static readonly Color MutedCool = new(0.545f, 0.608f, 0.706f);

    /// <summary>素材按 3x 抽取，运行时不再对 UI 节点做非整数缩放。</summary>
    public const int DesignScale = 3;

    /// <summary>UI 硬阴影：右下 2 设计像素，纯色、无模糊。</summary>
    public const float HardShadowOffset = 2f;

    /// <summary>硬阴影颜色：wood_dark #743F39 的 40% alpha（色板取样）。</summary>
    public static readonly Color HardShadowColor = new(WoodDark, 0.4f);

    /// <summary>面板内沿 1px 描边颜色：wood_dark #743F39。</summary>
    public static readonly Color StrokeColor = WoodDark;

    /// <summary>面板卡片头标题：丝带 + 墨色 32。</summary>
    public static void ApplyHeaderLabel(Label label) => label.ThemeTypeVariation = "PanelTitle";

    /// <summary>面板内分组标题：金色 24 + 墨色描边。</summary>
    public static void ApplySectionLabel(Label label) => label.ThemeTypeVariation = "SectionTitle";

    /// <summary>正文 28 / 列表主文案 24 / 密集列表 20。</summary>
    public static void ApplyBodyLabel(Label label) => label.ThemeTypeVariation = "BodyLabel";

    public static void ApplyCaptionLabel(Label label) => label.ThemeTypeVariation = "CaptionLabel";

    public static void ApplyDenseLabel(Label label) => label.ThemeTypeVariation = "DenseLabel";

    /// <summary>次级说明：浅色面板上用深木色。</summary>
    public static void ApplyMutedLabel(Label label) => label.ThemeTypeVariation = "MutedLabel";

    public static void ApplyDenseMutedLabel(Label label) => label.ThemeTypeVariation = "DenseMutedLabel";

    /// <summary>金币/数值强调：金色 24 + 墨色描边。</summary>
    public static void ApplyGoldLabel(Label label) => label.ThemeTypeVariation = "GoldLabel";

    /// <summary>空态文案：居中、次级色。</summary>
    public static void ApplyEmptyState(Label label)
    {
        label.ThemeTypeVariation = "EmptyStateLabel";
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
    }

    /// <summary>
    /// 单行文本容器超出宽度时裁切并以省略号结尾，避免长作物名/长委托名
    /// 把列表行或面板撑出屏幕。多行正文（Autowrap）不要调用此方法。
    /// </summary>
    public static void ApplyEllipsis(Label label)
    {
        label.ClipText = true;
        label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
    }

    /// <summary>按钮文字同样单行省略：长文案不改变按钮最小宽度、不撑破所在行。</summary>
    public static void ApplyEllipsis(Button button)
    {
        button.ClipText = true;
        button.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
    }

    /// <summary>普通按钮走主题次按钮；不再单独改字号。</summary>
    public static void ApplyButtonStyle(Button button)
    {
        button.ThemeTypeVariation = "SecondaryButton";
        ApplyEllipsis(button);
    }

    /// <summary>信息密集列表里的小按钮。</summary>
    public static void ApplyCompactButtonStyle(Button button)
    {
        button.ThemeTypeVariation = "CompactButton";
        ApplyEllipsis(button);
    }

    /// <summary>
    /// 顶栏可点的信息 chip：与 StatChip 同钢蓝底，但保留按钮语义。
    /// 徽标文本长度就是它的自然宽度（如「收9」「喂2」），不能设 ClipText，
    /// 否则最小宽度会塌成装饰边距只显示省略号。
    /// </summary>
    public static void ApplyChipButtonStyle(Button button) => button.ThemeTypeVariation = "ChipButton";

    /// <summary>密集列表主操作按钮（24 号字，比主按钮小一档）。</summary>
    public static void ApplyDenseButtonStyle(Button button)
    {
        button.ThemeTypeVariation = "DenseButton";
        ApplyEllipsis(button);
    }

    /// <summary>危险操作（拆除/拆路/删档）。</summary>
    public static void ApplyDangerButtonStyle(Button button)
    {
        button.ThemeTypeVariation = "DangerButton";
        ApplyEllipsis(button);
    }

    /// <summary>主行动按钮：金色。</summary>
    public static void ApplyPrimaryButtonStyle(Button button)
    {
        button.ThemeTypeVariation = "PrimaryButton";
        ApplyEllipsis(button);
    }

    /// <summary>面板右上角关闭：红底浅字，和危险操作同一语义。</summary>
    public static void ApplyCloseButton(Button button)
    {
        button.ThemeTypeVariation = "CloseButton";
        ApplyEllipsis(button);
    }

    /// <summary>
    /// 给场景里已有的静态控件补齐省略号：按钮全部单行省略；
    /// 已经 ClipText 的单行 Label 从硬裁切升级为省略号。
    /// 动态创建的行由构造处的 <see cref="ApplyEllipsis(Label)"/> 单独负责。
    /// </summary>
    public static void ApplyEllipsisToSceneTree(Node root)
    {
        if (root is Button button && root is not OptionButton
            && button.ThemeTypeVariation != "ChipButton")
        {
            ApplyEllipsis(button);
        }
        else if (root is Label label && label.ClipText && label.AutowrapMode == TextServer.AutowrapMode.Off)
        {
            label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        }

        foreach (Node child in root.GetChildren())
        {
            ApplyEllipsisToSceneTree(child);
        }
    }

    /// <summary>统一卡片头：标题 + 金币 + 关闭 + 可选分组标题。</summary>
    public static void ApplyPanelChrome(Label title, Label? gold, Button? close, Label? section = null)
    {
        ApplyHeaderLabel(title);
        if (gold is not null)
        {
            ApplyGoldLabel(gold);
        }

        if (close is not null)
        {
            ApplyCloseButton(close);
        }

        if (section is not null)
        {
            ApplySectionLabel(section);
        }
    }

    public static string GoldText(long gold) => "金币 " + gold;

    /// <summary>稀有度标签取色：只给世界的稀有度描边/图标使用。</summary>
    public static Color RarityColor(SkillRarity rarity)
    {
        return rarity switch
        {
            SkillRarity.Rare => Info,
            SkillRarity.Legendary => Gold,
            _ => Ink,
        };
    }

    /// <summary>稀有度文字压在浅色面板上：切主题变体，不再逐节点写颜色。</summary>
    public static void ApplyRarityLabel(Label label, SkillRarity rarity)
    {
        label.ThemeTypeVariation = rarity switch
        {
            SkillRarity.Rare => "RarityRareLabel",
            SkillRarity.Legendary => "RarityLegendaryLabel",
            _ => "RarityCommonLabel",
        };
    }

    /// <summary>带浅色底框的只读标签色阶；颜色与描边全部来自 FunfunTheme.tres。</summary>
    public enum TagTone
    {
        Common,
        Rare,
        Legendary,
        Gold,
        Warning,
        Muted,
        DenseSuccess,
        DenseGold,
        DenseMuted,
    }

    /// <summary>切换标签主题变体；只表达内容语义（稀有度/分类/状态），不做规则判定。</summary>
    public static void ApplyTag(Label label, TagTone tone)
    {
        label.ThemeTypeVariation = tone switch
        {
            TagTone.Rare => "TagLabelRare",
            TagTone.Legendary => "TagLabelLegendary",
            TagTone.Gold => "TagLabelGold",
            TagTone.Warning => "TagLabelWarning",
            TagTone.Muted => "TagLabelMuted",
            TagTone.DenseSuccess => "TagLabelDenseSuccess",
            TagTone.DenseGold => "TagLabelDenseGold",
            TagTone.DenseMuted => "TagLabelDenseMuted",
            _ => "TagLabelCommon",
        };
    }

    /// <summary>技能列表的稀有度标签：普通墨色 / 稀有信息蓝 / 传说强调金。</summary>
    public static void ApplyRarityTag(Label label, SkillRarity rarity)
    {
        ApplyTag(label, rarity switch
        {
            SkillRarity.Rare => TagTone.Rare,
            SkillRarity.Legendary => TagTone.Legendary,
            _ => TagTone.Common,
        });
    }

    /// <summary>
    /// 底栏长按进度条皮肤：沿用 KitProgress 变体（字号门禁），槽为 InkDeep 55%、
    /// 填充为 Gold，圆角 8、无模糊阴影、整数内容边距 0；只复用既有色板 token。
    /// </summary>
    public static void ApplyHoldProgressStyle(ProgressBar bar)
    {
        bar.ThemeTypeVariation = "KitProgress";
        bar.AddThemeStyleboxOverride("background", MakeHoldProgressBox(new Color(InkDeep, 0.55f)));
        bar.AddThemeStyleboxOverride("fill", MakeHoldProgressBox(Gold));
    }

    private static StyleBoxFlat MakeHoldProgressBox(Color color)
    {
        return new StyleBoxFlat
        {
            BgColor = color,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            AntiAliasing = false,
            ContentMarginLeft = 0,
            ContentMarginTop = 0,
            ContentMarginRight = 0,
            ContentMarginBottom = 0,
            ShadowSize = 0,
            ShadowOffset = Vector2.Zero,
            BorderWidthLeft = 0,
            BorderWidthTop = 0,
            BorderWidthRight = 0,
            BorderWidthBottom = 0,
        };
    }

    /// <summary>
    /// 引导步骤进度点样式：当前步金色、其余低饱和木色；16 直径圆点（圆角 8），
    /// 不引入色板外新颜色。节点由 Hud.ReadyOnboarding 统一套用，切步只换引用不建新节点。
    /// </summary>
    public static StyleBoxFlat MakeOnboardingDotStyle(bool active)
    {
        return new StyleBoxFlat
        {
            AntiAliasing = false,
            BgColor = active ? Gold : Muted,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
        };
    }

    /// <summary>木框九宫格面板；角区 24/24/24/33，中心纯色，底色 95% 不透明。</summary>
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
            ModulateColor = new Color(1f, 1f, 1f, 0.95f),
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
