using System.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Assets;
using Funfun.Game.Audio;
using Funfun.Game.Camera;
using Funfun.Game.Input;
using Funfun.Game.Sim;
using Funfun.Game.UI;
using Funfun.Game.World;
using Godot;


namespace Funfun.Game.App;

public partial class Main
{

    private async Task<bool> CheckChromeAndWarehouseAsync(ISimulation sim, StringBuilder report, Vector2 viewport, float bandTop, float bandBottom)
    {
        bool ok = true;
        Control topBar = _hud.GetNode<Control>("SafeMargin/VBox/TopBar");
        Control actionBar = _hud.GetNode<Control>("SafeMargin/VBox/ActionBar");
        float topBarBottom = topBar.GlobalPosition.Y + topBar.Size.Y;
        float actionBarBottom = actionBar.GlobalPosition.Y + actionBar.Size.Y;

        // 第 44 批：未选中时底栏只留 5 个 tab + 一行提示，默认高度 ≤ 屏幕 18%。
        _hud.ClearSelection();
        _hud.OpenActions();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Control bottomActionRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ActionRow");
        Control selectionHint = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/SelectionHint");
        actionBarBottom = actionBar.GlobalPosition.Y + actionBar.Size.Y;
        float defaultBottomRatio = actionBar.Size.Y / viewport.Y;
        bool defaultBottomOk = actionBar.Size.Y > 0f
            && defaultBottomRatio <= 0.18f + 0.0005f
            && selectionHint.Visible
            && !bottomActionRow.Visible;

        bool barsInside = topBar.GlobalPosition.Y >= -0.5f
            && topBarBottom <= viewport.Y + 0.5f
            && actionBar.GlobalPosition.Y >= -0.5f
            && actionBarBottom <= viewport.Y + 0.5f
            && actionBarBottom > actionBar.GlobalPosition.Y;
        bool bandOk = bandTop >= 0f && bandBottom >= 0f && bandTop + bandBottom < viewport.Y;
        // 底栏下沿必须留出呼吸区（SafeArea 兜底 56 + 32），贴屏幕边就会裁切。
        // 这个检查同时守住截图里「按钮下沿被切」的回归。
        const float BottomBarMinGap = 72f;
        float bottomGap = viewport.Y - actionBarBottom;
        bool bottomGapOk = bottomGap >= BottomBarMinGap;
        if (!barsInside || !bandOk || !bottomGapOk || !defaultBottomOk)
        {
            ok = false;
        }

        report.AppendLine(
            "bottom_default: height=" + actionBar.Size.Y.ToString("0.0")
            + " ratio=" + defaultBottomRatio.ToString("0.###")
            + " hint=" + selectionHint.Visible
            + " action_row=" + bottomActionRow.Visible
            + " ok=" + defaultBottomOk);
        bool touchOk = CheckTouchTargets(_hud, report);
        if (!touchOk)
        {
            ok = false;
        }

        // 白色 Logo 不能被顶栏裁切：标题必须完整落在顶栏内、也在屏幕内。
        Control titleLabel = _hud.GetNode<Control>("SafeMargin/VBox/TopBar/TopVBox/TopRow/TitleLabel");
        bool titleInside = titleLabel.GlobalPosition.X >= topBar.GlobalPosition.X - 0.5f
            && titleLabel.GlobalPosition.Y >= topBar.GlobalPosition.Y - 0.5f
            && titleLabel.GlobalPosition.X + titleLabel.Size.X <= viewport.X + 0.5f
            && titleLabel.GlobalPosition.Y + titleLabel.Size.Y <= topBarBottom + 0.5f;
        if (!titleInside)
        {
            ok = false;
        }

        // 第 42 批：顶栏 4 个 StatChip 必须落在顶栏内，不能被日期/天气文案撑出屏幕。
        Control statsRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/TopBar/TopVBox/StatsRow");
        bool statsInside = statsRow.Size.X > 0f
            && statsRow.GlobalPosition.X >= topBar.GlobalPosition.X - 0.5f
            && statsRow.GlobalPosition.X + statsRow.Size.X
                <= topBar.GlobalPosition.X + topBar.Size.X + 0.5f;

        // 第 46 批：待收获徽标必须落在顶栏横排内、竖屏不出界，且不压天气按钮/订单条。
        // 第 50 批：饥饿动物徽标与待收获徽标同排出现时也不得重叠、不得撑出 StatsRow。
        // 第 61 批：新增一键浇水徽标，三徽标常规计数同排出现。
        _hud.PreviewHarvestBadge(9);
        _hud.PreviewFeedBadge(2, 5);
        _hud.PreviewWaterBadge(3);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Control harvestBadge = _hud.GetNode<Control>(
            "SafeMargin/VBox/TopBar/TopVBox/StatsRow/HarvestBadge");
        Control feedBadge = _hud.GetNode<Control>(
            "SafeMargin/VBox/TopBar/TopVBox/StatsRow/FeedBadge");
        Control waterBadge = _hud.GetNode<Control>(
            "SafeMargin/VBox/TopBar/TopVBox/StatsRow/WaterBadge");
        Control weatherChip = _hud.GetNode<Control>(
            "SafeMargin/VBox/TopBar/TopVBox/StatsRow/WeatherChip");
        Control orderBar = _hud.GetNode<Control>(
            "SafeMargin/VBox/TopBar/TopVBox/OrderBar");
        Control topRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/TopBar/TopVBox/TopRow");
        Rect2 badgeRect = harvestBadge.GetGlobalRect();
        Rect2 feedRect = feedBadge.GetGlobalRect();
        Rect2 waterRect = waterBadge.GetGlobalRect();
        Rect2 badgeWeatherRect = weatherChip.GetGlobalRect();
        Rect2 topRowRect = topRow.GetGlobalRect();
        float statsRight = statsRow.GlobalPosition.X + statsRow.Size.X;
        bool badgeInside = BadgeInsideRect(harvestBadge, badgeRect, topBar, topBarBottom, statsRight, viewport);
        bool feedInside = BadgeInsideRect(feedBadge, feedRect, topBar, topBarBottom, statsRight, viewport);
        bool waterInside = BadgeInsideRect(waterBadge, waterRect, topBar, topBarBottom, statsRight, viewport);
        bool badgesSameRow = Math.Abs(feedRect.Position.Y - badgeRect.Position.Y) <= 0.5f
            && Math.Abs(feedRect.End.Y - badgeRect.End.Y) <= 0.5f
            && Math.Abs(waterRect.Position.Y - badgeRect.Position.Y) <= 0.5f
            && Math.Abs(waterRect.End.Y - badgeRect.End.Y) <= 0.5f;
        bool badgesApart = !badgeRect.Intersects(feedRect)
            && !badgeRect.Intersects(waterRect)
            && !feedRect.Intersects(waterRect);
        bool badgesNoTopRow = !badgeRect.Intersects(topRowRect)
            && !feedRect.Intersects(topRowRect)
            && !waterRect.Intersects(topRowRect);
        bool badgeWeatherOk = !badgeRect.Intersects(badgeWeatherRect);
        bool feedWeatherOk = !feedRect.Intersects(badgeWeatherRect);
        bool waterWeatherOk = !waterRect.Intersects(badgeWeatherRect);
        bool badgeOrderOk = !orderBar.Visible || !badgeRect.Intersects(orderBar.GetGlobalRect());
        bool feedOrderOk = !orderBar.Visible || !feedRect.Intersects(orderBar.GetGlobalRect());
        bool waterOrderOk = !orderBar.Visible || !waterRect.Intersects(orderBar.GetGlobalRect());
        if (!badgeInside || !feedInside || !waterInside || !badgesSameRow || !badgesApart
            || !badgesNoTopRow || !badgeWeatherOk || !feedWeatherOk || !waterWeatherOk
            || !badgeOrderOk || !feedOrderOk || !waterOrderOk)
        {
            ok = false;
        }

        report.AppendLine(
            "harvest_badge: rect=" + badgeRect.Position.X.ToString("0.0") + ","
            + badgeRect.Position.Y.ToString("0.0") + " "
            + badgeRect.Size.X.ToString("0.0") + "x" + badgeRect.Size.Y.ToString("0.0")
            + " inside=" + badgeInside + " weather_ok=" + badgeWeatherOk
            + " order_ok=" + badgeOrderOk);
        report.AppendLine(
            "feed_badge: rect=" + feedRect.Position.X.ToString("0.0") + ","
            + feedRect.Position.Y.ToString("0.0") + " "
            + feedRect.Size.X.ToString("0.0") + "x" + feedRect.Size.Y.ToString("0.0")
            + " inside=" + feedInside + " same_row=" + badgesSameRow
            + " apart=" + badgesApart + " no_top_row=" + badgesNoTopRow
            + " stats_right=" + statsRight.ToString("0.0")
            + " weather_ok=" + feedWeatherOk + " order_ok=" + feedOrderOk
            + " both_inside=" + (badgeInside && feedInside));
        report.AppendLine(
            "water_badge: rect=" + waterRect.Position.X.ToString("0.0") + ","
            + waterRect.Position.Y.ToString("0.0") + " "
            + waterRect.Size.X.ToString("0.0") + "x" + waterRect.Size.Y.ToString("0.0")
            + " inside=" + waterInside + " same_row=" + badgesSameRow
            + " apart=" + badgesApart + " no_top_row=" + badgesNoTopRow
            + " weather_ok=" + waterWeatherOk + " order_ok=" + waterOrderOk
            + " water_text=[" + _hud.WaterBadgeText + "]"
            + " water_tip=[" + _hud.WaterBadgeTooltip + "]");
        var safeArea = _hud.GetNode<SafeArea>("SafeMargin");
        Rect2 safeRect = new(
            safeArea.Applied.Left,
            safeArea.Applied.Top,
            viewport.X - safeArea.Applied.Left - safeArea.Applied.Right,
            viewport.Y - safeArea.Applied.Top - safeArea.Applied.Bottom);
        bool statsRowOk = CheckStatsRowLayout(
            topBar,
            statsRow,
            topRow,
            orderBar,
            safeRect,
            report,
            "1080x1920 three 9/2/3");
        if (!statsRowOk)
        {
            ok = false;
        }

        _hud.RefreshHarvestBadge();
        _hud.RefreshFeedBadge();
        _hud.RefreshWaterBadge();

        // 底栏 5 个主行动按钮（含图标）必须完整落在 ActionBar 内。
        Control actionRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ActionRow");
        bool actionButtonsInside = true;
        foreach (string buttonName in new[]
        {
            "CurrentSeedButton", "PlantButton", "WaterButton", "HarvestButton", "SellButton",
        })
        {
            Control button = _hud.GetNode<Control>(
                "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ActionRow/" + buttonName);
            Rect2 rect = button.GetGlobalRect();
            actionButtonsInside &= rect.Size.X > 0f
                && rect.Position.X >= actionBar.GlobalPosition.X - 0.5f
                && rect.End.X <= actionBar.GlobalPosition.X + actionBar.Size.X + 0.5f
                && rect.End.Y <= actionBarBottom + 0.5f;
        }

        (bool holdBarsOk, bool holdPreviewOk) = await CheckActionRowHoldProgressAsync(
            actionRow, actionBar, viewport);
        bool holdSoundOk = _audioService.HoldTickReady
            && _audioService.HoldTickOnSfxBus
            && _audioService.HoldDoneReady
            && _audioService.HoldDoneOnSfxBus;

        if (!statsInside || !actionButtonsInside || !holdBarsOk || !holdPreviewOk || !holdSoundOk)
        {
            ok = false;
        }

        // 雨幕层必须在 UI 层下面，否则雨丝会盖住按钮和文字。
        var atmosphereLayer = GetNode<CanvasLayer>("Atmosphere");
        var uiLayer = GetNode<CanvasLayer>("UI");
        bool layersOk = atmosphereLayer.Layer < uiLayer.Layer;
        if (!layersOk)
        {
            ok = false;
        }

        // 仓库面板：Header + 两行格子必须落在固定 258 高的 PanelBody 内；
        // 第 37 批的数量滑条、1/10/全部 预设与卖出按钮不能被顶出底栏。
        _hud.OpenWarehouse();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        // 再等一帧让底栏 Container 完成布局，Tab 指示条才会贴到最终 tab 矩形。
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Control panelBody = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody");
        Control warehousePanel = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel");
        Rect2 warehouseRect = warehousePanel.GetGlobalRect();
        string[] quantityControls =
        {
            "FilterOption", "SortOption",
            "QuantityValue", "QtyOneButton", "QtyTenButton", "QtyAllButton",
            "QuantitySlider", "SellButton",
        };
        float panelBodyBottom = panelBody.GlobalPosition.Y + panelBody.Size.Y;
        float warehouseBottom = warehousePanel.GlobalPosition.Y + warehousePanel.Size.Y;
        bool warehouseFits = warehousePanel.Size.Y > 0f && warehouseBottom <= panelBodyBottom + 0.5f;
        bool quantityControlsInside = true;
        foreach (string controlName in quantityControls)
        {
            Control control = _hud.GetNode<Control>(
                "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel/WarehouseHeader/"
                + controlName);
            Rect2 rect = control.GetGlobalRect();
            quantityControlsInside &= rect.Size.X > 0f
                && rect.Size.Y > 0f
                && rect.Position.X >= warehousePanel.GlobalPosition.X - 0.5f
                && rect.Position.Y >= warehousePanel.GlobalPosition.Y - 0.5f
                && rect.End.X <= warehousePanel.GlobalPosition.X + warehousePanel.Size.X + 0.5f
                && rect.End.Y <= actionBarBottom + 0.5f;
        }

        // 第 89 批：搜索行夹在 WarehousHeader 与 WarehouseScroll 之间，不压头部、不越界。
        Control warehouseHeader = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel/WarehouseHeader");
        Control warehouseScroll = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel/WarehouseScroll");
        Control warehouseSearchRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel/WarehouseSearchRow");
        LineEdit warehouseSearchEdit = _hud.GetNode<LineEdit>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel/WarehouseSearchRow/SearchEdit");
        TouchTarget warehouseSearchClear = _hud.GetNode<TouchTarget>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel/WarehouseSearchRow/SearchClearButton");
        Rect2 warehouseHeaderRect = warehouseHeader.GetGlobalRect();
        Rect2 warehouseScrollRect = warehouseScroll.GetGlobalRect();
        Rect2 warehouseSearchRowRect = warehouseSearchRow.GetGlobalRect();
        Rect2 warehouseSearchEditRect = warehouseSearchEdit.GetGlobalRect();
        Rect2 warehouseSearchClearRect = warehouseSearchClear.GetGlobalRect();
        bool warehouseSearchOk = warehouseSearchRow.Visible
            && warehouseSearchRowRect.Size.X > 0f
            && warehouseSearchRowRect.Size.Y > 0f
            && warehouseSearchRowRect.Position.X >= warehousePanel.GlobalPosition.X - 0.5f
            && warehouseSearchRowRect.End.X <= warehousePanel.GlobalPosition.X + warehousePanel.Size.X + 0.5f
            && warehouseSearchRowRect.Position.Y >= warehouseHeaderRect.End.Y - 0.5f
            && warehouseSearchRowRect.End.Y <= warehouseScrollRect.Position.Y + 0.5f
            && warehouseSearchRowRect.End.Y <= actionBarBottom + 0.5f
            && !warehouseSearchRowRect.Intersects(warehouseHeaderRect)
            && warehouseSearchEditRect.Position.X >= warehousePanel.GlobalPosition.X - 0.5f
            && warehouseSearchEditRect.End.X <= warehousePanel.GlobalPosition.X + warehousePanel.Size.X + 0.5f
            && warehouseSearchClearRect.Position.X >= warehousePanel.GlobalPosition.X - 0.5f
            && warehouseSearchClearRect.End.X <= warehousePanel.GlobalPosition.X + warehousePanel.Size.X + 0.5f
            && warehouseSearchClearRect.Size.X >= 88f - 0.5f
            && warehouseSearchEdit.PlaceholderText == "搜索名称"
            && warehouseSearchClear.Text == "清除";

        _hud.SetWarehouseQuantity(2);
        bool quantityUiOk = _hud.SelectedWarehouseQuantity == 2
            && _hud.WarehouseQuantityText == "×2";
        bool warehouseSelectorsOk = _hud.WarehouseFilter == "all"
            && _hud.WarehouseSort == "qty"
            && _hud.WarehouseFilterOptionText == "全部"
            && _hud.WarehouseSortOptionText == "数量↓";

        // Tab 指示条：宽度贴当前 tab、X 对齐，且索引与底栏模式一致。
        Control warehouseTab = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/TabsRow/WarehouseTab");
        bool tabIndicatorOk = _hud.TabIndicatorIndex == 1
            && _hud.TabIndicatorWidth == Mathf.RoundToInt(warehouseTab.Size.X)
            && _hud.TabIndicatorX == Mathf.RoundToInt(warehouseTab.Position.X);
        if (!warehouseFits || !quantityControlsInside || !warehouseSearchOk || !quantityUiOk
            || !warehouseSelectorsOk || !tabIndicatorOk)
        {
            ok = false;
        }

        // 天气/季节浮层：面板、关闭按钮与三块文案必须完整落在竖屏内。
        _hud.OpenWeatherDetail();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Control weatherPanel = _hud.GetNode<Control>("WeatherOverlay/WeatherPanel");
        Rect2 weatherRect = weatherPanel.GetGlobalRect();
        bool weatherFits = _hud.WeatherDetailOpen
            && weatherRect.Size.X > 0f
            && weatherRect.Size.Y > 0f
            && weatherRect.Position.X >= -0.5f
            && weatherRect.Position.Y >= -0.5f
            && weatherRect.End.X <= viewport.X + 0.5f
            && weatherRect.End.Y <= viewport.Y + 0.5f;
        string[] weatherControls =
        {
            "WeatherVBox/HeaderRow/WeatherCloseButton",
            "WeatherVBox/WeatherThisWeek",
            "WeatherVBox/WeatherNextWeek",
            "WeatherVBox/WeatherSeason",
            "WeatherVBox/WeatherCropsTitle",
        };
        bool weatherControlsInside = true;
        foreach (string controlPath in weatherControls)
        {
            Control control = weatherPanel.GetNode<Control>(controlPath);
            Rect2 rect = control.GetGlobalRect();
            weatherControlsInside &= rect.Size.X > 0f
                && rect.Size.Y > 0f
                && rect.Position.X >= weatherRect.Position.X - 0.5f
                && rect.Position.Y >= weatherRect.Position.Y - 0.5f
                && rect.End.X <= weatherRect.End.X + 0.5f
                && rect.End.Y <= weatherRect.End.Y + 0.5f;
        }

        _hud.CloseWeatherDetail();
        bool weatherClosed = !_hud.WeatherDetailOpen;
        if (!weatherFits || !weatherControlsInside || !weatherClosed)
        {
            ok = false;
        }

        // 顶栏新增的菜单按钮不能被挤出顶栏；系统面板打开后必须完整落在竖屏内。
        Control menuButton = _hud.GetNode<Control>(
            "SafeMargin/VBox/TopBar/TopVBox/TopRow/MenuButton");
        bool menuInside = menuButton.Size.X > 0f
            && menuButton.GlobalPosition.Y >= topBar.GlobalPosition.Y - 0.5f
            && menuButton.GlobalPosition.Y + menuButton.Size.Y <= topBarBottom + 0.5f;
        Control storyButton = _hud.GetNode<Control>(
            "SafeMargin/VBox/TopBar/TopVBox/TopRow/StoryButton");
        bool storyButtonInside = storyButton.Size.X > 0f
            && storyButton.GlobalPosition.Y >= topBar.GlobalPosition.Y - 0.5f
            && storyButton.GlobalPosition.Y + storyButton.Size.Y <= topBarBottom + 0.5f
            && storyButton.GlobalPosition.X + storyButton.Size.X <= viewport.X + 0.5f;
        // 槽位区用最长的合法文案量布局：保存时间 + 金币 + 游戏日期，避免空档文本太短造成假绿。
        string[] slotSamples =
        {
            "槽位 1 · 保存时间 12-12 21:05\n金币 1200 · Y1 M1 W1 09:00",
            "槽位 2 · 保存时间 12-12 21:06\n金币 1450 · Y1 M1 W1 10:00",
            "槽位 3\n空档",
        };
        _hud.RefreshSlots(
            slotSamples,
            new[] { true, true, false },
            "自动存档 · 保存时间 12-12 21:07\n金币 1700 · Y1 M1 W1 11:00",
            true);
        _hud.OpenSystemPanel("自动存档 · 保存时间 12-12 21:07\n金币 1700 · Y1 M1 W1 11:00");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Control systemPanel = _hud.GetNode<Control>("SystemOverlay/SystemPanel");
        Rect2 systemRect = systemPanel.GetGlobalRect();
        bool systemInside = systemPanel.Visible
            && systemRect.Size.X > 0f
            && systemRect.Size.Y > 0f
            && systemRect.Position.X >= -0.5f
            && systemRect.Position.Y >= -0.5f
            && systemRect.End.X <= viewport.X + 0.5f
            && systemRect.End.Y <= viewport.Y + 0.5f
            && Mathf.Abs(systemRect.Size.X - 660f) <= 0.5f;
        // 系统面板菜单 3 列 14 按钮后，所有按钮矩形都必须仍在面板内。
        string[] systemButtonNames =
        {
            "ShopButton", "RequestButton", "SkillShopButton", "BibleButton", "WorkerButton",
            "GatherButton", "VehicleButton", "GrowthButton", "TownButton", "TourButton",
            "ContestButton", "ModsButton", "HelpButton", "CloseButton",
        };
        bool systemButtonsInside = true;
        foreach (string buttonName in systemButtonNames)
        {
            Control button = _hud.GetNode<Control>(
                "SystemOverlay/SystemPanel/SystemVBox/SystemButtons/" + buttonName);
            Rect2 buttonRect = button.GetGlobalRect();
            systemButtonsInside &= buttonRect.Size.X > 0f
                && buttonRect.Size.Y > 0f
                && buttonRect.Position.X >= systemRect.Position.X - 0.5f
                && buttonRect.Position.Y >= systemRect.Position.Y - 0.5f
                && buttonRect.End.X <= systemRect.End.X + 0.5f
                && buttonRect.End.Y <= systemRect.End.Y + 0.5f;
        }

        // 音量区：三条滑条与百分比标签必须落在系统面板内，不能被槽位区与菜单挤出去。
        string[] audioControlNames =
        {
            "MasterSlider", "MasterValue", "SfxSlider", "SfxValue", "MusicSlider", "MusicValue",
        };
        bool systemAudioInside = _hud.AudioControlsReady;
        foreach (string controlName in audioControlNames)
        {
            Control control = _hud.GetNode<Control>(
                "SystemOverlay/SystemPanel/SystemVBox/AudioGrid/" + controlName);
            Rect2 controlRect = control.GetGlobalRect();
            systemAudioInside &= controlRect.Size.X > 0f
                && controlRect.Size.Y > 0f
                && controlRect.Position.X >= systemRect.Position.X - 0.5f
                && controlRect.Position.Y >= systemRect.Position.Y - 0.5f
                && controlRect.End.X <= systemRect.End.X + 0.5f
                && controlRect.End.Y <= systemRect.End.Y + 0.5f;
        }

        string slotLayoutDetail;
        bool systemSlotsInside = MeasureSystemSlotLayout(
            systemPanel,
            systemRect,
            out slotLayoutDetail);

        // 音量「重置默认」按钮、静音开关与当前 BGM 文案一起落在系统面板内。
        Control resetAudio = _hud.GetNode<Control>(
            "SystemOverlay/SystemPanel/SystemVBox/AudioHeader/ResetAudioButton");
        systemAudioInside &= _hud.ResetAudioReady && Inside(resetAudio, systemRect);
        Control muteToggle = _hud.GetNode<Control>(
            "SystemOverlay/SystemPanel/SystemVBox/AudioHeader/MuteToggle");
        systemAudioInside &= _hud.MuteToggleReady && Inside(muteToggle, systemRect);
        Control bgmInfo = _hud.GetNode<Control>(
            "SystemOverlay/SystemPanel/SystemVBox/BgmInfo");
        systemAudioInside &= Inside(bgmInfo, systemRect)
            && _hud.BgmText.StartsWith("当前音乐：", StringComparison.Ordinal)
            && _hud.BgmText.Length > "当前音乐：".Length;
        Control screenShakeToggle = _hud.GetNode<Control>(
            "SystemOverlay/SystemPanel/SystemVBox/ScreenShakeToggle");
        bool systemShakeInside = _hud.ScreenShakeToggleReady
            && Inside(screenShakeToggle, systemRect)
            && _hud.ScreenShakeText.StartsWith("屏幕震动：", StringComparison.Ordinal);
        Control shortcutTable = _hud.GetNode<Control>(
            "SystemOverlay/SystemPanel/SystemVBox/ShortcutTable");
        bool systemShortcutsInside = _hud.ShortcutTableReady
            && Inside(shortcutTable, systemRect)
            && _hud.ShortcutTableText == Hud.ShortcutTableExpected;

        // 删档确认浮层：标题/说明/取消/删除完整在面板与竖屏内，取消后收起。
        bool deleteConfirmInside = await MeasureDeleteConfirmLayoutAsync(viewport);
        _hud.CloseSystemPanel();

        // Mod 面板：摘要/列表/关闭按钮必须完整落在竖屏内，且可正常开合。
        _hud.OpenMods();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Control modsPanel = _hud.GetNode<Control>("ModsOverlay/ModsPanel");
        Control modsClose = _hud.GetNode<Control>(
            "ModsOverlay/ModsPanel/ModsVBox/HeaderRow/ModsCloseButton");
        Rect2 modsRect = modsPanel.GetGlobalRect();
        Rect2 modsCloseRect = modsClose.GetGlobalRect();
        bool modsPanelInside = _hud.ModsOpen
            && modsRect.Size.X > 0f
            && modsRect.Size.Y > 0f
            && modsRect.Position.X >= -0.5f
            && modsRect.Position.Y >= -0.5f
            && modsRect.End.X <= viewport.X + 0.5f
            && modsRect.End.Y <= viewport.Y + 0.5f
            && modsCloseRect.End.X <= modsRect.End.X + 0.5f
            && modsCloseRect.End.Y <= modsRect.End.Y + 0.5f;
        bool modsRows = _hud.ModsRowCount > 0;
        _hud.CloseMods();
        bool modsClosed = !_hud.ModsOpen;

        bool resumePromptInside = await MeasureResumePromptLayoutAsync();
        if (!menuInside || !storyButtonInside || !systemInside || !systemButtonsInside
            || !systemAudioInside || !systemShakeInside || !systemShortcutsInside || !systemSlotsInside
            || !deleteConfirmInside
            || !resumePromptInside
            || !modsPanelInside || !modsRows || !modsClosed)
        {
            ok = false;
        }
        report.AppendLine(
            "viewport=" + viewport.X.ToString("0") + "x" + viewport.Y.ToString("0")
            + " topBarBottom=" + topBarBottom.ToString("0.0")
            + " actionBarBottom=" + actionBarBottom.ToString("0.0")
            + " bandTop=" + bandTop.ToString("0.0")
            + " bandBottom=" + bandBottom.ToString("0.0"));
        report.AppendLine(
            "bars_inside=" + barsInside + " band_ok=" + bandOk
            + " bottom_gap=" + bottomGap.ToString("0.0") + "/" + BottomBarMinGap.ToString("0")
            + " bottom_gap_ok=" + bottomGapOk
            + " title_inside=" + titleInside
            + " stats_inside=" + statsInside
            + " action_buttons_inside=" + actionButtonsInside
            + " layers_ok=" + layersOk
            + " warehouse_fits=" + warehouseFits
            + " warehouse_rect=" + warehouseRect.Position.X.ToString("0.0") + ","
            + warehouseRect.Position.Y.ToString("0.0") + " "
            + warehouseRect.Size.X.ToString("0.0") + "x" + warehouseRect.Size.Y.ToString("0.0")
            + " warehouse_bottom=" + warehouseBottom.ToString("0.0")
            + " panel_body_bottom=" + panelBodyBottom.ToString("0.0")
            + " quantity_controls_inside=" + quantityControlsInside
            + " warehouse_search=" + warehouseSearchOk
            + " tab_indicator=" + tabIndicatorOk
            + "(idx=" + _hud.TabIndicatorIndex
            + " x=" + _hud.TabIndicatorX + "/" + Mathf.RoundToInt(warehouseTab.Position.X)
            + " w=" + _hud.TabIndicatorWidth + "/" + Mathf.RoundToInt(warehouseTab.Size.X) + ")"
            + " menu_inside=" + menuInside + " story_button_inside=" + storyButtonInside
            + " system_inside=" + systemInside
            + " system_rect=" + systemRect.Position.X.ToString("0.0") + ","
            + systemRect.Position.Y.ToString("0.0") + " "
            + systemRect.Size.X.ToString("0.0") + "x" + systemRect.Size.Y.ToString("0.0")
            + " system_buttons_inside=" + systemButtonsInside
            + " system_audio_inside=" + systemAudioInside
            + " system_shake_inside=" + systemShakeInside
            + " system_shortcuts_inside=" + systemShortcutsInside
            + " system_slots_inside=" + systemSlotsInside
            + " delete_confirm_inside=" + deleteConfirmInside
            + " mods_panel_inside=" + modsPanelInside
            + " mods_rows=" + modsRows
            + " mods_closed=" + modsClosed
            + " " + slotLayoutDetail
            + " resume_prompt_inside=" + resumePromptInside
            + " weather_fits=" + weatherFits
            + " weather_controls=" + weatherControlsInside
            + " rain=" + atmosphereLayer.Layer + " ui=" + uiLayer.Layer
            + " hold_bars=" + holdBarsOk + " hold_preview=" + holdPreviewOk
            + " hold_sound=" + holdSoundOk);
        return ok;
    }

