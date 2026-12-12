using System;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.Sim;

/// <summary>
/// 表现层里唯一持有 <see cref="ISimulation"/> 的节点：按契约帧序推进、翻译事件、转发命令。
/// 不做规则计算，不判断按钮可用性（一律走 Validate）。
/// </summary>
public partial class SimHost : Node
{
    [Signal]
    public delegate void TickedEventHandler(long tick);

    [Signal]
    public delegate void DayStartedEventHandler(long dayIndex);

    [Signal]
    public delegate void GoldChangedEventHandler(long gold);

    [Signal]
    public delegate void DateChangedEventHandler(int year, int month, int week, int hour, int minute);

    [Signal]
    public delegate void SpeedChangedEventHandler(int speed);

    [Signal]
    public delegate void PausedChangedEventHandler(bool paused);

    [Signal]
    public delegate void WeatherChangedEventHandler(int weatherHandle);

    [Signal]
    public delegate void CropPlantedEventHandler(int plotId, int cropHandle);

    [Signal]
    public delegate void CropStageAdvancedEventHandler(int plotId, int cropHandle, int stage);

    [Signal]
    public delegate void CropMaturedEventHandler(int plotId, int cropHandle);

    [Signal]
    public delegate void CropWateredEventHandler(int plotId, int cropHandle);

    [Signal]
    public delegate void CropHarvestedEventHandler(int plotId, int cropHandle, int units, int quality);

    [Signal]
    public delegate void CropDiedEventHandler(int plotId, int cropHandle, int cause);

    [Signal]
    public delegate void PlotTilledEventHandler(int plotId);

    [Signal]
    public delegate void PlotFallowedEventHandler(int plotId);

    [Signal]
    public delegate void VisitorArrivedEventHandler(int visitorId, int visitorIndex, int satisfaction);

    [Signal]
    public delegate void VisitorDepartedEventHandler(int visitorId);

    [Signal]
    public delegate void AnimalProducedEventHandler(int animalHandle, int cropHandle, int units, int quality);

    [Signal]
    public delegate void WorkerTaskStartedEventHandler(int workerId, int task);

    [Signal]
    public delegate void WorkerTaskCompletedEventHandler(int workerId, int task);

    [Signal]
    public delegate void WorkerAteLunchEventHandler(int workerId);

    [Signal]
    public delegate void WorkerHiredEventHandler(int workerId, int workerHandle);

    [Signal]
    public delegate void WorkerFiredEventHandler(int workerId, int workerHandle);

    [Signal]
    public delegate void WorkerEquipmentBoughtEventHandler(int workerId, int equipmentHandle);

    [Signal]
    public delegate void FactoryJobStartedEventHandler(int jobId, int recipeHandle);

    [Signal]
    public delegate void FactoryJobCompletedEventHandler(int cropHandle, int units);

    [Signal]
    public delegate void CombinedEventHandler(int recipeHandle, int cropHandle, int units, int quality);

    [Signal]
    public delegate void GatheredEventHandler(int nodeHandle, int cropHandle, int units, long gold);

    [Signal]
    public delegate void VehicleBoughtEventHandler(int vehicleId, int vehicleHandle);

    [Signal]
    public delegate void VehicleUpgradedEventHandler(int vehicleId, int level);

    [Signal]
    public delegate void AnimalsFedEventHandler(int animalHandle, int animals, int feedUnits);

    [Signal]
    public delegate void AnimalBoughtEventHandler(int animalValue, int animalHandle);

    [Signal]
    public delegate void SkillGrantedEventHandler(int skillHandle, bool paid, long price);

    [Signal]
    public delegate void SkillShopRefreshedEventHandler(bool paid, long cost, int offers);

    [Signal]
    public delegate void LicensePurchasedEventHandler(int licenseHandle);

    [Signal]
    public delegate void ResearchPurchasedEventHandler(int researchHandle);

    [Signal]
    public delegate void PlaceOpenedEventHandler(int placeHandle);

    [Signal]
    public delegate void InvestmentPurchasedEventHandler(
        int investmentHandle,
        int shares,
        long cost);

    [Signal]
    public delegate void TourDiscoveredEventHandler(int tourHandle);

    [Signal]
    public delegate void TourExecutedEventHandler(
        int tourHandle,
        int score,
        long gold,
        int researchPoints,
        int itemHandle,
        int itemUnits);

    [Signal]
    public delegate void ContestOpenedEventHandler(int contestHandle);

    [Signal]
    public delegate void ContestEnteredEventHandler(int contestHandle, long fee);

    [Signal]
    public delegate void ContestJudgedEventHandler(
        int contestHandle,
        int score,
        int quality,
        int rank,
        long prizeGold,
        int rivalCount,
        bool won);

    [Signal]
    public delegate void StoryAvailableEventHandler(int storyHandle);

    [Signal]
    public delegate void StoryChoiceMadeEventHandler(
        int storyHandle,
        int nodeIndex,
        int choiceIndex,
        long goldDelta,
        int giftCropHandle,
        int giftUnits,
        int wateredPlots);

