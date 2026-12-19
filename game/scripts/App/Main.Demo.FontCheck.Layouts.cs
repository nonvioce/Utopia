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
        Control tierActionRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ActionRow");
        (bool holdBarsOk, bool holdPreviewOk) = await CheckActionRowHoldProgressAsync(
            tierActionRow, actionBar, viewport);
        bool holdSoundOk = _audioService.HoldTickReady
            && _audioService.HoldTickOnSfxBus
            && _audioService.HoldDoneReady
            && _audioService.HoldDoneOnSfxBus;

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
            && holdBarsOk && holdPreviewOk && holdSoundOk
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
            + " hold_bars=" + holdBarsOk
            + " hold_preview=" + holdPreviewOk
            + " hold_sound=" + holdSoundOk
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



}
