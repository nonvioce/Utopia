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
    public delegate void EntityPickedEventHandler(int entityId, int kind);

    /// <summary>鼠标移动到的世界格；建造放置只拿它更新预览，不触发命令。</summary>
    [Signal]
    public delegate void CellHoveredEventHandler(int x, int y);

    [Signal]
    public delegate void DragDeltaEventHandler(Vector2 delta);

    [Signal]
    public delegate void ZoomAtEventHandler(Vector2 screenPosition, float factor);

    /// <summary>右键没有拖拽时发出；用于保留「右键退出建造放置」。</summary>
    [Signal]
    public delegate void RightClickedEventHandler();

    private const float DragThreshold = 8f;

    private readonly Dictionary<int, Vector2> _touches = new();
    private Camera2D? _camera;
    private Func<int, int, WorldPick>? _pickSource;
    private float _cellSize = 48f;
    private bool _mousePressed;
    private bool _mouseDragging;
    private Vector2 _mouseStart;
    private bool _rightPressed;
    private bool _rightDragging;
    private Vector2 _rightStart;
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

    /// <summary>
    /// 注入「格 → 实体」命中查询（由 WorldRoot 提供）。输入层只拿结果，
    /// 不依赖 WorldRoot 的节点结构，也不参与任何规则判断。
    /// </summary>
    public void BindPickSource(Func<int, int, WorldPick> source) => _pickSource = source;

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

            case InputEventMouseMotion motion when _rightPressed:
                if (motion.Position.DistanceTo(_rightStart) > DragThreshold)
                {
                    _rightDragging = true;
                }

                if (_rightDragging)
                {
                    EmitSignal(SignalName.DragDelta, motion.Relative);
                }

                break;

            case InputEventMouseMotion motion:
                // 没有按键拖拽时只报告悬停格；相机拖动过程中不发，避免预览乱跳。
                EmitHover(motion.Position);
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

        if (mouse.ButtonIndex == MouseButton.Right)
        {
            HandleRightButton(mouse);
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

    /// <summary>
    /// 右键：按住拖动平移，未拖动的点击单独发 RightClicked。
    /// 与左键一样只在超过 DragThreshold 后才算拖拽，避免退出建造时误判。
    /// </summary>
    private void HandleRightButton(InputEventMouseButton mouse)
    {
        if (mouse.Pressed)
        {
            _rightPressed = true;
            _rightDragging = false;
            _rightStart = mouse.Position;
            return;
        }

        if (!_rightPressed)
        {
            return;
        }

        _rightPressed = false;
        if (!_rightDragging)
        {
            EmitSignal(SignalName.RightClicked);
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

    /// <summary>
    /// 按格拾取并发出结果。公开给 smoke/演示直接复用同一命中链路，
    /// 避免测试自己复制一套「哪格有建筑」的规则。
    /// </summary>
    public void PickCell(int x, int y)
    {
        EmitSignal(SignalName.CellPicked, x, y);
        WorldPick pick = _pickSource?.Invoke(x, y) ?? WorldPick.None;
        EmitSignal(SignalName.EntityPicked, pick.EntityId, (int)pick.Kind);
    }

    private void EmitCell(Vector2 screenPosition)
    {
        if (_camera is null)
        {
            return;
        }

        Vector2 world = _camera.GetCanvasTransform().AffineInverse() * screenPosition;
        PickCell(Mathf.FloorToInt(world.X / _cellSize), Mathf.FloorToInt(world.Y / _cellSize));
    }

    private void EmitHover(Vector2 screenPosition)
    {
        if (_camera is null)
        {
            return;
        }

        Vector2 world = _camera.GetCanvasTransform().AffineInverse() * screenPosition;
        EmitSignal(
            SignalName.CellHovered,
            Mathf.FloorToInt(world.X / _cellSize),
            Mathf.FloorToInt(world.Y / _cellSize));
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
