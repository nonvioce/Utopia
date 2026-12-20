using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{

    private async Task<bool> CheckTierStatsRowAsync(
        LayoutTier tier,
        Rect2 safeRect,
        StringBuilder report)
    {
        Control topBar = _hud.GetNode<Control>("SafeMargin/VBox/TopBar");
        Control statsRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/TopBar/TopVBox/StatsRow");
        Control topRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/TopBar/TopVBox/TopRow");
        Control orderBar = _hud.GetNode<Control>(
            "SafeMargin/VBox/TopBar/TopVBox/OrderBar");
        Label gold = _hud.GetNode<Label>(
            "SafeMargin/VBox/TopBar/TopVBox/StatsRow/GoldChip/Row/Value");
        string originalGold = gold.Text;
        string originalWeatherLabel = _hud.WeatherLabelText;
        string originalWeatherTooltip = _hud.WeatherChipTooltip;

        bool ok = true;
        try
        {
            gold.Text = "金币 999999";
            foreach (StatsRowCase testCase in StatsRowCases)
            {
                _hud.PreviewHarvestBadge(testCase.Count);
                _hud.PreviewFeedBadge(testCase.Count, testCase.Count);
                _hud.PreviewWaterBadge(testCase.Count);
                if (testCase.WeatherName is null)
                {
                    _hud.RefreshWeather();
                }
                else
                {
                    _hud.PreviewWeatherName(testCase.WeatherName);
                }

                await TwoLayoutFramesAsync();
                ok &= CheckStatsRowLayout(
                    topBar,
                    statsRow,
                    topRow,
                    orderBar,
                    safeRect,
                    report,
                    tier.Name + " " + testCase.Label);
            }
        }
        finally
        {
            gold.Text = originalGold;
            _hud.RefreshWeather();
            _hud.RefreshHarvestBadge();
            _hud.RefreshFeedBadge();
            _hud.RefreshWaterBadge();
            await TwoLayoutFramesAsync();
        }

        // 恢复现场必须精确回到预览前的顶栏文案，避免污染后续截图/uiaudit 断言。
        bool restored = _hud.WeatherLabelText == originalWeatherLabel
            && _hud.WeatherChipTooltip == originalWeatherTooltip;
        report.AppendLine(
            "statsrow_restore[" + tier.Name + "]"
            + " weather=[" + _hud.WeatherLabelText + "]"
            + " tooltip=[" + _hud.WeatherChipTooltip + "]"
            + " restored=" + restored);
        return ok && restored;
    }

    private async Task<(bool Ok, string Detail)> CheckTierWarehouseAsync(Rect2 safeRect, Rect2 topRect)
    {
        _hud.OpenWarehouse();
        await TwoLayoutFramesAsync();
        Control panel = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel");
        Control header = _hud.GetNode<Control>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel/WarehouseHeader");
        Control scroll = _hud.GetNode<Control>("SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel/WarehouseScroll");
        Control grid = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel/WarehouseScroll/WarehouseGrid");
        Rect2 panelRect = panel.GetGlobalRect();
        Rect2 scrollRect = scroll.GetGlobalRect();
        bool panelInside = _hud.WarehouseOpen
            && panel.Visible
            && panelRect.Size.X > 0f
            && panelRect.Size.Y > 0f
            && RectInside(panelRect, safeRect, 1f)
            && !panelRect.Intersects(topRect);

        List<Control> headerButtons = VisibleButtons(header);
        bool headerOk = ButtonsInsideRect(headerButtons, panelRect)
            && ButtonsDoNotOverlap(headerButtons);

        bool cellsInside = true;
        bool cellsApart = true;
        int visibleCells = 0;
        var cellRects = new List<Rect2>();
        foreach (Node child in grid.GetChildren())
        {
            if (child is not Control cell || !cell.IsVisibleInTree() || cell.Size.X <= 0f)
            {
                continue;
            }

            Rect2 cellRect = cell.GetGlobalRect();
            if (!cellRect.Intersects(scrollRect))
            {
                continue;
            }

            visibleCells++;
            cellsInside &= cellRect.Position.X >= scrollRect.Position.X - 0.5f
                && cellRect.End.X <= scrollRect.End.X + 0.5f
                && cellRect.Position.X >= panelRect.Position.X - 0.5f
                && cellRect.End.X <= panelRect.End.X + 0.5f;
            for (int i = 0; i < cellRects.Count; i++)
            {
                cellsApart &= !cellRects[i].Intersects(cellRect);
            }

            cellRects.Add(cellRect);
        }

        bool cellsOk = cellsInside && cellsApart && visibleCells > 0
            && grid.GetGlobalRect().Position.X >= scrollRect.Position.X - 0.5f
            && grid.GetGlobalRect().End.X <= scrollRect.End.X + 0.5f;

        Control searchRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel/WarehouseSearchRow");
        LineEdit searchEdit = _hud.GetNode<LineEdit>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel/WarehouseSearchRow/SearchEdit");
        TouchTarget searchClear = _hud.GetNode<TouchTarget>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel/WarehouseSearchRow/SearchClearButton");
        Rect2 headerRect = header.GetGlobalRect();
        Rect2 searchRowRect = searchRow.GetGlobalRect();
        Rect2 searchEditRect = searchEdit.GetGlobalRect();
        Rect2 searchClearRect = searchClear.GetGlobalRect();
        bool searchRowOk = searchRow.Visible
            && searchRowRect.Size.X > 0f
            && searchRowRect.Size.Y > 0f
            && searchRowRect.Position.X >= panelRect.Position.X - 0.5f
            && searchRowRect.End.X <= panelRect.End.X + 0.5f
            && searchRowRect.Position.Y >= headerRect.End.Y - 0.5f
            && searchRowRect.End.Y <= scrollRect.Position.Y + 0.5f
            && !searchRowRect.Intersects(headerRect)
            && RectInside(searchRowRect, panelRect, 1f)
            && RectInside(searchEditRect, panelRect, 1f)
            && RectInside(searchClearRect, panelRect, 1f)
            && searchEdit.PlaceholderText == "搜索名称"
            && searchClear.Text == "清除";

        _hud.OpenActions();
        await TwoLayoutFramesAsync();
        string detail = "panel=" + panelRect.Position.X.ToString("0.#") + ","
            + panelRect.Position.Y.ToString("0.#") + " "
            + panelRect.Size.X.ToString("0.#") + "x" + panelRect.Size.Y.ToString("0.#")
            + " header_btns=" + headerButtons.Count
            + " cells=" + visibleCells
            + " search=" + searchRowOk;
        return (panelInside && headerOk && cellsOk && searchRowOk, detail);
    }

    private async Task<(bool Ok, string Detail)> CheckTierRequestsAsync(Rect2 safeRect, Rect2 topRect)
    {
        _hud.OpenRequests();
        await TwoLayoutFramesAsync();
        Control panel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/RequestPanel");
        Control scroll = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/RequestPanel/RequestVBox/RequestScroll");
        Control actionBar = _hud.GetNode<Control>("SafeMargin/VBox/ActionBar");
        Rect2 panelRect = panel.GetGlobalRect();
        Rect2 scrollRect = scroll.GetGlobalRect();
        bool panelInside = _hud.RequestPanelShown
            && panel.Visible
            && panelRect.Size.X > 0f
            && panelRect.Size.Y > 0f
            && RectInside(panelRect, safeRect, 1f)
            && !panelRect.Intersects(topRect)
            && panelRect.End.Y <= actionBar.GetGlobalRect().Position.Y + 0.5f;

        List<Control> panelButtons = VisibleButtons(panel);
        bool buttonsOk = true;
        int rowButtons = 0;
        var rowButtonRects = new List<Rect2>();
        foreach (Control button in panelButtons)
        {
            Rect2 r = button.GetGlobalRect();
            bool insideScroll = IsDescendantOf(button, scroll);
            if (insideScroll && !r.Intersects(scrollRect))
            {
                continue;
            }

            buttonsOk &= r.Position.X >= panelRect.Position.X - 0.5f
                && r.End.X <= panelRect.End.X + 0.5f;
            if (insideScroll)
            {
                rowButtons++;
                buttonsOk &= r.Position.X >= scrollRect.Position.X - 0.5f
                    && r.End.X <= scrollRect.End.X + 0.5f;
                if (r.Position.Y >= scrollRect.Position.Y - 0.5f
                    && r.End.Y <= scrollRect.End.Y + 0.5f)
                {
                    for (int i = 0; i < rowButtonRects.Count; i++)
                    {
                        buttonsOk &= !rowButtonRects[i].Intersects(r);
                    }

                    rowButtonRects.Add(r);
                }
            }
        }

        bool labelsOk = VisibleLabelsInsideRect(panel, panelRect);
        bool rowsOk = _hud.RequestRowCount > 0 && rowButtons > 0;
        _hud.CloseRequests();
        await TwoLayoutFramesAsync();
        string detail = "panel=" + panelRect.Position.X.ToString("0.#") + ","
            + panelRect.Position.Y.ToString("0.#") + " "
            + panelRect.Size.X.ToString("0.#") + "x" + panelRect.Size.Y.ToString("0.#")
            + " rows=" + _hud.RequestRowCount
            + " row_btns=" + rowButtons
            + " labels=" + labelsOk;
        return (panelInside && buttonsOk && labelsOk && rowsOk, detail);
    }
}
