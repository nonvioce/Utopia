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
        // 字号走 IconButton 变体（22），icon_max_width 走主题全局常量 48。
        Alignment = HorizontalAlignment.Center;
        UiStyles.ApplyEllipsis(this);
    }
}
