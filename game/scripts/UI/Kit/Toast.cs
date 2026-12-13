using Godot;

namespace Funfun.Game.UI;

/// <summary>通知语义：成功绿、失败红、信息蓝。只影响底色，不改文案。</summary>
public enum ToastKind
{
    Info,
    Success,
    Failure,
}

/// <summary>
/// 飘字/提示条：按类型切主题九宫格底色 + 淡入。只做入场/退场动画，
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

    public void ShowToast(string text, ToastKind kind = ToastKind.Info)
    {
        Text = text;
        ThemeTypeVariation = kind switch
        {
            ToastKind.Success => "ToastSuccess",
            ToastKind.Failure => "ToastFailure",
            _ => "ToastInfo",
        };
        _tween?.Kill();
        _tween = null;
        if (UiMotion.ReducedMotion)
        {
            Modulate = Colors.White;
            return;
        }

        Modulate = new Color(1f, 1f, 1f, 0f);
        // 只做透明度淡入：UI 不做非整数缩放，避免文字/九宫格出现半像素。
        _tween = CreateTween();
        _tween.TweenProperty(this, "modulate:a", 1f, 0.16f);
    }

    public void ClearToast()
    {
        _tween?.Kill();
        _tween = null;
        if (UiMotion.ReducedMotion)
        {
            Modulate = new Color(1f, 1f, 1f, 0f);
            Text = string.Empty;
            return;
        }

        _tween = CreateTween();
        _tween.TweenProperty(this, "modulate:a", 0f, 0.18f);
        _tween.TweenCallback(Callable.From(() => Text = string.Empty));
    }
}
