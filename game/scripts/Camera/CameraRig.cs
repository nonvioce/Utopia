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
    private const float MinZoom = 0.5f;
    private const float MaxZoom = 4.0f;
    private const float DefaultZoom = 2.25f;
    private const float InertiaDamping = 9f;
    private const float InertiaStop = 3f;
    private const float InertiaCarry = 10f;
    private const float IntroDuration = 1.2f;
    private const float IntroStartScale = 0.90f;

    /// <summary>WASD 平移速度（屏幕像素/秒）；按当前缩放换算成世界位移。</summary>
    public const float KeyboardPanSpeed = 420f;

    /// <summary>默认为 4 屏幕像素、0.14s 衰减的轻微震动。</summary>
    public const float ShakeAmplitude = WorldRoot.BuildingShakeAmplitude;
    public const float ShakeDuration = WorldRoot.BuildingShakeDuration;

    private Camera2D _camera = null!;
    private Rect2 _world;
    private float _bandTop;
    private float _bandBottom;
    private float _minZoom = MinZoom;
    private float _cellSize = 48f;
    private Vector2 _velocity;
    private Tween? _introTween;
    private Tween? _revealTween;
    private Vector2 _introTargetPosition;
    private float _introTargetZoom = DefaultZoom;
    private float _shakeLeft;
    private float _shakeDuration;
    private float _shakeAmplitude;
    private float _shakeElapsed;

    /// <summary>震动是否仍在衰减；smoke 只读断言。</summary>
    public bool ShakeActive => _shakeLeft > 0f;

    /// <summary>当前屏幕像素震动偏移；smoke 只读断言。</summary>
    public Vector2 ShakeOffset => _camera?.Offset ?? Vector2.Zero;

    public override void _Ready()
    {
        _camera = GetNode<Camera2D>("Camera2D");
    }

    /// <summary>兼容旧调用：未测量 HUD 时先用默认缩放居中。</summary>
    public void Bind(Rect2 world, float cellSize = 48f)
    {
        StopReveal();
        StopShake();
        _world = world;
        _cellSize = cellSize;
        _bandTop = 0f;
        _bandBottom = 0f;
        _minZoom = MinZoom;
        _velocity = Vector2.Zero;
        _camera.Zoom = new Vector2(DefaultZoom, DefaultZoom);
        _camera.Position = world.GetCenter();
        ClampPosition();
    }

    /// <summary>
    /// 按地图实际尺寸和上下 HUD 留白计算缩放并居中：
    /// 取 cover（铺满可视区）而不是 contain（完整装下地图），
    /// 宁可让地图边缘探出屏幕，也不在上下留出整块空底色。
    /// </summary>
    public void Fit(Rect2 world, Vector2 viewport, float top, float bottom, float cellSize = 48f)
    {
        if (world.Size.X <= 0f || world.Size.Y <= 0f)
        {
            Bind(world, cellSize);
            return;
        }

        StopReveal();
        StopShake();
        _world = world;
        _cellSize = cellSize;
        _bandTop = Mathf.Max(0f, top);
        _bandBottom = Mathf.Max(0f, bottom);
        _velocity = Vector2.Zero;
        float availableHeight = Mathf.Max(1f, viewport.Y - _bandTop - _bandBottom);

        float zoom = Mathf.Max(viewport.X / world.Size.X, availableHeight / world.Size.Y);
        zoom = Mathf.Clamp(zoom, MinZoom, 8f);
        _minZoom = Mathf.Min(MinZoom, zoom);

        _camera.Zoom = new Vector2(zoom, zoom);
        Vector2 center = world.GetCenter();
        float bandCenterY = _bandTop + availableHeight * 0.5f;
        float viewportCenterY = viewport.Y * 0.5f;
        _camera.Position = new Vector2(
            center.X,
            center.Y - (bandCenterY - viewportCenterY) / zoom);
        ClampPosition();
    }

    /// <summary>
    /// 轻量开场：从当前缩放的 90% 推到正常值，1.2 秒内完成；拖动/缩放/点击可提前结束。
    /// </summary>
    public void BeginIntro()
    {
        if (_introTween is not null || _world.Size.X <= 0f || _world.Size.Y <= 0f)
        {
            return;
        }

        _introTargetZoom = _camera.Zoom.X;
        _introTargetPosition = _camera.Position;
        _camera.Zoom = new Vector2(_introTargetZoom * IntroStartScale, _introTargetZoom * IntroStartScale);
        ClampPosition();

        _introTween = CreateTween();
        _introTween.TweenProperty(
                _camera,
                "zoom",
                new Vector2(_introTargetZoom, _introTargetZoom),
                IntroDuration)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        _introTween.TweenCallback(Callable.From(FinishIntro));
    }

    public void SkipIntro()
    {
        if (_introTween is null)
        {
            return;
        }

        _introTween.Kill();
        FinishIntro();
    }

    private void FinishIntro()
    {
        _introTween = null;
        _camera.Zoom = new Vector2(_introTargetZoom, _introTargetZoom);
        _camera.Position = _introTargetPosition;
        ClampPosition();
    }

    public void Pan(Vector2 screenDelta)
    {
        SkipIntro();
        StopReveal();
        float zoom = _camera.Zoom.X;
        Vector2 worldDelta = -screenDelta / zoom;
        _camera.Position += worldDelta;
        // 拖拽停止后按这个速度衰减，形成轻微惯性；只在表现层移动相机。
        _velocity = worldDelta * InertiaCarry;
        ClampPosition();
    }

    /// <summary>
    /// 键盘平移：直接移动相机世界坐标，不带惯性；调用方已按缩放换算。
    /// 只动表现层相机，不触发点击、不改任何模拟状态。
    /// </summary>
    public void PanWorld(Vector2 worldDelta)
    {
        SkipIntro();
        StopReveal();
        _velocity = Vector2.Zero;
        _camera.Position += worldDelta;
        ClampPosition();
    }

    public void ZoomAt(Vector2 screenPosition, float factor)
    {
        SkipIntro();
        StopReveal();
        _velocity = Vector2.Zero;
        float oldZoom = _camera.Zoom.X;
        float newZoom = Mathf.Clamp(oldZoom * factor, _minZoom, MaxZoom);
        if (Mathf.IsEqualApprox(oldZoom, newZoom))
        {
            return;
        }

        // Camera2D 始终以整屏中心为锚点，指针换算必须用整屏中心而非 HUD 之间的中心。
        Vector2 viewportCenter = GetViewportRect().Size * 0.5f;
        Vector2 offset = (screenPosition - viewportCenter) / oldZoom;
        Vector2 worldPoint = _camera.Position + offset;

        _camera.Zoom = new Vector2(newZoom, newZoom);
        _camera.Position = worldPoint - (screenPosition - viewportCenter) / newZoom;
        ClampPosition();
    }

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

    /// <summary>当前缩放；--fontcheck 用来断言地图确实铺满可视宽度。</summary>
    public float CurrentZoom => _camera is null ? 0f : _camera.Zoom.X;

    private void ClampPosition()
    {
        if (_world.Size.X <= 0f || _world.Size.Y <= 0f)
        {
            return;
        }

        Vector2 viewport = GetViewportRect().Size;
        float zoom = _camera.Zoom.X;
        float halfX = viewport.X / (2f * zoom);
        float availableHeight = Mathf.Max(1f, viewport.Y - _bandTop - _bandBottom);
        float halfY = availableHeight / (2f * zoom);
        Vector2 center = _world.GetCenter();

        // 允许相机越过地图边界 1 格，露出边缘草地而不是把地图硬顶在屏幕边。
        float margin = _cellSize;
        float minX = _world.Position.X + halfX - margin;
        float maxX = _world.End.X - halfX + margin;
        float x = _world.Size.X + margin * 2f <= halfX * 2f
            ? center.X
            : Mathf.Clamp(_camera.Position.X, minX, maxX);

        float minY = _world.Position.Y + halfY - margin;
        float maxY = _world.End.Y - halfY + margin;
        float y;
        if (_world.Size.Y + margin * 2f <= halfY * 2f)
        {
            // 地图比可视区矮：在 HUD 之间的中心居中，而不是整屏中心。
            float bandCenterY = _bandTop + availableHeight * 0.5f;
            y = center.Y - (bandCenterY - viewport.Y * 0.5f) / zoom;
        }
        else
        {
            y = Mathf.Clamp(_camera.Position.Y, minY, maxY);
        }

        _camera.Position = new Vector2(x, y);
        SnapToPixelGrid();
    }
}
