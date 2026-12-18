using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 卡片内沿 1px 深棕描边：叠在木框面板之上、内容之下，给 UI 与场景之间
/// 加一道收口。四条 1px 实心矩形保证线正好落在一个像素上，不做居中描边。
/// 只画线，不接收输入、不改布局。
/// </summary>
public partial class InnerStroke : UiDecoration
{
    private static readonly Color StrokeColor = UiStyles.StrokeColor;

    /// <summary>审计用：当前描边色必须等于主题锁定 wood_dark。</summary>
    public Color LineColor => StrokeColor;

    protected override void DrawDecoration()
    {
        float width = Size.X;
        float height = Size.Y;
        if (width < 2f || height < 2f)
        {
            return;
        }

        DrawRect(new Rect2(0f, 0f, width, 1f), StrokeColor);
        DrawRect(new Rect2(0f, height - 1f, width, 1f), StrokeColor);
        DrawRect(new Rect2(0f, 1f, 1f, height - 2f), StrokeColor);
        DrawRect(new Rect2(width - 1f, 1f, 1f, height - 2f), StrokeColor);
    }
}
