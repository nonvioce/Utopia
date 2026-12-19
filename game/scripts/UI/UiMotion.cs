using System;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// UI 动效总开关。设置里的 reduced motion、测试门禁与各面板共用同一个真值；
/// 为 true 时所有动画直接落终态，布局/截图保持确定性。
/// </summary>
internal static class UiMotion
{
    /// <summary>面板滑入/淡入时长（秒）。</summary>
    public const float PanelSeconds = 0.15f;

    /// <summary>浮层与底栏内容面板的默认滑入距离（设计像素）。</summary>
    public const float SlideDistance = 12f;

    /// <summary>由 Main 从 settings.json 同步；测试入口会临时置 true。</summary>
    public static bool ReducedMotion { get; set; }

    /// <summary>
    /// 屏幕震动开关（settings.json.screenShake）；与 ReducedMotion 双重门控，
    /// 减少动效开启时即使本开关为 true 也不震动。
    /// </summary>
    public static bool ScreenShakeEnabled { get; set; } = true;
}

/// <summary>
/// 单个浮层/内容面板的开合编排器：作为目标控件子节点持有唯一 Tween。
/// 只做 modulate 淡入淡出与整数 Y 位移；不缩放、不改布局语义。
/// </summary>
public partial class UiMotionHost : Node
{
    private const string HostName = "UiMotion";

    private Tween? _tween;
    private float _restY;
    private bool _hasRest;
    private float _overlayRestTop;
    private float _overlayRestBottom;
    private bool _hasOverlayRest;

    /// <summary>取或创建目标控件下的编排器；Node 子节点不参与 Container 布局。</summary>
    public static UiMotionHost For(Control target)
    {
        UiMotionHost? host = target.GetNodeOrNull<UiMotionHost>(HostName);
        if (host is null)
        {
            host = new UiMotionHost { Name = HostName };
            target.AddChild(host);
        }

        return host;
    }

    /// <summary>底栏内容面板：从下往上 0.15s 滑入并淡入；已稳定显示时只刷新内容。</summary>
    public void ShowPanel(Control panel, float slide = UiMotion.SlideDistance)
    {
        if (panel.Visible && panel.Modulate.A >= 0.999f && !TweenRunning())
        {
            return;
        }

        panel.Visible = true;
        StopTween();
        if (UiMotion.ReducedMotion || !panel.IsInsideTree())
        {
            Restore(panel);
            panel.Modulate = Colors.White;
            return;
        }

        CaptureRest(panel);
        panel.Modulate = new Color(1f, 1f, 1f, 0f);
        panel.Position = new Vector2(
            Mathf.Round(panel.Position.X),
            Mathf.Round(_restY + slide));

        _tween = panel.CreateTween();
        _tween.SetParallel(true);
        _tween.TweenProperty(panel, "modulate:a", 1f, UiMotion.PanelSeconds)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        _tween.TweenMethod(
                Callable.From<float>(y => panel.Position = new Vector2(
                    Mathf.Round(panel.Position.X),
                    Mathf.Round(y))),
                _restY + slide,
                _restY,
                UiMotion.PanelSeconds)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        _tween.Chain().TweenCallback(Callable.From(() => Finish(panel)));
    }

    /// <summary>浮层：整体淡入，面板从下方 16px 滑到停靠位。</summary>
    public void ShowOverlay(Control root, Control panel, float slide = 16f)
    {
        bool settled = root.Visible && root.Modulate.A >= 0.999f && !TweenRunning();
        root.Visible = true;
        if (settled)
        {
            RestoreOverlay(panel);
            panel.Modulate = Colors.White;
            return;
        }

        StopTween();
        if (UiMotion.ReducedMotion || !root.IsInsideTree() || !panel.IsInsideTree())
        {
            root.Modulate = Colors.White;
            panel.Modulate = Colors.White;
            RestoreOverlay(panel);
            return;
        }

        CaptureOverlayRest(panel);
        root.Modulate = new Color(1f, 1f, 1f, 0f);
        panel.Modulate = Colors.White;
        // 锚点浮层在首次可见前还没进入布局；改 Position 会把 size 压成 0，
        // 宽度为 0 时自动换行标签的最小高度会被撑成几千像素。这里只挪
        // 上下 offset，保持锚点语义和面板尺寸不变。
        ShiftOverlayY(panel, _overlayRestTop + slide);

        _tween = root.CreateTween();
        _tween.SetParallel(true);
        _tween.TweenProperty(root, "modulate:a", 1f, UiMotion.PanelSeconds)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        _tween.TweenMethod(
                Callable.From<float>(y => ShiftOverlayY(panel, y)),
                _overlayRestTop + slide,
                _overlayRestTop,
                UiMotion.PanelSeconds)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        _tween.Chain().TweenCallback(Callable.From(() =>
        {
            if (GodotObject.IsInstanceValid(panel))
            {
                RestoreOverlay(panel);
            }

            if (GodotObject.IsInstanceValid(root))
            {
                root.Modulate = Colors.White;
            }
        }));
    }

