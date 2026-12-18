using Funfun.Game.Assets;
using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 通用 actor 节点：脚底对齐节点原点，显示位置向逻辑目标平滑插值。
/// 工人/游客用行走帧，动物用待机帧；节点本身不参与任何规则判断。
/// 脚下阴影是子精灵，选中用四角框（SelectionCorners），不画整圈描边。
/// </summary>
public partial class ActorView : Node2D
{
    private const float WalkFps = 8f;
    private const float MoveSpeed = 340f;

    private const float ShadowTextureRadius = 16f;

    private Sprite2D _sprite = null!;
    private Sprite2D _shadow = null!;
    private SelectionCorners? _selection;
    private ProductBubble? _productBubble;
    private float _shadowStrength = 0.55f;
    private Texture2D? _sheet;
    private Vector2I _frameSize = new(64, 64);
    private int _baselinePx = 41;
    private int _walkRow;
    private int _frameCount = 6;
    private int _frameStep = 1;
    private int _frame;
    private float _frameTimer;
    private bool _walkAnimated;
    private bool _idleAnimated;
    private int _idleRow;
    private int _idleFrameCount = 1;
    private int _idleFrame;
    private float _idleTimer;
    private float _idleMinInterval = 1.2f;
    private float _idleMaxInterval = 2.6f;
    private readonly RandomNumberGenerator _rng = new();
    private int _currentRow = -1;
    private float _scale = WorldMetrics.Scale;
    private float _shadowRadiusX = 14f;
    private float _shadowRadiusY = 5f;
    private Vector2 _target;
    private bool _hasTarget;
    private bool _selected;
    private float _occlusionAlpha = 1f;
    private float _occlusionTarget = 1f;

    public bool IsMoving => _hasTarget && Position.DistanceTo(_target) > 0.5f;

    /// <summary>遮挡淡出的目标值；采集树探针读取。</summary>
    public float OcclusionTarget => _occlusionTarget;

    /// <summary>脚底世界 Y：遮挡探针判断角色是否在树后。</summary>
    public float FeetY => Position.Y;

    /// <summary>头顶产出气泡是否正在显示；smoke 只读断言。</summary>
    public bool BubbleVisible => _productBubble is { Active: true };

    /// <summary>气泡内产品图标是否已就绪；smoke 只读断言。</summary>
    public bool BubbleHasIcon => _productBubble is { Active: true, HasIcon: true };

    /// <summary>当前贴图在世界中的矩形（脚底对齐后的实际绘制范围）。</summary>
    public Rect2 SpriteWorldRect
    {
        get
        {
            if (_sprite?.Texture is null)
            {
                return new Rect2(Position, Vector2.Zero);
            }

            Vector2 size = _sprite.Texture.GetSize() * _sprite.Scale;
            return new Rect2(Position + _sprite.Position, size);
        }
    }

    public override void _Ready()
    {
        _sprite = GetNode<Sprite2D>("Sprite");
        _sprite.Centered = false;
        // 阴影是节点子项，跟着 ActorView.Position 移动；ZIndex=-1 画在角色贴图下面。
        _shadow = new Sprite2D
        {
            Texture = ResourceCatalog.Instance.EntityShadow,
            Centered = true,
            Position = new Vector2(0f, -2f),
            ZIndex = -1,
        };
        AddChild(_shadow);
        _selection = new SelectionCorners();
        AddChild(_selection);
        UpdateShadow();
    }

    /// <summary>世界层统一调阴影浓度：白天清晰，夜晚随 CanvasModulate 一起变淡。</summary>
    public void SetShadowStrength(float strength)
    {
        _shadowStrength = Mathf.Clamp(strength, 0f, 1f);
        UpdateShadow();
    }

    private void UpdateShadow()
    {
        if (_shadow is null)
        {
            return;
        }

        _shadow.Scale = new Vector2(_shadowRadiusX / ShadowTextureRadius, _shadowRadiusY / ShadowTextureRadius);
        _shadow.Modulate = new Color(0.07f, 0.10f, 0.06f, _shadowStrength);

        // 脚下四角选中框：宽度跟阴影半径走，高度收在脚踝附近，不画整圈。
        float halfWidth = _shadowRadiusX + 9f;
        _selection?.Configure(
            new Rect2(-halfWidth, -16f, halfWidth * 2f, 20f),
            9f,
            new Color(1f, 0.86f, 0.25f));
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
        bool animate,
        int frameStride = 1)
    {
        ConfigureBase(sheet, frameSize, baselinePx, scale);
        _walkRow = walkRow;
        _frameCount = Mathf.Max(1, frameCount);
        _frameStep = Mathf.Max(1, frameStride);
        _walkAnimated = animate;
        _idleAnimated = false;
        _idleFrameCount = 1;
        _idleFrame = 0;
        _frame = 0;
        _frameTimer = 0f;
        _shadowRadiusX = 14f;
        _shadowRadiusY = 5f;
        UpdateShadow();
        ApplyFrameAt(_walkRow, 0);
        QueueRedraw();
    }

