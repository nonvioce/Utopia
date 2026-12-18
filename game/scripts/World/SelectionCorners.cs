using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 四角 L 形选中框（参考 UI_Selectors）：只画四个角，不画整圈描边，
/// 像素风更干净，也不会刺眼。纯表现节点，不参与拾取。
/// </summary>
public partial class SelectionCorners : Node2D
{
    private Rect2 _rect = new(-24f, -12f, 48f, 20f);
    private Color _color = new(1f, 0.86f, 0.25f);
    private float _width = 3f;
    private float _corner = 12f;

    /// <summary>当前四角框颜色；smoke 用于断言地块状态着色。</summary>
    public Color Color => _color;

    public override void _Ready()
    {
        ZIndex = 8;
        Visible = false;
        Modulate = new Color(1f, 1f, 1f, 0f);
    }

    public void Configure(Rect2 rect, float cornerLength, Color color)
    {
        _rect = rect;
        _corner = Mathf.Max(4f, cornerLength);
        _color = color;
        QueueRedraw();
    }

    /// <summary>状态色变化才重绘；同一状态每 tick 刷新时不产生 QueueRedraw 抖动。</summary>
    public void SetColor(Color color)
    {
        if (_color == color)
        {
            return;
        }

        _color = color;
        QueueRedraw();
    }

    /// <summary>0.12s 淡入 / 0.1s 淡出；选中框不参与碰撞。</summary>
    public void SetSelected(bool selected, bool animated = true)
    {
        Visible = true;
        if (!animated || UiMotion.ReducedMotion)
        {
            Modulate = new Color(1f, 1f, 1f, selected ? 1f : 0f);
            Visible = selected;
            return;
        }

        var tween = CreateTween();
        tween.TweenProperty(this, "modulate:a", selected ? 1f : 0f, selected ? 0.12f : 0.1f);
        if (!selected)
        {
            tween.TweenCallback(Callable.From(() => Visible = false));
        }
    }

    public override void _Draw()
    {
        float left = _rect.Position.X;
        float top = _rect.Position.Y;
        float right = _rect.Position.X + _rect.Size.X;
        float bottom = _rect.Position.Y + _rect.Size.Y;
        float length = Mathf.Min(_corner, Mathf.Min(_rect.Size.X, _rect.Size.Y) * 0.45f);

        // 左上
        DrawLine(new Vector2(left, top), new Vector2(left + length, top), _color, _width);
        DrawLine(new Vector2(left, top), new Vector2(left, top + length), _color, _width);
        // 右上
        DrawLine(new Vector2(right, top), new Vector2(right - length, top), _color, _width);
        DrawLine(new Vector2(right, top), new Vector2(right, top + length), _color, _width);
        // 左下
        DrawLine(new Vector2(left, bottom), new Vector2(left + length, bottom), _color, _width);
        DrawLine(new Vector2(left, bottom), new Vector2(left, bottom - length), _color, _width);
        // 右下
        DrawLine(new Vector2(right, bottom), new Vector2(right - length, bottom), _color, _width);
        DrawLine(new Vector2(right, bottom), new Vector2(right, bottom - length), _color, _width);
    }
}
