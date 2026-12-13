using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 卡片内沿 1px 深棕描边：叠在木框面板之上、内容之下，给 UI 与场景之间
/// 加一道收口。只画线，不接收输入、不改布局。
/// </summary>
public partial class InnerStroke : Control
{
    private readonly Color _color = UiStyles.WoodDark;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    public override void _Draw()
    {
        if (Size.X <= 2f || Size.Y <= 2f)
        {
            return;
        }

        DrawRect(new Rect2(1f, 1f, Size.X - 2f, Size.Y - 2f), _color, false, 1f);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized)
        {
            QueueRedraw();
        }
    }
}
