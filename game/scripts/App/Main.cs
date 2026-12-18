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

    /// <summary>金币增加时补一声金币音；减少（买地/买东西）保持安静。</summary>
    private void OnGoldChanged(long gold)
    {
        if (_lastAudioGold != long.MinValue && gold > _lastAudioGold)
        {
            _audioService.PlayCoin();
        }

        _lastAudioGold = gold;
        _hud.SetGold(gold);
    }

    private void OnCommandRejected(string text)
    {
        _hud.ShowNotice(text, ToastKind.Failure);
        _audioService.PlayFailure();
    }

    /// <summary>设置里的减少动效开关：立即作用到 UI 门控，并防抖落盘。</summary>
    private void OnMotionPreferenceChanged(bool reduced)
    {
        UiMotion.ReducedMotion = reduced;
        _audioService.SetReducedMotion(reduced);
    }

    /// <summary>屏幕震动开关：立即作用到 UiMotion 门控，并防抖落盘。</summary>
    private void OnScreenShakePreferenceChanged(bool enabled)
    {
        UiMotion.ScreenShakeEnabled = enabled;
        _audioService.SetScreenShake(enabled);
    }

    /// <summary>完成或跳过引导都记为已见，立即写 user://settings.json。</summary>
    private void OnOnboardingClosed(bool skipped)
    {
        _audioService.SetOnboardingDone(true);
        _audioService.FlushSave();
    }

    /// <summary>
    /// 仅新档首次进入弹引导：老档（任一存档存在）直接记完成不弹；
    /// 截图/自检/压测与续档提示期间不触发。只写 settings，不碰模拟状态。
    /// </summary>
    private void MaybeShowOnboarding()
    {
        if (!_autoSaveEnabled || _stressMode)
        {
            return;
        }

        bool hasAnySave = _saveService.HasAnySave();
        if (!_audioService.OnboardingDone && hasAnySave)
        {
            _audioService.SetOnboardingDone(true);
            _audioService.FlushSave();
            return;
        }

        if (_hud.ResumePromptOpen)
        {
            return;
        }

        if (!OnboardingText.ShouldShow(_audioService.OnboardingDone, hasAnySave))
        {
            return;
        }

        _hud.OpenOnboarding();
    }

    private void OnSystemMenuRequested()
    {
        _hud.OpenSystemPanel(_saveService.DescribeSlot(SaveService.AutoSlot));
        RefreshSlotPanel();
    }

    private void OnShopRequested() => _hud.OpenShop();

    private void OnRequestsRequested() => _hud.OpenRequests();

    private void OnSkillShopRequested() => _hud.OpenSkillShop();

    /// <summary>
    /// 图鉴发现：面板只读刷新；首次发现由 Main 入队一条飘字，名称按 handle 从内容表取。
    /// </summary>
    private void OnBibleDiscovered(int bibleHandle, bool firstTime, int count)
    {
        _hud.RefreshBible();
        if (!firstTime)
        {
            return;
        }

        IContentTable<BibleDef> bibles = _simHost.Simulation.Content.Bibles;
        string name = bibles.Contains(bibleHandle) ? bibles[bibleHandle].Name : "图鉴";
        _hud.ShowNotice("新图鉴：" + name, ToastKind.Success);
    }

    /// <summary>买道具成功：刷新面板与金币（GoldChanged），飘字文案由 Main 按内容名拼。</summary>
    /// <summary>剧情上架：打开弹窗并聚焦这一条；面板自己只发选择意图，不执行命令。</summary>
    private void OnStoryAvailable(int storyHandle)
    {
        if (_content is not null && _content.Stories.Contains(storyHandle))
        {
            // 截图/字体/像素审计/性能长跑只采集固定演示状态：不自动弹剧情盖住画面或污染长跑；
            // 正常启动、smoke 与 --demo=story 的显式入口保持原行为。
            bool suppressed = _shotPath.Length > 0 || _fontCheckRequested
                || _uiAuditRequested || _emptyCheckRequested || _soakMode;
            if (!suppressed)
            {
                _hud.OpenStory(_content.Stories[storyHandle].Id);
            }

            _hud.RefreshOpportunities();
        }
    }

    private void OnItemBought(int itemHandle, int units)
    {
        _hud.RefreshItems();
        _hud.ShowNotice("已买 " + ItemName(itemHandle) + " ×1", ToastKind.Success);
    }

    /// <summary>
    /// 单地块点击前的校验：失败按契约错误码给本批专用文案；成功后由 ItemUsed 事件出飘字，
    /// 避免走通用 CommandRejected 文案。
    /// </summary>
    private void OnItemUseAtRequested(string itemId, int plotValue)
    {
        CommandResult check = _simHost.ValidateUseItemAt(itemId, plotValue);
        if (!check.IsSuccess)
        {
            _hud.ShowNotice(ItemUseAtFailureText(check.Error), ToastKind.Failure);
            return;
        }

        _simHost.TryUseItemAt(itemId, plotValue);
    }

    private static string ItemUseAtFailureText(CommandError error)
    {
        return error switch
        {
            CommandError.NotAPlot => "目标不是地块",
            CommandError.NoCropInField => "这块地没有作物",
            CommandError.ItemOutOfStock => "道具用完了",
            CommandError.UnknownContent => "内容缺失",
            _ => CommandErrorText.Describe(CommandResult.Fail(error)),
        };
    }

    /// <summary>
    /// 用道具成功：Plot 为 None 时沿用全田文案；否则按目标地块报告单地块使用。
    /// </summary>
    private void OnItemUsed(int itemHandle, int plotValue, int affectedPlots)
    {
        _hud.RefreshItems();
        _hud.RefreshWaterBadge();
        _hud.ShowNotice(
            plotValue == EntityId.None.Value
                ? "使用 " + ItemName(itemHandle) + "（" + affectedPlots + " 块地）"
                : "在 #" + plotValue + " 用了 " + ItemName(itemHandle),
            ToastKind.Success);
    }

    private string ItemName(int itemHandle)
    {
        IContentTable<ItemDef> items = _simHost.Simulation.Content.Items;
        return items.Contains(itemHandle) ? items[itemHandle].Name : "道具";
    }

    /// <summary>
    /// 需求行「交 1」：成功补一条交付飘字；失败文案由 SimHost.Run 的 CommandRejected 通道统一给出，
    /// 这里不重复播报，避免两套口径。
    /// </summary>
    private void OnDeliverOneRequested(string requestId, string cropId)
    {
        if (_simHost.TryDeliverRequest(requestId, cropId, 1))
        {
            _hud.ShowNotice("交付 " + CropNameOf(cropId) + " 1", ToastKind.Success);
        }
    }

    private string CropNameOf(string cropId)
    {
        IContentTable<CropDef> crops = _simHost.Simulation.Content.Crops;
        return crops.TryGet(cropId, out CropDef? crop, out _) && crop is not null
            ? crop.Name
            : cropId;
    }

    /// <summary>
    /// 购买成功：补动物节点并刷新商店已养数；金币由 SimHost 的 GoldChanged 统一刷新，
    /// 飘字由 SimHost 翻译 AnimalBought 时发出，这里不重复算任何东西。
    /// </summary>
    private void OnAnimalBought(int animalValue, int animalHandle)
    {
        _world.RefreshAnimals();
        _hud.RefreshShop();
    }

    /// <summary>工人雇佣/解雇后：世界层补/回收 actor 节点，面板重读 Worker 集合。</summary>
    private void OnWorkersChanged()
    {
        _world.RefreshWorkers();
        _hud.RefreshWorkers();
    }

    /// <summary>面板头像定位：只移动相机到工人的逻辑格，不改选中、不发命令。</summary>
    private void FocusWorker(int workerValue)
    {
        if (!_simHost.Simulation.World.TryGet(new EntityId(workerValue), out Worker worker))
        {
            return;
        }

        _cameraRig.SkipIntro();
        float cell = WorldRoot.CellSize;
        _cameraRig.FocusOn(
            new Vector2((worker.GridX + 0.5f) * cell, (worker.GridY + 0.5f) * cell),
            3.6f);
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

    /// <summary>
    /// 点格：建造模式优先消费，命令只走 SimHost；成功后的世界刷新由事件回调完成，
    /// 失败时重算一次高亮，避免金币不足等原因留下的旧高亮。
    /// </summary>
    private void OnCellPicked(int x, int y)
    {
        if (!_world.PlacementActive)
        {
            return;
        }

        _cameraRig.SkipIntro();
        bool executed = _world.PlacementKind switch
        {
            BuildPlacementKind.Building => _world.PlacementBuildingId.Length > 0
                && _simHost.TryPlaceBuilding(_world.PlacementBuildingId, x, y),
            BuildPlacementKind.Road => _simHost.TryPlaceRoad(x, y),
            BuildPlacementKind.DemolishBuilding => _simHost.TryDemolishBuilding(x, y),
            BuildPlacementKind.RemoveRoad => _simHost.TryRemoveRoad(x, y),
            _ => false,
        };

        if (!executed)
        {
            _world.RefreshPlacement();
        }
    }

    private void OnEntityPicked(int entityId, int kind)
    {
        // 建造模式下的点击已经被 OnCellPicked 消费，不能再穿透成选中建筑/地块。
        if (_world.PlacementActive)
        {
            return;
        }

        _cameraRig.SkipIntro();
        switch ((WorldPickKind)kind)
        {
            case WorldPickKind.Animal:
                _world.SelectAnimal(entityId);
                break;

            case WorldPickKind.Building:
                _world.SelectBuilding(entityId);
                break;

            case WorldPickKind.GatheringNode:
                _world.SelectGatheringNode(entityId);
                break;

            case WorldPickKind.Vehicle:
                _world.SelectVehicle(entityId);
                break;

            case WorldPickKind.Plot:
                _world.SelectPlot(entityId);
                break;

            default:
                // 工人没有面板；点中工人时只清选中，避免穿透到脚下的地块。
                _world.ClearSelection();
                break;
        }
    }

    private void OnPlotSelected(int plotId)
    {
        if (_continuationAction.Length > 0 && plotId != _continuationOriginPlot)
        {
            ClearPlotActionContinuation();
        }

        if (plotId == 0)
        {
            _hud.ClearSelection();
        }
        else
        {
            _hud.ShowPlot(_world.GetPlotInfo(plotId));
            RevealSelection();
        }
    }

    private void OnBuildingSelected(int buildingId)
    {
        ClearPlotActionContinuation();
        if (buildingId == 0)
        {
            _hud.ClearSelection();
        }
        else
        {
            _hud.ShowBuilding(_world.GetBuildingInfo(buildingId));
            RevealSelection();
        }
    }

    private void OnAnimalSelected(int animalId)
    {
        ClearPlotActionContinuation();
        if (animalId == 0)
        {
            _hud.ClearSelection();
        }
        else
        {
            _hud.ShowAnimal(_world.GetAnimalInfo(animalId));
            RevealSelection();
        }
    }

    /// <summary>点中采集点：打开采集面板并让相机把该格带进可视带；不自动采集。</summary>
    private void OnGatheringNodeSelected(int entityId)
    {
        ClearPlotActionContinuation();
        if (entityId == 0)
        {
            _hud.ClearSelection();
            return;
        }

        _hud.OpenGathering();
        RevealSelection();
    }

    /// <summary>点中车辆：打开车库面板并让相机把该格带进可视带；不自动购买/升级。</summary>
    private void OnVehicleSelected(int entityId)
    {
        ClearPlotActionContinuation();
        if (entityId == 0)
        {
            _hud.ClearSelection();
            return;
        }

        _hud.OpenVehicles();
        RevealSelection();
    }

    /// <summary>
    /// 选中物让位：底部信息面板固定停靠，相机只沿 Y 轻推，
    /// 保证建筑/动物/地块完整落在顶栏与面板之间的可视带内。
    /// </summary>
    private void RevealSelection(bool instant = false)
    {
        if (!TryGetSelectedWorldRect(out Rect2 rect))
        {
            return;
        }

        (float top, _) = _hud.GetSafeBand();
        _cameraRig.RevealRect(
            rect,
            top + 8f,
            _hud.GetInfoPanelTop() - 12f,
            instant);
    }

    private bool TryGetSelectedWorldRect(out Rect2 rect)
    {
        float cell = WorldRoot.CellSize;
        if (_world.SelectedGathering != 0
            && _world.TryGetGatheringCell(_world.SelectedGathering, out int gx, out int gy))
        {
            // 树木贴图约两格高，矩形向上多留一格。
            rect = new Rect2(gx * cell, (gy - 1) * cell, cell, cell * 2f);
            return true;
        }

        if (_world.SelectedVehicle != 0
            && _world.TryGetVehicleCell(_world.SelectedVehicle, out int vx, out int vy))
        {
            rect = new Rect2(vx * cell, vy * cell, cell, cell);
            return true;
        }

        if (_world.SelectedBuilding != 0)
        {
            BuildingInfo building = _world.GetBuildingInfo(_world.SelectedBuilding);
            if (!building.IsEmpty)
            {
                rect = new Rect2(
                    building.X * cell,
                    building.Y * cell,
                    building.WidthCells * cell,
                    building.HeightCells * cell);
                return true;
            }
        }

        if (_world.SelectedAnimal != 0)
        {
            AnimalInfo animal = _world.GetAnimalInfo(_world.SelectedAnimal);
            if (!animal.IsEmpty)
            {
                // 动物脚底在格底边，贴图向上约两格，矩形留出头顶空间。
                rect = new Rect2(animal.X * cell, (animal.Y - 1) * cell, cell, cell * 2f);
                return true;
            }
        }

        if (_world.SelectedPlot != 0)
        {
            PlotInfo plot = _world.GetPlotInfo(_world.SelectedPlot);
            if (!plot.IsEmpty)
            {
                rect = new Rect2(plot.X * cell, plot.Y * cell, cell, cell);
                return true;
            }
        }

        rect = default;
        return false;
    }

    /// <summary>仓库面板发起的卖货：执行成功后立刻刷新库存与估值，不等下一次 Ticked 对账。</summary>
    private void OnSellRequested(string cropId, int units)
    {
        if (_simHost.TrySell(cropId, units))
        {
            _hud.RefreshWarehouse();
        }
    }

    /// <summary>
    /// 一键收获：逐块走 SimHost.CanHarvest + HarvestPlot 命令；单块失败不中断，
    /// 全批只补一条红色失败提示与一条汇总飘字，金币/库存都由模拟层结算。
    /// </summary>
    private void OnHarvestAllRequested()
    {
        if (!_simHost.IsBound)
        {
            return;
        }

        ISimulation sim = _simHost.Simulation;
        List<int> plots = _world.MaturePlotIds();
        if (plots.Count == 0)
        {
            _hud.RefreshHarvestBadge();
            return;
        }

        int stockBefore = TotalStock(sim);
        int harvested = 0;
        bool hasFailure = false;
        CommandError firstError = CommandError.None;

        // 逐块命令会翻译每条 CropHarvested 飘字；批量期间先静音，结束只报汇总。
        _hud.BeginNoticeBatch();
        try
        {
            for (int i = 0; i < plots.Count; i++)
            {
                int plot = plots[i];
                if (!_simHost.CanHarvest(plot))
                {
                    if (!hasFailure)
                    {
                        firstError = _simHost.ValidateHarvest(plot).Error;
                        hasFailure = true;
                    }

                    continue;
                }

                if (_simHost.TryHarvest(plot))
                {
                    harvested++;
                }
                else if (!hasFailure)
                {
                    firstError = _simHost.ValidateHarvest(plot).Error;
                    hasFailure = true;
                }
            }
        }
        finally
        {
            _hud.EndNoticeBatch();
        }

        int gained = TotalStock(sim) - stockBefore;
        if (hasFailure)
        {
            _hud.ShowNotice(
                CommandErrorText.Describe(CommandResult.Fail(firstError)),
                ToastKind.Failure);
        }

        _hud.ShowNotice(
            "收获 " + harvested + " 块 · +" + gained + " 作物",
            ToastKind.Success);
        _hud.RefreshHarvestBadge();
    }

    /// <summary>
    /// 一键喂食：逐模板走 SimHost.CanFeedAnimals + FeedAnimals；单模板失败不中断，
    /// 全批只补一条红色失败提示与一条汇总飘字，饲料/金币都由模拟层结算。
    /// </summary>
    private void OnFeedAllRequested()
    {
        if (!_simHost.IsBound)
        {
            return;
        }

        ISimulation sim = _simHost.Simulation;
        IReadOnlyList<int> types = _world.HungryAnimalTypes();
        if (types.Count == 0)
        {
            _hud.RefreshFeedBadge();
            return;
        }

        int fedTemplates = 0;
        int fedHeads = 0;
        bool hasFailure = false;
        CommandError firstError = CommandError.None;

        // 每个模板成功喂食都会发一条 AnimalsFed；批量期间先静音逐条飘字，只在结束汇总。
        SimHost.AnimalsFedEventHandler onFed = (animalHandle, animals, feedUnits) =>
        {
            fedHeads += animals;
        };

        _hud.BeginNoticeBatch();
        _simHost.AnimalsFed += onFed;
        try
        {
            for (int i = 0; i < types.Count; i++)
            {
                int handle = types[i];
                if (!sim.Content.Animals.Contains(handle))
                {
                    continue;
                }

                string animalId = sim.Content.Animals[handle].Id;
                if (!_simHost.CanFeedAnimals(animalId))
                {
                    if (!hasFailure)
                    {
                        firstError = _simHost.ValidateFeedAnimals(animalId).Error;
                        hasFailure = true;
                    }

                    continue;
                }

                if (_simHost.TryFeedAnimals(animalId))
                {
                    fedTemplates++;
                }
                else if (!hasFailure)
                {
                    firstError = _simHost.ValidateFeedAnimals(animalId).Error;
                    hasFailure = true;
                }
            }
        }
        finally
        {
            _simHost.AnimalsFed -= onFed;
            _hud.EndNoticeBatch();
        }

        if (hasFailure)
        {
            _hud.ShowNotice(
                CommandErrorText.Describe(CommandResult.Fail(firstError)),
                ToastKind.Failure);
        }

        _hud.ShowNotice(
            "喂了 " + fedTemplates + " 种 · " + fedHeads + " 头",
            ToastKind.Success);
        _hud.RefreshFeedBadge();
    }

    private void OnActionRequested(string action)
    {
        int plot = _world.SelectedPlot;
        switch (action)
        {
            case "plant":
            case "water":
            case "harvest":
                OnPlotActionRequested(action);
                break;

            case "sell":
                _simHost.TrySell(_hud.CurrentCropId, 1);
                break;

            case "factory":
            {
                int building = _world.SelectedBuilding;
                if (building != 0)
                {
                    BuildingInfo info = _world.GetBuildingInfo(building);
                    if (info.HasRecipe && _simHost.TryStartFactoryJob(info.RecipeId))
                    {
                        _hud.ShowBuilding(_world.GetBuildingInfo(building));
                    }
                }

                break;
            }

            case "feed":
            {
                int animal = _world.SelectedAnimal;
                if (animal != 0)
                {
                    AnimalInfo info = _world.GetAnimalInfo(animal);
                    if (_simHost.TryFeedAnimals(info.AnimalId))
                    {
                        _hud.ShowAnimal(_world.GetAnimalInfo(animal));
                    }
                }

                break;
            }

            case "deselect":
                _world.ClearSelection();
                break;
        }
    }

    /// <summary>复耕/撂荒：执行后立即刷新地块节点与信息面板，不等下一次 20-tick 对账。</summary>
    private void OnTillPlotRequested()
    {
        int plot = _world.SelectedPlot;
        if (plot != 0 && _simHost.TryTillPlot(plot))
        {
            _world.RefreshPlot(plot);
            _hud.ShowPlot(_world.GetPlotInfo(plot));
        }
    }

    private void OnFallowPlotRequested()
    {
        int plot = _world.SelectedPlot;
        if (plot != 0 && _simHost.TryFallowPlot(plot))
        {
            _world.RefreshPlot(plot);
            _hud.ShowPlot(_world.GetPlotInfo(plot));
        }
    }

    /// <summary>种植计划/指定工人没有对应事件，成功后就地重读契约组件刷新下拉选中项。</summary>
    private void OnSetPlotPlanRequested(string cropId, bool enabled)
    {
        int plot = _world.SelectedPlot;
        if (plot != 0 && _simHost.TrySetPlotPlan(plot, cropId, enabled))
        {
            _world.RefreshPlot(plot);
            _hud.ShowPlot(_world.GetPlotInfo(plot));
        }
    }

    private void OnSetPreferredWorkerRequested(int workerId)
    {
        int plot = _world.SelectedPlot;
        if (plot != 0 && _simHost.TrySetPreferredWorker(plot, workerId))
        {
            _world.RefreshPlot(plot);
            _hud.ShowPlot(_world.GetPlotInfo(plot));
        }
    }

}