    /// <summary>
    /// 配置待机动画：不动时按随机间隔在 idleRow 的前 idleFrameCount 帧之间切换，
    /// 用在动物呼吸/吃草。随机数只存在节点内，不参与模拟层逻辑。
    /// </summary>
    public void ConfigureIdle(
        Texture2D sheet,
        Vector2I frameSize,
        int baselinePx,
        int idleRow,
        int idleFrameCount,
        float scale,
        float minInterval,
        float maxInterval,
        float shadowRadiusX,
        float shadowRadiusY,
        int seed)
    {
        ConfigureBase(sheet, frameSize, baselinePx, scale);
        _walkAnimated = false;
        _idleAnimated = true;
        _idleRow = idleRow;
        _idleFrameCount = Mathf.Max(1, idleFrameCount);
        _idleFrame = 0;
        _idleMinInterval = Mathf.Max(0.1f, minInterval);
        _idleMaxInterval = Mathf.Max(_idleMinInterval, maxInterval);
        _rng.Seed = (ulong)seed + 1UL;
        _idleTimer = NextIdleInterval();
        _shadowRadiusX = shadowRadiusX;
        _shadowRadiusY = shadowRadiusY;
        UpdateShadow();
        ApplyFrameAt(_idleRow, 0);
        QueueRedraw();
    }

    /// <summary>
    /// 配置一张已裁好的静态贴图（树/岩石这类单帧装饰）。不走图集帧计算，
    /// 贴图本身可以是 AtlasTexture；脚底对齐与阴影仍由统一节点负责。
    /// </summary>
    public void ConfigureStatic(
        Texture2D texture,
        int baselinePx,
        float scale,
        float shadowRadiusX,
        float shadowRadiusY)
    {
        _sheet = null;
        _walkAnimated = false;
        _idleAnimated = false;
        _frame = 0;
        _currentRow = 0;
        _sprite.Texture = texture;
        _sprite.Scale = new Vector2(scale, scale);
        _sprite.Position = new Vector2(-texture.GetWidth() * scale * 0.5f, -baselinePx * scale);
        _shadowRadiusX = shadowRadiusX;
        _shadowRadiusY = shadowRadiusY;
        UpdateShadow();
        QueueRedraw();
    }

    private void ConfigureBase(Texture2D sheet, Vector2I frameSize, int baselinePx, float scale)
    {
        _sheet = sheet;
        _frameSize = frameSize;
        _baselinePx = baselinePx;
        _scale = scale;
        _currentRow = -1;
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

    /// <summary>遮挡淡出目标：只给采集树这类高物件用，角色本体不调用。</summary>
    public void SetOcclusionTarget(float alpha)
    {
        _occlusionTarget = Mathf.Clamp(alpha, 0f, 1f);
    }

    /// <summary>选中反馈：脚底四角框淡入淡出，只改表现，不碰模拟状态。</summary>
    public void SetSelected(bool selected)
    {
        if (_selected == selected)
        {
            return;
        }

        _selected = selected;
        _selection?.SetSelected(selected);
    }

    /// <summary>
    /// 头顶产出图标气泡 0.8s；气泡节点常驻复用，首次使用时创建。
    /// 减少动效开启时直接返回，不创建节点。
    /// </summary>
    public bool ShowProductBubble(Texture2D icon)
    {
        if (UiMotion.ReducedMotion)
        {
            return false;
        }

        if (_productBubble is null)
        {
            _productBubble = new ProductBubble { Name = "ProductBubble" };
            AddChild(_productBubble);
        }

        _productBubble.Show(icon, new Vector2(0f, _sprite.Position.Y - 34f));
        return true;
    }

    public void AdvanceProductBubble(float delta) => _productBubble?.Advance(delta);

    /// <summary>对象池回收/读档重建时立即收掉气泡，避免残留引用。</summary>
    public void ResetProductBubble() => _productBubble?.HideBubble();

    public override void _Process(double delta)
    {
        // 遮挡淡出与行走插值互不干扰：先平滑 alpha，再处理移动。
        if (!Mathf.IsEqualApprox(_occlusionAlpha, _occlusionTarget))
        {
            _occlusionAlpha = Mathf.MoveToward(_occlusionAlpha, _occlusionTarget, 5f * (float)delta);
            _sprite.Modulate = new Color(1f, 1f, 1f, _occlusionAlpha);
        }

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

            UpdateIdle((float)delta);
            return;
        }

        float step = MoveSpeed * (float)delta;
        Position = Position.MoveToward(_target, step);

        if (!_walkAnimated)
        {
            return;
        }

        if (_currentRow != _walkRow)
        {
            ApplyFrame(_frame);
        }

        _frameTimer += (float)delta * WalkFps;
        if (_frameTimer >= 1f)
        {
            _frameTimer -= 1f;
            ApplyFrame((_frame + _frameStep) % _frameCount);
        }
    }

    private void UpdateIdle(float delta)
    {
        if (!_idleAnimated)
        {
            if (_walkAnimated && (_currentRow != _walkRow || _frame != 0))
            {
                ApplyFrame(0);
            }

            return;
        }

        _idleTimer -= delta;
        if (_idleTimer > 0f)
        {
            return;
        }

        _idleFrame = (_idleFrame + 1) % _idleFrameCount;
        ApplyFrameAt(_idleRow, _idleFrame);
        _idleTimer = NextIdleInterval();
    }

    private float NextIdleInterval() => _rng.RandfRange(_idleMinInterval, _idleMaxInterval);

    private void ApplyFrame(int frame)
    {
        _frame = frame;
        ApplyFrameAt(_walkRow, frame);
    }

    private void ApplyFrameAt(int row, int frame)
    {
        if (_sheet is null)
        {
            return;
        }

        _currentRow = row;
        _sprite.Texture = new AtlasTexture
        {
            Atlas = _sheet,
            Region = new Rect2(
                frame * _frameSize.X,
                row * _frameSize.Y,
                _frameSize.X,
                _frameSize.Y),
        };
        _sprite.Scale = new Vector2(_scale, _scale);
        _sprite.Position = new Vector2(-_frameSize.X * _scale * 0.5f, -_baselinePx * _scale);
    }

}
