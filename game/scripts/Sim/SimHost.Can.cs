using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Ecs;

namespace Funfun.Game.Sim;

/// <summary>SimHost 的 Validate 包装：按钮/下拉可用性只看契约校验结果，不自行计算规则。</summary>
public partial class SimHost
{
    public bool CanPlaceBuilding(string buildingId, int x, int y) =>
        Can(new PlaceBuilding(buildingId, x, y));

    public bool CanPlaceBuildingAtNextFree(string buildingId) =>
        Can(new PlaceBuildingAtNextFree(buildingId));

    public bool CanDemolishBuilding(int x, int y) => Can(new DemolishBuilding(x, y));

    public bool CanPlaceRoad(int x, int y) => Can(new PlaceRoad(x, y));

    public bool CanRemoveRoad(int x, int y) => Can(new RemoveRoad(x, y));

    public bool CanPlaceRoadAny() => Can(new PlaceRoadAny());

    public bool CanRemoveRoadAny() => Can(new RemoveRoadAny());

    public bool CanBuyLand(string landId) => Can(new BuyLand(landId));

    public bool CanClearObstacle(string landId) => Can(new ClearObstacle(landId));

    public bool CanHireWorker(string workerId) => Can(new HireWorker(workerId));

    public bool CanFireWorker(int workerValue) => Can(new FireWorker(new EntityId(workerValue)));

    public bool CanBuyEquipment(int workerValue, string equipmentId) =>
        Can(new BuyEquipment(new EntityId(workerValue), equipmentId));

    /// <summary>只校验不执行：给 Main 翻译单地块使用的失败文案，避免先发通用拒绝提示。</summary>
    public CommandResult ValidateUseItemAt(string itemId, int plotValue) =>
        _sim is null
            ? CommandResult.Fail(CommandError.UnknownEntity)
            : _sim.Validate(new UseItemAt(itemId, new EntityId(plotValue)));

    public bool TryBuySkill(string skillId) =>
        Run(new BuySkill(skillId));

    public bool TryRefreshSkillShop() =>
        Run(new RefreshSkillShop());

    public bool TryBuyLicense(string licenseId) =>
        Run(new PurchaseLicense(licenseId));

    public bool TryBuyResearch(string researchId) =>
        Run(new PurchaseResearch(researchId));

    public bool CanBuyLicense(string licenseId) => Can(new PurchaseLicense(licenseId));

    public bool CanBuyResearch(string researchId) => Can(new PurchaseResearch(researchId));

    public bool TryOpenPlace(string placeId) =>
        Run(new OpenPlace(placeId));

    public bool TryPurchaseInvestment(string investmentId) =>
        Run(new PurchaseInvestment(investmentId));

    public bool CanOpenPlace(string placeId) => Can(new OpenPlace(placeId));

    public bool CanPurchaseInvestment(string investmentId) =>
        Can(new PurchaseInvestment(investmentId));

    public bool TryAcceptRequest(string requestId) =>
        Run(new AcceptRequest(requestId));

    public bool TryDeliverRequestAll(string requestId) =>
        Run(new DeliverRequestAll(requestId));

    public bool TryDeliverRequest(string requestId, string cropId, int units) =>
        Run(new DeliverRequest(requestId, cropId, units));

    public bool CanAcceptRequest(string requestId) => Can(new AcceptRequest(requestId));

    public bool CanDeliverRequestAll(string requestId) => Can(new DeliverRequestAll(requestId));

    public bool CanDeliverRequest(string requestId, string cropId, int units) =>
        Can(new DeliverRequest(requestId, cropId, units));

    /// <summary>只校验不执行：委托详情据此展示接单状态与失败原因。</summary>
    public CommandResult ValidateAcceptRequest(string requestId) =>
        _sim is null
            ? CommandResult.Fail(CommandError.UnknownEntity)
            : _sim.Validate(new AcceptRequest(requestId));

    /// <summary>只校验不执行：委托详情据此展示交付状态与失败原因。</summary>
    public CommandResult ValidateDeliverRequestAll(string requestId) =>
        _sim is null
            ? CommandResult.Fail(CommandError.UnknownEntity)
            : _sim.Validate(new DeliverRequestAll(requestId));

