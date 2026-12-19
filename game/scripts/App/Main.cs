using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Assets;
using Funfun.Game.Audio;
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
    private const string ViewArgumentPrefix = "--view=";
    private const string FontCheckArgument = "--fontcheck";
    private const string UiAuditArgument = "--uiaudit";
    private const string EmptyCheckArgument = "--emptycheck";

    private SimHost _simHost = null!;
    private SaveService _saveService = null!;
    private AudioService _audioService = null!;
    private WorldRoot _world = null!;
    private CameraRig _cameraRig = null!;
    private WorldPicker _picker = null!;
    private WorldAtmosphere _atmosphere = null!;
    private WorldTint _tint = null!;
    private SeasonParticles _particles = null!;
    private RainSplashFx _rainSplash = null!;
    private Hud _hud = null!;
    private Camera2D _camera = null!;
    private ISimulationFactory? _factory;
    private IContent? _content;
    private string _shotPath = string.Empty;
    private int _shotFramesLeft = -1;
    private string _demoMode = string.Empty;
    private Vector2I _viewSize = Vector2I.Zero;
    private bool _fontCheckRequested;
    private bool _uiAuditRequested;
    private bool _emptyCheckRequested;
    private bool _soakMode;
    private bool _stressMode;
    private DebugHud _debugHud = null!;
    private long _lastAudioGold = long.MinValue;

    public override void _Ready()
    {
        SetProcessUnhandledInput(true);
        _simHost = GetNode<SimHost>("SimHost");
        _saveService = GetNode<SaveService>("SaveService");
        _audioService = GetNode<AudioService>("Audio");
        _world = GetNode<WorldRoot>("World");
        _cameraRig = GetNode<CameraRig>("CameraRig");
        _camera = GetNode<Camera2D>("CameraRig/Camera2D");
        _picker = GetNode<WorldPicker>("Picker");
        _atmosphere = GetNode<WorldAtmosphere>("Atmosphere/Overlay");
        _tint = GetNode<WorldTint>("WorldTint");
        _particles = GetNode<SeasonParticles>("Atmosphere/SeasonFx");
        _rainSplash = GetNode<RainSplashFx>("Atmosphere/RainSplash");
        _hud = GetNode<Hud>("UI/Hud");
        _debugHud = GetNode<DebugHud>("UI/DebugHud");
        _mods = GetNode<ModFeatureHost>("Mods");
        UiMotion.ReducedMotion = _audioService.ReducedMotion;
        UiMotion.ScreenShakeEnabled = _audioService.ScreenShakeEnabled;

        // --soak 跑压测规模内容；--stress 必须在装配模拟器前解析，决定注入 30×30 压测内容。
        _soakMode = HasUserArg("--smoke") && HasUserArg("--soak");
        _stressMode = HasUserArg("--stress") || _soakMode;
        bool emptyListsMode = HasUserArg("--empty-content") || HasUserArg(EmptyCheckArgument);
        SetupModsRoot();
        if (!SimulationBootstrap.TryCreate(
                _stressMode,
                emptyListsMode,
                _modsRootFs.Length == 0 ? null : _modsRootFs,
                out IContent? content,
                out ISimulationFactory? factory,
                out ISimulation? sim,
                out _modLog,
                out string error))
        {
            GD.PushError(error);
            GetTree().Quit(2);
            return;
        }

        _content = content;
        _factory = factory;
        _saveService.Bind(factory);
        _simHost.Bind(sim);
        _world.Bind(sim, _simHost, _stressMode);
        _debugHud.Bind(_simHost, _world);
        _debugHud.SetEnabled(_stressMode);
        _atmosphere.Bind(sim);
        _tint.Bind(sim);
        _particles.Bind(sim);
        _particles.SetAtmosphere(_tint.IsNightNow, _tint.IsRainNow);
        _rainSplash.Reset();
        _rainSplash.SetAtmosphere(_tint.IsRainNow);
        _hud.Bind(_simHost, _world);
        _hud.BindMotion(_audioService.ReducedMotion);
        _hud.BindScreenShake(_audioService.ScreenShakeEnabled);
        BindModFeatures();
        _hud.BindAudio(
            _audioService.MasterVolume,
            _audioService.SfxVolume,
            _audioService.MusicVolume);
        _hud.BindMuted(_audioService.Muted);
        _audioService.AttachUi(_hud);
        _cameraRig.Bind(_world.WorldRect, WorldRoot.CellSize);
        _picker.Bind(_camera, WorldRoot.CellSize);

        ConnectSignals();
        _audioService.SetAtmosphere(_tint.IsNightNow, _tint.IsRainNow);
        _hud.SetBgmName(_audioService.CurrentBgmName);
        RefreshInitialHud(sim);
        _world.SetShadowStrength(_tint.ShadowStrength);
        ReadLaunchArguments();

        if (HasUserArg("--smoke"))
        {
            if (_soakMode)
            {
                RunSoakSmoke(sim);
            }
            else if (_stressMode)
            {
                RunStressSmoke(sim);
            }
            else
            {
                RunSmoke(sim);
            }

            return;
        }

        // 只有正常启动才自动存档/弹续档；截图、字体自检、像素审计与压测必须保持固定画面。
        _autoSaveEnabled = _shotPath.Length == 0
            && !_fontCheckRequested && !_uiAuditRequested && !_emptyCheckRequested && !_stressMode;

        // 截图 / 字体自检 / 像素审计/空态检查都必须喂固定画面，关掉真实时钟。
        _simHost.Realtime = _shotPath.Length == 0
            && !_fontCheckRequested && !_uiAuditRequested && !_emptyCheckRequested;

        // 等一帧让 Container 算完布局，再按 HUD 真实高度适配相机。
        RunAfterLayout(sim);
    }

    /// <summary>布局完成后的收尾：相机适配、截图演示状态、字体自检。</summary>
    private async void RunAfterLayout(ISimulation sim)
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        FitCamera();
        if (_shotPath.Length == 0 && !_fontCheckRequested && !_emptyCheckRequested)
        {
            _cameraRig.BeginIntro();
        }

        if (_shotPath.Length > 0)
        {
            // 截图统一把粒子/水花时间定格到同一状态，避免 30 帧等待窗口内漂移。
            _particles.FreezeForShot();
            _rainSplash.FreezeForShot();
            ApplyDemoMode(sim);
        }

        if (_emptyCheckRequested)
        {
            RunEmptyCheckAndQuit(sim);
            return;
        }

        if (_fontCheckRequested)
        {
            RunFontCheckAndQuit(sim);
            return;
        }

        if (_uiAuditRequested)
        {
            RunUiAuditAndQuit(sim);
            return;
        }

        // 正常启动：自动档存在时先停时钟并弹续档提示；截图/自检/压测不弹。
        if (!_stressMode)
        {
            MaybeShowResumePrompt();
            MaybeShowOnboarding();
        }
    }

    private void FitCamera()
    {
        (float top, float bottom) = _hud.GetSafeBand();
        // 上下各留 8px 呼吸空间，地图边缘不贴面板。
        _cameraRig.Fit(
            _world.WorldRect,
            GetViewport().GetVisibleRect().Size,
            top + 8f,
            bottom + 8f,
            WorldRoot.CellSize);
    }

    public override void _Process(double delta)
    {
        UpdateAutoSaveClock(delta);
        UpdateKeyboardPan(delta);
        UpdatePlotActionContinuation(delta);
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

    /// <summary>
    /// 右键未拖拽时退出建造放置模式；右键拖拽由 WorldPicker 转成相机平移，
    /// 拖动过程中不会误退出。手机端仍用面板里的「退出」按钮。
    /// </summary>
    private void OnWorldRightClicked()
    {
        if (_world.PlacementActive)
        {
            _hud.CancelBuildMode();
        }
    }

    /// <summary>
    /// 桌面方向键平移：只移动相机，按当前缩放换算成世界位移，不带惯性。
    /// 第 61 批起 W 让位给「浇水」快捷键，相机平移改用方向键。
    /// 不读取/修改任何模拟状态，也不影响点击拾取。
    /// </summary>
    private void UpdateKeyboardPan(double delta)
    {
        Vector2 direction = Vector2.Zero;
        if (Godot.Input.IsPhysicalKeyPressed(Key.Up))
        {
            direction.Y -= 1f;
        }

        if (Godot.Input.IsPhysicalKeyPressed(Key.Down))
        {
            direction.Y += 1f;
        }

        if (Godot.Input.IsPhysicalKeyPressed(Key.Left))
        {
            direction.X -= 1f;
        }

        if (Godot.Input.IsPhysicalKeyPressed(Key.Right))
        {
            direction.X += 1f;
        }

        if (direction.LengthSquared() <= 0f)
        {
            return;
        }

        float zoom = Mathf.Max(0.01f, _cameraRig.CurrentZoom);
        _cameraRig.PanWorld(
            direction.Normalized() * CameraRig.KeyboardPanSpeed * (float)delta / zoom);
    }


    /// <summary>
    /// 读档后替换唯一模拟实例：SimHost 重新 Bind、世界按新实例重建、HUD/氛围/相机刷新。
    /// 调用链固定在 Main，不经过全局单例或事件总线。
    /// </summary>
    private void ApplyLoadedSimulation(ISimulation simulation)
    {
        _lastAudioGold = long.MinValue;
        ClearPlotActionContinuation();
        _hud.PrepareRebind();
        _simHost.Bind(simulation);
        _world.Rebind(simulation, _simHost);
        _atmosphere.Bind(simulation);
        _tint.Bind(simulation);
        _particles.Bind(simulation);
        _particles.SetAtmosphere(_tint.IsNightNow, _tint.IsRainNow);
        _rainSplash.Reset();
        _rainSplash.SetAtmosphere(_tint.IsRainNow);
        _audioService.SetAtmosphere(_tint.IsNightNow, _tint.IsRainNow);
        _world.SetShadowStrength(_tint.ShadowStrength);
        _hud.Bind(_simHost, _world);
        _hud.BindMotion(_audioService.ReducedMotion);
        _hud.BindScreenShake(_audioService.ScreenShakeEnabled);
        _hud.BindMuted(_audioService.Muted);
        _hud.SetBgmName(_audioService.CurrentBgmName);
        _cameraRig.Bind(_world.WorldRect, WorldRoot.CellSize);
        RefreshInitialHud(simulation);
        FitCamera();
        _world.ClearSelection();
        _hud.ClearSelection();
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



}
