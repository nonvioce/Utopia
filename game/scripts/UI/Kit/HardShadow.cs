using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 面板/按钮/卡片的纯色硬阴影：右下 2px、wood_dark 40%、圆角 6px。
/// 不启用抗锯齿，也不使用 StyleBoxFlat 的 shadow_size（那是模糊阴影）。
/// </summary>
public partial class HardShadow : UiDecoration
{
    private static readonly StyleBoxFlat ShadowBox = new()
    {
        BgColor = UiStyles.HardShadowColor,
        AntiAliasing = false,
        CornerRadiusTopLeft = 6,
        CornerRadiusTopRight = 6,
        CornerRadiusBottomRight = 6,
        CornerRadiusBottomLeft = 6,
    };

    protected override Vector2 Padding =>
        new(UiStyles.HardShadowOffset, UiStyles.HardShadowOffset);

    protected override void DrawDecoration()
    {
        DrawStyleBox(ShadowBox, new Rect2(Vector2.Zero, Size));
    }
}
