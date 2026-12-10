using Godot;

namespace Funfun.Game.Input;

/// <summary>
/// 指针输入：区分点击/拖拽，把点击换算成世界格；拖拽与缩放只发信号。
/// </summary>
public partial class WorldPicker : Node
{
    [Signal]
    public delegate void CellPickedEventHandler(int x, int y);

    [Signal]
    public delegate void DragDeltaEventHandler(Vector2 delta);

    [Signal]
    public delegate void ZoomAtEventHandler(Vector2 screenPosition, float factor);

    private const float DragThreshold = 8f;

    private readonly Dictionary<int, Vector2> _touches = new();
    private Camera2D? _camera;
    private float _cellSize = 48f;
    private bool _mousePressed;
    private bool _mouseDragging;
    private Vector2 _mouseStart;
    private int _primaryTouch = -1;
    private Vector2 _touchStart;
    private bool _touchDragging;
    private float _lastPinchDistance = -1f;

    public override void _Ready()
    {
        SetProcessUnhandledInput(true);
    }

    public void Bind(Camera2D camera, float cellSize)
    {
        _camera = camera;
        _cellSize = cellSize;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_camera is null)
        {
            return;
        }

        switch (@event)
        {
            case InputEventMouseButton mouse:
                HandleMouseButton(mouse);
                break;

            case InputEventMouseMotion motion when _mousePressed:
                if (motion.Position.DistanceTo(_mouseStart) > DragThreshold)
                {
                    _mouseDragging = true;
                }

                if (_mouseDragging)
                {
                    EmitSignal(SignalName.DragDelta, motion.Relative);
                }

                break;

            case InputEventScreenTouch touch:
                HandleTouch(touch);
                break;

            case InputEventScreenDrag drag:
                HandleTouchDrag(drag);
                break;
        }
    }

    private void HandleMouseButton(InputEventMouseButton mouse)
    {
        if (mouse.ButtonIndex == MouseButton.WheelUp && mouse.Pressed)
        {
            EmitSignal(SignalName.ZoomAt, mouse.Position, 1.1f);
            return;
        }

        if (mouse.ButtonIndex == MouseButton.WheelDown && mouse.Pressed)
        {
            EmitSignal(SignalName.ZoomAt, mouse.Position, 0.9f);
            return;
        }

        if (mouse.ButtonIndex != MouseButton.Left)
        {
            return;
        }

        if (mouse.Pressed)
        {
            _mousePressed = true;
            _mouseDragging = false;
            _mouseStart = mouse.Position;
            return;
        }

        if (!_mousePressed)
        {
            return;
        }

        _mousePressed = false;
        if (!_mouseDragging)
        {
            EmitCell(mouse.Position);
        }
    }

    private void HandleTouch(InputEventScreenTouch touch)
    {
        if (touch.Pressed)
        {
            _touches[touch.Index] = touch.Position;
            if (_touches.Count == 1)
            {
                _primaryTouch = touch.Index;
                _touchStart = touch.Position;
                _touchDragging = false;
            }

            if (_touches.Count == 2)
            {
                _lastPinchDistance = PinchDistance();
            }

            return;
        }

        bool tap = touch.Index == _primaryTouch && !_touchDragging && _touches.Count == 1;
        _touches.Remove(touch.Index);
        if (touch.Index == _primaryTouch)
        {
            _primaryTouch = -1;
        }

        _lastPinchDistance = -1f;
        if (tap)
        {
            EmitCell(touch.Position);
        }
    }

    private void HandleTouchDrag(InputEventScreenDrag drag)
    {
        if (!_touches.ContainsKey(drag.Index))
        {
            return;
        }

        _touches[drag.Index] = drag.Position;
        if (_touches.Count == 2)
        {
            float distance = PinchDistance();
            if (_lastPinchDistance > 0f && distance > 0f)
            {
                EmitSignal(SignalName.ZoomAt, PinchMidpoint(), distance / _lastPinchDistance);
            }

            _lastPinchDistance = distance;
            return;
        }

        if (drag.Index != _primaryTouch)
        {
            return;
        }

        if (drag.Position.DistanceTo(_touchStart) > DragThreshold)
        {
            _touchDragging = true;
        }

        if (_touchDragging)
        {
            EmitSignal(SignalName.DragDelta, drag.Relative);
        }
    }

    private void EmitCell(Vector2 screenPosition)
    {
        if (_camera is null)
        {
            return;
        }

        Vector2 world = _camera.GetCanvasTransform().AffineInverse() * screenPosition;
        EmitSignal(SignalName.CellPicked, Mathf.FloorToInt(world.X / _cellSize), Mathf.FloorToInt(world.Y / _cellSize));
    }

    private float PinchDistance()
    {
        var points = new List<Vector2>(_touches.Values);
        return points.Count >= 2 ? points[0].DistanceTo(points[1]) : -1f;
    }

    private Vector2 PinchMidpoint()
    {
        var points = new List<Vector2>(_touches.Values);
        return points.Count >= 2 ? (points[0] + points[1]) * 0.5f : Vector2.Zero;
    }
}