    public bool CanStartFactoryJob(string recipeId) => Can(new StartFactoryJob(recipeId));

    /// <summary>只校验不执行：配方详情据此展示当前状态与失败原因。</summary>
    public CommandResult ValidateStartFactoryJob(string recipeId) =>
        _sim is null
            ? CommandResult.Fail(CommandError.UnknownEntity)
            : _sim.Validate(new StartFactoryJob(recipeId));

    public bool CanCombine(string recipeId) => Can(new Combine(recipeId));

    /// <summary>只校验不执行：组合配方详情据此展示当前状态与失败原因。</summary>
    public CommandResult ValidateCombine(string recipeId) =>
        _sim is null
            ? CommandResult.Fail(CommandError.UnknownEntity)
            : _sim.Validate(new Combine(recipeId));

    public bool CanGather(string nodeId) => Can(new Gather(nodeId));

    /// <summary>只校验不执行：采集面板据此区分季节关闭与冷却，不自行读日历判断。</summary>
    public CommandResult ValidateGather(string nodeId) =>
        _sim is null
            ? CommandResult.Fail(CommandError.UnknownEntity)
            : _sim.Validate(new Gather(nodeId));

    public bool CanBuyVehicle(string vehicleId) => Can(new BuyVehicle(vehicleId));

    public bool CanUpgradeVehicle(int vehicleValue) =>
        Can(new UpgradeVehicle(new EntityId(vehicleValue)));

    public bool CanFeedAnimals(string animalId) => Can(new FeedAnimals(animalId));

    /// <summary>只校验不执行：批量喂食时取单个模板的失败码，统一翻成一条红色飘字。</summary>
    public CommandResult ValidateFeedAnimals(string animalId) =>
        _sim is null
            ? CommandResult.Fail(CommandError.UnknownEntity)
            : _sim.Validate(new FeedAnimals(animalId));

    public bool CanBuyAnimal(string animalId) => Can(new BuyAnimal(animalId));

    /// <summary>只校验不执行：动物详情据此展示当前状态与失败原因。</summary>
    public CommandResult ValidateBuyAnimal(string animalId) =>
        _sim is null
            ? CommandResult.Fail(CommandError.UnknownEntity)
            : _sim.Validate(new BuyAnimal(animalId));

    /// <summary>只校验不执行：道具面板据此展示金币不足/满仓等阻塞引导。</summary>
    public CommandResult ValidateBuyItem(string itemId) =>
        _sim is null
            ? CommandResult.Fail(CommandError.UnknownEntity)
            : _sim.Validate(new BuyItem(itemId));

    public CommandResult ValidateUseItem(string itemId) =>
        _sim is null
            ? CommandResult.Fail(CommandError.UnknownEntity)
            : _sim.Validate(new UseItem(itemId));

    public CommandResult ValidateBuySkill(string skillId) =>
        _sim is null
            ? CommandResult.Fail(CommandError.UnknownEntity)
            : _sim.Validate(new BuySkill(skillId));

    public CommandResult ValidateRefreshSkillShop() =>
        _sim is null
            ? CommandResult.Fail(CommandError.UnknownEntity)
            : _sim.Validate(new RefreshSkillShop());

    public CommandResult ValidateHireWorker(string workerId) =>
        _sim is null
            ? CommandResult.Fail(CommandError.UnknownEntity)
            : _sim.Validate(new HireWorker(workerId));

    public CommandResult ValidateBuyEquipment(int workerValue, string equipmentId) =>
        _sim is null
            ? CommandResult.Fail(CommandError.UnknownEntity)
            : _sim.Validate(new BuyEquipment(new EntityId(workerValue), equipmentId));

    public CommandResult ValidatePlaceBuildingAtNextFree(string buildingId) =>
        _sim is null
            ? CommandResult.Fail(CommandError.UnknownEntity)
            : _sim.Validate(new PlaceBuildingAtNextFree(buildingId));

    public CommandResult ValidatePlaceRoadAny() =>
        _sim is null
            ? CommandResult.Fail(CommandError.UnknownEntity)
            : _sim.Validate(new PlaceRoadAny());

