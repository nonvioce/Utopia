using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的飘字部分：单行通知队列与金币变化浮字。</summary>
public partial class Hud
{
    private void ShowNextNotice()
    {
        if (_notices.Count > 0)
        {
            ShowNoticeNow(_notices.Dequeue());
            return;
        }

        _noticeCurrent = string.Empty;
        _noticeLabel.Text = string.Empty;
    }

    private void ShowNoticeNow(string text)
    {
        _noticeCurrent = text;
        _noticeLabel.Text = text;
        _noticeTimer = 2.2f;
    }

    private void ShowGoldFloat(long delta)
    {
        if (delta == 0)
        {
            return;
        }

        var label = new Label
        {
            Text = (delta > 0 ? "+" : string.Empty) + delta,
            ZIndex = 100,
            MouseFilter = MouseFilterEnum.Ignore,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        label.AddThemeFontSizeOverride("font_size", 40);
        label.AddThemeColorOverride("font_color", delta > 0
            ? new Color(0.55f, 1f, 0.55f)
            : new Color(1f, 0.45f, 0.4f));
        AddChild(label);

        // 金币栏正下方飘落，水平方向与金币对齐，不会盖住右侧日期。
        Vector2 start = _goldLabel.GlobalPosition - GlobalPosition
            + new Vector2(0f, _goldLabel.Size.Y + 2f);
        label.Position = start;
        Tween tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(label, "position", start + new Vector2(0f, 54f), 1.1f);
        tween.TweenProperty(label, "modulate:a", 0f, 1.1f);
        tween.Chain().TweenCallback(Callable.From(label.QueueFree));
    }
}