    [Signal]
    public delegate void StoryResolvedEventHandler(int storyHandle);

    [Signal]
    public delegate void DeliveryOrderCreatedEventHandler(int customerHandle, int cropHandle, int units);

    [Signal]
    public delegate void DeliveryOrderExpiredEventHandler(int customerHandle);

    [Signal]
    public delegate void DeliveryOrderFulfilledEventHandler(
        int customerHandle,
        int cropHandle,
        int units,
        long gold);

    [Signal]
    public delegate void BibleDiscoveredEventHandler(int bibleHandle, bool firstTime, int count);

    [Signal]
    public delegate void ItemBoughtEventHandler(int itemHandle, int units);

    [Signal]
    public delegate void ItemUsedEventHandler(int itemHandle, int plotValue, int affectedPlots);

    [Signal]
    public delegate void BuildingPlacedEventHandler(int entityId, int buildingHandle, int x, int y, long finishTick);

    [Signal]
    public delegate void BuildingCompletedEventHandler(int entityId, int buildingHandle);

    [Signal]
    public delegate void BuildingDemolishedEventHandler(int buildingHandle, int x, int y, long goldDelta);

    [Signal]
    public delegate void RoadPlacedEventHandler(int x, int y);

    [Signal]
    public delegate void RoadRemovedEventHandler(int x, int y, long goldDelta);

    [Signal]
    public delegate void LandPurchasedEventHandler(int landHandle, int plotId);

    [Signal]
    public delegate void ObstacleClearedEventHandler(int landHandle);

    [Signal]
    public delegate void RequestsChangedEventHandler();

    [Signal]
    public delegate void RequestAcceptedEventHandler(int requestHandle, long deadlineTick);

    [Signal]
    public delegate void RequestDeliveredEventHandler(int requestHandle, int cropHandle, int units);

    [Signal]
    public delegate void RequestCompletedEventHandler(int requestHandle, long rewardGold);

    [Signal]
    public delegate void RequestExpiredEventHandler(int requestHandle);

    [Signal]
    public delegate void NoticeEventHandler(string text);

    [Signal]
    public delegate void CommandRejectedEventHandler(string text);

    private ISimulation? _sim;
    private long _lastGold = long.MinValue;
    private long _lastDateKey = long.MinValue;
    private int _lastSpeed = int.MinValue;
    private bool _lastPaused;

    /// <summary>true = 每帧用真实时间 Update；false = 只按 StepTicks 固定步推进。</summary>
    public bool Realtime { get; set; }

    public ISimulation Simulation => _sim!;

    public bool IsBound => _sim is not null;

