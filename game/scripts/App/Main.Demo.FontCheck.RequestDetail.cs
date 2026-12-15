using System;
using System.Text;
using System.Threading.Tasks;
using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 三档分辨率下检查委托详情浮层：760×420 面板落在竖屏安全区内，
    /// 关闭按钮在面板内且触控热区达标，正文标签单行省略且不越面板/滚动区宽度，
    /// 关掉后浮层隐藏。
    /// </summary>
    private async Task<bool> CheckTierRequestDetailAsync(
        LayoutTier tier,
        Rect2 safeRect,
        StringBuilder report)
    {
        _hud.OpenRequests();
        await TwoLayoutFramesAsync();
        _hud.OpenRequestDetail("carrot_order");
        await TwoLayoutFramesAsync();

        Vector2 viewport = GetViewport().GetVisibleRect().Size;
        var viewportBounds = new Rect2(Vector2.Zero, viewport);
        Control overlay = _hud.GetNode<Control>("RequestDetailOverlay");
        Control panel = _hud.GetNode<Control>("RequestDetailOverlay/RequestDetailPanel");
        Control scroll = _hud.GetNode<Control>(
            "RequestDetailOverlay/RequestDetailPanel/RequestDetailVBox/RequestDetailScroll");
        Control body = _hud.GetNode<Control>(
            "RequestDetailOverlay/RequestDetailPanel/RequestDetailVBox/RequestDetailScroll/RequestDetailBody");
        Control closeButton = _hud.GetNode<Control>(
            "RequestDetailOverlay/RequestDetailPanel/RequestDetailVBox/RequestDetailHeader/RequestDetailCloseButton");

        Rect2 panelRect = panel.GetGlobalRect();
        Rect2 scrollRect = scroll.GetGlobalRect();
        Rect2 bodyRect = body.GetGlobalRect();
        Rect2 closeRect = closeButton.GetGlobalRect();
        int rows = _hud.RequestDetailRowCount;

        bool visible = _hud.RequestDetailOpen && _hud.RequestPanelOpen && overlay.Visible;
        bool panelInsideViewport = RectInside(panelRect, viewportBounds, 0.5f);
        bool panelInsideSafe = RectInside(panelRect, safeRect, 0.5f);
        bool panelSizeOk = Math.Abs(panelRect.Size.X - 760f) <= 0.5f
            && Math.Abs(panelRect.Size.Y - 420f) <= 0.5f;
        bool closeInside = closeRect.Size.X > 0f
            && closeRect.Size.Y > 0f
            && closeRect.Position.X >= panelRect.Position.X - 0.5f
            && closeRect.Position.Y >= panelRect.Position.Y - 0.5f
            && closeRect.End.X <= panelRect.End.X + 0.5f
            && closeRect.End.Y <= panelRect.End.Y + 0.5f;
        bool closeHitOk = closeButton is TouchTarget
            && closeButton is BaseButton closeBase
            && closeBase._HasPoint(new Vector2(
                closeRect.Size.X * 0.5f,
                closeRect.Size.Y * 0.5f - 43f))
            && closeBase._HasPoint(new Vector2(
                closeRect.Size.X * 0.5f,
                closeRect.Size.Y * 0.5f + 43f))
            && TouchTarget.MinHitSize.Y >= 88f;

        bool labelsOk = body.GetChildCount() == rows && rows == 11;
        for (int lineIndex = 0; lineIndex < body.GetChildCount(); lineIndex++)
        {
            if (body.GetChild(lineIndex) is not HBoxContainer line)
            {
                labelsOk = false;
                continue;
            }

            for (int childIndex = 0; childIndex < line.GetChildCount(); childIndex++)
            {
                if (line.GetChild(childIndex) is not Label label)
                {
                    labelsOk = false;
                    continue;
                }

                Rect2 labelRect = label.GetGlobalRect();
                bool ellipses = label.ClipText
                    && label.TextOverrunBehavior == TextServer.OverrunBehavior.TrimEllipsis;
                bool layoutOk = label.Visible
                    && labelRect.Size.X > 0f
                    && labelRect.Size.Y > 0f
                    && labelRect.Position.X >= panelRect.Position.X - 0.5f
                    && labelRect.End.X <= panelRect.End.X + 0.5f
                    && labelRect.End.X <= scrollRect.End.X + 0.5f
                    && label.Size.X <= scroll.Size.X + 0.5f
                    && label.Size.X <= body.Size.X + 0.5f
                    && label.Size.Y + 0.5f >= label.GetCombinedMinimumSize().Y;
                labelsOk &= ellipses && layoutOk;
            }
        }

        bool bodyInside = bodyRect.Size.X > 0f
            && bodyRect.Position.X >= scrollRect.Position.X - 0.5f
            && bodyRect.End.X <= scrollRect.End.X + 0.5f
            && bodyRect.Position.Y >= scrollRect.Position.Y - 0.5f;
        bool inside = panelInsideViewport && panelInsideSafe && panelSizeOk;
        bool ok = visible && inside && closeInside && closeHitOk
            && labelsOk && bodyInside;

        _hud.CloseRequestDetail();
        await TwoLayoutFramesAsync();
        ok &= !_hud.RequestDetailOpen && !overlay.Visible;
        _hud.CloseRequests();
        _hud.OpenActions();
        await TwoLayoutFramesAsync();

        report.AppendLine(
            "requestdetail[" + tier.Name + "] rows=" + rows
            + " inside=" + inside
            + " ok=" + ok);
        return ok;
    }
}
