using Funfun.Game.Assets;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 单栋建筑：贴图底边对齐占地底边，头顶可选一条加工进度条。
/// 风车塔身与叶片分开绘制，叶片绕枢轴恒速旋转；有烟囱的建筑定时冒烟。
/// </summary>
public partial class BuildingView : Node2D
{
    private const float BladeSpeed = 1.1f;
    private const float SmokeMinInterval = 2f;
    private const float SmokeMaxInterval = 3f;
    private const float ShadowTextureRadius = 16f;

    private Sprite2D _sprite = null!;
    private Sprite2D _shadow = null!;
    private Sprite2D? _ao;
    private float _shadowStrength = 0.55f;
    private ProgressBar _progress = null!;
    private SelectionCorners? _corners;
    private Sprite2D? _tower;
    private Sprite2D? _blades;
    private int _widthCells;
    private int _heightCells;
    private float _cellSize;
    private bool _selected;
    private readonly RandomNumberGenerator _rng = new();
    private float _width;
    private float _height;
    private float _smokeTimer;
    private Vector2 _smokeOrigin;
    private bool _smokeEnabled;

    public bool IsAnimated => _blades is { Visible: true } || _smokeEnabled;

    /// <summary>当前遮挡淡出不透明度；BuildingLayerView 每帧插值。</summary>
    public float OcclusionAlpha { get; private set; } = 1f;

    /// <summary>建筑落地点（脚底）的世界 Y；角色脚底更低时视为站在建筑前面。</summary>
    public float FeetY => GlobalPosition.Y;

    /// <summary>建筑可见主体的世界矩形；风车用塔身，普通建筑用主贴图。</summary>
    public Rect2 CanopyWorldRect
    {
        get
        {
            Sprite2D? sprite = _sprite is { Visible: true } ? _sprite : _tower;
            if (sprite?.Texture is null)
            {
                return new Rect2(GlobalPosition, Vector2.Zero);
            }

            Vector2 size = sprite.Texture.GetSize() * sprite.Scale;
            return new Rect2(GlobalPosition + sprite.Position, size);
        }
    }

    public override void _Ready()
    {
        _sprite = GetNode<Sprite2D>("Sprite");
        _progress = GetNode<ProgressBar>("Progress");
        _sprite.Centered = false;
        _progress.Visible = false;
        _progress.ShowPercentage = false;
        _progress.AddThemeStyleboxOverride("background", MakeBar(new Color(0.15f, 0.12f, 0.1f, 0.8f)));
        _progress.AddThemeStyleboxOverride("fill", MakeBar(new Color(1f, 0.78f, 0.3f)));

        // 建筑脚下一层柔和椭圆影，ZIndex=-1 保证在贴图与进度条下面。
        _shadow = new Sprite2D
        {
            Texture = ResourceCatalog.Instance.EntityShadow,
            Centered = true,
            Position = new Vector2(0f, -2f),
            ZIndex = -1,
        };
        AddChild(_shadow);
        _ao = new Sprite2D
        {
            Texture = ResourceCatalog.Instance.EntityShadow,
            Centered = true,
            Position = new Vector2(0f, -1f),
            ZIndex = -1,
        };
        AddChild(_ao);
        UpdateShadow();
    }

    /// <summary>
    /// 贴图已裁到内容区域、按统一比例尺缩放；节点原点就是建筑落地点。
    /// 占地宽高用于选中框，与实际可点击矩形保持同一份内容数据。
    /// </summary>
    public void Configure(
        Texture2D texture,
        string buildingId,
        int widthCells,
        int heightCells,
        float cellSize)
    {
        _widthCells = widthCells;
        _heightCells = heightCells;
        _cellSize = cellSize;
        _selected = false;
        SetOcclusionAlpha(1f);
        UpdateShadow();
        ConfigureHighlight();
        float scale = WorldMetrics.Scale;
        _width = texture.GetWidth() * scale;
        _height = texture.GetHeight() * scale;
        _sprite.Texture = texture;
        _sprite.Scale = new Vector2(scale, scale);
        _sprite.Position = new Vector2(-_width * 0.5f, -_height);
        _progress.Position = new Vector2(-_width * 0.5f, -_height - 28f);
        _progress.Size = new Vector2(_width, 16f);

        bool windmill = buildingId == "workshop";
        _sprite.Visible = !windmill;
        if (windmill)
        {
            ConfigureWindmill(scale);
        }
        else
        {
            SetWindmillVisible(false);
        }

        _smokeEnabled = windmill || buildingId == "house_a" || buildingId == "house_b";
        if (_smokeEnabled)
        {
            // 不同建筑用不同随机序列，烟囱不会整齐划一地同时冒烟。
            _rng.Seed = (ulong)(buildingId.GetHashCode() & 0x7FFFFFFF) + 1UL;
            _smokeOrigin = windmill
                ? new Vector2(0f, -_height + 26f)
                : new Vector2(0f, -_height + 12f);
            // 进场景先冒一口，截图和首屏能直接看到烟；之后按 2–3 秒节奏。
            _smokeTimer = 0.2f;
        }

        SetProcess(IsAnimated);
    }