    /// <summary>浮层退场：先淡化/下滑，结束后才隐藏根节点并回调清理逻辑状态。</summary>
    public void HideOverlay(Control root, Control panel, Action? onHidden = null)
    {
        if (!root.Visible)
        {
            RestoreOverlay(panel);
            panel.Modulate = Colors.White;
            onHidden?.Invoke();
            return;
        }

        StopTween();
        if (UiMotion.ReducedMotion || !root.IsInsideTree())
        {
            root.Visible = false;
            root.Modulate = Colors.White;
            RestoreOverlay(panel);
            panel.Modulate = Colors.White;
            onHidden?.Invoke();
            return;
        }

        CaptureOverlayRest(panel);
        float fromTop = panel.OffsetTop;
        float toTop = _overlayRestTop + 16f;

        _tween = root.CreateTween();
        _tween.SetParallel(true);
        _tween.TweenProperty(root, "modulate:a", 0f, UiMotion.PanelSeconds)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        _tween.TweenMethod(
                Callable.From<float>(y => ShiftOverlayY(panel, y)),
                fromTop,
                toTop,
                UiMotion.PanelSeconds)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        _tween.Chain().TweenCallback(Callable.From(() =>
        {
            root.Visible = false;
            root.Modulate = Colors.White;
            RestoreOverlay(panel);
            panel.Modulate = Colors.White;
            onHidden?.Invoke();
        }));
    }

    /// <summary>浮层直接隐藏：停掉开合 Tween 并复位，避免与上层引导叠加动效。</summary>
    public void HideOverlayImmediate(Control root, Control panel)
    {
        StopTween();
        root.Visible = false;
        root.Modulate = Colors.White;
        RestoreOverlay(panel);
        panel.Modulate = Colors.White;
    }

    private void CaptureOverlayRest(Control panel)
    {
        if (_hasOverlayRest)
        {
            return;
        }

        _overlayRestTop = panel.OffsetTop;
        _overlayRestBottom = panel.OffsetBottom;
        _hasOverlayRest = true;
    }

    /// <summary>只平移上下 offset，保持高度 = OffsetBottom - OffsetTop 不变。</summary>
    private void ShiftOverlayY(Control panel, float offsetTop)
    {
        float rounded = Mathf.Round(offsetTop);
        float delta = rounded - _overlayRestTop;
        panel.OffsetTop = rounded;
        panel.OffsetBottom = _overlayRestBottom + delta;
    }

    private void RestoreOverlay(Control panel)
    {
        if (_hasOverlayRest)
        {
            panel.OffsetTop = _overlayRestTop;
            panel.OffsetBottom = _overlayRestBottom;
        }
    }

    private void CaptureRest(Control panel)
    {
        if (_hasRest)
        {
            return;
        }

        _restY = panel.Position.Y;
        _hasRest = true;
    }

    private void Restore(Control panel)
    {
        if (_hasRest)
        {
            panel.Position = new Vector2(Mathf.Round(panel.Position.X), Mathf.Round(_restY));
        }
    }

    private void Finish(Control panel)
    {
        if (GodotObject.IsInstanceValid(panel))
        {
            Restore(panel);
            panel.Modulate = Colors.White;
        }

        _tween = null;
    }

    private bool TweenRunning() => _tween is not null && _tween.IsValid() && _tween.IsRunning();

    private void StopTween()
    {
        if (_tween is not null && _tween.IsValid())
        {
            _tween.Kill();
        }

        _tween = null;
    }
}
