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
}