    /// <summary>选中框沿多格占地描边；节点原点是占地底边中点。</summary>
    private void ConfigureHighlight()
    {
        if (_corners is null)
        {
            _corners = new SelectionCorners();
            AddChild(_corners);
        }

        float halfWidth = _widthCells * _cellSize * 0.5f;
        float height = _heightCells * _cellSize;
        _corners.Configure(
            new Rect2(-halfWidth + 2f, -height + 2f, halfWidth * 2f - 4f, height - 4f),
            18f,
            new Color(1f, 0.86f, 0.25f));
        _corners.SetSelected(_selected, animated: false);
    }

    public void SetSelected(bool selected)
    {
        _selected = selected;
        _corners?.SetSelected(selected);
    }

    /// <summary>遮挡淡出：只改主体贴图 alpha，阴影/进度条/选中框保持清晰。</summary>
    public void SetOcclusionAlpha(float alpha)
    {
        alpha = Mathf.Clamp(alpha, 0f, 1f);
        OcclusionAlpha = alpha;
        Color modulate = new(1f, 1f, 1f, alpha);
        if (_sprite is not null)
        {
            _sprite.Modulate = modulate;
        }

        if (_tower is not null)
        {
            _tower.Modulate = modulate;
        }

        if (_blades is not null)
        {
            _blades.Modulate = modulate;
        }
    }

    private void ConfigureWindmill(float scale)
    {
        if (_tower is null)
        {
            _tower = new Sprite2D { Centered = false, ZIndex = 1 };
            AddChild(_tower);
        }

        if (_blades is null)
        {
            _blades = new Sprite2D { Centered = true, ZIndex = 2 };
            AddChild(_blades);
        }

        ResourceCatalog assets = ResourceCatalog.Instance;
        float towerWidth = 43f * scale;
        float towerHeight = 111f * scale;
        _tower.Texture = assets.WindmillTower;
        _tower.Scale = new Vector2(scale, scale);
        _tower.Position = new Vector2(-towerWidth * 0.5f, -towerHeight);
        _tower.Visible = true;

        // 叶片枢轴在 54×54 叶片图中心；相对塔身左上角偏移取自源图内容包围盒。
        _blades.Texture = assets.WindmillBlades;
        _blades.Scale = new Vector2(scale, scale);
        _blades.Position = _tower.Position + new Vector2(22f * scale, 20f * scale);
        _blades.Rotation = 0f;
        _blades.Visible = true;
    }

    private void SetWindmillVisible(bool visible)
    {
        if (_tower is not null)
        {
            _tower.Visible = visible;
        }

        if (_blades is not null)
        {
            _blades.Visible = visible;
        }
    }

    /// <summary>按占地宽度铺椭圆影；世界层统一调节浓度（夜晚变淡）。</summary>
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

        float radiusX = Mathf.Max(10f, _widthCells * _cellSize * 0.46f);
        float radiusY = Mathf.Max(6f, _cellSize * 0.16f);
        _shadow.Scale = new Vector2(radiusX / ShadowTextureRadius, radiusY / ShadowTextureRadius);
        _shadow.Modulate = new Color(0.07f, 0.10f, 0.06f, _shadowStrength);

        if (_ao is not null)
        {
            // 接触 AO：更小更深，压在建筑落地点。
            _ao.Scale = new Vector2(
                Mathf.Max(6f, radiusX * 0.45f) / ShadowTextureRadius,
                Mathf.Max(3f, radiusY * 0.55f) / ShadowTextureRadius);
            _ao.Modulate = new Color(0.05f, 0.07f, 0.04f, _shadowStrength * 0.55f);
        }
    }

    public void SetProduction(float fraction, bool visible)
    {
        _progress.Visible = visible;
        if (visible)
        {
            _progress.Value = Mathf.Clamp(fraction, 0f, 1f) * 100f;
        }
    }

    public override void _Process(double delta)
    {
        float step = (float)delta;
        if (_blades is { Visible: true })
        {
            _blades.Rotation += BladeSpeed * step;
        }

        if (!_smokeEnabled)
        {
            return;
        }

        _smokeTimer -= step;
        if (_smokeTimer <= 0f)
        {
            SpawnSmoke();
            _smokeTimer = _rng.RandfRange(SmokeMinInterval, SmokeMaxInterval);
        }
    }

    private void SpawnSmoke()
    {
        var puff = new Sprite2D
        {
            Texture = ResourceCatalog.Instance.SmokePuff,
            Position = _smokeOrigin,
            Scale = new Vector2(0.7f, 0.7f),
            Modulate = new Color(0.86f, 0.86f, 0.92f, 0.55f),
            ZIndex = 3,
        };
        AddChild(puff);

        Tween tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(puff, "position", _smokeOrigin + new Vector2(12f, -52f), 1.6f);
        tween.TweenProperty(puff, "scale", new Vector2(2.4f, 2.4f), 1.6f);
        tween.TweenProperty(puff, "modulate:a", 0f, 1.6f);
        tween.Chain().TweenCallback(Callable.From(puff.QueueFree));
    }

    private static StyleBoxFlat MakeBar(Color color)
    {
        return new StyleBoxFlat
        {
            BgColor = color,
            AntiAliasing = false,
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4,
        };
    }
}
