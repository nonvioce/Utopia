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

    private string _soakDebugPanels = string.Empty;
    private bool _soakDebugHeap;

    private sealed class SoakWork
    {
        public int Harvest;
        public int Plant;
        public int Water;
        public int Sell;
        public int Feed;
        public int Gather;
        public int Factory;
        public int Hire;
        public int Fire;
        public int Build;
        public int Demolish;
        public int ProbeCycles;
        public int ProbeHits;
        public int ProbeLeaks;
    }

    private sealed class SoakEvents
    {
        public int Ticked;
        public int CropPlanted;
        public int CropHarvested;
        public int CropWatered;
        public int AnimalsFed;
        public int Gathered;
        public int FactoryJobStarted;
        public int FactoryJobCompleted;
        public int AnimalProduced;
        public int VisitorArrived;
        public int VisitorDeparted;
        public int WorkerHired;
        public int WorkerFired;
        public int BuildingPlaced;
        public int BuildingDemolished;
        public int Notice;
        public int GoldChanged;

        public SimHost.TickedEventHandler? OnTicked;
        public SimHost.CropPlantedEventHandler? OnCropPlanted;
        public SimHost.CropHarvestedEventHandler? OnCropHarvested;
        public SimHost.CropWateredEventHandler? OnCropWatered;
        public SimHost.AnimalsFedEventHandler? OnAnimalsFed;
        public SimHost.GatheredEventHandler? OnGathered;
        public SimHost.FactoryJobStartedEventHandler? OnFactoryJobStarted;
        public SimHost.FactoryJobCompletedEventHandler? OnFactoryJobCompleted;
        public SimHost.AnimalProducedEventHandler? OnAnimalProduced;
        public SimHost.VisitorArrivedEventHandler? OnVisitorArrived;
        public SimHost.VisitorDepartedEventHandler? OnVisitorDeparted;
        public SimHost.WorkerHiredEventHandler? OnWorkerHired;
        public SimHost.WorkerFiredEventHandler? OnWorkerFired;
        public SimHost.BuildingPlacedEventHandler? OnBuildingPlaced;
        public SimHost.BuildingDemolishedEventHandler? OnBuildingDemolished;
        public SimHost.NoticeEventHandler? OnNotice;
        public SimHost.GoldChangedEventHandler? OnGoldChanged;
    }

    private readonly struct SoakNodeSample
    {
        public SoakNodeSample(
            int tree,
            int view,
            int terrain,
            int plot,
            int crop,
            int planMark,
            int actor,
            int decor,
            int hud,
            int timers,
            int tweens)
        {
            TreeNodes = tree;
            ViewNodes = view;
            TerrainNodes = terrain;
            PlotNodes = plot;
            CropNodes = crop;
            PlanMarkNodes = planMark;
            ActorNodes = actor;
            DecorNodes = decor;
            HudNodes = hud;
            TimerNodes = timers;
            Tweens = tweens;
        }

        public int TreeNodes { get; }
        public int ViewNodes { get; }
        public int TerrainNodes { get; }
        public int PlotNodes { get; }
        public int CropNodes { get; }
        public int PlanMarkNodes { get; }
        public int ActorNodes { get; }
        public int DecorNodes { get; }
        public int HudNodes { get; }
        public int TimerNodes { get; }
        public int Tweens { get; }

        public bool SameStableAs(SoakNodeSample baseline) =>
            TreeNodes == baseline.TreeNodes
            && ViewNodes == baseline.ViewNodes
            && TerrainNodes == baseline.TerrainNodes
            && PlotNodes == baseline.PlotNodes
            && CropNodes == baseline.CropNodes
            && PlanMarkNodes == baseline.PlanMarkNodes
            && ActorNodes == baseline.ActorNodes
            && DecorNodes == baseline.DecorNodes
            && HudNodes == baseline.HudNodes
            && TimerNodes == baseline.TimerNodes
            && Tweens == baseline.Tweens;

        public string Describe() =>
            "tree=" + TreeNodes + " view=" + ViewNodes + " terrain=" + TerrainNodes
            + " plot=" + PlotNodes + " crop=" + CropNodes + " planMark=" + PlanMarkNodes
            + " actor=" + ActorNodes + " decor=" + DecorNodes + " hud=" + HudNodes
            + " timers=" + TimerNodes + " tweens=" + Tweens;
    }

    private sealed class SoakSampler
    {
        public string Label = string.Empty;
        public long Tick;
        public long HeapBytes;
        public double MsPerTick;
        public long QueryPeak;
        public SoakNodeSample Nodes;
        public string Pools = string.Empty;
        public int SignalConnections;
        public int NoticeQueue;
        public bool Stable;
    }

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

    private static int ReadSoakTicks()
    {
        int ticks = SoakDefaultTicks;
        foreach (string value in OS.GetCmdlineUserArgs())
        {
            if (!value.StartsWith("--soak-ticks=", StringComparison.Ordinal))
            {
                continue;
            }

            if (int.TryParse(value.Substring("--soak-ticks=".Length), out int parsed) && parsed > 0)
            {
                ticks = parsed;
            }
        }

        return ticks;
    }

    /// <summary>逐 tick 固定步：模拟推进 + 真实世界/HUD 帧回调（1 tick = 1 帧 20Hz）。</summary>
    private double RunSoakTicks(
        ISimulation sim,
        int ticks,
        double stepDelta)
    {
        var stopwatch = Stopwatch.StartNew();
        for (int i = 0; i < ticks; i++)
        {
            _simHost.StepTicks(1);
            _world._Process(stepDelta);
            _hud._Process(stepDelta);
        }

        stopwatch.Stop();
        return stopwatch.Elapsed.TotalMilliseconds;
    }

    private void RunSoakCommandCycleWithProbe(
        ISimulation sim,
        int cycle,
        SoakWork work,
        double stepDelta)
    {
        int connectionsBefore = CountSignalConnections(_simHost);
        int probeHits = 0;
        Callable probe = Callable.From<long>(tick => probeHits++);
        Error connected = _simHost.Connect(SimHost.SignalName.Ticked, probe);
        int connectionsDuring = CountSignalConnections(_simHost);
        try
        {
            RunSoakCommandCycle(sim, cycle, work);
        }
        finally
        {
            _simHost.Disconnect(SimHost.SignalName.Ticked, probe);
        }

        int connectionsAfter = CountSignalConnections(_simHost);
        int hitsAtDisconnect = probeHits;
        // 断开后再推一次 0 tick：仅发 Ticked，已断开的探针不得再收到回调。
        _simHost.StepTicks(0);
        bool silentAfterDisconnect = probeHits == hitsAtDisconnect;
        work.ProbeCycles++;
        work.ProbeHits += probeHits;
        if (connected != Error.Ok
            || connectionsDuring != connectionsBefore + 1
            || connectionsAfter != connectionsBefore
            || !silentAfterDisconnect)
        {
            work.ProbeLeaks++;
            GD.PushError("soak 动态信号探针异常：cycle=" + cycle
                + " connect=" + connected
                + " conns=" + connectionsBefore + "/" + connectionsDuring + "/" + connectionsAfter
                + " hits=" + hitsAtDisconnect + "/" + probeHits);
        }
    }

    /// <summary>长跑命令 churn：全走 SimHost 命令与 Validate，不直接改世界。</summary>
    private void RunSoakCommandCycle(ISimulation sim, int cycle, SoakWork work)
    {
        // 成熟收获 → 立即补种，触发 CropHarvested/CropPlanted 与作物精灵池取还。
        List<int> mature = _world.MaturePlotIds();
        int harvestBudget = Math.Min(4, mature.Count);
        for (int i = 0; i < harvestBudget; i++)
        {
            int plot = mature[i];
            if (!_simHost.TryHarvest(plot))
            {
                continue;
            }

            work.Harvest++;
            if (TryPlantAnyCrop(sim, plot))
            {
                work.Plant++;
            }
        }

        // 缺水地块浇水，触发 CropWatered 与徽标刷新。
        List<int> thirsty = _world.WaterNeededPlotIds();
        int waterBudget = Math.Min(4, thirsty.Count);
        for (int i = 0; i < waterBudget; i++)
        {
            if (_simHost.TryWater(thirsty[i]))
            {
                work.Water++;
            }
        }

        // 卖货保持仓库库存有界，并触发 GoldChanged / 金币刷新。
        SellExcessStock(sim, work);

        for (int handle = 0; handle < sim.Content.Animals.Count; handle++)
        {
            string id = sim.Content.Animals[handle].Id;
            if (_simHost.ValidateFeedAnimals(id).IsSuccess && _simHost.TryFeedAnimals(id))
            {
                work.Feed++;
            }
        }

        for (int handle = 0; handle < sim.Content.GatheringNodes.Count; handle++)
        {
            string id = sim.Content.GatheringNodes[handle].Id;
            if (_simHost.ValidateGather(id).IsSuccess && _simHost.TryGather(id))
            {
                work.Gather++;
            }
        }

        int factoryStarted = 0;
        for (int handle = 0; handle < sim.Content.FactoryRecipes.Count && factoryStarted < 2; handle++)
        {
            string id = sim.Content.FactoryRecipes[handle].Id;
            if (_simHost.ValidateStartFactoryJob(id).IsSuccess && _simHost.TryStartFactoryJob(id))
            {
                work.Factory++;
                factoryStarted++;
            }
        }

        // 对象池回池 churn：工人解雇/再雇、建筑放置/拆除。
        if (cycle % 4 == 3)
        {
            ChurnWorker(sim, work);
        }

        if (cycle % 5 == 4)
        {
            ChurnBuilding(sim, work);
        }
    }

    private bool TryPlantAnyCrop(ISimulation sim, int plot)
    {
        var entity = new EntityId(plot);
        // 偶数地块优先补种玉米（动物饲料），其余按内容顺序轮转，保证库存与事件种类覆盖。
        if (plot % 2 == 0
            && sim.Content.Crops.TryGet("corn", out CropDef? corn, out _)
            && corn is not null
            && sim.Validate(new PlantCrop(entity, corn.Id)).IsSuccess
            && _simHost.TryPlant(plot, corn.Id))
        {
            return true;
        }

        for (int handle = 0; handle < sim.Content.Crops.Count; handle++)
        {
            CropDef definition = sim.Content.Crops[handle];
            if (!definition.Plantable)
            {
                continue;
            }

            if (sim.Validate(new PlantCrop(entity, definition.Id)).IsSuccess
                && _simHost.TryPlant(plot, definition.Id))
            {
                return true;
            }
        }

        return false;
    }

    private void SellExcessStock(ISimulation sim, SoakWork work)
    {
        for (int handle = 0; handle < sim.Content.Crops.Count; handle++)
        {
            string id = sim.Content.Crops[handle].Id;
            int stock = sim.Rules.Inventory.CountUnits(handle);
            bool feedCrop = IsAnimalFeedCrop(sim, id);
            int threshold = feedCrop ? 120 : 16;
            int kept = feedCrop ? 60 : 8;
            if (stock < threshold)
            {
                continue;
            }

            int units = Math.Min(stock - kept, 20);
            if (sim.Validate(new SellCrop(id, units)).IsSuccess && _simHost.TrySell(id, units))
            {
                work.Sell++;
            }
        }
    }

    private static bool IsAnimalFeedCrop(ISimulation sim, string cropId)
    {
        for (int handle = 0; handle < sim.Content.Animals.Count; handle++)
        {
            if (string.Equals(sim.Content.Animals[handle].FeedCrop, cropId, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private void ChurnWorker(ISimulation sim, SoakWork work)
    {
        int victim = 0;
        foreach (EntityId entity in sim.World.EntitiesWith<Worker>())
        {
            victim = entity.Value;
            break;
        }

        if (victim == 0 || !_simHost.TryFireWorker(victim))
        {
            return;
        }

        work.Fire++;
        for (int handle = 0; handle < sim.Content.Workers.Count; handle++)
        {
            string id = sim.Content.Workers[handle].Id;
            if (!_simHost.CanHireWorker(id))
            {
                continue;
            }

            if (_simHost.TryHireWorker(id))
            {
                work.Hire++;
            }

            break;
        }
    }

    private void ChurnBuilding(ISimulation sim, SoakWork work)
    {
        var before = new HashSet<int>();
        foreach (EntityId entity in sim.World.EntitiesWith<Building>())
        {
            before.Add(entity.Value);
        }

        bool placed = false;
        for (int handle = 0; handle < sim.Content.Buildings.Count && !placed; handle++)
        {
            string id = sim.Content.Buildings[handle].Id;
            if (!_simHost.CanPlaceBuildingAtNextFree(id))
            {
                continue;
            }

            if (_simHost.TryPlaceBuildingAtNextFree(id))
            {
                work.Build++;
                placed = true;
            }
        }

        if (!placed)
        {
            return;
        }

        int newEntity = 0;
        foreach (EntityId entity in sim.World.EntitiesWith<Building>())
        {
            if (!before.Contains(entity.Value))
            {
                newEntity = entity.Value;
                break;
            }
        }

        if (newEntity != 0
            && sim.World.TryGet(new EntityId(newEntity), out GridPosition at)
            && _simHost.TryDemolishBuilding(at.X, at.Y))
        {
            work.Demolish++;
        }
    }

    private void SubscribeSoakEventProbes(SoakEvents events)
    {
        events.OnTicked = tick => events.Ticked++;
        events.OnCropPlanted = (plotId, cropHandle) => events.CropPlanted++;
        events.OnCropHarvested = (plotId, cropHandle, units, quality) => events.CropHarvested++;
        events.OnCropWatered = (plotId, cropHandle) => events.CropWatered++;
        events.OnAnimalsFed = (animalHandle, animals, feedUnits) => events.AnimalsFed++;
        events.OnGathered = (nodeHandle, cropHandle, units, gold) => events.Gathered++;
        events.OnFactoryJobStarted = (jobId, recipeHandle) => events.FactoryJobStarted++;
        events.OnFactoryJobCompleted = (cropHandle, units) => events.FactoryJobCompleted++;
        events.OnAnimalProduced = (animalHandle, cropHandle, units, quality) => events.AnimalProduced++;
        events.OnVisitorArrived = (visitorId, visitorIndex, satisfaction) => events.VisitorArrived++;
        events.OnVisitorDeparted = visitorId => events.VisitorDeparted++;
        events.OnWorkerHired = (workerId, workerHandle) => events.WorkerHired++;
        events.OnWorkerFired = (workerId, workerHandle) => events.WorkerFired++;
        events.OnBuildingPlaced = (entityId, buildingHandle, x, y, finishTick) => events.BuildingPlaced++;
        events.OnBuildingDemolished = (buildingHandle, x, y, goldDelta) => events.BuildingDemolished++;
        events.OnNotice = text => events.Notice++;
        events.OnGoldChanged = gold => events.GoldChanged++;

        _simHost.Ticked += events.OnTicked;
        _simHost.CropPlanted += events.OnCropPlanted;
        _simHost.CropHarvested += events.OnCropHarvested;
        _simHost.CropWatered += events.OnCropWatered;
        _simHost.AnimalsFed += events.OnAnimalsFed;
        _simHost.Gathered += events.OnGathered;
        _simHost.FactoryJobStarted += events.OnFactoryJobStarted;
        _simHost.FactoryJobCompleted += events.OnFactoryJobCompleted;
        _simHost.AnimalProduced += events.OnAnimalProduced;
        _simHost.VisitorArrived += events.OnVisitorArrived;
        _simHost.VisitorDeparted += events.OnVisitorDeparted;
        _simHost.WorkerHired += events.OnWorkerHired;
        _simHost.WorkerFired += events.OnWorkerFired;
        _simHost.BuildingPlaced += events.OnBuildingPlaced;
        _simHost.BuildingDemolished += events.OnBuildingDemolished;
        _simHost.Notice += events.OnNotice;
        _simHost.GoldChanged += events.OnGoldChanged;
    }

    private void UnsubscribeSoakEventProbes(SoakEvents events)
    {
        _simHost.Ticked -= events.OnTicked;
        _simHost.CropPlanted -= events.OnCropPlanted;
        _simHost.CropHarvested -= events.OnCropHarvested;
        _simHost.CropWatered -= events.OnCropWatered;
        _simHost.AnimalsFed -= events.OnAnimalsFed;
        _simHost.Gathered -= events.OnGathered;
        _simHost.FactoryJobStarted -= events.OnFactoryJobStarted;
        _simHost.FactoryJobCompleted -= events.OnFactoryJobCompleted;
        _simHost.AnimalProduced -= events.OnAnimalProduced;
        _simHost.VisitorArrived -= events.OnVisitorArrived;
        _simHost.VisitorDeparted -= events.OnVisitorDeparted;
        _simHost.WorkerHired -= events.OnWorkerHired;
        _simHost.WorkerFired -= events.OnWorkerFired;
        _simHost.BuildingPlaced -= events.OnBuildingPlaced;
        _simHost.BuildingDemolished -= events.OnBuildingDemolished;
        _simHost.Notice -= events.OnNotice;
        _simHost.GoldChanged -= events.OnGoldChanged;
    }

    private SoakNodeSample CaptureSoakNodes()
    {
        return new SoakNodeSample(
            GetTree().GetNodeCount(),
            _world.ViewNodeCount,
            _world.TerrainNodeCount,
            _world.PlotNodeCount,
            _world.CropSpriteNodeCount,
            _world.PlanMarkNodeCount,
            _world.ActorNodeCount,
            _world.DecorNodeCount,
            CountSubtreeNodes(_hud),
            CountTimerNodes(GetTree().Root),
            GetTree().GetProcessedTweens().Count);
    }

    private static int CountSubtreeNodes(Node node)
    {
        int count = 1;
        int children = node.GetChildCount();
        for (int i = 0; i < children; i++)
        {
            count += CountSubtreeNodes(node.GetChild(i));
        }

        return count;
    }

    private static int CountTimerNodes(Node node)
    {
        int count = node is Godot.Timer ? 1 : 0;
        int children = node.GetChildCount();
        for (int i = 0; i < children; i++)
        {
            count += CountTimerNodes(node.GetChild(i));
        }

        return count;
    }

    private int CountAllSignalConnections()
    {
        Node[] targets = { _simHost, _world, _hud, _audioService, _tint, _cameraRig, _picker, _atmosphere };
        int total = 0;
        for (int i = 0; i < targets.Length; i++)
        {
            total += CountSignalConnections(targets[i]);
        }

        return total;
    }

    private static int CountSignalConnections(GodotObject target)
    {
        int total = 0;
        foreach (Godot.Collections.Dictionary signal in target.GetSignalList())
        {
            StringName name = signal["name"].AsStringName();
            total += target.GetSignalConnectionList(name).Count;
        }

        return total;
    }

    private static long SampleManagedHeap()
    {
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: false);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: false);
        return GC.GetTotalMemory(true);
    }

    private static List<PoolSnapshot> CopyPoolSnapshots(IReadOnlyList<PoolSnapshot> source)
    {
        var copy = new List<PoolSnapshot>(source.Count);
        for (int i = 0; i < source.Count; i++)
        {
            copy.Add(source[i]);
        }

        return copy;
    }

    private static bool PoolsStable(List<PoolSnapshot> baseline, IReadOnlyList<PoolSnapshot> current)
    {
        if (baseline.Count != current.Count)
        {
            return false;
        }

        for (int i = 0; i < baseline.Count; i++)
        {
            PoolSnapshot start = baseline[i];
            PoolSnapshot now = current[i];
            if (start.Name != now.Name
                || start.Cap != now.Cap
                || !now.WithinCap
                || now.Total != start.Total)
            {
                return false;
            }
        }

        return true;
    }

    private static bool PoolCountsMatchNodes(IReadOnlyList<PoolSnapshot> pools, SoakNodeSample nodes)
    {
        return PoolTotal(pools, "plots") == nodes.PlotNodes
            && PoolTotal(pools, "crops") == nodes.CropNodes
            && ActorPoolTotal(pools) == nodes.ActorNodes;
    }

    private static int PoolTotal(IReadOnlyList<PoolSnapshot> pools, string name)
    {
        for (int i = 0; i < pools.Count; i++)
        {
            if (pools[i].Name == name)
            {
                return pools[i].Total;
            }
        }

        return -1;
    }

    private static int ActorPoolTotal(IReadOnlyList<PoolSnapshot> pools)
    {
        int total = 0;
        for (int i = 0; i < pools.Count; i++)
        {
            string name = pools[i].Name;
            if (name == "plots" || name == "crops")
            {
                continue;
            }

            total += pools[i].Total;
        }

        return total;
    }

    private static string FormatPools(IReadOnlyList<PoolSnapshot> pools)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < pools.Count; i++)
        {
            if (i > 0)
            {
                builder.Append(' ');
            }

            PoolSnapshot pool = pools[i];
            builder.Append(pool.Name).Append('=').Append(pool.Active)
                .Append('/').Append(pool.Idle)
                .Append("/cap").Append(pool.Cap);
        }

        return builder.ToString();
    }

    private bool EvaluateHeapTrend(
        List<SoakSampler> samples,
        long baselineHeap,
        out string summary)
    {
        long min = baselineHeap;
        long max = baselineHeap;
        long first = 0;
        long last = 0;
        for (int i = 0; i < samples.Count; i++)
        {
            long value = samples[i].HeapBytes;
            min = Math.Min(min, value);
            max = Math.Max(max, value);
            if (i == 0)
            {
                first = value;
            }

            last = value;
        }

        double slope = 0;
        if (samples.Count >= 2)
        {
            double meanX = (samples.Count - 1) * 0.5;
            double meanY = 0;
            for (int i = 0; i < samples.Count; i++)
            {
                meanY += samples[i].HeapBytes;
            }

            meanY /= samples.Count;
            double numerator = 0;
            double denominator = 0;
            for (int i = 0; i < samples.Count; i++)
            {
                double dx = i - meanX;
                numerator += dx * (samples[i].HeapBytes - meanY);
                denominator += dx * dx;
            }

            slope = denominator > 0 ? numerator / denominator : 0;
        }

        long growth = last - baselineHeap;
        long range = max - min;
        long slopeLimit = SoakHeapGrowthLimitBytes / Math.Max(1, samples.Count - 1);
        bool ok = range <= SoakHeapRangeLimitBytes
            && growth <= SoakHeapGrowthLimitBytes
            && slope <= slopeLimit;

        summary = "min=" + min
            + " max=" + max
            + " first=" + first
            + " last=" + last
            + " range=" + range
            + " growth=" + growth
            + " slopePerSample=" + slope.ToString("0")
            + " slopeLimit=" + slopeLimit;
        return ok;
    }

    private static void WriteSoakReport(string report)
    {
        try
        {
            string gameRoot = ProjectSettings.GlobalizePath("res://");
            string path = Path.GetFullPath(Path.Combine(gameRoot, "..", "tools", "soak-output.txt"));
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
            File.WriteAllText(path, report);
        }
        catch (Exception exception)
        {
            GD.PushError("写长跑报告失败：" + exception.Message);
        }
    }
}
