using Godot;

namespace Funfun.Game.Camera;

/// <summary>
/// 相机：按地图尺寸与 HUD 留白自动适配竖屏，支持拖拽平移、滚轮/双指缩放。
/// 相机位置是「屏幕中心对应的世界坐标」，HUD 留白通过 band 偏移参与钳制。
/// </summary>
public partial class CameraRig : Node2D
{
    private const float MinZoom = 0.5f;
    private const float MaxZoom = 4.0f;
    private const float DefaultZoom = 2.25f;

    private Camera2D _camera = null!;
    private Rect2 _world;
    private float _bandTop;
    private float _bandBottom;
    private float _minZoom = MinZoom;

    public override void _Ready()
    {
        _camera = GetNode<Camera2D>("Camera2D");
    }

    /// <summary>兼容旧调用：未测量 HUD 时先用默认缩放居中。</summary>
    public void Bind(Rect2 world)
    {
        _world = world;
        _bandTop = 0f;
        _bandBottom = 0f;
        _minZoom = MinZoom;
        _camera.Zoom = new Vector2(DefaultZoom, DefaultZoom);
        _camera.Position = world.GetCenter();
        ClampPosition();
    }

    /// <summary>
    /// 按地图实际尺寸和上下 HUD 留白计算缩放并居中：
    /// 取 cover（铺满可视区）而不是 contain（完整装下地图），
    /// 宁可让地图边缘探出屏幕，也不在上下留出整块空底色。
    /// </summary>
    public void Fit(Rect2 world, Vector2 viewport, float top, float bottom)
    {
        if (world.Size.X <= 0f || world.Size.Y <= 0f)
        {
            Bind(world);
            return;
        }

        _world = world;
        _bandTop = Mathf.Max(0f, top);
        _bandBottom = Mathf.Max(0f, bottom);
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

    public void Pan(Vector2 screenDelta)
    {
        float zoom = _camera.Zoom.X;
        _camera.Position -= screenDelta / zoom;
        ClampPosition();
    }

    public void ZoomAt(Vector2 screenPosition, float factor)
    {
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

    public void ResetView()
    {
        Fit(_world, GetViewportRect().Size, _bandTop, _bandBottom);
    }

    /// <summary>把相机直接对准某个世界坐标并设置缩放（截图 / 跳转用）。</summary>
    public void FocusOn(Vector2 worldPosition, float zoom)
    {
        float clamped = Mathf.Clamp(zoom, _minZoom, MaxZoom);
        _camera.Zoom = new Vector2(clamped, clamped);
        _camera.Position = worldPosition;
        ClampPosition();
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

        float x = _world.Size.X <= halfX * 2f
            ? center.X
            : Mathf.Clamp(_camera.Position.X, _world.Position.X + halfX, _world.End.X - halfX);

        float y;
        if (_world.Size.Y <= halfY * 2f)
        {
            // 地图比可视区矮：在 HUD 之间的中心居中，而不是整屏中心。
            float bandCenterY = _bandTop + availableHeight * 0.5f;
            y = center.Y - (bandCenterY - viewport.Y * 0.5f) / zoom;
        }
        else
        {
            y = Mathf.Clamp(_camera.Position.Y, _world.Position.Y + halfY, _world.End.Y - halfY);
        }

        _camera.Position = new Vector2(x, y);
    }
}
