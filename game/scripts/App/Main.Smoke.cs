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
#if DEBUG
using Funfun.Game.DevSim;
#endif

namespace Funfun.Game.App;

public partial class Main
{
    private void RunSmoke(ISimulation sim)
    {
        // 先备份用户存档；smoke 会真实写槽位验证往返，末尾恢复，避免污染本机 user://。
        System.Collections.Generic.Dictionary<string, string?> saveBackup =
            CaptureSaveSlotBackup();
        // 自测只验证终态：暂停/动效的专项断言在文件末尾单独覆盖。
        bool previousReducedMotion = UiMotion.ReducedMotion;
        UiMotion.ReducedMotion = true;
        _simHost.Realtime = false;
        // dev 新档从 09:00 开始：先验证首屏是白天，再推进到成熟与夜晚。
        int startHour = sim.Date.Hour;
        bool startDaytime = startHour == 9 && _tint.Color.R > 0.9f;

        // 图鉴内容与「新档 0 条已发现」必须在任何推进前检查。
        int bibleContentCount = sim.Content.Bibles.Count;
        bool bibleContentOk = bibleContentCount == 7;
        int bibleCropEntries = 0;
        for (int i = 0; i < bibleContentCount; i++)
        {
            BibleDef definition = sim.Content.Bibles[i];
            if (definition.Kind == "crop")
            {
                bibleCropEntries++;
                bibleContentOk &= sim.Content.Crops.TryGet(definition.Target, out CropDef? crop, out _)
                    && crop is not null
                    && crop.Plantable;
            }
            else if (definition.Kind == "product")
            {
                bibleContentOk &= sim.Content.Crops.TryGetHandle(definition.Target, out _);
            }
            else
            {
                bibleContentOk = false;
            }
        }

        bibleContentOk &= bibleCropEntries == 4;
        bool bibleNewGameEmpty = CountDiscoveredBibles(sim) == 0;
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

        // 第 54 批：草地四变体、道路四向过渡、耕地四边过渡都必须被实际用到。
        int grassVariantsUsed = _world.GrassVariantsUsed;
        int roadMaskCoverage = _world.RoadMaskCoverage;
        int farmlandMaskCoverage = _world.FarmlandMaskCoverage;
        bool terrainMixOk = grassVariantsUsed == 0b1111
            && (roadMaskCoverage & 0b1111) == 0b1111
            && (farmlandMaskCoverage & 0b1111) == 0b1111;
        // 树冠/建筑/采集树三层遮挡探针：每层都要能进入淡出目标。
        int occlusionLayers = _world.DebugProbeOcclusion();
        bool occlusionOk = occlusionLayers == 0b111;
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

        // 图鉴闭环：收获自动登记 → 再次收获累计 → 工厂产出登记 → 手动命令 → 存档往返。
        bool bibleHarvestOk = false;
        bool bibleRepeatOk = false;
        bool bibleProduceOk = false;
        bool bibleAutoCountOk = false;
        bool bibleCommandOk = false;
        bool bibleFailuresOk = false;
        bool bibleSaveOk = false;
        int bibleRowCount = _hud.BibleRowCount;
        int bibleEggCount = -1;
        int bibleMilkCount = -1;
        int bibleFlourCount = -1;
        int bibleUnknownCode = 0;
        int bibleZeroCode = 0;
        int bibleFirstError = 0;
        int bibleSecondError = 0;
        int bibleStage = -1;
        long bibleProgress = -1;
        bool bibleMature = false;
        bool biblePlant1 = false;
        bool biblePlant2 = false;
        int bibleFirstEvents = 0;
        int bibleRepeatEvents = 0;
        int bibleCornEvents = 0;
        bool bibleFirstFlag = false;
        bool bibleRepeatFlag = true;
        bool bibleCornFlag = false;
        int bibleFirstCount = 0;
        int bibleRepeatCount = 0;
        int bibleCornCount = 0;
        int carrotBibleHandle = -1;
        int cornBibleHandle = -1;
        int eggBibleHandle = -1;
        int milkBibleHandle = -1;
        int flourBibleHandle = -1;
        if (sim.Content.Bibles.TryGet("carrot", out _, out carrotBibleHandle)
            && sim.Content.Bibles.TryGet("corn", out _, out cornBibleHandle)
            && sim.Content.Bibles.TryGet("egg", out _, out eggBibleHandle)
            && sim.Content.Bibles.TryGet("milk", out _, out milkBibleHandle)
            && sim.Content.Bibles.TryGet("flour", out _, out flourBibleHandle))
        {
            // 开局 600 tick 内 3 只鸡、2 头牛各产出一次：每次事件记 1 次，不乘 YieldUnits。
            bibleEggCount = TryReadBible(sim, eggBibleHandle, out BibleEntry eggEntry) ? eggEntry.Count : -1;
            bibleMilkCount = TryReadBible(sim, milkBibleHandle, out BibleEntry milkEntry) ? milkEntry.Count : -1;
            bibleAutoCountOk = bibleEggCount == 3 && bibleMilkCount == 2;

            int plotValue = FindEmptyPlotValue(sim);
            biblePlant1 = plotValue != 0
                && sim.Execute(new PlantCrop(new EntityId(plotValue), "carrot")).IsSuccess;
            // 4 个阶段各需约 151 tick（整数进度），650 留出余量，确保真的成熟。
            _simHost.StepTicks(650);
            if (sim.World.TryGet(new EntityId(plotValue), out Crop growCrop))
            {
                bibleStage = growCrop.Stage;
                bibleProgress = growCrop.StageProgress;
                bibleMature = growCrop.Mature;
            }

            SimHost.BibleDiscoveredEventHandler onFirstHarvest = (handle, firstTime, count) =>
            {
                if (handle == carrotBibleHandle)
                {
                    bibleFirstEvents++;
                    bibleFirstFlag = firstTime;
                    bibleFirstCount = count;
                }
            };
            _simHost.BibleDiscovered += onFirstHarvest;
            CommandResult firstHarvest = sim.Execute(new HarvestPlot(new EntityId(plotValue)));
            bibleFirstError = (int)firstHarvest.Error;
            _simHost.StepTicks(0);
            _simHost.BibleDiscovered -= onFirstHarvest;

            bool carrotFound = TryReadBible(sim, carrotBibleHandle, out BibleEntry carrotEntry);
            bibleHarvestOk = biblePlant1
                && firstHarvest.IsSuccess
                && bibleFirstEvents == 1
                && bibleFirstFlag
                && bibleFirstCount == 1
                && carrotFound
                && carrotEntry.Discovered
                && carrotEntry.Count == 1;

            biblePlant2 = plotValue != 0
                && sim.Execute(new PlantCrop(new EntityId(plotValue), "carrot")).IsSuccess;
            _simHost.StepTicks(650);

            SimHost.BibleDiscoveredEventHandler onRepeatHarvest = (handle, firstTime, count) =>
            {
                if (handle == carrotBibleHandle)
                {
                    bibleRepeatEvents++;
                    bibleRepeatFlag = firstTime;
                    bibleRepeatCount = count;
                }
            };
            _simHost.BibleDiscovered += onRepeatHarvest;
            CommandResult secondHarvest = sim.Execute(new HarvestPlot(new EntityId(plotValue)));
            bibleSecondError = (int)secondHarvest.Error;
            _simHost.StepTicks(0);
            _simHost.BibleDiscovered -= onRepeatHarvest;

            carrotFound = TryReadBible(sim, carrotBibleHandle, out carrotEntry);
            bibleRepeatOk = biblePlant2
                && secondHarvest.IsSuccess
                && bibleRepeatEvents == 1
                && !bibleRepeatFlag
                && bibleRepeatCount == 2
                && carrotFound
                && carrotEntry.Count == 2;

            // 工厂产出走独立新档的真实 StartFactoryJob → FactoryJobCompleted：
            // 主实例的玉米要留给后面的委托交付断言，不能在这里消耗。
            if (_factory is not null && _content is not null)
            {
                ISimulation mill = _factory.CreateNew(
                    _content,
                    new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
                bool factoryStarted = mill.Execute(new StartFactoryJob("mill_flour")).IsSuccess;
                mill.Step(240);
                bool factoryEventOk = false;
                IReadOnlyList<ISimEvent> millEvents = mill.DrainEvents();
                for (int i = 0; i < millEvents.Count; i++)
                {
                    if (millEvents[i] is Funfun.Sim.Events.BibleDiscovered discovered
                        && discovered.BibleHandle == flourBibleHandle
                        && discovered.FirstTime
                        && discovered.Count == 1)
                    {
                        factoryEventOk = true;
                    }
                }

                bool flourFound = TryReadBible(mill, flourBibleHandle, out BibleEntry flourEntry);
                bibleFlourCount = flourFound ? flourEntry.Count : -1;
                bibleProduceOk = factoryStarted
                    && factoryEventOk
                    && bibleFlourCount == 1
                    && flourEntry.Discovered;
            }

            CommandResult bibleUnknown = sim.Validate(new DiscoverBibleEntry("no_such_bible"));
            bibleUnknownCode = (int)bibleUnknown.Error;
            CommandResult bibleZero = sim.Validate(new DiscoverBibleEntry("carrot", 0));
            bibleZeroCode = (int)bibleZero.Error;
            bibleFailuresOk = !bibleUnknown.IsSuccess
                && bibleUnknown.Error == CommandError.UnknownContent
                && !bibleZero.IsSuccess
                && bibleZero.Error == CommandError.InvalidArgument;

            SimHost.BibleDiscoveredEventHandler onCommand = (handle, firstTime, count) =>
            {
                if (handle == cornBibleHandle)
                {
                    bibleCornEvents++;
                    bibleCornFlag = firstTime;
                    bibleCornCount = count;
                }
            };
            _simHost.BibleDiscovered += onCommand;
            CommandResult discoverCorn = sim.Execute(new DiscoverBibleEntry("corn", 2));
            _simHost.StepTicks(0);
            _simHost.BibleDiscovered -= onCommand;
            bool cornFound = TryReadBible(sim, cornBibleHandle, out BibleEntry cornEntry);
            bibleCommandOk = discoverCorn.IsSuccess
                && discoverCorn.Amount == 0
                && discoverCorn.Entity.Value != 0
                && bibleCornEvents == 1
                && bibleCornFlag
                && bibleCornCount == 2
                && cornFound
                && cornEntry.Discovered
                && cornEntry.Count == 2;

            if (_factory is not null && _content is not null)
            {
                SimulationLoadResult loadedBible = _factory.Load(
                    _content,
                    sim.Save(),
                    DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                if (loadedBible.IsSuccess && loadedBible.Simulation is not null)
                {
                    ISimulation copy = loadedBible.Simulation;
                    bool countsMatch = true;
                    for (int handle = 0; handle < bibleContentCount; handle++)
                    {
                        bool inMemory = TryReadBible(sim, handle, out BibleEntry memoryEntry);
                        bool inCopy = TryReadBible(copy, handle, out BibleEntry copyEntry);
                        countsMatch &= inMemory
                            && inCopy
                            && memoryEntry.Discovered == copyEntry.Discovered
                            && memoryEntry.Count == copyEntry.Count;
                    }

                    bibleSaveOk = countsMatch
                        && CountDiscoveredBibles(copy) == CountDiscoveredBibles(sim);
                }
            }
        }

        // —— 第 42 批：图鉴条目详情浮层（只读 Content.Bibles/Crops/World，不改世界）——
        bool bibleDetailOk = false;
        bool bibleDetailButtonCloseOk = false;
        bool bibleDetailBackdropCloseOk = false;
        bool bibleDetailEscCloseOk = false;
        bool bibleDetailDisabledOk = false;
        bool bibleDetailProductOk = false;
        int bibleDetailUndiscovered = -1;
        int bibleDetailRows = 0;
        string bibleDetailTitle = string.Empty;
        string bibleDetailKind = string.Empty;
        string bibleDetailCount = string.Empty;
        {
            ISimulation detailBibleSim = _simHost.Simulation;
            _hud.OpenBible();
            if (carrotBibleHandle >= 0
                && detailBibleSim.Content.Bibles.Contains(carrotBibleHandle)
                && detailBibleSim.Content.Crops.TryGet("carrot", out CropDef? carrotCrop, out _)
                && carrotCrop is not null
                && TryReadBible(detailBibleSim, carrotBibleHandle, out BibleEntry carrotDetailEntry))
            {
                BibleDef bibleCarrotDefinition = detailBibleSim.Content.Bibles[carrotBibleHandle];
                int ticksPerDay = Math.Max(1, detailBibleSim.Calendar.TicksPerDay);
                int ticksPerHour = Math.Max(1, detailBibleSim.Calendar.TicksPerHour);
                long growDays = carrotCrop.GrowTicks / ticksPerDay;
                long growHours = carrotCrop.GrowTicks % ticksPerDay / ticksPerHour;

                _hud.OpenBibleDetail(carrotBibleHandle);
                bibleDetailRows = _hud.BibleDetailRowCount;
                bibleDetailTitle = _hud.BibleDetailTitle;
                bibleDetailKind = _hud.BibleDetailKind;
                bibleDetailCount = _hud.BibleDetailCount;
                string bibleDetailBody = string.Empty;
                for (int i = 0; i < bibleDetailRows; i++)
                {
                    bibleDetailBody += _hud.BibleDetailRowText(i) + "\n";
                }

                bibleDetailOk = _hud.BibleDetailOpen
                    && bibleDetailTitle == bibleCarrotDefinition.Name
                    && bibleDetailKind == "作物"
                    && bibleDetailCount == "累计发现：" + carrotDetailEntry.Count + " 次"
                    && bibleDetailRows == 8
                    && _hud.BibleDetailRowText(0) == "关联：" + carrotCrop.Name
                    && bibleDetailBody.Contains("可播种：是")
                    && bibleDetailBody.Contains(
                        "生长时长：" + growDays + " 天 " + growHours + " 小时")
                    && bibleDetailBody.Contains("每次产出：" + carrotCrop.YieldUnits + " 单位")
                    && bibleDetailBody.Contains("可收获次数：" + carrotCrop.MaxHarvests)
                    && bibleDetailBody.Contains("每单位售价：" + carrotCrop.SellPrice + " 金")
                    && bibleDetailBody.Contains("种子成本：" + carrotCrop.SeedCost + " 金")
                    && bibleDetailBody.Contains(
                        "适宜水分：" + carrotCrop.WaterRangeMin + "–" + carrotCrop.WaterRangeMax);
            }

            // 三路关闭各断言一次；关闭后图鉴面板必须仍开着。
            _hud.PressBibleDetailClose();
            bibleDetailButtonCloseOk = !_hud.BibleDetailOpen && _hud.BibleOpen;
            _hud.OpenBibleDetail(carrotBibleHandle);
            _hud.PressBibleDetailBackdrop();
            bibleDetailBackdropCloseOk = !_hud.BibleDetailOpen && _hud.BibleOpen;
            // 开场剧情是更高层模态，Esc 会先关它；这里先收起，单测图鉴详情的 Esc 链路。
            _hud.CloseStory();
            _hud.OpenBibleDetail(carrotBibleHandle);
            _hud._UnhandledInput(new InputEventKey { Keycode = Key.Escape, Pressed = true });
            bibleDetailEscCloseOk = !_hud.BibleDetailOpen
                && _hud.BibleOpen
                && !_hud.StoryPanelOpen;

            // 未发现条目：按钮禁用且 Open 无效果。
            int undiscoveredBibleHandle = -1;
            for (int handle = 0; handle < detailBibleSim.Content.Bibles.Count; handle++)
            {
                if (TryReadBible(detailBibleSim, handle, out BibleEntry entry)
                    && !entry.Discovered)
                {
                    undiscoveredBibleHandle = handle;
                    bibleDetailUndiscovered = handle;
                    break;
                }
            }

            if (undiscoveredBibleHandle >= 0)
            {
                bool detailDisabled = _hud.BibleDetailButtonDisabled(undiscoveredBibleHandle);
                _hud.OpenBibleDetail(undiscoveredBibleHandle);
                bibleDetailDisabledOk = detailDisabled && !_hud.BibleDetailOpen;
            }

            // 非作物条目：只显示类别与「暂无更多资料」，不编数值。
            if (eggBibleHandle >= 0
                && detailBibleSim.Content.Bibles.Contains(eggBibleHandle)
                && TryReadBible(detailBibleSim, eggBibleHandle, out BibleEntry eggDetailEntry)
                && eggDetailEntry.Discovered)
            {
                _hud.OpenBibleDetail(eggBibleHandle);
                bibleDetailProductOk = _hud.BibleDetailOpen
                    && _hud.BibleDetailKind == detailBibleSim.Content.Bibles[eggBibleHandle].Kind
                    && _hud.BibleDetailRowCount == 1
                    && _hud.BibleDetailRowText(0) == "暂无更多资料";
                _hud.PressBibleDetailClose();
            }

            _hud.CloseBible();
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

        // 仓库卖货：选中番茄 → 滑条设 N → 点「卖出」→ 再卖余量；
        // 库存与金币差额必须和 Rules 的预估一致，证明表现层没有自己算价格、
        // 也没有绕开 SellCrop 改库存。
        bool sellOk = false;
        bool quantityOk = false;
        int soldUnits = 0;
        int quantitySold = 0;
        int quantityChosen = 0;
        string quantityText = string.Empty;
        long soldGold = 0;
        long soldExpected = 0;
        if (sim.Content.Crops.TryGetHandle("tomato", out int tomatoHandle)
            && sim.World.TryFirst<Wallet>(out EntityId walletEntity))
        {
            long goldBefore = sim.World.Get<Wallet>(walletEntity).Gold;
            int stockBefore = sim.Rules.Inventory.CountUnits(tomatoHandle);
            _hud.SelectWarehouseCrop("tomato");
            bool selectedOk = _hud.SelectedWarehouseCropId == "tomato";

            // 预设按钮：10 超过库存时钳到库存，「全部」等于库存，「1」回 1。
            _hud.PressWarehouseQuantityTen();
            bool tenClampOk = _hud.SelectedWarehouseQuantity == Mathf.Min(10, stockBefore);
            _hud.PressWarehouseQuantityAll();
            bool allPresetOk = _hud.SelectedWarehouseQuantity == stockBefore;
            _hud.PressWarehouseQuantityOne();
            bool onePresetOk = _hud.SelectedWarehouseQuantity == 1;

            quantityChosen = Mathf.Min(3, stockBefore);
            _hud.SetWarehouseQuantity(quantityChosen);
            quantityText = _hud.WarehouseQuantityText;
            bool quantitySetOk = _hud.SelectedWarehouseQuantity == quantityChosen
                && quantityText == "×" + quantityChosen;
            long priceQuantity = sim.Rules.Price.SellValue(tomatoHandle, quantityChosen);
            _hud.PressWarehouseSell();
            int stockAfterQuantity = sim.Rules.Inventory.CountUnits(tomatoHandle);
            long goldAfterQuantity = sim.World.Get<Wallet>(walletEntity).Gold;
            quantitySold = stockBefore - stockAfterQuantity;
            quantityOk = selectedOk
                && tenClampOk
                && allPresetOk
                && onePresetOk
                && quantitySetOk
                && stockBefore > 0
                && quantitySold == quantityChosen
                && goldAfterQuantity - goldBefore == priceQuantity;

            long priceRest = sim.Rules.Price.SellValue(tomatoHandle, stockAfterQuantity);
            if (stockAfterQuantity > 0)
            {
                _hud.SellSelected(stockAfterQuantity);
            }

            int stockAfter = sim.Rules.Inventory.CountUnits(tomatoHandle);
            long goldAfter = sim.World.Get<Wallet>(walletEntity).Gold;
            soldUnits = stockBefore - stockAfter;
            soldGold = goldAfter - goldBefore;
            soldExpected = priceQuantity + (stockAfterQuantity > 0 ? priceRest : 0);
            sellOk = selectedOk
                && stockBefore > 0
                && stockAfter == 0
                && soldUnits == stockBefore
                && soldGold == soldExpected
                && _hud.SelectedWarehouseCropId == "tomato";
        }

        // —— 天气/季节详情（第 37 批）——
        // 浮层展示必须与 Calendar/WeatherWeeks/WeatherState 逐项一致；
        // 只读内容与规则，不改天气状态。
        bool weatherEntryClickable = _hud.WeatherEntryClickable;
        _hud.PressWeatherEntry();
        bool weatherOpen = _hud.WeatherDetailOpen;
        GameDate weatherDate = sim.Date;
        IReadOnlyList<SeasonDef> weatherSeasons = sim.Content.Calendar.Seasons;
        string seasonExpected = weatherDate.SeasonIndex >= 0
            && weatherDate.SeasonIndex < weatherSeasons.Count
            ? weatherSeasons[weatherDate.SeasonIndex].Name
            : "--";
        string weatherSeasonText = _hud.WeatherSeasonText;
        string weatherWeekText = _hud.WeatherThisWeekText;
        string weatherNextText = _hud.WeatherNextWeekText;

        string currentWeatherName = "未知";
        if (sim.World.TryFirst<WeatherState>(out EntityId weatherEntity))
        {
            int weatherHandle = sim.World.Get<WeatherState>(weatherEntity).WeatherHandle;
            if (weatherHandle >= 0 && sim.Content.Weathers.Contains(weatherHandle))
            {
                WeatherDef weatherDefinition = sim.Content.Weathers[weatherHandle];
                currentWeatherName = string.IsNullOrEmpty(weatherDefinition.Name)
                    ? weatherDefinition.Id
                    : weatherDefinition.Name;
            }
        }

        bool weatherWeekOk;
        if (sim.Content.TryGetWeatherWeek(
                weatherDate.Month,
                weatherDate.WeekOfMonth,
                out WeatherWeekDef? currentWeek)
            && currentWeek is not null)
        {
            string weekName = string.IsNullOrEmpty(currentWeek.Name)
                ? currentWeek.Weather
                : currentWeek.Name;
            weatherWeekOk = weatherWeekText.Contains(weekName, StringComparison.Ordinal)
                && (!currentWeek.Disaster
                    || weatherWeekText.Contains("灾害周", StringComparison.Ordinal));
        }
        else
        {
            weatherWeekOk = weatherWeekText.Contains("本周天气", StringComparison.Ordinal)
                && weatherWeekText.Contains(currentWeatherName, StringComparison.Ordinal);
        }

        int nextMonth = weatherDate.Month;
        int nextWeek = weatherDate.WeekOfMonth + 1;
        if (nextWeek >= sim.Rules.Calendar.WeeksPerMonth)
        {
            nextWeek = 0;
            nextMonth = (nextMonth + 1) % sim.Rules.Calendar.MonthsPerYear;
        }

        bool weatherNextOk;
        if (sim.Content.TryGetWeatherWeek(nextMonth, nextWeek, out WeatherWeekDef? nextDef)
            && nextDef is not null)
        {
            string nextName = string.IsNullOrEmpty(nextDef.Name) ? nextDef.Weather : nextDef.Name;
            weatherNextOk = weatherNextText.Contains("下周", StringComparison.Ordinal)
                && weatherNextText.Contains(nextName, StringComparison.Ordinal);
        }
        else if (sim.Content.Calendar.HourlyWeather.Count == 0)
        {
            weatherNextOk = weatherNextText.Contains("未配置", StringComparison.Ordinal);
        }
        else
        {
            weatherNextOk = weatherNextText.Contains("下周", StringComparison.Ordinal);
            var expectedWeatherNames = new HashSet<string>();
            for (int hour = 0; hour < sim.Content.Calendar.HourlyWeather.Count; hour++)
            {
                string id = sim.Content.Calendar.HourlyWeather[hour];
                expectedWeatherNames.Add(
                    sim.Content.Weathers.TryGet(id, out WeatherDef? hourlyDef, out _)
                        && hourlyDef is not null
                        && !string.IsNullOrEmpty(hourlyDef.Name)
                        ? hourlyDef.Name
                        : id);
            }

            foreach (string name in expectedWeatherNames)
            {
                weatherNextOk &= weatherNextText.Contains(name, StringComparison.Ordinal);
            }
        }

        int expectedSeasonCrops = 0;
        bool weatherCropsOk = true;
        for (int handle = 0; handle < sim.Content.Crops.Count; handle++)
        {
            if (!sim.Rules.Crops.IsPlantable(handle, weatherDate.SeasonIndex))
            {
                continue;
            }

            weatherCropsOk &= expectedSeasonCrops < _hud.WeatherCropCount
                && _hud.WeatherCropText(expectedSeasonCrops)
                    .Contains(sim.Content.Crops[handle].Name, StringComparison.Ordinal);
            expectedSeasonCrops++;
        }

        weatherCropsOk &= _hud.WeatherCropCount == expectedSeasonCrops
            && expectedSeasonCrops > 0;
        bool weatherSeasonOk = weatherSeasonText.Contains(seasonExpected, StringComparison.Ordinal);
        _hud.PressWeatherEntry();
        bool weatherClosed = !_hud.WeatherDetailOpen;
        _hud.OpenWeatherDetail();
        bool weatherApiOpen = _hud.WeatherDetailOpen;
        _hud.CloseWeatherDetail();
        bool weatherAllOk = weatherEntryClickable
            && weatherOpen
            && weatherSeasonOk
            && weatherWeekOk
            && weatherNextOk
            && weatherCropsOk
            && weatherClosed
            && weatherApiOpen
            && !_hud.WeatherDetailOpen;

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

        // 商店闭环：真实 BuyAnimal 命令走 Validate → Execute → AnimalBought；
        // 同时断言金币差额、实体数、已养数、世界节点与存档往返，失败分支逐项验证。
        bool shopBuyOk = false;
        bool shopSaveOk = false;
        bool shopUnknownOk = false;
        bool shopGoldOk = false;
        bool shopFullOk = false;
        long shopCost = 0;
        int shopAnimalsBefore = 0;
        int shopAnimalsAfter = 0;
        int shopEventCount = 0;
        int shopUnknownCode = 0;
        int shopFullCode = 0;
        ISimulation active = _simHost.Simulation;
        if (active.Content.Animals.TryGet("chicken", out AnimalDef? chickenDef, out int chickenHandle)
            && chickenDef is not null)
        {
            shopCost = chickenDef.BuyCost;
            shopAnimalsBefore = active.World.Count<Animal>();
            int chickenBefore = active.Rules.Production.AnimalCount(chickenHandle);
            long goldBefore = GoldOf(active);
            int nodesBefore = _world.AnimalCount;

            SimHost.AnimalBoughtEventHandler onBought = (animalValue, animalHandle) =>
            {
                if (animalHandle == chickenHandle)
                {
                    shopEventCount++;
                }
            };
            _simHost.AnimalBought += onBought;
            bool bought = _simHost.TryBuyAnimal("chicken");
            _simHost.AnimalBought -= onBought;

            shopAnimalsAfter = active.World.Count<Animal>();
            long goldAfter = GoldOf(active);
            shopBuyOk = bought
                && shopEventCount == 1
                && shopAnimalsAfter == shopAnimalsBefore + 1
                && goldBefore - goldAfter == shopCost
                && active.Rules.Production.AnimalCount(chickenHandle) == chickenBefore + 1
                && _world.AnimalCount == nodesBefore + 1;

            if (shopBuyOk && _factory is not null && _content is not null)
            {
                SimulationLoadResult loadedShop = _factory.Load(
                    _content,
                    active.Save(),
                    DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                shopSaveOk = loadedShop.IsSuccess
                    && loadedShop.Simulation is not null
                    && loadedShop.Simulation.World.Count<Animal>() == shopAnimalsAfter
                    && loadedShop.Simulation.Rules.Production.AnimalCount(chickenHandle) == chickenBefore + 1;
            }

            CommandResult unknown = active.Validate(new BuyAnimal("no_such_animal"));
            shopUnknownCode = (int)unknown.Error;
            shopUnknownOk = !unknown.IsSuccess && unknown.Error == CommandError.UnknownContent;

            // dev 的 GrantGold 支持负值：先把金币清零，再验证金币不足与缺口数值。
            long current = GoldOf(active);
            if (current > 0)
            {
                active.Execute(new GrantGold(-current));
                active.DrainEvents();
            }

            CommandResult poor = active.Validate(new BuyAnimal("chicken"));
            shopGoldOk = !poor.IsSuccess
                && poor.Error == CommandError.InsufficientGold
                && poor.Required == shopCost;

            // 补足金币后把畜栏买满，直到 Validate 返回 NoFreeCell。
            active.Execute(new GrantGold(1000000));
            CommandResult full = active.Validate(new BuyAnimal("chicken"));
            int guard = 0;
            while (full.IsSuccess && guard < 64)
            {
                active.Execute(new BuyAnimal("chicken"));
                guard++;
                full = active.Validate(new BuyAnimal("chicken"));
            }

            active.DrainEvents();
            shopFullCode = (int)full.Error;
            shopFullOk = !full.IsSuccess && full.Error == CommandError.NoFreeCell;
        }

        // 委托闭环：真实 AcceptRequest / DeliverRequestAll 命令走 Validate → Execute → 事件；
        // 断言库存差额、金币奖励、进度、重复接单、未接交付与存档往返，失败分支逐项验证。
        bool requestAcceptOk = false;
        bool requestDeliverOk = false;
        bool requestRewardOk = false;
        bool requestRetryOk = false;
        bool requestUnknownOk = false;
        bool requestNotAcceptedOk = false;
        bool requestSaveOk = false;
        int requestAcceptedEvents = 0;
        int requestCompletedEvents = 0;
        int requestMonths = 0;
        int requestProgressBefore = -1;
        int requestProgressAfter = -1;
        int requestCarrotBefore = 0;
        int requestCarrotAfter = 0;
        int requestCornBefore = 0;
        int requestCornAfter = 0;
        int requestAcceptRetryCode = 0;
        int requestUnknownCode = 0;
        int requestNotAcceptedCode = 0;
        bool requestOneValidateOk = false;
        bool requestOnePartialOk = false;
        bool requestOneStockShortOk = false;
        bool requestOneCompleteOk = false;
        bool requestOneHudOk = false;
        long requestOneShortRequired = -1;
        int requestOneCompletedEvents = 0;
        string requestOneDetail = string.Empty;
        long requestGoldBefore = 0;
        long requestGoldAfter = 0;
        long requestGoldDelta = 0;
        long requestReward = 0;
        if (active.Content.Requests.TryGet("carrot_order", out RequestDef? carrotRequest, out int carrotRequestHandle)
            && carrotRequest is not null
            && active.Content.Crops.TryGetHandle("carrot", out int carrotHandle)
            && active.Content.Crops.TryGetHandle("corn", out int cornHandle))
        {
            requestGoldBefore = GoldOf(active);
            requestCarrotBefore = active.Rules.Inventory.CountUnits(carrotHandle);
            requestCornBefore = active.Rules.Inventory.CountUnits(cornHandle);
            requestProgressBefore = active.Rules.Economy.RequestProgressPercent(carrotRequestHandle);
            bool requestCompletedBefore = active.Rules.Economy.IsRequestCompleted(carrotRequestHandle);

            SimHost.RequestAcceptedEventHandler onAccepted = (requestHandle, deadlineTick) =>
            {
                if (requestHandle == carrotRequestHandle)
                {
                    requestAcceptedEvents++;
                }
            };
            _simHost.RequestAccepted += onAccepted;
            CommandResult acceptResult = active.Execute(new AcceptRequest("carrot_order"));
            _simHost.StepTicks(0);
            _simHost.RequestAccepted -= onAccepted;
            requestMonths = active.Rules.Economy.RequestRemainingMonths(carrotRequestHandle);

            CommandResult retry = active.Validate(new AcceptRequest("carrot_order"));
            requestAcceptRetryCode = (int)retry.Error;
            requestRetryOk = !retry.IsSuccess && retry.Error == CommandError.RequestNotAvailable;
            requestAcceptOk = acceptResult.IsSuccess
                && requestAcceptedEvents == 1
                && requestProgressBefore == 0
                && !requestCompletedBefore
                && requestMonths >= 1
                && requestRetryOk;

            // 面板需求行：接受后「交 1」可用性与 Validate 一致，文案取 Rules 的剩余量。
            _hud.OpenRequests();
            int expectedCropRows = 0;
            for (int i = 0; i < active.Content.Requests.Count; i++)
            {
                expectedCropRows += active.Content.Requests[i].Requirements.Count;
            }

            bool hudRowsOk = _hud.RequestCropRowCount == expectedCropRows;
            bool hudEnabledOk =
                _hud.RequestHandInEnabled("carrot_order", "carrot")
                    == active.Validate(new DeliverRequest("carrot_order", "carrot", 1)).IsSuccess
                && _hud.RequestHandInText("carrot_order", "carrot") == "胡萝卜 0/6";

            SimHost.RequestCompletedEventHandler onCompleted = (requestHandle, rewardGold) =>
            {
                if (requestHandle == carrotRequestHandle)
                {
                    requestCompletedEvents++;
                    requestReward = rewardGold;
                }
            };
            _simHost.RequestCompleted += onCompleted;
            CommandResult deliverResult = active.Execute(new DeliverRequestAll("carrot_order"));
            _simHost.StepTicks(0);
            _simHost.RequestCompleted -= onCompleted;
            requestGoldDelta = deliverResult.GoldDelta;
            requestGoldAfter = GoldOf(active);
            requestCarrotAfter = active.Rules.Inventory.CountUnits(carrotHandle);
            requestCornAfter = active.Rules.Inventory.CountUnits(cornHandle);
            requestProgressAfter = active.Rules.Economy.RequestProgressPercent(carrotRequestHandle);
            bool completedAfter = active.Rules.Economy.IsRequestCompleted(carrotRequestHandle);

            requestDeliverOk = deliverResult.IsSuccess
                && requestCompletedEvents == 1
                && requestCarrotBefore - requestCarrotAfter == 6
                && requestCornBefore - requestCornAfter == 4
                && completedAfter
                && requestProgressAfter == 100;
            requestRewardOk = requestGoldDelta == carrotRequest.RewardGold
                && requestReward == carrotRequest.RewardGold
                && requestGoldAfter - requestGoldBefore == carrotRequest.RewardGold;
            requestUnknownCode = (int)active.Validate(new AcceptRequest("no_such_request")).Error;
            requestUnknownOk = requestUnknownCode == (int)CommandError.UnknownContent;
            requestNotAcceptedCode = (int)active.Validate(new DeliverRequestAll("harvest_fair")).Error;
            requestNotAcceptedOk = requestNotAcceptedCode == (int)CommandError.RequestNotAccepted;

            // 交齐后两行「交 1」必须自动 disabled；关面板再开也不泄漏上一帧的可用态。
            bool hudDisabledOk = !_hud.RequestHandInEnabled("carrot_order", "carrot")
                && !_hud.RequestHandInEnabled("carrot_order", "corn")
                && _hud.RequestHandInText("carrot_order", "carrot") == "胡萝卜 6/6"
                && _hud.RequestHandInText("carrot_order", "corn") == "玉米 4/4";
            _hud.CloseRequests();
            bool hudClosedOk = !_hud.RequestPanelShown;
            _hud.OpenRequests();
            bool hudReopenOk = !_hud.RequestHandInEnabled("carrot_order", "carrot");
            _hud.CloseRequests();
            requestOneHudOk = hudRowsOk && hudEnabledOk && hudDisabledOk && hudClosedOk && hudReopenOk;
            requestOneDetail = "rows=" + _hud.RequestCropRowCount + "/" + expectedCropRows
                + " enabled=" + hudEnabledOk + " disabled=" + hudDisabledOk
                + " closed=" + hudClosedOk + " reopen=" + hudReopenOk;

            if (_factory is not null && _content is not null)
            {
                long goldBeforeSave = GoldOf(active);
                SimulationLoadResult loadedRequest = _factory.Load(
                    _content,
                    active.Save(),
                    DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                if (loadedRequest.IsSuccess && loadedRequest.Simulation is not null)
                {
                    ISimulation copy = loadedRequest.Simulation;
                    requestSaveOk = copy.Rules.Economy.IsRequestCompleted(carrotRequestHandle)
                        && copy.Validate(new AcceptRequest("harvest_fair")).IsSuccess
                        && GoldOf(copy) == goldBeforeSave;
                }
            }
        }

        // 委托单项交付（第 19 批）：独立新档走真实 DeliverRequest，避免消耗主实例库存，
        // 保持上面的「一键交齐 6 胡萝卜 + 4 玉米」奖励断言原样成立。
        if (_factory is not null && _content is not null
            && active.Content.Crops.TryGetHandle("carrot", out int carrotOneHandle)
            && active.Content.Crops.TryGetHandle("corn", out int cornOneHandle)
            && active.Content.Requests.TryGet("carrot_order", out RequestDef? oneRequest, out int oneHandle)
            && oneRequest is not null)
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            ISimulation one = _factory.CreateNew(_content, new NewGameOptions(now));
            bool unacceptedOk = one.Validate(new DeliverRequest("harvest_fair", "corn", 1)).Error
                == CommandError.RequestNotAccepted;
            one.Execute(new AcceptRequest("carrot_order"));
            one.DrainEvents();
            bool cropNotRequestedOk = one.Validate(new DeliverRequest("carrot_order", "pumpkin", 1)).Error
                == CommandError.CropNotRequested;

            int carrotBeforeOne = one.Rules.Inventory.CountUnits(carrotOneHandle);
            int cornBeforeOne = one.Rules.Inventory.CountUnits(cornOneHandle);
            int remainingBeforeOne = one.Rules.Economy.RequestRemaining(oneHandle, carrotOneHandle);

            CommandResult partial = one.Execute(new DeliverRequest("carrot_order", "carrot", 3));
            IReadOnlyList<ISimEvent> partialEvents = one.DrainEvents();
            int partialCompleted = 0;
            for (int i = 0; i < partialEvents.Count; i++)
            {
                if (partialEvents[i] is Funfun.Sim.Events.RequestCompleted)
                {
                    partialCompleted++;
                }
            }

            requestOnePartialOk = partial.IsSuccess
                && partial.Amount == 3
                && one.Rules.Inventory.CountUnits(carrotOneHandle) == carrotBeforeOne - 3
                && one.Rules.Inventory.CountUnits(cornOneHandle) == cornBeforeOne
                && one.Rules.Economy.RequestRemaining(oneHandle, carrotOneHandle) == remainingBeforeOne - 3
                && !one.Rules.Economy.IsRequestCompleted(oneHandle)
                && partialCompleted == 0;

            long goldBeforeOne = GoldOf(one);
            CommandResult restCarrot = one.Execute(new DeliverRequest("carrot_order", "carrot", 3));
            CommandResult cornAll = one.Execute(new DeliverRequest("carrot_order", "corn", 4));
            IReadOnlyList<ISimEvent> doneEvents = one.DrainEvents();
            long doneReward = 0;
            for (int i = 0; i < doneEvents.Count; i++)
            {
                if (doneEvents[i] is Funfun.Sim.Events.RequestCompleted completed)
                {
                    requestOneCompletedEvents++;
                    doneReward = completed.RewardGold;
                }
            }

            bool sameAgainOk = one.Validate(new DeliverRequest("carrot_order", "carrot", 1)).Error
                == CommandError.NothingToDeliver;
            requestOneCompleteOk = restCarrot.IsSuccess
                && cornAll.IsSuccess
                && requestOneCompletedEvents == 1
                && doneReward == oneRequest.RewardGold
                && GoldOf(one) - goldBeforeOne == oneRequest.RewardGold
                && one.Rules.Economy.IsRequestCompleted(oneHandle)
                && sameAgainOk;
            requestOneValidateOk = unacceptedOk && cropNotRequestedOk;

            // 库存不足分支单独起一档：玉米 8 → 1 后，剩余需求 4，handIn=4，缺口 3。
            ISimulation shortSim = _factory.CreateNew(_content, new NewGameOptions(now));
            shortSim.Execute(new AcceptRequest("carrot_order"));
            shortSim.DrainEvents();
            shortSim.Execute(new SellCrop("corn", 7));
            CommandResult shortResult = shortSim.Validate(new DeliverRequest("carrot_order", "corn", 9999));
            requestOneShortRequired = shortResult.Required;
            requestOneStockShortOk = !shortResult.IsSuccess
                && shortResult.Error == CommandError.NotEnoughStock
                && shortResult.Required == 3;
        }

        // 技能商店闭环：真实 BuySkill / RefreshSkillShop 命令走 Validate → Execute → 事件；
        // 断言货架、扣费、已售、重复购买、未知内容、非本店、刷新、存档往返与自动刷新。
        bool skillShelfOk = false;
        bool skillBuyOk = false;
        bool skillAlreadyOk = false;
        bool skillUnknownOk = false;
        bool skillNotInShopOk = false;
        bool skillRefreshOk = false;
        bool skillSaveOk = false;
        bool skillAutoOk = false;
        int skillSlots = 0;
        int skillFilled = 0;
        int skillGrantEvents = 0;
        int skillRefreshEvents = 0;
        int skillAutoEvents = 0;
        int skillAlreadyCode = 0;
        int skillUnknownCode = 0;
        int skillNotInShopCode = 0;
        long skillGoldBefore = 0;
        long skillGoldAfter = 0;
        long skillPrice = 0;
        long skillRefreshCost = 0;
        long skillRefreshCount = 0;
        long skillRefreshCountAfter = 0;
        long skillAutoCountBefore = 0;
        long skillAutoCountAfter = 0;
        long skillUntilRefresh = 0;
        int skillRefreshOffers = 0;
        int skillAutoOffers = 0;
        bool skillAutoPaid = true;
        long skillAutoCost = -1;
        string skillBoughtId = string.Empty;
        string skillOffShelfId = string.Empty;
        int skillBoughtHandle = -1;
        if (active.World.TryFirst<SkillShopState>(out EntityId skillShopEntity))
        {
            SkillShopState shopState = active.World.Get<SkillShopState>(skillShopEntity);
            skillRefreshCount = shopState.RefreshCount;

            ISkillRules skillRules = active.Rules.Skills;
            skillSlots = skillRules.ShopSlotCount;
            bool pricesOk = true;
            for (int slot = 0; slot < skillSlots; slot++)
            {
                if (skillRules.ShopSkillAt(slot) >= 0)
                {
                    skillFilled++;
                    pricesOk &= skillRules.ShopPriceAt(slot) > 0;
                }
            }

            skillUntilRefresh = skillRules.TicksUntilShopRefresh();
            skillShelfOk = skillSlots == 3 && skillFilled == 3 && pricesOk && skillUntilRefresh > 0;

            if (skillRules.ShopSkillAt(0) >= 0)
            {
                skillBoughtHandle = skillRules.ShopSkillAt(0);
                skillBoughtId = active.Content.Skills[skillBoughtHandle].Id;
                skillPrice = skillRules.ShopPriceAt(0);
                skillGoldBefore = GoldOf(active);

                SimHost.SkillGrantedEventHandler onSkillGranted = (skillHandle, paid, price) =>
                {
                    if (skillHandle == skillBoughtHandle && paid)
                    {
                        skillGrantEvents++;
                    }
                };
                _simHost.SkillGranted += onSkillGranted;
                CommandResult buySkill = active.Execute(new BuySkill(skillBoughtId));
                _simHost.StepTicks(0);
                _simHost.SkillGranted -= onSkillGranted;

                skillGoldAfter = GoldOf(active);
                skillBuyOk = buySkill.IsSuccess
                    && buySkill.GoldDelta == -skillPrice
                    && buySkill.Amount == 0
                    && skillGrantEvents == 1
                    && skillRules.IsGranted(skillBoughtHandle)
                    && skillRules.IsShopSlotSold(0)
                    && skillGoldBefore - skillGoldAfter == skillPrice;

                CommandResult already = active.Validate(new BuySkill(skillBoughtId));
                skillAlreadyCode = (int)already.Error;
                skillAlreadyOk = !already.IsSuccess && already.Error == CommandError.SkillAlreadyGranted;

                CommandResult unknownSkill = active.Validate(new BuySkill("no_such_skill"));
                skillUnknownCode = (int)unknownSkill.Error;
                skillUnknownOk = !unknownSkill.IsSuccess && unknownSkill.Error == CommandError.UnknownContent;

                for (int handle = 0; handle < active.Content.Skills.Count; handle++)
                {
                    if (skillRules.IsGranted(handle))
                    {
                        continue;
                    }

                    bool onShelf = false;
                    for (int slot = 0; slot < skillSlots; slot++)
                    {
                        if (skillRules.ShopSkillAt(slot) == handle)
                        {
                            onShelf = true;
                            break;
                        }
                    }

                    if (!onShelf)
                    {
                        skillOffShelfId = active.Content.Skills[handle].Id;
                        break;
                    }
                }

                if (skillOffShelfId.Length > 0)
                {
                    CommandResult notInShop = active.Validate(new BuySkill(skillOffShelfId));
                    skillNotInShopCode = (int)notInShop.Error;
                    skillNotInShopOk = !notInShop.IsSuccess && notInShop.Error == CommandError.SkillNotInShop;
                }

                skillRefreshCost = skillRules.ShopRefreshCost;
                long goldBeforeRefresh = GoldOf(active);
                SimHost.SkillShopRefreshedEventHandler onRefresh = (paid, cost, offers) =>
                {
                    if (paid)
                    {
                        skillRefreshEvents++;
                        skillRefreshOffers = offers;
                    }
                };
                _simHost.SkillShopRefreshed += onRefresh;
                CommandResult refresh = active.Execute(new RefreshSkillShop());
                _simHost.StepTicks(0);
                _simHost.SkillShopRefreshed -= onRefresh;

                skillRefreshCountAfter = active.World.Get<SkillShopState>(skillShopEntity).RefreshCount;
                bool clearedSold = true;
                bool grantedOffShelf = true;
                for (int slot = 0; slot < skillSlots; slot++)
                {
                    clearedSold &= !skillRules.IsShopSlotSold(slot);
                    if (skillRules.ShopSkillAt(slot) == skillBoughtHandle)
                    {
                        grantedOffShelf = false;
                    }
                }

                skillRefreshOk = refresh.IsSuccess
                    && refresh.GoldDelta == -skillRefreshCost
                    && refresh.Amount == 3
                    && skillRefreshEvents == 1
                    && skillRefreshOffers == 3
                    && skillGoldBefore - GoldOf(active) == skillPrice + skillRefreshCost
                    && clearedSold
                    && grantedOffShelf
                    && skillRefreshCountAfter == skillRefreshCount + 1;

                if (_factory is not null && _content is not null)
                {
                    long goldBeforeSave = GoldOf(active);
                    long refreshCountBeforeSave = skillRefreshCountAfter;
                    SimulationLoadResult loadedSkill = _factory.Load(
                        _content,
                        active.Save(),
                        DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    if (loadedSkill.IsSuccess && loadedSkill.Simulation is not null)
                    {
                        ISimulation copy = loadedSkill.Simulation;
                        ISkillRules copyRules = copy.Rules.Skills;
                        long copyRefreshCount = copy.World.TryFirst<SkillShopState>(out EntityId copyShop)
                            ? copy.World.Get<SkillShopState>(copyShop).RefreshCount
                            : -1;
                        bool slotsMatch = true;
                        for (int slot = 0; slot < skillSlots; slot++)
                        {
                            slotsMatch &= copyRules.ShopSkillAt(slot) == skillRules.ShopSkillAt(slot)
                                && copyRules.IsShopSlotSold(slot) == skillRules.IsShopSlotSold(slot);
                        }

                        skillSaveOk = copyRules.IsGranted(skillBoughtHandle)
                            && copyRules.Granted.Count == skillRules.Granted.Count
                            && copyRefreshCount == refreshCountBeforeSave
                            && GoldOf(copy) == goldBeforeSave
                            && slotsMatch;
                    }
                }

                skillAutoCountBefore = skillRefreshCountAfter;
                long until = active.Rules.Skills.TicksUntilShopRefresh();
                SimHost.SkillShopRefreshedEventHandler onAuto = (paid, cost, offers) =>
                {
                    if (!paid)
                    {
                        skillAutoEvents++;
                        skillAutoPaid = paid;
                        skillAutoCost = cost;
                        skillAutoOffers = offers;
                    }
                };
                _simHost.SkillShopRefreshed += onAuto;
                _simHost.StepTicks((int)until + 1);
                _simHost.SkillShopRefreshed -= onAuto;

                skillAutoCountAfter = active.World.Get<SkillShopState>(skillShopEntity).RefreshCount;
                skillAutoOk = skillAutoEvents == 1
                    && !skillAutoPaid
                    && skillAutoCost == 0
                    && skillAutoOffers == 3
                    && skillAutoCountAfter == skillAutoCountBefore + 1;
            }
        }

        // —— 第 22 批：技能详情浮层（只读 Content.Skills 与 Rules.Skills，不改世界）——
        bool skillDetailOk = false;
        bool skillDetailCloseOk = false;
        bool skillDetailUnknownOk = false;
        int skillDetailEffects = 0;
        string skillDetailTitle = string.Empty;
        string skillDetailRarity = string.Empty;
        string skillDetailPrice = string.Empty;
        string skillDetailFirstEffect = string.Empty;
        {
            ISimulation detailSim = _simHost.Simulation;
            ISkillRules detailRules = detailSim.Rules.Skills;
            SkillDef? detailDef = null;
            long detailPrice = 0;
            for (int slot = 0; slot < detailRules.ShopSlotCount; slot++)
            {
                int detailHandle = detailRules.ShopSkillAt(slot);
                if (detailHandle >= 0 && detailSim.Content.Skills.Contains(detailHandle))
                {
                    detailDef = detailSim.Content.Skills[detailHandle];
                    detailPrice = detailRules.ShopPriceAt(slot);
                    break;
                }
            }

            if (detailDef is not null)
            {
                string expectedRarity = detailDef.Rarity switch
                {
                    SkillRarity.Common => "普通",
                    SkillRarity.Rare => "稀有",
                    SkillRarity.Legendary => "传说",
                    _ => string.Empty,
                };
                _hud.OpenSkillDetail(detailDef.Id);
                skillDetailEffects = _hud.SkillDetailEffectRows;
                skillDetailTitle = _hud.SkillDetailTitle;
                skillDetailRarity = _hud.SkillDetailRarity;
                skillDetailPrice = _hud.SkillDetailPrice;
                skillDetailFirstEffect = _hud.SkillDetailEffectText(0);
                skillDetailOk = _hud.SkillDetailOpen
                    && skillDetailTitle == detailDef.Name
                    && skillDetailRarity.Length > 0
                    && skillDetailRarity == expectedRarity
                    && skillDetailPrice.Contains(detailPrice.ToString())
                    && skillDetailEffects == Math.Max(1, detailDef.Effects.Count)
                    && (detailDef.Effects.Count == 0
                        || (skillDetailFirstEffect.Length > 0
                            && skillDetailFirstEffect != "（无附加效果）"));
                _hud.CloseSkillDetail();
                skillDetailCloseOk = !_hud.SkillDetailOpen;
            }

            // 找不到内容时直接返回：不崩、不弹空浮层。
            _hud.OpenSkillDetail("no_such_skill_xxx");
            skillDetailUnknownOk = !_hud.SkillDetailOpen;
        }

        // —— 第 17 批：道具商店（买 → 全田用 → 持有数入档）——
        // 前面的读档断言已经把 _simHost 换成新实例；这里统一走当前活动实例，
        // 保证命令、事件与 HUD 面板看到的是同一个世界。
        ISimulation itemSim = _simHost.Simulation;
        int itemCount = itemSim.Content.Items.Count;
        bool itemContentOk = itemCount == 6;
        int itemKindMask = 0;
        bool itemDefsOk = true;
        for (int i = 0; i < itemCount; i++)
        {
            ItemDef item = itemSim.Content.Items[i];
            itemKindMask |= 1 << (int)item.Kind;
            itemDefsOk &= !string.IsNullOrEmpty(item.Id)
                && !string.IsNullOrEmpty(item.Name)
                && !string.IsNullOrEmpty(item.Description)
                && item.Price > 0
                && item.HaveMax >= 0;
        }

        bool itemKindsOk = itemKindMask == 0b1111;
        bool itemInitialOk = false;
        int wateringHandle = -1;
        int fertilizerHandle = -1;
        int priceTagHandle = -1;
        int growSprayHandle = -1;
        int compostHandle = -1;
        bool itemHandlesOk = itemSim.Content.Items.TryGetHandle("watering_can", out wateringHandle)
            && itemSim.Content.Items.TryGetHandle("fertilizer", out fertilizerHandle)
            && itemSim.Content.Items.TryGetHandle("price_tag", out priceTagHandle)
            && itemSim.Content.Items.TryGetHandle("grow_spray", out growSprayHandle)
            && itemSim.Content.Items.TryGetHandle("compost", out compostHandle);
        if (itemHandlesOk)
        {
            itemInitialOk = itemSim.Rules.Inventory.CountItems(wateringHandle) == 2
                && itemSim.Rules.Inventory.CountItems(fertilizerHandle) == 1
                && itemSim.Rules.Inventory.CountItems(priceTagHandle) == 0;
        }

        // 金币先补足，避免前面批次的花费影响本组断言；不参与任何规则计算。
        long itemGold = GoldOf(itemSim);
        if (itemGold < 500)
        {
            itemSim.Execute(new GrantGold(500 - itemGold));
        }

        int fertilizerBefore = itemHandlesOk ? itemSim.Rules.Inventory.CountItems(fertilizerHandle) : -1;
        int itemBoughtEvents = 0;
        int itemBoughtUnits = -1;
        SimHost.ItemBoughtEventHandler onItemBought = (handle, units) =>
        {
            if (handle == fertilizerHandle)
            {
                itemBoughtEvents++;
                itemBoughtUnits = units;
            }
        };
        _simHost.ItemBought += onItemBought;
        CommandResult itemBuyResult = itemSim.Execute(new BuyItem("fertilizer"));
        _simHost.StepTicks(0);
        _simHost.ItemBought -= onItemBought;
        bool itemBuyOk = itemBuyResult.IsSuccess
            && itemBuyResult.GoldDelta == -60
            && itemBuyResult.Amount == fertilizerBefore + 1
            && itemBoughtEvents == 1
            && itemBoughtUnits == fertilizerBefore + 1;

        bool itemUnknownOk = itemSim.Validate(new BuyItem("no_such_item")).Error
            == CommandError.UnknownContent;

        // price_tag 上限 5：先发到 5，再买一件必须命中 ItemCapReached（Required=5）。
        CommandResult itemGrantResult = itemSim.Execute(new GrantItem("price_tag", 5));
        CommandResult itemCapResult = itemSim.Execute(new BuyItem("price_tag"));
        bool itemCapOk = itemGrantResult.IsSuccess
            && itemCapResult.Error == CommandError.ItemCapReached
            && itemCapResult.Required == 5;

        long goldBeforePoor = GoldOf(itemSim);
        if (goldBeforePoor > 29)
        {
            itemSim.Execute(new GrantGold(29 - goldBeforePoor));
        }

        bool itemPoorOk = itemSim.Validate(new BuyItem("watering_can")).Error
            == CommandError.InsufficientGold;

        // 独立新档清空全部作物，验证 NoCropInField 不消耗道具。
        bool noCropOk = false;
        bool noCropStockOk = false;
        if (_factory is not null && _content is not null && itemHandlesOk)
        {
            ISimulation emptyField = _factory.CreateNew(
                _content,
                new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
            emptyField.Step(650);
            foreach (EntityId entity in emptyField.World.EntitiesWith<Soil>())
            {
                if (emptyField.World.TryGet(entity, out Crop emptyCrop) && emptyCrop.Mature)
                {
                    emptyField.Execute(new HarvestPlot(entity));
                }
            }

            int emptyStock = emptyField.Rules.Inventory.CountItems(wateringHandle);
            CommandResult noCropResult = emptyField.Execute(new UseItem("watering_can"));
            noCropOk = noCropResult.Error == CommandError.NoCropInField;
            noCropStockOk = emptyField.Rules.Inventory.CountItems(wateringHandle) == emptyStock;
        }

        // 全田浇水：记录真实事件里的 Plot=None 与受影响地块数。
        bool itemWaterOk = false;
        if (itemHandlesOk)
        {
            int cropPlots = itemSim.World.Count<Crop>();
            int waterBefore = itemSim.Rules.Inventory.CountItems(wateringHandle);
            EntityId waterPlot = EntityId.None;
            foreach (EntityId entity in itemSim.World.EntitiesWith<Crop>())
            {
                waterPlot = entity;
                break;
            }

            CommandResult waterResult = itemSim.Execute(new UseItem("watering_can"));
            bool sawItemUsed = false;
            int usedAffected = -1;
            bool usedPlotNone = false;
            IReadOnlyList<ISimEvent> waterEvents = itemSim.DrainEvents();
            for (int i = 0; i < waterEvents.Count; i++)
            {
                if (waterEvents[i] is Funfun.Sim.Events.ItemUsed used
                    && used.ItemHandle == wateringHandle)
                {
                    sawItemUsed = true;
                    usedAffected = used.AffectedPlots;
                    usedPlotNone = used.Plot == EntityId.None;
                }
            }

            bool waterStateOk = waterPlot != EntityId.None
                && itemSim.World.TryGet(waterPlot, out Crop wateredCrop)
                && wateredCrop.WateredUntilTick > itemSim.Tick
                && wateredCrop.Water == itemSim.Content.Constants.WaterMax;
            itemWaterOk = waterResult.IsSuccess
                && waterResult.Amount == cropPlots
                && sawItemUsed
                && usedAffected == cropPlots
                && usedPlotNone
                && waterStateOk
                && itemSim.Rules.Inventory.CountItems(wateringHandle) == waterBefore - 1;
        }

        // 工量道具：新种一株（StageProgress=0），用堆肥后进度必须增加。
        bool itemWorkOk = false;
        bool itemWorkStockOk = false;
        bool itemOutOfStockOk = false;
        if (itemHandlesOk)
        {
            itemSim.Execute(new GrantItem("compost", 1));
            int workPlotValue = FindEmptyPlotValue(itemSim);
            bool workPlanted = workPlotValue != 0
                && itemSim.Execute(new PlantCrop(new EntityId(workPlotValue), "carrot")).IsSuccess;
            long progressBefore = 0;
            if (workPlanted && itemSim.World.TryGet(new EntityId(workPlotValue), out Crop workCrop))
            {
                progressBefore = workCrop.StageProgress;
            }

            int compostBefore = itemSim.Rules.Inventory.CountItems(compostHandle);
            CommandResult workResult = itemSim.Execute(new UseItem("compost"));
            itemSim.DrainEvents();
            bool progressGrew = workPlanted
                && itemSim.World.TryGet(new EntityId(workPlotValue), out Crop grownCrop)
                && grownCrop.StageProgress > progressBefore;
            itemWorkOk = workPlanted
                && workResult.IsSuccess
                && progressGrew;
            itemWorkStockOk = itemSim.Rules.Inventory.CountItems(compostHandle) == compostBefore - 1;
            itemOutOfStockOk = itemSim.Validate(new UseItem("grow_spray")).Error
                == CommandError.ItemOutOfStock;
        }

        // —— 第 18 批：单地块使用（真实命令；A/B 两块带作物地块，验证只动目标）——
        bool itemUseAtEmptyOk = false;
        bool itemUseAtBadTargetOk = false;
        bool itemWaterAtOk = false;
        bool itemWaterAtIsolatedOk = false;
        bool itemWorkAtOk = false;
        bool itemWorkAtIsolatedOk = false;
        bool itemOutOfStockAtOk = false;
        bool itemUseAtHudOk = false;
        string itemUseAtDetail = string.Empty;
        if (itemHandlesOk)
        {
            EntityId plotA = EntityId.None;
            EntityId plotB = EntityId.None;
            foreach (EntityId entity in itemSim.World.EntitiesWith<Crop>())
            {
                if (plotA.IsNone)
                {
                    plotA = entity;
                }
                else if (entity != plotA)
                {
                    plotB = entity;
                    break;
                }
            }

            EntityId emptyPlot = EntityId.None;
            foreach (EntityId entity in itemSim.World.EntitiesWith<Soil>())
            {
                if (!itemSim.World.Has<Crop>(entity))
                {
                    emptyPlot = entity;
                    break;
                }
            }

            EntityId badTarget = EntityId.None;
            foreach (EntityId entity in itemSim.World.EntitiesWith<Building>())
            {
                badTarget = entity;
                break;
            }

            bool plotsFound = !plotA.IsNone && !plotB.IsNone;
            itemUseAtDetail = "A=" + plotA.Value + " B=" + plotB.Value
                + " empty=" + emptyPlot.Value + " bad=" + badTarget.Value;

            // 1) 无作物地块：NoCropInField，且不消耗道具。
            if (!emptyPlot.IsNone)
            {
                itemSim.Execute(new GrantItem("watering_can", 1));
                int stockBeforeEmpty = itemSim.Rules.Inventory.CountItems(wateringHandle);
                CommandResult emptyResult = itemSim.Execute(new UseItemAt("watering_can", emptyPlot));
                itemUseAtEmptyOk = emptyResult.Error == CommandError.NoCropInField
                    && itemSim.Rules.Inventory.CountItems(wateringHandle) == stockBeforeEmpty;
            }

            // 2) 非地块实体：NotAPlot，且不消耗道具。
            if (!badTarget.IsNone)
            {
                int stockBeforeBad = itemSim.Rules.Inventory.CountItems(wateringHandle);
                CommandResult badResult = itemSim.Execute(new UseItemAt("watering_can", badTarget));
                itemUseAtBadTargetOk = badResult.Error == CommandError.NotAPlot
                    && itemSim.Rules.Inventory.CountItems(wateringHandle) == stockBeforeBad;
            }

            // 3) 洒水壶只浇 A：事件带目标地块，B 的字段逐项不变。
            if (plotsFound)
            {
                Crop aBefore = itemSim.World.Get<Crop>(plotA);
                Crop bBefore = itemSim.World.Get<Crop>(plotB);
                int stockBeforeAt = itemSim.Rules.Inventory.CountItems(wateringHandle);
                CommandResult atResult = itemSim.Execute(new UseItemAt("watering_can", plotA));
                int usedEvents = 0;
                EntityId usedPlot = EntityId.None;
                int usedAffected = -1;
                IReadOnlyList<ISimEvent> atEvents = itemSim.DrainEvents();
                for (int i = 0; i < atEvents.Count; i++)
                {
                    if (atEvents[i] is Funfun.Sim.Events.ItemUsed used
                        && used.ItemHandle == wateringHandle)
                    {
                        usedEvents++;
                        usedPlot = used.Plot;
                        usedAffected = used.AffectedPlots;
                    }
                }

                bool aWatered = itemSim.World.TryGet(plotA, out Crop aAfter)
                    && aAfter.WateredUntilTick > itemSim.Tick
                    && aAfter.Water == itemSim.Content.Constants.WaterMax;
                bool bUntouched = itemSim.World.TryGet(plotB, out Crop bAfter)
                    && bAfter.Water == bBefore.Water
                    && bAfter.WateredUntilTick == bBefore.WateredUntilTick
                    && bAfter.DryTicks == bBefore.DryTicks
                    && bAfter.Stage == bBefore.Stage
                    && bAfter.StageProgress == bBefore.StageProgress;
                itemWaterAtOk = atResult.IsSuccess
                    && atResult.Amount == 1
                    && itemSim.Rules.Inventory.CountItems(wateringHandle) == stockBeforeAt - 1
                    && usedEvents == 1
                    && usedPlot == plotA
                    && usedAffected == 1
                    && aWatered;
                itemWaterAtIsolatedOk = bUntouched;
            }

            // 4) 堆肥只推进 A：StageProgress 变大或升阶，B 不变。
            if (plotsFound)
            {
                itemSim.Execute(new GrantItem("compost", 1));
                Crop aBeforeWork = itemSim.World.Get<Crop>(plotA);
                Crop bBeforeWork = itemSim.World.Get<Crop>(plotB);
                CommandResult workAtResult = itemSim.Execute(new UseItemAt("compost", plotA));
                bool aGrew = itemSim.World.TryGet(plotA, out Crop aAfterWork)
                    && (aAfterWork.StageProgress > aBeforeWork.StageProgress
                        || aAfterWork.Stage > aBeforeWork.Stage
                        || (aAfterWork.Mature && !aBeforeWork.Mature));
                bool bSameWork = itemSim.World.TryGet(plotB, out Crop bAfterWork)
                    && bAfterWork.Stage == bBeforeWork.Stage
                    && bAfterWork.StageProgress == bBeforeWork.StageProgress
                    && bAfterWork.Mature == bBeforeWork.Mature;
                itemWorkAtOk = workAtResult.IsSuccess && workAtResult.Amount == 1 && aGrew;
                itemWorkAtIsolatedOk = bSameWork;
            }

            // 5) 持有 0：ItemOutOfStock（grow_spray 开局就是 0，不发放）。
            itemOutOfStockAtOk = plotsFound
                && itemSim.Rules.Inventory.CountItems(growSprayHandle) == 0
                && itemSim.Validate(new UseItemAt("grow_spray", plotA)).Error
                    == CommandError.ItemOutOfStock;

            // 6) Hud 语义：未选中全灰且文案为未选中；选中 A 后可用；ClearSelection 回到未选中。
            if (plotsFound)
            {
                _hud.SetItemTarget(0);
                bool unselectedDisabled = !_hud.ItemUseAtEnabled("watering_can");
                bool unselectedLabel = _hud.ItemTargetLabel.Contains("未选中");
                _hud.SetItemTarget(plotA.Value);
                bool selectedEnabled = _hud.ItemUseAtEnabled("watering_can");
                bool selectedLabel = _hud.ItemTargetLabel.Contains("#")
                    && _hud.ItemTargetLabel.Contains(plotA.Value.ToString());
                _hud.ClearSelection();
                bool cleared = _hud.ItemTargetLabel.Contains("未选中")
                    && !_hud.ItemUseAtEnabled("watering_can");
                itemUseAtHudOk = unselectedDisabled && unselectedLabel
                    && selectedEnabled && selectedLabel && cleared;
            }
        }

        // 存档往返：逐条道具持有数一致；HUD 行数取内容表条数。
        bool itemSaveOk = false;
        bool itemRowsOk = _hud.ItemRowCount == itemCount;
        if (_factory is not null && _content is not null && itemContentOk)
        {
            string itemSave = itemSim.Save();
            SimulationLoadResult itemLoad = _factory.Load(
                _content,
                itemSave,
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (itemLoad.IsSuccess && itemLoad.Simulation is not null)
            {
                bool countsMatch = true;
                for (int handle = 0; handle < itemSim.Content.Items.Count; handle++)
                {
                    countsMatch &= itemSim.Rules.Inventory.CountItems(handle)
                        == itemLoad.Simulation.Rules.Inventory.CountItems(handle);
                }

                itemSaveOk = countsMatch;
            }
        }

        bool itemsOk = itemContentOk
            && itemDefsOk
            && itemKindsOk
            && itemInitialOk
            && itemBuyOk
            && itemUnknownOk
            && itemCapOk
            && itemPoorOk
            && noCropOk
            && noCropStockOk
            && itemWaterOk
            && itemWorkOk
            && itemWorkStockOk
            && itemOutOfStockOk
            && itemUseAtEmptyOk
            && itemUseAtBadTargetOk
            && itemWaterAtOk
            && itemWaterAtIsolatedOk
            && itemWorkAtOk
            && itemWorkAtIsolatedOk
            && itemOutOfStockAtOk
            && itemUseAtHudOk
            && itemSaveOk
            && itemRowsOk;

        // —— 第 20 批：事件日志（真实命令；独立新档，避免消耗主实例库存）——
        bool logOk = false;
        int logInitialCount = 0;
        int logAfterHarvest = 0;
        int logAfterSell = 0;
        int logCappedCount = 0;
        int logMax = 0;
        long logHarvestValue = -1;
        long logSellValue = -1;
        long logSellIncome = -1;
        bool logSeqOk = false;
        bool logDayOk = false;
        bool logHarvestOk = false;
        bool logSellOk = false;
        bool logCapOk = false;
        bool logSaveOk = false;
        bool logHudOk = false;
        int logHudRows = 0;
        string logHudTop = string.Empty;
        bool logHudActionOk = false;
        int logHudNewestHandle = -1;
        long logHudNewestSeq = -1;
        // —— 第 21 批：日志分类筛选 + 未读红点 ——
        int logFilterTabs = 0;
        int logFilterMarketRows = 0;
        string logFilterMarketTop = string.Empty;
        bool logFilterMarketOk = false;
        bool logFilterNoneOk = false;
        bool logFilterReadOnlyOk = false;
        int logUnreadCount = -1;
        string logUnreadText = string.Empty;
        bool logUnreadOk = false;
        bool logUnreadZeroOk = false;
        bool logUnreadTextOk = false;
#if DEBUG
        if (_factory is not null && _content is not null)
        {
            ISimulation logSim = _factory.CreateNew(
                _content,
                new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
            logMax = DevSimulation.MaxLogEntries;

            // 1) 开局预种日志：非空、Seq 严格递增、DayIndex 与日历一致。
            List<EventLogEntry> initialLogs = SortedLogs(logSim);
            logInitialCount = initialLogs.Count;
            logSeqOk = initialLogs.Count > 0;
            logDayOk = initialLogs.Count > 0;
            for (int i = 0; i < initialLogs.Count; i++)
            {
                logSeqOk &= i == 0
                    ? initialLogs[i].Seq > 0
                    : initialLogs[i].Seq > initialLogs[i - 1].Seq;
                logDayOk &= initialLogs[i].DayIndex == logSim.Calendar.DayIndex(logSim.Tick);
            }

            logSim.Content.EventLogs.TryGet("log_harvested", out _, out int logHandleHarvested);
            logSim.Content.EventLogs.TryGet("log_sold", out _, out int logHandleSold);

            // 2) 收一株成熟地 → 条数 +1；最新一条是 log_harvested，Value = units。
            EntityId logPlot = EntityId.None;
            foreach (EntityId entity in logSim.World.EntitiesWith<Crop>())
            {
                if (logSim.World.TryGet(entity, out Crop logCrop) && logCrop.Mature)
                {
                    logPlot = entity;
                    break;
                }
            }

            if (!logPlot.IsNone)
            {
                Crop logCrop = logSim.World.Get<Crop>(logPlot);
                string logCropId = logSim.Content.Crops[logCrop.CropHandle].Id;
                int harvestBefore = logSim.World.Count<EventLogEntry>();
                CommandResult logHarvest = logSim.Execute(new HarvestPlot(logPlot));
                logAfterHarvest = logSim.World.Count<EventLogEntry>();
                if (TryLatestLog(logSim, out EventLogEntry harvestedLog))
                {
                    logHarvestValue = harvestedLog.Value;
                    logHarvestOk = logHarvest.IsSuccess
                        && logAfterHarvest == harvestBefore + 1
                        && harvestedLog.LogHandle == logHandleHarvested
                        && harvestedLog.Value == logHarvest.Amount;
                }

                // 3) 卖 1 单位 → 最新一条是 log_sold，Value = 实际收入。
                long logGoldBefore = GoldOf(logSim);
                int sellBefore = logSim.World.Count<EventLogEntry>();
                CommandResult logSell = logSim.Execute(new SellCrop(logCropId, 1));
                logAfterSell = logSim.World.Count<EventLogEntry>();
                long logGoldAfter = GoldOf(logSim);
                logSellIncome = logGoldAfter - logGoldBefore;
                if (TryLatestLog(logSim, out EventLogEntry soldLog))
                {
                    logSellValue = soldLog.Value;
                    logSellOk = logSell.IsSuccess
                        && logAfterSell == sellBefore + 1
                        && soldLog.LogHandle == logHandleSold
                        && soldLog.Value == logSellIncome;
                }
            }

            // 4) 连续触发（把空地块全部种满，每次成功都写一条日志）→
            //    条数不超过上限，最旧 Seq 被淘汰，Seq 仍严格递增。
            long oldestSeq = initialLogs.Count > 0 ? initialLogs[0].Seq : 0;
            logSim.Execute(new GrantGold(1000000));
            int logTriggers = 0;
            foreach (EntityId plot in logSim.World.EntitiesWith<Soil>())
            {
                if (logSim.World.Has<Crop>(plot))
                {
                    continue;
                }

                if (logSim.Execute(new PlantCrop(plot, "carrot")).IsSuccess)
                {
                    logTriggers++;
                }
            }

            List<EventLogEntry> cappedLogs = SortedLogs(logSim);
            logCappedCount = cappedLogs.Count;
            bool logIncreasing = cappedLogs.Count > 0;
            bool oldestGone = true;
            for (int i = 0; i < cappedLogs.Count; i++)
            {
                logIncreasing &= i == 0
                    ? cappedLogs[i].Seq > oldestSeq
                    : cappedLogs[i].Seq > cappedLogs[i - 1].Seq;
                oldestGone &= cappedLogs[i].Seq != oldestSeq;
            }

            logCapOk = logTriggers >= DevSimulation.MaxLogEntries
                && logCappedCount <= DevSimulation.MaxLogEntries
                && cappedLogs.Count == DevSimulation.MaxLogEntries
                && logIncreasing
                && oldestGone;

            // 5) 存档往返：条数、min/max Seq 与一条抽样完全一致。
            string logSaveText = logSim.Save();
            SimulationLoadResult logLoad = _factory.Load(
                _content,
                logSaveText,
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (logLoad.IsSuccess && logLoad.Simulation is not null)
            {
                List<EventLogEntry> copyLogs = SortedLogs(logLoad.Simulation);
                bool sampleOk = false;
                if (cappedLogs.Count > 0 && copyLogs.Count == cappedLogs.Count)
                {
                    EventLogEntry sample = cappedLogs[cappedLogs.Count / 2];
                    for (int i = 0; i < copyLogs.Count; i++)
                    {
                        if (copyLogs[i].Seq != sample.Seq)
                        {
                            continue;
                        }

                        sampleOk = copyLogs[i].LogHandle == sample.LogHandle
                            && copyLogs[i].DayIndex == sample.DayIndex
                            && copyLogs[i].Value == sample.Value;
                        break;
                    }
                }

                logSaveOk = sampleOk
                    && copyLogs.Count == cappedLogs.Count
                    && copyLogs.Count > 0
                    && copyLogs[0].Seq == cappedLogs[0].Seq
                    && copyLogs[^1].Seq == cappedLogs[^1].Seq;
            }

            // 6) Hud 语义：行数取 min(20, Count)，首行以「第 」开头且包含最新 Value；
            //    关闭后 LogOpen=false；再开不累积旧行。
            logHudActionOk = _simHost.TrySell("carrot", 1);
            int hudLogCount = _simHost.Simulation.World.Count<EventLogEntry>();
            int expectedHudRows = Math.Min(20, hudLogCount);
            EventLogEntry newestLog = default;
            bool hasNewest = TryLatestLog(_simHost.Simulation, out newestLog);
            logHudNewestHandle = hasNewest ? newestLog.LogHandle : -1;
            logHudNewestSeq = hasNewest ? newestLog.Seq : -1;
            _hud.OpenLog();
            bool logOpened = _hud.LogOpen;
            logHudRows = _hud.LogRowCount;
            logHudTop = _hud.LogTopText;
            bool logTopOk = hasNewest
                && logHudTop.StartsWith("第 ", StringComparison.Ordinal)
                && logHudTop.Contains(newestLog.Value.ToString());
            _hud.CloseLog();
            bool logClosed = !_hud.LogOpen;
            _hud.OpenLog();
            bool logRebuilt = _hud.LogRowCount == expectedHudRows;
            _hud.CloseLog();
            logHudOk = logOpened
                && logHudActionOk
                && logHudRows == expectedHudRows
                && logTopOk
                && logClosed
                && logRebuilt;

            // —— 第 21 批：日志分类筛选 + 未读红点（只读契约字段，命令全走 SimHost）——
            int logCountBeforeFilter = _simHost.Simulation.World.Count<EventLogEntry>();
            _hud.OpenLog();
            logFilterTabs = _hud.LogFilterTabs;
            bool logFilterTabsOk = logFilterTabs == 5 && _hud.LogFilter == string.Empty;

            // 市场类条数与最新一条模板文本（与面板同一套 {0} 替换规则）。
            IContentTable<EventLogDef> logDefs = _simHost.Simulation.Content.EventLogs;
            int marketCount = 0;
            EventLogEntry newestMarket = default;
            bool hasMarket = false;
            foreach (EntityId entity in _simHost.Simulation.World.EntitiesWith<EventLogEntry>())
            {
                if (!_simHost.Simulation.World.TryGet(entity, out EventLogEntry entry)
                    || !logDefs.Contains(entry.LogHandle)
                    || logDefs[entry.LogHandle].Kind != "market")
                {
                    continue;
                }

                marketCount++;
                if (!hasMarket || entry.Seq > newestMarket.Seq)
                {
                    newestMarket = entry;
                    hasMarket = true;
                }
            }

            _hud.SetLogFilter("market");
            logFilterMarketRows = _hud.LogRowCount;
            logFilterMarketTop = _hud.LogTopText;
            string newestMarketText = hasMarket
                ? ResolveLogText(logDefs[newestMarket.LogHandle], newestMarket.Value)
                : string.Empty;
            logFilterMarketOk = hasMarket
                && _hud.LogFilter == "market"
                && logFilterMarketRows == Math.Min(20, marketCount)
                && logFilterMarketTop.Contains(newestMarketText);

            // 未知分类 → 空态「没有这类记录」；切回「全部」恢复全量行数。
            _hud.SetLogFilter("nonexistent_kind");
            bool logFilterNoneRow = _hud.LogRowCount == 1
                && _hud.LogTopText == "没有这类记录";
            _hud.SetLogFilter(string.Empty);
            int logAllCount = _simHost.Simulation.World.Count<EventLogEntry>();
            bool logFilterRestored = _hud.LogFilter == string.Empty
                && _hud.LogRowCount == Math.Min(20, logAllCount);
            logFilterNoneOk = logFilterNoneRow && logFilterRestored;
            // 开合面板、切 tab 都不写世界：条数必须与操作前一致。
            logFilterReadOnlyOk = logAllCount == logCountBeforeFilter;
            logFilterMarketOk &= logFilterTabsOk;

            // 未读：卖 1 单位 → 1；再收 1 株 → 2；打开面板清零，没新记录不涨。
            _hud.CloseLog();
            _hud.MarkLogsSeen();
            bool logUnreadZero = !_hud.UnreadVisible && _hud.UnreadCount == 0;
            string unreadSellCrop = FindSellableCrop(_simHost.Simulation);
            bool unreadSold = unreadSellCrop.Length > 0 && _simHost.TrySell(unreadSellCrop, 1);
            _hud.RefreshLogBadge();
            bool logUnreadOne = unreadSold
                && _hud.UnreadCount == 1
                && _hud.UnreadVisible
                && _hud.UnreadText == "1";

            bool unreadHarvested = false;
            foreach (EntityId entity in _simHost.Simulation.World.EntitiesWith<Crop>())
            {
                if (_simHost.Simulation.World.TryGet(entity, out Crop unreadCrop) && unreadCrop.Mature)
                {
                    unreadHarvested = _simHost.TryHarvest(entity.Value);
                    break;
                }
            }

            _hud.RefreshLogBadge();
            bool logUnreadTwo = unreadHarvested && _hud.UnreadCount == 2;
            logUnreadOk = logUnreadOne && logUnreadTwo;

            _hud.OpenLog();
            bool logUnreadCleared = _hud.UnreadCount == 0 && !_hud.UnreadVisible;
            _hud.RefreshLogBadge();
            bool logUnreadStay = _hud.UnreadCount == 0 && !_hud.UnreadVisible;
            logUnreadZeroOk = logUnreadZero && logUnreadCleared && logUnreadStay;

            // 红点文本上限：连续买道具造 10 条以上真实日志，必须显示「9+」。
            _simHost.Simulation.Execute(new GrantGold(1000000));
            int unreadTriggers = 0;
            for (int i = 0; i < 12; i++)
            {
                string buyId = FindBuyableItem(_simHost.Simulation);
                if (buyId.Length == 0 || !_simHost.TryBuyItem(buyId))
                {
                    break;
                }

                unreadTriggers++;
            }

            _hud.RefreshLogBadge();
            logUnreadCount = _hud.UnreadCount;
            logUnreadText = _hud.UnreadText;
            logUnreadTextOk = unreadTriggers >= 10
                && _hud.UnreadCount == unreadTriggers
                && logUnreadText == "9+";
            _hud.CloseLog();
        }
#endif
        logOk = logInitialCount > 0
            && logSeqOk
            && logDayOk
            && logHarvestOk
            && logSellOk
            && logCapOk
            && logSaveOk
            && logHudOk
            && logFilterMarketOk
            && logFilterNoneOk
            && logFilterReadOnlyOk
            && logUnreadOk
            && logUnreadZeroOk
            && logUnreadTextOk;

        // —— 第 23 批：建造 / 拆除 / 道路（真实命令 + 放置模式高亮）——
        bool buildOk = false;
        bool buildPanelOk = false;
        bool buildModeOk = false;
        bool buildCancelOk = false;
        bool buildCategoryOk = false;
        bool buildDangerOk = false;
        bool buildCompactOk = false;
        bool buildPreviewOk = false;
        int buildInvalidCount = 0;
        bool demolishOk = false;
        bool roadOk = false;
        bool roadRemoveOk = false;
        bool buildInvalidOk = false;
        int buildRows = 0;
        string buildBuildingId = string.Empty;
        int buildCellX = -1;
        int buildCellY = -1;
        long buildCost = 0;
        long buildRemoval = 0;
        long buildGoldBefore = 0;
        long buildGoldAfterPlace = 0;
        long buildGoldAfterDemolish = 0;
        int placeBuildingsBefore = 0;
        int placeBuildingsAfterPlace = 0;
        int placeBuildingsAfterDemolish = 0;
        int placeWorldBuildingsBefore = 0;
        int placeWorldBuildingsAfter = 0;
        int placeHighlights = 0;
        int roadCellX = -1;
        int roadCellY = -1;
        int roadCountBefore = 0;
        int roadCountAfterPlace = 0;
        int roadCountAfterRemove = 0;
        // 前面的读档测试已把 SimHost/World 换到新实例；建造链路必须读 SimHost 当前模拟。
        ISimulation buildSim = _simHost.Simulation;
        long roadCost = buildSim.Content.Constants.RoadCost;
        long roadRemovalCost = buildSim.Content.Constants.RoadRemovalCost;
        long roadGoldBefore = 0;
        long roadGoldAfterPlace = 0;
        long roadGoldAfterRemove = 0;

        _hud.OpenBuilds();
        buildRows = _hud.BuildRowCount;
        buildPanelOk = _hud.BuildPanelOpen && buildRows == buildSim.Content.Buildings.Count;

        // 分类栏：4 个明确分类，默认「全部」，不再有「点左上角」占位文案。
        buildCategoryOk = _hud.BuildCategoryCount == 4
            && _hud.BuildSelectedCategory == "all"
            && _hud.BuildCategoryText == "房屋/道路/装饰/全部";
        _hud.SelectBuildCategory("house");
        buildCategoryOk &= _hud.BuildSelectedCategory == "house";
        _hud.SelectBuildCategory("road");
        buildCategoryOk &= _hud.BuildSelectedCategory == "road";
        _hud.SelectBuildCategory("decor");
        buildCategoryOk &= _hud.BuildSelectedCategory == "decor";
        _hud.SelectBuildCategory("all");
        buildCategoryOk &= _hud.BuildSelectedCategory == "all";

        // 危险操作：第一次只进入确认态，第二次才真正进入拆除模式。
        _hud.PressBuildDemolish();
        buildDangerOk = _hud.BuildDangerArmed && !_hud.BuildModeActive;
        _hud.PressBuildDemolish();
        buildDangerOk &= _hud.BuildModeActive
            && _world.PlacementKind == BuildPlacementKind.DemolishBuilding
            && !_hud.BuildDangerArmed;
        _hud.CancelBuildMode();
        buildDangerOk &= !_hud.BuildModeActive
            && _world.PlacementKind == BuildPlacementKind.None;

        _hud.PressBuildRemoveRoad();
        buildDangerOk &= _hud.BuildDangerArmed && !_hud.BuildModeActive;
        _hud.PressBuildRemoveRoad();
        buildDangerOk &= _hud.BuildModeActive
            && _world.PlacementKind == BuildPlacementKind.RemoveRoad
            && !_hud.BuildDangerArmed;
        _hud.CancelBuildMode();
        buildDangerOk &= !_hud.BuildModeActive
            && _world.PlacementKind == BuildPlacementKind.None;

        if (TryFindBuildCell(buildSim, out buildBuildingId, out buildCellX, out buildCellY))
        {
            buildSim.Content.Buildings.TryGet(buildBuildingId, out BuildingDef? buildDef, out int buildHandle);
            buildCost = buildDef!.BuildCost;
            buildRemoval = buildDef.Removal;
            placeBuildingsBefore = buildSim.World.Count<Building>();
            placeWorldBuildingsBefore = _world.BuildingCount;
            buildGoldBefore = GoldOf(buildSim);

            // 放置模式：面板点建筑 → Main 开始高亮；此时还没落子，必须能算出可放格。
            _hud.PressBuildBuilding(buildBuildingId);
            placeHighlights = _world.PlacementHighlightCount;
            buildModeOk = _hud.BuildModeActive
                && _world.PlacementActive
                && _world.PlacementKind == BuildPlacementKind.Building
                && _world.PlacementBuildingId == buildBuildingId
                && placeHighlights > 0
                && !_hud.BuildModeLabel.Contains("点左上角", StringComparison.Ordinal);

            // 悬停预览：虚影停在最近的可落子格，绿格/红格/占地轮廓都由 Validate 得出。
            int mapCenterX = buildSim.Content.Map.Width / 2;
            int mapCenterY = buildSim.Content.Map.Height / 2;
            if (_world.TryGetPlacementHighlightNear(mapCenterX, mapCenterY, out Vector2I previewCell))
            {
                _world.SetPlacementHover(previewCell.X, previewCell.Y);
                buildPreviewOk = _world.PlacementHoverActive && _world.PlacementHoverValid;
            }

            buildInvalidCount = _world.PlacementInvalidCount;
            buildPreviewOk &= buildInvalidCount > 0;

            // 放置模式半收起底栏：滚动区隐藏，退出后恢复。
            buildCompactOk = _hud.BuildCompact && !_hud.BuildScrollVisible;
            _hud.CancelBuildMode();
            buildCancelOk = !_hud.BuildModeActive && !_world.PlacementActive;
            buildCompactOk &= !_hud.BuildCompact && _hud.BuildScrollVisible;
            buildPreviewOk &= !_world.PlacementHoverActive;

            buildOk = _simHost.TryPlaceBuilding(buildBuildingId, buildCellX, buildCellY);
            placeBuildingsAfterPlace = buildSim.World.Count<Building>();
            placeWorldBuildingsAfter = _world.BuildingCount;
            buildGoldAfterPlace = GoldOf(buildSim);
            buildOk &= buildHandle >= 0
                && placeBuildingsAfterPlace == placeBuildingsBefore + 1
                && placeWorldBuildingsAfter == placeWorldBuildingsBefore + 1
                && buildGoldBefore - buildGoldAfterPlace == buildCost
                && HasBuildingAt(buildSim, buildHandle, buildCellX, buildCellY);

            demolishOk = _simHost.TryDemolishBuilding(buildCellX, buildCellY);
            placeBuildingsAfterDemolish = buildSim.World.Count<Building>();
            buildGoldAfterDemolish = GoldOf(buildSim);
            demolishOk &= placeBuildingsAfterDemolish == placeBuildingsBefore
                && _world.BuildingCount == placeWorldBuildingsBefore
                && buildGoldAfterDemolish - buildGoldAfterPlace == -buildRemoval
                && !HasBuildingAt(buildSim, buildHandle, buildCellX, buildCellY);
        }

        if (TryFindRoadCell(buildSim, out roadCellX, out roadCellY))
        {
            roadCountBefore = buildSim.Rules.Map.RoadCount();
            roadGoldBefore = GoldOf(buildSim);
            roadOk = _simHost.TryPlaceRoad(roadCellX, roadCellY);
            roadCountAfterPlace = buildSim.Rules.Map.RoadCount();
            roadGoldAfterPlace = GoldOf(buildSim);
            roadOk &= roadCountAfterPlace == roadCountBefore + 1
                && buildSim.Rules.Map.IsRoad(roadCellX, roadCellY)
                && roadGoldBefore - roadGoldAfterPlace == roadCost;

            roadRemoveOk = _simHost.TryRemoveRoad(roadCellX, roadCellY);
            roadCountAfterRemove = buildSim.Rules.Map.RoadCount();
            roadGoldAfterRemove = GoldOf(buildSim);
            roadRemoveOk &= roadCountAfterRemove == roadCountBefore
                && !buildSim.Rules.Map.IsRoad(roadCellX, roadCellY)
                && roadGoldAfterPlace - roadGoldAfterRemove == roadRemovalCost;
        }

        // 失败码必须来自契约：拆空地 → NoBuildingAtCell；拆已恢复的草地 → NotARoad。
        CommandResult buildNoBuilding = buildCellX >= 0
            ? buildSim.Validate(new DemolishBuilding(buildCellX, buildCellY))
            : CommandResult.Fail(CommandError.NoBuildingAtCell);
        CommandResult buildNoRoad = roadCellX >= 0
            ? buildSim.Validate(new RemoveRoad(roadCellX, roadCellY))
            : CommandResult.Fail(CommandError.NotARoad);
        buildInvalidOk = buildNoBuilding.Error == CommandError.NoBuildingAtCell
            && buildNoRoad.Error == CommandError.NotARoad;

        bool buildAllOk = buildOk
            && buildPanelOk
            && buildModeOk
            && buildCancelOk
            && buildCategoryOk
            && buildDangerOk
            && buildCompactOk
            && buildPreviewOk
            && demolishOk
            && roadOk
            && roadRemoveOk
            && buildInvalidOk
            && buildRows == buildSim.Content.Buildings.Count;

        // —— 第 24 批：土地购买 / 清障（面板信号 → Validate → Execute → 地块/地图增量刷新）——
        bool landPanelOk = false;
        bool landBuyOk = false;
        bool landObstacleBlockedOk = false;
        bool landPreviousOk = false;
        bool landClearOk = false;
        bool landInvalidOk = false;
        bool landSaveOk = false;
        int landRows = 0;
        int landPlotsBefore = 0;
        int landPlotsAfter = 0;
        int landNodesBefore = 0;
        int landNodesAfter = 0;
        long landGoldBefore = 0;
        long landGoldAfterBuy = 0;
        long landGoldAfterClear = 0;
        long landCost = 0;
        long landClearCost = 0;
        int landObstaclesBefore = 0;
        int landObstaclesAfter = 0;
        string landBuyId = string.Empty;
        string landClearId = string.Empty;
        int landPurchasedHandle = -1;
        int landClearHandle = -1;
        CommandResult landBuyAgain = CommandResult.Fail(CommandError.AlreadyPurchased);
        CommandResult landClearAgain = CommandResult.Fail(CommandError.AlreadyCleared);
        CommandResult landNoObstacle = CommandResult.Fail(CommandError.NoObstacle);

        if (buildSim.Content.LandParcels.Count > 0)
        {
            _hud.OpenBuilds();
            landRows = _hud.LandRowCount;
            landPanelOk = _hud.BuildPanelOpen && landRows == buildSim.Content.LandParcels.Count;

            // 第一块：无山石、无前置，按钮可用；走面板信号 → Main → SimHost 的完整链路。
            for (int handle = 0; handle < buildSim.Content.LandParcels.Count && landBuyId.Length == 0; handle++)
            {
                LandParcelDef parcel = buildSim.Content.LandParcels[handle];
                if (buildSim.Validate(new BuyLand(parcel.Id)).IsSuccess
                    && _hud.LandBuyEnabled(parcel.Id))
                {
                    landBuyId = parcel.Id;
                    landPurchasedHandle = handle;
                }
            }

            // 再找一块带山石且未清障的地，验证 ObstacleInTheWay 与清障按钮消失。
            for (int handle = 0; handle < buildSim.Content.LandParcels.Count && landClearId.Length == 0; handle++)
            {
                LandParcelDef parcel = buildSim.Content.LandParcels[handle];
                if (parcel.Obstacle && _hud.LandClearVisible(parcel.Id))
                {
                    landClearId = parcel.Id;
                    landClearHandle = handle;
                }
            }

            if (landBuyId.Length > 0 && landClearId.Length > 0)
            {
                LandParcelDef buyDefinition = buildSim.Content.LandParcels[landPurchasedHandle];
                PlotSlotDef buySlot = buildSim.Content.Map.Plots[buyDefinition.PlotIndex];
                landCost = buyDefinition.Cost;
                landPlotsBefore = buildSim.World.Count<Soil>();
                landNodesBefore = _world.PlotCount;
                landGoldBefore = GoldOf(buildSim);

                _hud.PressLandBuy(landBuyId);
                landPlotsAfter = buildSim.World.Count<Soil>();
                landNodesAfter = _world.PlotCount;
                landGoldAfterBuy = GoldOf(buildSim);
                bool boughtState = buildSim.World.TryFind<LandParcelState>(
                        landPurchasedHandle, out EntityId landState)
                    && buildSim.World.TryGet(landState, out LandParcelState parcelState)
                    && parcelState.Purchased;
                bool plotAtSlot = TryFindPlotAt(buildSim, buySlot.X, buySlot.Y, out _);
                landBuyOk = !_hud.LandBuyEnabled(landBuyId)
                    && boughtState
                    && plotAtSlot
                    && landPlotsAfter == landPlotsBefore + 1
                    && landNodesAfter == landNodesBefore + 1
                    && landGoldBefore - landGoldAfterBuy == landCost;

                landBuyAgain = buildSim.Validate(new BuyLand(landBuyId));
                for (int handle = 0; handle < buildSim.Content.LandParcels.Count; handle++)
                {
                    if (buildSim.Validate(new BuyLand(buildSim.Content.LandParcels[handle].Id)).Error
                        == CommandError.PreviousPlotMissing)
                    {
                        landPreviousOk = true;
                        break;
                    }
                }

                landObstacleBlockedOk = buildSim.Validate(new BuyLand(landClearId)).Error
                    == CommandError.ObstacleInTheWay;

                LandParcelDef clearDefinition = buildSim.Content.LandParcels[landClearHandle];
                landClearCost = clearDefinition.ClearCost;
                landObstaclesBefore = _world.LandObstacleCount;
                _hud.PressLandClear(landClearId);
                landGoldAfterClear = GoldOf(buildSim);
                landObstaclesAfter = _world.LandObstacleCount;
                bool clearedState = buildSim.World.TryFind<ObstacleState>(
                        landClearHandle, out EntityId obstacleState)
                    && buildSim.World.TryGet(obstacleState, out ObstacleState obstacle)
                    && obstacle.Cleared;
                landClearOk = clearedState
                    && !_hud.LandClearVisible(landClearId)
                    && landObstaclesBefore >= 1
                    && landObstaclesAfter == landObstaclesBefore - 1
                    && landGoldAfterBuy - landGoldAfterClear == landClearCost;

                landClearAgain = buildSim.Validate(new ClearObstacle(landClearId));
                landNoObstacle = buildSim.Validate(new ClearObstacle(landBuyId));
                landInvalidOk = landBuyAgain.Error == CommandError.AlreadyPurchased
                    && landClearAgain.Error == CommandError.AlreadyCleared
                    && landNoObstacle.Error == CommandError.NoObstacle;

                if (_factory is not null && _content is not null)
                {
                    SimulationLoadResult landLoaded = _factory.Load(
                        _content,
                        buildSim.Save(),
                        DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    if (landLoaded.IsSuccess && landLoaded.Simulation is not null)
                    {
                        ISimulation loaded = landLoaded.Simulation;
                        bool loadedPurchased = loaded.World.TryFind<LandParcelState>(
                                landPurchasedHandle, out EntityId loadedLand)
                            && loaded.World.TryGet(loadedLand, out LandParcelState loadedLandState)
                            && loadedLandState.Purchased;
                        bool loadedCleared = loaded.World.TryFind<ObstacleState>(
                                landClearHandle, out EntityId loadedObstacle)
                            && loaded.World.TryGet(loadedObstacle, out ObstacleState loadedObstacleState)
                            && loadedObstacleState.Cleared;
                        landSaveOk = loaded.World.Count<Soil>() == landPlotsAfter
                            && loadedPurchased
                            && loadedCleared;
                    }
                }
            }
        }

        bool landAllOk = landPanelOk
            && landBuyOk
            && landObstacleBlockedOk
            && landPreviousOk
            && landClearOk
            && landInvalidOk
            && landSaveOk;

        // —— 第 25 批：工人雇佣 / 解雇 / 装备（面板信号 → Validate → Execute → 节点增量）——
        bool workerPanelOk = false;
        bool workerHireOk = false;
        bool workerEquipOk = false;
        bool workerFireOk = false;
        bool workerInvalidOk = false;
        bool workerSaveOk = false;
        int workerRows = 0;
        int workerHireRows = 0;
        int workerCountBefore = 0;
        int workerCountAfterHire = 0;
        int workerCountAfterFire = 0;
        int worldWorkersBefore = 0;
        int worldWorkersAfterHire = 0;
        int worldWorkersAfterFire = 0;
        int housingBefore = 0;
        int housingAfterHire = 0;
        int housingAfterFire = 0;
        long workerGoldBefore = 0;
        long workerGoldAfterHire = 0;
        long workerGoldAfterEquip = 0;
        long workerHireCost = 0;
        long workerEquipCost = 0;
        int workerHiredEvents = 0;
        int workerEquipEvents = 0;
        int workerFiredEvents = 0;
        int hiredWorkerId = 0;
        int hiredWorkerHandle = -1;
        int workerEquipHandle = -1;
        int workerEquipBonus = 0;
        string workerHireId = string.Empty;
        string workerEquipId = string.Empty;
        string workerRowName = string.Empty;
        string workerRowStatus = string.Empty;
        string workerRowEquip = string.Empty;
        CommandResult workerHireUnknown = CommandResult.Fail(CommandError.UnknownContent);
        CommandResult workerFireNonWorker = CommandResult.Fail(CommandError.NotAWorker);
        CommandResult workerEquipNonWorker = CommandResult.Fail(CommandError.NotAWorker);
        CommandResult workerEquipUnknown = CommandResult.Fail(CommandError.UnknownContent);
        CommandResult workerEquipAgain = CommandResult.Fail(CommandError.AlreadyEquipped);
        CommandResult workerHousingFull = CommandResult.Fail(CommandError.HousingFull);

        ISimulation workerSim = _simHost.Simulation;
        _hud.OpenWorkers();
        workerRows = _hud.WorkerRowCount;
        workerHireRows = _hud.WorkerHireRowCount;
        workerPanelOk = _hud.WorkerPanelOpen
            && workerHireRows == workerSim.Content.Workers.Count
            && workerRows == workerSim.Rules.Workers.WorkerCount();

        for (int handle = 0; handle < workerSim.Content.Workers.Count && workerHireId.Length == 0; handle++)
        {
            WorkerDef definition = workerSim.Content.Workers[handle];
            if (definition.IsRobot)
            {
                continue;
            }

            if (workerSim.Validate(new HireWorker(definition.Id)).IsSuccess
                && _hud.WorkerHireEnabled(definition.Id))
            {
                workerHireId = definition.Id;
                hiredWorkerHandle = handle;
            }
        }

        if (workerHireId.Length > 0)
        {
            WorkerDef definition = workerSim.Content.Workers[hiredWorkerHandle];
            workerHireCost = definition.HireCost;
            workerCountBefore = workerSim.World.Count<Worker>();
            worldWorkersBefore = _world.WorkerCount;
            housingBefore = workerSim.Rules.Workers.HousingUsed();
            workerGoldBefore = GoldOf(workerSim);
            var workerIdsBefore = new HashSet<int>();
            foreach (EntityId entity in workerSim.World.EntitiesWith<Worker>())
            {
                workerIdsBefore.Add(entity.Value);
            }

            void OnWorkerHired(int workerId, int workerHandle) => workerHiredEvents++;
            _simHost.WorkerHired += OnWorkerHired;
            _hud.PressWorkerHire(workerHireId);
            _simHost.WorkerHired -= OnWorkerHired;

            workerCountAfterHire = workerSim.World.Count<Worker>();
            worldWorkersAfterHire = _world.WorkerCount;
            housingAfterHire = workerSim.Rules.Workers.HousingUsed();
            workerGoldAfterHire = GoldOf(workerSim);

            foreach (EntityId entity in workerSim.World.EntitiesWith<Worker>())
            {
                if (!workerIdsBefore.Contains(entity.Value))
                {
                    hiredWorkerId = entity.Value;
                }
            }

            workerRowName = _hud.WorkerRowName(hiredWorkerId);
            workerRowStatus = _hud.WorkerRowStatus(hiredWorkerId);
            workerHireOk = hiredWorkerId != 0
                && workerHiredEvents == 1
                && workerCountAfterHire == workerCountBefore + 1
                && worldWorkersAfterHire == worldWorkersBefore + 1
                && housingAfterHire == housingBefore + 1
                && workerGoldBefore - workerGoldAfterHire == workerHireCost
                && workerRowName.Contains(definition.Name)
                && workerRowStatus.Length > 0
                && _hud.WorkerRowCount == workerCountAfterHire;

            for (int handle = 0; handle < workerSim.Content.Equipment.Count && workerEquipId.Length == 0; handle++)
            {
                EquipmentDef equipment = workerSim.Content.Equipment[handle];
                if (workerSim.Validate(new BuyEquipment(
                        new EntityId(hiredWorkerId),
                        equipment.Id)).IsSuccess)
                {
                    workerEquipId = equipment.Id;
                    workerEquipHandle = handle;
                    workerEquipCost = equipment.Cost;
                    workerEquipBonus = equipment.WorkBonusBp;
                }
            }

            if (workerEquipId.Length > 0)
            {
                workerHousingFull = workerSim.Validate(new HireWorker(workerHireId));
                workerHireUnknown = workerSim.Validate(new HireWorker("no_such_worker"));
                workerEquipUnknown = workerSim.Validate(new BuyEquipment(
                    new EntityId(hiredWorkerId), "no_such_equipment"));

                int nonWorkerPlot = FindEmptyPlotValue(workerSim);
                workerFireNonWorker = workerSim.Validate(new FireWorker(new EntityId(nonWorkerPlot)));
                workerEquipNonWorker = workerSim.Validate(new BuyEquipment(
                    new EntityId(nonWorkerPlot), workerEquipId));

                void OnWorkerEquip(int workerId, int equipmentHandle) => workerEquipEvents++;
                _simHost.WorkerEquipmentBought += OnWorkerEquip;
                _hud.PressWorkerEquip(hiredWorkerId, workerEquipId);
                _simHost.WorkerEquipmentBought -= OnWorkerEquip;

                workerGoldAfterEquip = GoldOf(workerSim);
                bool equipped = workerSim.World.TryGet(new EntityId(hiredWorkerId), out Worker equippedWorker)
                    && equippedWorker.EquipmentHandle == workerEquipHandle
                    && equippedWorker.WorkBonusBp == workerEquipBonus;
                workerRowEquip = _hud.WorkerRowEquipment(hiredWorkerId);
                workerEquipOk = equipped
                    && workerEquipEvents == 1
                    && workerGoldAfterHire - workerGoldAfterEquip == workerEquipCost
                    && workerRowEquip.Length > 0
                    && workerRowEquip != "无装备";

                workerEquipAgain = workerSim.Validate(new BuyEquipment(
                    new EntityId(hiredWorkerId), workerEquipId));

                if (_factory is not null && _content is not null)
                {
                    SimulationLoadResult workerLoaded = _factory.Load(
                        _content,
                        workerSim.Save(),
                        DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    if (workerLoaded.IsSuccess && workerLoaded.Simulation is not null)
                    {
                        ISimulation loaded = workerLoaded.Simulation;
                        bool loadedEquip = false;
                        foreach (EntityId entity in loaded.World.EntitiesWith<Worker>())
                        {
                            Worker saved = loaded.World.Get<Worker>(entity);
                            if (saved.EquipmentHandle == workerEquipHandle
                                && saved.WorkBonusBp == workerEquipBonus)
                            {
                                loadedEquip = true;
                            }
                        }

                        workerSaveOk = loaded.World.Count<Worker>() == workerCountAfterHire
                            && loadedEquip;
                    }
                }

                void OnWorkerFired(int workerId, int workerHandle) => workerFiredEvents++;
                _simHost.WorkerFired += OnWorkerFired;
                _hud.PressWorkerFire(hiredWorkerId);
                _simHost.WorkerFired -= OnWorkerFired;

                workerCountAfterFire = workerSim.World.Count<Worker>();
                worldWorkersAfterFire = _world.WorkerCount;
                housingAfterFire = workerSim.Rules.Workers.HousingUsed();
                workerFireOk = workerFiredEvents == 1
                    && !workerSim.World.Has<Worker>(new EntityId(hiredWorkerId))
                    && workerCountAfterFire == workerCountBefore
                    && worldWorkersAfterFire == worldWorkersBefore
                    && housingAfterFire == housingBefore
                    && _hud.WorkerRowCount == workerCountAfterFire;
            }

            workerInvalidOk = workerHireUnknown.Error == CommandError.UnknownContent
                && workerHousingFull.Error == CommandError.HousingFull
                && workerEquipUnknown.Error == CommandError.UnknownContent
                && workerEquipAgain.Error == CommandError.AlreadyEquipped
                && workerFireNonWorker.Error == CommandError.NotAWorker
                && workerEquipNonWorker.Error == CommandError.NotAWorker;
        }

        bool workerAllOk = workerPanelOk
            && workerHireOk
            && workerEquipOk
            && workerFireOk
            && workerInvalidOk
            && workerSaveOk;

        // —— 第 26 批：复耕 / 撂荒 / 种植计划 / 指定工人 ——
        ISimulation plotSim = _simHost.Simulation;
        int plotOpsPlot = FindEmptyPlotValue(plotSim);
        bool plotOpsPanelOk = false;
        bool plotFallowOk = false;
        bool plotTillOk = false;
        bool plotPlanOk = false;
        bool plotWorkerOk = false;
        bool plotSaveOk = false;
        bool plotOpsInvalidOk = false;
        int plotFallowEvents = 0;
        int plotTillEvents = 0;
        int plotPlanPlantedEvents = 0;
        long plotGoldBeforeFallow = 0;
        long plotGoldAfterFallow = 0;
        long plotGoldAfterTill = 0;
        long plotGoldBeforePlan = 0;
        long plotGoldAfterPlan = 0;
        long plotTickBeforePlan = 0;
        long plotTickAfterPlan = 0;
        long plotTillCost = plotSim.Content.Constants.TillCost;
        long plotSeedCost = 0;
        string plotPlanCropId = string.Empty;
        int plotPlanCropHandle = -1;
        int plotPreferredWorkerId = 0;
        int plotPlanItemCount = 0;
        int plotWorkerItemCount = 0;
        int plotExpectedPlanItems = 1;
        for (int handle = 0; handle < plotSim.Content.Crops.Count; handle++)
        {
            if (plotSim.Content.Crops[handle].Plantable)
            {
                plotExpectedPlanItems++;
            }
        }

        CommandResult plotFallowAgain = CommandResult.Fail(CommandError.None);
        CommandResult plotTillAgain = CommandResult.Fail(CommandError.None);
        CommandResult plotPlantFallowed = CommandResult.Fail(CommandError.None);
        CommandResult plotTillNotAPlot = CommandResult.Fail(CommandError.None);
        CommandResult plotPlanUnknown = CommandResult.Fail(CommandError.None);
        CommandResult plotWorkerNonWorker = CommandResult.Fail(CommandError.None);
        int plotPlanCropCandidates = 0;
        int plotWorkersBeforePlan = 0;
        bool plotPanelOpen = false;
        bool plotInfoEmpty = true;
        bool plotTillFlag = false;
        bool plotFallowFlag = false;
        bool plotHasSoil = false;
        bool plotProbeFallowed = false;
        CommandResult plotProbeFallow = CommandResult.Fail(CommandError.None);
        CommandResult plotProbeTill = CommandResult.Fail(CommandError.None);

        if (plotOpsPlot != 0)
        {
            for (int handle = 0; handle < plotSim.Content.Crops.Count; handle++)
            {
                CropDef definition = plotSim.Content.Crops[handle];
                if (!definition.Plantable)
                {
                    continue;
                }

                plotPlanCropCandidates++;
                if (plotPlanCropId.Length == 0
                    && plotSim.Validate(new SetPlotPlan(new EntityId(plotOpsPlot), definition.Id, true)).IsSuccess
                    && plotSim.Validate(new PlantCrop(new EntityId(plotOpsPlot), definition.Id)).IsSuccess)
                {
                    plotPlanCropId = definition.Id;
                    plotPlanCropHandle = handle;
                    plotSeedCost = definition.SeedCost;
                }
            }

            plotHasSoil = plotSim.World.TryGet(new EntityId(plotOpsPlot), out Soil probeSoil);
            plotProbeFallowed = plotHasSoil && probeSoil.Fallowed;
            plotProbeFallow = plotSim.Validate(new FallowPlot(new EntityId(plotOpsPlot)));
            plotProbeTill = plotSim.Validate(new TillPlot(new EntityId(plotOpsPlot)));
            _world.SelectPlot(plotOpsPlot);
            plotInfoEmpty = _world.GetPlotInfo(plotOpsPlot).IsEmpty;
            _hud.ShowPlot(_world.GetPlotInfo(plotOpsPlot));
            plotPanelOpen = _hud.PlotPanelOpen;
            plotTillFlag = _hud.PlotTillEnabled;
            plotFallowFlag = _hud.PlotFallowEnabled;
            plotPlanItemCount = _hud.PlotPlanItemCount;
            plotWorkerItemCount = _hud.PlotWorkerItemCount;
            plotOpsPanelOk = _hud.PlotPanelOpen
                && !_hud.PlotTillEnabled
                && _hud.PlotFallowEnabled
                && _hud.PlotPlanOpsEnabled
                && _hud.PlotWorkerOpsEnabled
                && plotPlanItemCount == plotExpectedPlanItems
                && plotWorkerItemCount == plotSim.Rules.Workers.WorkerCount() + 1;

            plotGoldBeforeFallow = GoldOf(plotSim);
            void OnPlotFallowed(int plotId) => plotFallowEvents++;
            _simHost.PlotFallowed += OnPlotFallowed;
            _hud.PressFallowPlot();
            _simHost.PlotFallowed -= OnPlotFallowed;
            plotGoldAfterFallow = GoldOf(plotSim);
            bool fallowed = plotSim.World.TryGet(new EntityId(plotOpsPlot), out Soil fallowSoil)
                && fallowSoil.Fallowed;
            plotFallowAgain = plotSim.Validate(new FallowPlot(new EntityId(plotOpsPlot)));
            plotPlantFallowed = plotSim.Validate(new PlantCrop(new EntityId(plotOpsPlot), plotPlanCropId));
            plotFallowOk = fallowed
                && plotFallowEvents == 1
                && plotGoldAfterFallow == plotGoldBeforeFallow
                && !_hud.PlotFallowEnabled
                && _hud.PlotTillEnabled
                && plotFallowAgain.Error == CommandError.PlotFallowed
                && plotPlantFallowed.Error == CommandError.PlotFallowed;

            void OnPlotTilled(int plotId) => plotTillEvents++;
            _simHost.PlotTilled += OnPlotTilled;
            _hud.PressTillPlot();
            _simHost.PlotTilled -= OnPlotTilled;
            plotGoldAfterTill = GoldOf(plotSim);
            bool tilled = plotSim.World.TryGet(new EntityId(plotOpsPlot), out Soil tillSoil)
                && !tillSoil.Fallowed;
            plotTillAgain = plotSim.Validate(new TillPlot(new EntityId(plotOpsPlot)));
            plotTillNotAPlot = plotSim.Validate(new TillPlot(new EntityId(999999)));
            plotTillOk = tilled
                && plotTillEvents == 1
                && plotGoldBeforeFallow - plotGoldAfterTill == plotTillCost
                && _hud.PlotTillEnabled == false
                && _hud.PlotFallowEnabled
                && plotTillAgain.Error == CommandError.PlotNotFallowed
                && plotTillNotAPlot.Error == CommandError.NotAPlot;

            if (plotPlanCropId.Length > 0)
            {
                int firstWorker = 0;
                var workerValues = new List<int>();
                foreach (EntityId entity in plotSim.World.EntitiesWith<Worker>())
                {
                    workerValues.Add(entity.Value);
                }

                workerValues.Sort();
                if (workerValues.Count > 0)
                {
                    firstWorker = workerValues[0];
                }

                plotWorkersBeforePlan = workerValues.Count;
                plotGoldBeforePlan = GoldOf(plotSim);
                plotTickBeforePlan = plotSim.Tick;

                void OnPlanPlanted(int plotId, int cropHandle)
                {
                    if (plotId == plotOpsPlot && cropHandle == plotPlanCropHandle)
                    {
                        plotPlanPlantedEvents++;
                    }
                }

                _hud.SelectPlotPlan(plotPlanCropId);
                if (firstWorker != 0)
                {
                    _hud.SelectPreferredWorker(firstWorker);
                    plotPreferredWorkerId = firstWorker;
                }

                bool planWritten = plotSim.World.TryGet(new EntityId(plotOpsPlot), out PlotPlan plan)
                    && plan.Enabled
                    && plan.CropHandle == plotPlanCropHandle
                    && (firstWorker == 0 || plan.PreferredWorker.Value == firstWorker);

                _simHost.CropPlanted += OnPlanPlanted;
                for (int step = 0; step < 180; step++)
                {
                    if (plotSim.World.Has<Crop>(new EntityId(plotOpsPlot)))
                    {
                        break;
                    }

                    _simHost.StepTicks(1);
                }

                _simHost.CropPlanted -= OnPlanPlanted;
                plotGoldAfterPlan = GoldOf(plotSim);
                plotTickAfterPlan = plotSim.Tick;
                long crossedDays = (plotTickAfterPlan / plotSim.Calendar.TicksPerDay)
                    - (plotTickBeforePlan / plotSim.Calendar.TicksPerDay);
                bool sowed = plotSim.World.TryGet(new EntityId(plotOpsPlot), out Crop plannedCrop)
                    && plannedCrop.CropHandle == plotPlanCropHandle;
                bool byWorker = false;
                if (sowed && firstWorker != 0)
                {
                    foreach (EntityId entity in plotSim.World.EntitiesWith<Worker>())
                    {
                        if (entity.Value == firstWorker
                            && plotSim.World.TryGet(entity, out Worker sowedWorker)
                            && sowedWorker.Plot.Value == plotOpsPlot
                            && sowedWorker.Task == WorkKind.Sow)
                        {
                            byWorker = true;
                        }
                    }
                }

                plotPlanOk = planWritten
                    && sowed
                    && byWorker
                    && plotPlanPlantedEvents == 1
                    // dev 每跨一天发 10 金；把跨日收入扣掉后，金币差必须正好是种子费。
                    && plotGoldBeforePlan - plotGoldAfterPlan == plotSeedCost - crossedDays * 10
                    && plotSim.World.TryGet(new EntityId(plotOpsPlot), out PlotPlan stillPlan)
                    && stillPlan.Enabled;
                plotWorkerOk = firstWorker != 0
                    && plotSim.World.TryGet(new EntityId(plotOpsPlot), out PlotPlan workerPlan)
                    && workerPlan.PreferredWorker.Value == firstWorker
                    && plotSim.World.Has<Worker>(workerPlan.PreferredWorker)
                    && _hud.PlotWorkerItemCount == plotWorkersBeforePlan + 1;

                if (_factory is not null && _content is not null)
                {
                    SimulationLoadResult plotLoaded = _factory.Load(
                        _content,
                        plotSim.Save(),
                        DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    if (plotLoaded.IsSuccess && plotLoaded.Simulation is not null)
                    {
                        plotSaveOk = plotLoaded.Simulation.World.TryGet(
                                new EntityId(plotOpsPlot),
                                out PlotPlan loadedPlan)
                            && loadedPlan.Enabled
                            && loadedPlan.CropHandle == plotPlanCropHandle
                            && !loadedPlan.PreferredWorker.IsNone
                            && plotLoaded.Simulation.World.Has<Worker>(loadedPlan.PreferredWorker);
                    }
                }
            }

            plotPlanUnknown = plotSim.Validate(
                new SetPlotPlan(new EntityId(plotOpsPlot), "no_such_crop", true));
            plotWorkerNonWorker = plotSim.Validate(
                new SetPreferredWorker(new EntityId(plotOpsPlot), new EntityId(plotOpsPlot)));
            plotOpsInvalidOk = plotPlanUnknown.Error == CommandError.UnknownContent
                && plotWorkerNonWorker.Error == CommandError.NotAWorker;
        }

        bool plotOpsAllOk = plotOpsPlot != 0
            && plotOpsPanelOk
            && plotFallowOk
            && plotTillOk
            && plotPlanOk
            && plotWorkerOk
            && plotSaveOk
            && plotOpsInvalidOk;

        // —— 第 27 批：加工配方 / 组合配方（面板信号 → Validate → Execute → 事件/入仓）——
        ISimulation craftSim = _simHost.Simulation;
        _hud.OpenBuilds();
        bool craftPanelOk = _hud.BuildPanelOpen
            && _hud.FactoryRecipeRowCount == craftSim.Content.FactoryRecipes.Count
            && _hud.CombinationRecipeRowCount == craftSim.Content.CombinationRecipes.Count;

        string craftFactoryId = string.Empty;
        FactoryRecipeDef? craftFactoryRecipe = null;
        int craftFactoryHandle = -1;
        for (int handle = 0; handle < craftSim.Content.FactoryRecipes.Count; handle++)
        {
            FactoryRecipeDef definition = craftSim.Content.FactoryRecipes[handle];
            if (craftSim.Validate(new StartFactoryJob(definition.Id)).IsSuccess
                && _hud.FactoryRecipeEnabled(definition.Id))
            {
                craftFactoryId = definition.Id;
                craftFactoryRecipe = definition;
                craftFactoryHandle = handle;
                break;
            }
        }

        bool craftFactoryTextOk = false;
        bool craftFactoryStarted = false;
        bool craftFactoryDone = false;
        bool craftCombineOk = false;
        bool craftCombineTextOk = false;
        bool craftInvalidOk = false;
        bool craftSaveOk = false;
        int craftInputBefore = 0;
        int craftInputAfterStart = 0;
        int craftOutputBefore = 0;
        int craftOutputAfter = 0;
        int craftActiveBefore = 0;
        int craftActiveAfterStart = 0;
        int craftActiveAfterDone = 0;
        int craftStartedEvents = 0;
        int craftCompletedEvents = 0;
        int craftCombineEvents = 0;
        int craftCombineQuality = -1;
        int craftCombineUnits = 0;
        int craftInputHandle = -1;
        int craftOutputHandle = -1;
        int craftInputUnits = 0;
        int craftOutputUnits = 0;
        string craftCombineId = string.Empty;
        string craftCombineText = string.Empty;
        long craftCombineGoldBefore = 0;
        long craftCombineGoldAfter = 0;
        CommandResult craftFactoryLocked = CommandResult.Fail(CommandError.None);
        CommandResult craftFactoryUnknown = CommandResult.Fail(CommandError.None);
        CommandResult craftCombineUnknown = CommandResult.Fail(CommandError.None);
        CommandResult craftCombineAgain = CommandResult.Fail(CommandError.None);

        if (craftFactoryRecipe is not null && craftFactoryRecipe.Inputs.Count > 0)
        {
            craftInputUnits = craftFactoryRecipe.Inputs[0].Units;
            craftSim.Content.Crops.TryGetHandle(
                craftFactoryRecipe.Inputs[0].Crop,
                out craftInputHandle);
            craftSim.Content.Crops.TryGetHandle(craftFactoryRecipe.OutputCrop, out craftOutputHandle);
            craftOutputUnits = craftFactoryRecipe.OutputUnits;
            craftInputBefore = craftSim.Rules.Inventory.CountUnits(craftInputHandle);
            craftOutputBefore = craftSim.Rules.Inventory.CountUnits(craftOutputHandle);
            craftActiveBefore = CountActiveFactoryJobs(craftSim);
            var factoryInputHandles = new int[craftFactoryRecipe.Inputs.Count];
            var factoryInputBefore = new int[craftFactoryRecipe.Inputs.Count];
            for (int i = 0; i < craftFactoryRecipe.Inputs.Count; i++)
            {
                craftSim.Content.Crops.TryGetHandle(
                    craftFactoryRecipe.Inputs[i].Crop,
                    out factoryInputHandles[i]);
                factoryInputBefore[i] = craftSim.Rules.Inventory.CountUnits(factoryInputHandles[i]);
            }

            void OnCraftStarted(int jobId, int recipeHandle)
            {
                if (recipeHandle == craftFactoryHandle)
                {
                    craftStartedEvents++;
                }
            }

            _simHost.FactoryJobStarted += OnCraftStarted;
            _hud.PressFactoryRecipe(craftFactoryId);
            _simHost.FactoryJobStarted -= OnCraftStarted;
            craftInputAfterStart = craftSim.Rules.Inventory.CountUnits(craftInputHandle);
            craftActiveAfterStart = CountActiveFactoryJobs(craftSim);
            craftFactoryLocked = craftSim.Validate(new StartFactoryJob(craftFactoryId));
            bool factoryInputsDeducted = true;
            for (int i = 0; i < craftFactoryRecipe.Inputs.Count; i++)
            {
                factoryInputsDeducted &= craftSim.Rules.Inventory.CountUnits(factoryInputHandles[i])
                    == factoryInputBefore[i] - craftFactoryRecipe.Inputs[i].Units;
            }

            craftFactoryStarted = craftStartedEvents == 1
                && craftActiveAfterStart == craftActiveBefore + 1
                && craftInputAfterStart == craftInputBefore - craftInputUnits
                && factoryInputsDeducted
                && craftFactoryLocked.Error == CommandError.RecipeLocked
                && !_hud.FactoryRecipeEnabled(craftFactoryId);

            void OnCraftCompleted(int cropHandle, int units)
            {
                if (cropHandle == craftOutputHandle)
                {
                    craftCompletedEvents++;
                }
            }

            _simHost.FactoryJobCompleted += OnCraftCompleted;
            _simHost.StepTicks(craftFactoryRecipe.DurationTicks + 1);
            _simHost.FactoryJobCompleted -= OnCraftCompleted;
            craftOutputAfter = craftSim.Rules.Inventory.CountUnits(craftOutputHandle);
            craftActiveAfterDone = CountActiveFactoryJobs(craftSim);
            craftFactoryDone = craftCompletedEvents == 1
                && craftOutputAfter == craftOutputBefore + craftOutputUnits
                && craftActiveAfterDone == craftActiveBefore
                && _hud.FactoryRecipeEnabled(craftFactoryId);

            string inputName = craftInputHandle >= 0
                ? craftSim.Content.Crops[craftInputHandle].Name
                : string.Empty;
            string outputName = craftOutputHandle >= 0
                ? craftSim.Content.Crops[craftOutputHandle].Name
                : string.Empty;
            string factoryText = _hud.FactoryRecipeText(craftFactoryId);
            craftFactoryTextOk = factoryText.Contains(inputName, StringComparison.Ordinal)
                && factoryText.Contains(outputName, StringComparison.Ordinal)
                && factoryText.Contains("小时", StringComparison.Ordinal);
        }

        for (int handle = 0; handle < craftSim.Content.CombinationRecipes.Count; handle++)
        {
            CombinationRecipeDef definition = craftSim.Content.CombinationRecipes[handle];
            if (craftSim.Validate(new Combine(definition.Id)).IsSuccess
                && _hud.CombineEnabled(definition.Id))
            {
                craftCombineId = definition.Id;
                break;
            }
        }

        if (craftCombineId.Length > 0
            && craftSim.Content.CombinationRecipes.TryGet(
                craftCombineId,
                out CombinationRecipeDef? combineRecipe,
                out int combineHandle)
            && combineRecipe is not null)
        {
            var stockBefore = new int[combineRecipe.Inputs.Count];
            var stockAfter = new int[combineRecipe.Inputs.Count];
            var cropHandles = new int[combineRecipe.Inputs.Count];
            for (int i = 0; i < combineRecipe.Inputs.Count; i++)
            {
                craftSim.Content.Crops.TryGetHandle(combineRecipe.Inputs[i].Crop, out cropHandles[i]);
                stockBefore[i] = craftSim.Rules.Inventory.CountUnits(cropHandles[i]);
            }

            craftSim.Content.Crops.TryGetHandle(combineRecipe.OutputCrop, out int combineOutputHandle);
            int combineOutputBefore = craftSim.Rules.Inventory.CountUnits(combineOutputHandle);
            craftCombineGoldBefore = GoldOf(craftSim);

            void OnCombined(int recipeHandle, int cropHandle, int units, int quality)
            {
                if (recipeHandle == combineHandle)
                {
                    craftCombineEvents++;
                    craftCombineQuality = quality;
                    craftCombineUnits = units;
                }
            }

            _simHost.Combined += OnCombined;
            _hud.PressCombineRecipe(craftCombineId);
            _simHost.Combined -= OnCombined;
            craftCombineGoldAfter = GoldOf(craftSim);
            for (int i = 0; i < combineRecipe.Inputs.Count; i++)
            {
                stockAfter[i] = craftSim.Rules.Inventory.CountUnits(cropHandles[i]);
            }

            int combineOutputAfter = craftSim.Rules.Inventory.CountUnits(combineOutputHandle);
            craftCombineAgain = craftSim.Validate(new Combine(craftCombineId));
            bool inputsConsumed = true;
            for (int i = 0; i < combineRecipe.Inputs.Count; i++)
            {
                inputsConsumed &= stockAfter[i] == stockBefore[i] - combineRecipe.Inputs[i].Units;
            }

            craftCombineOk = craftCombineEvents == 1
                && craftCombineUnits == combineRecipe.OutputUnits
                && craftCombineQuality == 0
                && inputsConsumed
                && combineOutputAfter == combineOutputBefore + combineRecipe.OutputUnits
                && craftCombineGoldBefore - craftCombineGoldAfter == combineRecipe.GoldCost
                && craftCombineAgain.Error == CommandError.MissingIngredient
                && !_hud.CombineEnabled(craftCombineId);

            string outputName = combineRecipe.OutputCrop;
            if (craftSim.Content.Crops.TryGet(combineRecipe.OutputCrop, out CropDef? outputDef, out _)
                && outputDef is not null)
            {
                outputName = outputDef.Name;
            }

            craftCombineText = _hud.CombinationRecipeText(craftCombineId);
            bool inputNamesOk = true;
            for (int i = 0; i < combineRecipe.Inputs.Count; i++)
            {
                string inputName = combineRecipe.Inputs[i].Crop;
                if (craftSim.Content.Crops.TryGet(
                        combineRecipe.Inputs[i].Crop,
                        out CropDef? inputDef,
                        out _)
                    && inputDef is not null)
                {
                    inputName = inputDef.Name;
                }

                inputNamesOk &= craftCombineText.Contains(inputName, StringComparison.Ordinal);
            }

            craftCombineTextOk = inputNamesOk
                && craftCombineText.Contains(outputName, StringComparison.Ordinal)
                && craftCombineText.Contains(combineRecipe.GoldCost + " 金", StringComparison.Ordinal);
        }

        craftFactoryUnknown = craftSim.Validate(new StartFactoryJob("no_such_recipe"));
        craftCombineUnknown = craftSim.Validate(new Combine("no_such_recipe"));
        craftInvalidOk = craftFactoryUnknown.Error == CommandError.UnknownContent
            && craftCombineUnknown.Error == CommandError.UnknownContent;

        if (craftOutputHandle >= 0 && _factory is not null && _content is not null)
        {
            SimulationLoadResult craftLoaded = _factory.Load(
                _content,
                craftSim.Save(),
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (craftLoaded.IsSuccess && craftLoaded.Simulation is not null)
            {
                int loadedOutput = craftLoaded.Simulation.Rules.Inventory.CountUnits(craftOutputHandle);
                int currentOutput = craftSim.Rules.Inventory.CountUnits(craftOutputHandle);
                bool loadedCombine = craftCombineId.Length == 0;
                if (craftCombineId.Length > 0
                    && craftSim.Content.CombinationRecipes.TryGet(
                        craftCombineId,
                        out CombinationRecipeDef? loadedRecipe,
                        out _)
                    && loadedRecipe is not null)
                {
                    craftSim.Content.Crops.TryGetHandle(
                        loadedRecipe.OutputCrop,
                        out int loadedCombineHandle);
                    loadedCombine = craftLoaded.Simulation.Rules.Inventory.CountUnits(loadedCombineHandle) >= 1;
                }

                craftSaveOk = loadedOutput == currentOutput && loadedCombine;
            }
        }

        bool craftAllOk = craftPanelOk
            && craftFactoryTextOk
            && craftFactoryStarted
            && craftFactoryDone
            && craftCombineOk
            && craftCombineTextOk
            && craftInvalidOk
            && craftSaveOk;

        // —— 采集 / 车辆（第 28 批）——
        // 盘点前的存档往返已把 SimHost 重绑到读档实例，后面的断言必须查活动实例；
        // 仍用 RunSmoke 入参会读到重绑前的旧世界（仓库存量 / 采集点 / 车辆全对不上）。
        ISimulation live = _simHost.Simulation;
        // 面板行数直接等于内容表；行文案只读内容名与 Validate / Rules 结果。
        int gatherRowCount = _hud.GatherRowCount;
        int vehicleRowCount = _hud.VehicleRowCount;
        bool gatherPanelOk = gatherRowCount == live.Content.GatheringNodes.Count
            && vehicleRowCount == live.Content.Vehicles.Count
            && gatherRowCount == 3
            && vehicleRowCount == 2;
        live.Content.GatheringNodes.TryGet("oak_grove", out GatheringNodeDef? oakDef, out int oakHandle);
        live.Content.GatheringNodes.TryGet("stone_pit", out GatheringNodeDef? stoneDef, out _);
        live.Content.GatheringNodes.TryGet("maple_grove", out GatheringNodeDef? mapleDef, out int mapleHandle);
        live.Content.Vehicles.TryGet("handcart", out VehicleDef? cartDef, out int cartHandle);
        bool gatherTextOk = oakDef is not null && stoneDef is not null && mapleDef is not null
            && _hud.GatherRowText("oak_grove").Contains(oakDef.Name, StringComparison.Ordinal)
            && _hud.GatherRowText("stone_pit").Contains(stoneDef.Name, StringComparison.Ordinal)
            && _hud.GatherRowText("maple_grove").Contains(mapleDef.Name, StringComparison.Ordinal);
        bool vehicleTextOk = cartDef is not null
            && _hud.VehicleRowText("handcart").Contains(cartDef.Name, StringComparison.Ordinal)
            && _hud.VehicleRowText("handcart").Contains("载重", StringComparison.Ordinal);

        _hud.OpenGathering();
        bool gatherOpenOk = _hud.GatherPanelOpen && _hud.GatherEnabled("oak_grove");
        live.Content.Crops.TryGetHandle("apple", out int appleHandle);
        long gatherGoldBefore = GoldOf(live);
        int gatherEvents = 0;
        int gatherUnits = 0;
        long gatherGold = 0;
        void OnGathered(int nodeHandle, int cropHandle, int units, long gold)
        {
            if (nodeHandle == oakHandle)
            {
                gatherEvents++;
                gatherUnits = units;
                gatherGold = gold;
            }
        }

        int appleBefore = live.Rules.Inventory.CountUnits(appleHandle);
        _simHost.Gathered += OnGathered;
        _hud.PressGather("oak_grove");
        _simHost.Gathered -= OnGathered;
        int appleAfter = live.Rules.Inventory.CountUnits(appleHandle);
        bool gatherOneOk = oakDef is not null
            && gatherEvents == 1
            && gatherUnits == live.Content.Tuning.Gather.UnitsPerGather
            && appleAfter == appleBefore + gatherUnits
            && GoldOf(live) - gatherGoldBefore == oakDef.GatherGold
            && gatherGold == oakDef.GatherGold
            && _hud.GatherRowText("oak_grove").Contains("可采 2/3", StringComparison.Ordinal)
            && _hud.GatherEnabled("oak_grove");

        // 采空：Validate 报 NodeNotReady、按钮禁用、行显示冷却；推进再生 tick 后恢复可采。
        for (int i = 0; i < 8 && _hud.GatherEnabled("oak_grove"); i++)
        {
            _hud.PressGather("oak_grove");
        }

        CommandResult oakEmpty = live.Validate(new Gather("oak_grove"));
        long regrowTicks = live.Rules.Production.NodeTicksUntilRegrow(oakHandle);
        bool gatherEmptyOk = oakEmpty.Error == CommandError.NodeNotReady
            && !_hud.GatherEnabled("oak_grove")
            && live.Rules.Production.NodeRemaining(oakHandle) == 0
            && regrowTicks > 0
            && _hud.GatherRowText("oak_grove").Contains("冷却", StringComparison.Ordinal);
        _simHost.StepTicks((int)regrowTicks + 1);
        _hud.RefreshGathering();
        bool gatherRegrowOk = live.Rules.Production.IsNodeReady(oakHandle)
            && _hud.GatherEnabled("oak_grove")
            && _hud.GatherRowText("oak_grove").Contains("可采", StringComparison.Ordinal);

        // 季节闸门只由 Validate 表达：内容表声明不在当季时必须是 SeasonClosed。
        bool mapleClosed = mapleDef is not null
            && mapleDef.Seasons.Count > 0
            && !mapleDef.Seasons.Contains(live.Date.SeasonIndex);
        CommandResult mapleCheck = live.Validate(new Gather("maple_grove"));
        bool seasonOk = mapleClosed
            ? mapleCheck.Error == CommandError.SeasonClosed
                && !_hud.GatherEnabled("maple_grove")
                && _hud.GatherRowText("maple_grove").Contains("季节关闭", StringComparison.Ordinal)
            : mapleCheck.IsSuccess;
        CommandResult gatherUnknown = live.Validate(new Gather("no_such_node"));
        bool gatherInvalidOk = gatherUnknown.Error == CommandError.UnknownContent;
        _hud.CloseGathering();
        bool gatherAllOk = gatherPanelOk
            && gatherTextOk
            && gatherOpenOk
            && gatherOneOk
            && gatherEmptyOk
            && gatherRegrowOk
            && seasonOk
            && gatherInvalidOk;

        // 买车 → 重复购买 AlreadyOwned → 升级到 2 级；载重与费用全部取 Rules。
        _hud.OpenVehicles();
        int vehicleWorldBefore = _world.VehicleCount;
        long vehicleGoldBefore = GoldOf(live);
        int vehicleBuyEvents = 0;
        void OnVehicleBought(int vehicleValue, int vehicleHandle) => vehicleBuyEvents++;
        _simHost.VehicleBought += OnVehicleBought;
        _hud.PressBuyVehicle("handcart");
        _simHost.VehicleBought -= OnVehicleBought;
        int handcartValue = _hud.OwnedVehicleValue("handcart");
        CommandResult cartAgain = live.Validate(new BuyVehicle("handcart"));
        int cartCapacity = handcartValue != 0
            ? live.Rules.Production.VehicleCapacity(new EntityId(handcartValue))
            : 0;
        bool vehicleBuyOk = cartDef is not null
            && vehicleBuyEvents == 1
            && vehicleGoldBefore - GoldOf(live) == cartDef.BuyCost
            && _world.VehicleCount == vehicleWorldBefore + 1
            && cartCapacity == cartDef.Capacity
            && _hud.VehicleRowText("handcart").Contains("Lv 1", StringComparison.Ordinal)
            && !_hud.VehicleBuyEnabled("handcart")
            && _hud.VehicleUpgradeEnabled("handcart")
            && cartAgain.Error == CommandError.AlreadyOwned;

        long upgradeGoldBefore = GoldOf(live);
        long upgradeCost = handcartValue != 0
            ? live.Rules.Production.VehicleUpgradeCost(new EntityId(handcartValue))
            : -1;
        int vehicleUpgradeEvents = 0;
        int vehicleUpgradeLevel = 0;
        void OnVehicleUpgraded(int vehicleValue, int level)
        {
            if (vehicleValue == handcartValue)
            {
                vehicleUpgradeEvents++;
                vehicleUpgradeLevel = level;
            }
        }

        _simHost.VehicleUpgraded += OnVehicleUpgraded;
        _hud.PressUpgradeVehicle("handcart");
        _simHost.VehicleUpgraded -= OnVehicleUpgraded;
        int cartCapacityAfter = handcartValue != 0
            ? live.Rules.Production.VehicleCapacity(new EntityId(handcartValue))
            : 0;
        bool vehicleUpgradeOk = cartDef is not null
            && vehicleUpgradeEvents == 1
            && vehicleUpgradeLevel == 2
            && upgradeCost > 0
            && upgradeGoldBefore - GoldOf(live) == upgradeCost
            && cartCapacityAfter == cartCapacity + cartDef.UpgradeCapacity
            && _hud.VehicleRowText("handcart").Contains("Lv 2", StringComparison.Ordinal)
            && _hud.VehicleUpgradeEnabled("handcart")
            && !_hud.VehicleBuyEnabled("handcart");
        CommandResult vehicleUnknown = live.Validate(new BuyVehicle("no_such_vehicle"));
        bool vehicleInvalidOk = vehicleUnknown.Error == CommandError.UnknownContent;
        _hud.CloseVehicles();

        // 存档往返：采集点剩余次数与车辆等级都要保留。
        bool gatherSaveOk = false;
        if (_factory is not null && _content is not null)
        {
            SimulationLoadResult gatherLoaded = _factory.Load(
                _content,
                live.Save(),
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (gatherLoaded.IsSuccess && gatherLoaded.Simulation is not null)
            {
                bool vehicleSaved = false;
                foreach (EntityId entity in gatherLoaded.Simulation.World.EntitiesWith<Vehicle>())
                {
                    Vehicle loadedVehicle = gatherLoaded.Simulation.World.Get<Vehicle>(entity);
                    if (loadedVehicle.VehicleHandle == cartHandle && loadedVehicle.Level == 2)
                    {
                        vehicleSaved = true;
                    }
                }

                gatherSaveOk = gatherLoaded.Simulation.Rules.Production.NodeRemaining(oakHandle)
                        == live.Rules.Production.NodeRemaining(oakHandle)
                    && vehicleSaved;
            }
        }

        bool vehicleAllOk = vehicleTextOk
            && vehicleBuyOk
            && vehicleUpgradeOk
            && vehicleInvalidOk
            && gatherSaveOk;

        // —— 执照 / 研究（第 29 批）——
        // 先补金币，避免前面的长链路把余额花光导致购买断言依赖运行顺序。
        live.Execute(new GrantGold(5000));
        int licenseRows = _hud.LicenseRowCount;
        int researchRows = _hud.ResearchRowCount;
        _hud.OpenGrowth();
        bool growthPanelOk = _hud.GrowthPanelOpen
            && licenseRows == live.Content.Licenses.Count
            && researchRows == live.Content.Research.Count
            && licenseRows == 3
            && researchRows == 4;
        live.Content.Crops.TryGet("strawberry", out CropDef? strawberryDef, out int strawberryHandle);
        live.Content.Licenses.TryGet(
            "strawberry_license",
            out LicenseDef? strawberryLicense,
            out int strawberryLicenseHandle);
        bool growthTextOk = strawberryDef is not null
            && strawberryLicense is not null
            && _hud.LicenseRowText("strawberry_license").Contains(
                strawberryLicense.Name,
                StringComparison.Ordinal)
            && _hud.LicenseRowText("strawberry_license").Contains(
                "覆盖作物 " + strawberryDef.Name,
                StringComparison.Ordinal)
            && _hud.LicenseRowText("strawberry_license").Contains(
                strawberryLicense.Cost + " 金",
                StringComparison.Ordinal);

        int licensePlot = FindEmptyPlotValue(live);
        CommandResult strawberryLocked = licensePlot != 0
            ? live.Validate(new PlantCrop(new EntityId(licensePlot), "strawberry"))
            : CommandResult.Fail(CommandError.NotAPlot);
        bool licenseLockedOk = strawberryDef is not null
            && strawberryLicense is not null
            && strawberryHandle >= 0
            && licensePlot != 0
            && strawberryLocked.Error == CommandError.CropLocked
            && _hud.LicenseBuyEnabled("strawberry_license");

        long licenseGoldBefore = GoldOf(live);
        int licenseEvents = 0;
        int licenseEventHandle = -1;
        void OnLicensePurchased(int licenseHandle)
        {
            if (licenseHandle == strawberryLicenseHandle)
            {
                licenseEvents++;
                licenseEventHandle = licenseHandle;
            }
        }

        _simHost.LicensePurchased += OnLicensePurchased;
        _hud.PressLicenseBuy("strawberry_license");
        _simHost.LicensePurchased -= OnLicensePurchased;
        long licenseGoldAfterBuy = GoldOf(live);
        bool licenseUnlocked = strawberryLicense is not null
            && live.Rules.Unlocks.IsLicenseUnlocked(strawberryLicenseHandle);
        CommandResult strawberryPlantAfter = licensePlot != 0 && licenseUnlocked
            ? live.Validate(new PlantCrop(new EntityId(licensePlot), "strawberry"))
            : CommandResult.Fail(CommandError.CropLocked);
        bool strawberryPlanted = licensePlot != 0
            && strawberryPlantAfter.IsSuccess
            && live.Execute(new PlantCrop(new EntityId(licensePlot), "strawberry")).IsSuccess;
        bool licenseBuyOk = strawberryLicense is not null
            && licenseEvents == 1
            && licenseEventHandle == strawberryLicenseHandle
            && licenseGoldBefore - licenseGoldAfterBuy == strawberryLicense.Cost
            && licenseUnlocked
            && strawberryPlanted
            && !_hud.LicenseBuyEnabled("strawberry_license")
            && _hud.LicenseRowText("strawberry_license").Contains(
                "已解锁",
                StringComparison.Ordinal);

        CommandResult researchPrerequisiteBlocked =
            live.Validate(new PurchaseResearch("carrot_breed"));
        bool researchPrerequisiteOk = researchPrerequisiteBlocked.Error
                == CommandError.PrerequisiteNotMet
            && !_hud.ResearchBuyEnabled("carrot_breed")
            && _hud.ResearchRowText("carrot_breed").Contains(
                "前置 土壤学 未满足",
                StringComparison.Ordinal)
            && _hud.ResearchBuyEnabled("soil_study");

        long researchGoldBefore = GoldOf(live);
        int soilEvents = 0;
        void OnSoilPurchased(int researchHandle)
        {
            if (live.Content.Research.TryGet("soil_study", out _, out int soilStudyHandle)
                && researchHandle == soilStudyHandle)
            {
                soilEvents++;
            }
        }

        _simHost.ResearchPurchased += OnSoilPurchased;
        _hud.PressResearchBuy("soil_study");
        _simHost.ResearchPurchased -= OnSoilPurchased;
        live.Content.Research.TryGet("soil_study", out ResearchDef? soilDefinition, out int soilHandle);
        bool soilUnlocked = live.Rules.Unlocks.IsResearchUnlocked(soilHandle);
        int carrotResearchEvents = 0;
        void OnCarrotResearchPurchased(int researchHandle)
        {
            if (live.Content.Research.TryGet("carrot_breed", out _, out int carrotHandle)
                && researchHandle == carrotHandle)
            {
                carrotResearchEvents++;
            }
        }

        _simHost.ResearchPurchased += OnCarrotResearchPurchased;
        _hud.PressResearchBuy("carrot_breed");
        _simHost.ResearchPurchased -= OnCarrotResearchPurchased;
        live.Content.Research.TryGet(
            "carrot_breed",
            out ResearchDef? carrotDefinition,
            out int carrotResearchHandle);
        long researchGoldAfterBuy = GoldOf(live);
        bool carrotUnlocked = live.Rules.Unlocks.IsResearchUnlocked(carrotResearchHandle);
        bool researchBuyOk = soilDefinition is not null
            && carrotDefinition is not null
            && soilEvents == 1
            && soilUnlocked
            && carrotResearchEvents == 1
            && carrotUnlocked
            && _hud.ResearchRowText("soil_study").Contains("已完成", StringComparison.Ordinal)
            && _hud.ResearchRowText("carrot_breed").Contains("已完成", StringComparison.Ordinal);

        bool growthSaveOk = false;
        if (_factory is not null && _content is not null)
        {
            SimulationLoadResult growthLoaded = _factory.Load(
                _content,
                live.Save(),
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (growthLoaded.IsSuccess && growthLoaded.Simulation is not null)
            {
                growthSaveOk = growthLoaded.Simulation.Content.Licenses.TryGetHandle(
                        "strawberry_license",
                        out int loadedLicense)
                    && growthLoaded.Simulation.Rules.Unlocks.IsLicenseUnlocked(loadedLicense)
                    && growthLoaded.Simulation.Content.Research.TryGetHandle(
                        "soil_study",
                        out int loadedSoil)
                    && growthLoaded.Simulation.Rules.Unlocks.IsResearchUnlocked(loadedSoil)
                    && growthLoaded.Simulation.Content.Research.TryGetHandle(
                        "carrot_breed",
                        out int loadedCarrot)
                    && growthLoaded.Simulation.Rules.Unlocks.IsResearchUnlocked(loadedCarrot);
            }
        }

        _hud.CloseGrowth();
        bool growthAllOk = growthPanelOk
            && growthTextOk
            && licenseLockedOk
            && licenseBuyOk
            && researchPrerequisiteOk
            && researchBuyOk
            && growthSaveOk;

        // —— 场所 / 投资（第 30 批）——
        // 前面的长链路可能花掉金币；这里补一笔，避免断言依赖运行顺序。
        live.Execute(new GrantGold(5000));
        int placeRows = _hud.PlaceRowCount;
        int investmentRows = _hud.InvestmentRowCount;
        _hud.OpenTown();
        bool townPanelOk = _hud.TownPanelOpen
            && placeRows == live.Content.Places.Count
            && investmentRows == live.Content.Investments.Count
            && placeRows == 3
            && investmentRows == 3;

        live.Content.Places.TryGet(
            "farmers_market",
            out PlaceDef? marketDef,
            out int marketHandle);
        live.Content.Investments.TryGet(
            "bakery_bond",
            out InvestmentDef? bakeryDef,
            out int bakeryHandle);
        bool townTextOk = marketDef is not null
            && bakeryDef is not null
            && _hud.PlaceRowText("farmers_market").Contains(
                marketDef.Name,
                StringComparison.Ordinal)
            && _hud.PlaceRowText("farmers_market").Contains(
                "建成任意 3 栋建筑",
                StringComparison.Ordinal)
            && _hud.PlaceRowText("farmers_market").Contains(
                marketDef.Cost + " 金",
                StringComparison.Ordinal)
            && _hud.InvestmentRowText("bakery_bond").Contains(
                bakeryDef.Name,
                StringComparison.Ordinal)
            && _hud.InvestmentRowText("bakery_bond").Contains(
                "月分红",
                StringComparison.Ordinal);

        bool marketConditionsMet = marketDef is not null
            && live.Rules.Unlocks.ArePlaceConditionsMet(marketHandle)
            && _hud.PlaceOpenEnabled("farmers_market");
        CommandResult observatoryBlocked = live.Validate(new OpenPlace("observatory"));
        bool placeConditionsOk = marketConditionsMet
            && observatoryBlocked.Error == CommandError.ConditionsNotMet
            && !_hud.PlaceOpenEnabled("observatory")
            && _hud.PlaceRowText("observatory").Contains(
                "未满足",
                StringComparison.Ordinal);

        long placeGoldBefore = GoldOf(live);
        int placeEvents = 0;
        int placeEventHandle = -1;
        void OnPlaceOpened(int placeHandle)
        {
            if (placeHandle == marketHandle)
            {
                placeEvents++;
                placeEventHandle = placeHandle;
            }
        }

        _simHost.PlaceOpened += OnPlaceOpened;
        _hud.PressPlaceOpen("farmers_market");
        _simHost.PlaceOpened -= OnPlaceOpened;
        bool placeOpenOk = marketDef is not null
            && placeEvents == 1
            && placeEventHandle == marketHandle
            && placeGoldBefore - GoldOf(live) == marketDef.Cost
            && live.Rules.Unlocks.IsPlaceOpened(marketHandle)
            && _hud.PlaceRowText("farmers_market").Contains(
                "已开放",
                StringComparison.Ordinal)
            && !_hud.PlaceOpenEnabled("farmers_market");
        bool placeAlreadyOk = live.Validate(new OpenPlace("farmers_market")).Error
            == CommandError.AlreadyOpened;

        var investmentEvents = new List<(int Handle, int Shares, long Cost)>();
        void OnInvestmentPurchased(int investmentHandle, int shares, long cost)
        {
            investmentEvents.Add((investmentHandle, shares, cost));
        }

        long investmentGoldBefore = GoldOf(live);
        _simHost.InvestmentPurchased += OnInvestmentPurchased;
        _hud.PressInvestmentBuy("bakery_bond");
        long investmentGoldAfter = GoldOf(live);
        long expectedFirstCost = bakeryDef is null ? 0 : bakeryDef.Cost;
        bool firstEventOk = investmentEvents.Count == 1
            && investmentEvents[0].Handle == bakeryHandle
            && investmentEvents[0].Shares == 1
            && investmentEvents[0].Cost == expectedFirstCost;
        bool investmentBuyOk = bakeryDef is not null
            && firstEventOk
            && investmentGoldBefore - investmentGoldAfter == expectedFirstCost
            && _hud.InvestmentRowText("bakery_bond").Contains(
                "份额 1",
                StringComparison.Ordinal)
            && _hud.InvestmentBuyEnabled("bakery_bond");

        long expectedSecondCost = bakeryDef is null
            ? 0
            : bakeryDef.Cost * (100L + bakeryDef.CostUpPercent) / 100L;
        bool secondCostOk = live.Rules.Economy.InvestmentCost(bakeryHandle)
            == expectedSecondCost;
        int firstEventCount = investmentEvents.Count;
        _hud.PressInvestmentBuy("bakery_bond");
        int secondEventCount = investmentEvents.Count - firstEventCount;
        _simHost.InvestmentPurchased -= OnInvestmentPurchased;
        int bakeryEventCount = 0;
        int investmentShares = 0;
        long investmentCost = 0;
        foreach ((int handle, int shares, long cost) in investmentEvents)
        {
            if (handle == bakeryHandle)
            {
                bakeryEventCount++;
                investmentShares = shares;
                investmentCost = cost;
            }
        }

        bool secondEventOk = secondEventCount == 1
            && investmentEvents[investmentEvents.Count - 1].Handle == bakeryHandle
            && investmentEvents[investmentEvents.Count - 1].Shares == 2
            && investmentEvents[investmentEvents.Count - 1].Cost == expectedSecondCost;
        bool investmentAddOk = bakeryDef is not null
            && secondEventOk
            && investmentGoldAfter - GoldOf(live) == expectedSecondCost
            && secondCostOk
            && _hud.InvestmentRowText("bakery_bond").Contains(
                "份额 2",
                StringComparison.Ordinal);

        live.Content.Investments.TryGet(
            "silo_fund",
            out InvestmentDef? siloDef,
            out int siloHandle);
        _hud.PressInvestmentBuy("silo_fund");
        bool investmentOnceOk = siloDef is not null
            && live.Validate(new PurchaseInvestment("silo_fund")).Error
                == CommandError.AlreadyInvested
            && !_hud.InvestmentBuyEnabled("silo_fund")
            && _hud.InvestmentRowText("silo_fund").Contains(
                "已满额",
                StringComparison.Ordinal);

        bool townSaveOk = false;
        if (_factory is not null && _content is not null)
        {
            SimulationLoadResult townLoaded = _factory.Load(
                _content,
                live.Save(),
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (townLoaded.IsSuccess && townLoaded.Simulation is not null)
            {
                int loadedBakeryShares = 0;
                int loadedSiloShares = 0;
                foreach (EntityId entity in townLoaded.Simulation.World
                    .EntitiesWith<InvestmentState>())
                {
                    InvestmentState state = townLoaded.Simulation.World.Get<InvestmentState>(entity);
                    if (state.InvestmentHandle == bakeryHandle)
                    {
                        loadedBakeryShares = state.ExecCount;
                    }
                    else if (state.InvestmentHandle == siloHandle)
                    {
                        loadedSiloShares = state.ExecCount;
                    }
                }

                townSaveOk = townLoaded.Simulation.Rules.Unlocks.IsPlaceOpened(marketHandle)
                    && townLoaded.Simulation.Rules.Unlocks.OpenedPlaceCount() == 1
                    && loadedBakeryShares == 2
                    && loadedSiloShares == 1;
            }
        }

        _hud.CloseTown();
        bool townAllOk = townPanelOk
            && townTextOk
            && placeConditionsOk
            && placeOpenOk
            && placeAlreadyOk
            && investmentBuyOk
            && investmentAddOk
            && investmentOnceOk
            && townSaveOk;

        // —— 观光（第 31 批）——
        // 前面的长链路可能花掉金币；这里补一笔，避免执行费断言依赖运行顺序。
        live.Execute(new GrantGold(5000));
        int tourRows = _hud.TourRowCount;
        _hud.OpenTours();
        bool tourPanelOk = _hud.ToursPanelOpen
            && tourRows == live.Content.Tours.Count
            && tourRows == 3;
        live.Content.Tours.TryGet("farm_walk", out TourDef? farmWalkDef, out int farmWalkHandle);
        live.Content.Tours.TryGet("barn_tasting", out TourDef? barnTourDef, out int barnTourHandle);
        live.Content.Tours.TryGet("starlight", out _, out int starlightHandle);
        bool tourInitialOk = farmWalkDef is not null
            && barnTourDef is not null
            && live.Rules.Tours.FoundCount() == 0
            && !_hud.TourActionEnabled("farm_walk")
            && _hud.TourDiscoverEnabled
            && _hud.TourRowText("farm_walk").Contains("未发现", StringComparison.Ordinal)
            && _hud.TourRowText("farm_walk").Contains("评分", StringComparison.Ordinal)
            && _hud.TourRowText("farm_walk").Contains("建筑 3 栋", StringComparison.Ordinal)
            && _hud.TourRowText("farm_walk").Contains(
                farmWalkDef.ExecCost + " 金",
                StringComparison.Ordinal)
            && _hud.TourRowText("starlight").Contains("仓库有 草莓", StringComparison.Ordinal);

        var discoveredTours = new List<int>();
        void OnTourDiscovered(int tourHandle)
        {
            discoveredTours.Add(tourHandle);
        }

        _simHost.TourDiscovered += OnTourDiscovered;
        _hud.PressTourDiscover();
        _simHost.TourDiscovered -= OnTourDiscovered;
        int foundTours = live.Rules.Tours.FoundCount();
        bool tourDiscoverOk = foundTours == 2
            && discoveredTours.Count == 2
            && discoveredTours.Contains(farmWalkHandle)
            && discoveredTours.Contains(barnTourHandle)
            && _hud.TourActionEnabled("farm_walk")
            && _hud.TourActionEnabled("barn_tasting")
            && !_hud.TourActionEnabled("starlight")
            && _hud.TourRowText("farm_walk").Contains("已发现", StringComparison.Ordinal)
            && _hud.TourRowText("starlight").Contains("未发现", StringComparison.Ordinal)
            && _hud.TourDiscoverEnabled;

        bool tourFailuresOk = live.Validate(new ExecuteTour("no_such_tour")).Error
                == CommandError.UnknownContent
            && live.Validate(new ExecuteTour("starlight")).Error == CommandError.TourNotFound;

        int farmScore = live.Rules.Tours.TourScore(farmWalkHandle);
        int farmTourEvents = 0;
        int farmEventScore = 0;
        long farmEventGold = 0;
        int farmEventResearch = 0;
        int farmEventItem = 0;
        int farmEventUnits = 0;
        void OnFarmTourExecuted(
            int tourHandle,
            int score,
            long gold,
            int research,
            int itemHandle,
            int itemUnits)
        {
            if (tourHandle != farmWalkHandle)
            {
                return;
            }

            farmTourEvents++;
            farmEventScore = score;
            farmEventGold = gold;
            farmEventResearch = research;
            farmEventItem = itemHandle;
            farmEventUnits = itemUnits;
        }

        long tourGoldBefore = GoldOf(live);
        _simHost.TourExecuted += OnFarmTourExecuted;
        _hud.PressTourExecute("farm_walk");
        _simHost.TourExecuted -= OnFarmTourExecuted;
        long tourGoldAfter = GoldOf(live);
        long farmGoldDelta = tourGoldAfter - tourGoldBefore;
        bool tourExecuteOk = farmWalkDef is not null
            && farmTourEvents == 1
            && farmEventScore == farmScore
            && farmScore > 0
            && farmEventResearch == 0
            && farmEventItem == -1
            && farmEventUnits == 0
            && farmGoldDelta == farmEventGold
            && farmGoldDelta >= farmWalkDef.MoneyMin - farmWalkDef.ExecCost
            && farmGoldDelta <= farmWalkDef.MoneyMax - farmWalkDef.ExecCost
            && live.Rules.Tours.FinishedCount() == 1
            && live.Rules.Tours.IsTourOnCooldown(farmWalkHandle)
            && !_hud.TourActionEnabled("farm_walk")
            && _hud.TourRowText("farm_walk").Contains("冷却中", StringComparison.Ordinal)
            && _hud.TourRowText("farm_walk").Contains(
                "最佳 " + farmScore,
                StringComparison.Ordinal)
            && live.Validate(new ExecuteTour("farm_walk")).Error
                == CommandError.TourOnCooldown;

        bool tourSaveOk = false;
        if (_factory is not null && _content is not null)
        {
            SimulationLoadResult tourLoaded = _factory.Load(
                _content,
                live.Save(),
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (tourLoaded.IsSuccess && tourLoaded.Simulation is not null)
            {
                TourPhase farmPhase = TourPhase.Unfound;
                int farmExec = 0;
                int farmBest = 0;
                int farmMonth = -1;
                foreach (EntityId entity in tourLoaded.Simulation.World.EntitiesWith<TourState>())
                {
                    TourState state = tourLoaded.Simulation.World.Get<TourState>(entity);
                    if (state.TourHandle == farmWalkHandle)
                    {
                        farmPhase = state.Phase;
                        farmExec = state.ExecNum;
                        farmBest = state.BestScore;
                        farmMonth = state.LastExecMonth;
                    }
                }

                tourSaveOk = farmPhase == TourPhase.Finished
                    && farmExec == 1
                    && farmBest == farmScore
                    && farmMonth >= 0
                    && tourLoaded.Simulation.Rules.Tours.FoundCount() == 2
                    && tourLoaded.Simulation.Rules.Tours.FinishedCount() == 1
                    && tourLoaded.Simulation.Rules.Tours.IsTourDiscovered(barnTourHandle)
                    && !tourLoaded.Simulation.Rules.Tours.IsTourDiscovered(starlightHandle)
                    && tourLoaded.Simulation.Rules.Tours.IsTourOnCooldown(farmWalkHandle);
            }
        }

        _hud.CloseTours();
        bool toursAllOk = tourPanelOk
            && tourInitialOk
            && tourDiscoverOk
            && tourFailuresOk
            && tourExecuteOk
            && tourSaveOk;

        // —— 顾客订单（第 34 批）——
        // 订单单例：新档第 0 天就有一张 Available 订单，顾客按日序号轮换。
        static DeliveryOrder ReadDeliveryOrder(ISimulation simulation) =>
            simulation.World.TryFirst<DeliveryOrder>(out EntityId entity)
                ? simulation.World.Get<DeliveryOrder>(entity)
                : default;

        int deliveryCustomerCount = live.Content.Customers.Count;
        live.Content.Customers.TryGet(
            "egg_breakfast",
            out CustomerDef? breakfastDef,
            out _);
        live.Content.Customers.TryGet(
            "milk_stand",
            out CustomerDef? milkStandDef,
            out _);
        bool deliveryContentOk = deliveryCustomerCount == 2
            && breakfastDef is not null
            && milkStandDef is not null
            && breakfastDef.Units > 0
            && milkStandDef.Units > 0;

        DeliveryOrder liveOrder = ReadDeliveryOrder(live);
        bool deliveryInitialOk = deliveryContentOk
            && liveOrder.Phase == DeliveryPhase.Available
            && liveOrder.CustomerHandle >= 0
            && liveOrder.CustomerHandle < deliveryCustomerCount
            && liveOrder.Required == live.Content.Customers[liveOrder.CustomerHandle].Units;
        CustomerDef? liveOrderCustomer = deliveryInitialOk
            ? live.Content.Customers[liveOrder.CustomerHandle]
            : null;
        int liveOrderCrop = -1;
        if (liveOrderCustomer is not null)
        {
            live.Content.Crops.TryGetHandle(liveOrderCustomer.Crop, out liveOrderCrop);
        }

        _hud.RefreshOrder();
        bool deliveryHudOk = deliveryInitialOk
            && liveOrderCustomer is not null
            && liveOrderCrop >= 0
            && _hud.OrderBarVisible
            && _hud.OrderText.Contains(liveOrderCustomer.Name, StringComparison.Ordinal)
            && _hud.OrderText.Contains(live.Content.Crops[liveOrderCrop].Name, StringComparison.Ordinal)
            && _hud.OrderText.Contains("×" + liveOrder.Required, StringComparison.Ordinal)
            && _hud.OrderText.Contains("单价", StringComparison.Ordinal)
            && _hud.OrderText.Contains("剩余", StringComparison.Ordinal)
            && _hud.OrderDeliverEnabled;

        long deliveryUnitPrice = liveOrderCrop >= 0
            ? live.Rules.Price.DeliveryPayout(liveOrder.CustomerHandle, liveOrderCrop, 1)
            : 0;
        long deliveryExpected = liveOrderCrop >= 0
            ? live.Rules.Price.DeliveryPayout(
                liveOrder.CustomerHandle,
                liveOrderCrop,
                liveOrder.Required)
            : 0;
        long deliveryGoldBefore = GoldOf(live);
        int deliveryStockBefore = liveOrderCrop >= 0
            ? live.Rules.Inventory.CountUnits(liveOrderCrop)
            : 0;
        int deliveryEvents = 0;
        int deliveryEventCustomer = -1;
        int deliveryEventCrop = -1;
        int deliveryEventUnits = 0;
        long deliveryEventGold = 0;
        void OnDeliveryFulfilled(int customerHandle, int cropHandle, int units, long gold)
        {
            deliveryEvents++;
            deliveryEventCustomer = customerHandle;
            deliveryEventCrop = cropHandle;
            deliveryEventUnits = units;
            deliveryEventGold = gold;
        }

        _simHost.DeliveryOrderFulfilled += OnDeliveryFulfilled;
        _hud.PressOrderDeliver();
        _simHost.DeliveryOrderFulfilled -= OnDeliveryFulfilled;
        long deliveryGoldAfter = GoldOf(live);
        int deliveryStockAfter = liveOrderCrop >= 0
            ? live.Rules.Inventory.CountUnits(liveOrderCrop)
            : 0;
        DeliveryOrder liveOrderAfter = ReadDeliveryOrder(live);
        bool deliveryFulfillOk = deliveryInitialOk
            && deliveryEvents == 1
            && deliveryEventCustomer == liveOrder.CustomerHandle
            && deliveryEventCrop == liveOrderCrop
            && deliveryEventUnits == liveOrder.Required
            && deliveryEventGold == deliveryExpected
            && deliveryGoldAfter - deliveryGoldBefore == deliveryExpected
            && deliveryStockBefore - deliveryStockAfter == liveOrder.Required
            && liveOrderAfter.Phase == DeliveryPhase.Fulfilled
            && liveOrderAfter.PaidGold == deliveryExpected
            && !_hud.OrderBarVisible;
        bool deliveryAgainOk = live.Validate(new FulfillDelivery()).Error
            == CommandError.OrderAlreadyFulfilled;

        bool deliverySaveOk = false;
        if (_factory is not null && _content is not null)
        {
            SimulationLoadResult deliveryLoaded = _factory.Load(
                _content,
                live.Save(),
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (deliveryLoaded.IsSuccess && deliveryLoaded.Simulation is not null)
            {
                DeliveryOrder loadedOrder = ReadDeliveryOrder(deliveryLoaded.Simulation);
                deliverySaveOk = loadedOrder.Phase == DeliveryPhase.Fulfilled
                    && loadedOrder.CustomerHandle == liveOrder.CustomerHandle
                    && loadedOrder.Required == liveOrder.Required
                    && loadedOrder.PaidGold == deliveryExpected;
            }
        }

        bool deliveryCreateOk = false;
        bool deliveryExpireOk = false;
        bool deliveryShortOk = false;
        bool deliveryNoOrderOk = false;
        if (_factory is not null && _content is not null)
        {
            ISimulation orderSim = _factory.CreateNew(
                _content,
                new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
            DeliveryOrder firstOrder = ReadDeliveryOrder(orderSim);
            bool firstAvailable = firstOrder.Phase == DeliveryPhase.Available
                && firstOrder.DayIndex == 0;
            orderSim.DrainEvents();
            long toNextDay = orderSim.Calendar.TicksPerDay
                - orderSim.Tick % orderSim.Calendar.TicksPerDay;
            orderSim.Step((int)toNextDay);
            int createdEvents = 0;
            int expiredEvents = 0;
            IReadOnlyList<ISimEvent> orderEvents = orderSim.DrainEvents();
            for (int i = 0; i < orderEvents.Count; i++)
            {
                if (orderEvents[i] is Funfun.Sim.Events.DeliveryOrderCreated)
                {
                    createdEvents++;
                }
                else if (orderEvents[i] is Funfun.Sim.Events.DeliveryOrderExpired)
                {
                    expiredEvents++;
                }
            }

            DeliveryOrder secondOrder = ReadDeliveryOrder(orderSim);
            deliveryCreateOk = firstAvailable
                && createdEvents == 1
                && secondOrder.Phase == DeliveryPhase.Available
                && secondOrder.DayIndex == 1
                && secondOrder.CustomerHandle >= 0
                && secondOrder.CustomerHandle < deliveryCustomerCount;
            deliveryExpireOk = expiredEvents == 1
                && secondOrder.CustomerHandle != firstOrder.CustomerHandle;

            if (deliveryCreateOk)
            {
                CustomerDef secondCustomer = orderSim.Content.Customers[secondOrder.CustomerHandle];
                if (orderSim.Content.Crops.TryGetHandle(secondCustomer.Crop, out int secondCrop))
                {
                    int secondStock = orderSim.Rules.Inventory.CountUnits(secondCrop);
                    if (secondStock > 0)
                    {
                        orderSim.Execute(new SellCrop(secondCustomer.Crop, secondStock));
                    }

                    CommandResult shortOrder = orderSim.Validate(new FulfillDelivery());
                    deliveryShortOk = shortOrder.Error == CommandError.NotEnoughStock
                        && shortOrder.Required == secondOrder.Required;
                }
            }

#if DEBUG
            // 旧档没有 Delivery 字段：读档恢复为 Phase=None，交付返回 NoActiveOrder。
            var noOrderBody = new Funfun.Game.DevSim.DevSaveBody
            {
                Tick = 135,
                Gold = 500,
            };
            SimulationLoadResult noOrder = _factory.Load(
                _content,
                Funfun.Game.DevSim.DevSaveCodec.Write(noOrderBody),
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            deliveryNoOrderOk = noOrder.IsSuccess
                && noOrder.Simulation is not null
                && noOrder.Simulation.Validate(new FulfillDelivery()).Error
                    == CommandError.NoActiveOrder;
#else
            deliveryNoOrderOk = true;
#endif
        }

        bool deliveryAllOk = deliveryContentOk
            && deliveryInitialOk
            && deliveryHudOk
            && deliveryFulfillOk
            && deliveryAgainOk
            && deliverySaveOk
            && deliveryCreateOk
            && deliveryExpireOk
            && deliveryShortOk
            && deliveryNoOrderOk;

        // —— 评鉴（第 32 批）——
        // 鸡蛋开局 4 枚（品质 2），动物会继续产蛋；两场蛋类评鉴各取 2 枚。
        int contestRows = _hud.ContestRowCount;
        _hud.OpenContests();
        bool contestPanelOk = _hud.ContestsPanelOpen
            && contestRows == live.Content.Contests.Count
            && contestRows == 3;
        live.Content.Contests.TryGet("egg_show", out ContestDef? eggShowDef, out int eggShowHandle);
        live.Content.Contests.TryGet("egg_expo", out ContestDef? eggExpoDef, out int eggExpoHandle);
        live.Content.Contests.TryGet("berry_show", out ContestDef? berryDef, out int berryShowHandle);
        live.Content.Crops.TryGetHandle("egg", out int eggHandle);
        bool contestInitialOk = eggShowDef is not null
            && eggExpoDef is not null
            && berryDef is not null
            && live.Rules.Contests.IsOpen(eggShowHandle)
            && !live.Rules.Contests.IsEntered(eggShowHandle)
            && !live.Rules.Contests.IsJudged(eggShowHandle)
            && _hud.ContestEnterEnabled("egg_show")
            && !_hud.ContestSubmitEnabled("egg_show")
            && _hud.ContestRowText("egg_show").Contains("鸡蛋×2", StringComparison.Ordinal)
            && _hud.ContestRowText("egg_show").Contains("头名 220 金", StringComparison.Ordinal)
            && _hud.ContestRowText("egg_show").Contains("开放", StringComparison.Ordinal)
            && _hud.ContestRowText("berry_show").Contains("草莓×2", StringComparison.Ordinal);

        bool contestFailuresOk = live.Validate(new EnterContest("no_such_contest")).Error
                == CommandError.UnknownContent
            && live.Validate(new SubmitContest("egg_show")).Error == CommandError.NotEntered;

        int eggEnterEvents = 0;
        long eggEnterFee = 0;
        void OnEggEntered(int contestHandle, long fee)
        {
            if (contestHandle == eggShowHandle)
            {
                eggEnterEvents++;
                eggEnterFee = fee;
            }
        }

        long contestGoldBeforeEnter = GoldOf(live);
        _simHost.ContestEntered += OnEggEntered;
        _hud.PressContestEnter("egg_show");
        _simHost.ContestEntered -= OnEggEntered;
        long contestGoldAfterEnter = GoldOf(live);
        bool contestEnterOk = eggShowDef is not null
            && eggEnterEvents == 1
            && eggEnterFee == eggShowDef.EntryFee
            && contestGoldBeforeEnter - contestGoldAfterEnter == eggShowDef.EntryFee
            && live.Rules.Contests.IsEntered(eggShowHandle)
            && !live.Rules.Contests.IsJudged(eggShowHandle)
            && _hud.ContestSubmitEnabled("egg_show")
            && _hud.ContestRowText("egg_show").Contains("已报名", StringComparison.Ordinal)
            && live.Validate(new EnterContest("egg_show")).Error == CommandError.ContestNotOpen;

        int eggJudgeEvents = 0;
        int eggJudgeScore = 0;
        int eggJudgeQuality = -1;
        int eggJudgeRank = 0;
        long eggJudgePrize = 0;
        int eggJudgeRivals = 0;
        bool eggJudgeWon = false;
        void OnEggJudged(
            int contestHandle,
            int score,
            int quality,
            int rank,
            long prizeGold,
            int rivalCount,
            bool won)
        {
            if (contestHandle != eggShowHandle)
            {
                return;
            }

            eggJudgeEvents++;
            eggJudgeScore = score;
            eggJudgeQuality = quality;
            eggJudgeRank = rank;
            eggJudgePrize = prizeGold;
            eggJudgeRivals = rivalCount;
            eggJudgeWon = won;
        }

        int eggStockBefore = live.Rules.Inventory.CountUnits(eggHandle);
        long contestGoldBeforeSubmit = GoldOf(live);
        _simHost.ContestJudged += OnEggJudged;
        _hud.PressContestSubmit("egg_show");
        _simHost.ContestJudged -= OnEggJudged;
        int eggStockAfter = live.Rules.Inventory.CountUnits(eggHandle);
        long contestGoldAfterSubmit = GoldOf(live);
        long monthIndex = live.Calendar.MonthIndex(live.Tick);
        bool contestSubmitOk = eggShowDef is not null
            && eggJudgeEvents == 1
            && eggJudgeScore > 0
            && eggJudgeQuality == 2
            && eggJudgeRank == 1
            && eggJudgeRivals == eggShowDef.RivalCount
            && eggJudgePrize == eggShowDef.PrizeGold
            && eggJudgeWon
            && eggStockAfter == eggStockBefore - eggShowDef.RequiredUnits
            && contestGoldAfterSubmit - contestGoldBeforeSubmit == eggJudgePrize
            && live.Rules.Contests.IsJudged(eggShowHandle)
            && !_hud.ContestSubmitEnabled("egg_show")
            && !_hud.ContestEnterEnabled("egg_show")
            && _hud.ContestRowText("egg_show").Contains("已评", StringComparison.Ordinal)
            && _hud.ContestRowText("egg_show").Contains(
                "得分 " + eggJudgeScore,
                StringComparison.Ordinal)
            && _hud.ContestRowText("egg_show").Contains("名次 1/3", StringComparison.Ordinal)
            && _hud.ContestRowText("egg_show").Contains("奖金 220 金", StringComparison.Ordinal)
            && live.Validate(new SubmitContest("egg_show")).Error == CommandError.AlreadyJudged
            && live.Rules.Contests.RankOf(eggShowHandle, (int)monthIndex, eggJudgeScore)
                == eggJudgeRank
            && live.Rules.Contests.RivalScore(eggShowHandle, (int)monthIndex, 0) < eggJudgeScore;

        // 第二场：对手底分远高于玩家，名次 > 1 且无奖金；用来锁住 1..N 的 N 侧。
        int expoJudgeEvents = 0;
        int expoJudgeRank = 0;
        long expoJudgePrize = -1;
        int expoJudgeRivals = 0;
        bool expoJudgeWon = true;
        void OnExpoJudged(
            int contestHandle,
            int score,
            int quality,
            int rank,
            long prizeGold,
            int rivalCount,
            bool won)
        {
            if (contestHandle != eggExpoHandle)
            {
                return;
            }

            expoJudgeEvents++;
            expoJudgeRank = rank;
            expoJudgePrize = prizeGold;
            expoJudgeRivals = rivalCount;
            expoJudgeWon = won;
        }

        int expoStockBefore = live.Rules.Inventory.CountUnits(eggHandle);
        _simHost.ContestJudged += OnExpoJudged;
        _hud.PressContestEnter("egg_expo");
        _hud.PressContestSubmit("egg_expo");
        _simHost.ContestJudged -= OnExpoJudged;
        int expoStockAfter = live.Rules.Inventory.CountUnits(eggHandle);
        bool contestLoseOk = eggExpoDef is not null
            && expoJudgeEvents == 1
            && expoJudgeRank >= 2
            && expoJudgeRank <= expoJudgeRivals + 1
            && expoJudgeRank == 4
            && expoJudgePrize == 0
            && !expoJudgeWon
            && expoStockAfter == expoStockBefore - eggExpoDef.RequiredUnits
            && _hud.ContestRowText("egg_expo").Contains("名次 4/4", StringComparison.Ordinal)
            && _hud.ContestRowText("egg_expo").Contains("奖金 0 金", StringComparison.Ordinal);

        // 第三场：草莓库存 0，报名后可提交按钮仍禁用，Validate 明确返回缺口。
        live.Content.Crops.TryGetHandle("strawberry", out int berryCropHandle);
        int berryStock = live.Rules.Inventory.CountUnits(berryCropHandle);
        _hud.PressContestEnter("berry_show");
        CommandResult berrySubmit = live.Validate(new SubmitContest("berry_show"));
        bool contestProduceOk = berryDef is not null
            && live.Rules.Contests.IsEntered(berryShowHandle)
            && !_hud.ContestSubmitEnabled("berry_show")
            && _hud.ContestRowText("berry_show").Contains("已报名", StringComparison.Ordinal)
            && berrySubmit.Error == CommandError.NotEnoughProduce
            && berrySubmit.Required == berryDef.RequiredUnits - berryStock
            && berryStock == 0;

        bool contestSaveOk = false;
        if (_factory is not null && _content is not null)
        {
            SimulationLoadResult contestLoaded = _factory.Load(
                _content,
                live.Save(),
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (contestLoaded.IsSuccess && contestLoaded.Simulation is not null)
            {
                ISimulation loaded = contestLoaded.Simulation;
                ContestState eggLoaded = default;
                ContestState expoLoaded = default;
                ContestState berryLoaded = default;
                foreach (EntityId entity in loaded.World.EntitiesWith<ContestState>())
                {
                    ContestState state = loaded.World.Get<ContestState>(entity);
                    if (state.ContestHandle == eggShowHandle)
                    {
                        eggLoaded = state;
                    }
                    else if (state.ContestHandle == eggExpoHandle)
                    {
                        expoLoaded = state;
                    }
                    else if (state.ContestHandle == berryShowHandle)
                    {
                        berryLoaded = state;
                    }
                }

                contestSaveOk = eggLoaded.Phase == ContestPhase.Judged
                    && eggLoaded.Score == eggJudgeScore
                    && eggLoaded.Rank == 1
                    && eggLoaded.PrizeGold == eggJudgePrize
                    && eggLoaded.Won
                    && expoLoaded.Phase == ContestPhase.Judged
                    && expoLoaded.Rank == 4
                    && expoLoaded.PrizeGold == 0
                    && !expoLoaded.Won
                    && berryLoaded.Phase == ContestPhase.Entered
                    && loaded.Rules.Contests.IsJudged(eggShowHandle)
                    && loaded.Rules.Contests.IsEntered(berryShowHandle)
                    && loaded.Rules.Price.ContestBonus(eggHandle) == 3
                    && loaded.Rules.Contests.CropPopularBonus(eggHandle) == 3;
            }
        }

        bool contestMonthOk = false;
        if (_factory is not null && _content is not null)
        {
            ISimulation monthSim = _factory.CreateNew(
                _content,
                new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
            monthSim.Execute(new EnterContest("egg_show"));
            monthSim.Execute(new SubmitContest("egg_show"));
            monthSim.DrainEvents();
            long toNextMonth = monthSim.Calendar.TicksPerMonth
                - monthSim.Tick % monthSim.Calendar.TicksPerMonth;
            monthSim.Step((int)toNextMonth);
            bool openedEgg = false;
            int openedCount = 0;
            IReadOnlyList<ISimEvent> monthEvents = monthSim.DrainEvents();
            for (int i = 0; i < monthEvents.Count; i++)
            {
                if (monthEvents[i] is Funfun.Sim.Events.ContestOpened opened)
                {
                    openedCount++;
                    openedEgg |= opened.ContestHandle == eggShowHandle;
                }
            }

            ContestState monthEgg = default;
            foreach (EntityId entity in monthSim.World.EntitiesWith<ContestState>())
            {
                ContestState state = monthSim.World.Get<ContestState>(entity);
                if (state.ContestHandle == eggShowHandle)
                {
                    monthEgg = state;
                }
            }

            contestMonthOk = openedEgg
                && openedCount == _content.Contests.Count
                && monthEgg.Phase == ContestPhase.Open
                && monthEgg.Score == 0
                && monthEgg.Rank == 0
                && monthEgg.PrizeGold == 0
                && monthEgg.Won
                && monthSim.Rules.Contests.IsOpen(eggShowHandle)
                && !monthSim.Rules.Contests.IsJudged(eggShowHandle);
        }

        _hud.CloseContests();
        bool contestsAllOk = contestPanelOk
            && contestInitialOk
            && contestFailuresOk
            && contestEnterOk
            && contestSubmitOk
            && contestLoseOk
            && contestProduceOk
            && contestSaveOk
            && contestMonthOk;

        // —— 剧情（第 33 批）——
        int storyContentCount = live.Content.Stories.Count;
        live.Content.Stories.TryGet("festival_invite", out StoryDef? festivalDef, out int festivalHandle);
        live.Content.Stories.TryGet("star_letter", out StoryDef? starDef, out int starHandle);
        bool storyContentOk = storyContentCount == 2
            && festivalDef is not null
            && starDef is not null
            && festivalDef.Nodes.Count == 1
            && festivalDef.Choices.Count == 2
            && !string.IsNullOrEmpty(festivalDef.Body);

        int startedStories = 0;
        StoryState festivalState = default;
        bool festivalActive = false;
        foreach (EntityId entity in live.World.EntitiesWith<StoryState>())
        {
            StoryState state = live.World.Get<StoryState>(entity);
            startedStories++;
            if (state.StoryHandle == festivalHandle)
            {
                festivalState = state;
                festivalActive = true;
            }
        }

        bool storyInitialOk = festivalActive
            && !festivalState.Resolved
            && festivalState.NodeIndex == 0
            && festivalState.ChoiceIndex == -1
            && startedStories >= 1;

        _hud.OpenStories();
        bool storyPanelOk = _hud.StoryPanelOpen
            && _hud.StoryRowCount == startedStories
            && _hud.StoryRowText("festival_invite").Contains("丰收节邀请", StringComparison.Ordinal)
            && _hud.StoryRowText("festival_invite").Contains("村长托人", StringComparison.Ordinal)
            && _hud.StoryChoiceCount("festival_invite") == 2
            && _hud.StoryChoiceEnabled("festival_invite", 0)
            && _hud.StoryChoiceEnabled("festival_invite", 1);
        bool storyFailuresOk = live.Validate(new ChooseStory("no_such_story", 0)).Error
                == CommandError.UnknownContent
            && live.Validate(new ChooseStory("festival_invite", -1)).Error
                == CommandError.InvalidChoice
            && live.Validate(new ChooseStory("festival_invite", 9)).Error
                == CommandError.InvalidChoice;

        int storyChoiceEvents = 0;
        int storyResolvedEvents = 0;
        int storyLastNode = -1;
        int storyLastChoice = -1;
        long storyLastGold = 0;
        int storyGiftHandle = -1;
        int storyGiftUnits = 0;
        int storyWateredPlots = 0;
        void OnStoryChoiceMade(
            int storyHandle,
            int nodeIndex,
            int choiceIndex,
            long goldDelta,
            int giftCropHandle,
            int giftUnits,
            int wateredPlots)
        {
            if (storyHandle != festivalHandle)
            {
                return;
            }

            storyChoiceEvents++;
            storyLastNode = nodeIndex;
            storyLastChoice = choiceIndex;
            storyLastGold = goldDelta;
            storyGiftHandle = giftCropHandle;
            storyGiftUnits = giftUnits;
            storyWateredPlots = wateredPlots;
        }

        void OnStoryResolved(int storyHandle)
        {
            if (storyHandle == festivalHandle)
            {
                storyResolvedEvents++;
            }
        }

        live.Content.Crops.TryGetHandle("carrot", out int storyCarrotHandle);
        int carrotBeforeGift = live.Rules.Inventory.CountUnits(storyCarrotHandle);
        long storyGoldBefore = GoldOf(live);
        _simHost.StoryChoiceMade += OnStoryChoiceMade;
        _simHost.StoryResolved += OnStoryResolved;
        _hud.PressStoryChoice("festival_invite", 0);
        bool storyNodeOk = festivalActive
            && live.Validate(new ChooseStory("festival_invite", 0)).IsSuccess
            && _hud.StoryRowText("festival_invite").Contains("集市上忙到傍晚", StringComparison.Ordinal)
            && _hud.StoryRowText("festival_invite").Contains("进行中", StringComparison.Ordinal)
            && _hud.StoryChoiceCount("festival_invite") == 2;
        _hud.PressStoryChoice("festival_invite", 0);
        _simHost.StoryChoiceMade -= OnStoryChoiceMade;
        _simHost.StoryResolved -= OnStoryResolved;
        int carrotAfterGift = live.Rules.Inventory.CountUnits(storyCarrotHandle);
        long storyGoldAfter = GoldOf(live);

        StoryState festivalAfter = default;
        foreach (EntityId entity in live.World.EntitiesWith<StoryState>())
        {
            StoryState state = live.World.Get<StoryState>(entity);
            if (state.StoryHandle == festivalHandle)
            {
                festivalAfter = state;
            }
        }

        bool storyChoiceOk = storyNodeOk
            && storyChoiceEvents == 2
            && storyResolvedEvents == 1
            && storyLastNode == 1
            && storyLastChoice == 0
            && storyLastGold == 120
            && storyGiftHandle == storyCarrotHandle
            && storyGiftUnits == 2
            && storyGoldAfter - storyGoldBefore == 120
            && carrotAfterGift - carrotBeforeGift == 2
            && festivalAfter.Resolved
            && festivalAfter.NodeIndex == 1
            && festivalAfter.ChoiceIndex == 0
            && _hud.StoryRowText("festival_invite").Contains("已结束", StringComparison.Ordinal)
            && !_hud.StoryChoiceEnabled("festival_invite", 0)
            && live.Validate(new ChooseStory("festival_invite", 0)).Error
                == CommandError.StoryResolved;
        int choiceEventsBeforeLockedPress = storyChoiceEvents;
        _hud.PressStoryChoice("festival_invite", 0);
        bool storyLockedOk = storyChoiceEvents == choiceEventsBeforeLockedPress;

        bool storySaveOk = false;
        if (_factory is not null && _content is not null)
        {
            SimulationLoadResult storyLoaded = _factory.Load(
                _content,
                live.Save(),
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (storyLoaded.IsSuccess && storyLoaded.Simulation is not null)
            {
                StoryState loadedFestival = default;
                bool loadedFestivalFound = false;
                int loadedStories = 0;
                foreach (EntityId entity in storyLoaded.Simulation.World.EntitiesWith<StoryState>())
                {
                    StoryState state = storyLoaded.Simulation.World.Get<StoryState>(entity);
                    loadedStories++;
                    if (state.StoryHandle == festivalHandle)
                    {
                        loadedFestival = state;
                        loadedFestivalFound = true;
                    }
                }

                storySaveOk = loadedFestivalFound
                    && loadedStories == startedStories
                    && loadedFestival.Resolved
                    && loadedFestival.NodeIndex == 1
                    && loadedFestival.ChoiceIndex == 0;
            }
        }

        bool storyMonthOk = false;
        if (_factory is not null && _content is not null)
        {
            ISimulation monthStory = _factory.CreateNew(
                _content,
                new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
            bool starBefore = false;
            foreach (EntityId entity in monthStory.World.EntitiesWith<StoryState>())
            {
                if (monthStory.World.Get<StoryState>(entity).StoryHandle == starHandle)
                {
                    starBefore = true;
                }
            }

            CommandError notYet = monthStory.Validate(new ChooseStory("star_letter", 0)).Error;
            monthStory.DrainEvents();
            long toNextMonth = monthStory.Calendar.TicksPerMonth
                - monthStory.Tick % monthStory.Calendar.TicksPerMonth;
            monthStory.Step((int)toNextMonth);
            int starAvailableEvents = 0;
            IReadOnlyList<ISimEvent> monthStoryEvents = monthStory.DrainEvents();
            for (int i = 0; i < monthStoryEvents.Count; i++)
            {
                if (monthStoryEvents[i] is Funfun.Sim.Events.StoryAvailable available
                    && available.StoryHandle == starHandle)
                {
                    starAvailableEvents++;
                }
            }

            StoryState starState = default;
            bool starAfter = false;
            foreach (EntityId entity in monthStory.World.EntitiesWith<StoryState>())
            {
                StoryState state = monthStory.World.Get<StoryState>(entity);
                if (state.StoryHandle == starHandle)
                {
                    starState = state;
                    starAfter = true;
                }
            }

            storyMonthOk = !starBefore
                && notYet == CommandError.StoryNotAvailable
                && starAvailableEvents == 1
                && starAfter
                && !starState.Resolved
                && starState.NodeIndex == 0
                && monthStory.Validate(new ChooseStory("star_letter", 0)).IsSuccess;
        }

        bool storyWaterOk = false;
        bool storyTruncateOk = false;
        if (_factory is not null && _content is not null)
        {
            ISimulation waterStory = _factory.CreateNew(
                _content,
                new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
            waterStory.DrainEvents();
            int cropsBeforeWater = waterStory.World.Count<Crop>();
            CommandResult waterResult = waterStory.Execute(new ChooseStory("festival_invite", 1));
            Funfun.Sim.Events.RewardSummary waterReward = default;
            bool waterResolved = false;
            IReadOnlyList<ISimEvent> waterEvents = waterStory.DrainEvents();
            for (int i = 0; i < waterEvents.Count; i++)
            {
                if (waterEvents[i] is Funfun.Sim.Events.StoryChoiceMade made)
                {
                    waterReward = made.Reward;
                }
                else if (waterEvents[i] is Funfun.Sim.Events.StoryResolved)
                {
                    waterResolved = true;
                }
            }

            bool allWatered = cropsBeforeWater > 0;
            foreach (EntityId entity in waterStory.World.EntitiesWith<Crop>())
            {
                Crop crop = waterStory.World.Get<Crop>(entity);
                allWatered &= crop.Water == waterStory.Content.Constants.WaterMax
                    && crop.DryTicks == 0
                    && crop.FloodTicks == 0;
            }

            storyWaterOk = waterResult.IsSuccess
                && waterResult.GoldDelta == 30
                && waterResult.Amount == 1
                && waterResolved
                && waterReward.GoldDelta == 30
                && waterReward.WateredPlots == cropsBeforeWater
                && allWatered;

            ISimulation truncateStory = _factory.CreateNew(
                _content,
                new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
            truncateStory.DrainEvents();
            long startGold = GoldOf(truncateStory);
            truncateStory.Execute(new GrantGold(-(startGold - 40)));
            truncateStory.Execute(new ChooseStory("festival_invite", 0));
            long beforeChoice = GoldOf(truncateStory);
            CommandResult truncateResult = truncateStory.Execute(new ChooseStory("festival_invite", 1));
            Funfun.Sim.Events.RewardSummary truncateReward = default;
            bool truncateResolved = false;
            IReadOnlyList<ISimEvent> truncateEvents = truncateStory.DrainEvents();
            for (int i = 0; i < truncateEvents.Count; i++)
            {
                if (truncateEvents[i] is Funfun.Sim.Events.StoryChoiceMade made)
                {
                    truncateReward = made.Reward;
                }
                else if (truncateEvents[i] is Funfun.Sim.Events.StoryResolved)
                {
                    truncateResolved = true;
                }
            }

            storyTruncateOk = beforeChoice == 40
                && truncateResult.IsSuccess
                && truncateResult.GoldDelta == -40
                && truncateResult.Amount == 1
                && truncateResolved
                && truncateReward.GoldDelta == -40
                && GoldOf(truncateStory) == 0;
        }

        _hud.CloseStory();
        bool storiesAllOk = storyContentOk
            && storyInitialOk
            && storyPanelOk
            && storyFailuresOk
            && storyChoiceOk
            && storyLockedOk
            && storySaveOk
            && storyMonthOk
            && storyWaterOk
            && storyTruncateOk;

        // —— 音频与音量（第 35 批）——
        int audioMasterIndex = AudioServer.GetBusIndex(AudioService.MasterBus);
        int audioSfxIndex = AudioServer.GetBusIndex(AudioService.SfxBus);
        int audioMusicIndex = AudioServer.GetBusIndex(AudioService.MusicBus);
        bool audioBusesOk = audioMasterIndex >= 0 && audioSfxIndex >= 0 && audioMusicIndex >= 0;
        bool audioStreamsOk = _audioService.HasSoundStreams && _audioService.SfxPlayersOnBus;

        string audioSettingsPath = _audioService.SettingsFilePath;
        string? audioSettingsBackup = File.Exists(audioSettingsPath)
            ? File.ReadAllText(audioSettingsPath)
            : null;

        _hud.SetAudioVolume(AudioService.MasterBus, 0.35f);
        _hud.SetAudioVolume(AudioService.SfxBus, 0.45f);
        _hud.SetAudioVolume(AudioService.MusicBus, 0.25f);
        _audioService.FlushSave();

        bool audioFileOk = _audioService.TryReadSavedVolumes(
            out float savedMaster,
            out float savedSfx,
            out float savedMusic)
            && Mathf.Abs(savedMaster - 0.35f) < 0.001f
            && Mathf.Abs(savedSfx - 0.45f) < 0.001f
            && Mathf.Abs(savedMusic - 0.25f) < 0.001f;

        // 把总线先拉回 0 dB，再从文件 reload：证明恢复走的是 settings.json。
        if (audioMasterIndex >= 0)
        {
            AudioServer.SetBusVolumeDb(audioMasterIndex, 0f);
        }

        if (audioSfxIndex >= 0)
        {
            AudioServer.SetBusVolumeDb(audioSfxIndex, 0f);
        }

        if (audioMusicIndex >= 0)
        {
            AudioServer.SetBusVolumeDb(audioMusicIndex, 0f);
        }

        _audioService.ReloadSettings();
        bool audioReloadOk = audioBusesOk
            && Mathf.Abs(
                AudioServer.GetBusVolumeDb(audioMasterIndex) - Mathf.LinearToDb(0.35f)) < 0.01f
            && Mathf.Abs(AudioServer.GetBusVolumeDb(audioSfxIndex) - Mathf.LinearToDb(0.45f)) < 0.01f
            && Mathf.Abs(AudioServer.GetBusVolumeDb(audioMusicIndex) - Mathf.LinearToDb(0.25f)) < 0.01f;

        // 音量 0 必须是静默：SFX 总线落到 -80 dB 的实用静音底。
        _hud.SetAudioVolume(AudioService.SfxBus, 0f);
        bool audioSilentOk = audioSfxIndex >= 0
            && AudioServer.GetBusVolumeDb(audioSfxIndex) <= -79f;
        _hud.SetAudioVolume(AudioService.SfxBus, 0.45f);
        bool audioConfirmOk = _audioService.ConfirmReady;
        bool audioSlidersOk = Mathf.Abs(_hud.MasterVolumeValue - 0.35f) < 0.001f
            && Mathf.Abs(_hud.SfxVolumeValue - 0.45f) < 0.001f
            && Mathf.Abs(_hud.MusicVolumeValue - 0.25f) < 0.001f
            && _hud.VolumeText(AudioService.MasterBus) == "35%"
            && _hud.VolumeText(AudioService.SfxBus) == "45%"
            && _hud.VolumeText(AudioService.MusicBus) == "25%";

        // 重置默认：滑条与百分比回到 AudioService 常量，经同一信号链路落盘/重载后一致。
        _hud.PressResetAudio();
        bool audioResetSlidersOk =
            Mathf.Abs(_hud.MasterVolumeValue - AudioService.DefaultMaster) < 0.001f
            && Mathf.Abs(_hud.SfxVolumeValue - AudioService.DefaultSfx) < 0.001f
            && Mathf.Abs(_hud.MusicVolumeValue - AudioService.DefaultMusic) < 0.001f
            && _hud.VolumeText(AudioService.MasterBus) == "80%"
            && _hud.VolumeText(AudioService.SfxBus) == "80%"
            && _hud.VolumeText(AudioService.MusicBus) == "50%";
        _audioService.FlushSave();
        bool audioResetFileOk = _audioService.TryReadSavedVolumes(
                out float resetMaster,
                out float resetSfx,
                out float resetMusic)
            && Mathf.Abs(resetMaster - AudioService.DefaultMaster) < 0.001f
            && Mathf.Abs(resetSfx - AudioService.DefaultSfx) < 0.001f
            && Mathf.Abs(resetMusic - AudioService.DefaultMusic) < 0.001f;

        if (audioMasterIndex >= 0)
        {
            AudioServer.SetBusVolumeDb(audioMasterIndex, 0f);
        }

        if (audioSfxIndex >= 0)
        {
            AudioServer.SetBusVolumeDb(audioSfxIndex, 0f);
        }

        if (audioMusicIndex >= 0)
        {
            AudioServer.SetBusVolumeDb(audioMusicIndex, 0f);
        }

        _audioService.ReloadSettings();
        bool audioResetReloadOk = audioBusesOk
            && Mathf.Abs(
                AudioServer.GetBusVolumeDb(audioMasterIndex)
                - Mathf.LinearToDb(AudioService.DefaultMaster)) < 0.01f
            && Mathf.Abs(
                AudioServer.GetBusVolumeDb(audioSfxIndex)
                - Mathf.LinearToDb(AudioService.DefaultSfx)) < 0.01f
            && Mathf.Abs(
                AudioServer.GetBusVolumeDb(audioMusicIndex)
                - Mathf.LinearToDb(AudioService.DefaultMusic)) < 0.01f
            && Mathf.Abs(_audioService.MasterVolume - AudioService.DefaultMaster) < 0.001f
            && Mathf.Abs(_audioService.SfxVolume - AudioService.DefaultSfx) < 0.001f
            && Mathf.Abs(_audioService.MusicVolume - AudioService.DefaultMusic) < 0.001f;

        // 重复点击已默认值：不出错，滑条/标签/文件保持默认。
        _hud.PressResetAudio();
        _audioService.FlushSave();
        bool audioResetRepeatOk =
            Mathf.Abs(_hud.MasterVolumeValue - AudioService.DefaultMaster) < 0.001f
            && Mathf.Abs(_hud.SfxVolumeValue - AudioService.DefaultSfx) < 0.001f
            && Mathf.Abs(_hud.MusicVolumeValue - AudioService.DefaultMusic) < 0.001f
            && _hud.VolumeText(AudioService.MasterBus) == "80%"
            && _hud.VolumeText(AudioService.SfxBus) == "80%"
            && _hud.VolumeText(AudioService.MusicBus) == "50%"
            && _audioService.TryReadSavedVolumes(
                out float repeatMaster,
                out float repeatSfx,
                out float repeatMusic)
            && Mathf.Abs(repeatMaster - AudioService.DefaultMaster) < 0.001f
            && Mathf.Abs(repeatSfx - AudioService.DefaultSfx) < 0.001f
            && Mathf.Abs(repeatMusic - AudioService.DefaultMusic) < 0.001f;
        bool audioResetOk = audioResetSlidersOk && audioResetFileOk
            && audioResetReloadOk && audioResetRepeatOk;

        // 恢复 smoke 前的用户设置，避免在本机用户目录留下 35/45/25。
        if (audioSettingsBackup is not null)
        {
            File.WriteAllText(audioSettingsPath, audioSettingsBackup);
        }
        else if (File.Exists(audioSettingsPath))
        {
            File.Delete(audioSettingsPath);
        }

        _audioService.ReloadSettings();
        _hud.BindAudio(
            _audioService.MasterVolume,
            _audioService.SfxVolume,
            _audioService.MusicVolume);
        bool audioAllOk = audioBusesOk && audioStreamsOk && audioFileOk
            && audioReloadOk && audioSlidersOk && audioSilentOk && audioConfirmOk
            && audioResetOk;

        // —— 多存档槽位与自动存档（第 36 批）——
        // 槽位测试会真实写 user://；无论成败都恢复 smoke 启动前的用户存档。
        bool slotAllOk;
        string slotReport;
        try
        {
            slotAllOk = RunSlotSmoke(_simHost.Simulation, out slotReport);
        }
        catch (Exception exception)
        {
            slotAllOk = false;
            slotReport = "slots: exception=" + exception.Message + "\n";
        }
        finally
        {
            RestoreSaveSlotBackup(saveBackup);
        }

        // —— Android 返回键逐层关闭与双击退出（第 58 批）——
        bool backKeyAllOk;
        string backKeyReport;
        try
        {
            backKeyAllOk = RunBackKeySmoke(out backKeyReport);
        }
        catch (Exception exception)
        {
            backKeyAllOk = false;
            backKeyReport = "backKey: exception=" + exception.Message + "\n";
        }

        // —— 失败码中文文案全覆盖（第 59 批）——
        bool errorTextAllOk;
        string errorTextDetail;
        try
        {
            errorTextAllOk = RunErrorTextSmoke(out errorTextDetail);
        }
        catch (Exception exception)
        {
            errorTextAllOk = false;
            errorTextDetail = "error_text[smoke] exception=" + exception.Message + "\n";
        }

        // —— mod features（第 40 批，逻辑在 Main.Smoke.Mods.cs）——
        bool modAllOk = RunModSmokeSafe(out string modReport);

        // —— 顶栏待收获徽标与一键收获（第 46 批）——
        bool harvestBadgeAllOk;
        string harvestBadgeDetail;
        try
        {
            harvestBadgeAllOk = RunHarvestBadgeSmoke(out harvestBadgeDetail);
        }
        catch (Exception exception)
        {
            harvestBadgeAllOk = false;
            harvestBadgeDetail = "harvestBadge: exception=" + exception.Message + "\n";
        }

        // —— 地块信息面板生长进度条与剩余时间（第 47 批）——
        bool plotGrowthAllOk;
        string plotGrowthDetail;
        try
        {
            plotGrowthAllOk = RunPlotGrowthSmoke(out plotGrowthDetail);
        }
        catch (Exception exception)
        {
            plotGrowthAllOk = false;
            plotGrowthDetail = "plotGrowth: exception=" + exception.Message + "\n";
        }

        // —— 选中地块世界层标签与四角框状态着色（第 48 批）——
        bool plotTagAllOk;
        string plotTagDetail;
        try
        {
            plotTagAllOk = RunPlotTagSmoke(out plotTagDetail);
        }
        catch (Exception exception)
        {
            plotTagAllOk = false;
            plotTagDetail = "plotTag: exception=" + exception.Message + "\n";
        }

        // —— 顶栏限时机会红点（第 49 批）——
        bool opportunitiesAllOk;
        string opportunitiesDetail;
        try
        {
            opportunitiesAllOk = RunOpportunitiesSmoke(out opportunitiesDetail);
        }
        catch (Exception exception)
        {
            opportunitiesAllOk = false;
            opportunitiesDetail = "opportunities: exception=" + exception.Message + "\n";
        }

        // —— 顶栏饥饿动物徽标与一键喂食（第 50 批）——
        bool feedBadgeAllOk;
        string feedBadgeDetail;
        try
        {
            feedBadgeAllOk = RunFeedBadgeSmoke(out feedBadgeDetail);
        }
        catch (Exception exception)
        {
            feedBadgeAllOk = false;
            feedBadgeDetail = "feedBadge: exception=" + exception.Message + "\n";
        }

        // —— 顶栏极限文案兜底：4 位徽标 / 多字天气（第 57 批）——
        bool topBarTextAllOk;
        string topBarTextDetail;
        try
        {
            topBarTextAllOk = RunTopBarTextSmoke(out topBarTextDetail);
        }
        catch (Exception exception)
        {
            topBarTextAllOk = false;
            topBarTextDetail = "topBarText: exception=" + exception.Message + "\n";
        }

        // —— 种子面板信息补齐：种子价 / 当季 / 未解锁（本批）——
        bool seedsAllOk;
        string seedsDetail;
        try
        {
            seedsAllOk = RunSeedsSmoke(out seedsDetail);
        }
        catch (Exception exception)
        {
            seedsAllOk = false;
            seedsDetail = "seeds[smoke] cells=0 locked=0 ok=False\n"
                + "seedsDetail: exception=" + exception.Message + "\n";
        }

        // —— 地块种植计划世界层图标（第 51 批）——
        bool plotPlanMarkAllOk;
        string plotPlanMarkDetail;
        try
        {
            plotPlanMarkAllOk = RunPlotPlanMarkSmoke(out plotPlanMarkDetail);
        }
        catch (Exception exception)
        {
            plotPlanMarkAllOk = false;
            plotPlanMarkDetail = "plotPlanMark: exception=" + exception.Message + "\n";
        }

        // —— 暂停态、动效开关与飘字/音效收口（第 53 批）——
        bool motionAllOk;
        string motionDetail;
        try
        {
            motionAllOk = RunMotionSmoke(out motionDetail);
        }
        catch (Exception exception)
        {
            motionAllOk = false;
            motionDetail = "motion: exception=" + exception.Message + "\n";
        }

        // —— 系统面板帮助入口与玩法说明浮层（本批）——
        bool helpAllOk;
        string helpDetail;
        try
        {
            helpAllOk = RunHelpSmoke(out helpDetail);
        }
        catch (Exception exception)
        {
            helpAllOk = false;
            helpDetail = "help[smoke] sections=0 rows=0 close_btn=False back=False dim=False ok=False\n"
                + "helpDetail: exception=" + exception.Message + "\n";
        }

        // —— 城镇场所 / 投资详情浮层（本批）——
        bool townDetailAllOk;
        string townDetailDetail;
        try
        {
            townDetailAllOk = RunTownDetailSmoke(out townDetailDetail);
        }
        catch (Exception exception)
        {
            townDetailAllOk = false;
            townDetailDetail = "towndetail[smoke] places=0 investments=0"
                + " close=False back=False dim=True ok=False\n"
                + "towndetailDetail: exception=" + exception.Message + "\n";
        }

        // —— 观光点详情浮层（本批）——
        bool tourDetailAllOk;
        string tourDetailDetail;
        try
        {
            tourDetailAllOk = RunTourDetailSmoke(out tourDetailDetail);
        }
        catch (Exception exception)
        {
            tourDetailAllOk = false;
            tourDetailDetail = "tourdetail[smoke] tours=0"
                + " close=False back=False dim=True ok=False\n"
                + "tourdetailDetail: exception=" + exception.Message + "\n";
        }

        // —— 采集点详情浮层（本批）——
        bool gatherDetailAllOk;
        string gatherDetailDetail;
        try
        {
            gatherDetailAllOk = RunGatherDetailSmoke(out gatherDetailDetail);
        }
        catch (Exception exception)
        {
            gatherDetailAllOk = false;
            gatherDetailDetail = "gatherdetail[smoke] nodes=0"
                + " close=False back=False dim=True ok=False\n"
                + "gatherdetailDetail: exception=" + exception.Message + "\n";
        }

        // —— 车辆详情浮层（本批）——
        bool vehicleDetailAllOk;
        string vehicleDetailDetail;
        try
        {
            vehicleDetailAllOk = RunVehicleDetailSmoke(out vehicleDetailDetail);
        }
        catch (Exception exception)
        {
            vehicleDetailAllOk = false;
            vehicleDetailDetail = "vehicledetail[smoke] vehicles=0"
                + " close=False back=False dim=True ok=False\n"
                + "vehicledetailDetail: exception=" + exception.Message + "\n";
        }

        // —— 工人详情浮层（本批）——
        bool workerDetailAllOk;
        string workerDetailDetail;
        try
        {
            workerDetailAllOk = RunWorkerDetailSmoke(out workerDetailDetail);
        }
        catch (Exception exception)
        {
            workerDetailAllOk = false;
            workerDetailDetail = "workerdetail[smoke] workers=0"
                + " close=False back=False dim=True ok=False\n"
                + "workerdetailDetail: exception=" + exception.Message + "\n";
        }

        // —— 加工/组合配方详情浮层 ——
        bool recipeDetailAllOk;
        string recipeDetailDetail;
        try
        {
            recipeDetailAllOk = RunRecipeDetailSmoke(out recipeDetailDetail);
        }
        catch (Exception exception)
        {
            recipeDetailAllOk = false;
            recipeDetailDetail = "recipedetail[smoke] factory=0 combine=0"
                + " close=False back=False dim=True ok=False\n"
                + "recipedetailDetail: exception=" + exception.Message + "\n";
        }

        // —— 动物详情浮层 ——
        bool animalDetailAllOk;
        string animalDetailDetail;
        try
        {
            animalDetailAllOk = RunAnimalDetailSmoke(out animalDetailDetail);
        }
        catch (Exception exception)
        {
            animalDetailAllOk = false;
            animalDetailDetail = "animaldetail[smoke] animals=0"
                + " close=False back=False dim=True ok=False\n"
                + "animaldetailDetail: exception=" + exception.Message + "\n";
        }

        // —— 评鉴详情浮层 ——
        bool contestDetailAllOk;
        string contestDetailDetail;
        try
        {
            contestDetailAllOk = RunContestDetailSmoke(out contestDetailDetail);
        }
        catch (Exception exception)
        {
            contestDetailAllOk = false;
            contestDetailDetail = "contestdetail[smoke] contests=0"
                + " close=False back=False dim=True ok=False\n"
                + "contestdetailDetail: exception=" + exception.Message + "\n";
        }

        // —— 委托详情浮层 ——
        bool requestDetailAllOk;
        string requestDetailDetail;
        try
        {
            requestDetailAllOk = RunRequestDetailSmoke(out requestDetailDetail);
        }
        catch (Exception exception)
        {
            requestDetailAllOk = false;
            requestDetailDetail = "requestdetail[smoke] requests=0"
                + " close=False back=False dim=True ok=False\n"
                + "requestdetailDetail: exception=" + exception.Message + "\n";
        }

        // —— 建筑详情浮层 ——
        bool buildDetailAllOk;
        string buildDetailDetail;
        try
        {
            buildDetailAllOk = RunBuildDetailSmoke(out buildDetailDetail);
        }
        catch (Exception exception)
        {
            buildDetailAllOk = false;
            buildDetailDetail = "builddetail[smoke] buildings=0 close=False back=False dim=True ok=False\n"
                + "builddetailDetail: exception=" + exception.Message + "\n";
        }

        // —— 作物详情浮层 ——
        bool cropDetailAllOk;
        string cropDetailDetail;
        try
        {
            cropDetailAllOk = RunCropDetailSmoke(out cropDetailDetail);
        }
        catch (Exception exception)
        {
            cropDetailAllOk = false;
            cropDetailDetail = "cropdetail[smoke] crops=0 close=False back=False dim=True ok=False\n"
                + "cropdetailDetail: exception=" + exception.Message + "\n";
        }

        // —— 成长详情浮层 ——
        bool growthDetailAllOk;
        string growthDetailDetail;
        try
        {
            growthDetailAllOk = RunGrowthDetailSmoke(out growthDetailDetail);
        }
        catch (Exception exception)
        {
            growthDetailAllOk = false;
            growthDetailDetail = "growthdetail[smoke] licenses=0 research=0 close=False back=False dim=True ok=False\n"
                + "growthdetailDetail: exception=" + exception.Message + "\n";
        }

        // —— 道具详情浮层 ——
        bool itemDetailAllOk;
        string itemDetailDetail;
        try
        {
            itemDetailAllOk = RunItemDetailSmoke(out itemDetailDetail);
        }
        catch (Exception exception)
        {
            itemDetailAllOk = false;
            itemDetailDetail = "itemdetail[smoke] items=0 close=False back=False dim=True ok=False\n"
                + "itemdetailDetail: exception=" + exception.Message + "\n";
        }

        bool mapOk = map.Width >= 18 && map.Height >= 26;
        bool animationsOk = buildingAnimations >= 1
            && animalAnimations == animals
            && shadowActors == animals + workers + visitors;
        bool ok = plots == 64
            && plotNodes == 64
            && startDaytime
            && terrainOk
            && terrainMixOk
            && occlusionOk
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
            && quantityOk
            && weatherAllOk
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
            && rebindOk
            && shopBuyOk
            && shopSaveOk
            && shopUnknownOk
            && shopGoldOk
            && shopFullOk
            && requestAcceptOk
            && requestDeliverOk
            && requestRewardOk
            && requestRetryOk
            && requestUnknownOk
            && requestNotAcceptedOk
            && requestSaveOk
            && requestOneValidateOk
            && requestOnePartialOk
            && requestOneStockShortOk
            && requestOneCompleteOk
            && requestOneHudOk
            && skillShelfOk
            && skillBuyOk
            && skillAlreadyOk
            && skillUnknownOk
            && skillNotInShopOk
            && skillRefreshOk
            && skillSaveOk
            && skillAutoOk
            && skillDetailOk
            && skillDetailCloseOk
            && skillDetailUnknownOk
            && bibleContentOk
            && bibleNewGameEmpty
            && bibleRowCount == bibleContentCount
            && bibleHarvestOk
            && bibleRepeatOk
            && bibleAutoCountOk
            && bibleProduceOk
            && bibleCommandOk
            && bibleFailuresOk
            && bibleSaveOk
            && bibleDetailOk
            && bibleDetailButtonCloseOk
            && bibleDetailBackdropCloseOk
            && bibleDetailEscCloseOk
            && bibleDetailDisabledOk
            && bibleDetailProductOk
            && itemsOk
            && logOk
            && buildAllOk
            && landAllOk
            && workerAllOk
            && plotOpsAllOk
            && craftAllOk
            && gatherAllOk
            && vehicleAllOk
            && growthAllOk
            && townAllOk
            && toursAllOk
            && deliveryAllOk
            && contestsAllOk
            && storiesAllOk
            && audioAllOk
            && slotAllOk
            && backKeyAllOk
            && errorTextAllOk
            && modAllOk
            && harvestBadgeAllOk
            && plotGrowthAllOk
            && plotTagAllOk
            && opportunitiesAllOk
            && feedBadgeAllOk
            && topBarTextAllOk
            && seedsAllOk
            && plotPlanMarkAllOk
            && motionAllOk
            && helpAllOk
            && townDetailAllOk
            && tourDetailAllOk
            && gatherDetailAllOk
            && vehicleDetailAllOk
            && workerDetailAllOk
            && recipeDetailAllOk
            && animalDetailAllOk
            && contestDetailAllOk
            && requestDetailAllOk
            && buildDetailAllOk
            && cropDetailAllOk
            && growthDetailAllOk
            && itemDetailAllOk;

        bool commandCoverageOk = RunCommandCoverageSmoke(out string commandCoverageDetail);
        ok = ok && commandCoverageOk;

        string report =
            "== smoke test ==\n"
            + "tick=" + sim.Tick + "\n"
            + "startHour=" + startHour + " startDaytime=" + startDaytime + "\n"
            + "map=" + map.Width + "x" + map.Height + " mapOk=" + mapOk + "\n"
            + "plots=" + plots + "\n"
            + "plotNodes=" + plotNodes + "\n"
            + "terrainNodes=" + terrainNodes + " terrainTiles=" + terrainTiles
            + " expected=" + expectedTerrainTiles + " terrainOk=" + terrainOk + "\n"
            + "terrainMix: grassVariants=" + grassVariantsUsed.ToString("b4")
            + " roadMasks=" + roadMaskCoverage.ToString("b16")
            + " farmlandMasks=" + farmlandMaskCoverage.ToString("b16")
            + " mixOk=" + terrainMixOk + "\n"
            + "occlusion: layers=" + occlusionLayers.ToString("b3") + " trees=" + _world.TreeDecorCount
            + " ok=" + occlusionOk + "\n"
            + "cropSprites=" + cropSprites + "\n"
            + "buildings=" + buildings + " wide(>=4 cells)=" + wideBuildings + "\n"
            + "animals=" + animals + " idleAnimated=" + animalAnimations + "\n"
            + "workers=" + workers + "\n"
            + "visitors=" + visitors + "\n"
            + "animations: buildings=" + buildingAnimations
            + " shadowActors=" + shadowActors + " animationsOk=" + animationsOk + "\n"
            + "maturePlots=" + mature + "\n"
            + harvestBadgeDetail
            + plotGrowthDetail
            + plotTagDetail
            + opportunitiesDetail
            + feedBadgeDetail
            + topBarTextDetail
            + seedsDetail
            + plotPlanMarkDetail
            + motionDetail
            + helpDetail
            + townDetailDetail
            + tourDetailDetail
            + gatherDetailDetail
            + vehicleDetailDetail
            + workerDetailDetail
            + recipeDetailDetail
            + animalDetailDetail
            + contestDetailDetail
            + requestDetailDetail
            + buildDetailDetail
            + cropDetailDetail
            + growthDetailDetail
            + itemDetailDetail
            + "nightTint=" + nightTint + " color=" + night.R.ToString("0.00")
            + "/" + night.G.ToString("0.00") + "/" + night.B.ToString("0.00") + "\n"
            + "barnSlots=" + barnSlots + "\n"
            + "noticesAdded=" + noticesAdded + " queue=" + noticeQueue + "\n"
            + "warehousePanel=" + warehouseOpen + " seedPanel=" + seedOpen + " actionPanel=" + actionOpen + "\n"
            + "warehouseSell: crop=tomato sold=" + soldUnits + " gold=" + soldGold
            + " expected=" + soldExpected + " sellOk=" + sellOk + "\n"
            + "quantity: qty=" + quantityChosen + " text=" + quantityText
            + " sold=" + quantitySold + " ok=" + quantityOk + "\n"
            + "weather: entry=" + weatherEntryClickable + " open=" + weatherOpen
            + " close=" + weatherClosed + " api=" + weatherApiOpen + "\n"
            + "weatherData: season=[" + weatherSeasonText + "]"
            + " week=[" + weatherWeekText + "]"
            + " next=[" + weatherNextText + "]"
            + " crops=" + _hud.WeatherCropCount + "/" + expectedSeasonCrops
            + " seasonOk=" + weatherSeasonOk + " weekOk=" + weatherWeekOk
            + " nextOk=" + weatherNextOk + " cropsOk=" + weatherCropsOk
            + " allOk=" + weatherAllOk + "\n"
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
            + "shop: cost=" + shopCost
            + " animals=" + shopAnimalsBefore + "->" + shopAnimalsAfter
            + " events=" + shopEventCount + " buyOk=" + shopBuyOk
            + " saveOk=" + shopSaveOk + "\n"
            + "shopFail: unknown=" + shopUnknownOk + "(code " + shopUnknownCode + ")"
            + " insufficientGold=" + shopGoldOk
            + " penFull=" + shopFullOk + "(code " + shopFullCode + ")\n"
            + "request: months=" + requestMonths
            + " progress=" + requestProgressBefore + "->" + requestProgressAfter
            + " carrot=" + requestCarrotBefore + "->" + requestCarrotAfter
            + " corn=" + requestCornBefore + "->" + requestCornAfter
            + " gold=" + requestGoldBefore + "->" + requestGoldAfter
            + " goldDelta=" + requestGoldDelta + " reward=" + requestReward
            + " events=" + requestAcceptedEvents + "/" + requestCompletedEvents
            + " acceptOk=" + requestAcceptOk + " deliverOk=" + requestDeliverOk
            + " rewardOk=" + requestRewardOk + "\n"
            + "requestFail: retry=" + requestRetryOk + "(code " + requestAcceptRetryCode + ")"
            + " unknown=" + requestUnknownOk + "(code " + requestUnknownCode + ")"
            + " notAccepted=" + requestNotAcceptedOk + "(code " + requestNotAcceptedCode + ")"
            + " saveOk=" + requestSaveOk + "\n"
            + "requestOne: validateOk=" + requestOneValidateOk
            + " partialOk=" + requestOnePartialOk
            + " stockShortOk=" + requestOneStockShortOk + "(required " + requestOneShortRequired + ")"
            + " completeOk=" + requestOneCompleteOk + "(events " + requestOneCompletedEvents + ")"
            + " hudOk=" + requestOneHudOk + " [" + requestOneDetail + "]\n"
            + "skills: slots=" + skillSlots + " filled=" + skillFilled
            + " untilRefresh=" + skillUntilRefresh
            + " bought=" + skillBoughtId + " price=" + skillPrice
            + " gold=" + skillGoldBefore + "->" + skillGoldAfter
            + " shelfOk=" + skillShelfOk + " buyOk=" + skillBuyOk + "\n"
            + "skillsFail: already=" + skillAlreadyOk + "(code " + skillAlreadyCode + ")"
            + " unknown=" + skillUnknownOk + "(code " + skillUnknownCode + ")"
            + " notInShop=" + skillNotInShopOk + "(code " + skillNotInShopCode + ")"
            + " offShelf=" + skillOffShelfId + "\n"
            + "skillsRefresh: cost=" + skillRefreshCost
            + " events=" + skillRefreshEvents + " offers=" + skillRefreshOffers
            + " count=" + skillRefreshCount + "->" + skillRefreshCountAfter
            + " refreshOk=" + skillRefreshOk + " saveOk=" + skillSaveOk + "\n"
            + "skillsAuto: from=" + skillAutoCountBefore + "->" + skillAutoCountAfter
            + " events=" + skillAutoEvents + " paid=" + skillAutoPaid
            + " cost=" + skillAutoCost + " offers=" + skillAutoOffers
            + " autoOk=" + skillAutoOk + "\n"
            + "skillDetail: open=" + skillDetailOk + " close=" + skillDetailCloseOk
            + " unknown=" + skillDetailUnknownOk + " effects=" + skillDetailEffects
            + " title=" + skillDetailTitle + " rarity=" + skillDetailRarity
            + " price=" + skillDetailPrice + " first=" + skillDetailFirstEffect + "\n"
            + "bibles: count=" + bibleContentCount + " crops=" + bibleCropEntries
            + " rows=" + bibleRowCount + "/" + bibleContentCount
            + " contentOk=" + bibleContentOk + " newGameEmpty=" + bibleNewGameEmpty + "\n"
            + "bibleHarvest: plant=" + biblePlant1 + " stage=" + bibleStage
            + " progress=" + bibleProgress + " mature=" + bibleMature + " error=" + bibleFirstError
            + " events=" + bibleFirstEvents + " first=" + bibleFirstFlag
            + " count=" + bibleFirstCount + " harvestOk=" + bibleHarvestOk + "\n"
            + "bibleRepeat: plant=" + biblePlant2 + " error=" + bibleSecondError
            + " events=" + bibleRepeatEvents + " first=" + bibleRepeatFlag
            + " count=" + bibleRepeatCount + " repeatOk=" + bibleRepeatOk + "\n"
            + "bibleProduce: egg=" + bibleEggCount + " milk=" + bibleMilkCount
            + " flour=" + bibleFlourCount + " perEventOk=" + bibleAutoCountOk
            + " produceOk=" + bibleProduceOk + "\n"
            + "bibleCommand: cornEvents=" + bibleCornEvents + " first=" + bibleCornFlag
            + " count=" + bibleCornCount + " commandOk=" + bibleCommandOk + "\n"
            + "bibleFail: unknown=" + bibleUnknownCode + " zero=" + bibleZeroCode
            + " failuresOk=" + bibleFailuresOk + " saveOk=" + bibleSaveOk + "\n"
            + "bibleDetail: open=" + bibleDetailOk
            + " buttonClose=" + bibleDetailButtonCloseOk
            + " backdropClose=" + bibleDetailBackdropCloseOk
            + " escClose=" + bibleDetailEscCloseOk
            + " disabled=" + bibleDetailDisabledOk
            + " undiscovered=" + bibleDetailUndiscovered
            + " product=" + bibleDetailProductOk
            + " title=" + bibleDetailTitle + " kind=" + bibleDetailKind
            + " rows=" + bibleDetailRows + " count=" + bibleDetailCount + "\n"
            + "items: count=" + itemCount + " kinds=" + itemKindMask
            + " contentOk=" + itemContentOk + " defsOk=" + itemDefsOk
            + " kindsOk=" + itemKindsOk + " initialOk=" + itemInitialOk + "\n"
            + "itemsBuy: before=" + fertilizerBefore
            + " goldDelta=" + itemBuyResult.GoldDelta + " amount=" + itemBuyResult.Amount
            + " events=" + itemBoughtEvents + " units=" + itemBoughtUnits
            + " buyOk=" + itemBuyOk + " unknownOk=" + itemUnknownOk + "\n"
            + "itemsCap: capOk=" + itemCapOk + " required=" + itemCapResult.Required
            + " poorOk=" + itemPoorOk + "\n"
            + "itemsUse: noCropOk=" + noCropOk + " noCropStockOk=" + noCropStockOk
            + " waterOk=" + itemWaterOk + " workOk=" + itemWorkOk
            + " workStockOk=" + itemWorkStockOk + " outOfStockOk=" + itemOutOfStockOk + "\n"
            + "itemsAt: empty=" + itemUseAtEmptyOk + " badTarget=" + itemUseAtBadTargetOk
            + " water=" + itemWaterAtOk + " isolated=" + itemWaterAtIsolatedOk
            + " work=" + itemWorkAtOk + " workIsolated=" + itemWorkAtIsolatedOk
            + " outOfStock=" + itemOutOfStockAtOk + " hud=" + itemUseAtHudOk
            + " " + itemUseAtDetail + "\n"
            + "itemsSave: saveOk=" + itemSaveOk + " rowsOk=" + itemRowsOk
            + " rows=" + _hud.ItemRowCount + "/" + itemCount + " itemsOk=" + itemsOk + "\n"
            + "log: initial=" + logInitialCount
            + " seqOk=" + logSeqOk + " dayOk=" + logDayOk
            + " harvest=" + logAfterHarvest + " value=" + logHarvestValue
            + " sell=" + logAfterSell + " income=" + logSellIncome + " value=" + logSellValue
            + " harvestOk=" + logHarvestOk + " sellOk=" + logSellOk + "\n"
            + "logCap: count=" + logCappedCount + "/" + logMax
            + " capOk=" + logCapOk + " saveOk=" + logSaveOk + "\n"
            + "logHud: rows=" + logHudRows + " top=" + logHudTop
            + " actionOk=" + logHudActionOk + " newest=" + logHudNewestHandle + "#" + logHudNewestSeq
            + " hudOk=" + logHudOk + " logOk=" + logOk + "\n"
            + "logFilter: tabs=" + logFilterTabs + " marketRows=" + logFilterMarketRows
            + " marketTop=" + logFilterMarketTop
            + " marketOk=" + logFilterMarketOk + " noneOk=" + logFilterNoneOk
            + " readOnlyOk=" + logFilterReadOnlyOk + "\n"
            + "logUnread: count=" + logUnreadCount + " text=" + logUnreadText
            + " unreadOk=" + logUnreadOk + " zeroOk=" + logUnreadZeroOk
            + " textOk=" + logUnreadTextOk + "\n"
            + "build: id=" + buildBuildingId + " cell=" + buildCellX + "," + buildCellY
            + " cost=" + buildCost + " gold=" + buildGoldBefore + "->" + buildGoldAfterPlace
            + " buildings=" + placeBuildingsBefore + "->" + placeBuildingsAfterPlace
            + " world=" + placeWorldBuildingsBefore + "->" + placeWorldBuildingsAfter
            + " placeOk=" + buildOk + "\n"
            + "buildMode: rows=" + buildRows + "/" + buildSim.Content.Buildings.Count
            + " highlights=" + placeHighlights + " invalid=" + buildInvalidCount
            + " panelOk=" + buildPanelOk + " modeOk=" + buildModeOk
            + " cancelOk=" + buildCancelOk
            + " categoryOk=" + buildCategoryOk + " dangerOk=" + buildDangerOk
            + " compactOk=" + buildCompactOk + " previewOk=" + buildPreviewOk + "\n"
            + "demolish: buildings=" + placeBuildingsAfterDemolish
            + " world=" + _world.BuildingCount
            + " gold=" + buildGoldAfterDemolish + " removal=" + buildRemoval
            + " ok=" + demolishOk + "\n"
            + "road: cell=" + roadCellX + "," + roadCellY
            + " cost=" + roadCost + " removeCost=" + roadRemovalCost
            + " count=" + roadCountBefore + "->" + roadCountAfterPlace + "->" + roadCountAfterRemove
            + " gold=" + roadGoldBefore + "->" + roadGoldAfterPlace + "->" + roadGoldAfterRemove
            + " placeOk=" + roadOk + " removeOk=" + roadRemoveOk + "\n"
            + "buildInvalid: noBuilding=" + buildNoBuilding.Error
            + " noRoad=" + buildNoRoad.Error + " ok=" + buildInvalidOk
            + " allOk=" + buildAllOk + "\n"
            + "land: rows=" + landRows + "/" + buildSim.Content.LandParcels.Count
            + " panelOk=" + landPanelOk
            + " buy=" + landBuyId + " cost=" + landCost
            + " plots=" + landPlotsBefore + "->" + landPlotsAfter
            + " nodes=" + landNodesBefore + "->" + landNodesAfter
            + " gold=" + landGoldBefore + "->" + landGoldAfterBuy
            + " buyOk=" + landBuyOk + "\n"
            + "landClear: id=" + landClearId + " cost=" + landClearCost
            + " gold=" + landGoldAfterBuy + "->" + landGoldAfterClear
            + " obstacles=" + landObstaclesBefore + "->" + landObstaclesAfter
            + " clearOk=" + landClearOk + "\n"
            + "landInvalid: alreadyPurchased=" + landBuyAgain.Error
            + " alreadyCleared=" + landClearAgain.Error
            + " noObstacle=" + landNoObstacle.Error
            + " previous=" + landPreviousOk
            + " obstacleInTheWay=" + landObstacleBlockedOk
            + " saveOk=" + landSaveOk
            + " allOk=" + landAllOk + "\n"
            + "workers: rows=" + workerRows + " hireRows=" + workerHireRows
            + "/" + workerSim.Content.Workers.Count
            + " panelOk=" + workerPanelOk
            + " hire=" + workerHireId + " cost=" + workerHireCost
            + " count=" + workerCountBefore + "->" + workerCountAfterHire
            + " world=" + worldWorkersBefore + "->" + worldWorkersAfterHire
            + " housing=" + housingBefore + "->" + housingAfterHire
            + " gold=" + workerGoldBefore + "->" + workerGoldAfterHire
            + " events=" + workerHiredEvents
            + " row=" + workerRowName + "/" + workerRowStatus
            + " hireOk=" + workerHireOk + "\n"
            + "workersEquip: id=" + workerEquipId + " cost=" + workerEquipCost
            + " bonusBp=" + workerEquipBonus
            + " gold=" + workerGoldAfterHire + "->" + workerGoldAfterEquip
            + " events=" + workerEquipEvents
            + " label=" + workerRowEquip
            + " equipOk=" + workerEquipOk + " saveOk=" + workerSaveOk + "\n"
            + "workersFire: count=" + workerCountAfterHire + "->" + workerCountAfterFire
            + " world=" + worldWorkersAfterHire + "->" + worldWorkersAfterFire
            + " housing=" + housingAfterHire + "->" + housingAfterFire
            + " events=" + workerFiredEvents
            + " fireOk=" + workerFireOk + "\n"
            + "workersInvalid: hireUnknown=" + workerHireUnknown.Error
            + " housingFull=" + workerHousingFull.Error
            + " equipUnknown=" + workerEquipUnknown.Error
            + " equipAgain=" + workerEquipAgain.Error
            + " fireNonWorker=" + workerFireNonWorker.Error
            + " equipNonWorker=" + workerEquipNonWorker.Error
            + " invalidOk=" + workerInvalidOk
            + " allOk=" + workerAllOk + "\n"
            + "plotOps: plot=" + plotOpsPlot
            + " infoEmpty=" + plotInfoEmpty
            + " soil=" + plotHasSoil + " fallowed=" + plotProbeFallowed
            + " probeFallow=" + plotProbeFallow.Error + " probeTill=" + plotProbeTill.Error
            + " panelOpen=" + plotPanelOpen
            + " till=" + plotTillFlag + " fallow=" + plotFallowFlag
            + " panelOk=" + plotOpsPanelOk
            + " planItems=" + plotPlanItemCount + "/" + plotExpectedPlanItems
            + " workerItems=" + plotWorkerItemCount
            + " candidates=" + plotPlanCropCandidates + "\n"
            + "plotFallow: events=" + plotFallowEvents
            + " gold=" + plotGoldBeforeFallow + "->" + plotGoldAfterFallow
            + " again=" + plotFallowAgain.Error
            + " plantBlocked=" + plotPlantFallowed.Error
            + " ok=" + plotFallowOk + "\n"
            + "plotTill: events=" + plotTillEvents
            + " cost=" + plotTillCost
            + " gold=" + plotGoldAfterFallow + "->" + plotGoldAfterTill
            + " again=" + plotTillAgain.Error
            + " notAPlot=" + plotTillNotAPlot.Error
            + " ok=" + plotTillOk + "\n"
            + "plotPlan: crop=" + plotPlanCropId + " seedCost=" + plotSeedCost
            + " planted=" + plotPlanPlantedEvents
            + " gold=" + plotGoldBeforePlan + "->" + plotGoldAfterPlan
            + " worker=" + plotPreferredWorkerId
            + " planOk=" + plotPlanOk + " workerOk=" + plotWorkerOk + "\n"
            + "plotPlanInvalid: unknown=" + plotPlanUnknown.Error
            + " nonWorker=" + plotWorkerNonWorker.Error
            + " invalidOk=" + plotOpsInvalidOk
            + " saveOk=" + plotSaveOk
            + " allOk=" + plotOpsAllOk + "\n"
            + "craft: factoryRows=" + _hud.FactoryRecipeRowCount
            + "/" + craftSim.Content.FactoryRecipes.Count
            + " combineRows=" + _hud.CombinationRecipeRowCount
            + "/" + craftSim.Content.CombinationRecipes.Count
            + " panelOk=" + craftPanelOk
            + " textOk=" + craftFactoryTextOk + "\n"
            + "craftFactory: id=" + craftFactoryId
            + " input=" + craftInputBefore + "->" + craftInputAfterStart
            + " output=" + craftOutputBefore + "->" + craftOutputAfter
            + " jobs=" + craftActiveBefore + "->" + craftActiveAfterStart + "->" + craftActiveAfterDone
            + " events=" + craftStartedEvents + "/" + craftCompletedEvents
            + " locked=" + craftFactoryLocked.Error
            + " startOk=" + craftFactoryStarted + " doneOk=" + craftFactoryDone + "\n"
            + "craftCombine: id=" + craftCombineId
            + " units=" + craftCombineUnits + " quality=" + craftCombineQuality
            + " gold=" + craftCombineGoldBefore + "->" + craftCombineGoldAfter
            + " events=" + craftCombineEvents
            + " again=" + craftCombineAgain.Error
            + " text=[" + craftCombineText + "]"
            + " textOk=" + craftCombineTextOk + " ok=" + craftCombineOk + "\n"
            + "craftInvalid: factoryUnknown=" + craftFactoryUnknown.Error
            + " combineUnknown=" + craftCombineUnknown.Error
            + " invalidOk=" + craftInvalidOk + " saveOk=" + craftSaveOk
            + " allOk=" + craftAllOk + "\n"
            + "gather: rows=" + gatherRowCount
            + "/" + live.Content.GatheringNodes.Count
            + " panelOk=" + gatherPanelOk + " textOk=" + gatherTextOk
            + " openOk=" + gatherOpenOk + "\n"
            + "gatherOne: events=" + gatherEvents + " units=" + gatherUnits
            + " gold=" + gatherGold + " apple=" + appleBefore + "->" + appleAfter
            + " ok=" + gatherOneOk + "\n"
            + "gatherEmpty: again=" + oakEmpty.Error + " regrowTicks=" + regrowTicks
            + " ok=" + gatherEmptyOk + " regrowOk=" + gatherRegrowOk + "\n"
            + "gatherSeason: season=" + live.Date.SeasonIndex + " closed=" + mapleClosed
            + " check=" + mapleCheck.Error + " unknown=" + gatherUnknown.Error
            + " ok=" + seasonOk + " invalidOk=" + gatherInvalidOk + "\n"
            + "vehicle: rows=" + vehicleRowCount
            + "/" + live.Content.Vehicles.Count
            + " panelOk=" + gatherPanelOk + " textOk=" + vehicleTextOk + "\n"
            + "vehicleBuy: events=" + vehicleBuyEvents + " value=" + handcartValue
            + " world=" + vehicleWorldBefore + "->" + _world.VehicleCount
            + " capacity=" + cartCapacity + " again=" + cartAgain.Error
            + " ok=" + vehicleBuyOk + "\n"
            + "vehicleUpgrade: events=" + vehicleUpgradeEvents
            + " level=" + vehicleUpgradeLevel + " cost=" + upgradeCost
            + " capacity=" + cartCapacity + "->" + cartCapacityAfter
            + " unknown=" + vehicleUnknown.Error
            + " ok=" + vehicleUpgradeOk + " invalidOk=" + vehicleInvalidOk + "\n"
            + "gatherVehicleSave: saveOk=" + gatherSaveOk
            + " allOk=" + (gatherAllOk && vehicleAllOk) + "\n"
            + "growth: licenseRows=" + licenseRows + "/" + live.Content.Licenses.Count
            + " researchRows=" + researchRows + "/" + live.Content.Research.Count
            + " panelOk=" + growthPanelOk + " textOk=" + growthTextOk + "\n"
            + "license: id=strawberry_license cost="
            + (strawberryLicense is not null ? strawberryLicense.Cost : -1)
            + " locked=" + strawberryLocked.Error
            + " events=" + licenseEvents
            + " gold=" + licenseGoldBefore + "->" + licenseGoldAfterBuy
            + " unlocked=" + licenseUnlocked + " planted=" + strawberryPlanted
            + " lockedOk=" + licenseLockedOk + " buyOk=" + licenseBuyOk + "\n"
            + "research: prereq=" + researchPrerequisiteBlocked.Error
            + " prereqOk=" + researchPrerequisiteOk
            + " soilEvents=" + soilEvents + " carrotEvents=" + carrotResearchEvents
            + " gold=" + researchGoldBefore + "->" + researchGoldAfterBuy
            + " soil=" + soilUnlocked + " carrot=" + carrotUnlocked
            + " buyOk=" + researchBuyOk + "\n"
            + "growthSave: saveOk=" + growthSaveOk
            + " allOk=" + growthAllOk + "\n"
            + "town: placeRows=" + placeRows + "/" + live.Content.Places.Count
            + " investmentRows=" + investmentRows + "/" + live.Content.Investments.Count
            + " panelOk=" + townPanelOk + " textOk=" + townTextOk
            + " conditionsOk=" + placeConditionsOk + "\n"
            + "place: id=farmers_market cost="
            + (marketDef is not null ? marketDef.Cost : -1)
            + " events=" + placeEvents
            + " gold=" + placeGoldBefore + "->" + (placeGoldBefore - (marketDef?.Cost ?? 0))
            + " opened=" + live.Rules.Unlocks.IsPlaceOpened(marketHandle)
            + " openOk=" + placeOpenOk + " alreadyOk=" + placeAlreadyOk
            + " blocked=" + observatoryBlocked.Error + "\n"
            + "invest: id=bakery_bond events=" + bakeryEventCount
            + " shares=" + investmentShares
            + " cost=" + investmentCost
            + " expectedSecond=" + expectedSecondCost
            + " costOk=" + secondCostOk
            + " goldDelta=" + (investmentGoldAfter - GoldOf(live))
            + " next=" + live.Rules.Economy.InvestmentCost(bakeryHandle)
            + " buyOk=" + investmentBuyOk
            + " addOk=" + investmentAddOk
            + " onceOk=" + investmentOnceOk
            + " saveOk=" + townSaveOk + " allOk=" + townAllOk + "\n"
            + "tours: rows=" + tourRows + "/" + live.Content.Tours.Count
            + " found=" + foundTours + " events=" + discoveredTours.Count
            + " panelOk=" + tourPanelOk + " initialOk=" + tourInitialOk
            + " discoverOk=" + tourDiscoverOk + " failuresOk=" + tourFailuresOk + "\n"
            + "tourExec: score=" + farmScore + "/" + farmEventScore
            + " goldDelta=" + farmGoldDelta + "/" + farmEventGold
            + " events=" + farmTourEvents
            + " cooldown=" + live.Rules.Tours.IsTourOnCooldown(farmWalkHandle)
            + " executeOk=" + tourExecuteOk + " saveOk=" + tourSaveOk
            + " allOk=" + toursAllOk + "\n"
            + "delivery: customers=" + deliveryCustomerCount
            + " order=" + (liveOrderCustomer?.Name ?? "-")
            + " crop=" + (liveOrderCrop >= 0 ? live.Content.Crops[liveOrderCrop].Name : "-")
            + " units=" + liveOrder.Required
            + " unitPrice=" + deliveryUnitPrice
            + " expected=" + deliveryExpected
            + " initialOk=" + deliveryInitialOk + " hudOk=" + deliveryHudOk + "\n"
            + "deliveryFulfill: events=" + deliveryEvents
            + " gold=" + deliveryGoldBefore + "->" + deliveryGoldAfter
            + " stock=" + deliveryStockBefore + "->" + deliveryStockAfter
            + " phase=" + liveOrderAfter.Phase
            + " paid=" + liveOrderAfter.PaidGold
            + " fulfillOk=" + deliveryFulfillOk + " againOk=" + deliveryAgainOk
            + " saveOk=" + deliverySaveOk + "\n"
            + "deliveryCycle: createOk=" + deliveryCreateOk
            + " expireOk=" + deliveryExpireOk
            + " shortOk=" + deliveryShortOk
            + " noOrderOk=" + deliveryNoOrderOk
            + " allOk=" + deliveryAllOk + "\n"
            + "contests: rows=" + contestRows + "/" + live.Content.Contests.Count
            + " panelOk=" + contestPanelOk + " initialOk=" + contestInitialOk
            + " failuresOk=" + contestFailuresOk + " enterOk=" + contestEnterOk + "\n"
            + "contestSubmit: score=" + eggJudgeScore + " quality=" + eggJudgeQuality
            + " rank=" + eggJudgeRank + "/" + (eggJudgeRivals + 1)
            + " prize=" + eggJudgePrize + " events=" + eggJudgeEvents
            + " stock=" + eggStockBefore + "->" + eggStockAfter
            + " submitOk=" + contestSubmitOk + "\n"
            + "contestLose: rank=" + expoJudgeRank + "/" + (expoJudgeRivals + 1)
            + " prize=" + expoJudgePrize + " won=" + expoJudgeWon
            + " loseOk=" + contestLoseOk + "\n"
            + "contestProduce: berryEntered=" + live.Rules.Contests.IsEntered(berryShowHandle)
            + " error=" + berrySubmit.Error + " required=" + berrySubmit.Required
            + " produceOk=" + contestProduceOk
            + " saveOk=" + contestSaveOk + " monthOk=" + contestMonthOk
            + " allOk=" + contestsAllOk + "\n"
            + "story: count=" + storyContentCount
            + " started=" + startedStories
            + " rows=" + _hud.StoryRowCount
            + " initialOk=" + storyInitialOk + " panelOk=" + storyPanelOk
            + " failuresOk=" + storyFailuresOk + "\n"
            + "storyChoice: events=" + storyChoiceEvents + "/" + storyResolvedEvents
            + " node=" + storyLastNode + " choice=" + storyLastChoice
            + " goldDelta=" + storyLastGold
            + " gift=" + storyGiftHandle + "x" + storyGiftUnits
            + " watered=" + storyWateredPlots
            + " nodeOk=" + storyNodeOk + " choiceOk=" + storyChoiceOk
            + " lockedOk=" + storyLockedOk + " saveOk=" + storySaveOk + "\n"
            + "storyMonth: ok=" + storyMonthOk
            + " waterOk=" + storyWaterOk + " truncateOk=" + storyTruncateOk
            + " allOk=" + storiesAllOk + "\n"
            + "audio: buses=" + audioBusesOk + "(" + audioMasterIndex + "/"
            + audioSfxIndex + "/" + audioMusicIndex + ")"
            + " streams=" + audioStreamsOk
            + " file=" + audioFileOk
            + " saved=" + savedMaster.ToString("0.00") + "/"
            + savedSfx.ToString("0.00") + "/" + savedMusic.ToString("0.00")
            + " reload=" + audioReloadOk
            + " sliders=" + audioSlidersOk
            + " silent=" + audioSilentOk
            + " confirm=" + audioConfirmOk
            + " reset=" + audioResetOk
            + "(sliders=" + audioResetSlidersOk
            + " file=" + audioResetFileOk
            + " reload=" + audioResetReloadOk
            + " repeat=" + audioResetRepeatOk + ")"
            + " allOk=" + audioAllOk + "\n"
            + "commands: " + commandCoverageDetail + "\n"
            + slotReport
            + backKeyReport
            + errorTextDetail
            + modReport
            + "result=" + (ok ? "PASS" : "FAIL") + "\n";

        UiMotion.ReducedMotion = previousReducedMotion;
        GD.Print(report);
        WriteSmokeReport(report);
        GetTree().Quit(ok ? 0 : 1);
    }

    /// <summary>与面板同一套规则：Text 为空退回 Name，再把 {0} 替换成 Value。</summary>
    private static string ResolveLogText(EventLogDef definition, long value)
    {
        string text = string.IsNullOrEmpty(definition.Text) ? definition.Name : definition.Text;
        return (text ?? string.Empty).Replace("{0}", value.ToString());
    }

    /// <summary>找第一个 Validate 通过的可卖作物；只读内容表，不做价格判断。</summary>
    private static string FindSellableCrop(ISimulation simulation)
    {
        for (int handle = 0; handle < simulation.Content.Crops.Count; handle++)
        {
            string cropId = simulation.Content.Crops[handle].Id;
            if (simulation.Validate(new SellCrop(cropId, 1)).IsSuccess)
            {
                return cropId;
            }
        }

        return string.Empty;
    }

    /// <summary>找第一个 Validate 通过的可买道具；用于低成本制造未读日志。</summary>
    private static string FindBuyableItem(ISimulation simulation)
    {
        for (int handle = 0; handle < simulation.Content.Items.Count; handle++)
        {
            string itemId = simulation.Content.Items[handle].Id;
            if (simulation.Validate(new BuyItem(itemId)).IsSuccess)
            {
                return itemId;
            }
        }

        return string.Empty;
    }

    /// <summary>按 Seq 升序收集日志实体；只读契约组件，不做任何规则判断。</summary>
    private static List<EventLogEntry> SortedLogs(ISimulation simulation)
    {
        var logs = new List<EventLogEntry>();
        foreach (EntityId entity in simulation.World.EntitiesWith<EventLogEntry>())
        {
            if (simulation.World.TryGet(entity, out EventLogEntry entry))
            {
                logs.Add(entry);
            }
        }

        logs.Sort((a, b) => a.Seq.CompareTo(b.Seq));
        return logs;
    }

    private static bool TryLatestLog(ISimulation simulation, out EventLogEntry latest)
    {
        latest = default;
        bool found = false;
        foreach (EntityId entity in simulation.World.EntitiesWith<EventLogEntry>())
        {
            if (!simulation.World.TryGet(entity, out EventLogEntry entry))
            {
                continue;
            }

            if (!found || entry.Seq > latest.Seq)
            {
                latest = entry;
                found = true;
            }
        }

        return found;
    }

    private static bool TryReadBible(ISimulation simulation, int handle, out BibleEntry entry)
    {
        if (simulation.World.TryFind<BibleEntry>(handle, out EntityId entity))
        {
            entry = simulation.World.Get<BibleEntry>(entity);
            return true;
        }

        entry = default;
        return false;
    }

    private static int CountDiscoveredBibles(ISimulation simulation)
    {
        int count = 0;
        for (int handle = 0; handle < simulation.Content.Bibles.Count; handle++)
        {
            if (TryReadBible(simulation, handle, out BibleEntry entry) && entry.Discovered)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>找第一块 Validate 通过的建筑落点；只读内容表与契约校验。</summary>
    private static bool TryFindBuildCell(
        ISimulation simulation,
        out string buildingId,
        out int x,
        out int y)
    {
        buildingId = string.Empty;
        x = 0;
        y = 0;
        MapDef map = simulation.Content.Map;
        for (int handle = 0; handle < simulation.Content.Buildings.Count; handle++)
        {
            BuildingDef definition = simulation.Content.Buildings[handle];
            if (definition.WidthCells <= 0 || definition.HeightCells <= 0)
            {
                continue;
            }

            for (int yy = 0; yy < map.Height; yy++)
            {
                for (int xx = 0; xx < map.Width; xx++)
                {
                    if (simulation.Validate(new PlaceBuilding(definition.Id, xx, yy)).IsSuccess)
                    {
                        buildingId = definition.Id;
                        x = xx;
                        y = yy;
                        return true;
                    }
                }
            }
        }

        return false;
    }

    /// <summary>找第一块可铺路的草地格；只读契约 Validate，不自己判规则。</summary>
    private static bool TryFindRoadCell(ISimulation simulation, out int x, out int y)
    {
        MapDef map = simulation.Content.Map;
        for (int yy = 0; yy < map.Height; yy++)
        {
            for (int xx = 0; xx < map.Width; xx++)
            {
                if (simulation.Validate(new PlaceRoad(xx, yy)).IsSuccess)
                {
                    x = xx;
                    y = yy;
                    return true;
                }
            }
        }

        x = 0;
        y = 0;
        return false;
    }

    private static bool TryFindPlotAt(ISimulation simulation, int x, int y, out int plotValue)
    {
        foreach (EntityId entity in simulation.World.EntitiesWith<Soil, GridPosition>())
        {
            GridPosition at = simulation.World.Get<GridPosition>(entity);
            if (at.X == x && at.Y == y)
            {
                plotValue = entity.Value;
                return true;
            }
        }

        plotValue = 0;
        return false;
    }

    private static bool HasBuildingAt(ISimulation simulation, int handle, int x, int y)
    {
        foreach (EntityId entity in simulation.World.EntitiesWith<Building, GridPosition>())
        {
            Building building = simulation.World.Get<Building>(entity);
            GridPosition at = simulation.World.Get<GridPosition>(entity);
            if (building.BuildingHandle == handle && at.X == x && at.Y == y)
            {
                return true;
            }
        }

        return false;
    }

    private static int CountActiveFactoryJobs(ISimulation simulation)
    {
        int count = 0;
        foreach (EntityId entity in simulation.World.EntitiesWith<FactoryJob>())
        {
            if (simulation.World.TryGet(entity, out FactoryJob job) && !job.Done)
            {
                count++;
            }
        }

        return count;
    }

    private static int FindEmptyPlotValue(ISimulation simulation)
    {
        foreach (EntityId entity in simulation.World.EntitiesWith<Soil>())
        {
            if (!simulation.World.Has<Crop>(entity))
            {
                return entity.Value;
            }
        }

        return 0;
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
}
