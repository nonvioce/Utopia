using System;
using System.Collections.Generic;
using System.IO;
using Funfun.Sim;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Camera;
using Funfun.Game.Input;
using Funfun.Game.Sim;
using Funfun.Game.UI;
using Funfun.Game.World;
using Godot;

namespace Funfun.Game.App;

/// <summary>唯一装配点：创建模拟、绑定各层、连接信号、处理 headless 自测。</summary>
public partial class Main : Node
{
    private SimHost _simHost = null!;
    private WorldRoot _world = null!;
    private CameraRig _cameraRig = null!;
    private WorldPicker _picker = null!;
    private Hud _hud = null!;
    private Camera2D _camera = null!;

    public override void _Ready()
    {
        _simHost = GetNode<SimHost>("SimHost");
        _world = GetNode<WorldRoot>("World");
        _cameraRig = GetNode<CameraRig>("CameraRig");
        _camera = GetNode<Camera2D>("CameraRig/Camera2D");
        _picker = GetNode<WorldPicker>("Picker");
        _hud = GetNode<Hud>("UI/Hud");

        if (!SimulationBootstrap.TryCreate(out _, out ISimulation? sim, out string error))
        {
            GD.PushError(error);
            GetTree().Quit(2);
            return;
        }

        _simHost.Bind(sim);
        _world.Bind(sim, _simHost);
        _hud.Bind(_simHost, _world);
        _cameraRig.Bind(_world.WorldRect);
        _picker.Bind(_camera, WorldRoot.CellSize);

        ConnectSignals();
        RefreshInitialHud(sim);

        if (HasUserArg("--smoke"))
        {
            RunSmoke(sim);
            return;
        }

        _simHost.Realtime = true;
    }

    private void ConnectSignals()
    {
        _simHost.Ticked += _world.OnTicked;
        _simHost.Ticked += _hud.OnTicked;
        _simHost.GoldChanged += _hud.SetGold;
        _simHost.DateChanged += _hud.SetDate;
        _simHost.SpeedChanged += _hud.SetSpeed;
        _simHost.PausedChanged += _hud.SetPaused;
        _simHost.WeatherChanged += _hud.SetWeather;
        _simHost.Notice += _hud.ShowNotice;
        _simHost.CommandRejected += _hud.ShowNotice;

        _simHost.CropPlanted += (plotId, cropHandle) => _world.RefreshPlot(plotId);
        _simHost.CropStageAdvanced += (plotId, cropHandle, stage) => _world.RefreshPlot(plotId);
        _simHost.CropMatured += (plotId, cropHandle) => _world.RefreshPlot(plotId);
        _simHost.CropWatered += (plotId, cropHandle) => _world.RefreshPlot(plotId);
        _simHost.CropHarvested += (plotId, cropHandle, units, quality) => _world.RefreshPlot(plotId);
        _simHost.CropDied += (plotId, cropHandle, cause) => _world.RefreshPlot(plotId);

        _picker.CellPicked += (x, y) => _world.SelectCell(x, y);
        _picker.DragDelta += delta => _cameraRig.Pan(delta);
        _picker.ZoomAt += (position, factor) => _cameraRig.ZoomAt(position, factor);

        _world.PlotSelected += OnPlotSelected;
        _hud.ActionRequested += OnActionRequested;
        _hud.SpeedRequested += _simHost.RequestSpeed;
        _hud.PauseRequested += _simHost.SetPaused;
    }

    private void RefreshInitialHud(ISimulation sim)
    {
        if (sim.World.TryFirst<Wallet>(out EntityId wallet))
        {
            _hud.SetGold(sim.World.Get<Wallet>(wallet).Gold);
        }

        if (sim.World.TryFirst<WeatherState>(out EntityId weather))
        {
            _hud.SetWeather(sim.World.Get<WeatherState>(weather).WeatherHandle);
        }

        _hud.SetSpeed(sim.Speed);
        _hud.SetPaused(sim.IsPaused);
    }

    private void OnPlotSelected(int plotId)
    {
        if (plotId == 0)
        {
            _hud.ClearSelection();
        }
        else
        {
            _hud.ShowPlot(_world.GetPlotInfo(plotId));
        }
    }

    private void OnActionRequested(string action)
    {
        int plot = _world.SelectedPlot;
        switch (action)
        {
            case "plant":
                if (plot != 0 && _simHost.TryPlant(plot, _hud.CurrentCropId))
                {
                    _hud.ShowPlot(_world.GetPlotInfo(plot));
                }

                break;

            case "water":
                if (plot != 0 && _simHost.TryWater(plot))
                {
                    _hud.ShowPlot(_world.GetPlotInfo(plot));
                }

                break;

            case "harvest":
                if (plot != 0 && _simHost.TryHarvest(plot))
                {
                    _hud.ShowPlot(_world.GetPlotInfo(plot));
                }

                break;

            case "sell":
                _simHost.TrySell(_hud.CurrentCropId, 1);
                break;

            case "deselect":
                _world.ClearSelection();
                break;
        }
    }

    private void RunSmoke(ISimulation sim)
    {
        _simHost.Realtime = false;
        _simHost.StepTicks(600);

        int plots = sim.World.Count<Soil>();
        int plotNodes = _world.PlotCount;
        int cropSprites = _world.ActiveCropCount;
        int workers = _world.WorkerCount;
        int mature = _world.MaturePlotCount();
        bool ok = plots == 64 && plotNodes == 64 && cropSprites >= 8 && workers == 1 && mature >= 1;

        string report =
            "== smoke test ==\n"
            + "tick=" + sim.Tick + "\n"
            + "plots=" + plots + "\n"
            + "plotNodes=" + plotNodes + "\n"
            + "cropSprites=" + cropSprites + "\n"
            + "workers=" + workers + "\n"
            + "maturePlots=" + mature + "\n"
            + "result=" + (ok ? "PASS" : "FAIL") + "\n";

        GD.Print(report);
        WriteSmokeReport(report);
        GetTree().Quit(ok ? 0 : 1);
    }

    private static void WriteSmokeReport(string report)
    {
        try
        {
            string gameRoot = ProjectSettings.GlobalizePath("res://");
            string path = Path.GetFullPath(Path.Combine(gameRoot, "..", "tools", "test-output.txt"));
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
            File.WriteAllText(path, report);
        }
        catch (Exception exception)
        {
            GD.PushError("写 smoke 报告失败：" + exception.Message);
        }
    }

    private static bool HasUserArg(string arg)
    {
        foreach (string value in OS.GetCmdlineUserArgs())
        {
            if (value == arg)
            {
                return true;
            }
        }

        return false;
    }
}
