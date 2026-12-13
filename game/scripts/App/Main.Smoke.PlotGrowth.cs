using System;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Input;
using Funfun.Game.World;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 47 批 smoke：地块信息面板的生长进度条与剩余时间。
    /// 空地隐藏；带作物未熟时百分比与契约 StageProgress/StageRequirement 一致；
    /// 堆肥推进后百分比严格变大；成熟后为 100；建筑模式进度条保持可见（防回归）。
    /// </summary>
    private bool RunPlotGrowthSmoke(out string detail)
    {
        ISimulation live = _simHost.Simulation;

        // 1) 空地：只显示「可播种/撂荒」，进度条必须隐藏。
        int emptyPlot = FindEmptyPlotValue(live);
        bool emptyOk = false;
        if (emptyPlot != 0)
        {
            _world.SelectPlot(emptyPlot);
            emptyOk = _hud.PlotPanelOpen && !_hud.InfoProgressVisible;
        }

        bool growOk = false;
        bool compostOk = false;
        bool matureOk = false;
        double percentBefore = -1;
        double percentAfter = -1;
        double percentAfterTick = -1;
        double maturePercent = -1;
        double expectedPercent = -1;
        string compostDetail = string.Empty;
        long stageProgressBefore = 0;
        long stageRequirementBefore = 0;
        int growthPlot = TryPlantOnFirstUsablePlot(live);

        if (growthPlot != 0)
        {
            PlotInfo planted = _world.GetPlotInfo(growthPlot);
            stageProgressBefore = planted.StageProgress;
            stageRequirementBefore = planted.StageRequirement;
            expectedPercent = planted.StageProgress * 100.0
                / Math.Max(1, planted.StageRequirement);

            _world.SelectPlot(growthPlot);
            percentBefore = _hud.InfoProgressValue;
            growOk = _hud.PlotPanelOpen
                && _hud.InfoProgressVisible
                && planted.HasCrop
                && !planted.Mature
                && planted.StageRequirement > 0
                && Math.Abs(percentBefore - expectedPercent) <= 1.0
                && _hud.InfoStateText.Contains("本轮", StringComparison.Ordinal)
                && _hud.InfoValueText.Contains("本阶段还差", StringComparison.Ordinal);

            // 2) 堆肥只走契约命令推进进度；不 sleep，直接重读面板。
            //    前面的道具批次可能已经持有堆肥，先看库存，避免 GrantItem 撞 HaveMax。
            live.Content.Items.TryGetHandle("compost", out int compostHandle);
            bool compostReady = compostHandle >= 0
                && (live.Rules.Inventory.CountItems(compostHandle) > 0
                    || live.Execute(new GrantItem("compost", 1)).IsSuccess);
            CommandResult compost = compostReady
                ? live.Execute(new UseItemAt("compost", new EntityId(growthPlot)))
                : CommandResult.Fail(CommandError.ItemOutOfStock);
            live.DrainEvents();
            PlotInfo advanced = _world.GetPlotInfo(growthPlot);
            _world.SelectPlot(growthPlot);
            percentAfter = _hud.InfoProgressValue;
            // dev 规则 StageRequirement = 1,000,000，堆肥只有 +40；ProgressBar 默认 step=1
            // 会把 0.004% 取整成 0。这里继续走 30 tick 让整数百分比可见地变大，
            // 全程不 sleep、不直接改状态。
            _simHost.StepTicks(30);
            PlotInfo ticked = _world.GetPlotInfo(growthPlot);
            _world.SelectPlot(growthPlot);
            percentAfterTick = _hud.InfoProgressValue;
            compostDetail = "ready=" + compostReady
                + " err=" + compost.Error
                + " progress=" + planted.StageProgress + "->" + advanced.StageProgress
                + "->" + ticked.StageProgress
                + " stage=" + planted.Stage + "->" + advanced.Stage
                + " percent=" + percentAfter.ToString("0.###")
                + "->" + percentAfterTick.ToString("0.###")
                + " state=[" + _hud.InfoStateText + "]";
            compostOk = compost.IsSuccess
                && (advanced.StageProgress > planted.StageProgress
                    || advanced.Stage > planted.Stage
                    || (advanced.Mature && !planted.Mature))
                && percentAfterTick > percentBefore;

            // 3) 走 tick 到成熟：百分比必须满格，文案保留「已成熟」。
            _simHost.StepTicks(720);
            PlotInfo matured = _world.GetPlotInfo(growthPlot);
            _world.SelectPlot(growthPlot);
            maturePercent = _hud.InfoProgressValue;
            matureOk = matured.Mature
                && _hud.InfoProgressVisible
                && Math.Abs(maturePercent - 100.0) <= 0.01
                && _hud.InfoStateText.Contains("已成熟", StringComparison.Ordinal);
        }

        // 4) 建筑模式沿用同一进度条：不得被地块改动影响。
        bool buildingOk = false;
        WorldPick workshop = _world.PickCell(16, 19);
        if (workshop.Kind == WorldPickKind.Building)
        {
            _picker.PickCell(16, 19);
            buildingOk = _hud.BuildingPanelOpen && _hud.InfoProgressVisible;
        }

        bool ok = emptyOk && growOk && compostOk && matureOk && buildingOk;
        detail = "plotGrowth: emptyVisible=" + (emptyPlot == 0 ? "n/a" : emptyOk.ToString())
            + " emptyPlot=" + emptyPlot
            + " growthPlot=" + growthPlot
            + " progress=" + stageProgressBefore + "/" + stageRequirementBefore
            + " percent=" + percentBefore.ToString("0.###")
            + " expected=" + expectedPercent.ToString("0.###")
            + " percentAfterCompost=" + percentAfter.ToString("0.###")
            + " percentAfterTick=" + percentAfterTick.ToString("0.###")
            + " compostDetail=" + compostDetail
            + " matureValue=" + maturePercent.ToString("0.###")
            + " emptyOk=" + emptyOk
            + " growOk=" + growOk
            + " compostOk=" + compostOk
            + " matureOk=" + matureOk
            + " buildingVisible=" + buildingOk
            + " allOk=" + ok + "\n";
        return ok;
    }

    /// <summary>按内容表顺序在空地块试种，返回第一个成功播种的地块 id；只走契约 Validate/Execute。</summary>
    private static int TryPlantOnFirstUsablePlot(ISimulation sim)
    {
        foreach (EntityId entity in sim.World.EntitiesWith<Soil>())
        {
            if (sim.World.Has<Crop>(entity))
            {
                continue;
            }

            for (int i = 0; i < sim.Content.Crops.Count; i++)
            {
                CropDef definition = sim.Content.Crops[i];
                if (!definition.Plantable)
                {
                    continue;
                }

                var plant = new PlantCrop(entity, definition.Id);
                if (!sim.Validate(plant).IsSuccess)
                {
                    continue;
                }

                if (sim.Execute(plant).IsSuccess)
                {
                    return entity.Value;
                }
            }
        }

        return 0;
    }
}
