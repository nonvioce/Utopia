using System;
using System.Text;
using System.Threading.Tasks;
using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 三档分辨率下检查城镇详情浮层：760×420 面板落在竖屏安全区内，
    /// 关闭按钮在面板内且触控热区达标，正文标签不越面板/滚动区宽度，
    /// 说明行允许换行，关掉后浮层隐藏。
    /// </summary>
    private async Task<bool> CheckTierTownDetailAsync(
        LayoutTier tier,
        Rect2 safeRect,
        StringBuilder report)
    {
        _hud.OpenTown();
        await TwoLayoutFramesAsync();
        _hud.OpenTownDetailPlace("farmers_market");
        await TwoLayoutFramesAsync();

        Vector2 viewport = GetViewport().GetVisibleRect().Size;
        var viewportBounds = new Rect2(Vector2.Zero, viewport);
        Control overlay = _hud.GetNode<Control>("TownDetailOverlay");
        Control panel = _hud.GetNode<Control>("TownDetailOverlay/TownDetailPanel");
        Control scroll = _hud.GetNode<Control>(
            "TownDetailOverlay/TownDetailPanel/TownDetailVBox/TownDetailScroll");
        Control body = _hud.GetNode<Control>(
            "TownDetailOverlay/TownDetailPanel/TownDetailVBox/TownDetailScroll/TownDetailBody");
        Control closeButton = _hud.GetNode<Control>(
            "TownDetailOverlay/TownDetailPanel/TownDetailVBox/TownDetailHeader/TownDetailCloseButton");

        Rect2 panelRect = panel.GetGlobalRect();
        Rect2 scrollRect = scroll.GetGlobalRect();
        Rect2 bodyRect = body.GetGlobalRect();
        Rect2 closeRect = closeButton.GetGlobalRect();
        int rows = _hud.TownDetailRowCount;

        bool visible = _hud.TownDetailOpen && _hud.TownPanelOpen && overlay.Visible;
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

        bool labelsOk = body.GetChildCount() == rows && rows >= 1;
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
                bool wraps = label.AutowrapMode == TextServer.AutowrapMode.WordSmart
                    && !label.ClipText;
                bool ellipses = label.ClipText
                    && label.TextOverrunBehavior == TextServer.OverrunBehavior.TrimEllipsis;
                bool layoutOk = label.Visible
                    && labelRect.Size.X > 0f
                    && labelRect.Size.Y > 0f
                    && labelRect.Position.X >= panelRect.Position.X - 0.5f
                    && labelRect.End.X <= panelRect.End.X + 0.5f
                    && labelRect.End.X <= scrollRect.End.X + 0.5f
                    && label.Size.X <= scroll.Size.X + 0.5f
                    && label.Size.Y + 0.5f >= label.GetCombinedMinimumSize().Y;
                labelsOk &= (wraps || ellipses) && layoutOk;
            }
        }

        bool descriptionOk = false;
        if (body.GetChildCount() > 0 && body.GetChild(0) is HBoxContainer firstLine
            && firstLine.GetChildCount() >= 2
            && firstLine.GetChild(1) is Label firstValue)
        {
            descriptionOk = !firstValue.ClipText
                && firstValue.AutowrapMode == TextServer.AutowrapMode.WordSmart
                && !string.IsNullOrEmpty(firstValue.Text);
        }

        bool bodyInside = bodyRect.Size.Y > 0f
            && bodyRect.End.Y <= panelRect.End.Y + 0.5f
            && bodyRect.End.Y <= scrollRect.End.Y + 0.5f;
        bool inside = panelInsideViewport && panelInsideSafe && panelSizeOk;
        bool ok = visible && inside && closeInside && closeHitOk
            && labelsOk && descriptionOk && bodyInside;

        _hud.CloseTownDetail();
        await TwoLayoutFramesAsync();
        ok &= !_hud.TownDetailOpen && !overlay.Visible;
        _hud.CloseTown();
        await TwoLayoutFramesAsync();

        report.AppendLine(
            "towndetail[" + tier.Name + "] rows=" + rows
            + " inside=" + inside
            + " ok=" + ok);
        return ok;
    }
}
