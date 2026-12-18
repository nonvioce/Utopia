using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    private readonly record struct LayoutTier(string Name, int Width, int Height);

    private static readonly LayoutTier[] LayoutTiers =
    {
        new("1080x1920", 1080, 1920),
        new("1170x2532", 1170, 2532),
        new("1536x2048", 1536, 2048),
    };

    /// <summary>
    /// 第 55 批：三档分辨率布局门禁。验证 canvas_items + aspect=expand 下的
    /// 逻辑视口、SafeArea 兜底/刘海/手势条换算、主界面与面板无溢出/无重叠。
    /// </summary>
    private async Task<bool> CheckThreeResolutionLayoutsAsync(StringBuilder report)
    {
        bool ok = true;
        _hud.ClearSelection();
        _hud.OpenActions();
        await TwoLayoutFramesAsync();

        foreach (LayoutTier tier in LayoutTiers)
        {
            ok &= await CheckOneLayoutTierAsync(tier, report);
        }

        // 恢复设计基准，避免影响退出前的任何收尾逻辑。
        await ApplyLayoutSizeAsync(1080, 1920);
        _hud.OpenActions();
        _hud.ClearSelection();
        Control safeNode = _hud.GetNode<Control>("SafeMargin");
        if (safeNode is SafeArea safeArea)
        {
            safeArea.Refresh();
        }

        await TwoLayoutFramesAsync();
        FitCamera();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        return ok;
    }

    private async Task<bool> CheckOneLayoutTierAsync(LayoutTier tier, StringBuilder report)
    {
        _hud.ClearSelection();
        _hud.OpenActions();
        _hud.RefreshFeedBadge();
        _hud.RefreshHarvestBadge();
        _hud.RefreshWaterBadge();
        bool resized = await ApplyLayoutSizeAsync(tier.Width, tier.Height);
        Control safeNode = _hud.GetNode<Control>("SafeMargin");
        if (safeNode is not SafeArea safeArea)
        {
            report.AppendLine("layout[" + tier.Name + "] safe_area_script=False ok=False");
            return false;
        }

        safeArea.Refresh();
        await TwoLayoutFramesAsync();
        FitCamera();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        Vector2 viewport = GetViewport().GetVisibleRect().Size;
        Vector2 expectedViewport = ExpectedVisibleSize(tier.Width, tier.Height);
        bool viewportOk = resized
            && Math.Abs(viewport.X - expectedViewport.X) <= 2f
            && Math.Abs(viewport.Y - expectedViewport.Y) <= 2f;

        SafeArea.Insets fallback = new(
            SafeArea.FallbackLeft,
            SafeArea.FallbackTop,
            SafeArea.FallbackRight,
            SafeArea.FallbackBottom + SafeArea.ActionBarBottomBreathing);
        bool defaultSafeOk = safeArea.Applied == fallback;
        Rect2 safeRect = InsetsRect(viewport, safeArea.Applied);
        bool safeNodeOk = CheckSafeNodeBounds(safeNode, viewport);

        Control topBar = _hud.GetNode<Control>("SafeMargin/VBox/TopBar");
        Control actionBar = _hud.GetNode<Control>("SafeMargin/VBox/ActionBar");
        List<Control> chromeButtons = VisibleButtons(_hud);
        bool buttonsInside = ButtonsInsideRect(chromeButtons, safeRect);
        bool buttonsNoOverlap = ButtonsDoNotOverlap(chromeButtons);
        bool labelsInside = VisibleLabelsInsideSafeRect(_hud, safeRect);
        Rect2 topRect = topBar.GetGlobalRect();
        Rect2 actionRect = actionBar.GetGlobalRect();
        bool barsOk = RectInside(topRect, safeRect, 0.5f)
            && RectInside(actionRect, safeRect, 0.5f)
            && !topRect.Intersects(actionRect)
            && viewport.Y - actionRect.End.Y >= 72f
            && chromeButtons.Count >= 10;
        bool mainOk = safeNodeOk && buttonsInside && buttonsNoOverlap && labelsInside && barsOk;
        bool statsRowOk = await CheckTierStatsRowAsync(tier, safeRect, report);

        // —— 模拟刘海/挖孔/手势条：走 SafeArea.ApplySafeArea 同一路径 ——
        int physicalTop = tier.Height == 2532 ? 150 : 120;
        int physicalBottom = tier.Height == 2532 ? 96 : 72;
        int physicalLeft = tier.Width == 1536 ? 72 : 0;
        int physicalRight = 0;
        Vector2I origin = new(40, 24);
        Vector2I window = new(tier.Width, tier.Height);
        Rect2I systemSafe = new(
            origin.X + physicalLeft,
            origin.Y + physicalTop,
            window.X - physicalLeft - physicalRight,
            window.Y - physicalTop - physicalBottom);
        SafeArea.Insets expectedNotch = ExpectedInsets(
            viewport,
            window,
            origin,
            systemSafe);
        safeArea.ApplySafeArea(window, origin, systemSafe);
        await TwoLayoutFramesAsync();
        FitCamera();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        bool notchApplied = safeArea.Applied == expectedNotch;
        Rect2 notchRect = InsetsRect(viewport, safeArea.Applied);
        List<Control> notchButtons = VisibleButtons(_hud);
        bool notchInside = RectInside(topBar.GetGlobalRect(), notchRect, 0.5f)
            && RectInside(actionBar.GetGlobalRect(), notchRect, 0.5f)
            && ButtonsInsideRect(notchButtons, notchRect)
            && VisibleLabelsInsideSafeRect(_hud, notchRect);
        bool notchClear = ButtonsAvoidCutouts(
            notchButtons,
            viewport,
            window,
            physicalLeft,
            physicalTop,
            physicalRight,
            physicalBottom);
        bool notchOk = notchApplied && CheckSafeNodeBounds(safeNode, viewport)
            && notchInside && notchClear;

        // 恢复默认安全区再测两面底部面板。
        safeArea.Refresh();
        await TwoLayoutFramesAsync();
        FitCamera();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        (bool warehouseOk, string warehouseDetail) = await CheckTierWarehouseAsync(safeRect, topRect);
        (bool requestsOk, string requestsDetail) = await CheckTierRequestsAsync(safeRect, topRect);
        bool seedGridOk = await CheckTierSeedGridAsync(tier.Name, safeRect, report);
        bool helpOk = await CheckTierHelpAsync(tier, safeRect, report);
        bool townDetailOk = await CheckTierTownDetailAsync(tier, safeRect, report);
        bool tourDetailOk = await CheckTierTourDetailAsync(tier, safeRect, report);
        bool gatherDetailOk = await CheckTierGatherDetailAsync(tier, safeRect, report);
        bool vehicleDetailOk = await CheckTierVehicleDetailAsync(tier, safeRect, report);
        bool workerDetailOk = await CheckTierWorkerDetailAsync(tier, safeRect, report);
        bool recipeDetailOk = await CheckTierRecipeDetailAsync(tier, safeRect, report);
        bool animalDetailOk = await CheckTierAnimalDetailAsync(tier, safeRect, report);
        bool contestDetailOk = await CheckTierContestDetailAsync(tier, safeRect, report);
        bool requestDetailOk = await CheckTierRequestDetailAsync(tier, safeRect, report);
        bool buildDetailOk = await CheckTierBuildDetailAsync(tier, safeRect, report);
        bool cropDetailOk = await CheckTierCropDetailAsync(tier, safeRect, report);
        bool growthDetailOk = await CheckTierGrowthDetailAsync(tier, safeRect, report);
        bool itemDetailOk = await CheckTierItemDetailAsync(tier, safeRect, report);
        bool onboardingOk = await CheckTierOnboardingAsync(tier, safeRect, report);

        _hud.OpenActions();
        await TwoLayoutFramesAsync();

        bool tierOk = viewportOk && defaultSafeOk && mainOk && statsRowOk
            && notchOk && warehouseOk && requestsOk && seedGridOk && helpOk
            && townDetailOk && tourDetailOk && gatherDetailOk && vehicleDetailOk
            && workerDetailOk && recipeDetailOk && animalDetailOk && contestDetailOk
            && requestDetailOk && buildDetailOk && cropDetailOk && growthDetailOk
            && itemDetailOk && onboardingOk;
        report.AppendLine(
            "layout[" + tier.Name + "]"
            + " viewport=" + viewport.X.ToString("0.##") + "x" + viewport.Y.ToString("0.##")
            + " expected=" + expectedViewport.X.ToString("0.##") + "x" + expectedViewport.Y.ToString("0.##")
            + " viewport_ok=" + viewportOk
            + " safe=" + InsetsText(safeArea.Applied)
            + " default_safe=" + defaultSafeOk
            + " safe_node=" + safeNodeOk
            + " main=" + mainOk
            + "(btn_in=" + buttonsInside
            + " no_overlap=" + buttonsNoOverlap
            + " labels_in=" + labelsInside
            + " bars=" + barsOk
            + " buttons=" + chromeButtons.Count + ")"
            + " notch=" + notchOk
            + "(applied=" + notchApplied
            + " expected=" + InsetsText(expectedNotch)
            + " inside=" + notchInside
            + " clear=" + notchClear + ")"
            + " warehouse=" + warehouseOk + "[" + warehouseDetail + "]"
            + " requests=" + requestsOk + "[" + requestsDetail + "]"
            + " seedgrid=" + seedGridOk
            + " onboarding=" + onboardingOk
            + " ok=" + tierOk);
        if (!tierOk)
        {
            report.AppendLine(
                "  FAIL layout[" + tier.Name + "] resized=" + resized
                + " top=" + topRect + " action=" + actionRect + " safeRect=" + safeRect);
        }

        return tierOk;
    }

    private readonly record struct StatsRowCase(string Label, int Count, string? WeatherName);

    /// <summary>
    /// 第 56 / 57 批：三档分辨率下用「双徽标同现 + 金币 6 位」极限文案压顶栏。
    /// 除旧 999 态外，再加 4 位计数（1000）、固件上限量级（99999）与 2 字天气名「多云」，
    /// 验证 StatsRow 6 项同排、在安全区内、不重叠、正文不裁切且总量不超过顶栏可用宽。
    /// 所有预览只改显示，结束后从当前模拟恢复日期/天气/徽标。
    /// </summary>
    private static readonly StatsRowCase[] StatsRowCases =
    {
        new("both 999/999", 999, null),
        new("both 1000/1000", 1000, null),
        new("both 99999/99999 weather=多云", 99999, "多云"),
    };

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
        _hud.OpenActions();
        await TwoLayoutFramesAsync();
        string detail = "panel=" + panelRect.Position.X.ToString("0.#") + ","
            + panelRect.Position.Y.ToString("0.#") + " "
            + panelRect.Size.X.ToString("0.#") + "x" + panelRect.Size.Y.ToString("0.#")
            + " header_btns=" + headerButtons.Count
            + " cells=" + visibleCells;
        return (panelInside && headerOk && cellsOk, detail);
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

    /// <summary>
    /// 文本溢出探针：把真实的作物/委托名称与按钮文案替换成超长串，验证
    /// Label 走 TrimEllipsis、按钮不改变尺寸不撑破面板，随后恢复原文。
    /// </summary>
    private async Task<bool> CheckTextEllipsisAsync(StringBuilder report)
    {
        bool ok = true;
        _hud.OpenWarehouse();
        await TwoLayoutFramesAsync();
        Control grid = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel/WarehouseScroll/WarehouseGrid");
        Control scroll = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel/WarehouseScroll");
        Control warehousePanel = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel");
        bool cropOk = false;
        string cropDetail = "no-cell";
        if (grid.GetChildCount() > 0
            && grid.GetChild(0) is Control cell
            && cell.GetChildCount() > 0
            && cell.GetChild(0) is Control content
            && content.GetChildCount() > 1
            && content.GetChild(1) is Label cropName)
        {
            Vector2 cellSizeBefore = cell.Size;
            Rect2 panelBefore = warehousePanel.GetGlobalRect();
            string original = cropName.Text;
            bool behaviorOk = cropName.ClipText
                && cropName.TextOverrunBehavior == TextServer.OverrunBehavior.TrimEllipsis;
            cropName.Text = "胡萝卜玉米南瓜番茄胡萝卜玉米南瓜番茄胡萝卜玉米南瓜番茄";
            await TwoLayoutFramesAsync();
            Rect2 cellRect = cell.GetGlobalRect();
            Rect2 nameRect = cropName.GetGlobalRect();
            Rect2 panelRect = warehousePanel.GetGlobalRect();
            Rect2 scrollRect = scroll.GetGlobalRect();
            bool layoutOk = Math.Abs(cell.Size.X - cellSizeBefore.X) <= 0.5f
                && nameRect.Position.X >= cellRect.Position.X - 0.5f
                && nameRect.End.X <= cellRect.End.X + 0.5f
                && cellRect.Position.X >= scrollRect.Position.X - 0.5f
                && cellRect.End.X <= scrollRect.End.X + 0.5f
                && panelRect.Size.X <= panelBefore.Size.X + 0.5f
                && panelRect.End.X <= 1080f - 36f + 0.5f;
            cropOk = behaviorOk && layoutOk;
            cropDetail = "behavior=" + cropName.TextOverrunBehavior
                + " cell_w=" + cellRect.Size.X.ToString("0.#")
                + " name_w=" + nameRect.Size.X.ToString("0.#")
                + " panel_w=" + panelRect.Size.X.ToString("0.#")
                + " ok=" + cropOk;
            cropName.Text = original;
            await TwoLayoutFramesAsync();
        }

        if (!cropOk)
        {
            ok = false;
        }

        _hud.OpenRequests();
        await TwoLayoutFramesAsync();
        Control requestPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/RequestPanel");
        Control actionBar = _hud.GetNode<Control>("SafeMargin/VBox/ActionBar");
        Control requestScroll = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/RequestPanel/RequestVBox/RequestScroll");
        Control rows = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/RequestPanel/RequestVBox/RequestScroll/RequestRows");
        bool requestOk = false;
        bool buttonOk = false;
        string requestDetail = "no-row";
        string buttonDetail = "no-row";
        if (rows.GetChildCount() > 0
            && rows.GetChild(0) is VBoxContainer box
            && box.GetChildCount() > 1
            && box.GetChild(0) is HBoxContainer header
            && header.GetChildCount() >= 3
            && header.GetChild(0) is Label requestName
            && header.GetChild(2) is Button actionButton)
        {
            string originalName = requestName.Text;
            Vector2 rowSizeBefore = header.Size;
            Rect2 panelBefore = requestPanel.GetGlobalRect();
            bool nameBehavior = requestName.ClipText
                && requestName.TextOverrunBehavior == TextServer.OverrunBehavior.TrimEllipsis;
            requestName.Text = "农场早餐丰收集市农场早餐丰收集市农场早餐丰收集市";
            await TwoLayoutFramesAsync();
            Rect2 panelRect = requestPanel.GetGlobalRect();
            Rect2 headerRect = header.GetGlobalRect();
            Rect2 nameRect = requestName.GetGlobalRect();
            bool requestLayout = Math.Abs(header.Size.X - rowSizeBefore.X) <= 0.5f
                && nameRect.Position.X >= headerRect.Position.X - 0.5f
                && nameRect.End.X <= headerRect.End.X + 0.5f
                && headerRect.End.X <= panelRect.End.X + 0.5f
                && panelRect.Size.X <= panelBefore.Size.X + 0.5f
                && panelRect.End.X <= 1080f - 36f + 0.5f
                && panelRect.End.Y <= actionBar.GetGlobalRect().Position.Y + 0.5f;
            requestOk = nameBehavior && requestLayout;
            requestDetail = "behavior=" + requestName.TextOverrunBehavior
                + " row_w=" + header.Size.X.ToString("0.#")
                + " name_w=" + nameRect.Size.X.ToString("0.#")
                + " ok=" + requestOk;
            requestName.Text = originalName;
            await TwoLayoutFramesAsync();

            string originalButton = actionButton.Text;
            Vector2 buttonSizeBefore = actionButton.Size;
            bool buttonBehavior = actionButton.ClipText
                && actionButton.TextOverrunBehavior == TextServer.OverrunBehavior.TrimEllipsis;
            actionButton.Text = "接单交付已完成已过期缺货待接单进度剩月";
            await TwoLayoutFramesAsync();
            Rect2 panelRect2 = requestPanel.GetGlobalRect();
            Rect2 headerRect2 = header.GetGlobalRect();
            Rect2 buttonRect = actionButton.GetGlobalRect();
            buttonOk = buttonBehavior
                && Math.Abs(actionButton.Size.X - buttonSizeBefore.X) <= 0.5f
                && Math.Abs(actionButton.Size.Y - buttonSizeBefore.Y) <= 0.5f
                && buttonRect.Position.X >= headerRect2.Position.X - 0.5f
                && buttonRect.End.X <= headerRect2.End.X + 0.5f
                && headerRect2.End.X <= panelRect2.End.X + 0.5f;
            buttonDetail = "behavior=" + actionButton.TextOverrunBehavior
                + " w=" + actionButton.Size.X.ToString("0.#") + "/" + buttonSizeBefore.X.ToString("0.#")
                + " ok=" + buttonOk;
            actionButton.Text = originalButton;
            await TwoLayoutFramesAsync();
        }

        if (!requestOk || !buttonOk)
        {
            ok = false;
        }

        _hud.CloseRequests();
        _hud.OpenActions();
        await TwoLayoutFramesAsync();
        report.AppendLine("ellipsis_crop: " + cropDetail);
        report.AppendLine("ellipsis_request: " + requestDetail);
        report.AppendLine("ellipsis_button: " + buttonDetail);
        report.AppendLine("ellipsis_result=" + (ok ? "PASS" : "FAIL"));
        return ok;
    }

    private async Task<bool> ApplyLayoutSizeAsync(int width, int height)
    {
        Vector2I target = new(width, height);
        GetTree().Root.Size = target;
        DisplayServer.WindowSetSize(target);
        for (int i = 0; i < 5; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (GetTree().Root.Size == target)
            {
                await TwoLayoutFramesAsync();
                return true;
            }
        }

        return GetTree().Root.Size == target;
    }

    private async Task TwoLayoutFramesAsync()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private static Vector2 ExpectedVisibleSize(int width, int height)
    {
        const float baseWidth = 1080f;
        const float baseHeight = 1920f;
        float aspect = (float)width / height;
        float baseAspect = baseWidth / baseHeight;
        return aspect > baseAspect + 0.0001f
            ? new Vector2(baseHeight * aspect, baseHeight)
            : new Vector2(baseWidth, baseWidth / aspect);
    }

    private static SafeArea.Insets ExpectedInsets(
        Vector2 design,
        Vector2I window,
        Vector2I origin,
        Rect2I safe)
    {
        int left = SafeArea.FallbackLeft;
        int top = SafeArea.FallbackTop;
        int right = SafeArea.FallbackRight;
        int bottom = SafeArea.FallbackBottom;
        if (window.X > 0 && window.Y > 0 && safe.Size.X > 0 && safe.Size.Y > 0)
        {
            int insetLeft = safe.Position.X - origin.X;
            int insetTop = safe.Position.Y - origin.Y;
            int insetRight = origin.X + window.X - safe.End.X;
            int insetBottom = origin.Y + window.Y - safe.End.Y;
            bool inside = insetLeft >= 0 && insetTop >= 0 && insetRight >= 0 && insetBottom >= 0
                && insetLeft + insetRight < window.X
                && insetTop + insetBottom < window.Y;
            if (inside)
            {
                float sx = design.X / window.X;
                float sy = design.Y / window.Y;
                left = Math.Max(SafeArea.FallbackLeft, Mathf.RoundToInt(insetLeft * sx));
                top = Math.Max(SafeArea.FallbackTop, Mathf.RoundToInt(insetTop * sy));
                right = Math.Max(SafeArea.FallbackRight, Mathf.RoundToInt(insetRight * sx));
                bottom = Math.Max(SafeArea.FallbackBottom, Mathf.RoundToInt(insetBottom * sy));
            }
        }

        bottom += SafeArea.ActionBarBottomBreathing;
        int maxX = Math.Max(0, Mathf.RoundToInt(design.X / 3f));
        int maxY = Math.Max(0, Mathf.RoundToInt(design.Y / 3f));
        return new SafeArea.Insets(
            Math.Min(left, maxX),
            Math.Min(top, maxY),
            Math.Min(right, maxX),
            Math.Min(bottom, maxY));
    }

    private static Rect2 InsetsRect(Vector2 viewport, SafeArea.Insets insets) => new(
        insets.Left,
        insets.Top,
        viewport.X - insets.Left - insets.Right,
        viewport.Y - insets.Top - insets.Bottom);

    private static string InsetsText(SafeArea.Insets insets) =>
        insets.Left + "/" + insets.Top + "/" + insets.Right + "/" + insets.Bottom;

    private static bool RectInside(Rect2 inner, Rect2 outer, float tolerance)
    {
        return inner.Size.X > 0f && inner.Size.Y > 0f
            && inner.Position.X >= outer.Position.X - tolerance
            && inner.Position.Y >= outer.Position.Y - tolerance
            && inner.End.X <= outer.End.X + tolerance
            && inner.End.Y <= outer.End.Y + tolerance;
    }

    private static bool CheckSafeNodeBounds(Control safeNode, Vector2 viewport)
    {
        Rect2 r = safeNode.GetGlobalRect();
        return Math.Abs(r.Position.X) <= 0.5f
            && Math.Abs(r.Position.Y) <= 0.5f
            && Math.Abs(r.Size.X - viewport.X) <= 0.5f
            && Math.Abs(r.Size.Y - viewport.Y) <= 0.5f;
    }

    private static List<Control> VisibleButtons(Node root)
    {
        var result = new List<Control>();
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            Node node = stack.Pop();
            if (node is BaseButton button
                && button.IsVisibleInTree()
                && button.Size.X > 0f
                && button.Size.Y > 0f)
            {
                result.Add(button);
            }

            foreach (Node child in node.GetChildren())
            {
                stack.Push(child);
            }
        }

        return result;
    }

    private static bool ButtonsInsideRect(List<Control> buttons, Rect2 container)
    {
        for (int i = 0; i < buttons.Count; i++)
        {
            if (!RectInside(buttons[i].GetGlobalRect(), container, 0.5f))
            {
                return false;
            }
        }

        return true;
    }

    private static bool ButtonsDoNotOverlap(List<Control> buttons)
    {
        for (int i = 0; i < buttons.Count; i++)
        {
            Rect2 a = buttons[i].GetGlobalRect();
            for (int j = i + 1; j < buttons.Count; j++)
            {
                Rect2 b = buttons[j].GetGlobalRect();
                if (a.Intersects(b))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool ButtonsAvoidCutouts(
        List<Control> buttons,
        Vector2 viewport,
        Vector2I window,
        int physicalLeft,
        int physicalTop,
        int physicalRight,
        int physicalBottom)
    {
        float sx = viewport.X / window.X;
        float sy = viewport.Y / window.Y;
        float left = Mathf.Round(physicalLeft * sx);
        float top = Mathf.Round(physicalTop * sy);
        float right = Mathf.Round(physicalRight * sx);
        float bottom = Mathf.Round(physicalBottom * sy);
        var topCut = new Rect2(0f, 0f, viewport.X, top);
        var bottomCut = new Rect2(0f, viewport.Y - bottom, viewport.X, bottom);
        var leftCut = new Rect2(0f, 0f, left, viewport.Y);
        var rightCut = new Rect2(viewport.X - right, 0f, right, viewport.Y);
        for (int i = 0; i < buttons.Count; i++)
        {
            Rect2 r = buttons[i].GetGlobalRect();
            if ((top > 0f && r.Intersects(topCut))
                || (bottom > 0f && r.Intersects(bottomCut))
                || (left > 0f && r.Intersects(leftCut))
                || (right > 0f && r.Intersects(rightCut)))
            {
                return false;
            }
        }

        return true;
    }

    private static bool VisibleLabelsInsideSafeRect(Node root, Rect2 safeRect)
    {
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            Node node = stack.Pop();
            if (node is Label label
                && label.IsVisibleInTree()
                && label.Size.X > 0f
                && label.Size.Y > 0f
                && !HasScrollAncestor(label))
            {
                if (!RectInside(label.GetGlobalRect(), safeRect, 0.5f))
                {
                    return false;
                }
            }

            foreach (Node child in node.GetChildren())
            {
                stack.Push(child);
            }
        }

        return true;
    }

    private static bool VisibleLabelsInsideRect(Node root, Rect2 container)
    {
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            Node node = stack.Pop();
            if (node is Label label
                && label.IsVisibleInTree()
                && label.Size.X > 0f
                && label.Size.Y > 0f
                && !HasScrollAncestor(label))
            {
                if (!RectInside(label.GetGlobalRect(), container, 0.5f))
                {
                    return false;
                }
            }

            foreach (Node child in node.GetChildren())
            {
                stack.Push(child);
            }
        }

        return true;
    }

    private static bool HasScrollAncestor(Node node)
    {
        Node? parent = node.GetParent();
        while (parent is not null)
        {
            if (parent is ScrollContainer)
            {
                return true;
            }

            parent = parent.GetParent();
        }

        return false;
    }

    private static bool IsDescendantOf(Node node, Node ancestor)
    {
        Node? current = node;
        while (current is not null)
        {
            if (current == ancestor)
            {
                return true;
            }

            current = current.GetParent();
        }

        return false;
    }
}
