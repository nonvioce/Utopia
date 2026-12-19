using System;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// Hud 各详情浮层共用的初始化/开合/遮罩关闭逻辑。
/// 13 个详情浮层原先各自复制同一套样板代码，现统一收回这里。
/// </summary>
public partial class Hud
{
    private void InitDetailOverlay<T>(
        string prefix,
        ref Control overlay,
        ref ColorRect backdrop,
        ref T panel)
        where T : DetailOverlayPanel
    {
        string root = prefix + "DetailOverlay";
        overlay = GetNode<Control>(root);
        backdrop = GetNode<ColorRect>(root + "/" + prefix + "DetailBackdrop");
        panel = GetNode<T>(root + "/" + prefix + "DetailPanel");
        overlay.Visible = false;
        panel.Hide();
        panel.ApplyStyles();
    }

    private static void ShowDetailOverlay(
        Control overlay,
        DetailOverlayPanel panel,
        ref bool open)
    {
        bool first = !open;
        open = true;
        overlay.Visible = true;
        if (first)
        {
            UiMotionHost.For(overlay).ShowOverlay(overlay, panel);
        }
    }

    private static void HideDetailOverlay(
        Control overlay,
        DetailOverlayPanel panel,
        ref bool open)
    {
        if (!open && !overlay.Visible)
        {
            return;
        }

        open = false;
        if (overlay.Visible)
        {
            UiMotionHost.For(overlay).HideOverlay(
                overlay,
                panel,
                () =>
                {
                    panel.Hide();
                    overlay.Visible = false;
                });
            return;
        }

        panel.Hide();
        overlay.Visible = false;
    }

    private static void HandleDetailBackdrop(InputEvent @event, Action close)
    {
        if ((@event is InputEventMouseButton mouse
                && mouse.Pressed
                && mouse.ButtonIndex == MouseButton.Left)
            || (@event is InputEventScreenTouch touch && touch.Pressed))
        {
            close();
        }
    }

    private static InputEventMouseButton BackdropClickEvent() => new()
    {
        Pressed = true,
        ButtonIndex = MouseButton.Left,
    };
}
