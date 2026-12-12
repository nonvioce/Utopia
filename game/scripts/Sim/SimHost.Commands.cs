using System;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;


namespace Funfun.Game.Sim;

public partial class SimHost : Node
{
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
}