    /// <summary>
    /// 第 76 批：底栏三个主行动按钮的按住进度条布局与预览复位。
    /// 选中任一地块让 ActionRow 展开后断言：三条 HoldProgress 默认隐藏，
    /// 矩形完全落在所属按钮、底栏与屏幕内；预览 0.6 等一帧仍保持且为整数矩形，清理后归零隐藏。
    /// </summary>
    private async Task<(bool HoldBars, bool HoldPreview)> CheckActionRowHoldProgressAsync(
        Control actionRow,
        Control actionBar,
        Vector2 viewport)
    {
        _hud.ClearPlotActionHoldPreview();
        bool wasActionRowVisible = actionRow.Visible;
        int previousSelected = _world.SelectedPlot;
        if (!wasActionRowVisible)
        {
            foreach (EntityId entity in _simHost.Simulation.World.EntitiesWith<Soil>())
            {
                _world.SelectPlot(entity.Value);
                _hud.ShowPlot(_world.GetPlotInfo(entity.Value));
                break;
            }
        }

        _hud.OpenActions();
        await TwoLayoutFramesAsync();

        string[] buttonNames = { "PlantButton", "WaterButton", "HarvestButton" };
        string[] actionKeys = { "plant", "water", "harvest" };
        Rect2 actionRect = actionBar.GetGlobalRect();
        var viewportRect = new Rect2(Vector2.Zero, viewport);
        bool barsOk = true;
        for (int i = 0; i < buttonNames.Length; i++)
        {
            Button button = actionRow.GetNode<Button>(buttonNames[i]);
            ProgressBar bar = button.GetNode<ProgressBar>("HoldProgress");
            Rect2 buttonRect = button.GetGlobalRect();
            Rect2 barRect = bar.GetGlobalRect();
            bool defaultHidden = !bar.Visible
                && !_hud.PlotActionHoldProgressVisible(actionKeys[i])
                && Math.Abs(bar.Value) <= 0.0001
                && Math.Abs(_hud.PlotActionHoldProgressValue(actionKeys[i])) <= 0.0001;
            bool inside = barRect.Size.X > 0f
                && barRect.Size.Y > 0f
                && RectInside(barRect, buttonRect, 0.5f)
                && RectInside(barRect, actionRect, 0.5f)
                && RectInside(barRect, viewportRect, 0.5f);
            barsOk &= defaultHidden && inside;
        }

        bool previewOk = false;
        if (_hud.PlotActionHoldProgressCount == 3)
        {
            Button waterButton = actionRow.GetNode<Button>("WaterButton");
            ProgressBar waterBar = waterButton.GetNode<ProgressBar>("HoldProgress");
            ProgressBar plantBar = actionRow.GetNode<ProgressBar>("PlantButton/HoldProgress");
            ProgressBar harvestBar = actionRow.GetNode<ProgressBar>("HarvestButton/HoldProgress");
            _hud.ShowPlotActionHoldPreview("water", 0.6f);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Rect2 buttonRect = waterButton.GetGlobalRect();
            Rect2 barRect = waterBar.GetGlobalRect();
            bool previewValue = waterBar.Visible
                && Math.Abs(waterBar.Value - 0.6) <= 0.001;
            bool previewInside = barRect.Size.X > 0f
                && barRect.Size.Y > 0f
                && RectInside(barRect, buttonRect, 0.5f)
                && RectInside(barRect, actionRect, 0.5f)
                && RectInside(barRect, viewportRect, 0.5f)
                && IsIntegerRect(barRect);
            bool previewOthers = !plantBar.Visible && !harvestBar.Visible;
            _hud.ClearPlotActionHoldPreview();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            bool previewCleared = !waterBar.Visible && !plantBar.Visible && !harvestBar.Visible
                && Math.Abs(waterBar.Value) <= 0.0001
                && Math.Abs(plantBar.Value) <= 0.0001
                && Math.Abs(harvestBar.Value) <= 0.0001;
            previewOk = previewValue && previewInside && previewOthers && previewCleared;
        }

        _hud.ClearPlotActionHoldPreview();
        if (!wasActionRowVisible)
        {
            _hud.ClearSelection();
            if (previousSelected != 0)
            {
                _world.SelectPlot(previousSelected);
            }
            else
            {
                _world.ClearSelection();
            }

            _hud.OpenActions();
            await TwoLayoutFramesAsync();
        }

        return (barsOk, previewOk);
    }

