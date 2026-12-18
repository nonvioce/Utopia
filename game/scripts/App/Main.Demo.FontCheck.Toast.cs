using System.Text;
using System.Threading.Tasks;
using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 失败 toast 布局与图标自检：位于顶栏下沿与底栏上沿之间，不遮挡顶栏；
    /// 失败底色走 ToastFailure、图标为 48×48 告警图；结束后恢复空提示。
    /// </summary>
    private async Task<bool> CheckToastAsync(StringBuilder report, Vector2 viewport)
    {
        _hud.ClearNotices();
        _hud.ShowNotice("金币不足，还差 120 金", ToastKind.Failure);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        Control topBar = _hud.GetNode<Control>("SafeMargin/VBox/TopBar");
        Control actionBar = _hud.GetNode<Control>("SafeMargin/VBox/ActionBar");
        Control notice = _hud.GetNode<Control>("SafeMargin/VBox/NoticeLabel");
        float topBarBottom = topBar.GlobalPosition.Y + topBar.Size.Y;
        Rect2 rect = notice.GetGlobalRect();
        bool belowTop = rect.Position.Y >= topBarBottom - 0.5f;
        bool aboveBar = rect.End.Y <= actionBar.GlobalPosition.Y + 0.5f;
        bool inside = rect.Position.X >= -0.5f
            && rect.End.X <= viewport.X + 0.5f
            && rect.Position.Y >= -0.5f
            && rect.End.Y <= viewport.Y + 0.5f;
        bool kindOk = _hud.CurrentNotice == "金币不足，还差 120 金"
            && _hud.CurrentNoticeKind == ToastKind.Failure
            && _hud.CurrentNoticeVariation == "ToastFailure"
            && _hud.CurrentNoticeIcon == "alert"
            && _hud.CurrentNoticeHasIcon;
        TextureRect? icon = notice.FindChild("Icon", recursive: true, owned: false) as TextureRect;
        bool iconOk = icon is not null
            && icon.Visible
            && icon.Texture is not null
            && Mathf.IsEqualApprox(icon.Size.X, 48f)
            && Mathf.IsEqualApprox(icon.Size.Y, 48f);

        bool ok = belowTop && aboveBar && inside && kindOk && iconOk;
        report.AppendLine(
            "toast: rect=" + rect.Position.X.ToString("0.0") + ","
            + rect.Position.Y.ToString("0.0") + " "
            + rect.Size.X.ToString("0.0") + "x" + rect.Size.Y.ToString("0.0")
            + " top_bottom=" + topBarBottom.ToString("0.0")
            + " action_top=" + actionBar.GlobalPosition.Y.ToString("0.0")
            + " below_top=" + belowTop + " above_action=" + aboveBar
            + " inside=" + inside + " variation=" + _hud.CurrentNoticeVariation
            + " icon=" + _hud.CurrentNoticeIcon + " icon_ok=" + iconOk
            + " ok=" + ok);

        _hud.ClearNotices();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        return ok;
    }
}
