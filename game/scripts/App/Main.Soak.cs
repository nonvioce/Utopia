using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Sim;
using Funfun.Game.UI;
using Funfun.Game.World;
using Godot;

namespace Funfun.Game.App;

/// <summary>
/// 性能长跑（<c>--smoke --soak</c>）：压测规模内容连续推进 5 万 tick，
/// 用真实现表现层事件/刷新链路做命令 churn，并在 GC 后采样托管堆。
/// 断言：场景/视图/对象池节点不增长、池空闲不超过上限且总量稳定、
/// 托管堆不线性上涨、单帧世界查询不超上限、动态信号可断开、Timer/Tween 不堆积。
/// 只读/只调既有命令与信号，不重算任何游戏规则。
/// </summary>
public partial class Main
{
    public const int SoakDefaultTicks = 50000;
    private const int SoakWarmupTicks = 2000;
    private const int SoakSampleTicks = 5000;
    private const int SoakCommandEveryTicks = 400;

    /// <summary>托管堆允许的样本内波动（字节）与整段净增长上限，防 GC 噪声误报。</summary>
    private const long SoakHeapRangeLimitBytes = 3L * 1024L * 1024L;
    private const long SoakHeapGrowthLimitBytes = 2L * 1024L * 1024L;


    private void RunSoakSmoke(ISimulation sim)
    {
        var report = new StringBuilder();
        bool ok = false;
        try
        {
            ok = RunSoakCore(sim, report);
        }
        catch (Exception exception)
        {
            report.Append("soakException: ").Append(exception).Append('\n');
            report.Append("result=FAIL\n");
            ok = false;
        }

        GD.Print(report.ToString());
        WriteSoakReport(report.ToString());
        GetTree().Quit(ok ? 0 : 1);
    }

