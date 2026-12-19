using System;
using System.Text;
using System.Threading.Tasks;
using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.App;

/// <summary>
/// 三档分辨率下 13 个详情浮层的公共布局检查：面板 760×420 落在竖屏安全区内，
/// 关闭按钮在面板内且触控热区达标，正文标签单行省略且不越面板/滚动区宽度，
/// 关掉后浮层隐藏。
/// </summary>
public partial class Main
{
    private sealed class DetailCheckSample
    {
        public string Prefix = string.Empty;
        public Action Open = () => { };
        public Func<bool> IsOpen = () => false;
        public Func<bool> ParentOpen = () => true;
        public Action Close = () => { };
        public Func<int> RowCount = () => 0;
        public Func<int, bool> AcceptRows = _ => false;
        public Func<string>? Kind;
        public string? ExpectedKind;
        public bool RequireParentAfterClose;
        public bool AllowWrap;
        public bool CheckDescriptionRow;
        public bool BodyInsideByY;
    }

    private readonly record struct DetailSampleOutcome(bool Ok, int Rows, bool Inside);

    private static void AppendDetailReport(
        StringBuilder report,
        string key,
        LayoutTier tier,
        DetailSampleOutcome outcome)
    {
        report.AppendLine(
            key + "[" + tier.Name + "] rows=" + outcome.Rows
            + " inside=" + outcome.Inside
            + " ok=" + outcome.Ok);
    }

    private async Task<DetailSampleOutcome> CheckDetailSampleAsync(
        DetailCheckSample sample,
        Rect2 safeRect)
    {
        sample.Open();
        await TwoLayoutFramesAsync();

        Vector2 viewport = GetViewport().GetVisibleRect().Size;
        var viewportBounds = new Rect2(Vector2.Zero, viewport);
        string prefix = sample.Prefix + "Detail";
        string overlayPath = prefix + "Overlay";
        string panelPath = overlayPath + "/" + prefix + "Panel";
        string boxPath = panelPath + "/" + prefix + "VBox";
        Control overlay = _hud.GetNode<Control>(overlayPath);
        Control panel = _hud.GetNode<Control>(panelPath);
        Control scroll = _hud.GetNode<Control>(boxPath + "/" + prefix + "Scroll");
        Control body = _hud.GetNode<Control>(
            boxPath + "/" + prefix + "Scroll/" + prefix + "Body");
        Control closeButton = _hud.GetNode<Control>(
            boxPath + "/" + prefix + "Header/" + prefix + "CloseButton");

        Rect2 panelRect = panel.GetGlobalRect();
        Rect2 scrollRect = scroll.GetGlobalRect();
        Rect2 bodyRect = body.GetGlobalRect();
        Rect2 closeRect = closeButton.GetGlobalRect();
        int rows = sample.RowCount();

        bool visible = sample.IsOpen() && sample.ParentOpen() && overlay.Visible;
        bool panelInsideViewport = RectInside(panelRect, viewportBounds, 0.5f);
        bool panelInsideSafe = RectInside(panelRect, safeRect, 0.5f);
        bool panelSizeOk = Math.Abs(panelRect.Size.X - 760f) <= 0.5f
            && Math.Abs(panelRect.Size.Y - 420f) <= 0.5f;
        bool kindOk = true;
        if (sample.Kind is not null && sample.ExpectedKind is not null)
        {
            Control kind = _hud.GetNode<Control>(
                boxPath + "/" + prefix + "Header/" + prefix + "Kind");
            Rect2 kindRect = kind.GetGlobalRect();
            kindOk = sample.Kind() == sample.ExpectedKind
                && kind.Visible
                && kindRect.Size.X > 0f
                && kindRect.Size.Y > 0f
                && kindRect.Position.X >= panelRect.Position.X - 0.5f
                && kindRect.End.X <= panelRect.End.X + 0.5f;
        }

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

        bool labelsOk = body.GetChildCount() == rows && sample.AcceptRows(rows);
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
                bool textFits = sample.AllowWrap
                    ? (label.AutowrapMode == TextServer.AutowrapMode.WordSmart
                            && !label.ClipText)
                        || (label.ClipText
                            && label.TextOverrunBehavior == TextServer.OverrunBehavior.TrimEllipsis)
                    : label.ClipText
                        && label.TextOverrunBehavior == TextServer.OverrunBehavior.TrimEllipsis;
                bool layoutOk = label.Visible
                    && labelRect.Size.X > 0f
                    && labelRect.Size.Y > 0f
                    && labelRect.Position.X >= panelRect.Position.X - 0.5f
                    && labelRect.End.X <= panelRect.End.X + 0.5f
                    && labelRect.End.X <= scrollRect.End.X + 0.5f
                    && label.Size.X <= scroll.Size.X + 0.5f
                    && (sample.AllowWrap || label.Size.X <= body.Size.X + 0.5f)
                    && label.Size.Y + 0.5f >= label.GetCombinedMinimumSize().Y;
                labelsOk &= textFits && layoutOk;
            }
        }

        bool descriptionOk = true;
        if (sample.CheckDescriptionRow)
        {
            descriptionOk = false;
            if (body.GetChildCount() > 0 && body.GetChild(0) is HBoxContainer firstLine
                && firstLine.GetChildCount() >= 2
                && firstLine.GetChild(1) is Label firstValue)
            {
                descriptionOk = !firstValue.ClipText
                    && firstValue.AutowrapMode == TextServer.AutowrapMode.WordSmart
                    && !string.IsNullOrEmpty(firstValue.Text);
            }
        }

        bool bodyInside = sample.BodyInsideByY
            ? bodyRect.Size.Y > 0f
                && bodyRect.End.Y <= panelRect.End.Y + 0.5f
                && bodyRect.End.Y <= scrollRect.End.Y + 0.5f
            : bodyRect.Size.X > 0f
                && bodyRect.Position.X >= scrollRect.Position.X - 0.5f
                && bodyRect.End.X <= scrollRect.End.X + 0.5f
                && bodyRect.Position.Y >= scrollRect.Position.Y - 0.5f;
        bool inside = panelInsideViewport && panelInsideSafe && panelSizeOk;
        bool ok = visible && inside && kindOk && closeInside && closeHitOk
            && labelsOk && descriptionOk && bodyInside;

        sample.Close();
        await TwoLayoutFramesAsync();
        ok &= !sample.IsOpen() && !overlay.Visible;
        if (sample.RequireParentAfterClose)
        {
            ok &= sample.ParentOpen();
        }

        return new DetailSampleOutcome(ok, rows, inside);
    }
}
