using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 三档分辨率下检查帮助浮层：面板 720×980 落在竖屏与安全区内，
    /// 关闭按钮与「重看新手引导」按钮在面板内且 88 热区达标，说明行自动换行不越面板右界。
    /// </summary>
    private async Task<bool> CheckTierHelpAsync(
        LayoutTier tier,
        Rect2 safeRect,
        StringBuilder report)
    {
        _hud.OpenHelp();
        await TwoLayoutFramesAsync();
        Vector2 viewport = GetViewport().GetVisibleRect().Size;
        Control overlay = _hud.GetNode<Control>("HelpOverlay");
        Control panel = _hud.GetNode<Control>("HelpOverlay/HelpPanel");
        Control scroll = _hud.GetNode<Control>(
            "HelpOverlay/HelpPanel/HelpVBox/HelpScroll");
        Control rows = _hud.GetNode<Control>(
            "HelpOverlay/HelpPanel/HelpVBox/HelpScroll/HelpRows");
        Control closeButton = _hud.GetNode<Control>(
            "HelpOverlay/HelpPanel/HelpVBox/HeaderRow/HelpCloseButton");
        Control replayButton = _hud.GetNode<Control>(
            "HelpOverlay/HelpPanel/HelpVBox/HelpFooterRow/ReplayOnboardingButton");

        Rect2 panelRect = panel.GetGlobalRect();
        Rect2 closeRect = closeButton.GetGlobalRect();
        Rect2 scrollRect = scroll.GetGlobalRect();
        var viewportBounds = new Rect2(Vector2.Zero, viewport);
        bool visible = _hud.HelpOpen && _hud.HelpOverlayVisible && overlay.Visible;
        bool panelInsideViewport = RectInside(panelRect, viewportBounds, 0.5f);
        bool panelInsideSafe = RectInside(panelRect, safeRect, 0.5f);
        bool panelSizeOk = Math.Abs(panelRect.Size.X - 720f) <= 0.5f
            && Math.Abs(panelRect.Size.Y - 980f) <= 0.5f;
        bool closeInside = Inside(closeButton, panelRect);
        bool closeHitOk = closeButton is BaseButton closeBase
            && closeBase._HasPoint(new Vector2(
                closeRect.Size.X * 0.5f,
                closeRect.Size.Y * 0.5f - 43f));
        Rect2 replayRect = replayButton.GetGlobalRect();
        bool replayInside = Inside(replayButton, panelRect)
            && RectInside(replayRect, safeRect, 0.5f)
            && RectInside(replayRect, viewportBounds, 0.5f);
        bool replayTextOk = replayButton is Button replayBtn
            && replayBtn.Text == HelpText.ReplayOnboardingText
            && _hud.HelpReplayButtonText == HelpText.ReplayOnboardingText
            && _hud.HelpReplayButtonVisible;
        bool replaySizeOk = replayRect.Size.Y >= 88f - 0.5f
            && replayRect.Size.X >= 88f - 0.5f;
        bool replayHitOk = replayButton is TouchTarget replayTouch
            && replayTouch._HasPoint(new Vector2(
                replayRect.Size.X * 0.5f,
                replayRect.Size.Y * 0.5f))
            && replayTouch._HasPoint(new Vector2(
                replayRect.Size.X * 0.5f,
                replayRect.Size.Y * 0.5f - 43f))
            && replayTouch._HasPoint(new Vector2(
                replayRect.Size.X * 0.5f,
                replayRect.Size.Y * 0.5f + 43f));

        int expectedRows = 0;
        var expectedTitles = new HashSet<string>();
        for (int i = 0; i < HelpText.Sections.Length; i++)
        {
            HelpText.HelpSection section = HelpText.Sections[i];
            expectedRows += 1 + section.Rows.Length;
            expectedTitles.Add(section.Title);
        }

        int labelCount = 0;
        bool labelsOk = true;
        for (int i = 0; i < rows.GetChildCount(); i++)
        {
            if (rows.GetChild(i) is not Label label)
            {
                labelsOk = false;
                continue;
            }

            labelCount++;
            bool wraps = label.AutowrapMode == TextServer.AutowrapMode.WordSmart;
            bool ellipses = label.ClipText
                && label.TextOverrunBehavior == TextServer.OverrunBehavior.TrimEllipsis;
            Rect2 labelRect = label.GetGlobalRect();
            bool layoutOk = labelRect.Size.X > 0f
                && labelRect.Size.Y > 0f
                && labelRect.Position.X >= panelRect.Position.X - 0.5f
                && labelRect.End.X <= panelRect.End.X + 0.5f
                && labelRect.End.X <= scrollRect.End.X + 0.5f
                && label.Size.X <= scroll.Size.X + 0.5f
                && label.Size.Y + 0.5f >= label.GetCombinedMinimumSize().Y;
            labelsOk &= (wraps || ellipses) && layoutOk;
        }

        // 段标题必须实际出现在 HelpRows 中。
        bool titlesOk = true;
        for (int i = 0; i < rows.GetChildCount(); i++)
        {
            if (rows.GetChild(i) is Label label)
            {
                expectedTitles.Remove(label.Text);
            }
        }

        titlesOk = expectedTitles.Count == 0;
        bool rowsOk = labelsOk
            && titlesOk
            && _hud.HelpSectionCount == HelpText.Sections.Length
            && _hud.HelpRowCount == expectedRows
            && labelCount == expectedRows;
        bool inside = panelInsideViewport && panelInsideSafe && panelSizeOk;
        bool replayOk = replayInside && replayTextOk && replaySizeOk && replayHitOk;
        bool ok = visible && inside && closeInside && closeHitOk && replayOk && rowsOk;

        _hud.CloseHelp();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        ok &= !_hud.HelpOpen && !overlay.Visible;

        report.AppendLine(
            "help[" + tier.Name + "] sections=" + _hud.HelpSectionCount
            + " rows_ok=" + rowsOk
            + " inside=" + inside
            + " replay=" + replayOk
            + "(in=" + replayInside
            + " text=" + replayTextOk
            + " size=" + replaySizeOk
            + " hit=" + replayHitOk + ")"
            + " ok=" + ok);
        return ok;
    }
}
