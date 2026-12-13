using System;
using Funfun.Sim;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 51 批 smoke：地块「种植计划」世界层图标。
    /// 空地设计划 → 图标显示；关闭计划（句柄回 -1）→ 隐藏；指定工人 → 金点可见；
    /// 播种出 Crop 后同一 tick 隐藏；存档往返重绑视图后计数与读档前一致。
    /// 只读 PlotPlan/Content.Crops，不调 Validate 之外的表现层规则、不写状态。
    /// </summary>
    private bool RunPlotPlanMarkSmoke(out string detail)
    {
        ISimulation live = _simHost.Simulation;
        int plot = FindPlanMarkPlot(live);
        string cropId = plot == 0 ? string.Empty : FindPlanCrop(live, plot);
        if (plot == 0 || cropId.Length == 0)
        {
            detail = "plotPlanMark: no usable plot plot=" + plot + " crop=[" + cropId + "]\n";
            return false;
        }

        int countBefore = _world.PlanMarkVisibleCount;

        // 1) 空地设计划：命令成功路径必须立即刷新世界图标。
        _world.SelectPlot(plot);
        _hud.ShowPlot(_world.GetPlotInfo(plot));
        _hud.SelectPlotPlan(cropId);
        bool planned = live.World.TryGet(new EntityId(plot), out PlotPlan plan)
            && plan.Enabled
            && plan.CropHandle >= 0;
        int countAfterShow = _world.PlanMarkVisibleCount;
        bool showOk = planned
            && _world.PlotPlanMarkVisible(plot)
            && countAfterShow == countBefore + 1
            && !_world.PlotPlanWorkerDotVisible(plot);

        // 2) 关闭计划：契约把句柄写回 -1，图标必须隐藏。
        _hud.SelectPlotPlan(string.Empty);
        bool disabled = live.World.TryGet(new EntityId(plot), out PlotPlan offPlan)
            && !offPlan.Enabled
            && offPlan.CropHandle < 0;
        int countAfterDisable = _world.PlanMarkVisibleCount;
        bool hideOk = disabled
            && !_world.PlotPlanMarkVisible(plot)
            && countAfterDisable == countBefore;

        // 3) 指定工人：金点可见；只读断言，不自己算谁该被派。
        int workerId = FindFirstWorkerValue(live);
        bool workerOk = false;
        if (workerId != 0)
        {
            _hud.SelectPlotPlan(cropId);
            _hud.SelectPreferredWorker(workerId);
            workerOk = live.World.TryGet(new EntityId(plot), out PlotPlan workerPlan)
                && workerPlan.Enabled
                && workerPlan.PreferredWorker.Value == workerId
                && _world.PlotPlanMarkVisible(plot)
                && _world.PlotPlanWorkerDotVisible(plot)
                && _world.PlanMarkVisibleCount == countBefore + 1;
        }

        // 4) 播种出 Crop：同一 tick 的 CropPlanted 事件走 RefreshPlot，标记让位给真实作物。
        bool plantOk = _simHost.TryPlant(plot, cropId)
            && live.World.Has<Crop>(new EntityId(plot));
        _world.RefreshPlot(plot);
        bool cropHideOk = plantOk
            && !_world.PlotPlanMarkVisible(plot)
            && _world.PlanMarkVisibleCount == countBefore;

        // 5) 存档往返：另一块空地设计划 + 工人，读档重绑视图后计数与读档前一致。
        bool saveOk = false;
        int saveCountBefore = -1;
        int saveCountAfter = -1;
        int savePlot = FindPlanMarkPlot(live);
        string saveCrop = savePlot == 0 ? string.Empty : FindPlanCrop(live, savePlot);
        if (savePlot != 0 && saveCrop.Length > 0 && _factory is not null && _content is not null)
        {
            _world.SelectPlot(savePlot);
            _hud.ShowPlot(_world.GetPlotInfo(savePlot));
            _hud.SelectPlotPlan(saveCrop);
            int saveWorker = FindFirstWorkerValue(live);
            if (saveWorker != 0)
            {
                _hud.SelectPreferredWorker(saveWorker);
            }

            saveCountBefore = _world.PlanMarkVisibleCount;
            bool specificBefore = _world.PlotPlanMarkVisible(savePlot)
                && (saveWorker == 0 || _world.PlotPlanWorkerDotVisible(savePlot));
            SimulationLoadResult loaded = _factory.Load(
                _content,
                live.Save(),
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (loaded.IsSuccess && loaded.Simulation is not null)
            {
                ApplyLoadedSimulation(loaded.Simulation);
                saveCountAfter = _world.PlanMarkVisibleCount;
                saveOk = specificBefore
                    && _world.PlotPlanMarkVisible(savePlot)
                    && (saveWorker == 0 || _world.PlotPlanWorkerDotVisible(savePlot))
                    && saveCountAfter == saveCountBefore;
            }
        }

        bool ok = showOk && hideOk && workerOk && cropHideOk && saveOk;
        detail = "plotPlanMark: plot=" + plot + " crop=" + cropId
            + " count=" + countBefore + "->" + countAfterShow + "->" + countAfterDisable
            + " planned=" + planned + " showOk=" + showOk
            + " disabled=" + disabled + " hideOk=" + hideOk
            + " worker=" + workerId + " workerOk=" + workerOk
            + " plant=" + plantOk + " cropHideOk=" + cropHideOk
            + " savePlot=" + savePlot + " saveCount=" + saveCountBefore + "->" + saveCountAfter
            + " saveOk=" + saveOk
            + " allOk=" + ok + "\n";
        return ok;
    }

    /// <summary>挑一块未撂荒、无作物的空地；exclude 用于跳过已用过的地块。</summary>
    private static int FindPlanMarkPlot(ISimulation sim, int exclude = 0)
    {
        foreach (EntityId entity in sim.World.EntitiesWith<Soil, GridPosition>())
        {
            if (entity.Value == exclude
                || sim.World.Has<Crop>(entity)
                || !sim.World.TryGet(entity, out Soil soil)
                || soil.Fallowed)
            {
                continue;
            }

            return entity.Value;
        }

        return 0;
    }

    /// <summary>按 id 取第一个工人；只读，不判断该派谁。</summary>
    private static int FindFirstWorkerValue(ISimulation sim)
    {
        int best = 0;
        foreach (EntityId entity in sim.World.EntitiesWith<Worker>())
        {
            if (best == 0 || entity.Value < best)
            {
                best = entity.Value;
            }
        }

        return best;
    }
}
