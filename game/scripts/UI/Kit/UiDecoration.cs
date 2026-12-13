using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// UI 装饰基类：硬阴影、1px 内描边共用。作为目标控件的子节点并
/// <c>ShowBehindParent</c>，画在目标样式之下；<c>TopLevel</c> 让 Container
/// 不再重新布局它，只按目标全局矩形跟踪位置与尺寸。
/// </summary>
public abstract partial class UiDecoration : Control
{
    /// <summary>被装饰的目标控件；跟随它的全局矩形，不参与布局。</summary>
    public Control? Target { get; set; }

    private Rect2 _lastRect = new(float.NaN, float.NaN, float.NaN, float.NaN);

    protected UiDecoration()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        ShowBehindParent = true;
        TopLevel = true;
    }

    /// <summary>装饰矩形相对目标外扩的尺寸；阴影右下多 2px 就用它。</summary>
    protected virtual Vector2 Padding => Vector2.Zero;

    public override void _Process(double delta)
    {
        if (Target is null || !IsInstanceValid(Target))
        {
            QueueFree();
            return;
        }

        if (!Target.IsVisibleInTree())
        {
            return;
        }

        Rect2 rect = Target.GetGlobalRect();
        if (rect == _lastRect)
        {
            return;
        }

        _lastRect = rect;
        GlobalPosition = rect.Position;
        Size = rect.Size + Padding;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (Size.X <= 0f || Size.Y <= 0f)
        {
            return;
        }

        DrawDecoration();
    }

    /// <summary>子类只画内容，尺寸/可见性/像素吸附由基类收口。</summary>
    protected abstract void DrawDecoration();
}
