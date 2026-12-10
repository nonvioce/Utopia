using Godot;

namespace Funfun.Game.World;

/// <summary>单栋建筑：贴图底边对齐占地底边，头顶可选一条加工进度条。</summary>
public partial class BuildingView : Node2D
{
    private Sprite2D _sprite = null!;
    private ProgressBar _progress = null!;
    private float _width;

    public override void _Ready()
    {
        _sprite = GetNode<Sprite2D>("Sprite");
        _progress = GetNode<ProgressBar>("Progress");
        _sprite.Centered = false;
        _progress.Visible = false;
        _progress.ShowPercentage = false;
        _progress.AddThemeStyleboxOverride("background", MakeBar(new Color(0.15f, 0.12f, 0.1f, 0.8f)));
        _progress.AddThemeStyleboxOverride("fill", MakeBar(new Color(1f, 0.78f, 0.3f)));
    }

    public void Configure(Texture2D texture, float cellSize, int widthCells)
    {
        float scale = widthCells * cellSize / Mathf.Max(1f, texture.GetWidth());
        float width = texture.GetWidth() * scale;
        float height = texture.GetHeight() * scale;
        _sprite.Texture = texture;
        _sprite.Scale = new Vector2(scale, scale);
        _sprite.Position = new Vector2(-width * 0.5f, -height);
        _width = width;
        _progress.Position = new Vector2(-_width * 0.5f, -height - 28f);
        _progress.Size = new Vector2(_width, 16f);
    }

    public void SetProduction(float fraction, bool visible)
    {
        _progress.Visible = visible;
        if (visible)
        {
            _progress.Value = Mathf.Clamp(fraction, 0f, 1f) * 100f;
        }
    }

    private static StyleBoxFlat MakeBar(Color color)
    {
        return new StyleBoxFlat
        {
            BgColor = color,
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4,
        };
    }
}
