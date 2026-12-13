using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 底栏页签：图标 + 短标签，选中态由主题的 TabButton.pressed 样式承担。
/// 不持有任何页面状态；切页仍由 Hud 的 BottomMode 决定。
/// </summary>
public partial class TabButton : Button
{
    public override void _Ready()
    {
        ToggleMode = true;
        ThemeTypeVariation = "TabButton";
        CustomMinimumSize = new Vector2(88f, 88f);
        AddThemeFontSizeOverride("font_size", 24);
        AddThemeConstantOverride("icon_max_width", 48);
        Alignment = HorizontalAlignment.Center;
    }
}
