using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 世界层轻 vignette：中心透明、四角压暗，只做画面聚焦，不改任何世界状态。
/// 运行时生成 256×256 径向渐变，按屏幕拉伸；不吃图集、不参与 UI 命中。
/// </summary>
public partial class ScreenVignette : CanvasLayer
{
    public override void _Ready()
    {
        Layer = 4;
        var gradient = new Gradient();
        gradient.Colors = new[]
        {
            new Color(0.094f, 0.078f, 0.145f, 0f),
            new Color(0.094f, 0.078f, 0.145f, 0f),
            new Color(0.094f, 0.078f, 0.145f, 0.30f),
        };
        gradient.Offsets = new[] { 0f, 0.58f, 1f };

        var texture = new GradientTexture2D
        {
            Gradient = gradient,
            Width = 256,
            Height = 256,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(0.5f, 0f),
        };

        var rect = new TextureRect
        {
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        rect.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(rect);

        // 地面再压一层很轻的上下明暗：底部略深、顶部略浅，给世界一点纵深。
        var ground = new Gradient();
        ground.Colors = new[]
        {
            new Color(1f, 1f, 1f, 0f),
            new Color(0.094f, 0.078f, 0.145f, 0.10f),
        };
        ground.Offsets = new[] { 0f, 1f };
        var groundTexture = new GradientTexture2D
        {
            Gradient = ground,
            Width = 4,
            Height = 256,
            Fill = GradientTexture2D.FillEnum.Linear,
            FillFrom = new Vector2(0f, 0f),
            FillTo = new Vector2(0f, 1f),
        };
        var groundRect = new TextureRect
        {
            Texture = groundTexture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        groundRect.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(groundRect);
    }
}
