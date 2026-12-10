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
    private WorldRoot _world = null!;
    private CameraRig _cameraRig = null!;
    private WorldPicker _picker = null!;
    private WorldAtmosphere _atmosphere = null!;
    private WorldTint _tint = null!;
    private Hud _hud = null!;
    private Camera2D _camera = null!;
    private string _shotPath = string.Empty;
    private int _shotFramesLeft = -1;
    private string _demoMode = string.Empty;
    private bool _fontCheckRequested;

    public override void _Ready()
    {
        _simHost = GetNode<SimHost>("SimHost");
        _world = GetNode<WorldRoot>("World");
        _cameraRig = GetNode<CameraRig>("CameraRig");
        _camera = GetNode<Camera2D>("CameraRig/Camera2D");
        _picker = GetNode<WorldPicker>("Picker");
        _atmosphere = GetNode<WorldAtmosphere>("Atmosphere/Overlay");
        _tint = GetNode<WorldTint>("WorldTint");
        _hud = GetNode<Hud>("UI/Hud");

        if (!SimulationBootstrap.TryCreate(out _, out ISimulation? sim, out string error))
        {
            GD.PushError(error);
            GetTree().Quit(2);
            return;
        }

        _simHost.Bind(sim);
        _world.Bind(sim, _simHost);
        _atmosphere.Bind(sim);
        _tint.Bind(sim);
        _hud.Bind(_simHost, _world);
        _cameraRig.Bind(_world.WorldRect, WorldRoot.CellSize);
        _picker.Bind(_camera, WorldRoot.CellSize);

        ConnectSignals();
        RefreshInitialHud(sim);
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

        _picker.CellPicked += (x, y) =>
        {
            _cameraRig.SkipIntro();
            _world.SelectCell(x, y);
        };
        _picker.DragDelta += delta => _cameraRig.Pan(delta);
        _picker.ZoomAt += (position, factor) => _cameraRig.ZoomAt(position, factor);

        _world.PlotSelected += OnPlotSelected;
        _hud.ActionRequested += OnActionRequested;
        _hud.SellRequested += OnSellRequested;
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
        bool noticeQueued = _hud.NoticeQueueLength + 1 >= 3;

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

        // 推进到 20:00（dev 日历此时既入夜又下雨），验证夜晚 CanvasModulate 真的压成偏蓝。
        StepToHour(sim, 20);
        Color night = _tint.Color;
        bool nightTint = night.R <= 0.56f && night.G <= 0.63f && night.B >= 0.84f;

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
            && actionOpen;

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
            + "noticesAdded=" + noticesAdded + " queue=" + _hud.NoticeQueueLength + "\n"
            + "warehousePanel=" + warehouseOpen + " seedPanel=" + seedOpen + " actionPanel=" + actionOpen + "\n"
            + "warehouseSell: crop=tomato sold=" + soldUnits + " gold=" + soldGold
            + " expected=" + soldExpected + " sellOk=" + sellOk + "\n"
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
                    + "（支持 select / mature / warehouse / sold / seeds / nightrain）");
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
