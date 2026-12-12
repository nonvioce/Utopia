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

            buildRowButtonsInside &= rowButtons == 1;
        }

        int buildActionsSeen = 0;
        bool buildActionsInside = true;
        foreach (Node child in buildActions.GetChildren())
        {
            if (child is not Button actionButton)
            {
                continue;
            }

            buildActionsSeen++;
            Rect2 buttonRect = actionButton.GetGlobalRect();
            buildActionsInside &= buttonRect.Size.X > 0f
                && buttonRect.Size.Y > 0f
                && buttonRect.Position.X >= buildRect.Position.X - 0.5f
                && buttonRect.Position.Y >= buildRect.Position.Y - 0.5f
                && buttonRect.End.X <= buildRect.End.X + 0.5f
                && buttonRect.End.Y <= buildRect.End.Y + 0.5f;
        }

        bool buildPanelOk = buildFits
            && buildRowsSeen == _hud.BuildRowCount
            && buildRowButtonsInside
            && buildActionsSeen == 3
            && buildActionsInside;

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

        // 加工/组合配方：行数与内容表一致，每行恰好 1 个按钮且横向不出面板。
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

            craftRowsInside &= factoryButtons == 1;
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

            craftRowsInside &= combineButtons == 1;
        }

        bool craftPanelOk = factoryRowsSeen == _hud.FactoryRecipeRowCount
            && _hud.FactoryRecipeRowCount == sim.Content.FactoryRecipes.Count
            && combineRowsSeen == _hud.CombinationRecipeRowCount
            && _hud.CombinationRecipeRowCount == sim.Content.CombinationRecipes.Count
            && craftRowsInside;

        // 工人面板：与商店同一停靠位；雇佣行 = 模板数，在岗行 = 工人数，行内按钮不出面板。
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
        bool workerButtonsInside = true;
        foreach (Node rowNode in hireList.GetChildren())
        {
            workerHireRowsSeen++;
            foreach (Node child in rowNode.GetChildren())
            {
                if (child is not Button hireButton)
                {
                    continue;
                }

                Rect2 buttonRect = hireButton.GetGlobalRect();
                workerButtonsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= workerRect.Position.X - 0.5f
                    && buttonRect.End.X <= workerRect.End.X + 0.5f;
            }
        }

        int workerRowsSeen = 0;
        foreach (Node rowNode in workerList.GetChildren())
        {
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

            workerButtonsInside &= rowButtons == 3;
        }

        bool workerPanelOk = workerPanelFits
            && workerHireRowsSeen == _hud.WorkerHireRowCount
            && _hud.WorkerHireRowCount == sim.Content.Workers.Count
            && workerRowsSeen == _hud.WorkerRowCount
            && _hud.WorkerRowCount == sim.Rules.Workers.WorkerCount()
            && workerButtonsInside;
        _hud.CloseWorkers();

        // 采集/车库面板：与工人面板同一停靠位；行数与内容表一致，每行 1 个按钮且不出面板。
        _hud.OpenGathering();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control gatherPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/GatherPanel");
        Control gatherRows = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GatherPanel/GatherVBox/GatherScroll/GatherRows");
        Rect2 gatherRect = gatherPanel.GetGlobalRect();
        int gatherRowsSeen = 0;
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
                Rect2 buttonRect = gatherButton.GetGlobalRect();
                gatherRowsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= gatherRect.Position.X - 0.5f
                    && buttonRect.End.X <= gatherRect.End.X + 0.5f
                    && buttonRect.Position.Y >= gatherRect.Position.Y - 0.5f
                    && buttonRect.End.Y <= gatherRect.End.Y + 0.5f;
            }

            gatherRowsInside &= rowButtons == 1;
        }

        bool gatherPanelOk = gatherRowsInside
            && gatherRowsSeen == _hud.GatherRowCount
            && _hud.GatherRowCount == sim.Content.GatheringNodes.Count;
        _hud.CloseGathering();

        _hud.OpenVehicles();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control vehiclePanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/VehiclePanel");
        Control vehicleRows = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/VehiclePanel/VehicleVBox/VehicleScroll/VehicleRows");
        Rect2 vehicleRect = vehiclePanel.GetGlobalRect();
        int vehicleRowsSeen = 0;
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
                Rect2 buttonRect = vehicleButton.GetGlobalRect();
                vehicleRowsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= vehicleRect.Position.X - 0.5f
                    && buttonRect.End.X <= vehicleRect.End.X + 0.5f
                    && buttonRect.Position.Y >= vehicleRect.Position.Y - 0.5f
                    && buttonRect.End.Y <= vehicleRect.End.Y + 0.5f;
            }

            vehicleRowsInside &= rowButtons == 1;
        }

        bool vehiclePanelOk = vehicleRowsInside
            && vehicleRowsSeen == _hud.VehicleRowCount
            && _hud.VehicleRowCount == sim.Content.Vehicles.Count;
        _hud.CloseVehicles();
        if (!buildPanelOk || !landPanelOk || !craftPanelOk || !workerPanelOk
            || !gatherPanelOk || !vehiclePanelOk)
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
            + " build_actions=" + buildActionsSeen
            + " build_actions_inside=" + buildActionsInside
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
            + " worker_ok=" + workerPanelOk);
        return ok;
    }
}
