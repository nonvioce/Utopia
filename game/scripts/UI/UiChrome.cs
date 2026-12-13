using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// HUD 卡片外观收口：给木框面板叠 1px 内描边，给面板/按钮/卡片叠
/// 右下 2px 纯色硬阴影。排除 Chip（信息芯片）与角标（红点），
/// 它们有自己的九宫格/纯色底。
/// </summary>
internal static class UiChrome
{
    private const string StrokeMeta = "funfun_inner_stroke";
    private const string ShadowMeta = "funfun_hard_shadow";

    /// <summary>
    /// 递归装饰当前 HUD，并挂 NodeAdded 钩子：面板列表行、商店行等运行时
    /// 新建的按钮也会自动拿到硬阴影，不需要各面板自己记得调用。
    /// </summary>
    public static void Attach(Node root)
    {
        if (!GodotObject.IsInstanceValid(root) || root.GetTree() is null)
        {
            return;
        }

        DecorateTree(root);
        root.GetTree().NodeAdded += node =>
        {
            if (!GodotObject.IsInstanceValid(root) || !root.IsAncestorOf(node))
            {
                return;
            }

            // 动态节点等一帧再装饰：让 _Ready 里的 ThemeTypeVariation（如 ChipButton）
            // 先落定，避免把芯片误判成需要硬阴影的按钮。
            if (node is PanelContainer or BaseButton)
            {
                Callable.From(() =>
                {
                    if (GodotObject.IsInstanceValid(node))
                    {
                        Decorate(node);
                    }
                }).CallDeferred();
            }
        };
    }

    private static void DecorateTree(Node root)
    {
        Decorate(root);
        foreach (Node child in root.GetChildren())
        {
            DecorateTree(child);
        }
    }

    private static void Decorate(Node node)
    {
        if (node is PanelContainer panel)
        {
            if (WantsShadow(panel) && !panel.HasMeta(ShadowMeta))
            {
                // 阴影外扩 2px；关掉自身裁剪，外沿才不会被面板矩形切掉。
                panel.ClipContents = false;
                AddDecoration(panel, new HardShadow { Name = "HardShadow" }, ShadowMeta);
            }

            if (WantsStroke(panel) && !panel.HasMeta(StrokeMeta))
            {
                AddDecoration(panel, new InnerStroke { Name = "InnerStroke" }, StrokeMeta);
            }

            return;
        }

        if (node is BaseButton button
            && WantsShadow(button)
            && !button.HasMeta(ShadowMeta))
        {
            AddDecoration(button, new HardShadow { Name = "HardShadow" }, ShadowMeta);
        }
    }

    private static bool WantsShadow(PanelContainer panel)
    {
        if (panel is StatChip || panel.ThemeTypeVariation == "Chip")
        {
            return false;
        }

        string name = panel.Name.ToString();
        return !name.Contains("Badge", System.StringComparison.Ordinal)
            && !name.Contains("Backdrop", System.StringComparison.Ordinal);
    }

    private static bool WantsShadow(BaseButton button)
    {
        if (button.ThemeTypeVariation == "ChipButton")
        {
            return false;
        }

        return button is not Button flatButton || !flatButton.Flat;
    }

    private static bool WantsStroke(PanelContainer panel)
    {
        if (panel is StatChip || panel.ThemeTypeVariation == "Chip")
        {
            return false;
        }

        string name = panel.Name.ToString();
        return !name.Contains("Badge", System.StringComparison.Ordinal)
            && !name.Contains("Backdrop", System.StringComparison.Ordinal);
    }

    private static void AddDecoration(Control target, UiDecoration decoration, string meta)
    {
        target.SetMeta(meta, true);
        decoration.Target = target;
        target.AddChild(decoration);
    }
}