    public CommandResult ValidateBuyLand(string landId) =>
        _sim is null
            ? CommandResult.Fail(CommandError.UnknownEntity)
            : _sim.Validate(new BuyLand(landId));

    public CommandResult ValidateClearObstacle(string landId) =>
        _sim is null
            ? CommandResult.Fail(CommandError.UnknownEntity)
            : _sim.Validate(new ClearObstacle(landId));

    public CommandResult ValidateBuyVehicle(string vehicleId) =>
        _sim is null
            ? CommandResult.Fail(CommandError.UnknownEntity)
            : _sim.Validate(new BuyVehicle(vehicleId));

    public CommandResult ValidateUpgradeVehicle(int vehicleValue) =>
        _sim is null
            ? CommandResult.Fail(CommandError.UnknownEntity)
            : _sim.Validate(new UpgradeVehicle(new EntityId(vehicleValue)));

    public CommandResult ValidateBuyLicense(string licenseId) =>
        _sim is null
            ? CommandResult.Fail(CommandError.UnknownEntity)
            : _sim.Validate(new PurchaseLicense(licenseId));

    public CommandResult ValidateBuyResearch(string researchId) =>
        _sim is null
            ? CommandResult.Fail(CommandError.UnknownEntity)
            : _sim.Validate(new PurchaseResearch(researchId));

    public CommandResult ValidateOpenPlace(string placeId) =>
        _sim is null
            ? CommandResult.Fail(CommandError.UnknownEntity)
            : _sim.Validate(new OpenPlace(placeId));

    public CommandResult ValidatePurchaseInvestment(string investmentId) =>
        _sim is null
            ? CommandResult.Fail(CommandError.UnknownEntity)
            : _sim.Validate(new PurchaseInvestment(investmentId));

    /// <summary>只校验不执行：评鉴详情据此展示报名状态与失败原因。</summary>
    public CommandResult ValidateEnterContest(string contestId) =>
        _sim is null
            ? CommandResult.Fail(CommandError.UnknownEntity)
            : _sim.Validate(new EnterContest(contestId));

    /// <summary>只校验不执行：评鉴详情据此展示提交状态与失败原因。</summary>
    public CommandResult ValidateSubmitContest(string contestId) =>
        _sim is null
            ? CommandResult.Fail(CommandError.UnknownEntity)
            : _sim.Validate(new SubmitContest(contestId));

    public bool CanBuyItem(string itemId) => Can(new BuyItem(itemId));

    public bool CanUseItem(string itemId) => Can(new UseItem(itemId));

    public bool CanUseItemAt(string itemId, int plotValue) =>
        Can(new UseItemAt(itemId, new EntityId(plotValue)));

    public bool CanBuySkill(string skillId) => Can(new BuySkill(skillId));

    public bool CanRefreshSkillShop() => Can(new RefreshSkillShop());

    public bool CanPlant(int plotValue, string cropId) => Can(new PlantCrop(new EntityId(plotValue), cropId));

    public bool CanWater(int plotValue) => Can(new WaterPlot(new EntityId(plotValue)));

    public bool CanHarvest(int plotValue) => Can(new HarvestPlot(new EntityId(plotValue)));

    /// <summary>只校验不执行：批量收获时取单块失败码，统一翻成一条红色飘字。</summary>
    public CommandResult ValidateHarvest(int plotValue) =>
        _sim is null
            ? CommandResult.Fail(CommandError.UnknownEntity)
            : _sim.Validate(new HarvestPlot(new EntityId(plotValue)));

    public bool CanTillPlot(int plotValue) => Can(new TillPlot(new EntityId(plotValue)));

    public bool CanFallowPlot(int plotValue) => Can(new FallowPlot(new EntityId(plotValue)));

    public bool CanSetPlotPlan(int plotValue, string cropId, bool enabled) =>
        Can(new SetPlotPlan(new EntityId(plotValue), cropId, enabled));

    public bool CanSetPreferredWorker(int plotValue, int workerValue) =>
        Can(new SetPreferredWorker(new EntityId(plotValue), new EntityId(workerValue)));

    public bool CanSell(string cropId, int units) => Can(new SellCrop(cropId, units));

}