using Funfun.Game.Assets;
using Godot;

namespace Funfun.Game.UI;

/// <summary>通知语义：成功绿、失败红、信息蓝。只影响底色与图标，不改文案。</summary>
public enum ToastKind
{
    Info,
    Success,
    Failure,
}

/// <summary>
/// 飘字/提示条：按类型切主题九宫格底色 + 48×48 语义图标 + 淡入。
/// 只做入场/退场动画，文案与停留时长仍由 Hud 的通知队列决定。
/// 节点固定在顶栏之后的 VBox 行里，布局上不会遮挡顶栏或底栏。
/// </summary>
public partial class Toast : PanelContainer
{
    private HBoxContainer? _row;
    private TextureRect? _icon;
    private Label? _label;
    private Tween? _tween;

    /// <summary>当前图标语义键：alert（失败）/ check（成功）/ help（信息）。</summary>
    public string IconKey { get; private set; } = "help";

    /// <summary>当前主题变体：ToastInfo / ToastSuccess / ToastFailure。</summary>
    public string VariationName { get; private set; } = "ToastInfo";

    public Texture2D? IconTexture => _icon?.Texture;

    public bool HasIcon => _icon?.Texture is not null;

    public string DisplayText => _label?.Text ?? string.Empty;

    public override void _Ready()
    {
        EnsureBuilt();
        ApplyVariation("ToastInfo", "help");
        Modulate = new Color(1f, 1f, 1f, 0f);
    }

    public void ShowToast(string text, ToastKind kind = ToastKind.Info)
    {
        EnsureBuilt();
        (string variation, string iconKey) = kind switch
        {
            ToastKind.Success => ("ToastSuccess", "check"),
            ToastKind.Failure => ("ToastFailure", "alert"),
            _ => ("ToastInfo", "help"),
        };
        ApplyVariation(variation, iconKey);
        _label!.Text = text;
        _tween?.Kill();
        _tween = null;
        if (UiMotion.ReducedMotion)
        {
            Modulate = Colors.White;
            return;
        }

        Modulate = new Color(1f, 1f, 1f, 0f);
        // 只做透明度淡入：UI 不做非整数缩放，避免文字/九宫格出现半像素。
        _tween = CreateTween();
        _tween.TweenProperty(this, "modulate:a", 1f, 0.16f);
    }

    public void ClearToast()
    {
        EnsureBuilt();
        _tween?.Kill();
        _tween = null;
        if (UiMotion.ReducedMotion)
        {
            ResetVisual();
            return;
        }

        _tween = CreateTween();
        _tween.TweenProperty(this, "modulate:a", 0f, 0.18f);
        _tween.TweenCallback(Callable.From(ResetVisual));
    }

    /// <summary>立即清理文案/图标/透明度：读档重绑用，不残留旧飘字。</summary>
    public void ResetToast()
    {
        EnsureBuilt();
        _tween?.Kill();
        _tween = null;
        ResetVisual();
    }

    private void EnsureBuilt()
    {
        if (_row is not null)
        {
            return;
        }

        MouseFilter = MouseFilterEnum.Ignore;
        _row = new HBoxContainer
        {
            Name = "Row",
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _row.AddThemeConstantOverride("separation", 8);
        AddChild(_row);

        _icon = new TextureRect
        {
            Name = "Icon",
            CustomMinimumSize = new Vector2(48f, 48f),
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _row.AddChild(_icon);

        _label = new Label
        {
            Name = "Text",
            ThemeTypeVariation = "ToastText",
            Text = string.Empty,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _row.AddChild(_label);
    }

    private void ApplyVariation(string variation, string iconKey)
    {
        VariationName = variation;
        IconKey = iconKey;
        ThemeTypeVariation = variation;
        if (_icon is not null)
        {
            _icon.Texture = ResourceCatalog.Instance.KitIcon(iconKey);
            _icon.Visible = true;
        }
    }

    private void ResetVisual()
    {
        Modulate = new Color(1f, 1f, 1f, 0f);
        if (_label is not null)
        {
            _label.Text = string.Empty;
        }

        if (_icon is not null)
        {
            _icon.Texture = null;
            _icon.Visible = false;
        }

        IconKey = "help";
        VariationName = "ToastInfo";
        ThemeTypeVariation = "ToastInfo";
    }
}