    private bool RunSoakCore(ISimulation sim, StringBuilder report)
    {
        _simHost.Realtime = false;
        bool previousReducedMotion = UiMotion.ReducedMotion;
        // 无真实帧时钟的固定步长跑：关闭短命 UI/粒子动效，避免把「1.1s 真实时间淡出」
        // 误算成节点/内存泄漏；动效路径由既有 --smoke 专项覆盖。
        UiMotion.ReducedMotion = true;
        ISimulation live = _simHost.Simulation;
        double stepDelta = Math.Max(0.001, live.Calendar.RealMsPerTick / 1000.0);
        int totalTicks = ReadSoakTicks();
        int sampleTicks = Math.Min(SoakSampleTicks, Math.Max(100, totalTicks / 5));
        int sampleCount = Math.Max(2, totalTicks / sampleTicks);
        _soakDebugHeap = HasUserArg("--soak-heap-debug");
        foreach (string value in OS.GetCmdlineUserArgs())
        {
            const string maskPrefix = "--soak-hud-mask=";
            if (value.StartsWith(maskPrefix, StringComparison.Ordinal))
            {
                int.TryParse(value.Substring(maskPrefix.Length), out Hud.SoakDebugMask);
            }

            const string processPrefix = "--soak-process-mask=";
            if (value.StartsWith(processPrefix, StringComparison.Ordinal))
            {
                int.TryParse(value.Substring(processPrefix.Length), out Hud.SoakProcessMask);
            }
        }

        // 先补足金币，避免长跑中因缺钱让建造/雇工/播种校验大面积失败。
        sim.Execute(new GrantGold(1000000));
        _simHost.StepTicks(0);

        // 预热：推进并运行完整命令 churn（含工人/建筑池 churn），再取稳态基线。
        var work = new SoakWork();
        int warmupRemaining = SoakWarmupTicks;
        int warmupCycle = 0;
        while (warmupRemaining > 0)
        {
            int chunk = Math.Min(SoakCommandEveryTicks, warmupRemaining);
            RunSoakCommandCycleWithProbe(live, warmupCycle++, work, stepDelta);
            RunSoakTicks(live, chunk, stepDelta);
            warmupRemaining -= chunk;
        }

        long startTick = live.Tick;
        work.ProbeCycles = 0;
        work.ProbeHits = 0;
        work.ProbeLeaks = 0;
        int signalBaseline = CountAllSignalConnections();
        _soakDebugPanels = _hud.DebugVisiblePanels();
        var events = new SoakEvents();
        SubscribeSoakEventProbes(events);
        int signalWithProbes = CountAllSignalConnections();

        SoakNodeSample baselineNodes = CaptureSoakNodes();
        List<PoolSnapshot> baselinePools = CopyPoolSnapshots(_world.PoolSnapshots());
        long baselineHeap = SampleManagedHeap();
        int baselineNoticeQueue = _hud.NoticeQueueLength;
        long baselineAllocated = GC.GetTotalAllocatedBytes(precise: false);

        report.Append("== soak test ==\n");
        report.Append("soak: requestedTicks=").Append(totalTicks)
            .Append(" warmup=").Append(SoakWarmupTicks)
            .Append(" sampleTicks=").Append(sampleTicks)
            .Append(" samples=").Append(sampleCount)
            .Append(" frameDeltaMs=").Append((stepDelta * 1000.0).ToString("0"))
            .Append(" hudMask=").Append(Hud.SoakDebugMask)
            .Append(" stress=").Append(_stressMode)
            .Append(" map=").Append(live.Content.Map.Width).Append('x').Append(live.Content.Map.Height)
            .Append('\n');
        report.Append("soakBaseline: tick=").Append(startTick)
            .Append(" ").Append(baselineNodes.Describe())
            .Append(" heap=").Append(baselineHeap)
            .Append(" signals=").Append(signalBaseline).Append('/').Append(signalWithProbes)
            .Append(" noticeQueue=").Append(baselineNoticeQueue)
            .Append(" panels=[").Append(_soakDebugPanels).Append("]")
            .Append(" pools=[").Append(FormatPools(baselinePools)).Append("]\n");

        var samples = new List<SoakSampler>(sampleCount);
        bool nodesStable = true;
        bool poolsStable = true;
        bool queryOk = true;
        bool signalsStable = true;
        bool noticesBounded = true;
        var frameMs = new List<double>(sampleCount);
        long maxQueryPeak = 0;

        int completedTicks = 0;
        int cycle = 0;
        for (int sample = 0; sample < sampleCount; sample++)
        {
            int windowTicks = sample == sampleCount - 1
                ? totalTicks - completedTicks
                : Math.Min(sampleTicks, totalTicks - completedTicks);
            if (windowTicks <= 0)
            {
                break;
            }

            _world.ResetQueryStats();
            double windowMs = 0;
            int remaining = windowTicks;
            while (remaining > 0)
            {
                int chunk = Math.Min(SoakCommandEveryTicks, remaining);
                long h0 = _soakDebugHeap ? SampleManagedHeap() : 0;
                RunSoakCommandCycleWithProbe(live, cycle++, work, stepDelta);
                long h1 = _soakDebugHeap ? SampleManagedHeap() : 0;
                windowMs += RunSoakTicks(live, chunk, stepDelta);
                long h2 = _soakDebugHeap ? SampleManagedHeap() : 0;
                if (_soakDebugHeap)
                {
                    GD.Print("soakHeapDebug: tick=" + (live.Tick - startTick)
                        + " cycle=" + (cycle - 1)
                        + " cmdDelta=" + (h1 - h0)
                        + " chunkDelta=" + (h2 - h1)
                        + " total=" + h2);
                }

                remaining -= chunk;
            }

            completedTicks += windowTicks;
            SoakNodeSample nodes = CaptureSoakNodes();
            List<PoolSnapshot> pools = CopyPoolSnapshots(_world.PoolSnapshots());
            long heap = SampleManagedHeap();
            long queryPeak = _world.QueryStats.Peak;
            int connections = CountAllSignalConnections();
            int noticeQueue = _hud.NoticeQueueLength;
            double msPerTick = windowTicks > 0 ? windowMs / windowTicks : 0;

            bool nodeSampleOk = nodes.SameStableAs(baselineNodes)
                && PoolCountsMatchNodes(pools, nodes);
            bool poolSampleOk = PoolsStable(baselinePools, pools);
            bool signalSampleOk = connections == signalWithProbes;
            bool querySampleOk = queryPeak > 0 && queryPeak <= WorldRoot.StressQueryCapPerFrame;
            bool noticeSampleOk = noticeQueue <= Hud.MaxNoticeQueue;
            bool stable = nodeSampleOk && poolSampleOk && signalSampleOk && querySampleOk && noticeSampleOk;
            nodesStable &= nodeSampleOk;
            poolsStable &= poolSampleOk;
            queryOk &= querySampleOk;
            signalsStable &= signalSampleOk;
            noticesBounded &= noticeSampleOk;
            maxQueryPeak = Math.Max(maxQueryPeak, queryPeak);
            frameMs.Add(msPerTick);

            samples.Add(new SoakSampler
            {
                Label = "s" + (sample + 1),
                Tick = live.Tick - startTick,
                HeapBytes = heap,
                MsPerTick = msPerTick,
                QueryPeak = queryPeak,
                Nodes = nodes,
                Pools = FormatPools(pools),
                SignalConnections = connections,
                NoticeQueue = noticeQueue,
                Stable = stable,
            });
        }

        int tickEventsBeforeUnsub = events.Ticked;
        UnsubscribeSoakEventProbes(events);
        _simHost.StepTicks(0);
        int signalAfter = CountAllSignalConnections();
        bool unsubscribeSilent = events.Ticked == tickEventsBeforeUnsub;
        signalsStable &= signalAfter == signalBaseline && unsubscribeSilent && work.ProbeLeaks == 0;

        long endTick = live.Tick;
        long endHeap = SampleManagedHeap();
        long totalAllocated = GC.GetTotalAllocatedBytes(precise: false);
        SoakNodeSample endNodes = CaptureSoakNodes();
        List<PoolSnapshot> endPools = CopyPoolSnapshots(_world.PoolSnapshots());
        bool endNodeOk = endNodes.SameStableAs(baselineNodes) && PoolCountsMatchNodes(endPools, endNodes);
        bool endPoolOk = PoolsStable(baselinePools, endPools);
        nodesStable &= endNodeOk;
        poolsStable &= endPoolOk;

        bool heapOk = EvaluateHeapTrend(samples, baselineHeap, out string heapSummary);
        double beforeMs = frameMs.Count > 0 ? frameMs[0] : 0;
        double afterMs = frameMs.Count > 0 ? frameMs[frameMs.Count - 1] : 0;
        bool frameOk = beforeMs > 0 && afterMs <= beforeMs * 1.5 + 1.0;
        bool tickOk = endTick - startTick == totalTicks;
        bool eventsOk = events.CropHarvested > 0
            && events.CropPlanted > 0
            && events.AnimalProduced > 0
            && events.BuildingPlaced > 0
            && events.BuildingDemolished > 0
            && events.WorkerHired > 0
            && events.WorkerFired > 0
            && events.Notice > 0
            && events.GoldChanged > 0;
        bool workOk = work.Harvest > 0
            && work.Plant > 0
            && work.Water > 0
            && work.Sell > 0
            && work.Feed > 0
            && work.Build > 0
            && work.Demolish > 0
            && work.ProbeCycles > 0
            && work.ProbeLeaks == 0;
        bool timersOk = endNodes.TimerNodes == baselineNodes.TimerNodes
            && endNodes.Tweens == baselineNodes.Tweens;
        bool ok = nodesStable
            && poolsStable
            && queryOk
            && heapOk
            && frameOk
            && tickOk
            && signalsStable
            && noticesBounded
            && eventsOk
            && workOk
            && timersOk;

        report.Append("soakTicks: start=").Append(startTick)
            .Append(" end=").Append(endTick)
            .Append(" delta=").Append(endTick - startTick)
            .Append(" expected=").Append(totalTicks)
            .Append(" ok=").Append(tickOk).Append('\n');
        report.Append("soakNodes: baseline=[").Append(baselineNodes.Describe())
            .Append("] end=[").Append(endNodes.Describe())
            .Append("] stable=").Append(nodesStable).Append('\n');
        report.Append("soakPools: baseline=[").Append(FormatPools(baselinePools))
            .Append("] end=[").Append(FormatPools(endPools))
            .Append("] stable=").Append(poolsStable)
            .Append(" actorPoolSum=").Append(ActorPoolTotal(endPools))
            .Append("/").Append(endNodes.ActorNodes)
            .Append(" plotPool=").Append(PoolTotal(endPools, "plots"))
            .Append("/").Append(endNodes.PlotNodes)
            .Append(" cropPool=").Append(PoolTotal(endPools, "crops"))
            .Append("/").Append(endNodes.CropNodes)
            .Append('\n');
        report.Append("soakHeap: baseline=").Append(baselineHeap)
            .Append(" end=").Append(endHeap)
            .Append(" rangeLimit=").Append(SoakHeapRangeLimitBytes)
            .Append(" growthLimit=").Append(SoakHeapGrowthLimitBytes)
            .Append(" ").Append(heapSummary)
            .Append(" ok=").Append(heapOk).Append('\n');
        report.Append("soakFrame: beforeMs=").Append(beforeMs.ToString("0.000"))
            .Append(" afterMs=").Append(afterMs.ToString("0.000"))
            .Append(" deltaPct=").Append(beforeMs > 0
                ? ((afterMs - beforeMs) / beforeMs * 100.0).ToString("0.0")
                : "0.0")
            .Append(" ok=").Append(frameOk).Append('\n');
        report.Append("soakQueries: cap=").Append(WorldRoot.StressQueryCapPerFrame)
            .Append(" maxPeak=").Append(maxQueryPeak)
            .Append(" ok=").Append(queryOk).Append('\n');
        report.Append("soakSignals: baseline=").Append(signalBaseline)
            .Append(" withProbes=").Append(signalWithProbes)
            .Append(" end=").Append(signalAfter)
            .Append(" cycles=").Append(work.ProbeCycles)
            .Append(" probeHits=").Append(work.ProbeHits)
            .Append(" leaks=").Append(work.ProbeLeaks)
            .Append(" silent=").Append(unsubscribeSilent)
            .Append(" ok=").Append(signalsStable).Append('\n');
        report.Append("soakTimers: timerNodes=").Append(endNodes.TimerNodes)
            .Append("/").Append(baselineNodes.TimerNodes)
            .Append(" tweens=").Append(endNodes.Tweens)
            .Append("/").Append(baselineNodes.Tweens)
            .Append(" noticeQueue=").Append(_hud.NoticeQueueLength)
            .Append("/").Append(Hud.MaxNoticeQueue)
            .Append(" bounded=").Append(noticesBounded)
            .Append(" ok=").Append(timersOk).Append('\n');
        report.Append("soakEvents: ticked=").Append(events.Ticked)
            .Append(" planted=").Append(events.CropPlanted)
            .Append(" harvested=").Append(events.CropHarvested)
            .Append(" watered=").Append(events.CropWatered)
            .Append(" fed=").Append(events.AnimalsFed)
            .Append(" gathered=").Append(events.Gathered)
            .Append(" factoryStarted=").Append(events.FactoryJobStarted)
            .Append(" factoryCompleted=").Append(events.FactoryJobCompleted)
            .Append(" produced=").Append(events.AnimalProduced)
            .Append(" visitorIn=").Append(events.VisitorArrived)
            .Append(" visitorOut=").Append(events.VisitorDeparted)
            .Append(" hired=").Append(events.WorkerHired)
            .Append(" fired=").Append(events.WorkerFired)
            .Append(" placed=").Append(events.BuildingPlaced)
            .Append(" demolished=").Append(events.BuildingDemolished)
            .Append(" notice=").Append(events.Notice)
            .Append(" gold=").Append(events.GoldChanged)
            .Append(" ok=").Append(eventsOk).Append('\n');
        report.Append("soakWork: harvest=").Append(work.Harvest)
            .Append(" plant=").Append(work.Plant)
            .Append(" water=").Append(work.Water)
            .Append(" sell=").Append(work.Sell)
            .Append(" feed=").Append(work.Feed)
            .Append(" gather=").Append(work.Gather)
            .Append(" factory=").Append(work.Factory)
            .Append(" hire=").Append(work.Hire)
            .Append(" fire=").Append(work.Fire)
            .Append(" build=").Append(work.Build)
            .Append(" demolish=").Append(work.Demolish)
            .Append(" probes=").Append(work.ProbeCycles)
            .Append(" ok=").Append(workOk).Append('\n');
        report.Append("soakAllocated: baseline=").Append(baselineAllocated)
            .Append(" end=").Append(totalAllocated)
            .Append(" delta=").Append(totalAllocated - baselineAllocated).Append('\n');
        for (int i = 0; i < samples.Count; i++)
        {
            SoakSampler item = samples[i];
            report.Append("soakSample[").Append(item.Label).Append("]: tick=").Append(item.Tick)
                .Append(" heap=").Append(item.HeapBytes)
                .Append(" msPerTick=").Append(item.MsPerTick.ToString("0.000"))
                .Append(" queryPeak=").Append(item.QueryPeak)
                .Append(" signals=").Append(item.SignalConnections)
                .Append(" noticeQ=").Append(item.NoticeQueue)
                .Append(" ").Append(item.Nodes.Describe())
                .Append(" pools=[").Append(item.Pools).Append("]")
                .Append(" ok=").Append(item.Stable).Append('\n');
        }

        report.Append("result=").Append(ok ? "PASS" : "FAIL").Append('\n');
        UiMotion.ReducedMotion = previousReducedMotion;
        return ok;
    }



}
