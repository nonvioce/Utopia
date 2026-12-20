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

    private async Task<bool> CheckActionPanelsAsync(ISimulation sim, StringBuilder report, Vector2 viewport)
    {
        bool ok = true;
        Control actionBar = _hud.GetNode<Control>("SafeMargin/VBox/ActionBar");
        Control panelBodyForItems = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody");
        float panelBodyBottomForItems =
            panelBodyForItems.GlobalPosition.Y + panelBodyForItems.Size.Y;
        // 建造面板：第 5 个 tab、建筑行与铺路/拆路/拆除按钮必须落在 PanelBody 内。
        _hud.OpenBuilds();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Control buildPanel = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel");
        Control buildRowsBox = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel/BuildScroll/BuildContent/BuildRows");
        Control buildActions = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel/BuildActions");
        Control buildCategories = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel/BuildCategories");
        Control buildDanger = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel/BuildDanger");
        Control buildEmpty = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel/BuildScroll/BuildContent/BuildEmpty");
        Control buildEmptyState = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel/BuildScroll/BuildContent/BuildEmptyState");
        Control buildScroll = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel/BuildScroll");
        Rect2 buildRect = buildPanel.GetGlobalRect();
        Rect2 buildScrollRect = buildScroll.GetGlobalRect();
        // 8 栋建筑超出 258 高的 PanelBody，靠 ScrollContainer 滚动；
        // 这里断言滚动区在面板内、每行按钮横向不出界，纵向滚动是设计内行为。
        bool buildFits = buildPanel.Visible
            && buildRect.Size.Y > 0f
            && buildRect.End.Y <= panelBodyBottomForItems + 0.5f
            && buildScrollRect.Size.Y > 0f
            && buildScrollRect.Position.X >= buildRect.Position.X - 0.5f
            && buildScrollRect.End.X <= buildRect.End.X + 0.5f
            && buildScrollRect.Position.Y >= buildRect.Position.Y - 0.5f
            && buildScrollRect.End.Y <= buildRect.End.Y + 0.5f
            && _hud.BuildRowCount == sim.Content.Buildings.Count;
        int buildRowsSeen = 0;
        bool buildRowButtonsInside = true;
        foreach (Node rowNode in buildRowsBox.GetChildren())
        {
            buildRowsSeen++;
            int rowButtons = 0;
            // 每行「放置」+「详情」两个按钮，都必须落在建造面板内。
            foreach (Node child in rowNode.GetChildren())
            {
                if (child is not Button rowButton)
                {
                    continue;
                }

                rowButtons++;
                Rect2 buttonRect = rowButton.GetGlobalRect();
                buildRowButtonsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= buildRect.Position.X - 0.5f
                    && buttonRect.End.X <= buildRect.End.X + 0.5f;
            }

            buildRowButtonsInside &= rowButtons == 2;
        }

        int categoryButtonsSeen = 0;
        bool categoryButtonsInside = buildCategories.Visible;
        foreach (Node child in buildCategories.GetChildren())
        {
            if (child is not Button categoryButton)
            {
                continue;
            }

            categoryButtonsSeen++;
            Rect2 buttonRect = categoryButton.GetGlobalRect();
            categoryButtonsInside &= buttonRect.Size.X > 0f
                && buttonRect.Size.Y > 0f
                && buttonRect.Position.X >= buildRect.Position.X - 0.5f
                && buttonRect.Position.Y >= buildRect.Position.Y - 0.5f
                && buttonRect.End.X <= buildRect.End.X + 0.5f
                && buttonRect.End.Y <= buildRect.End.Y + 0.5f;
        }

        int dangerButtonsSeen = 0;
        bool dangerButtonsInside = buildDanger.Visible;
        foreach (Node child in buildDanger.GetChildren())
        {
            if (child is not Button dangerButton)
            {
                continue;
            }

            dangerButtonsSeen++;
            Rect2 buttonRect = dangerButton.GetGlobalRect();
            dangerButtonsInside &= buttonRect.Size.X > 0f
                && buttonRect.Size.Y > 0f
                && buttonRect.Position.X >= buildRect.Position.X - 0.5f
                && buttonRect.Position.Y >= buildRect.Position.Y - 0.5f
                && buttonRect.End.X <= buildRect.End.X + 0.5f
                && buttonRect.End.Y <= buildRect.End.Y + 0.5f;
        }

        // 默认「全部」：分类栏 4 项、危险操作 2 项、铺路按钮只在「道路」分类出现。
        Rect2 categoryRect = buildCategories.GetGlobalRect();
        Rect2 dangerRect = buildDanger.GetGlobalRect();
        bool categoriesInside = buildCategories.Visible
            && categoryButtonsSeen == 4
            && categoryButtonsInside
            && categoryRect.Position.Y >= buildRect.Position.Y - 0.5f
            && categoryRect.End.Y <= buildRect.End.Y + 0.5f;
        bool dangerInside = buildDanger.Visible
            && dangerButtonsSeen == 2
            && dangerButtonsInside
            && dangerRect.Position.Y >= buildRect.Position.Y - 0.5f
            && dangerRect.End.Y <= buildRect.End.Y + 0.5f;
        bool allCategoryOk = _hud.BuildCategoryCount == 4
            && _hud.BuildSelectedCategory == "all"
            && _hud.BuildCategoryText == "房屋/道路/装饰/全部"
            && !buildActions.Visible
            && !_hud.BuildModeLabel.Contains("点左上角", StringComparison.Ordinal);

        _hud.SelectBuildCategory("road");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        int roadActionButtonsSeen = 0;
        bool roadActionInside = buildActions.Visible;
        foreach (Node child in buildActions.GetChildren())
        {
            if (child is not Button roadButton)
            {
                continue;
            }

            roadActionButtonsSeen++;
            Rect2 buttonRect = roadButton.GetGlobalRect();
            roadActionInside &= buttonRect.Size.X > 0f
                && buttonRect.Size.Y > 0f
                && buttonRect.Position.X >= buildRect.Position.X - 0.5f
                && buttonRect.End.X <= buildRect.End.X + 0.5f;
        }

        bool roadCategoryOk = _hud.BuildSelectedCategory == "road"
            && roadActionButtonsSeen == 1
            && roadActionInside
            && buildEmpty.Visible;

        _hud.SelectBuildCategory("decor");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        bool decorCategoryOk = _hud.BuildSelectedCategory == "decor"
            && !buildEmpty.Visible
            && buildEmptyState is EmptyState decorEmpty
            && decorEmpty.Visible
            && decorEmpty.HasIcon
            && decorEmpty.ActionVisible
            && decorEmpty.MessageText.Contains("尚未", StringComparison.Ordinal);

        _hud.SelectBuildCategory("all");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        bool buildPanelOk = buildFits
            && buildRowsSeen == _hud.BuildRowCount
            && buildRowButtonsInside
            && categoriesInside
            && dangerInside
            && allCategoryOk
            && roadCategoryOk
            && decorCategoryOk;

        // 土地区：行数 = LandParcels.Count，购买/清障按钮不能横向出面板。
        Control buildLandBox = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel/BuildScroll/BuildContent/BuildLand");
        int landRowsSeen = 0;
        bool landRowsInside = true;
        foreach (Node rowNode in buildLandBox.GetChildren())
        {
            if (rowNode.Name == "LandTitle")
            {
                continue;
            }

            landRowsSeen++;
            foreach (Node child in rowNode.GetChildren())
            {
                if (child is not Button landButton)
                {
                    continue;
                }

                Rect2 buttonRect = landButton.GetGlobalRect();
                landRowsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= buildRect.Position.X - 0.5f
                    && buttonRect.End.X <= buildRect.End.X + 0.5f;
            }
        }

        bool landPanelOk = landRowsSeen == _hud.LandRowCount
            && _hud.LandRowCount == sim.Content.LandParcels.Count
            && landRowsInside;

        // 加工/组合配方：行数与内容表一致，每行恰好 2 个按钮（详情 + 开工/组合）且横向不出面板。
        Control factoryRowsBox = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel/BuildScroll/BuildContent/FactoryRows");
        Control combineRowsBox = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/BuildPanel/BuildScroll/BuildContent/CombineRows");
        int factoryRowsSeen = 0;
        bool craftRowsInside = true;
        foreach (Node rowNode in factoryRowsBox.GetChildren())
        {
            if (rowNode is not Control factoryRow)
            {
                craftRowsInside = false;
                continue;
            }

            factoryRowsSeen++;
            int factoryButtons = 0;
            foreach (Node child in factoryRow.GetChildren())
            {
                if (child is not Button rowButton)
                {
                    continue;
                }

                factoryButtons++;
                Rect2 buttonRect = rowButton.GetGlobalRect();
                craftRowsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= buildRect.Position.X - 0.5f
                    && buttonRect.End.X <= buildRect.End.X + 0.5f;
            }

            craftRowsInside &= factoryButtons == 2;
        }

        int combineRowsSeen = 0;
        foreach (Node rowNode in combineRowsBox.GetChildren())
        {
            if (rowNode is not Control combineRow)
            {
                craftRowsInside = false;
                continue;
            }

            combineRowsSeen++;
            int combineButtons = 0;
            foreach (Node child in combineRow.GetChildren())
            {
                if (child is not Button rowButton)
                {
                    continue;
                }

                combineButtons++;
                Rect2 buttonRect = rowButton.GetGlobalRect();
                craftRowsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= buildRect.Position.X - 0.5f
                    && buttonRect.End.X <= buildRect.End.X + 0.5f;
            }

            craftRowsInside &= combineButtons == 2;
        }

        bool craftPanelOk = factoryRowsSeen == _hud.FactoryRecipeRowCount
            && _hud.FactoryRecipeRowCount == sim.Content.FactoryRecipes.Count
            && combineRowsSeen == _hud.CombinationRecipeRowCount
            && _hud.CombinationRecipeRowCount == sim.Content.CombinationRecipes.Count
            && craftRowsInside;

        // 工人面板：与商店同一停靠位；雇佣行 = 模板数（每行 2 个按钮：详情 + 雇），
        // 在岗行 = 工人数（每行 4 个按钮：头像 / 详情 / 装备 / 解雇），行内按钮不出面板。
        _hud.OpenWorkers();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control workerPanel = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/WorkerPanel");
        Control hireList = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/WorkerPanel/WorkerVBox/WorkerScroll/WorkerRows/HireList");
        Control workerList = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/WorkerPanel/WorkerVBox/WorkerScroll/WorkerRows/WorkerList");
        Rect2 workerRect = workerPanel.GetGlobalRect();
        bool workerPanelFits = workerPanel.Visible
            && workerRect.Size.Y > 0f
            && workerRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && workerRect.Position.X >= -0.5f
            && workerRect.End.X <= viewport.X + 0.5f;
        int workerHireRowsSeen = 0;
        int workerHireButtonsSeen = 0;
        bool workerButtonsInside = true;
        foreach (Node rowNode in hireList.GetChildren())
        {
            if (rowNode is EmptyState)
            {
                continue;
            }

            workerHireRowsSeen++;
            int hireRowButtons = 0;
            foreach (Node child in rowNode.GetChildren())
            {
                if (child is not Button hireButton)
                {
                    continue;
                }

                hireRowButtons++;
                workerHireButtonsSeen++;
                Rect2 buttonRect = hireButton.GetGlobalRect();
                workerButtonsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= workerRect.Position.X - 0.5f
                    && buttonRect.End.X <= workerRect.End.X + 0.5f;
            }

            workerButtonsInside &= hireRowButtons == 2;
        }

        int workerRowsSeen = 0;
        foreach (Node rowNode in workerList.GetChildren())
        {
            if (rowNode is EmptyState)
            {
                continue;
            }

            workerRowsSeen++;
            int rowButtons = 0;
            foreach (Node child in rowNode.GetChildren())
            {
                if (child is not Button rowButton)
                {
                    continue;
                }

                rowButtons++;
                Rect2 buttonRect = rowButton.GetGlobalRect();
                workerButtonsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= workerRect.Position.X - 0.5f
                    && buttonRect.End.X <= workerRect.End.X + 0.5f;
            }

            workerButtonsInside &= rowButtons == 4;
        }

        bool workerPanelOk = workerPanelFits
            && workerHireRowsSeen == _hud.WorkerHireRowCount
            && _hud.WorkerHireRowCount == sim.Content.Workers.Count
            && workerHireButtonsSeen == workerHireRowsSeen * 2
            && workerRowsSeen == _hud.WorkerRowCount
            && _hud.WorkerRowCount == sim.Rules.Workers.WorkerCount()
            && workerButtonsInside;
        _hud.CloseWorkers();

        // 采集/车库面板：与工人面板同一停靠位；行数与内容表一致，
        // 采集每行 2 个按钮（详情 + 采集）、车库每行 1 个按钮且不出面板。
        _hud.OpenGathering();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control gatherPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/GatherPanel");
        Control gatherRows = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GatherPanel/GatherVBox/GatherScroll/GatherRows");
        Rect2 gatherRect = gatherPanel.GetGlobalRect();
        int gatherRowsSeen = 0;
        int gatherButtonsSeen = 0;
        bool gatherRowsInside = gatherPanel.Visible
            && gatherRect.Size.Y > 0f
            && gatherRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && gatherRect.Position.X >= -0.5f
            && gatherRect.End.X <= viewport.X + 0.5f;
        foreach (Node rowNode in gatherRows.GetChildren())
        {
            gatherRowsSeen++;
            int rowButtons = 0;
            foreach (Node child in rowNode.GetChildren())
            {
                if (child is not Button gatherButton)
                {
                    continue;
                }

                rowButtons++;
                gatherButtonsSeen++;
                Rect2 buttonRect = gatherButton.GetGlobalRect();
                gatherRowsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= gatherRect.Position.X - 0.5f
                    && buttonRect.End.X <= gatherRect.End.X + 0.5f
                    && buttonRect.Position.Y >= gatherRect.Position.Y - 0.5f
                    && buttonRect.End.Y <= gatherRect.End.Y + 0.5f;
            }

            gatherRowsInside &= rowButtons == 2;
        }

        bool gatherPanelOk = gatherRowsInside
            && gatherButtonsSeen == _hud.GatherRowCount * 2
            && gatherRowsSeen == _hud.GatherRowCount
            && _hud.GatherRowCount == sim.Content.GatheringNodes.Count;
        bool gatherAllHeaderOk = GatherAllHeaderOk(out string gatherAllDetail);
        _hud.CloseGathering();

        _hud.OpenVehicles();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control vehiclePanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/VehiclePanel");
        Control vehicleRows = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/VehiclePanel/VehicleVBox/VehicleScroll/VehicleRows");
        Rect2 vehicleRect = vehiclePanel.GetGlobalRect();
        int vehicleRowsSeen = 0;
        int vehicleButtonsSeen = 0;
        bool vehicleRowsInside = vehiclePanel.Visible
            && vehicleRect.Size.Y > 0f
            && vehicleRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && vehicleRect.Position.X >= -0.5f
            && vehicleRect.End.X <= viewport.X + 0.5f;
        foreach (Node rowNode in vehicleRows.GetChildren())
        {
            vehicleRowsSeen++;
            int rowButtons = 0;
            foreach (Node child in rowNode.GetChildren())
            {
                if (child is not Button vehicleButton)
                {
                    continue;
                }

                rowButtons++;
                vehicleButtonsSeen++;
                Rect2 buttonRect = vehicleButton.GetGlobalRect();
                vehicleRowsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= vehicleRect.Position.X - 0.5f
                    && buttonRect.End.X <= vehicleRect.End.X + 0.5f
                    && buttonRect.Position.Y >= vehicleRect.Position.Y - 0.5f
                    && buttonRect.End.Y <= vehicleRect.End.Y + 0.5f;
            }

            vehicleRowsInside &= rowButtons == 2;
        }

        bool vehiclePanelOk = vehicleRowsInside
            && vehicleButtonsSeen == _hud.VehicleRowCount * 2
            && vehicleRowsSeen == _hud.VehicleRowCount
            && _hud.VehicleRowCount == sim.Content.Vehicles.Count;
        _hud.CloseVehicles();
        if (!buildPanelOk || !landPanelOk || !craftPanelOk || !workerPanelOk
            || !gatherPanelOk || !gatherAllHeaderOk || !vehiclePanelOk)
        {
            ok = false;
        }

        report.AppendLine(
            "build_fits=" + buildFits
            + " build_rect=" + buildRect.Position.X.ToString("0.0") + ","
            + buildRect.Position.Y.ToString("0.0") + " "
            + buildRect.Size.X.ToString("0.0") + "x" + buildRect.Size.Y.ToString("0.0")
            + " build_bottom=" + buildRect.End.Y.ToString("0.0")
            + " build_rows=" + buildRowsSeen + "/" + sim.Content.Buildings.Count
            + " build_row_buttons=" + buildRowButtonsInside
            + " build_categories=" + categoryButtonsSeen
            + " categories_inside=" + categoriesInside
            + " build_danger=" + dangerButtonsSeen
            + " danger_inside=" + dangerInside
            + " build_all_category=" + allCategoryOk
            + " build_road_category=" + roadCategoryOk
            + " build_decor_category=" + decorCategoryOk
            + " build_ok=" + buildPanelOk
            + " land_rows=" + landRowsSeen + "/" + sim.Content.LandParcels.Count
            + " land_buttons_inside=" + landRowsInside
            + " land_ok=" + landPanelOk
            + " craft_factory_rows=" + factoryRowsSeen + "/" + sim.Content.FactoryRecipes.Count
            + " craft_combine_rows=" + combineRowsSeen + "/" + sim.Content.CombinationRecipes.Count
            + " craft_buttons_inside=" + craftRowsInside
            + " craft_ok=" + craftPanelOk
            + " worker_fits=" + workerPanelFits
            + " worker_rect=" + workerRect.Position.X.ToString("0.0") + ","
            + workerRect.Position.Y.ToString("0.0") + " "
            + workerRect.Size.X.ToString("0.0") + "x" + workerRect.Size.Y.ToString("0.0")
            + " worker_bottom=" + workerRect.End.Y.ToString("0.0")
            + " worker_hire_rows=" + workerHireRowsSeen + "/" + sim.Content.Workers.Count
            + " worker_rows=" + workerRowsSeen + "/" + sim.Rules.Workers.WorkerCount()
            + " worker_buttons_inside=" + workerButtonsInside
            + " worker_ok=" + workerPanelOk
            + " gather_all_header=" + gatherAllHeaderOk
            + "[" + gatherAllDetail + "]");
        return ok;
    }

    /// <summary>
    /// 采集面板标题行「全部采集」：可见、文案、触控热区（视觉宽 ≥88 + TouchTarget 命中高 ≥88）、
    /// 矩形在面板内且在 GatherScroll 之上、与标题/金币/关闭两两不重叠、出现在标题行按钮列表，
    /// 默认可采时按钮可点。
    /// </summary>
    private bool GatherAllHeaderOk(out string detail)
    {
        Control panel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/GatherPanel");
        Control header = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GatherPanel/GatherVBox/HeaderRow");
        Button gatherAll = _hud.GetNode<Button>(
            "SafeMargin/VBox/InfoSlot/GatherPanel/GatherVBox/HeaderRow/GatherAllButton");
        Control title = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GatherPanel/GatherVBox/HeaderRow/GatherTitle");
        Control gold = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GatherPanel/GatherVBox/HeaderRow/GatherGoldLabel");
        Button close = _hud.GetNode<Button>(
            "SafeMargin/VBox/InfoSlot/GatherPanel/GatherVBox/HeaderRow/GatherCloseButton");
        Control scroll = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GatherPanel/GatherVBox/GatherScroll");

        Rect2 panelRect = panel.GetGlobalRect();
        Rect2 scrollRect = scroll.GetGlobalRect();
        Rect2 allRect = gatherAll.GetGlobalRect();
        Rect2 titleRect = title.GetGlobalRect();
        Rect2 goldRect = gold.GetGlobalRect();
        Rect2 closeRect = close.GetGlobalRect();

        bool visible = panel.Visible
            && gatherAll.IsVisibleInTree()
            && allRect.Size.X > 0f
            && allRect.Size.Y > 0f
            && gatherAll.Text == "全部采集";
        bool hitOk = gatherAll is TouchTarget
            && allRect.Size.X >= 88f
            && Mathf.Max(allRect.Size.Y, TouchTarget.MinHitSize.Y) >= 88f
            && ((TouchTarget)gatherAll)._HasPoint(
                new Vector2(allRect.Size.X * 0.5f, allRect.Size.Y * 0.5f - 43f));
        bool insideOk = RectInside(allRect, panelRect, 0.5f)
            && allRect.End.Y <= scrollRect.Position.Y + 0.5f;
        bool apartOk = !allRect.Intersects(titleRect)
            && !allRect.Intersects(goldRect)
            && !allRect.Intersects(closeRect)
            && !titleRect.Intersects(goldRect)
            && !titleRect.Intersects(closeRect)
            && !goldRect.Intersects(closeRect);
        List<Control> headerButtons = VisibleButtons(header);
        bool listOk = headerButtons.Contains(gatherAll)
            && headerButtons.Count == 2
            && ButtonsInsideRect(headerButtons, panelRect)
            && ButtonsDoNotOverlap(headerButtons);
        bool enabledOk = _hud.GatherReadyCount > 0 && _hud.GatherAllEnabled;
        detail = "all_rect=" + allRect.Position.X.ToString("0.0") + ","
            + allRect.Position.Y.ToString("0.0") + " "
            + allRect.Size.X.ToString("0.0") + "x" + allRect.Size.Y.ToString("0.0")
            + " hit=" + hitOk
            + " inside=" + insideOk
            + " apart=" + apartOk
            + " list=" + listOk
            + " ready=" + _hud.GatherReadyCount
            + " enabled=" + _hud.GatherAllEnabled;
        return visible && hitOk && insideOk && apartOk && listOk && enabledOk;
    }
}
