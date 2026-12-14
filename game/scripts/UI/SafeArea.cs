using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 把 UI 根容器限制在屏幕安全区内。只接受「安全区确实落在窗口内」的结果；
/// 桌面/X11 返回整块屏幕时退回设计留白，避免把内容挤到一边。
/// 边长换算、刘海/手势条避让都可拆成纯函数 <see cref="ComputeInsets"/>，
/// 供 headless 自测在三档宽高比下复算。
/// </summary>
public partial class SafeArea : MarginContainer
{
    public const int FallbackLeft = 36;
    public const int FallbackTop = 40;
    public const int FallbackRight = 36;
    public const int FallbackBottom = 56;

    // 底栏按钮再额外留 32 设计像素：面板下沿不贴屏幕边，手势导航区也能完整点到。
    public const int ActionBarBottomBreathing = 32;

    public readonly record struct Insets(int Left, int Top, int Right, int Bottom);

    /// <summary>当前已应用到 MarginContainer 的安全区边距（设计像素）。</summary>
    public Insets Applied { get; private set; } = new(
        FallbackLeft,
        FallbackTop,
        FallbackRight,
        FallbackBottom + ActionBarBottomBreathing);

    public override void _Ready()
    {
        Refresh();
        GetViewport().SizeChanged += Refresh;
    }

    /// <summary>按当前 DisplayServer 窗口与系统安全区重算边距。</summary>
    public void Refresh()
    {
        ApplySafeArea(
            DisplayServer.WindowGetSize(),
            DisplayServer.WindowGetPosition(),
            DisplayServer.GetDisplaySafeArea());
    }

    /// <summary>
    /// 用给定窗口/安全区重算并应用边距。参数均为物理像素；换算到当前
    /// 设计视口（canvas_items + aspect=expand 下会随宽高比变化）。
    /// 供运行时与 headless 安全区探针共用同一条路径。
    /// </summary>
    public void ApplySafeArea(Vector2I window, Vector2I origin, Rect2I safe)
    {
        Insets insets = ComputeInsets(GetViewportRect().Size, window, origin, safe);
        Applied = insets;
        AddThemeConstantOverride("margin_left", insets.Left);
        AddThemeConstantOverride("margin_top", insets.Top);
        AddThemeConstantOverride("margin_right", insets.Right);
        AddThemeConstantOverride("margin_bottom", insets.Bottom);
    }

    /// <summary>
    /// 安全区边距纯计算：非法/桌面整屏回落设计留白；刘海、挖孔与手势条
    /// 按实际视口/窗口比例换算成设计像素，并限制不超过视口 1/3。
    /// </summary>
    public static Insets ComputeInsets(Vector2 design, Vector2I window, Vector2I origin, Rect2I safe)
    {
        int left = FallbackLeft;
        int top = FallbackTop;
        int right = FallbackRight;
        int bottom = FallbackBottom;

        if (design.X > 0f && design.Y > 0f
            && window.X > 0 && window.Y > 0
            && safe.Size.X > 0 && safe.Size.Y > 0)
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
                left = Mathf.Max(FallbackLeft, Mathf.RoundToInt(insetLeft * scaleX));
                top = Mathf.Max(FallbackTop, Mathf.RoundToInt(insetTop * scaleY));
                right = Mathf.Max(FallbackRight, Mathf.RoundToInt(insetRight * scaleX));
                bottom = Mathf.Max(FallbackBottom, Mathf.RoundToInt(insetBottom * scaleY));
            }
        }

        // 安全区只负责「不被系统栏挡住」，底栏还需要自己的呼吸留白。
        bottom += ActionBarBottomBreathing;

        int maxX = Mathf.Max(0, Mathf.RoundToInt(design.X / 3f));
        int maxY = Mathf.Max(0, Mathf.RoundToInt(design.Y / 3f));
        return new Insets(
            Mathf.Min(left, maxX),
            Mathf.Min(top, maxY),
            Mathf.Min(right, maxX),
            Mathf.Min(bottom, maxY));
    }
}
