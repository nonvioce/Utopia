using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的飘字部分：单行通知队列与金币变化浮字。</summary>
public partial class Hud
{
    private void ShowNextNotice()
    {
        if (_notices.Count > 0)
        {
            (string text, ToastKind kind) = _notices.Dequeue();
            ShowNoticeNow(text, kind);
            return;
        }

        _noticeCurrent = string.Empty;
        _noticeCurrentKind = ToastKind.Info;
        _noticeLabel.ClearToast();
    }

    private void ShowNoticeNow(string text, ToastKind kind)
    {
        _noticeCurrent = text;
        _noticeCurrentKind = kind;
        _noticeLabel.ShowToast(text, kind);
        _noticeTimer = 2.2f;
    }

    /// <summary>截图/演示用：清空通知队列与当前飘字，让后续提示立即成为画面主提示。</summary>
    public void ClearNotices()
    {
        _notices.Clear();
        _noticeCurrent = string.Empty;
        _noticeCurrentKind = ToastKind.Info;
        _noticeTimer = 0f;
        _noticeLabel.ClearToast();
    }

    private void ShowGoldFloat(long delta)
    {
        if (delta == 0 || UiMotion.ReducedMotion)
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
        label.ThemeTypeVariation = delta > 0 ? "FloatGain" : "FloatLoss";
        AddChild(label);

        // 金币栏正下方飘落，水平方向与金币对齐，不会盖住右侧日期。
        Vector2 start = _goldLabel.GlobalPosition - GlobalPosition
            + new Vector2(0f, _goldLabel.Size.Y + 2f);
        start = new Vector2(Mathf.Round(start.X), Mathf.Round(start.Y));
        label.Position = start;
        Tween tween = CreateTween();
        tween.SetParallel(true);
        // 每帧取整：飘字也落在整数像素上，不出现半像素文字。
        tween.TweenMethod(
                Callable.From<float>(y => label.Position = new Vector2(start.X, Mathf.Round(y))),
                start.Y,
                start.Y + 54f,
                1.1f)
            .SetTrans(Tween.TransitionType.Linear);
        tween.TweenProperty(label, "modulate:a", 0f, 1.1f);
        tween.Chain().TweenCallback(Callable.From(label.QueueFree));
    }
}
