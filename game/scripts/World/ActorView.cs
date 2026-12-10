using Funfun.Game.Assets;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 通用 actor 节点：脚底对齐节点原点，显示位置向逻辑目标平滑插值。
/// 工人/游客用行走帧，动物用静止帧；节点本身不参与任何规则判断。
/// </summary>
public partial class ActorView : Node2D
{
    private const float WalkFps = 8f;
    private const float MoveSpeed = 340f;

    private Sprite2D _sprite = null!;
    private Texture2D? _sheet;
    private Vector2I _frameSize = new(64, 64);
    private int _baselinePx = 41;
    private int _walkRow;
    private int _frameCount = 6;
    private int _frame;
    private float _frameTimer;
    private bool _animate;
    private float _scale = WorldMetrics.Scale;
    private Vector2 _target;
    private bool _hasTarget;

    public bool IsMoving => Position.DistanceTo(_target) > 0.5f;

    public override void _Ready()
    {
        _sprite = GetNode<Sprite2D>("Sprite");
        _sprite.Centered = false;
    }

    /// <summary>
    /// 配置一张角色图集；walkRow 为行走动画所在行，frameCount 为列数，
    /// baselinePx 是帧内「脚底」到帧顶的源图像素（帧有透明留白，不能按帧高对齐）。
    /// </summary>
    public void Configure(
        Texture2D sheet,
        Vector2I frameSize,
        int baselinePx,
        int walkRow,
        int frameCount,
        float scale,
        bool animate)
    {
        _sheet = sheet;
        _frameSize = frameSize;
        _baselinePx = baselinePx;
        _walkRow = walkRow;
        _frameCount = Mathf.Max(1, frameCount);
        _scale = scale;
        _animate = animate;
        _frame = 0;
        ApplyFrame(0);
    }

    /// <summary>设置逻辑目标位置；instant=true 时直接落位，用于绑定首帧。</summary>
    public void SetTarget(Vector2 target, bool instant = false)
    {
        _hasTarget = true;
        if (instant)
        {
            _target = target;
            Position = target;
            return;
        }

        if (target.DistanceTo(_target) > 0.5f)
        {
            if (target.X < _target.X - 0.1f)
            {
                _sprite.FlipH = true;
            }
            else if (target.X > _target.X + 0.1f)
            {
                _sprite.FlipH = false;
            }
        }

        _target = target;
    }

    public void SetTint(Color color) => _sprite.Modulate = color;

    public override void _Process(double delta)
    {
        if (!_hasTarget)
        {
            return;
        }

        Vector2 offset = _target - Position;
        if (offset.LengthSquared() <= 1f)
        {
            if (Position != _target)
            {
                Position = _target;
            }

            if (_animate && _frame != 0)
            {
                ApplyFrame(0);
            }

            return;
        }

        float step = MoveSpeed * (float)delta;
        Position = Position.MoveToward(_target, step);

        if (_animate)
        {
            _frameTimer += (float)delta * WalkFps;
            if (_frameTimer >= 1f)
            {
                _frameTimer -= 1f;
                ApplyFrame((_frame + 1) % _frameCount);
            }
        }
    }

    private void ApplyFrame(int frame)
    {
        if (_sheet is null)
        {
            return;
        }

        _frame = frame;
        _sprite.Texture = new AtlasTexture
        {
            Atlas = _sheet,
            Region = new Rect2(
                frame * _frameSize.X,
                _walkRow * _frameSize.Y,
                _frameSize.X,
                _frameSize.Y),
        };
        _sprite.Scale = new Vector2(_scale, _scale);
        _sprite.Position = new Vector2(-_frameSize.X * _scale * 0.5f, -_baselinePx * _scale);
    }
}
