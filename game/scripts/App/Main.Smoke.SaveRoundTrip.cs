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
    /// 存档往返 smoke：Save → 新实例 Load、坏文本拒绝、文件落盘与重绑。
    /// 由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs。
    /// </summary>
    private bool RunSaveRoundTripSmoke(ISimulation sim, out string report)
    {
        // 存档往返：同一实例 Save → 新建实例 Load，核心状态必须逐项一致；坏文本只返回错误，不抛异常。
        bool saveRoundTrip = false;
        bool fileRoundTrip = false;
        bool badSaveRejected = false;
        bool rebindOk = false;
        string roundTripDetail = "factory unavailable";
        if (_factory is not null && _content is not null)
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            string saved = sim.Save();
            SimulationLoadResult loaded = _factory.Load(_content, saved, now);
            if (loaded.IsSuccess && loaded.Simulation is not null)
            {
                ISimulation copy = loaded.Simulation;
                int stockBefore = TotalStock(sim);
                int stockAfter = TotalStock(copy);
                int cropsBefore = sim.World.Count<Crop>();
                int cropsAfter = copy.World.Count<Crop>();
                int animalsBefore = sim.World.Count<Animal>();
                int animalsAfter = copy.World.Count<Animal>();
                int workersBefore = sim.World.Count<Worker>();
                int workersAfter = copy.World.Count<Worker>();
                int visitorsBefore = sim.World.Count<Visitor>();
                int visitorsAfter = copy.World.Count<Visitor>();
                int jobsBefore = sim.World.Count<FactoryJob>();
                int jobsAfter = copy.World.Count<FactoryJob>();
                long goldBefore = GoldOf(sim);
                long goldAfter = GoldOf(copy);
                saveRoundTrip = copy.Tick == sim.Tick
                    && goldAfter == goldBefore
                    && stockAfter == stockBefore
                    && cropsAfter == cropsBefore
                    && animalsAfter == animalsBefore
                    && workersAfter == workersBefore
                    && visitorsAfter == visitorsBefore
                    && jobsAfter == jobsBefore
                    && loaded.CatchUp.TicksRun == 0;
                roundTripDetail = "tick=" + copy.Tick + "/" + sim.Tick
                    + " gold=" + goldAfter + "/" + goldBefore
                    + " stock=" + stockAfter + "/" + stockBefore
                    + " crops=" + cropsAfter + "/" + cropsBefore
                    + " animals=" + animalsAfter + "/" + animalsBefore
                    + " workers=" + workersAfter + "/" + workersBefore
                    + " visitors=" + visitorsAfter + "/" + visitorsBefore
                    + " jobs=" + jobsAfter + "/" + jobsBefore
                    + " catchUp=" + loaded.CatchUp.TicksRun;
            }
            else
            {
                roundTripDetail = loaded.Error + " " + loaded.Message;
            }

            SimulationLoadResult broken = _factory.Load(_content, "这不是存档", now);
            badSaveRejected = !broken.IsSuccess && broken.Error != SaveError.None;

            if (_saveService.Save(sim, out _, out string fileError))
            {
                SimulationLoadResult fromFile = _saveService.Load(_content, now);
                fileRoundTrip = fromFile.IsSuccess
                    && fromFile.Simulation is not null
                    && fromFile.Simulation.Tick == sim.Tick
                    && GoldOf(fromFile.Simulation) == GoldOf(sim)
                    && TotalStock(fromFile.Simulation) == TotalStock(sim);
                if (!fileRoundTrip)
                {
                    roundTripDetail += " fileError=" + fromFile.Error;
                }
                else
                {
                    ISimulation fileSim = fromFile.Simulation!;
                    int actorNodesBefore = _world.ActorNodeCount;
                    int plotNodesBefore = _world.PlotNodeCount;
                    ApplyLoadedSimulation(fileSim);
                    rebindOk = _world.PlotCount == 64
                        && _world.PlotNodeCount == plotNodesBefore
                        && _world.ActorNodeCount == actorNodesBefore
                        && _world.WorkerCount == fileSim.World.Count<Worker>()
                        && _world.VisitorCount == fileSim.World.Count<Visitor>()
                        && _world.BuildingCount == fileSim.World.Count<Building>()
                        && _world.ActiveCropCount == fileSim.World.Count<Crop>();
                    roundTripDetail += " rebind=" + rebindOk
                        + " actors=" + _world.ActorNodeCount + "/" + actorNodesBefore
                        + " plots=" + _world.PlotNodeCount + "/" + plotNodesBefore;
                }
            }
            else
            {
                roundTripDetail += " fileWriteError=" + fileError;
            }
        }

        report = "saveRoundTrip=" + saveRoundTrip + " fileRoundTrip=" + fileRoundTrip
            + " badSaveRejected=" + badSaveRejected + " rebindOk=" + rebindOk + "\n"
            + "saveDetail: " + roundTripDetail + "\n";
        return saveRoundTrip && fileRoundTrip && badSaveRejected && rebindOk;
    }
}