    public override void _Process(double delta)
    {
        if (!Realtime || _sim is null)
        {
            return;
        }

        _sim.Update(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        ProcessFrame();
    }

    public void Bind(ISimulation sim)
    {
        _sim = sim ?? throw new ArgumentNullException(nameof(sim));
        UpdateSingletons(force: true);
    }

    /// <summary>固定步推进（headless 自测 / 主动快进）。</summary>
    public void StepTicks(int ticks)
    {
        if (_sim is null)
        {
            return;
        }

        _sim.Step(ticks);
        ProcessFrame();
    }

    public bool TryPlant(int plotValue, string cropId) =>
        Run(new PlantCrop(new EntityId(plotValue), cropId));

    public bool TryWater(int plotValue) =>
        Run(new WaterPlot(new EntityId(plotValue)));

    public bool TryHarvest(int plotValue) =>
        Run(new HarvestPlot(new EntityId(plotValue)));

    public bool TryTillPlot(int plotValue) =>
        Run(new TillPlot(new EntityId(plotValue)));

    public bool TryFallowPlot(int plotValue) =>
        Run(new FallowPlot(new EntityId(plotValue)));

    public bool TrySetPlotPlan(int plotValue, string cropId, bool enabled) =>
        Run(new SetPlotPlan(new EntityId(plotValue), cropId, enabled));

    public bool TrySetPreferredWorker(int plotValue, int workerValue) =>
        Run(new SetPreferredWorker(new EntityId(plotValue), new EntityId(workerValue)));

    public bool TrySell(string cropId, int units) =>
        Run(new SellCrop(cropId, units));

    public bool TryStartFactoryJob(string recipeId) =>
        Run(new StartFactoryJob(recipeId));

    public bool TryCombine(string recipeId) =>
        Run(new Combine(recipeId));

    public bool TryGather(string nodeId) =>
        Run(new Gather(nodeId));

    public bool TryBuyVehicle(string vehicleId) =>
        Run(new BuyVehicle(vehicleId));

    public bool TryUpgradeVehicle(int vehicleValue) =>
        Run(new UpgradeVehicle(new EntityId(vehicleValue)));

    public bool TryFeedAnimals(string animalId) =>
        Run(new FeedAnimals(animalId));

    public bool TryBuyAnimal(string animalId) =>
        Run(new BuyAnimal(animalId));

    public bool TryBuyItem(string itemId) =>
        Run(new BuyItem(itemId));

    public bool TryUseItem(string itemId) =>
        Run(new UseItem(itemId));

    public bool TryUseItemAt(string itemId, int plotValue) =>
        Run(new UseItemAt(itemId, new EntityId(plotValue)));

    public bool TryPlaceBuilding(string buildingId, int x, int y) =>
        Run(new PlaceBuilding(buildingId, x, y));

    public bool TryPlaceBuildingAtNextFree(string buildingId) =>
        Run(new PlaceBuildingAtNextFree(buildingId));

    public bool TryDemolishBuilding(int x, int y) =>
        Run(new DemolishBuilding(x, y));

    public bool TryPlaceRoad(int x, int y) =>
        Run(new PlaceRoad(x, y));

    public bool TryRemoveRoad(int x, int y) =>
        Run(new RemoveRoad(x, y));

    public bool TryPlaceRoadAny() => Run(new PlaceRoadAny());

    public bool TryRemoveRoadAny() => Run(new RemoveRoadAny());

    public bool TryBuyLand(string landId) => Run(new BuyLand(landId));

    public bool TryClearObstacle(string landId) => Run(new ClearObstacle(landId));

    public bool TryHireWorker(string workerId) => Run(new HireWorker(workerId));

    public bool TryFireWorker(int workerValue) => Run(new FireWorker(new EntityId(workerValue)));

    public bool TryBuyEquipment(int workerValue, string equipmentId) =>
        Run(new BuyEquipment(new EntityId(workerValue), equipmentId));

    public bool TryDiscoverTours() => Run(new DiscoverTours());

    public bool TryExecuteTour(string tourId) => Run(new ExecuteTour(tourId));

    public bool CanExecuteTour(string tourId) => Can(new ExecuteTour(tourId));

    public bool TryEnterContest(string contestId) => Run(new EnterContest(contestId));

    public bool TrySubmitContest(string contestId) => Run(new SubmitContest(contestId));

    public bool CanEnterContest(string contestId) => Can(new EnterContest(contestId));

    public bool CanSubmitContest(string contestId) => Can(new SubmitContest(contestId));

    public bool TryChooseStory(string storyId, int choiceIndex) =>
        Run(new ChooseStory(storyId, choiceIndex));

    public bool CanChooseStory(string storyId, int choiceIndex) =>
        Can(new ChooseStory(storyId, choiceIndex));

    public bool TryFulfillDelivery() => Run(new FulfillDelivery());

    public bool CanFulfillDelivery() => Can(new FulfillDelivery());

    public void RequestSpeed(int speed)
    {
        if (_sim is null)
        {
            return;
        }

        Run(new SetSpeed(speed));
    }

    public void SetPaused(bool paused)
    {
        if (_sim is null)
        {
            return;
        }

        _sim.SetPaused(paused);
        UpdateSingletons(force: false);
    }

    public void TogglePause()
    {
        if (_sim is not null)
        {
            SetPaused(!_sim.IsPaused);
        }
    }

    public IReadOnlyList<int> SpeedOptions => _sim?.Content.Time.SpeedMultipliers ?? Array.Empty<int>();

    private bool Can(ICommand command)
    {
        return _sim is not null && _sim.Validate(command).IsSuccess;
    }

    private bool Run(ICommand command)
    {
        if (_sim is null)
        {
            return false;
        }

        CommandResult check = _sim.Validate(command);
        if (!check.IsSuccess)
        {
            EmitSignal(SignalName.CommandRejected, CommandErrorText.Describe(check));
            return false;
        }

        CommandResult result = _sim.Execute(command);
        if (!result.IsSuccess)
        {
            EmitSignal(SignalName.CommandRejected, CommandErrorText.Describe(result));
            return false;
        }

        ProcessFrame();
        return true;
    }

    private void ProcessFrame()
    {
        if (_sim is null)
        {
            return;
        }

        ProcessEvents();
        UpdateSingletons(force: false);
        EmitSignal(SignalName.Ticked, _sim.Tick);
    }

    private void ProcessEvents()
    {
        if (_sim is null)
        {
            return;
        }

        IReadOnlyList<ISimEvent> events = _sim.DrainEvents();
        for (int i = 0; i < events.Count; i++)
        {
            switch (events[i])
            {
                case Funfun.Sim.Events.DayStarted day:
                    EmitSignal(SignalName.DayStarted, day.DayIndex);
                    break;

                case Funfun.Sim.Events.SpeedChanged speed:
                    EmitSignal(SignalName.SpeedChanged, speed.Speed);
                    break;

                case Funfun.Sim.Events.WeatherChanged weather:
                    EmitSignal(SignalName.WeatherChanged, weather.WeatherHandle);
                    break;

                case Funfun.Sim.Events.CropPlanted planted:
                    EmitSignal(SignalName.CropPlanted, planted.Plot.Value, planted.CropHandle);
                    break;

                case Funfun.Sim.Events.CropStageAdvanced advanced:
                    EmitSignal(SignalName.CropStageAdvanced, advanced.Plot.Value, advanced.CropHandle, advanced.Stage);
                    break;

                case Funfun.Sim.Events.CropMatured matured:
                    EmitSignal(SignalName.CropMatured, matured.Plot.Value, matured.CropHandle);
                    break;

                case Funfun.Sim.Events.CropWatered watered:
                    EmitSignal(SignalName.CropWatered, watered.Plot.Value, watered.CropHandle);
                    break;

                case Funfun.Sim.Events.CropHarvested harvested:
                    EmitSignal(SignalName.CropHarvested, harvested.Plot.Value, harvested.CropHandle, harvested.Units, harvested.Quality);
                    EmitSignal(SignalName.Notice, "收获 " + harvested.Units + " 单位");
                    break;

                case Funfun.Sim.Events.CropDied died:
                    EmitSignal(SignalName.CropDied, died.Plot.Value, died.CropHandle, (int)died.Cause);
                    break;

                case Funfun.Sim.Events.PlotTilled tilled:
                    EmitSignal(SignalName.PlotTilled, tilled.Plot.Value);
                    EmitSignal(SignalName.Notice, "已复耕");
                    break;

                case Funfun.Sim.Events.PlotFallowed fallowed:
                    EmitSignal(SignalName.PlotFallowed, fallowed.Plot.Value);
                    EmitSignal(SignalName.Notice, "已撂荒");
                    break;

                case Funfun.Sim.Events.CropSold sold:
                    EmitSignal(SignalName.Notice, "卖出 " + sold.Units + " 单位 +" + sold.Gold + " 金");
                    break;

                case Funfun.Sim.Events.VisitorArrived arrived:
                    EmitSignal(SignalName.VisitorArrived, arrived.Visitor.Value, arrived.VisitorIndex, arrived.Satisfaction);
                    break;

                case Funfun.Sim.Events.VisitorDeparted departed:
                    EmitSignal(SignalName.VisitorDeparted, departed.Visitor.Value);
                    break;

                case Funfun.Sim.Events.AnimalProduced produced:
                    EmitSignal(SignalName.AnimalProduced, produced.AnimalHandle, produced.CropHandle, produced.Units, produced.Quality);
                    EmitSignal(SignalName.Notice, "动物产出 " + produced.Units + " " + CropName(produced.CropHandle));
                    break;

                case Funfun.Sim.Events.WorkerTaskStarted started:
                    EmitSignal(SignalName.WorkerTaskStarted, started.Worker.Value, (int)started.Task);
                    break;

                case Funfun.Sim.Events.WorkerTaskCompleted completed:
                    EmitSignal(SignalName.WorkerTaskCompleted, completed.Worker.Value, (int)completed.Task);
                    break;

                case Funfun.Sim.Events.WorkerAteLunch lunch:
                    EmitSignal(SignalName.WorkerAteLunch, lunch.Worker.Value);
                    break;

                case Funfun.Sim.Events.WorkerHired hired:
                    EmitSignal(SignalName.WorkerHired, hired.Worker.Value, hired.WorkerHandle);
                    EmitSignal(SignalName.Notice, "雇到 " + WorkerName(hired.WorkerHandle));
                    break;

                case Funfun.Sim.Events.WorkerFired fired:
                    EmitSignal(SignalName.WorkerFired, fired.Worker.Value, fired.WorkerHandle);
                    EmitSignal(SignalName.Notice, "解雇 " + WorkerName(fired.WorkerHandle));
                    break;

                case Funfun.Sim.Events.WorkerEquipmentBought equipment:
                    EmitSignal(
                        SignalName.WorkerEquipmentBought,
                        equipment.Worker.Value,
                        equipment.EquipmentHandle);
                    EmitSignal(SignalName.Notice, "装备 " + EquipmentName(equipment.EquipmentHandle));
                    break;

                case Funfun.Sim.Events.FactoryJobStarted started:
                    EmitSignal(SignalName.FactoryJobStarted, started.Job.Value, started.RecipeHandle);
                    // 配方名与进度已在信息面板里，飘字只保留一条「已开工」，不重复播报。
                    EmitSignal(SignalName.Notice, "已开工");
                    break;

                case Funfun.Sim.Events.FactoryJobCompleted factory:
                    EmitSignal(SignalName.FactoryJobCompleted, factory.CropHandle, factory.Units);
                    EmitSignal(SignalName.Notice, "加工完成 +" + factory.Units + " " + CropName(factory.CropHandle));
                    break;

                case Funfun.Sim.Events.Combined combined:
                    EmitSignal(
                        SignalName.Combined,
                        combined.RecipeHandle,
                        combined.CropHandle,
                        combined.Units,
                        combined.Quality);
                    EmitSignal(
                        SignalName.Notice,
                        "组合完成 +" + combined.Units + " " + CropName(combined.CropHandle));
                    break;

                case Funfun.Sim.Events.Gathered gathered:
                {
                    EmitSignal(
                        SignalName.Gathered,
                        gathered.NodeHandle,
                        gathered.CropHandle,
                        gathered.Units,
                        gathered.Gold);
                    string suffix = gathered.Units > 0
                        ? "+" + gathered.Units + " " + CropName(gathered.CropHandle)
                        : "+" + gathered.Gold + " 金";
                    EmitSignal(SignalName.Notice, "采集 " + suffix);
                    break;
                }

                case Funfun.Sim.Events.VehicleBought vehicleBought:
                    EmitSignal(
                        SignalName.VehicleBought,
                        vehicleBought.Vehicle.Value,
                        vehicleBought.VehicleHandle);
                    EmitSignal(SignalName.Notice, "买入 " + VehicleName(vehicleBought.VehicleHandle));
                    break;

                case Funfun.Sim.Events.VehicleUpgraded upgraded:
                    EmitSignal(
                        SignalName.VehicleUpgraded,
                        upgraded.Vehicle.Value,
                        upgraded.Level);
                    EmitSignal(
                        SignalName.Notice,
                        "升级 " + VehicleNameOf(upgraded.Vehicle) + " Lv " + upgraded.Level);
                    break;

                case Funfun.Sim.Events.AnimalsFed fed:
                    EmitSignal(SignalName.AnimalsFed, fed.AnimalHandle, fed.Animals, fed.FeedUnits);
                    EmitSignal(SignalName.Notice, "喂食 " + fed.Animals + " 头 · 消耗 "
                        + fed.FeedUnits + " " + FeedName(fed.AnimalHandle));
                    break;

                case Funfun.Sim.Events.AnimalBought bought:
                    EmitSignal(SignalName.AnimalBought, bought.Animal.Value, bought.AnimalHandle);
                    EmitSignal(SignalName.Notice, "买入 " + AnimalName(bought.AnimalHandle));
                    break;

                case Funfun.Sim.Events.StoryAvailable story:
                    EmitSignal(SignalName.StoryAvailable, story.StoryHandle);
                    EmitSignal(SignalName.Notice, "新剧情 " + StoryName(story.StoryHandle));
                    break;

                case Funfun.Sim.Events.StoryChoiceMade choice:
                    EmitSignal(
                        SignalName.StoryChoiceMade,
                        choice.StoryHandle,
                        choice.NodeIndex,
                        choice.ChoiceIndex,
                        choice.Reward.GoldDelta,
                        choice.Reward.GiftCropHandle,
                        choice.Reward.GiftUnits,
                        choice.Reward.WateredPlots);
                    break;

                case Funfun.Sim.Events.StoryResolved storyResolved:
                    EmitSignal(SignalName.StoryResolved, storyResolved.StoryHandle);
                    EmitSignal(SignalName.Notice, "剧情结束 " + StoryName(storyResolved.StoryHandle));
                    break;

                case Funfun.Sim.Events.DeliveryOrderCreated deliveryCreated:
                    EmitSignal(
                        SignalName.DeliveryOrderCreated,
                        deliveryCreated.CustomerHandle,
                        deliveryCreated.CropHandle,
                        deliveryCreated.Units);
                    EmitSignal(
                        SignalName.Notice,
                        "顾客订单：" + CustomerName(deliveryCreated.CustomerHandle) + " 要 "
                        + CropName(deliveryCreated.CropHandle) + "×" + deliveryCreated.Units);
                    break;

                case Funfun.Sim.Events.DeliveryOrderExpired deliveryExpired:
                    EmitSignal(SignalName.DeliveryOrderExpired, deliveryExpired.CustomerHandle);
                    EmitSignal(SignalName.Notice, "顾客订单过期");
                    break;

                case Funfun.Sim.Events.DeliveryOrderFulfilled deliveryFulfilled:
                    EmitSignal(
                        SignalName.DeliveryOrderFulfilled,
                        deliveryFulfilled.CustomerHandle,
                        deliveryFulfilled.CropHandle,
                        deliveryFulfilled.Units,
                        deliveryFulfilled.Gold);
                    EmitSignal(SignalName.Notice, "订单交付 +" + deliveryFulfilled.Gold + " 金");
                    break;

                case Funfun.Sim.Events.BibleDiscovered bible:
                    EmitSignal(SignalName.BibleDiscovered, bible.BibleHandle, bible.FirstTime, bible.Count);
                    break;

                case Funfun.Sim.Events.ItemBought bought:
                    EmitSignal(SignalName.ItemBought, bought.ItemHandle, bought.Units);
                    break;

                case Funfun.Sim.Events.ItemUsed used:
                    EmitSignal(SignalName.ItemUsed, used.ItemHandle, used.Plot.Value, used.AffectedPlots);
                    break;

                case Funfun.Sim.Events.BuildingPlaced placed:
                    EmitSignal(
                        SignalName.BuildingPlaced,
                        placed.Building.Value,
                        placed.BuildingHandle,
                        placed.X,
                        placed.Y,
                        placed.FinishTick);
                    EmitSignal(
                        SignalName.Notice,
                        (placed.FinishTick <= placed.Tick ? "建成 " : "开工 ") + BuildingName(placed.BuildingHandle));
                    break;

                case Funfun.Sim.Events.BuildingCompleted completed:
                    EmitSignal(
                        SignalName.BuildingCompleted,
                        completed.Building.Value,
                        completed.BuildingHandle);
                    EmitSignal(SignalName.Notice, "完工 " + BuildingName(completed.BuildingHandle));
                    break;

                case Funfun.Sim.Events.BuildingDemolished demolished:
                    EmitSignal(
                        SignalName.BuildingDemolished,
                        demolished.BuildingHandle,
                        demolished.X,
                        demolished.Y,
                        demolished.GoldDelta);
                    EmitSignal(
                        SignalName.Notice,
                        "拆除 " + BuildingName(demolished.BuildingHandle)
                        + GoldDeltaText(demolished.GoldDelta));
                    break;

                case Funfun.Sim.Events.RoadPlaced road:
                    EmitSignal(SignalName.RoadPlaced, road.X, road.Y);
                    EmitSignal(SignalName.Notice, "铺路");
                    break;

                case Funfun.Sim.Events.RoadRemoved road:
                    EmitSignal(SignalName.RoadRemoved, road.X, road.Y, road.GoldDelta);
                    EmitSignal(SignalName.Notice, "拆路" + GoldDeltaText(road.GoldDelta));
                    break;

                case Funfun.Sim.Events.LandPurchased land:
                    EmitSignal(SignalName.LandPurchased, land.LandHandle, land.Plot.Value);
                    EmitSignal(SignalName.Notice, "买下 " + LandName(land.LandHandle));
                    break;

                case Funfun.Sim.Events.ObstacleCleared obstacle:
                    EmitSignal(SignalName.ObstacleCleared, obstacle.LandHandle);
                    EmitSignal(SignalName.Notice, "清障 " + LandName(obstacle.LandHandle));
                    break;

                case Funfun.Sim.Events.SkillGranted granted:
                    EmitSignal(SignalName.SkillGranted, granted.SkillHandle, granted.Paid, granted.Price);
                    EmitSignal(
                        SignalName.Notice,
                        granted.Paid
                            ? "买到技能 " + SkillName(granted.SkillHandle) + " · " + granted.Price + " 金"
                            : "获得技能 " + SkillName(granted.SkillHandle));
                    break;

                case Funfun.Sim.Events.SkillShopRefreshed refreshed:
                    EmitSignal(SignalName.SkillShopRefreshed, refreshed.Paid, refreshed.Cost, refreshed.Offers);
                    EmitSignal(
                        SignalName.Notice,
                        refreshed.Paid
                            ? "货架刷新 · -" + refreshed.Cost + " 金"
                            : "货架自动刷新");
                    break;

                case Funfun.Sim.Events.LicensePurchased license:
                    EmitSignal(SignalName.LicensePurchased, license.LicenseHandle);
                    EmitSignal(SignalName.Notice, "买下执照 " + LicenseName(license.LicenseHandle));
                    break;

                case Funfun.Sim.Events.ResearchPurchased research:
                    EmitSignal(SignalName.ResearchPurchased, research.ResearchHandle);
                    EmitSignal(SignalName.Notice, "完成研究 " + ResearchName(research.ResearchHandle));
                    break;

                case Funfun.Sim.Events.PlaceOpened place:
                    EmitSignal(SignalName.PlaceOpened, place.PlaceHandle);
                    EmitSignal(SignalName.Notice, "开放场所 " + PlaceName(place.PlaceHandle));
                    break;

                case Funfun.Sim.Events.InvestmentPurchased investment:
                    EmitSignal(
                        SignalName.InvestmentPurchased,
                        investment.InvestmentHandle,
                        investment.Shares,
                        investment.Cost);
                    EmitSignal(
                        SignalName.Notice,
                        "入股 " + InvestmentName(investment.InvestmentHandle)
                            + " · " + investment.Shares + " 份");
                    break;

                case Funfun.Sim.Events.TourDiscovered discovered:
                    EmitSignal(SignalName.TourDiscovered, discovered.TourHandle);
                    EmitSignal(SignalName.Notice, "发现观光点 " + TourName(discovered.TourHandle));
                    break;

                case Funfun.Sim.Events.TourExecuted tourExecuted:
                {
                    EmitSignal(
                        SignalName.TourExecuted,
                        tourExecuted.TourHandle,
                        tourExecuted.Score,
                        tourExecuted.Gold,
                        tourExecuted.ResearchPoints,
                        tourExecuted.ItemHandle,
                        tourExecuted.ItemUnits);
                    string extra = tourExecuted.ResearchPoints > 0
                        ? " · 研究 +" + tourExecuted.ResearchPoints
                        : string.Empty;
                    if (tourExecuted.ItemHandle >= 0)
                    {
                        extra += " · " + ItemName(tourExecuted.ItemHandle)
                            + " ×" + tourExecuted.ItemUnits;
                    }

                    EmitSignal(
                        SignalName.Notice,
                        "观光 " + TourName(tourExecuted.TourHandle)
                            + " · 评分 " + tourExecuted.Score
                            + GoldDeltaText(tourExecuted.Gold)
                            + extra);
                    break;
                }

                case Funfun.Sim.Events.ContestOpened contestOpened:
                    EmitSignal(SignalName.ContestOpened, contestOpened.ContestHandle);
                    EmitSignal(SignalName.Notice, "评鉴开放 " + ContestName(contestOpened.ContestHandle));
                    break;

                case Funfun.Sim.Events.ContestEntered contestEntered:
                    EmitSignal(
                        SignalName.ContestEntered,
                        contestEntered.ContestHandle,
                        contestEntered.Fee);
                    EmitSignal(
                        SignalName.Notice,
                        "报名 " + ContestName(contestEntered.ContestHandle)
                            + " -" + contestEntered.Fee + " 金");
                    break;

                case Funfun.Sim.Events.ContestJudged contestJudged:
                    EmitSignal(
                        SignalName.ContestJudged,
                        contestJudged.ContestHandle,
                        contestJudged.Score,
                        contestJudged.Quality,
                        contestJudged.Rank,
                        contestJudged.PrizeGold,
                        contestJudged.RivalCount,
                        contestJudged.Won);
                    EmitSignal(
                        SignalName.Notice,
                        "评鉴 " + ContestName(contestJudged.ContestHandle)
                            + " · 得分 " + contestJudged.Score
                            + " · 名次 " + contestJudged.Rank
                            + (contestJudged.PrizeGold > 0
                                ? " · 奖金 +" + contestJudged.PrizeGold + " 金"
                                : contestJudged.Won ? " · 夺冠" : ""));
                    break;

                case Funfun.Sim.Events.RequestAppeared appeared:
                    EmitSignal(SignalName.RequestsChanged);
                    break;

                case Funfun.Sim.Events.RequestAccepted accepted:
                    EmitSignal(SignalName.RequestsChanged);
                    EmitSignal(SignalName.RequestAccepted, accepted.RequestHandle, accepted.DeadlineTick);
                    EmitSignal(SignalName.Notice, "接单 " + RequestName(accepted.RequestHandle));
                    break;

                case Funfun.Sim.Events.RequestDelivered delivered:
                    EmitSignal(SignalName.RequestsChanged);
                    EmitSignal(
                        SignalName.RequestDelivered,
                        delivered.RequestHandle,
                        delivered.CropHandle,
                        delivered.Units);
                    break;

                case Funfun.Sim.Events.RequestCompleted completed:
                    EmitSignal(SignalName.RequestsChanged);
                    EmitSignal(SignalName.RequestCompleted, completed.RequestHandle, completed.RewardGold);
                    EmitSignal(
                        SignalName.Notice,
                        "委托完成 " + RequestName(completed.RequestHandle) + " +" + completed.RewardGold + " 金");
                    break;

                case Funfun.Sim.Events.RequestExpired expired:
                    EmitSignal(SignalName.RequestsChanged);
                    EmitSignal(SignalName.RequestExpired, expired.RequestHandle);
                    EmitSignal(SignalName.Notice, "委托过期 " + RequestName(expired.RequestHandle));
                    break;

                case Funfun.Sim.Events.DisasterStarted disaster:
                    EmitSignal(SignalName.Notice, "灾害清除了 " + disaster.KilledCrops + " 株作物");
                    break;

                case Funfun.Sim.Events.OfflineSettled offline:
                    EmitSignal(SignalName.Notice, "挂机结算 " + offline.OfflineTicks + " tick");
                    break;

                case Funfun.Sim.Events.ClockRolledBack:
                    EmitSignal(SignalName.Notice, "检测到系统时间回拨");
                    break;
            }
        }
    }

    private string CropName(int cropHandle)
    {
        return _sim is not null && _sim.Content.Crops.Contains(cropHandle)
            ? _sim.Content.Crops[cropHandle].Name
            : "作物";
    }

    private string BuildingName(int buildingHandle)
    {
        return _sim is not null && _sim.Content.Buildings.Contains(buildingHandle)
            ? _sim.Content.Buildings[buildingHandle].Name
            : "建筑";
    }

    private string LandName(int landHandle)
    {
        return _sim is not null && _sim.Content.LandParcels.Contains(landHandle)
            ? _sim.Content.LandParcels[landHandle].Name
            : "土地";
    }

    /// <summary>金币变化的小后缀：0 不显示，正数带 +，负数原样带 -。</summary>
    private static string GoldDeltaText(long delta)
    {
        return delta == 0 ? string.Empty : " " + (delta > 0 ? "+" : string.Empty) + delta + " 金";
    }

    private string AnimalName(int animalHandle)
    {
        return _sim is not null && _sim.Content.Animals.Contains(animalHandle)
            ? _sim.Content.Animals[animalHandle].Name
            : "动物";
    }

    private string WorkerName(int workerHandle)
    {
        return _sim is not null && _sim.Content.Workers.Contains(workerHandle)
            ? _sim.Content.Workers[workerHandle].Name
            : "工人";
    }

    private string EquipmentName(int equipmentHandle)
    {
        return _sim is not null && _sim.Content.Equipment.Contains(equipmentHandle)
            ? _sim.Content.Equipment[equipmentHandle].Name
            : "装备";
    }

    private string SkillName(int skillHandle)
    {
        return _sim is not null && _sim.Content.Skills.Contains(skillHandle)
            ? _sim.Content.Skills[skillHandle].Name
            : "技能";
    }

    private string LicenseName(int licenseHandle)
    {
        return _sim is not null && _sim.Content.Licenses.Contains(licenseHandle)
            ? _sim.Content.Licenses[licenseHandle].Name
            : "执照";
    }

    private string ResearchName(int researchHandle)
    {
        return _sim is not null && _sim.Content.Research.Contains(researchHandle)
            ? _sim.Content.Research[researchHandle].Name
            : "研究";
    }

    private string PlaceName(int placeHandle)
    {
        return _sim is not null && _sim.Content.Places.Contains(placeHandle)
            ? _sim.Content.Places[placeHandle].Name
            : "场所";
    }

    private string InvestmentName(int investmentHandle)
    {
        return _sim is not null && _sim.Content.Investments.Contains(investmentHandle)
            ? _sim.Content.Investments[investmentHandle].Name
            : "投资";
    }

    private string VehicleName(int vehicleHandle)
    {
        return _sim is not null && _sim.Content.Vehicles.Contains(vehicleHandle)
            ? _sim.Content.Vehicles[vehicleHandle].Name
            : "车辆";
    }

    private string TourName(int tourHandle)
    {
        return _sim is not null && _sim.Content.Tours.Contains(tourHandle)
            ? _sim.Content.Tours[tourHandle].Name
            : "观光点";
    }

    private string ContestName(int contestHandle)
    {
        return _sim is not null && _sim.Content.Contests.Contains(contestHandle)
            ? _sim.Content.Contests[contestHandle].Name
            : "评鉴";
    }

    private string StoryName(int storyHandle)
    {
        return _sim is not null && _sim.Content.Stories.Contains(storyHandle)
            ? _sim.Content.Stories[storyHandle].Title
            : "剧情";
    }

    private string CustomerName(int customerHandle)
    {
        return _sim is not null && _sim.Content.Customers.Contains(customerHandle)
            ? _sim.Content.Customers[customerHandle].Name
            : "顾客";
    }

    private string ItemName(int itemHandle)
    {
        return _sim is not null && _sim.Content.Items.Contains(itemHandle)
            ? _sim.Content.Items[itemHandle].Name
            : "道具";
    }

    /// <summary>升级事件只带实体 id；名称按实体的 VehicleHandle 回查内容表。</summary>
    private string VehicleNameOf(EntityId entity)
    {
        return _sim is not null && _sim.World.TryGet(entity, out Vehicle vehicle)
            ? VehicleName(vehicle.VehicleHandle)
            : "车辆";
    }

    private string RequestName(int requestHandle)
    {
        return _sim is not null && _sim.Content.Requests.Contains(requestHandle)
            ? _sim.Content.Requests[requestHandle].Name
            : "委托";
    }

    private string FeedName(int animalHandle)
    {
        if (_sim is null || !_sim.Content.Animals.Contains(animalHandle))
        {
            return "饲料";
        }

        string feed = _sim.Content.Animals[animalHandle].FeedCrop;
        if (string.IsNullOrEmpty(feed) || !_sim.Content.Crops.TryGet(feed, out CropDef? definition, out _)
            || definition is null)
        {
            return "饲料";
        }

        return definition.Name;
    }

    private void UpdateSingletons(bool force)
    {
        if (_sim is null)
        {
            return;
        }

        if (_sim.World.TryFirst<Wallet>(out EntityId wallet))
        {
            long gold = _sim.World.Get<Wallet>(wallet).Gold;
            if (force || gold != _lastGold)
            {
                _lastGold = gold;
                EmitSignal(SignalName.GoldChanged, gold);
            }
        }

        DateOnlyKey date = new(_sim.Date);
        if (force || date.Key != _lastDateKey)
        {
            _lastDateKey = date.Key;
            EmitSignal(SignalName.DateChanged, date.Year, date.Month, date.Week, date.Hour, date.Minute);
        }

        if (force || _sim.Speed != _lastSpeed)
        {
            _lastSpeed = _sim.Speed;
            EmitSignal(SignalName.SpeedChanged, _lastSpeed);
        }

        if (force || _sim.IsPaused != _lastPaused)
        {
            _lastPaused = _sim.IsPaused;
            EmitSignal(SignalName.PausedChanged, _lastPaused);
        }
    }

    private readonly struct DateOnlyKey
    {
        public DateOnlyKey(Funfun.Sim.Time.GameDate date)
        {
            Year = date.Year;
            Month = date.Month;
            Week = date.WeekOfMonth;
            Hour = date.Hour;
            Minute = date.Minute;
            Key = ((((long)Year * 12 + Month) * 8 + Week) * 24 + Hour) * 60 + Minute;
        }

        public int Year { get; }

        public int Month { get; }

        public int Week { get; }

        public int Hour { get; }

        public int Minute { get; }

        public long Key { get; }
    }
}
