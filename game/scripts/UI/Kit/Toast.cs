using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 飘字/提示条：金色九宫格底 + 淡入缩放。只做入场/退场动画，
/// 文案与停留时长仍由 Hud 的通知队列决定。
/// </summary>
public partial class Toast : Label
{
    private Tween? _tween;

    public override void _Ready()
    {
        ThemeTypeVariation = "ToastLabel";
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        MouseFilter = MouseFilterEnum.Ignore;
        Modulate = new Color(1f, 1f, 1f, 0f);
    }

    public void ShowToast(string text)
    {
        Text = text;
        PivotOffset = Size * 0.5f;
        _tween?.Kill();
        Modulate = new Color(1f, 1f, 1f, 0f);
        Scale = new Vector2(0.96f, 0.96f);
        _tween = CreateTween();
        _tween.SetParallel(true);
        _tween.TweenProperty(this, "modulate:a", 1f, 0.16f);
        _tween.TweenProperty(this, "scale", Vector2.One, 0.16f);
    }

    public void ClearToast()
    {
        _tween?.Kill();
        _tween = CreateTween();
        _tween.TweenProperty(this, "modulate:a", 0f, 0.18f);
        _tween.TweenCallback(Callable.From(() => Text = string.Empty));
    }
}
