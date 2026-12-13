using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 选中地块的世界层标签：一行只读文案 + Chip 语义底。挂在 HUD 的屏幕空间 overlay 上，
/// 由 Hud 每帧做一次世界→屏幕投影；自身不拾取、不查 ECS、不写模拟状态。
/// 文案只读 <see cref="PlotInfo"/> 已算好的字段，表现层不推算阶段/成熟。
/// </summary>
public partial class PlotTag : PanelContainer
{
    private Label? _label;
    private Tween? _tween;

    public string Text => _label?.Text ?? string.Empty;

    /// <summary>屏幕空间矩形；换文案时已落位，投影每帧只做加法。</summary>
    public Rect2 ScreenRect => new(GlobalPosition, Size);

    public override void _Ready()
    {
        ThemeTypeVariation = "Chip";
        MouseFilter = MouseFilterEnum.Ignore;
        Modulate = new Color(1f, 1f, 1f, 0f);
        Visible = false;
        EnsureLabel();
    }

    /// <summary>按地块只读快照切换文案与语义色；已显示时只换字，不重复淡入。</summary>
    public void ShowTag(PlotInfo info)
    {
        if (info.IsEmpty)
        {
            HideTag();
            return;
        }

        (string text, UiStyles.LabelRole role) = Describe(info);
        Label label = EnsureLabel();
        label.Text = text;
        UiStyles.ApplyLabel(label, UiStyles.LabelTier.Dense, role);

        bool wasVisible = Visible;
        Visible = true;
        if (wasVisible)
        {
            _tween?.Kill();
            _tween = null;
            Modulate = Colors.White;
            Measure();
            return;
        }

        // 取消选中不播退场；重新选中时 0.10s 淡入即可。
        _tween?.Kill();
        Modulate = new Color(1f, 1f, 1f, 0f);
        _tween = CreateTween();
        _tween.TweenProperty(this, "modulate:a", 1f, 0.10f);
        Measure();
    }

    /// <summary>取消选中立即隐藏，不播放长动画。</summary>
    public void HideTag()
    {
        _tween?.Kill();
        _tween = null;
        Visible = false;
    }

    /// <summary>立刻按最小尺寸落位，不依赖下一帧 Container 布局；HUD 投影前调用。</summary>
    public Vector2 Measure()
    {
        Vector2 minimum = GetCombinedMinimumSize();
        if (!Size.IsEqualApprox(minimum))
        {
            Size = minimum;
        }

        return minimum;
    }

    private Label EnsureLabel()
    {
        if (_label is not null)
        {
            return _label;
        }

        _label = new Label
        {
            Name = "Text",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(_label);
        return _label;
    }

    /// <summary>文案口径全部来自 PlotInfo；颜色只切 UiStyles 既有语义变体。</summary>
    private static (string Text, UiStyles.LabelRole Role) Describe(PlotInfo info)
    {
        if (!info.HasCrop)
        {
            return info.Fallowed
                ? ("空地 · 撂荒", UiStyles.LabelRole.Muted)
                : ("可播种", UiStyles.LabelRole.Success);
        }

        if (info.Mature)
        {
            return (info.CropName + " · 可收获", UiStyles.LabelRole.Gold);
        }

        return (info.CropName + " · 阶段 " + (info.Stage + 1) + "/" + info.StageCount,
            UiStyles.LabelRole.Ink);
    }
}
