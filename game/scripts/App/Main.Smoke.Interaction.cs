using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Rules;
using Funfun.Sim.State;
using Funfun.Sim.Time;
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
    /// <summary>
    /// 建筑/动物交互 smoke：Picker 命中 → WorldRoot 选中 → Hud 面板 → 按钮命令。
    /// 由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs。
    /// </summary>
    private bool RunInteractionSmoke(ISimulation sim, out string report)
    {
        // 建筑/动物交互：Picker 命中 → WorldRoot 选中 → Hud 面板 → 按钮命令，全链路走同一条。
        WorldPick workshopPick = _world.PickCell(16, 19);
        // (13,6) 不是住宅原点，但落在 house_a 的 5×8 占地里，验证多格命中。
        WorldPick widePick = _world.PickCell(13, 6);
        bool buildingPickOk = workshopPick.Kind == WorldPickKind.Building
            && workshopPick.EntityId != 0
            && widePick.Kind == WorldPickKind.Building
            && widePick.EntityId != 0
            && widePick.EntityId != workshopPick.EntityId;

        bool buildingPanelOk = false;
        bool factoryProgressOk = false;
        bool factoryNoticeOk = false;
        bool factoryButtonOk = false;
        float factoryProgress = 0f;
        if (workshopPick.Kind == WorldPickKind.Building)
        {
            _picker.PickCell(16, 19);
            buildingPanelOk = _hud.BuildingPanelOpen
                && _world.SelectedBuilding == workshopPick.EntityId
                && _world.SelectedPlot == 0
                && _world.SelectedAnimal == 0
                && _hud.InfoProgressVisible
                && _hud.InfoActionVisible
                && _hud.InfoActionText == "开工";
            BuildingInfo building = _world.GetBuildingInfo(workshopPick.EntityId);
            if (building.HasRecipe)
            {
                _hud.PressInfoAction();
                factoryNoticeOk = _hud.HasNotice("已开工");
                _simHost.StepTicks(60);
                BuildingInfo after = _world.GetBuildingInfo(workshopPick.EntityId);
                factoryProgress = after.Progress;
                factoryProgressOk = after.IsWorking
                    && after.Progress > 0f
                    && after.Progress < 1f;
                // 加工中：按钮必须切文案并禁用，不能与进度条同时表达「可开工」。
                factoryButtonOk = _hud.InfoActionText == "加工中…" && _hud.InfoActionDisabled;
            }
        }

        WorldPick chickenPick = _world.PickCell(2, 23);
        bool animalPickOk = chickenPick.Kind == WorldPickKind.Animal && chickenPick.EntityId != 0;
        bool animalPanelOk = false;
        bool feedOk = false;
        bool feedButtonOk = false;
        int hungryBeforeFeed = 0;
        int hungryAfterFeed = 0;
        int feedCyclesBefore = 0;
        int feedCyclesAfter = 0;
        if (animalPickOk)
        {
            _picker.PickCell(2, 23);
            AnimalInfo before = _world.GetAnimalInfo(chickenPick.EntityId);
            animalPanelOk = _hud.AnimalPanelOpen
                && _world.SelectedAnimal == chickenPick.EntityId
                && _world.SelectedPlot == 0
                && _world.SelectedBuilding == 0
                && _hud.InfoProgressVisible
                && _hud.InfoActionVisible
                && _hud.InfoActionText == "喂食";
            hungryBeforeFeed = sim.Rules.Production.HungryAnimalCount(before.AnimalHandle);
            feedCyclesBefore = before.FeedCycles;
            _hud.PressInfoAction();
            AnimalInfo after = _world.GetAnimalInfo(chickenPick.EntityId);
            hungryAfterFeed = sim.Rules.Production.HungryAnimalCount(after.AnimalHandle);
            feedCyclesAfter = after.FeedCycles;
            feedOk = before.Hungry
                && before.NeedsFeed
                && after.FeedCycles > before.FeedCycles
                && hungryAfterFeed < hungryBeforeFeed;
            // 已喂食：按钮保持可见但切成「已喂食」并禁用，防止重复点。
            feedButtonOk = _hud.InfoActionText == "已喂食" && _hud.InfoActionDisabled;
        }

        // 点地块必须把动物/建筑选中态让出来，反过来也不保留地块框。
        bool plotSwitchOk = false;
        if (animalPickOk)
        {
            _picker.PickCell(2, 6);
            plotSwitchOk = _world.SelectedAnimal == 0
                && _world.SelectedBuilding == 0
                && _world.SelectedPlot != 0
                && _hud.PlotPanelOpen
                && !_hud.AnimalPanelOpen;
        }

        report = "buildingPick=" + buildingPickOk + " workshop=" + workshopPick.EntityId
            + " wideCell=" + widePick.EntityId + " panel=" + buildingPanelOk
            + " factoryProgress=" + factoryProgress.ToString("0.00") + " factoryOk=" + factoryProgressOk
            + " noticeOk=" + factoryNoticeOk + " buttonOk=" + factoryButtonOk + "\n"
            + "animalPick=" + animalPickOk + " chicken=" + chickenPick.EntityId
            + " panel=" + animalPanelOk + " feed=" + feedOk + " feedButtonOk=" + feedButtonOk
            + " hungry=" + hungryBeforeFeed + "->" + hungryAfterFeed
            + " cycles=" + feedCyclesBefore + "->" + feedCyclesAfter + "\n"
            + "plotSwitch=" + plotSwitchOk + "\n";
        return buildingPickOk
            && buildingPanelOk
            && factoryProgressOk
            && factoryNoticeOk
            && factoryButtonOk
            && animalPickOk
            && animalPanelOk
            && feedOk
            && feedButtonOk
            && plotSwitchOk;
    }
}
