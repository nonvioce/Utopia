using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 顶栏图标按钮：88×88 触控目标 + 48×48 像素图标 + 短标签。
/// 只做展示与命中区约束，点击语义仍由外部连到 Button.Pressed。
/// </summary>
public partial class IconButton : Button
{
    public override void _Ready()
    {
        ThemeTypeVariation = "IconButton";
        CustomMinimumSize = new Vector2(96f, 96f);
        AddThemeFontSizeOverride("font_size", 22);
        // 图标按 3x 切片原尺寸显示，不再二次缩放。
        AddThemeConstantOverride("icon_max_width", 48);
        Alignment = HorizontalAlignment.Center;
    }
}
