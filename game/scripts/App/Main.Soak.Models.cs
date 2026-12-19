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
}
