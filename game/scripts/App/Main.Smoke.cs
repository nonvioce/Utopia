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

        bool terrainVariantsOk = RunTerrainVariantSmoke(out string terrainVariantsReport);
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

        // —— 第 42 批：图鉴条目详情浮层（逻辑在 Main.Smoke.BibleDetail.cs）——
        bool bibleDetailAllOk = RunBibleDetailSmoke(carrotBibleHandle, eggBibleHandle, out string bibleDetailReport);
        // —— 第 82 批：图鉴分类筛选（逻辑在 Main.Smoke.BibleFilter.cs）——
        bool bibleFilterAllOk = RunBibleFilterSmoke(out string bibleFilterReport);
        // —— 第 83 批：图鉴列表排序切换（逻辑在 Main.Smoke.BibleSort.cs）——
        bool bibleSortAllOk = RunBibleSortSmoke(out string bibleSortReport);
        // —— 第 84 批：图鉴只看未发现与筛选空态（逻辑在 Main.Smoke.BibleUndiscovered.cs）——
        bool bibleUndiscoveredAllOk = RunBibleUndiscoveredSmoke(out string bibleUndiscoveredReport);
        // —— 第 92 项：图鉴列表名称搜索框（逻辑在 Main.Smoke.BibleSearch.cs）——
        bool bibleSearchAllOk = RunBibleSearchSmoke(out string bibleSearchReport);
        // —— 第 94 项：道具面板名称搜索框（逻辑在 Main.Smoke.ItemSearch.cs）——
        bool itemSearchAllOk = RunItemSearchSmoke(out string itemSearchReport);
        // —— 第 98 项：道具面板类型筛选（全部/浇水/工量/加价/增产）（逻辑在 Main.Smoke.ItemFilter.cs）——
        bool itemFilterAllOk = RunItemFilterSmoke(out string itemFilterReport);
        // —— 第 113 项：道具面板排序切换（默认/名称/单价↑/单价↓）（逻辑在 Main.Smoke.ItemSort.cs）——
        bool itemSortAllOk = RunItemSortSmoke(out string itemSortReport);

        int noticeBefore = _hud.NoticeTotal;
        _hud.ShowNotice("通知一");
        _hud.ShowNotice("通知二");
        _hud.ShowNotice("通知三");
        int noticesAdded = _hud.NoticeTotal - noticeBefore;
        int noticeQueue = _hud.NoticeQueueLength;
        bool noticeQueued = noticeQueue + 1 >= 3;

        _hud.OpenWarehouse();
        bool warehouseOpen = _hud.WarehouseOpen;

        bool warehouseSellAllOk = RunWarehouseSellSmoke(sim, out string warehouseSellReport);

        bool weatherAllOk = RunWeatherDetailSmoke(sim, out string weatherReport);

        _hud.OpenSeeds();
        bool seedOpen = _hud.SeedPanelOpen && !_hud.WarehouseOpen;
        _hud.OpenActions();
        bool actionOpen = !_hud.WarehouseOpen && !_hud.SeedPanelOpen;

        bool interactionAllOk = RunInteractionSmoke(sim, out string interactionReport);

        // 推进到 20:00（dev 日历此时既入夜又下雨），验证夜晚 CanvasModulate 真的压成偏蓝。
        StepToHour(sim, 20);
        Color night = _tint.Color;
        bool nightTint = night.R <= 0.56f && night.G <= 0.63f && night.B >= 0.84f;

        bool saveAllOk = RunSaveRoundTripSmoke(sim, out string saveReport);

        ISimulation active = _simHost.Simulation;
        bool shopAllOk = RunShopSmoke(active, out string shopReport);

        // —— 第 108 项：商店面板名称搜索（逻辑在 Main.Smoke.ShopSearch.cs）——
        bool shopSearchAllOk = RunShopSearchSmoke(active, out string shopSearchReport);

        // —— 第 109 项：商店面板状态筛选（全部/可买/不可买）（逻辑在 Main.Smoke.ShopFilter.cs）——
        bool shopFilterAllOk = RunShopFilterSmoke(active, out string shopFilterReport);

        // —— 第 110 项：商店面板排序切换（默认/名称/买价↑/买价↓）（逻辑在 Main.Smoke.ShopSort.cs）——
        bool shopSortAllOk = RunShopSortSmoke(active, out string shopSortReport);

        bool requestOneHudOk;
        string requestOneDetail;
        bool requestsAllOk = RunRequestsSmoke(
            active,
            out string requestsReport,
            out requestOneHudOk,
            out requestOneDetail);

        bool requestOneAllOk = RunRequestSingleDeliverySmoke(
            active,
            requestOneHudOk,
            requestOneDetail,
            out string requestOneReport);

        // —— 第 95 项：委托面板名称搜索框（逻辑在 Main.Smoke.RequestSearch.cs）——
        bool requestSearchAllOk = RunRequestSearchSmoke(out string requestSearchReport);

        // —— 第 96 项：委托面板状态筛选（逻辑在 Main.Smoke.RequestFilter.cs）——
        bool requestFilterAllOk = RunRequestFilterSmoke(out string requestFilterReport);

        // —— 第 111 项：委托面板排序切换（默认/名称/奖励↑/奖励↓）（逻辑在 Main.Smoke.RequestSort.cs）——
        bool requestSortAllOk = RunRequestSortSmoke(out string requestSortReport);

        bool skillsAllOk = RunSkillsSmoke(active, out string skillsReport);

        // —— 第 22 批：技能详情浮层（逻辑在 Main.Smoke.SkillDetail.cs）——
        bool skillDetailAllOk = RunSkillDetailSmoke(out string skillDetailReport);

        // —— 第 85 批：技能商店「已习得」列表 tab（逻辑在 Main.Smoke.SkillOwned.cs）——
        bool skillOwnedAllOk = RunSkillOwnedSmoke(out string skillOwnedReport);

        // —— 第 87 批：技能商店「已习得」列表排序（逻辑在 Main.Smoke.SkillOwnedSort.cs）——
        bool skillOwnedSortAllOk = RunSkillOwnedSortSmoke(out string skillOwnedSortReport);

        // —— 第 90 批：技能商店「已习得」列表名称搜索（逻辑在 Main.Smoke.SkillOwnedSearch.cs）——
        bool skillOwnedSearchAllOk = RunSkillOwnedSearchSmoke(out string skillOwnedSearchReport);

        // —— 第 93 项：技能商店「已习得」列表稀有度筛选（逻辑在 Main.Smoke.SkillOwnedRarity.cs）——
        bool skillOwnedRarityAllOk = RunSkillOwnedRaritySmoke(out string skillOwnedRarityReport);

        // —— 第 17 / 18 批：道具商店与单地块使用（逻辑在 Main.Smoke.Items.cs）——
        bool itemsOk = RunItemsSmoke(out string itemsReport);

        // —— 第 20 / 21 批：事件日志、日志筛选与未读（逻辑在 Main.Smoke.LogCenter.cs）——
        bool logAllOk = RunLogSmoke(out string logReport);

        // —— 第 91 项：事件日志关键词搜索框（逻辑在 Main.Smoke.LogSearch.cs）——
        bool logSearchAllOk = RunLogSearchSmoke(out string logSearchReport);

        // —— 第 23 / 24 批：建造、拆除、道路、买地与清障（逻辑在 Main.Smoke.BuildLand.cs）——
        bool buildLandAllOk = RunBuildLandSmoke(out string buildLandReport);

        // —— 第 25 / 26 批：工人、地块进阶操作（逻辑在 Main.Smoke.WorkersPlots.cs）——
        bool workersPlotsAllOk = RunWorkersPlotsSmoke(out string workersPlotsReport);

        // —— 第 102 项：工人面板名称搜索（逻辑在 Main.Smoke.WorkerSearch.cs）——
        bool workerSearchAllOk = RunWorkerSearchSmoke(out string workerSearchReport);

        // —— 第 105 项：工人面板状态筛选（全部/可雇/在岗）（逻辑在 Main.Smoke.WorkerFilter.cs）——
        bool workerFilterAllOk = RunWorkerFilterSmoke(out string workerFilterReport);

        // —— 第 116 项：工人面板排序切换（默认/名称/力量↑/力量↓）（逻辑在 Main.Smoke.WorkerSort.cs）——
        bool workerSortAllOk = RunWorkerSortSmoke(out string workerSortReport);

        // —— 第 27 批：加工配方 / 组合配方（逻辑在 Main.Smoke.CraftGather.cs）——
        bool craftAllOk = RunCraftSmoke(out string craftReport);

        // —— 采集 / 车辆（第 28 批）——
        // 盘点前的存档往返已把 SimHost 重绑到读档实例，后面的断言必须查活动实例；
        // 仍用 RunSmoke 入参会读到重绑前的旧世界（仓库存量 / 采集点 / 车辆全对不上）。
        ISimulation live = _simHost.Simulation;
        bool gatherVehicleAllOk = RunGatherVehicleSmoke(live, out string gatherVehicleReport);

        // —— 第 86 项：采集面板「全部采集」一键批量（逻辑在 Main.Smoke.GatherAll.cs）——
        bool gatherAllOk = RunGatherAllSmoke(live, out string gatherAllReport);

        // —— 第 97 项：采集面板状态筛选（全部/可采/冷却/季节关闭）（逻辑在 Main.Smoke.GatherFilter.cs）——
        bool gatherFilterAllOk = RunGatherFilterSmoke(live, out string gatherFilterReport);

        // —— 第 103 项：采集面板名称搜索（逻辑在 Main.Smoke.GatherSearch.cs）——
        bool gatherSearchAllOk = RunGatherSearchSmoke(live, out string gatherSearchReport);

        // —— 第 114 项：采集面板排序切换（默认/名称/金币↑/金币↓）（逻辑在 Main.Smoke.GatherSort.cs）——
        bool gatherSortAllOk = RunGatherSortSmoke(live, out string gatherSortReport);

        // —— 执照 / 研究（第 29 批，逻辑在 Main.Smoke.GatherGrowth.cs）——
        bool growthAllOk = RunGrowthSmoke(live, out string growthReport);

        // —— 第 99 项：成长面板状态筛选（全部/可买/已完成）（逻辑在 Main.Smoke.GrowthFilter.cs）——
        bool growthFilterAllOk = RunGrowthFilterSmoke(out string growthFilterReport);

        // —— 第 100 项：成长面板名称搜索（逻辑在 Main.Smoke.GrowthSearch.cs）——
        bool growthSearchAllOk = RunGrowthSearchSmoke(out string growthSearchReport);

        // —— 第 117 项：成长面板排序切换（默认/名称/费用↑/费用↓）（逻辑在 Main.Smoke.GrowthSort.cs）——
        bool growthSortAllOk = RunGrowthSortSmoke(out string growthSortReport);

        // —— 场所 / 投资（第 30 批，逻辑在 Main.Smoke.PlacesTours.cs）——
        bool townAllOk = RunTownSmoke(live, out string townReport);

        // —— 第 101 项：城镇面板名称搜索（逻辑在 Main.Smoke.TownSearch.cs）——
        bool townSearchAllOk = RunTownSearchSmoke(out string townSearchReport);

        // —— 第 104 项：城镇面板状态筛选（全部/可做/已完成）（逻辑在 Main.Smoke.TownFilter.cs）——
        bool townFilterAllOk = RunTownFilterSmoke(out string townFilterReport);

        // —— 第 115 项：城镇面板排序切换（默认/名称/费用↑/费用↓）（逻辑在 Main.Smoke.TownSort.cs）——
        bool townSortAllOk = RunTownSortSmoke(out string townSortReport);

        // —— 观光（第 31 批，逻辑在 Main.Smoke.PlacesTours.cs）——
        bool toursAllOk = RunToursSmoke(live, out string toursReport);

        // —— 第 106 项：观光面板状态筛选（全部/未发现/已发现/冷却中）（逻辑在 Main.Smoke.TourFilter.cs）——
        bool tourFilterAllOk = RunTourFilterSmoke(live, out string tourFilterReport);

        // —— 第 107 项：观光面板名称搜索（逻辑在 Main.Smoke.TourSearch.cs）——
        bool tourSearchAllOk = RunTourSearchSmoke(live, out string tourSearchReport);

        // —— 第 112 项：观光面板排序切换（默认/名称/费用↑/费用↓）（逻辑在 Main.Smoke.TourSort.cs）——
        bool tourSortAllOk = RunTourSortSmoke(live, out string tourSortReport);

        // —— 顾客订单（第 34 批，逻辑在 Main.Smoke.DeliveryContest.cs）——
        bool deliveryAllOk = RunDeliverySmoke(live, out string deliveryReport);

        // —— 第 118 项：评鉴面板排序切换（默认/名称/奖励↑/奖励↓）（逻辑在 Main.Smoke.ContestSort.cs）——
        bool contestSortAllOk = RunContestSortSmoke(live, out string contestSortReport);

        // —— 第 119 项：评鉴面板名称搜索（逻辑在 Main.Smoke.ContestSearch.cs）——
        bool contestSearchAllOk = RunContestSearchSmoke(live, out string contestSearchReport);

        // —— 评鉴（第 32 批，逻辑在 Main.Smoke.DeliveryContest.cs）——
        bool contestsAllOk = RunContestSmoke(live, out string contestsReport);

        // —— 剧情（第 33 批，逻辑在 Main.Smoke.StoryAudio.cs）——
        bool storiesAllOk = RunStorySmoke(live, out string storyReport);

        // —— 音频与音量（第 35 批，逻辑在 Main.Smoke.StoryAudio.cs）——
        bool audioAllOk = RunAudioSmoke(live, out string audioReport);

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

        bool auxSmokesAllOk = RunAuxSmokes(out string auxSmokesReport);

        bool mapOk = map.Width >= 18 && map.Height >= 26;
        bool animationsOk = buildingAnimations >= 1
            && animalAnimations == animals
            && shadowActors == animals + workers + visitors;
        bool ok = plots == 64
            && plotNodes == 64
            && startDaytime
            && terrainOk
            && terrainVariantsOk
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
            && warehouseSellAllOk
            && weatherAllOk
            && seedOpen
            && actionOpen
            && interactionAllOk
            && saveAllOk
            && shopAllOk
            && shopSearchAllOk
            && shopFilterAllOk
            && shopSortAllOk
            && requestsAllOk
            && requestOneAllOk
            && requestSearchAllOk
            && requestFilterAllOk
            && requestSortAllOk
            && skillsAllOk
            && skillDetailAllOk
            && skillOwnedAllOk
            && skillOwnedSortAllOk
            && skillOwnedSearchAllOk
            && skillOwnedRarityAllOk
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
            && bibleDetailAllOk
            && bibleFilterAllOk
            && bibleSortAllOk
            && bibleUndiscoveredAllOk
            && bibleSearchAllOk
            && itemSearchAllOk
            && itemFilterAllOk
            && itemSortAllOk
            && itemsOk
            && logAllOk
            && logSearchAllOk
            && buildLandAllOk
            && workersPlotsAllOk
            && workerSearchAllOk
            && workerFilterAllOk
            && workerSortAllOk
            && craftAllOk
            && gatherVehicleAllOk
            && gatherAllOk
            && gatherFilterAllOk
            && gatherSearchAllOk
            && gatherSortAllOk
            && growthAllOk
            && growthFilterAllOk
            && growthSearchAllOk
            && growthSortAllOk
            && townAllOk
            && townSearchAllOk
            && townFilterAllOk
            && townSortAllOk
            && toursAllOk
            && tourFilterAllOk
            && tourSearchAllOk
            && tourSortAllOk
            && deliveryAllOk
            && contestSortAllOk
            && contestSearchAllOk
            && contestsAllOk
            && storiesAllOk
            && audioAllOk
            && slotAllOk
            && backKeyAllOk
            && errorTextAllOk
            && modAllOk
            && auxSmokesAllOk;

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
            + terrainVariantsReport
            + "cropSprites=" + cropSprites + "\n"
            + "buildings=" + buildings + " wide(>=4 cells)=" + wideBuildings + "\n"
            + "animals=" + animals + " idleAnimated=" + animalAnimations + "\n"
            + "workers=" + workers + "\n"
            + "visitors=" + visitors + "\n"
            + "animations: buildings=" + buildingAnimations
            + " shadowActors=" + shadowActors + " animationsOk=" + animationsOk + "\n"
            + "maturePlots=" + mature + "\n"
            + auxSmokesReport
            + "nightTint=" + nightTint + " color=" + night.R.ToString("0.00")
            + "/" + night.G.ToString("0.00") + "/" + night.B.ToString("0.00") + "\n"
            + "barnSlots=" + barnSlots + "\n"
            + "noticesAdded=" + noticesAdded + " queue=" + noticeQueue + "\n"
            + "warehousePanel=" + warehouseOpen + " seedPanel=" + seedOpen + " actionPanel=" + actionOpen + "\n"
            + warehouseSellReport
            + weatherReport
            + interactionReport
            + saveReport
            + shopReport
            + shopSearchReport
            + shopFilterReport
            + shopSortReport
            + requestsReport
            + requestOneReport
            + requestSearchReport
            + requestFilterReport
            + requestSortReport
            + skillsReport
            + skillDetailReport
            + skillOwnedReport
            + skillOwnedSortReport
            + skillOwnedSearchReport
            + skillOwnedRarityReport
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
            + bibleDetailReport
            + bibleFilterReport
            + bibleSortReport
            + bibleUndiscoveredReport
            + bibleSearchReport
            + itemSearchReport
            + itemFilterReport
            + itemSortReport
            + itemsReport
                .Replace("@b78_item_rows@", _hud.ItemRowCount.ToString())
            + logReport
            + logSearchReport
            + buildLandReport
            + workersPlotsReport
            + workerSearchReport
            + workerFilterReport
            + workerSortReport
            + craftReport
            + gatherVehicleReport
                .Replace("@b74_season@", live.Date.SeasonIndex.ToString())
                .Replace("@b74_world@", _world.VehicleCount.ToString())
            + gatherAllReport
            + gatherFilterReport
            + gatherSearchReport
            + gatherSortReport
            + growthReport
            + growthFilterReport
            + growthSearchReport
            + growthSortReport
            + System.Text.RegularExpressions.Regex.Replace(
                townReport,
                "@b75_town_gold_delta:(-?[0-9]+)@",
                m => (long.Parse(m.Groups[1].Value) - GoldOf(live)).ToString())
            + townSearchReport
            + townFilterReport
            + townSortReport
            + toursReport
                .Replace(
                    "@b75_tour_cooldown@",
                    (live.Content.Tours.TryGetHandle("farm_walk", out int b75TourHandle)
                        && live.Rules.Tours.IsTourOnCooldown(b75TourHandle)).ToString())
            + tourFilterReport
            + tourSearchReport
            + tourSortReport
            + deliveryReport
            + contestSortReport
            + contestSearchReport
            + contestsReport
                .Replace(
                    "@b76_contest_berry_entered@",
                    (live.Content.Contests.TryGetHandle("berry_show", out int b76BerryHandle)
                        && live.Rules.Contests.IsEntered(b76BerryHandle)).ToString())
            + storyReport
                .Replace("@b77_story_rows@", _hud.StoryRowCount.ToString())
            + audioReport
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

}