    private static bool IsIntegerRect(Rect2 rect) =>
        Math.Abs(rect.Position.X - Mathf.Round(rect.Position.X)) <= 0.001f
        && Math.Abs(rect.Position.Y - Mathf.Round(rect.Position.Y)) <= 0.001f
        && Math.Abs(rect.Size.X - Mathf.Round(rect.Size.X)) <= 0.001f
        && Math.Abs(rect.Size.Y - Mathf.Round(rect.Size.Y)) <= 0.001f;

    /// <summary>
    /// 触控区审计：所有已布局的 Button/OptionButton 若小于 88×88，
    /// 必须在原矩形外、扩展区内命中；否则说明漏挂了 TouchTarget/TouchOptionTarget。
    /// </summary>
    private static bool CheckTouchTargets(Node root, StringBuilder report)
    {
        int checkedCount = 0;
        int expandedCount = 0;
        int failures = 0;
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            Node node = stack.Pop();
            foreach (Node child in node.GetChildren())
            {
                stack.Push(child);
            }

            if (node is not BaseButton button)
            {
                continue;
            }

            Vector2 size = button.Size;
            if (size.X <= 0f || size.Y <= 0f)
            {
                continue;
            }

            checkedCount++;
            if (size.X >= 88f && size.Y >= 88f)
            {
                continue;
            }

            expandedCount++;
            Vector2 center = size * 0.5f;
            Vector2 probe = size.Y < 88f
                ? new Vector2(center.X, center.Y - 43f)
                : new Vector2(center.X - 43f, center.Y);
            if (!button._HasPoint(probe))
            {
                failures++;
            }
        }

        bool ok = failures == 0;
        report.AppendLine(
            "touch_targets: checked=" + checkedCount
            + " below88=" + expandedCount
            + " fail=" + failures
            + " ok=" + ok);
        return ok;
    }

    private static bool BadgeInsideRect(
        Control badge,
        Rect2 rect,
        Control topBar,
        float topBarBottom,
        float statsRight,
        Vector2 viewport)
    {
        return badge.Visible
            && rect.Size.X > 0f
            && rect.Size.Y > 0f
            && rect.Position.X >= topBar.GlobalPosition.X - 0.5f
            && rect.Position.Y >= topBar.GlobalPosition.Y - 0.5f
            && rect.End.X <= topBar.GlobalPosition.X + topBar.Size.X + 0.5f
            && rect.End.Y <= topBarBottom + 0.5f
            && rect.End.X <= statsRight + 0.5f
            && rect.Position.X >= 0f
            && rect.Position.Y >= 0f
            && rect.End.X <= viewport.X + 0.5f
            && rect.End.Y <= viewport.Y + 0.5f;
    }
}
