using System;
using System.Text;
using System.Threading.Tasks;
using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 三档分辨率下检查成长（执照/研究）详情浮层：760×420 面板落在竖屏安全区内，
    /// 类型标签路径正确、关闭按钮在面板内且触控热区达标，正文标签单行省略且不越面板/滚动区宽度，
    /// 执照与研究各 6 行只读字段齐全，关掉后浮层隐藏。
    /// </summary>
    private async Task<bool> CheckTierGrowthDetailAsync(
        LayoutTier tier,
        Rect2 safeRect,
        StringBuilder report)
    {
        _hud.OpenGrowth();
        await TwoLayoutFramesAsync();
        _hud.OpenGrowthDetailLicense("strawberry_license");
        await TwoLayoutFramesAsync();

        Vector2 viewport = GetViewport().GetVisibleRect().Size;
        var viewportBounds = new Rect2(Vector2.Zero, viewport);
        Control overlay = _hud.GetNode<Control>("GrowthDetailOverlay");
        Control panel = _hud.GetNode<Control>("GrowthDetailOverlay/GrowthDetailPanel");
        Control scroll = _hud.GetNode<Control>(
            "GrowthDetailOverlay/GrowthDetailPanel/GrowthDetailVBox/GrowthDetailScroll");
        Control body = _hud.GetNode<Control>(
            "GrowthDetailOverlay/GrowthDetailPanel/GrowthDetailVBox/GrowthDetailScroll/GrowthDetailBody");
        Control closeButton = _hud.GetNode<Control>(
            "GrowthDetailOverlay/GrowthDetailPanel/GrowthDetailVBox/GrowthDetailHeader/GrowthDetailCloseButton");
        Control kind = _hud.GetNode<Control>(
            "GrowthDetailOverlay/GrowthDetailPanel/GrowthDetailVBox/GrowthDetailHeader/GrowthDetailKind");

        Rect2 panelRect = panel.GetGlobalRect();
        Rect2 scrollRect = scroll.GetGlobalRect();
        Rect2 bodyRect = body.GetGlobalRect();
        Rect2 closeRect = closeButton.GetGlobalRect();
        Rect2 kindRect = kind.GetGlobalRect();
        int rows = _hud.GrowthDetailRowCount;

        bool visible = _hud.GrowthDetailOpen && _hud.GrowthPanelOpen && overlay.Visible;
        bool panelInsideViewport = RectInside(panelRect, viewportBounds, 0.5f);
        bool panelInsideSafe = RectInside(panelRect, safeRect, 0.5f);
        bool panelSizeOk = Math.Abs(panelRect.Size.X - 760f) <= 0.5f
            && Math.Abs(panelRect.Size.Y - 420f) <= 0.5f;
        bool kindOk = _hud.GrowthDetailKind == GrowthDetailText.KindLicense
            && kind.Visible
            && kindRect.Size.X > 0f
            && kindRect.Size.Y > 0f
            && kindRect.Position.X >= panelRect.Position.X - 0.5f
            && kindRect.End.X <= panelRect.End.X + 0.5f;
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

        bool labelsOk = body.GetChildCount() == rows && rows == 6;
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
        bool licenseOk = visible && inside && kindOk && closeInside && closeHitOk
            && labelsOk && bodyInside;

        _hud.PressGrowthDetailClose();
        await TwoLayoutFramesAsync();
        licenseOk &= !_hud.GrowthDetailOpen && _hud.GrowthPanelOpen && !overlay.Visible;

        _hud.OpenGrowthDetailResearch("carrot_breed");
        await TwoLayoutFramesAsync();
        panelRect = panel.GetGlobalRect();
        scrollRect = scroll.GetGlobalRect();
        bodyRect = body.GetGlobalRect();
        closeRect = closeButton.GetGlobalRect();
        kindRect = kind.GetGlobalRect();
        rows = _hud.GrowthDetailRowCount;
        visible = _hud.GrowthDetailOpen && _hud.GrowthPanelOpen && overlay.Visible;
        panelInsideViewport = RectInside(panelRect, viewportBounds, 0.5f);
        panelInsideSafe = RectInside(panelRect, safeRect, 0.5f);
        panelSizeOk = Math.Abs(panelRect.Size.X - 760f) <= 0.5f
            && Math.Abs(panelRect.Size.Y - 420f) <= 0.5f;
        kindOk = _hud.GrowthDetailKind == GrowthDetailText.KindResearch
            && kind.Visible
            && kindRect.Size.X > 0f
            && kindRect.Size.Y > 0f
            && kindRect.Position.X >= panelRect.Position.X - 0.5f
            && kindRect.End.X <= panelRect.End.X + 0.5f;
        closeInside = closeRect.Size.X > 0f
            && closeRect.Size.Y > 0f
            && closeRect.Position.X >= panelRect.Position.X - 0.5f
            && closeRect.Position.Y >= panelRect.Position.Y - 0.5f
            && closeRect.End.X <= panelRect.End.X + 0.5f
            && closeRect.End.Y <= panelRect.End.Y + 0.5f;
        closeHitOk = closeButton is TouchTarget
            && closeButton is BaseButton researchCloseBase
            && researchCloseBase._HasPoint(new Vector2(
                closeRect.Size.X * 0.5f,
                closeRect.Size.Y * 0.5f - 43f))
            && researchCloseBase._HasPoint(new Vector2(
                closeRect.Size.X * 0.5f,
                closeRect.Size.Y * 0.5f + 43f))
            && TouchTarget.MinHitSize.Y >= 88f;
        labelsOk = body.GetChildCount() == rows && rows == 6;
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

        bodyInside = bodyRect.Size.X > 0f
            && bodyRect.Position.X >= scrollRect.Position.X - 0.5f
            && bodyRect.End.X <= scrollRect.End.X + 0.5f
            && bodyRect.Position.Y >= scrollRect.Position.Y - 0.5f;
        inside = panelInsideViewport && panelInsideSafe && panelSizeOk;
        bool researchOk = visible && inside && kindOk && closeInside && closeHitOk
            && labelsOk && bodyInside;

        _hud.CloseGrowthDetail();
        await TwoLayoutFramesAsync();
        researchOk &= !_hud.GrowthDetailOpen && !overlay.Visible;
        _hud.OpenActions();
        await TwoLayoutFramesAsync();

        bool ok = licenseOk && researchOk;
        report.AppendLine(
            "growthdetail[" + tier.Name + "] rows=" + rows
            + " inside=" + inside
            + " ok=" + ok);
        return ok;
    }
}
