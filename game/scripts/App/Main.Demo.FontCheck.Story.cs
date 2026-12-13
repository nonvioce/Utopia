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

    private async Task<bool> CheckStoryAndPlotOpsAsync(ISimulation sim, StringBuilder report, Vector2 viewport)
    {
        bool ok = true;
        Control actionBar = _hud.GetNode<Control>("SafeMargin/VBox/ActionBar");
        Control topBar = _hud.GetNode<Control>("SafeMargin/VBox/TopBar");
        float topBarBottom = topBar.GlobalPosition.Y + topBar.Size.Y;
        // 剧情弹窗：标题、正文与选项都落在竖屏内；选项按钮不出面板。
        _hud.OpenStories();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control storyOverlay = _hud.GetNode<Control>("StoryOverlay");
        Control storyPanel = _hud.GetNode<Control>("StoryOverlay/StoryPanel");
        Control storyRows = _hud.GetNode<Control>(
            "StoryOverlay/StoryPanel/StoryVBox/StoryScroll/StoryRows");
        Rect2 storyRect = storyPanel.GetGlobalRect();
        int storyButtonsSeen = 0;
        bool storyRowsInside = storyOverlay.Visible
            && storyRect.Size.X > 0f
            && storyRect.Size.Y > 0f
            && storyRect.Position.X >= -0.5f
            && storyRect.Position.Y >= -0.5f
            && storyRect.End.X <= viewport.X + 0.5f
            && storyRect.End.Y <= viewport.Y + 0.5f;
        foreach (Node card in storyRows.GetChildren())
        {
            foreach (Node child in card.GetChildren())
            {
                if (child is not VBoxContainer choices)
                {
                    continue;
                }

                foreach (Node choiceNode in choices.GetChildren())
                {
                    if (choiceNode is not Button storyChoiceButton)
                    {
                        continue;
                    }

                    storyButtonsSeen++;
                    Rect2 buttonRect = storyChoiceButton.GetGlobalRect();
                    storyRowsInside &= buttonRect.Size.X > 0f
                        && buttonRect.Size.Y > 0f
                        && buttonRect.Position.X >= storyRect.Position.X - 0.5f
                        && buttonRect.End.X <= storyRect.End.X + 0.5f
                        && buttonRect.Position.Y >= storyRect.Position.Y - 0.5f
                        && buttonRect.End.Y <= storyRect.End.Y + 0.5f;
                }
            }
        }

        bool storyPanelOk = storyRowsInside
            && _hud.StoryRowCount >= 1
            && _hud.StoryRowText("festival_invite").Contains(
                "丰收节邀请",
                StringComparison.Ordinal)
            && _hud.StoryChoiceCount("festival_invite") == 2
            && storyButtonsSeen == 2;
        _hud.CloseStory();

        // 顾客订单条：订单文案与「交付」按钮都必须落在顶栏内，不能把顶栏撑出竖屏。
        bool orderBarOk = false;
        string orderText = _hud.OrderText;
        if (_hud.OrderBarVisible)
        {
            Control orderBar = _hud.GetNode<Control>(
                "SafeMargin/VBox/TopBar/TopVBox/OrderBar");
            Control orderButton = _hud.GetNode<Control>(
                "SafeMargin/VBox/TopBar/TopVBox/OrderBar/OrderRow/OrderButton");
            Rect2 orderRect = orderBar.GetGlobalRect();
            Rect2 orderButtonRect = orderButton.GetGlobalRect();
            orderBarOk = orderRect.Size.X > 0f
                && orderRect.Size.Y > 0f
                && orderRect.Position.Y >= topBar.GlobalPosition.Y - 0.5f
                && orderRect.End.Y <= topBarBottom + 0.5f
                && orderRect.End.X <= viewport.X + 0.5f
                && orderButtonRect.Size.X > 0f
                && orderButtonRect.Size.Y > 0f
                && orderButtonRect.Position.X >= orderRect.Position.X - 0.5f
                && orderButtonRect.End.X <= orderRect.End.X + 0.5f
                && orderButtonRect.Position.Y >= orderRect.Position.Y - 0.5f
                && orderButtonRect.End.Y <= orderRect.End.Y + 0.5f
                && orderButtonRect.Size.Y >= 88f - 0.5f
                && orderButtonRect.Size.X >= orderRect.Size.X * 0.25f - 0.5f
                && _hud.OrderDeliverEnabled
                && orderText.Contains("单价", StringComparison.Ordinal)
                && orderText.Contains("剩余", StringComparison.Ordinal);
        }

        if (!orderBarOk)
        {
            ok = false;
        }

        // 地块进阶操作：复耕/撂荒/种植计划/指定工人四个控件必须落在信息面板内，不能压底栏。
        bool plotOpsFits = false;
        bool plotOpsControlsInside = false;
        bool plotActionRowExpanded = false;
        int plotPlanItemsSeen = 0;
        int plotWorkerItemsSeen = 0;
        int expectedPlotPlanItems = 1;
        for (int handle = 0; handle < sim.Content.Crops.Count; handle++)
        {
            if (sim.Content.Crops[handle].Plantable)
            {
                expectedPlotPlanItems++;
            }
        }

        Rect2 plotOpsRect = default;
        if (TryFindEmptyPlot(sim, out int fontPlot, out _))
        {
            _world.SelectPlot(fontPlot);
            _hud.ShowPlot(_world.GetPlotInfo(fontPlot));
            await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
            Control infoPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/InfoPanel");
            Control actionRowAfterSelect = _hud.GetNode<Control>(
                "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ActionRow");
            Control hintAfterSelect = _hud.GetNode<Control>(
                "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/SelectionHint");
            bool actionRowExpanded = actionRowAfterSelect.Visible && !hintAfterSelect.Visible;
            plotActionRowExpanded = actionRowExpanded;
            plotOpsRect = infoPanel.GetGlobalRect();
            bool infoFits = infoPanel.Visible
                && plotOpsRect.Size.Y > 0f
                && plotOpsRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
                && plotOpsRect.Position.X >= -0.5f
                && plotOpsRect.End.X <= viewport.X + 0.5f;
            string[] plotControls =
            {
                "SafeMargin/VBox/InfoSlot/InfoPanel/InfoVBox/PlotOps/PlotButtonRow/TillButton",
                "SafeMargin/VBox/InfoSlot/InfoPanel/InfoVBox/PlotOps/PlotButtonRow/FallowButton",
                "SafeMargin/VBox/InfoSlot/InfoPanel/InfoVBox/PlotOps/PlotOptionRow/PlanOption",
                "SafeMargin/VBox/InfoSlot/InfoPanel/InfoVBox/PlotOps/PlotOptionRow/WorkerOption",
            };
            bool controlsInside = true;
            foreach (string controlPath in plotControls)
            {
                Control control = _hud.GetNode<Control>(controlPath);
                Rect2 rect = control.GetGlobalRect();
                controlsInside &= rect.Size.X > 0f
                    && rect.Size.Y > 0f
                    && rect.Position.X >= plotOpsRect.Position.X - 0.5f
                    && rect.Position.Y >= plotOpsRect.Position.Y - 0.5f
                    && rect.End.X <= plotOpsRect.End.X + 0.5f
                    && rect.End.Y <= plotOpsRect.End.Y + 0.5f;
            }

            plotPlanItemsSeen = _hud.PlotPlanItemCount;
            plotWorkerItemsSeen = _hud.PlotWorkerItemCount;
            bool itemsOk = plotPlanItemsSeen == expectedPlotPlanItems
                && plotWorkerItemsSeen == sim.Rules.Workers.WorkerCount() + 1;
            plotOpsControlsInside = controlsInside;
            plotOpsFits = infoFits && controlsInside && itemsOk && actionRowExpanded;
        }

        _hud.ClearSelection();

        // --demo=build-place 的同一链路：点建筑 → 世界层按 Validate 逐格算高亮 →
        // 悬停出现半透明虚影/占地轮廓/红绿格 → 面板半收起 → 退出恢复。
        _hud.OpenBuilds();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Control buildPanelBody = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody");
        EnterBuildPlacementDemo();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        bool buildHighlightOk = _world.PlacementActive
            && _world.PlacementKind == BuildPlacementKind.Building
            && _world.PlacementHighlightCount > 0;
        int buildHighlightCount = _world.PlacementHighlightCount;
        bool buildPreviewOk = _world.PlacementHoverActive
            && _world.PlacementHoverValid
            && _world.PlacementInvalidCount > 0;
        int buildInvalidCount = _world.PlacementInvalidCount;
        bool buildCompactOk = _hud.BuildCompact
            && !_hud.BuildScrollVisible
            && buildPanelBody.Size.Y <= BuildPanel.CompactHeight + 1f
            && _hud.BuildModeLabel.Contains("放置", StringComparison.Ordinal)
            && !_hud.BuildModeLabel.Contains("点左上角", StringComparison.Ordinal);
        _hud.CancelBuildMode();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        buildHighlightOk &= !_world.PlacementActive;
        bool buildRestoreOk = !_hud.BuildCompact
            && _hud.BuildScrollVisible
            && buildPanelBody.Size.Y >= BuildPanel.NormalHeight - 1f;
        if (!buildHighlightOk || !buildPreviewOk || !buildCompactOk || !buildRestoreOk)
        {
            ok = false;
        }
        if (!storyPanelOk || !plotOpsFits)
        {
            ok = false;
        }

        report.AppendLine(
            "story_fits=" + storyRowsInside
            + " story_rect=" + storyRect.Position.X.ToString("0.0") + ","
            + storyRect.Position.Y.ToString("0.0") + " "
            + storyRect.Size.X.ToString("0.0") + "x" + storyRect.Size.Y.ToString("0.0")
            + " story_rows=" + _hud.StoryRowCount
            + " story_buttons=" + storyButtonsSeen
            + " story_ok=" + storyPanelOk
            + " order_ok=" + orderBarOk
            + " order_text=[" + orderText + "]"
            + " plot_ops_fits=" + plotOpsFits
            + " plot_ops_rect=" + plotOpsRect.Position.X.ToString("0.0") + ","
            + plotOpsRect.Position.Y.ToString("0.0") + " "
            + plotOpsRect.Size.X.ToString("0.0") + "x" + plotOpsRect.Size.Y.ToString("0.0")
            + " plot_ops_bottom=" + plotOpsRect.End.Y.ToString("0.0")
            + " plot_ops_controls_inside=" + plotOpsControlsInside
            + " action_row_expanded=" + plotActionRowExpanded
            + " plot_plan_items=" + plotPlanItemsSeen + "/" + expectedPlotPlanItems
            + " plot_worker_items=" + plotWorkerItemsSeen
            + " build_highlight=" + buildHighlightCount
            + " build_invalid=" + buildInvalidCount
            + " build_preview_ok=" + buildPreviewOk
            + " build_compact_ok=" + buildCompactOk
            + " build_restore_ok=" + buildRestoreOk
            + " build_highlight_ok=" + buildHighlightOk);
        return ok;
    }
}
