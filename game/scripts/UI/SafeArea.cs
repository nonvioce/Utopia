using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 把 UI 根容器限制在屏幕安全区内。只接受「安全区确实落在窗口内」的结果；
/// 桌面/X11 返回整块屏幕时退回设计留白，避免把内容挤到一边。
/// </summary>
public partial class SafeArea : MarginContainer
{
    private const int FallbackSide = 32;
    private const int FallbackTop = 32;
    private const int FallbackBottom = 56;

    public override void _Ready()
    {
        Apply();
        GetViewport().SizeChanged += Apply;
    }

    private void Apply()
    {
        int left = FallbackSide;
        int top = FallbackTop;
        int right = FallbackSide;
        int bottom = FallbackBottom;

        Rect2I safe = DisplayServer.GetDisplaySafeArea();
        Vector2I window = DisplayServer.WindowGetSize();
        Vector2I origin = DisplayServer.WindowGetPosition();
        Vector2 design = GetViewportRect().Size;

        if (window.X > 0 && window.Y > 0 && safe.Size.X > 0 && safe.Size.Y > 0)
        {
            int insetLeft = safe.Position.X - origin.X;
            int insetTop = safe.Position.Y - origin.Y;
            int insetRight = origin.X + window.X - safe.End.X;
            int insetBottom = origin.Y + window.Y - safe.End.Y;
            bool insideWindow = insetLeft >= 0 && insetTop >= 0 && insetRight >= 0 && insetBottom >= 0
                && insetLeft + insetRight < window.X
                && insetTop + insetBottom < window.Y;
            if (insideWindow)
            {
                float scaleX = design.X / window.X;
                float scaleY = design.Y / window.Y;
                left = Mathf.Max(FallbackSide, Mathf.RoundToInt(insetLeft * scaleX));
                top = Mathf.Max(FallbackTop, Mathf.RoundToInt(insetTop * scaleY));
                right = Mathf.Max(FallbackSide, Mathf.RoundToInt(insetRight * scaleX));
                bottom = Mathf.Max(FallbackBottom, Mathf.RoundToInt(insetBottom * scaleY));
            }
        }

        int maxX = Mathf.Max(0, Mathf.RoundToInt(design.X / 3f));
        int maxY = Mathf.Max(0, Mathf.RoundToInt(design.Y / 3f));
        AddThemeConstantOverride("margin_left", Mathf.Min(left, maxX));
        AddThemeConstantOverride("margin_top", Mathf.Min(top, maxY));
        AddThemeConstantOverride("margin_right", Mathf.Min(right, maxX));
        AddThemeConstantOverride("margin_bottom", Mathf.Min(bottom, maxY));
    }
}
