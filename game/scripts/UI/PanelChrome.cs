using System;
using Funfun.Game.Assets;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 面板统一开合与卡片头。13 份复制粘贴的 RestartSlide 收敛到这里：
/// 打开 0.15s 上滑 + 淡入；关闭 0.12s 下滑 + 淡出。
/// 面板停靠位置仍是 y = -height（底边贴操作栏），只动表现，不动布局语义。
/// </summary>
internal static class PanelChrome
{
    public const float SmallHeight = 300f;
    public const float StandardHeight = 324f;
    public const float LargeHeight = 380f;

    private const float SlideDistance = 28f;
    private const float OpenSeconds = 0.15f;
    private const float CloseSeconds = 0.12f;

    /// <summary>从操作栏后方向上滑入；已打开时只由调用方刷新内容。</summary>
    public static void Open(Control panel, ref Tween? tween, float height, ref bool shown)
    {
        if (shown)
        {
            return;
        }

        shown = true;
        panel.Visible = true;
        tween?.Kill();
        tween = null;
        float restY = -height;
        if (UiMotion.ReducedMotion)
        {
            panel.Position = new Vector2(panel.Position.X, restY);
            panel.Modulate = Colors.White;
            return;
        }

        panel.Position = new Vector2(panel.Position.X, restY + SlideDistance);
        panel.Modulate = new Color(1f, 1f, 1f, 0f);

        tween = panel.CreateTween();
        tween.SetParallel(true);
        // 位移动画逐帧取整，避免 0.5px 的半像素行；淡入仍走 modulate。
        tween.TweenMethod(
                Callable.From<float>(y => panel.Position = new Vector2(panel.Position.X, Mathf.Round(y))),
                restY + SlideDistance,
                restY,
                OpenSeconds)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(panel, "modulate:a", 1f, OpenSeconds);
        tween.Chain().TweenCallback(Callable.From(() =>
        {
            panel.Position = new Vector2(panel.Position.X, restY);
            panel.Modulate = Colors.White;
        }));
    }

    /// <summary>下滑淡出，结束后才真正隐藏；连点关闭不会残留半透明节点。</summary>
    public static void Close(Control panel, ref Tween? tween, float height, ref bool shown)
    {
        if (!panel.Visible || !shown)
        {
            panel.Visible = false;
            return;
        }

        shown = false;
        tween?.Kill();
        tween = null;
        float restY = -height;
        if (UiMotion.ReducedMotion)
        {
            panel.Position = new Vector2(panel.Position.X, restY);
            panel.Modulate = Colors.White;
            panel.Visible = false;
            return;
        }

        tween = panel.CreateTween();
        tween.SetParallel(true);
        tween.TweenMethod(
                Callable.From<float>(y => panel.Position = new Vector2(panel.Position.X, Mathf.Round(y))),
                restY,
                restY + SlideDistance,
                CloseSeconds)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.In);
        tween.TweenProperty(panel, "modulate:a", 0f, CloseSeconds);
        tween.Chain().TweenCallback(Callable.From(() =>
        {
            panel.Visible = false;
            panel.Modulate = new Color(1f, 1f, 1f, 0f);
        }));
    }

    /// <summary>列表为空时在滚动区末尾补一条统一样式的空态文案。</summary>
    public static EmptyState MakeEmptyState(string iconKey, string message, string actionText, Action onAction)
    {
        var state = new EmptyState();
        state.Configure(ResourceCatalog.Instance.KitIcon(iconKey), message, actionText, onAction);
        return state;
    }

    /// <summary>阻塞引导行：默认隐藏，只有存在需要下一步的阻塞时才显示单行省略文案。</summary>
    public static Label AddGuidance(VBoxContainer parent)
    {
        var label = new Label
        {
            Name = "Guidance",
            Visible = false,
            ClipText = true,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        UiStyles.ApplyLabel(label, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Danger);
        UiStyles.ApplyEllipsis(label);
        parent.AddChild(label);
        return label;
    }

    public static void SetGuidance(Label label, string text)
    {
        label.Text = text ?? string.Empty;
        label.Visible = !string.IsNullOrEmpty(label.Text);
    }
}
