using Godot;

namespace Funfun.Game.UI;

/// <summary>把 UI 根容器限制在屏幕安全区内；桌面/headless 下退回设计留白。</summary>
public partial class SafeArea : MarginContainer
{
    private const int Fallback = 28;

    public override void _Ready()
    {
        Apply();
        GetViewport().SizeChanged += Apply;
    }

    private void Apply()
    {
        int left = Fallback;
        int top = Fallback;
        int right = Fallback;
        int bottom = Fallback;

        Rect2I safe = DisplayServer.GetDisplaySafeArea();
        Vector2I window = DisplayServer.WindowGetSize();
        Vector2 design = GetViewportRect().Size;
        if (window.X > 0 && window.Y > 0 && safe.Size.X > 0 && safe.Size.Y > 0)
        {
            float scaleX = design.X / window.X;
            float scaleY = design.Y / window.Y;
            left = Mathf.Max(Fallback, Mathf.RoundToInt(safe.Position.X * scaleX));
            top = Mathf.Max(Fallback, Mathf.RoundToInt(safe.Position.Y * scaleY));
            right = Mathf.Max(Fallback, Mathf.RoundToInt((window.X - safe.End.X) * scaleX));
            bottom = Mathf.Max(Fallback, Mathf.RoundToInt((window.Y - safe.End.Y) * scaleY));
        }

        AddThemeConstantOverride("margin_left", left);
        AddThemeConstantOverride("margin_top", top);
        AddThemeConstantOverride("margin_right", right);
        AddThemeConstantOverride("margin_bottom", bottom);
    }
}
