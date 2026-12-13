using System;
using System.IO;
using System.Text;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.World;
using Godot;

namespace Funfun.Game.App;

/// <summary>
/// 压测冒烟：30×30 地图、64 作物、20 建筑、20 动物、10 工人，
/// 固定步 600 tick，断言视图节点不随时间增长、单次刷新世界查询有上限。
/// </summary>
public partial class Main
{
    private const int StressWarmupTicks = 60;
    private const int StressMeasureTicks = 540;

    private void RunStressSmoke(ISimulation sim)
    {
        _simHost.Realtime = false;

        MapDef map = sim.Content.Map;
        int plots = sim.World.Count<Soil>();
        int crops = sim.World.Count<Crop>();
        int buildings = sim.World.Count<Building>();
        int animals = sim.World.Count<Animal>();
        int workers = sim.World.Count<Worker>();
        bool contentOk = map.Width == 30
            && map.Height == 30
            && plots == 64
            && crops == 64
            && buildings == 20
            && animals == 20
            && workers == 10;

        // 预热：让事件队列与各层节点池达到稳态，再开始取样。
        // 必须逐 tick 推进：StepTicks(n) 只发一次 Ticked，无法测出单帧查询峰值。
        long startTick = sim.Tick;
        StepOneTickAtATime(StressWarmupTicks);

        int viewNodesStart = _world.ViewNodeCount;
        int actorNodesStart = _world.ActorNodeCount;
        int plotNodesStart = _world.PlotNodeCount;
        int cropNodesStart = _world.CropSpriteNodeCount;
        int planMarkNodesStart = _world.PlanMarkNodeCount;
        int buildingNodesStart = _world.BuildingCount;
        int animalNodesStart = _world.AnimalCount;
        int workerNodesStart = _world.WorkerCount;

        _world.ResetQueryStats();
        StepOneTickAtATime(StressMeasureTicks / 2);
        long firstPeak = _world.QueryStats.Peak;
        long firstTotal = _world.QueryStats.Total;
        long firstSamples = _world.QueryStats.Samples;
        int viewNodesMid = _world.ViewNodeCount;
        int planMarkNodesMid = _world.PlanMarkNodeCount;

        _world.ResetQueryStats();
        StepOneTickAtATime(StressMeasureTicks - StressMeasureTicks / 2);
        long secondPeak = _world.QueryStats.Peak;
        long secondTotal = _world.QueryStats.Total;
        long secondSamples = _world.QueryStats.Samples;
        int viewNodesEnd = _world.ViewNodeCount;
        int planMarkNodesEnd = _world.PlanMarkNodeCount;

        bool nodeStable = viewNodesStart == viewNodesMid
            && viewNodesMid == viewNodesEnd
            && actorNodesStart == _world.ActorNodeCount
            && plotNodesStart == _world.PlotNodeCount
            && cropNodesStart == _world.CropSpriteNodeCount
            && planMarkNodesStart == planMarkNodesMid
            && planMarkNodesMid == planMarkNodesEnd;
        bool poolsStable = _world.BuildingCount == buildingNodesStart
            && _world.AnimalCount == animalNodesStart
            && _world.WorkerCount == workerNodesStart
            && _world.ActiveCropCount == crops
            && _world.PlotNodeCount == plots;
        bool queryOk = firstPeak <= WorldRoot.StressQueryCapPerFrame
            && secondPeak <= WorldRoot.StressQueryCapPerFrame
            && firstPeak > 0
            && secondPeak > 0;
        bool tickOk = sim.Tick - startTick == StressWarmupTicks + StressMeasureTicks;
        bool ok = contentOk && nodeStable && poolsStable && queryOk && tickOk;

        double firstAvg = firstSamples > 0 ? firstTotal / (double)firstSamples : 0;
        double secondAvg = secondSamples > 0 ? secondTotal / (double)secondSamples : 0;
        var report = new StringBuilder();
        report.Append("stress: map=").Append(map.Width).Append('x').Append(map.Height)
            .Append(" plots=").Append(plots)
            .Append(" crops=").Append(crops)
            .Append(" buildings=").Append(buildings)
            .Append(" animals=").Append(animals)
            .Append(" workers=").Append(workers)
            .Append(" contentOk=").Append(contentOk).Append('\n');
        report.Append("stressNodes: start=").Append(viewNodesStart)
            .Append(" mid=").Append(viewNodesMid)
            .Append(" end=").Append(viewNodesEnd)
            .Append(" actors=").Append(actorNodesStart).Append("->").Append(_world.ActorNodeCount)
            .Append(" plotNodes=").Append(plotNodesStart)
            .Append(" cropNodes=").Append(cropNodesStart)
            .Append(" planMarkNodes=").Append(planMarkNodesStart)
            .Append("->").Append(planMarkNodesEnd)
            .Append(" planMarkVisible=").Append(_world.PlanMarkVisibleCount)
            .Append(" stable=").Append(nodeStable).Append('\n');
        report.Append("stressPools: buildings=").Append(_world.BuildingCount)
            .Append(" animals=").Append(_world.AnimalCount)
            .Append(" workers=").Append(_world.WorkerCount)
            .Append(" activeCrops=").Append(_world.ActiveCropCount)
            .Append(" plotNodes=").Append(_world.PlotNodeCount)
            .Append(" ok=").Append(poolsStable).Append('\n');
        report.Append("stressQueries: cap=").Append(WorldRoot.StressQueryCapPerFrame)
            .Append(" firstPeak=").Append(firstPeak)
            .Append(" secondPeak=").Append(secondPeak)
            .Append(" firstAvg=").Append(firstAvg.ToString("0.0"))
            .Append(" secondAvg=").Append(secondAvg.ToString("0.0"))
            .Append(" samples=").Append(firstSamples).Append('/').Append(secondSamples)
            .Append(" ok=").Append(queryOk).Append('\n');
        report.Append("stressTick: tick=").Append(sim.Tick)
            .Append(" ok=").Append(tickOk).Append('\n')
            .Append("result=").Append(ok ? "PASS" : "FAIL").Append('\n');

        GD.Print(report.ToString());
        WriteStressReport(report.ToString());
        GetTree().Quit(ok ? 0 : 1);
    }

    /// <summary>逐 tick 推进，让每次 Ticked 都走一遍视图刷新与查询统计。</summary>
    private void StepOneTickAtATime(int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            _simHost.StepTicks(1);
        }
    }

    private static void WriteStressReport(string report)
    {
        try
        {
            string gameRoot = ProjectSettings.GlobalizePath("res://");
            string path = Path.GetFullPath(Path.Combine(gameRoot, "..", "tools", "stress-output.txt"));
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
            File.WriteAllText(path, report);
        }
        catch (Exception exception)
        {
            GD.PushError("写压测报告失败：" + exception.Message);
        }
    }
}
