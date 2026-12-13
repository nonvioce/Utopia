using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 成熟作物四角提示：很淡的金色 L 形角标，画在 16×16 源图像素坐标里，
/// 跟随作物精灵缩放。纯表现节点，不参与拾取、不改模拟状态。
/// </summary>
public partial class MatureMarker : Node2D
{
    private static readonly Color Gold = new(1f, 0.86f, 0.3f, 0.5f);
    private const float Cell = WorldMetrics.SourceTile;
    private const float Inset = 1.2f;
    private const float Length = 4.2f;
    private const float Width = 1.2f;

    public override void _Ready() => ZIndex = 1;

    public override void _Draw()
    {
        float left = Inset;
        float top = Inset;
        float right = Cell - Inset;
        float bottom = Cell - Inset;

        // 左上
        DrawLine(new Vector2(left, top), new Vector2(left + Length, top), Gold, Width);
        DrawLine(new Vector2(left, top), new Vector2(left, top + Length), Gold, Width);
        // 右上
        DrawLine(new Vector2(right, top), new Vector2(right - Length, top), Gold, Width);
        DrawLine(new Vector2(right, top), new Vector2(right, top + Length), Gold, Width);
        // 左下
        DrawLine(new Vector2(left, bottom), new Vector2(left + Length, bottom), Gold, Width);
        DrawLine(new Vector2(left, bottom), new Vector2(left, bottom - Length), Gold, Width);
        // 右下
        DrawLine(new Vector2(right, bottom), new Vector2(right - Length, bottom), Gold, Width);
        DrawLine(new Vector2(right, bottom), new Vector2(right, bottom - Length), Gold, Width);
    }
}
