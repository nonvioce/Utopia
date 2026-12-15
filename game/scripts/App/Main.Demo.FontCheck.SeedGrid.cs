using System;
using System.Text;
using System.Threading.Tasks;
using Funfun.Game.UI;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 每档分辨率打开种子面板：网格整体在安全区与底栏面板内、每格不撑破 4 列、
    /// 副行省略号生效且不压住主行/图标、触控高 ≥ 88。
    /// </summary>
    private async Task<bool> CheckTierSeedGridAsync(
        string tierName,
        Rect2 safeRect,
        StringBuilder report)
    {
        _hud.OpenSeeds();
        await TwoLayoutFramesAsync();
        Control actionBar = _hud.GetNode<Control>("SafeMargin/VBox/ActionBar");
        Control panel = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/SeedPanel");
        Control grid = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/SeedPanel/SeedGrid");
        Label title = _hud.GetNode<Label>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/SeedPanel/SeedHeader/SeedTitle");
        Control header = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/SeedPanel/SeedHeader");
        Control detailButton = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/SeedPanel/SeedHeader/SeedDetailButton");
        Rect2 actionRect = actionBar.GetGlobalRect();
        Rect2 panelRect = panel.GetGlobalRect();
        Rect2 gridRect = grid.GetGlobalRect();
        Rect2 headerRect = header.GetGlobalRect();
        Rect2 detailRect = detailButton.GetGlobalRect();

        int expectedCells = 0;
        IContentTable<CropDef> crops = _simHost.Simulation.Content.Crops;
        for (int i = 0; i < crops.Count; i++)
        {
            if (crops[i].Plantable)
            {
                expectedCells++;
            }
        }

        bool inside = _hud.SeedPanelOpen
            && panel.Visible
            && panelRect.Size.X > 0f
            && panelRect.Size.Y > 0f
            && grid.Visible
            && gridRect.Size.X > 0f
            && gridRect.Size.Y > 0f
            && RectInside(panelRect, safeRect, 0.5f)
            && RectInside(panelRect, actionRect, 0.5f)
            && RectInside(gridRect, safeRect, 0.5f)
            && RectInside(gridRect, panelRect, 0.5f);
        bool titleOk = title.Text.StartsWith("选择种子 · ", StringComparison.Ordinal)
            && title.Text.EndsWith("（按株扣费）", StringComparison.Ordinal);
        bool gridOk = _hud.SeedGridColumns == 4 && _hud.SeedCellCount == expectedCells;

        bool subOk = gridOk;
        bool cellOk = true;
        string detail = string.Empty;
        float minTouchHeight = float.MaxValue;
        int cells = 0;
        if (grid is not GridContainer gridContainer)
        {
            subOk = false;
            cellOk = false;
        }
        else
        {
            int hsep = gridContainer.GetThemeConstant("h_separation");
            foreach (Node child in gridContainer.GetChildren())
            {
                if (child is not Control cell || cell is not Button button)
                {
                    subOk = false;
                    cellOk = false;
                    continue;
                }

                cells++;
                Rect2 cellRect = cell.GetGlobalRect();
                minTouchHeight = Math.Min(minTouchHeight, cellRect.Size.Y);
                Vector2 minSize = cell.GetCombinedMinimumSize();
                bool cellInside = RectInside(cellRect, gridRect, 0.5f);
                bool cellNatural = minSize.X <= 180.5f && minSize.Y <= 140.5f
                    && cellRect.Size.X <= 180.5f && cellRect.Size.Y <= 140.5f;
                bool columnsFit = gridRect.Size.X + 0.5f
                    >= 4f * cellRect.Size.X + 3f * hsep;
                bool touchOk = cellRect.Size.Y >= 88f - 0.5f;

                if (cell.GetChildCount() == 0
                    || cell.GetChild(0) is not VBoxContainer content
                    || content.GetChildCount() < 3
                    || content.GetChild(0) is not TextureRect icon
                    || content.GetChild(1) is not Label nameLabel
                    || content.GetChild(2) is not Label subLabel)
                {
                    subOk = false;
                    cellOk = false;
                    if (detail.Length == 0)
                    {
                        detail = "structure_fail cell=" + cells;
                    }

                    continue;
                }

                Rect2 subRect = subLabel.GetGlobalRect();
                Rect2 nameRect = nameLabel.GetGlobalRect();
                Rect2 iconRect = icon.GetGlobalRect();
                bool subVisible = subLabel.IsVisibleInTree()
                    && subLabel.Text.Length > 0
                    && subRect.Size.X > 0f
                    && subRect.Size.Y > 0f;
                bool subBehavior = subLabel.ClipText
                    && subLabel.TextOverrunBehavior == TextServer.OverrunBehavior.TrimEllipsis;
                bool subInside = RectInside(subRect, cellRect, 0.5f);
                bool noOverlap = !subRect.Intersects(nameRect) && !subRect.Intersects(iconRect);
                Font? font = subLabel.GetThemeFont("font");
                int fontSize = subLabel.GetThemeFontSize("font_size");
                float naturalWidth = font?.GetStringSize(
                    subLabel.Text,
                    HorizontalAlignment.Left,
                    -1,
                    fontSize).X ?? 0f;
                bool widthOk = !subLabel.ClipText
                    ? subLabel.GetMinimumSize().X <= subRect.Size.X + 0.5f
                    : naturalWidth <= subRect.Size.X + 0.5f;

                bool one = subVisible && subBehavior && subInside && noOverlap
                    && widthOk && cellInside && cellNatural && columnsFit && touchOk;
                subOk &= subVisible && subBehavior && subInside && noOverlap && widthOk;
                cellOk &= cellInside && cellNatural && columnsFit && touchOk;
                if (!one && detail.Length == 0)
                {
                    detail = "cell" + cells
                        + " sub=" + subVisible + "/" + subBehavior + "/" + subInside + "/"
                        + noOverlap + "/" + widthOk
                        + " cell=" + cellInside + "/" + cellNatural + "/" + columnsFit + "/" + touchOk
                        + " naturalW=" + naturalWidth.ToString("0.0")
                        + " subW=" + subRect.Size.X.ToString("0.0")
                        + " cell=" + cellRect.Size.X.ToString("0.0")
                        + "x" + cellRect.Size.Y.ToString("0.0")
                        + " min=" + minSize.X.ToString("0.0") + "x" + minSize.Y.ToString("0.0");
                }
            }
        }

        bool seedHeaderInside = RectInside(headerRect, panelRect, 0.5f)
            && RectInside(detailRect, panelRect, 0.5f)
            && RectInside(detailRect, headerRect, 0.5f)
            && gridRect.Position.Y >= headerRect.End.Y - 0.5f;
        bool detailBtnOk = detailButton.Visible
            && detailButton is TouchTarget detailTouch
            && detailRect.Size.X >= 110f - 0.5f
            && detailTouch._HasPoint(new Vector2(
                detailRect.Size.X * 0.5f,
                detailRect.Size.Y * 0.5f - 43f))
            && detailTouch._HasPoint(new Vector2(
                detailRect.Size.X * 0.5f,
                detailRect.Size.Y * 0.5f + 43f));
        bool seedHeaderOk = seedHeaderInside && detailBtnOk;

        bool ok = inside && titleOk && gridOk && subOk && cellOk && cells == expectedCells
            && seedHeaderOk;
        _hud.OpenActions();
        await TwoLayoutFramesAsync();
        report.AppendLine(
            "seedgrid[" + tierName + "] cells=" + cells
            + " sub_ok=" + subOk
            + " inside=" + inside
            + " ok=" + ok);
        report.AppendLine(
            "seedheader[" + tierName + "] detail_btn=" + detailBtnOk
            + " inside=" + seedHeaderInside
            + " ok=" + seedHeaderOk);
        if (!ok)
        {
            report.AppendLine(
                "  FAIL seedgrid[" + tierName + "]"
                + " title_ok=" + titleOk
                + " grid_ok=" + gridOk
                + " cell_ok=" + cellOk
                + " header_ok=" + seedHeaderOk
                + " min_touch=" + minTouchHeight.ToString("0.0")
                + " panel=" + panelRect
                + " grid=" + gridRect
                + " header=" + headerRect
                + " detail_btn=" + detailRect
                + " detail=" + detail);
        }

        return ok;
    }

    /// <summary>超长作物名探针：主行注入 24 字长串，副行仍 TrimEllipsis、格宽不变、网格仍在面板内。</summary>
    private async Task<bool> CheckSeedGridLongNameAsync(StringBuilder report)
    {
        _hud.OpenSeeds();
        await TwoLayoutFramesAsync();
        Control panel = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/SeedPanel");
        Control grid = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/SeedPanel/SeedGrid");
        bool ok = false;
        string detail = "no-cell";
        if (grid.GetChildCount() > 0
            && grid.GetChild(0) is Control cell
            && cell.GetChildCount() > 0
            && cell.GetChild(0) is VBoxContainer content
            && content.GetChildCount() >= 3
            && content.GetChild(1) is Label nameLabel
            && content.GetChild(2) is Label subLabel)
        {
            Vector2 cellSizeBefore = cell.Size;
            Control cellPanel = panel;
            Rect2 panelBefore = cellPanel.GetGlobalRect();
            bool behaviorOk = subLabel.ClipText
                && subLabel.TextOverrunBehavior == TextServer.OverrunBehavior.TrimEllipsis
                && nameLabel.ClipText
                && nameLabel.TextOverrunBehavior == TextServer.OverrunBehavior.TrimEllipsis;
            string originalName = nameLabel.Text;
            const string longName = "胡萝卜玉米南瓜番茄草莓胡萝卜玉米南瓜番茄草莓番茄";
            nameLabel.Text = longName;
            await TwoLayoutFramesAsync();
            Rect2 cellRect = cell.GetGlobalRect();
            Rect2 panelRect = cellPanel.GetGlobalRect();
            Rect2 gridRect = grid.GetGlobalRect();
            Rect2 subRect = subLabel.GetGlobalRect();
            bool lengthOk = longName.Length == 24;
            bool widthOk = Math.Abs(cellRect.Size.X - cellSizeBefore.X) <= 0.5f
                && Math.Abs(cellRect.Size.Y - cellSizeBefore.Y) <= 0.5f;
            bool panelStable = Math.Abs(panelRect.Size.X - panelBefore.Size.X) <= 0.5f
                && Math.Abs(panelRect.Size.Y - panelBefore.Size.Y) <= 0.5f;
            bool gridInside = gridRect.Size.X > 0f
                && gridRect.Position.X >= panelRect.Position.X - 0.5f
                && gridRect.End.X <= panelRect.End.X + 0.5f
                && gridRect.Position.Y >= panelRect.Position.Y - 0.5f
                && gridRect.End.Y <= panelRect.End.Y + 0.5f
                && subRect.Position.X >= cellRect.Position.X - 0.5f
                && subRect.End.X <= cellRect.End.X + 0.5f;
            ok = behaviorOk && lengthOk && widthOk && panelStable && gridInside;
            detail = "behavior=" + subLabel.TextOverrunBehavior
                + " sub_clip=" + subLabel.ClipText
                + " name_len=" + longName.Length
                + " cell_w=" + cellRect.Size.X.ToString("0.#")
                + " cell_h=" + cellRect.Size.Y.ToString("0.#")
                + " panel_stable=" + panelStable
                + " inside=" + gridInside;
            nameLabel.Text = originalName;
            await TwoLayoutFramesAsync();
        }

        bool subBehaviorAfter = false;
        if (grid.GetChildCount() > 0
            && grid.GetChild(0) is Control restoredCell
            && restoredCell.GetChildCount() > 0
            && restoredCell.GetChild(0) is VBoxContainer restoredContent
            && restoredContent.GetChildCount() >= 3
            && restoredContent.GetChild(2) is Label restoredSub)
        {
            subBehaviorAfter = restoredSub.TextOverrunBehavior == TextServer.OverrunBehavior.TrimEllipsis;
        }

        _hud.OpenActions();
        await TwoLayoutFramesAsync();
        ok &= subBehaviorAfter;
        report.AppendLine("seedgrid_longname: " + detail + " restored_sub=" + subBehaviorAfter + " ok=" + ok);
        return ok;
    }
}
