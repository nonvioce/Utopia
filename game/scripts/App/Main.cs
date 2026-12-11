using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Assets;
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
    private const string FontCheckArgument = "--fontcheck";

    private SimHost _simHost = null!;
    private SaveService _saveService = null!;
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
    private bool _fontCheckRequested;

    public override void _Ready()
    {
        _simHost = GetNode<SimHost>("SimHost");
        _saveService = GetNode<SaveService>("SaveService");
        _world = GetNode<WorldRoot>("World");
        _cameraRig = GetNode<CameraRig>("CameraRig");
        _camera = GetNode<Camera2D>("CameraRig/Camera2D");
        _picker = GetNode<WorldPicker>("Picker");
        _atmosphere = GetNode<WorldAtmosphere>("Atmosphere/Overlay");
        _tint = GetNode<WorldTint>("WorldTint");
        _hud = GetNode<Hud>("UI/Hud");

        if (!SimulationBootstrap.TryCreate(out IContent? content, out ISimulationFactory? factory, out ISimulation? sim, out string error))
        {
            GD.PushError(error);
            GetTree().Quit(2);
            return;
        }

        _content = content;
        _factory = factory;
        _saveService.Bind(factory);
        _simHost.Bind(sim);
        _world.Bind(sim, _simHost);
        _atmosphere.Bind(sim);
        _tint.Bind(sim);
        _hud.Bind(_simHost, _world);
        _cameraRig.Bind(_world.WorldRect, WorldRoot.CellSize);
        _picker.Bind(_camera, WorldRoot.CellSize);

        ConnectSignals();
        RefreshInitialHud(sim);
        _world.SetShadowStrength(_tint.ShadowStrength);
        ReadLaunchArguments();

        if (HasUserArg("--smoke"))
        {
            RunSmoke(sim);
            return;
        }

        // 截图 / 字体自检都必须喂固定画面，关掉真实时钟。
        _simHost.Realtime = _shotPath.Length == 0 && !_fontCheckRequested;

        // 等一帧让 Container 算完布局，再按 HUD 真实高度适配相机。
        RunAfterLayout(sim);
    }

    /// <summary>布局完成后的收尾：相机适配、截图演示状态、字体自检。</summary>
    private async void RunAfterLayout(ISimulation sim)
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        FitCamera();
        if (_shotPath.Length == 0 && !_fontCheckRequested)
        {
            _cameraRig.BeginIntro();
        }

        if (_shotPath.Length > 0)
        {
            ApplyDemoMode(sim);
        }

        if (_fontCheckRequested)
        {
            RunFontCheckAndQuit(sim);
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
        _simHost.Ticked += _atmosphere.OnTicked;
        _simHost.Ticked += _tint.OnTicked;
        _simHost.Ticked += _hud.OnTicked;
        _simHost.GoldChanged += _hud.SetGold;
        _simHost.DateChanged += _hud.SetDate;
        _simHost.SpeedChanged += _hud.SetSpeed;
        _simHost.PausedChanged += _hud.SetPaused;
        _simHost.WeatherChanged += _hud.SetWeather;
        _simHost.WeatherChanged += _atmosphere.SetWeather;
        _simHost.WeatherChanged += _tint.SetWeather;
        _tint.ShadowStrengthChanged += _world.SetShadowStrength;
        _simHost.Notice += _hud.ShowNotice;
        _simHost.CommandRejected += _hud.ShowNotice;

        _simHost.CropPlanted += (plotId, cropHandle) => _world.RefreshPlot(plotId);
        _simHost.CropStageAdvanced += (plotId, cropHandle, stage) => _world.RefreshPlot(plotId);
        _simHost.CropMatured += (plotId, cropHandle) => _world.RefreshPlot(plotId);
        _simHost.CropWatered += (plotId, cropHandle) => _world.RefreshPlot(plotId);
        _simHost.CropHarvested += (plotId, cropHandle, units, quality) => _world.RefreshPlot(plotId);
        _simHost.CropDied += (plotId, cropHandle, cause) => _world.RefreshPlot(plotId);
        _simHost.VisitorArrived += (visitorId, visitorIndex, satisfaction) => _world.OnVisitorArrived(visitorId);
        _simHost.VisitorDeparted += visitorId => _world.OnVisitorDeparted(visitorId);
        _simHost.FactoryJobStarted += (jobId, recipeHandle) => _world.RefreshJobs();
        _simHost.FactoryJobCompleted += (cropHandle, units) => _world.RefreshJobs();

        _picker.BindPickSource(_world.PickCell);
        _picker.EntityPicked += OnEntityPicked;
        _picker.DragDelta += delta => _cameraRig.Pan(delta);
        _picker.ZoomAt += (position, factor) => _cameraRig.ZoomAt(position, factor);

        _world.PlotSelected += OnPlotSelected;
        _world.BuildingSelected += OnBuildingSelected;
        _world.AnimalSelected += OnAnimalSelected;
        _hud.ActionRequested += OnActionRequested;
        _hud.SellRequested += OnSellRequested;
        _hud.SpeedRequested += _simHost.RequestSpeed;
        _hud.PauseRequested += _simHost.SetPaused;
        _hud.SystemMenuRequested += OnSystemMenuRequested;
        _hud.SaveRequested += OnSaveRequested;
        _hud.LoadRequested += OnLoadRequested;
    }

    private void OnSystemMenuRequested()
    {
        _hud.SetLoadEnabled(_saveService.HasSave());
        _hud.OpenSystemPanel(_saveService.DescribeSlot());
    }

    private void OnSaveRequested()
    {
        if (_saveService.Save(_simHost.Simulation, out SaveFileInfo info, out string error))
        {
            _hud.SetSystemInfo(_saveService.DescribeSlot());
            _hud.SetLoadEnabled(true);
            _hud.ShowNotice("已保存 · tick " + info.Tick + " · " + info.Date);
        }
        else
        {
            _hud.ShowNotice("保存失败：" + error);
        }
    }

    private void OnLoadRequested()
    {
        if (_content is null)
        {
            _hud.ShowNotice("读档失败：内容未就绪。");
            return;
        }

        SimulationLoadResult result = _saveService.Load(
            _content,
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        if (!result.IsSuccess || result.Simulation is null)
        {
            _hud.ShowNotice("读档失败：" + result.Message);
            return;
        }

        ApplyLoadedSimulation(result.Simulation);
        _hud.SetSystemInfo(_saveService.DescribeSlot());
        _hud.CloseSystemPanel();
        _hud.ShowNotice("已读取存档 · tick " + result.Simulation.Tick);
    }

    /// <summary>
    /// 读档后替换唯一模拟实例：SimHost 重新 Bind、世界按新实例重建、HUD/氛围/相机刷新。
    /// 调用链固定在 Main，不经过全局单例或事件总线。
    /// </summary>
    private void ApplyLoadedSimulation(ISimulation simulation)
    {
        _hud.PrepareRebind();
        _simHost.Bind(simulation);
        _world.Rebind(simulation, _simHost);
        _atmosphere.Bind(simulation);
        _tint.Bind(simulation);
        _world.SetShadowStrength(_tint.ShadowStrength);
        _hud.Bind(_simHost, _world);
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

    private void OnEntityPicked(int entityId, int kind)
    {
        _cameraRig.SkipIntro();
        switch ((WorldPickKind)kind)
        {
            case WorldPickKind.Animal:
                _world.SelectAnimal(entityId);
                break;

            case WorldPickKind.Building:
                _world.SelectBuilding(entityId);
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

    private void RunSmoke(ISimulation sim)
    {
        _simHost.Realtime = false;
        // dev 新档从 09:00 开始：先验证首屏是白天，再推进到成熟与夜晚。
        int startHour = sim.Date.Hour;
        bool startDaytime = startHour == 9 && _tint.Color.R > 0.9f;
        _simHost.StepTicks(600);

        int plots = sim.World.Count<Soil>();
        int plotNodes = _world.PlotCount;
        int terrainNodes = _world.TerrainNodeCount;
        int terrainTiles = _world.TerrainTileCount;
        int cropSprites = _world.ActiveCropCount;
        int buildings = _world.BuildingCount;
        int animals = _world.AnimalCount;
        int workers = _world.WorkerCount;
        int visitors = _world.VisitorCount;
        int buildingAnimations = _world.BuildingAnimationCount;
        int animalAnimations = _world.AnimatedAnimalCount;
        int shadowActors = _world.ShadowActorCount;
        int mature = _world.MaturePlotCount();
        int barnSlots = sim.Rules.Inventory.BarnSlotCount();
        MapDef map = sim.Content.Map;
        int expectedTerrainTiles = TerrainView.ExpectedTileCount(map);
        bool terrainOk = terrainNodes == 1 && terrainTiles == expectedTerrainTiles;
        int wideBuildings = 0;
        foreach (EntityId entity in sim.World.EntitiesWith<Building, GridPosition>())
        {
            Building building = sim.World.Get<Building>(entity);
            if (sim.Content.Buildings.Contains(building.BuildingHandle)
                && sim.Content.Buildings[building.BuildingHandle].WidthCells >= 4)
            {
                wideBuildings++;
            }
        }

        int noticeBefore = _hud.NoticeTotal;
        _hud.ShowNotice("通知一");
        _hud.ShowNotice("通知二");
        _hud.ShowNotice("通知三");
        int noticesAdded = _hud.NoticeTotal - noticeBefore;
        int noticeQueue = _hud.NoticeQueueLength;
        bool noticeQueued = noticeQueue + 1 >= 3;

        _hud.OpenWarehouse();
        bool warehouseOpen = _hud.WarehouseOpen;

        // 仓库卖货：选中番茄 → 卖 1 → 卖光；库存与金币差额必须和 Rules 的预估一致，
        // 证明表现层没有自己算价格、也没有绕开 SellCrop 改库存。
        bool sellOk = false;
        int soldUnits = 0;
        long soldGold = 0;
        long soldExpected = 0;
        if (sim.Content.Crops.TryGetHandle("tomato", out int tomatoHandle)
            && sim.World.TryFirst<Wallet>(out EntityId walletEntity))
        {
            long goldBefore = sim.World.Get<Wallet>(walletEntity).Gold;
            int stockBefore = sim.Rules.Inventory.CountUnits(tomatoHandle);
            _hud.SelectWarehouseCrop("tomato");
            bool selectedOk = _hud.SelectedWarehouseCropId == "tomato";
            long priceOne = sim.Rules.Price.SellValue(tomatoHandle, 1);
            _hud.SellSelected(1);
            int stockAfterOne = sim.Rules.Inventory.CountUnits(tomatoHandle);
            long priceRest = sim.Rules.Price.SellValue(tomatoHandle, stockAfterOne);
            if (stockAfterOne > 0)
            {
                _hud.SellSelected(stockAfterOne);
            }

            int stockAfter = sim.Rules.Inventory.CountUnits(tomatoHandle);
            long goldAfter = sim.World.Get<Wallet>(walletEntity).Gold;
            soldUnits = stockBefore - stockAfter;
            soldGold = goldAfter - goldBefore;
            soldExpected = priceOne + (stockAfterOne > 0 ? priceRest : 0);
            sellOk = selectedOk
                && stockBefore > 0
                && stockAfter == 0
                && soldUnits == stockBefore
                && soldGold == soldExpected
                && _hud.SelectedWarehouseCropId == "tomato";
        }

        _hud.OpenSeeds();
        bool seedOpen = _hud.SeedPanelOpen && !_hud.WarehouseOpen;
        _hud.OpenActions();
        bool actionOpen = !_hud.WarehouseOpen && !_hud.SeedPanelOpen;

        // 建筑/动物交互：Picker 命中 → WorldRoot 选中 → Hud 面板 → 按钮命令，全链路走同一条。
        WorldPick workshopPick = _world.PickCell(16, 19);
        // (13,6) 不是住宅原点，但落在 house_a 的 5×8 占地里，验证多格命中。
        WorldPick widePick = _world.PickCell(13, 6);
        bool buildingPickOk = workshopPick.Kind == WorldPickKind.Building
            && workshopPick.EntityId != 0
            && widePick.Kind == WorldPickKind.Building
            && widePick.EntityId != 0
            && widePick.EntityId != workshopPick.EntityId;

        bool buildingPanelOk = false;
        bool factoryProgressOk = false;
        bool factoryNoticeOk = false;
        bool factoryButtonOk = false;
        float factoryProgress = 0f;
        if (workshopPick.Kind == WorldPickKind.Building)
        {
            _picker.PickCell(16, 19);
            buildingPanelOk = _hud.BuildingPanelOpen
                && _world.SelectedBuilding == workshopPick.EntityId
                && _world.SelectedPlot == 0
                && _world.SelectedAnimal == 0
                && _hud.InfoProgressVisible
                && _hud.InfoActionVisible
                && _hud.InfoActionText == "开工";
            BuildingInfo building = _world.GetBuildingInfo(workshopPick.EntityId);
            if (building.HasRecipe)
            {
                _hud.PressInfoAction();
                factoryNoticeOk = _hud.HasNotice("已开工");
                _simHost.StepTicks(60);
                BuildingInfo after = _world.GetBuildingInfo(workshopPick.EntityId);
                factoryProgress = after.Progress;
                factoryProgressOk = after.IsWorking
                    && after.Progress > 0f
                    && after.Progress < 1f;
                // 加工中：按钮必须切文案并禁用，不能与进度条同时表达「可开工」。
                factoryButtonOk = _hud.InfoActionText == "加工中…" && _hud.InfoActionDisabled;
            }
        }

        WorldPick chickenPick = _world.PickCell(2, 23);
        bool animalPickOk = chickenPick.Kind == WorldPickKind.Animal && chickenPick.EntityId != 0;
        bool animalPanelOk = false;
        bool feedOk = false;
        bool feedButtonOk = false;
        int hungryBeforeFeed = 0;
        int hungryAfterFeed = 0;
        int feedCyclesBefore = 0;
        int feedCyclesAfter = 0;
        if (animalPickOk)
        {
            _picker.PickCell(2, 23);
            AnimalInfo before = _world.GetAnimalInfo(chickenPick.EntityId);
            animalPanelOk = _hud.AnimalPanelOpen
                && _world.SelectedAnimal == chickenPick.EntityId
                && _world.SelectedPlot == 0
                && _world.SelectedBuilding == 0
                && _hud.InfoProgressVisible
                && _hud.InfoActionVisible
                && _hud.InfoActionText == "喂食";
            hungryBeforeFeed = sim.Rules.Production.HungryAnimalCount(before.AnimalHandle);
            feedCyclesBefore = before.FeedCycles;
            _hud.PressInfoAction();
            AnimalInfo after = _world.GetAnimalInfo(chickenPick.EntityId);
            hungryAfterFeed = sim.Rules.Production.HungryAnimalCount(after.AnimalHandle);
            feedCyclesAfter = after.FeedCycles;
            feedOk = before.Hungry
                && before.NeedsFeed
                && after.FeedCycles > before.FeedCycles
                && hungryAfterFeed < hungryBeforeFeed;
            // 已喂食：按钮保持可见但切成「已喂食」并禁用，防止重复点。
            feedButtonOk = _hud.InfoActionText == "已喂食" && _hud.InfoActionDisabled;
        }

        // 点地块必须把动物/建筑选中态让出来，反过来也不保留地块框。
        bool plotSwitchOk = false;
        if (animalPickOk)
        {
            _picker.PickCell(2, 6);
            plotSwitchOk = _world.SelectedAnimal == 0
                && _world.SelectedBuilding == 0
                && _world.SelectedPlot != 0
                && _hud.PlotPanelOpen
                && !_hud.AnimalPanelOpen;
        }

        // 推进到 20:00（dev 日历此时既入夜又下雨），验证夜晚 CanvasModulate 真的压成偏蓝。
        StepToHour(sim, 20);
        Color night = _tint.Color;
        bool nightTint = night.R <= 0.56f && night.G <= 0.63f && night.B >= 0.84f;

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

        bool mapOk = map.Width >= 18 && map.Height >= 26;
        bool animationsOk = buildingAnimations >= 1
            && animalAnimations == animals
            && shadowActors == animals + workers + visitors;
        bool ok = plots == 64
            && plotNodes == 64
            && startDaytime
            && terrainOk
            && cropSprites >= 10
            && buildings >= 8
            && wideBuildings >= 5
            && animals >= 5
            && workers == 3
            && visitors >= 2
            && animationsOk
            && mature >= 2
            && barnSlots >= 6
            && mapOk
            && nightTint
            && noticesAdded == 3
            && noticeQueued
            && warehouseOpen
            && sellOk
            && seedOpen
            && actionOpen
            && buildingPickOk
            && buildingPanelOk
            && factoryProgressOk
            && factoryNoticeOk
            && factoryButtonOk
            && animalPickOk
            && animalPanelOk
            && feedOk
            && feedButtonOk
            && plotSwitchOk
            && saveRoundTrip
            && fileRoundTrip
            && badSaveRejected
            && rebindOk;

        string report =
            "== smoke test ==\n"
            + "tick=" + sim.Tick + "\n"
            + "startHour=" + startHour + " startDaytime=" + startDaytime + "\n"
            + "map=" + map.Width + "x" + map.Height + " mapOk=" + mapOk + "\n"
            + "plots=" + plots + "\n"
            + "plotNodes=" + plotNodes + "\n"
            + "terrainNodes=" + terrainNodes + " terrainTiles=" + terrainTiles
            + " expected=" + expectedTerrainTiles + " terrainOk=" + terrainOk + "\n"
            + "cropSprites=" + cropSprites + "\n"
            + "buildings=" + buildings + " wide(>=4 cells)=" + wideBuildings + "\n"
            + "animals=" + animals + " idleAnimated=" + animalAnimations + "\n"
            + "workers=" + workers + "\n"
            + "visitors=" + visitors + "\n"
            + "animations: buildings=" + buildingAnimations
            + " shadowActors=" + shadowActors + " animationsOk=" + animationsOk + "\n"
            + "maturePlots=" + mature + "\n"
            + "nightTint=" + nightTint + " color=" + night.R.ToString("0.00")
            + "/" + night.G.ToString("0.00") + "/" + night.B.ToString("0.00") + "\n"
            + "barnSlots=" + barnSlots + "\n"
            + "noticesAdded=" + noticesAdded + " queue=" + noticeQueue + "\n"
            + "warehousePanel=" + warehouseOpen + " seedPanel=" + seedOpen + " actionPanel=" + actionOpen + "\n"
            + "warehouseSell: crop=tomato sold=" + soldUnits + " gold=" + soldGold
            + " expected=" + soldExpected + " sellOk=" + sellOk + "\n"
            + "buildingPick=" + buildingPickOk + " workshop=" + workshopPick.EntityId
            + " wideCell=" + widePick.EntityId + " panel=" + buildingPanelOk
            + " factoryProgress=" + factoryProgress.ToString("0.00") + " factoryOk=" + factoryProgressOk
            + " noticeOk=" + factoryNoticeOk + " buttonOk=" + factoryButtonOk + "\n"
            + "animalPick=" + animalPickOk + " chicken=" + chickenPick.EntityId
            + " panel=" + animalPanelOk + " feed=" + feedOk + " feedButtonOk=" + feedButtonOk
            + " hungry=" + hungryBeforeFeed + "->" + hungryAfterFeed
            + " cycles=" + feedCyclesBefore + "->" + feedCyclesAfter + "\n"
            + "plotSwitch=" + plotSwitchOk + "\n"
            + "saveRoundTrip=" + saveRoundTrip + " fileRoundTrip=" + fileRoundTrip
            + " badSaveRejected=" + badSaveRejected + " rebindOk=" + rebindOk + "\n"
            + "saveDetail: " + roundTripDetail + "\n"
            + "result=" + (ok ? "PASS" : "FAIL") + "\n";

        GD.Print(report);
        WriteSmokeReport(report);
        GetTree().Quit(ok ? 0 : 1);
    }

    private static long GoldOf(ISimulation simulation) =>
        simulation.World.TryFirst<Wallet>(out EntityId wallet)
            ? simulation.World.Get<Wallet>(wallet).Gold
            : 0;

    private static int TotalStock(ISimulation simulation)
    {
        int total = 0;
        for (int i = 0; i < simulation.Content.Crops.Count; i++)
        {
            total += simulation.Rules.Inventory.CountUnits(i);
        }

        return total;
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
    /// <item><c>--demo=select|mature|warehouse|sold|seeds|building|animal|nightrain|system</c>：截图前驱动对应表现层状态。</item>
    /// <item><c>--fontcheck</c>：检查默认中文字体覆盖 HUD 文案，并断言竖屏布局。</item>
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
            else if (value == FontCheckArgument)
            {
                _fontCheckRequested = true;
            }
        }
    }

    /// <summary>截图专用演示状态：只做选中/快进/相机聚焦，不重算任何规则数值。</summary>
    private void ApplyDemoMode(ISimulation sim)
    {
        switch (_demoMode)
        {
            case "":
                AdvanceToDaytime(sim);
                return;

            case "select":
                AdvanceToDaytime(sim);
                if (TryFindCropPlot(sim, matureOnly: false, out int cropPlot, out _))
                {
                    _world.SelectPlot(cropPlot);
                }

                return;

            case "mature":
                // dev 假模拟器每阶段 150 tick；600 tick 保证预种作物进入成熟态，
                // 再推回白天，截图不会变成夜景。
                _simHost.StepTicks(600);
                AdvanceToDaytime(sim);
                if (TryFindCropPlot(sim, matureOnly: true, out int maturePlot, out Vector2 maturePosition))
                {
                    _world.SelectPlot(maturePlot);
                    _cameraRig.FocusOn(maturePosition, 3.6f);
                    RevealSelection(instant: true);
                }

                return;

            case "warehouse":
                AdvanceToDaytime(sim);
                _hud.OpenWarehouse();
                return;

            case "sold":
                // 截图证据：选中番茄卖光，画面同时能看到卖货提示、库存归零与金币变化。
                AdvanceToDaytime(sim);
                _hud.OpenWarehouse();
                if (sim.Content.Crops.TryGetHandle("tomato", out int tomatoHandle))
                {
                    _hud.SelectWarehouseCrop("tomato");
                    int units = sim.Rules.Inventory.CountUnits(tomatoHandle);
                    if (units > 0)
                    {
                        _hud.SellSelected(units);
                    }
                }

                return;

            case "seeds":
                AdvanceToDaytime(sim);
                _hud.OpenSeeds();
                return;

            case "system":
                // 先落一次真实存档，再打开系统面板，截图里能同时看到槽位时间与 tick。
                AdvanceToDaytime(sim);
                _saveService.Save(sim, out _, out string saveError);
                if (saveError.Length > 0)
                {
                    GD.PushWarning("[Funfun] system 演示保存失败：" + saveError);
                }

                _hud.SetLoadEnabled(_saveService.HasSave());
                _hud.OpenSystemPanel(_saveService.DescribeSlot());
                return;

            case "building":
                // 点加工坊 → 面板开工 → 推进 90 tick，截图里同时有选中框、进度条和按钮。
                AdvanceToDaytime(sim);
                if (TryFindBuilding(sim, "workshop", out int workshop, out Vector2 workshopPosition))
                {
                    _world.SelectBuilding(workshop);
                    BuildingInfo info = _world.GetBuildingInfo(workshop);
                    if (info.HasRecipe && _simHost.CanStartFactoryJob(info.RecipeId))
                    {
                        _simHost.TryStartFactoryJob(info.RecipeId);
                    }

                    _simHost.StepTicks(90);
                    _world.SelectBuilding(workshop);
                    _cameraRig.FocusOn(workshopPosition, 2.6f);
                    RevealSelection(instant: true);
                }

                return;

            case "animal":
                // 先推进到鸡第一次产出之后（FeedCycles=0），截图显示饥饿状态与喂食按钮。
                AdvanceToDaytime(sim);
                _simHost.StepTicks(430);
                AdvanceToDaytime(sim);
                if (TryFindAnimal(sim, "chicken", out int chicken, out Vector2 chickenPosition))
                {
                    _world.SelectAnimal(chicken);
                    _cameraRig.FocusOn(chickenPosition, 3.2f);
                    RevealSelection(instant: true);
                }

                return;

            case "nightrain":
                // 20:00 既是夜晚又落在 dev 日历的雨天时段；只推进 tick，不手改天气。
                StepToHour(sim, 20);
                if (TryFindCropPlot(sim, matureOnly: true, out int nightPlot, out _))
                {
                    _world.SelectPlot(nightPlot);
                }

                return;

            default:
                GD.PushWarning("[Funfun] 未知 --demo 模式：" + _demoMode
                    + "（支持 select / mature / warehouse / sold / seeds / building / animal / nightrain / system）");
                return;
        }
    }

    /// <summary>
    /// 白天四张图确保停在 09:00–18:00。dev 新档本身是 09:00，这里只兜底
    /// 其它演示模式推进过时间后的截图；只推进时钟，不改任何状态字段。
    /// </summary>
    private void AdvanceToDaytime(ISimulation sim)
    {
        int hour = sim.Date.Hour;
        if (hour >= 6 && hour < 19)
        {
            return;
        }

        StepToHour(sim, 9);
    }

    /// <summary>按日历推进到目标小时（同小时不推进）。</summary>
    private void StepToHour(ISimulation sim, int targetHour)
    {
        int hour = sim.Date.Hour;
        int delta = ((targetHour - hour + 24) % 24) * sim.Calendar.TicksPerHour;
        if (delta > 0)
        {
            _simHost.StepTicks(delta);
        }
    }

    private static bool TryFindBuilding(
        ISimulation sim,
        string buildingId,
        out int buildingValue,
        out Vector2 worldPosition)
    {
        buildingValue = 0;
        worldPosition = Vector2.Zero;
        if (!sim.Content.Buildings.TryGetHandle(buildingId, out int handle))
        {
            return false;
        }

        foreach (EntityId entity in sim.World.EntitiesWith<Building, GridPosition>())
        {
            Building building = sim.World.Get<Building>(entity);
            if (building.BuildingHandle != handle)
            {
                continue;
            }

            BuildingDef definition = sim.Content.Buildings[handle];
            GridPosition grid = sim.World.Get<GridPosition>(entity);
            buildingValue = entity.Value;
            worldPosition = new Vector2(
                (grid.X + definition.WidthCells * 0.5f) * WorldRoot.CellSize,
                (grid.Y + definition.HeightCells * 0.5f) * WorldRoot.CellSize);
            return true;
        }

        return false;
    }

    private static bool TryFindAnimal(
        ISimulation sim,
        string animalId,
        out int animalValue,
        out Vector2 worldPosition)
    {
        animalValue = 0;
        worldPosition = Vector2.Zero;
        if (!sim.Content.Animals.TryGetHandle(animalId, out int handle))
        {
            return false;
        }

        foreach (EntityId entity in sim.World.EntitiesWith<Animal, GridPosition>())
        {
            Animal animal = sim.World.Get<Animal>(entity);
            if (animal.AnimalHandle != handle)
            {
                continue;
            }

            GridPosition grid = sim.World.Get<GridPosition>(entity);
            animalValue = entity.Value;
            worldPosition = new Vector2(
                (grid.X + 0.5f) * WorldRoot.CellSize,
                (grid.Y + 1f) * WorldRoot.CellSize);
            return true;
        }

        return false;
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

    /// <summary>
    /// 中文字形 + 竖屏布局自检。任何一项失败都以非 0 退出码结束，让 CI 直接红。
    /// 只检查本项目 HUD/提示实际用到的字符，不做泛化的字体覆盖报告。
    /// </summary>
    private async void RunFontCheckAndQuit(ISimulation sim)
    {
        bool ok = true;
        var report = new StringBuilder();
        report.AppendLine("== fontcheck ==");

        Theme? theme = ResourceCatalog.Instance.UiTheme;
        Font? font = theme?.DefaultFont ?? ResourceCatalog.Instance.Font;
        int fontSize = theme?.DefaultFontSize ?? 0;
        report.AppendLine("font=" + (font?.ResourcePath ?? "<null>"));
        report.AppendLine("font_size=" + fontSize);
        if (font is null or not FontFile)
        {
            report.AppendLine("font_error=主题字体不是 FontFile");
            ok = false;
        }

        var checkedChars = new HashSet<char>();
        var missing = new List<string>();
        if (font is not null)
        {
            if (fontSize < 28)
            {
                report.AppendLine("font_error=默认字号小于 28，竖屏可读性不达标");
                ok = false;
            }

            foreach (char c in BuildFontCheckSample(sim))
            {
                if (char.IsWhiteSpace(c) || !checkedChars.Add(c))
                {
                    continue;
                }

                if (!font.HasChar(c))
                {
                    missing.Add("U+" + ((int)c).ToString("X4") + "'" + c + "'");
                }
            }
        }

        report.AppendLine("glyphs_checked=" + checkedChars.Count + " missing=" + missing.Count);
        if (missing.Count > 0)
        {
            report.AppendLine("missing_chars=" + string.Join(" ", missing));
            ok = false;
        }

        Vector2 viewport = GetViewport().GetVisibleRect().Size;
        (float bandTop, float bandBottom) = _hud.GetSafeBand();
        Control topBar = _hud.GetNode<Control>("SafeMargin/VBox/TopBar");
        Control actionBar = _hud.GetNode<Control>("SafeMargin/VBox/ActionBar");
        float topBarBottom = topBar.GlobalPosition.Y + topBar.Size.Y;
        float actionBarBottom = actionBar.GlobalPosition.Y + actionBar.Size.Y;
        bool barsInside = topBar.GlobalPosition.Y >= -0.5f
            && topBarBottom <= viewport.Y + 0.5f
            && actionBar.GlobalPosition.Y >= -0.5f
            && actionBarBottom <= viewport.Y + 0.5f
            && actionBarBottom > actionBar.GlobalPosition.Y;
        bool bandOk = bandTop >= 0f && bandBottom >= 0f && bandTop + bandBottom < viewport.Y;
        // 底栏下沿必须留出呼吸区（SafeArea 兜底 56 + 32），贴屏幕边就会裁切。
        // 这个检查同时守住截图里「按钮下沿被切」的回归。
        const float BottomBarMinGap = 72f;
        float bottomGap = viewport.Y - actionBarBottom;
        bool bottomGapOk = bottomGap >= BottomBarMinGap;
        if (!barsInside || !bandOk || !bottomGapOk)
        {
            ok = false;
        }

        // 白色 Logo 不能被顶栏裁切：标题必须完整落在顶栏内、也在屏幕内。
        Control titleLabel = _hud.GetNode<Control>("SafeMargin/VBox/TopBar/TopVBox/TopRow/TitleLabel");
        bool titleInside = titleLabel.GlobalPosition.X >= topBar.GlobalPosition.X - 0.5f
            && titleLabel.GlobalPosition.Y >= topBar.GlobalPosition.Y - 0.5f
            && titleLabel.GlobalPosition.X + titleLabel.Size.X <= viewport.X + 0.5f
            && titleLabel.GlobalPosition.Y + titleLabel.Size.Y <= topBarBottom + 0.5f;
        if (!titleInside)
        {
            ok = false;
        }

        // 雨幕层必须在 UI 层下面，否则雨丝会盖住按钮和文字。
        var atmosphereLayer = GetNode<CanvasLayer>("Atmosphere");
        var uiLayer = GetNode<CanvasLayer>("UI");
        bool layersOk = atmosphereLayer.Layer < uiLayer.Layer;
        if (!layersOk)
        {
            ok = false;
        }

        // 仓库面板：Header + 两行格子必须落在固定 258 高的 PanelBody 内，
        // 新增的卖货按钮不能被顶出底栏，也不能把底栏撑高挤掉主画面。
        _hud.OpenWarehouse();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Control panelBody = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody");
        Control warehousePanel = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel");
        Control sellAllButton = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel/WarehouseHeader/SellAllButton");
        float panelBodyBottom = panelBody.GlobalPosition.Y + panelBody.Size.Y;
        float warehouseBottom = warehousePanel.GlobalPosition.Y + warehousePanel.Size.Y;
        bool warehouseFits = warehousePanel.Size.Y > 0f && warehouseBottom <= panelBodyBottom + 0.5f;
        bool sellButtonsInside = sellAllButton.Size.Y > 0f
            && sellAllButton.GlobalPosition.Y + sellAllButton.Size.Y <= actionBarBottom + 0.5f;
        if (!warehouseFits || !sellButtonsInside)
        {
            ok = false;
        }

        // 顶栏新增的菜单按钮不能被挤出顶栏；系统面板打开后必须完整落在竖屏内。
        Control menuButton = _hud.GetNode<Control>(
            "SafeMargin/VBox/TopBar/TopVBox/TopRow/MenuButton");
        bool menuInside = menuButton.Size.X > 0f
            && menuButton.GlobalPosition.Y >= topBar.GlobalPosition.Y - 0.5f
            && menuButton.GlobalPosition.Y + menuButton.Size.Y <= topBarBottom + 0.5f;
        _hud.OpenSystemPanel("槽位 1\n保存时间 2026-01-01 09:00\ntick 0 · 金币 0\nY1 M1 W1 09:00");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Control systemPanel = _hud.GetNode<Control>("SystemOverlay/SystemPanel");
        Rect2 systemRect = systemPanel.GetGlobalRect();
        bool systemInside = systemPanel.Visible
            && systemRect.Size.X > 0f
            && systemRect.Size.Y > 0f
            && systemRect.Position.X >= -0.5f
            && systemRect.Position.Y >= -0.5f
            && systemRect.End.X <= viewport.X + 0.5f
            && systemRect.End.Y <= viewport.Y + 0.5f;
        _hud.CloseSystemPanel();
        if (!menuInside || !systemInside)
        {
            ok = false;
        }

        float zoom = _cameraRig.CurrentZoom;
        float coveredWidth = _world.WorldRect.Size.X * zoom;
        float coveredHeight = _world.WorldRect.Size.Y * zoom;
        // FitCamera 在 HUD 上下各留 8px 呼吸空间，验收用同一口径。
        float availableHeight = viewport.Y - (bandTop + 8f) - (bandBottom + 8f);
        // cover：宽高都必须铺满可视区，任何一边露出空底色都算失败。
        bool cameraOk = zoom > 0f
            && coveredWidth >= viewport.X - 1f
            && coveredHeight >= availableHeight - 1f;
        if (!cameraOk)
        {
            ok = false;
        }

        report.AppendLine(
            "viewport=" + viewport.X.ToString("0") + "x" + viewport.Y.ToString("0")
            + " topBarBottom=" + topBarBottom.ToString("0.0")
            + " actionBarBottom=" + actionBarBottom.ToString("0.0")
            + " bandTop=" + bandTop.ToString("0.0")
            + " bandBottom=" + bandBottom.ToString("0.0"));
        report.AppendLine(
            "cameraZoom=" + zoom.ToString("0.###")
            + " covered=" + coveredWidth.ToString("0.0") + "x" + coveredHeight.ToString("0.0"));
        report.AppendLine(
            "bars_inside=" + barsInside + " band_ok=" + bandOk
            + " bottom_gap=" + bottomGap.ToString("0.0") + "/" + BottomBarMinGap.ToString("0")
            + " bottom_gap_ok=" + bottomGapOk + " camera_ok=" + cameraOk
            + " title_inside=" + titleInside + " layers_ok=" + layersOk
            + " warehouse_fits=" + warehouseFits + " sell_buttons_inside=" + sellButtonsInside
            + " menu_inside=" + menuInside + " system_inside=" + systemInside
            + " rain=" + atmosphereLayer.Layer + " ui=" + uiLayer.Layer);
        report.AppendLine("result=" + (ok ? "PASS" : "FAIL"));

        GD.Print(report.ToString());
        GetTree().Quit(ok ? 0 : 1);
    }

    private static string BuildFontCheckSample(ISimulation sim)
    {
        var sample = new StringBuilder();
        sample.Append("金币天气速度继续暂停地块空地可播种撂荒选择作物后点播种阶段已成熟水分预计单位约金浇水收获卖");
        sample.Append("卖出估值选中单价卖光仓库");
        sample.Append("没有这个内容目标不存在参数不对不够还差这不是可耕种的地块这块地在撂荒已经有作物了工人正在这块地上作业");
        sample.Append("这种作物不能播种当前季节不能种这种作物还没解锁这块地上没有作物还没成熟再等等这块地没有撂荒库存不够");
        sample.Append("这个速度档不可用操作失败错误码收获单位灾害清除了株挂机结算检测到系统时间回拨");
        sample.Append("仓库种子操作季节加工生产动物产出鸡蛋牛奶面粉当前选择");
        sample.Append("菜单保存读取关闭系统槽位保存时间暂无存档已读取");
        sample.Append("建筑动物加工开工喂食饥饿存栏饲料产出配方原料成品空闲进度");
        sample.Append("胡萝卜玉米南瓜番茄雨晴春夏秋冬");
        sample.Append("·×「」（）,./:;!?()");

        for (int i = 0; i < sim.Content.Crops.Count; i++)
        {
            sample.Append(sim.Content.Crops[i].Name);
        }

        for (int i = 0; i < sim.Content.Weathers.Count; i++)
        {
            sample.Append(sim.Content.Weathers[i].Name);
        }

        return sample.ToString();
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
