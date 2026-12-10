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
    private const string ShotArgumentPrefix = "--shot=";
    private const string DemoArgumentPrefix = "--demo=";

    private SimHost _simHost = null!;
    private WorldRoot _world = null!;
    private CameraRig _cameraRig = null!;
    private WorldPicker _picker = null!;
    private Hud _hud = null!;
    private Camera2D _camera = null!;
    private string _shotPath = string.Empty;
    private int _shotFramesLeft = -1;
    private string _demoMode = string.Empty;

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
        ReadLaunchArguments();

        if (HasUserArg("--smoke"))
        {
            RunSmoke(sim);
            return;
        }

        if (_shotPath.Length > 0)
        {
            // 截图必须喂固定画面：关掉真实时钟，应用演示状态后等 30 帧再存图。
            _simHost.Realtime = false;
            ApplyDemoMode(sim);
            return;
        }

        _simHost.Realtime = true;
    }

    public override void _Process(double delta)
    {
        if (_shotFramesLeft <= 0)
        {
            return;
        }

        _shotFramesLeft--;
        if (_shotFramesLeft == 0)
        {
            CaptureScreenshotAndQuit();
        }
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

    /// <summary>
    /// 读取用户参数：
    /// <list type="bullet">
    /// <item><c>--shot=&lt;绝对路径&gt;</c>：等 30 帧后保存 viewport 并退出。</item>
    /// <item><c>--demo=select|mature</c>：截图前选中一块地 / 快进到成熟并相机聚焦。</item>
    /// </list>
    /// 参数顺序无关；截图模式只在 Debug 构建下可用（依赖 dev 假模拟器）。
    /// </summary>
    private void ReadLaunchArguments()
    {
        foreach (string value in OS.GetCmdlineUserArgs())
        {
            if (value.StartsWith(ShotArgumentPrefix, StringComparison.Ordinal))
            {
                string path = value.Substring(ShotArgumentPrefix.Length);
                if (path.Length == 0)
                {
                    GD.PushWarning("[Funfun] --shot= 后没有路径，忽略截图参数");
                    continue;
                }

                _shotPath = path;
                _shotFramesLeft = 30;
            }
            else if (value.StartsWith(DemoArgumentPrefix, StringComparison.Ordinal))
            {
                _demoMode = value.Substring(DemoArgumentPrefix.Length);
            }
        }
    }

    /// <summary>截图专用演示状态：只做选中/快进/相机聚焦，不重算任何规则数值。</summary>
    private void ApplyDemoMode(ISimulation sim)
    {
        switch (_demoMode)
        {
            case "":
                return;

            case "select":
                if (TryFindCropPlot(sim, matureOnly: false, out int cropPlot, out _))
                {
                    _world.SelectPlot(cropPlot);
                }

                return;

            case "mature":
                // dev 假模拟器每阶段 150 tick；600 tick 保证预种作物进入成熟态。
                _simHost.StepTicks(600);
                if (TryFindCropPlot(sim, matureOnly: true, out int maturePlot, out Vector2 maturePosition))
                {
                    _world.SelectPlot(maturePlot);
                    _cameraRig.FocusOn(maturePosition, 3.6f);
                }

                return;

            default:
                GD.PushWarning("[Funfun] 未知 --demo 模式：" + _demoMode + "（支持 select / mature）");
                return;
        }
    }

    private static bool TryFindCropPlot(
        ISimulation sim,
        bool matureOnly,
        out int plotId,
        out Vector2 worldPosition)
    {
        plotId = 0;
        worldPosition = Vector2.Zero;
        foreach (EntityId entity in sim.World.EntitiesWith<Soil, GridPosition>())
        {
            if (!sim.World.TryGet(entity, out Crop crop) || (matureOnly && !crop.Mature))
            {
                continue;
            }

            GridPosition grid = sim.World.Get<GridPosition>(entity);
            plotId = entity.Value;
            worldPosition = new Vector2(
                (grid.X + 0.5f) * WorldRoot.CellSize,
                (grid.Y + 0.5f) * WorldRoot.CellSize);
            return true;
        }

        return false;
    }

    private void CaptureScreenshotAndQuit()
    {
        string? directory = Path.GetDirectoryName(_shotPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        Image? image = GetViewport().GetTexture().GetImage();
        if (image is null || image.GetWidth() == 0 || image.GetHeight() == 0)
        {
            GD.PushError("[Funfun] 截图失败：viewport 没有可用图像");
            GetTree().Quit(1);
            return;
        }

        Error error = image.SavePng(_shotPath);
        if (error != Error.Ok)
        {
            GD.PushError("[Funfun] 截图保存失败 " + _shotPath + "：" + error);
            GetTree().Quit(1);
            return;
        }

        GD.Print("[Funfun] 截图已保存：" + _shotPath + "（"
            + image.GetWidth() + "×" + image.GetHeight() + "）");
        GetTree().Quit(0);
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
