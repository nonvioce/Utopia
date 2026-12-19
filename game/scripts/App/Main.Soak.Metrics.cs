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
