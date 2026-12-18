using System;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 列表空态：48×48 图标 + 一句说明 + 下一步按钮（≥88 触控热区）。
/// 只表达表现层引导，不判定任何规则；按钮只触发调用方传入的表现层动作。
/// </summary>
public partial class EmptyState : HBoxContainer
{
    private readonly TextureRect _icon;
    private readonly Label _message;
    private readonly TouchTarget _action;
    private Action? _onAction;

    public EmptyState()
    {
        Name = "EmptyState";
        Alignment = AlignmentMode.Center;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        CustomMinimumSize = new Vector2(0f, 88f);
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 16);

        _icon = new TextureRect
        {
            Name = "Icon",
            CustomMinimumSize = new Vector2(48f, 48f),
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(_icon);

        _message = new Label
        {
            Name = "Message",
            Text = string.Empty,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        UiStyles.ApplyLabel(_message, UiStyles.LabelTier.Body, UiStyles.LabelRole.Muted);
        AddChild(_message);

        _action = new TouchTarget
        {
            Name = "Action",
            CustomMinimumSize = new Vector2(176f, 88f),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        UiStyles.ApplyPrimaryButtonStyle(_action);
        _action.Pressed += () => _onAction?.Invoke();
        AddChild(_action);
    }

    public string MessageText => _message.Text;

    public string ActionText => _action.Text;

    public bool ActionVisible => _action.Visible;

    public bool ActionEnabled => !_action.Disabled;

    public Texture2D? IconTexture => _icon.Texture;

    public bool HasIcon => _icon.Texture is not null;

    /// <summary>配置并显示空态；actionText 为空时隐藏按钮。</summary>
    public void Configure(
        Texture2D? icon,
        string message,
        string actionText,
        Action? onAction,
        bool actionEnabled = true)
    {
        _icon.Texture = icon;
        _message.Text = message ?? string.Empty;
        _action.Text = actionText ?? string.Empty;
        _action.Visible = !string.IsNullOrEmpty(actionText);
        _action.Disabled = !actionEnabled;
        _onAction = onAction;
        Visible = true;
    }

    public void HideState() => Visible = false;

    /// <summary>smoke/emptycheck 用：走与点击相同的 Pressed 链路。</summary>
    public bool PressAction()
    {
        if (!_action.Visible || _action.Disabled)
        {
            return false;
        }

        _action.EmitSignal(BaseButton.SignalName.Pressed);
        return true;
    }
}
