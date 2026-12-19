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

    /// <summary>截图演示模式：plot-plan。</summary>
    private void RunDemoPlotPlan(ISimulation sim)
    {
        // 地块进阶：选一块空地 → 设种植计划 + 指定工人 → 等工人按计划播种，
        // 截图里同时能看到复耕/撂荒按钮、计划作物与指定工人下拉。
        AdvanceToDaytime(sim);
        if (TryFindEmptyPlot(sim, out int planPlot, out Vector2 planPosition))
        {
            _world.SelectPlot(planPlot);
            _hud.ShowPlot(_world.GetPlotInfo(planPlot));
            string planCrop = FindPlanCrop(sim, planPlot);
            if (planCrop.Length > 0)
            {
                _hud.SelectPlotPlan(planCrop);
            }

            if (TryFirstWorker(sim, out int planWorker))
            {
                _hud.SelectPreferredWorker(planWorker);
            }

            for (int step = 0; step < 180
                && !sim.World.Has<Crop>(new EntityId(planPlot)); step++)
            {
                _simHost.StepTicks(1);
            }

            // 第一块地播种后计划图标会隐藏；再在附近空地补一个不派工的计划，
            // 保证截图里至少有一枚常驻计划图标。只加 demo 摆位，不改 --demo 名字。
            if (TryFindOtherEmptyPlotNear(sim, planPlot, planPosition, out int sparePlot))
            {
                string spareCrop = FindPlanCrop(sim, sparePlot);
                if (spareCrop.Length > 0
                    && _simHost.TrySetPlotPlan(sparePlot, spareCrop, true))
                {
                    _world.RefreshPlot(sparePlot);
                }
            }

            _world.SelectPlot(planPlot);
            _cameraRig.FocusOn(planPosition, 3.6f);
            RevealSelection(instant: true);
            _hud.ShowPlot(_world.GetPlotInfo(planPlot));
            if (!sim.World.Has<Crop>(new EntityId(planPlot)))
            {
                GD.PushWarning("[Funfun] plot-plan 演示没有等到工人播种");
            }
        }

        return;
    }

    /// <summary>截图演示模式：item-used。</summary>
    private async Task RunDemoItemUsedAsync(ISimulation sim)
    {
        // 买一件再全田用一件：等「已买」飘字过去，让「使用 洒水壶（N 块地）」
        // 成为画面主提示，同时金币与持有数已变化。
        AdvanceToDaytime(sim);
        _hud.OpenItems();
        _simHost.TryBuyItem("watering_can");
        _shotFramesLeft = -1;
        await ToSignal(GetTree().CreateTimer(2.4), SceneTreeTimer.SignalName.Timeout);
        _simHost.TryUseItem("watering_can");
        _shotFramesLeft = 30;
        return;
    }

    /// <summary>截图演示模式：item-plot。</summary>
    private async Task RunDemoItemPlotAsync(ISimulation sim)
    {
        // 选中一块带作物的地块再买单件道具：等「已买」飘字过去，
        // 让「在 #N 用了 洒水壶」成为主提示；面板目标标签同步为 #N。
        AdvanceToDaytime(sim);
        if (TryFindCropPlot(sim, matureOnly: false, out int targetPlot, out Vector2 targetPosition))
        {
            _world.SelectPlot(targetPlot);
            _cameraRig.FocusOn(targetPosition, 3.6f);
            RevealSelection(instant: true);
            _hud.OpenItems();
            _simHost.TryBuyItem("watering_can");
            _shotFramesLeft = -1;
            await ToSignal(GetTree().CreateTimer(2.4), SceneTreeTimer.SignalName.Timeout);
            _simHost.TryUseItemAt("watering_can", targetPlot);
            _shotFramesLeft = 30;
        }

        return;
    }

    /// <summary>截图演示模式：pause。</summary>
    private void RunDemoPause(ISimulation sim)
    {
        // 暂停态：全屏 30% 暗层、顶部「已暂停」缎带、速度按钮置灰同帧可见。
        AdvanceToDaytime(sim);
        _simHost.SetPaused(true);
        return;
    }

    /// <summary>截图演示模式：system。</summary>
    private void RunDemoSystem(ISimulation sim)
    {
        // 先落一次真实存档，再打开系统面板，截图里能同时看到槽位时间与 tick。
        AdvanceToDaytime(sim);
        _saveService.Save(sim, out _, out string saveError);
        if (saveError.Length > 0)
        {
            GD.PushWarning("[Funfun] system 演示保存失败：" + saveError);
        }

        _hud.OpenSystemPanel(_saveService.DescribeSlot(SaveService.AutoSlot));
        RefreshSlotPanel();
        return;
    }

    /// <summary>截图演示模式：settings-audio。</summary>
    private void RunDemoSettingsAudio(ISimulation sim)
    {
        // 音量设置：打开系统面板，把三条滑条拉到不同百分比；
        // 截图同帧可见主/音效/音乐滑条、百分比、静音开关与当前 BGM 名。
        AdvanceToDaytime(sim);
        _hud.OpenSystemPanel(_saveService.DescribeSlot(SaveService.AutoSlot));
        RefreshSlotPanel();
        _hud.SetAudioVolume(AudioService.MasterBus, 0.7f);
        _hud.SetAudioVolume(AudioService.SfxBus, 0.45f);
        _hud.SetAudioVolume(AudioService.MusicBus, 0.25f);
        _hud.SetMute(false);
        return;
    }

    /// <summary>截图演示模式：slots。</summary>
    private void RunDemoSlots(ISimulation sim)
    {
        RunSlotsDemo(sim);
        return;
    }

    /// <summary>截图演示模式：gather。</summary>
    private void RunDemoGather(ISimulation sim)
    {
        // 采集：打开面板，把老橡树采到冷却，再选中它聚焦相机。
        // 同帧应同时看到可采（碎石坡）、冷却（老橡树）、季节关闭（红叶林）三种状态。
        AdvanceToDaytime(sim);
        _hud.OpenGathering();
        for (int i = 0; i < 8 && _hud.GatherEnabled("oak_grove"); i++)
        {
            _hud.PressGather("oak_grove");
        }

        if (TryFindGatheringEntity(sim, "oak_grove", out int gatherEntity, out Vector2 gatherPosition))
        {
            _cameraRig.FocusOn(gatherPosition, 3.6f);
            _world.SelectGatheringNode(gatherEntity);
            RevealSelection(instant: true);
        }

        _hud.RefreshGathering();
        return;
    }

    /// <summary>截图演示模式：gather-detail。</summary>
    private void RunDemoGatherDetail(ISimulation sim)
    {
        // 采集点详情浮层：打开采集面板与红叶林详情，8 行只读字段同帧可见。
        AdvanceToDaytime(sim);
        _hud.OpenGathering();
        _hud.OpenGatherDetail("maple_grove");
        return;
    }

    /// <summary>截图演示模式：vehicle。</summary>
    private void RunDemoVehicle(ISimulation sim)
    {
        // 车库：买一辆手推车并升到 2 级，再选中车库里的车聚焦相机。
        AdvanceToDaytime(sim);
        _hud.OpenVehicles();
        if (_hud.VehicleBuyEnabled("handcart"))
        {
            _hud.PressBuyVehicle("handcart");
        }

        if (_hud.VehicleUpgradeEnabled("handcart"))
        {
            _hud.PressUpgradeVehicle("handcart");
        }

        int boughtVehicle = _hud.OwnedVehicleValue("handcart");
        if (boughtVehicle != 0
            && sim.World.TryGet(new EntityId(boughtVehicle), out Vehicle vehicle))
        {
            _cameraRig.FocusOn(
                new Vector2(
                    (vehicle.GridX + 0.5f) * WorldRoot.CellSize,
                    (vehicle.GridY + 0.5f) * WorldRoot.CellSize),
                3.6f);
            _world.SelectVehicle(boughtVehicle);
            RevealSelection(instant: true);
        }

        _hud.RefreshVehicles();
        return;
    }

    /// <summary>截图演示模式：vehicle-detail。</summary>
    private void RunDemoVehicleDetail(ISimulation sim)
    {
        // 车辆详情浮层：买下手推车后打开详情，只读字段与滚动区同帧可见。
        AdvanceToDaytime(sim);
        _hud.OpenVehicles();
        if (_hud.VehicleBuyEnabled("handcart"))
        {
            _hud.PressBuyVehicle("handcart");
        }

        _hud.OpenVehicleDetail("handcart");
        return;
    }

    /// <summary>截图演示模式：worker-detail。</summary>
    private void RunDemoWorkerDetail(ISimulation sim)
    {
        // 工人详情浮层：雇下农夫后打开模板详情，标题/类型与 16 行只读字段同帧可见。
        AdvanceToDaytime(sim);
        _hud.OpenWorkers();
        if (TryFindHireableWorker(sim, out string detailWorkerId))
        {
            _hud.PressWorkerHire(detailWorkerId);
        }

        _hud.OpenWorkerDetail("farmer");
        return;
    }

    /// <summary>截图演示模式：license。</summary>
    private void RunDemoLicense(ISimulation sim)
    {
        // 成长-执照：买下草莓执照，面板里同时能看到已解锁行与另外两张默认执照。
        AdvanceToDaytime(sim);
        _hud.OpenGrowth();
        if (_hud.LicenseBuyEnabled("strawberry_license"))
        {
            _hud.PressLicenseBuy("strawberry_license");
        }

        _hud.RefreshGrowth();
        return;
    }

    /// <summary>截图演示模式：research。</summary>
    private async Task RunDemoResearchAsync(ISimulation sim)
    {
        // 成长-研究：不购买，滚到研究树；截图里同时有可研究的土壤学与
        // 因前置未满足而禁用的胡萝卜育种。
        AdvanceToDaytime(sim);
        _hud.OpenGrowth();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        _hud.ScrollGrowthToResearch();
        return;
    }

    /// <summary>截图演示模式：growth-detail。</summary>
    private void RunDemoGrowthDetail(ISimulation sim)
    {
        // 成长详情：成长面板上方居中 760×420 浮层，展示「胡萝卜育种」6 行只读字段。
        AdvanceToDaytime(sim);
        _hud.OpenGrowth();
        _hud.OpenGrowthDetailResearch("carrot_breed");
        return;
    }

    /// <summary>截图演示模式：place。</summary>
    private void RunDemoPlace(ISimulation sim)
    {
        // 城镇-场所：开放农夫市集；截图里同时有已开放行与条件未满足的天文台。
        AdvanceToDaytime(sim);
        _hud.OpenTown();
        if (_hud.PlaceOpenEnabled("farmers_market"))
        {
            _hud.PressPlaceOpen("farmers_market");
        }

        _hud.RefreshTown();
        return;
    }
}
