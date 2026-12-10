using Godot;

namespace Funfun.Game.Camera;

/// <summary>相机：拖拽平移、滚轮/双指缩放、世界边界钳制。</summary>
public partial class CameraRig : Node2D
{
    private const float MinZoom = 1.6f;
    private const float MaxZoom = 4.0f;
    private const float DefaultZoom = 2.2f;

    private Camera2D _camera = null!;
    private Rect2 _world;

    public override void _Ready()
    {
        _camera = GetNode<Camera2D>("Camera2D");
    }

    public void Bind(Rect2 world)
    {
        _world = world;
        _camera.Zoom = new Vector2(DefaultZoom, DefaultZoom);
        _camera.Position = world.GetCenter();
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
        float newZoom = Mathf.Clamp(oldZoom * factor, MinZoom, MaxZoom);
        if (Mathf.IsEqualApprox(oldZoom, newZoom))
        {
            return;
        }

        Vector2 viewportCenter = GetViewportRect().Size * 0.5f;
        Vector2 offset = (screenPosition - viewportCenter) / oldZoom;
        Vector2 worldPoint = _camera.Position + offset;

        _camera.Zoom = new Vector2(newZoom, newZoom);
        _camera.Position = worldPoint - (screenPosition - viewportCenter) / newZoom;
        ClampPosition();
    }

    public void ResetView()
    {
        _camera.Zoom = new Vector2(DefaultZoom, DefaultZoom);
        _camera.Position = _world.GetCenter();
        ClampPosition();
    }

    /// <summary>把相机直接对准某个世界坐标并设置缩放（截图 / 跳转用）。</summary>
    public void FocusOn(Vector2 worldPosition, float zoom)
    {
        float clamped = Mathf.Clamp(zoom, MinZoom, MaxZoom);
        _camera.Zoom = new Vector2(clamped, clamped);
        _camera.Position = worldPosition;
        ClampPosition();
    }

    private void ClampPosition()
    {
        if (_world.Size.X <= 0 || _world.Size.Y <= 0)
        {
            return;
        }

        Vector2 viewport = GetViewportRect().Size;
        float zoom = _camera.Zoom.X;
        Vector2 half = viewport / (2f * zoom);
        Vector2 center = _world.GetCenter();

        float x = _world.Size.X <= half.X * 2f
            ? center.X
            : Mathf.Clamp(_camera.Position.X, _world.Position.X + half.X, _world.End.X - half.X);

        float y = _world.Size.Y <= half.Y * 2f
            ? center.Y
            : Mathf.Clamp(_camera.Position.Y, _world.Position.Y + half.Y, _world.End.Y - half.Y);

        _camera.Position = new Vector2(x, y);
    }
}
