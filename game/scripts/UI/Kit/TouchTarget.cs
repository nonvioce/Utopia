using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 触控热区：视觉尺寸与布局完全不动，仅把命中矩形以控件中心为基准扩到
/// 至少 88×88 设计像素。所有动态创建的普通按钮用它替代裸 Button。
/// </summary>
public partial class TouchTarget : Button
{
    /// <summary>设计规范要求的最小触控目标（1080×1920 设计像素）。</summary>
    public static readonly Vector2 MinHitSize = new(88f, 88f);

    public override bool _HasPoint(Vector2 point)
    {
        return TouchHitArea.Contains(point, Size, MinHitSize);
    }
}

internal static class TouchHitArea
{
    /// <summary>以控件中心为基准判定是否落在至少 minSize 的命中矩形内。</summary>
    public static bool Contains(Vector2 point, Vector2 size, Vector2 minSize)
    {
        Vector2 half = new(
            Mathf.Max(size.X, minSize.X) * 0.5f,
            Mathf.Max(size.Y, minSize.Y) * 0.5f);
        Vector2 center = size * 0.5f;
        Vector2 offset = point - center;
        return Mathf.Abs(offset.X) <= half.X && Mathf.Abs(offset.Y) <= half.Y;
    }
}
