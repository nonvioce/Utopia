using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 动物头顶的产出图标气泡：固定 0.8s 生命周期，0–0.12s 弹入、0.62s 起淡出。
/// 由 ActorView 复用，不参与拾取、不读 ECS、不写模拟状态。
/// </summary>
public partial class ProductBubble : Node2D
{
    public const float DurationSeconds = 0.8f;
    public const float PopSeconds = 0.12f;
    public const float FadeStartSeconds = 0.62f;
    public const float BubbleSize = 44f;
    public const float IconScale = 2f;

    private const float Border = 3f;
    private const float Half = BubbleSize * 0.5f;

    private static readonly Color BorderColor = new(0.247f, 0.157f, 0.196f);
    private static readonly Color FillColor = new(1f, 0.957f, 0.722f);

    private Sprite2D? _icon;
    private Vector2 _anchor;
    private float _age;
    private bool _active;

    public bool Active => _active;

    public float Age => _age;

    public bool HasIcon => _icon?.Texture is not null;

    public void Show(Texture2D icon, Vector2 anchor)
    {
        if (_icon is null)
        {
            ZIndex = 6;
            _icon = new Sprite2D
            {
                Name = "Icon",
                Centered = true,
                TextureFilter = TextureFilterEnum.Nearest,
            };
            AddChild(_icon);
        }

        _icon.Texture = icon;
        _icon.Scale = new Vector2(IconScale, IconScale);
        _anchor = anchor;
        _age = 0f;
        _active = true;
        Visible = true;
        Apply();
        QueueRedraw();
    }

    public void Advance(float delta)
    {
        if (!_active)
        {
            return;
        }

        _age += delta;
        if (_age >= DurationSeconds)
        {
            HideBubble();
            return;
        }

        Apply();
    }

    /// <summary>立即隐藏并释放图标引用；对象池回收/重绑时调用。</summary>
    public void HideBubble()
    {
        _active = false;
        _age = 0f;
        Visible = false;
        Modulate = Colors.White;
        Scale = Vector2.One;
        Position = _anchor;
        if (_icon is not null)
        {
            _icon.Texture = null;
        }
    }

    private void Apply()
    {
        float pop = Mathf.Clamp(_age / PopSeconds, 0f, 1f);
        float scale = pop < 0.5f
            ? Mathf.Lerp(0.72f, 1.08f, pop * 2f)
            : Mathf.Lerp(1.08f, 1f, (pop - 0.5f) * 2f);
        Scale = new Vector2(scale, scale);
        Position = _anchor + new Vector2(0f, -6f * (1f - pop));

        float alpha = _age <= FadeStartSeconds
            ? 1f
            : Mathf.Clamp((DurationSeconds - _age) / (DurationSeconds - FadeStartSeconds), 0f, 1f);
        Modulate = new Color(1f, 1f, 1f, alpha);
    }

    public override void _Draw()
    {
        // 尾巴（先画外层墨边，再画内部暖白填充）
        DrawColoredPolygon(
            new[]
            {
                new Vector2(-10f, Half - 2f),
                new Vector2(10f, Half - 2f),
                new Vector2(0f, Half + 11f),
            },
            BorderColor);
        DrawColoredPolygon(
            new[]
            {
                new Vector2(-6f, Half - 2f),
                new Vector2(6f, Half - 2f),
                new Vector2(0f, Half + 6f),
            },
            FillColor);

        // 气泡主体：墨色外框 + 暖白内底，整数像素尺寸
        DrawRect(new Rect2(-Half, -Half, BubbleSize, BubbleSize), BorderColor);
        float inner = BubbleSize - Border * 2f;
        DrawRect(new Rect2(-Half + Border, -Half + Border, inner, inner), FillColor);
    }
}
