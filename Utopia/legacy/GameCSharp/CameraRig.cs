using GameCore;
using Godot;
using SimCore.Infra;

namespace Utopia.Presentation
{
    /// <summary>相机(07 §7.1):平滑跟随玩家 + 滚轮缩放(1.5×–4×)。</summary>
    public partial class CameraRig : Camera2D
    {
        private SimViewBridge _bridge = null!;

        public void Initialize(SimViewBridge bridge)
        {
            _bridge = bridge;
            PositionSmoothingEnabled = true;
            PositionSmoothingSpeed = 8f;
            Zoom = new Vector2(2.5f, 2.5f);
            MakeCurrent();
            bridge.WorldReset += SnapToPlayer;
            SnapToPlayer();
        }

        private void SnapToPlayer()
        {
            if (_bridge?.Engine == null) return;
            Cell p = _bridge.PlayerCell;
            GlobalPosition = new Vector2(PresentationMath.CellCenterPixel(p.X), PresentationMath.CellCenterPixel(p.Y));
            ResetSmoothing();
        }

        public override void _Process(double delta)
        {
            if (_bridge?.Engine == null) return;
            Cell p = _bridge.PlayerCell;
            GlobalPosition = new Vector2(PresentationMath.CellCenterPixel(p.X), PresentationMath.CellCenterPixel(p.Y));
        }

        public override void _UnhandledInput(InputEvent @event)
        {
            if (@event is not InputEventMouseButton mb || !mb.Pressed) return;
            float z = Zoom.X;
            if (mb.ButtonIndex == MouseButton.WheelUp) z = Mathf.Min(4f, z + 0.25f);
            else if (mb.ButtonIndex == MouseButton.WheelDown) z = Mathf.Max(1.5f, z - 0.25f);
            else return;
            Zoom = new Vector2(z, z);
        }
    }
}
