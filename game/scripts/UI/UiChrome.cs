using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// HUD 卡片外观收口：给所有木框面板叠 1px 内描边。
/// 排除 Chip（信息芯片）与角标（红点），它们有自己的九宫格/纯色底。
/// </summary>
internal static class UiChrome
{
    private const string StrokeMeta = "funfun_inner_stroke";

    public static void AttachInnerStrokes(Node root)
    {
        if (root is PanelContainer panel && WantsStroke(panel))
        {
            AddInnerStroke(panel);
        }

        foreach (Node child in root.GetChildren())
        {
            AttachInnerStrokes(child);
        }
    }

    private static bool WantsStroke(PanelContainer panel)
    {
        if (panel.HasMeta(StrokeMeta))
        {
            return false;
        }

        if (panel.ThemeTypeVariation == "Chip")
        {
            return false;
        }

        string name = panel.Name.ToString();
        return !name.Contains("Badge", System.StringComparison.Ordinal)
            && !name.Contains("Backdrop", System.StringComparison.Ordinal);
    }

    private static void AddInnerStroke(PanelContainer panel)
    {
        panel.SetMeta(StrokeMeta, true);
        var stroke = new InnerStroke { Name = "InnerStroke" };
        panel.AddChild(stroke);
        stroke.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
    }
}
