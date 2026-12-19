using Funfun.Game.UI;
using Funfun.Game.World;
using Godot;

namespace Funfun.Game.Camera;

/// <summary>
/// 相机：按地图尺寸与 HUD 留白自动适配竖屏，支持拖拽平移、滚轮/双指缩放。
/// 相机位置是「屏幕中心对应的世界坐标」，HUD 留白通过 band 偏移参与钳制。
/// 轻微屏幕震动只改 Camera2D.Offset，受减少动效与「屏幕震动」开关双重门控。
/// </summary>
public partial class CameraRig : Node2D
{

    /// <summary>
    /// 轻微屏幕震动：默认 4px / 0.14s；减少动效或「屏幕震动」开关关闭时直接忽略。
    /// 用 Camera2D.Offset 做整数屏幕像素偏移，不改变世界坐标与钳制。
    /// </summary>
    public void Shake(float amplitude = ShakeAmplitude, float duration = ShakeDuration)
    {
        if (UiMotion.ReducedMotion || !UiMotion.ScreenShakeEnabled)
        {
            return;
        }

        if (amplitude <= 0f || duration <= 0f)
        {
            return;
        }

        _shakeAmplitude = amplitude;
        _shakeDuration = duration;
        _shakeLeft = duration;
        _shakeElapsed = 0f;
        ApplyShake();
    }

    /// <summary>推进震动衰减；正常运行由 _Process 调用，smoke 可用固定步长直接调用。</summary>
    public void AdvanceShake(float delta)
    {
        if (_shakeLeft <= 0f)
        {
            return;
        }

        if (delta > 0f)
        {
            _shakeElapsed += delta;
            _shakeLeft = Mathf.Max(0f, _shakeLeft - delta);
        }

        ApplyShake();
    }

    public void StopShake()
    {
        _shakeLeft = 0f;
        _shakeDuration = 0f;
        _shakeAmplitude = 0f;
        _shakeElapsed = 0f;
        if (_camera is not null)
        {
            _camera.Offset = Vector2.Zero;
        }
    }

    private void ApplyShake()
    {
        if (_camera is null)
        {
            return;
        }

        if (_shakeLeft <= 0f || _shakeDuration <= 0f)
        {
            _camera.Offset = Vector2.Zero;
            return;
        }

        float decay = Mathf.Clamp(_shakeLeft / _shakeDuration, 0f, 1f);
        float amplitude = _shakeAmplitude * decay;
        float x = Mathf.Round(amplitude * Mathf.Cos(_shakeElapsed * 120f));
        float y = Mathf.Round(amplitude * 0.55f * Mathf.Sin(_shakeElapsed * 160f + 1.3f));
        _camera.Offset = new Vector2(x, y);
    }

    public override void _Process(double delta)
    {
        // 相机位置始终吸附到屏幕像素网格；开场/回正 tween 的中间帧也不会抖半像素。
        SnapToPixelGrid();
        AdvanceShake((float)delta);

        if (_velocity.LengthSquared() <= InertiaStop * InertiaStop)
        {
            _velocity = Vector2.Zero;
            return;
        }

        _camera.Position += _velocity * (float)delta;
        _velocity *= Mathf.Exp(-InertiaDamping * (float)delta);
        ClampPosition();
    }

    /// <summary>
    /// 把相机世界坐标吸附到屏幕像素网格：世界位移 × zoom 落在整数屏幕像素上。
    /// Camera2D.Position 是屏幕中心对应的世界坐标，所以步长取 1/zoom。
    /// </summary>
    private void SnapToPixelGrid()
    {
        if (_camera is null)
        {
            return;
        }

        float zoom = _camera.Zoom.X;
        if (zoom <= 0f)
        {
            return;
        }

        Vector2 position = _camera.Position;
        _camera.Position = new Vector2(
            Mathf.Round(position.X * zoom) / zoom,
            Mathf.Round(position.Y * zoom) / zoom);
    }

    public void ResetView()
    {
        SkipIntro();
        StopReveal();
        StopShake();
        _velocity = Vector2.Zero;
        Fit(_world, GetViewportRect().Size, _bandTop, _bandBottom, _cellSize);
    }

    /// <summary>把相机直接对准某个世界坐标并设置缩放（截图 / 跳转用）。</summary>
    public void FocusOn(Vector2 worldPosition, float zoom)
    {
        SkipIntro();
        StopReveal();
        StopShake();
        _velocity = Vector2.Zero;
        float clamped = Mathf.Clamp(zoom, _minZoom, MaxZoom);
        _camera.Zoom = new Vector2(clamped, clamped);
        _camera.Position = worldPosition;
        ClampPosition();
    }

    /// <summary>
    /// 把世界矩形抬到屏幕可用区间 [topLimit, bottomLimit] 内：只沿 Y 轴微调相机，
    /// 让底部信息面板不盖住选中的建筑/动物/地块。已有空间就不动，避免每次点击都抖。
    /// </summary>
    public void RevealRect(Rect2 worldRect, float topLimit, float bottomLimit, bool instant = false)
    {
        if (_world.Size.X <= 0f || _world.Size.Y <= 0f || bottomLimit <= topLimit)
        {
            return;
        }

        StopReveal();
        _velocity = Vector2.Zero;
        Vector2 viewport = GetViewportRect().Size;
        float zoom = _camera.Zoom.X;
        float screenMin = (worldRect.Position.Y - _camera.Position.Y) * zoom + viewport.Y * 0.5f;
        float screenMax = (worldRect.End.Y - _camera.Position.Y) * zoom + viewport.Y * 0.5f;

        float shift = 0f;
        if (screenMax > bottomLimit)
        {
            shift = screenMax - bottomLimit;
        }
        else if (screenMin < topLimit)
        {
            shift = screenMin - topLimit;
        }

        if (Mathf.Abs(shift) < 0.5f)
        {
            return;
        }

        var target = new Vector2(_camera.Position.X, _camera.Position.Y + shift / zoom);
        if (instant)
        {
            _camera.Position = target;
            ClampPosition();
            return;
        }

        _revealTween = CreateTween();
        _revealTween.TweenProperty(_camera, "position", target, 0.15f)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        _revealTween.TweenCallback(Callable.From(FinishReveal));
    }

    private void FinishReveal()
    {
        _revealTween = null;
        ClampPosition();
    }

    private void StopReveal()
    {
        if (_revealTween is null)
        {
            return;
        }

        _revealTween.Kill();
        _revealTween = null;
    }
}
