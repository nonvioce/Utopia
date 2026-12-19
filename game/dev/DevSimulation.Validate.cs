using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Events;
using Funfun.Sim.Rules;
using Funfun.Sim.Spatial;
using Funfun.Sim.State;
using Funfun.Sim.Time;

namespace Funfun.Game.DevSim;

/// <summary>
/// dev-only 的最小模拟：8×8 地块、钱包、时间推进、作物阶段生长、事件队列与最小命令集。
/// 只用于给表现层喂数据，不代表真实玩法规则。
/// </summary>
public sealed partial class DevSimulation : ISimulation
{

    public CommandResult Validate(ICommand command)
    {
        if (command is null)
        {
            throw new ArgumentNullException(nameof(command));
        }

        switch (command)
        {
            case PlantCrop plant:
            {
                if (!_content.Crops.TryGet(plant.CropId, out CropDef def, out int cropHandle))
                {
                    return CommandResult.Fail(CommandError.UnknownContent);
                }

                EntityId plot = plant.Plot;
                if (!_world.TryGet(plot, out Soil plantSoil))
                {
                    return CommandResult.Fail(CommandError.NotAPlot, entity: plot);
                }

                if (plantSoil.Fallowed)
                {
                    return CommandResult.Fail(CommandError.PlotFallowed, entity: plot);
                }

                if (_world.Has<Crop>(plot))
                {
                    return CommandResult.Fail(CommandError.PlotOccupied, entity: plot);
                }

                if (!def.Plantable)
                {
                    return CommandResult.Fail(CommandError.CropNotPlantable, entity: plot);
                }

                if (!_rules.IsCropAllowed(cropHandle))
                {
                    return CommandResult.Fail(CommandError.CropLocked, entity: plot);
                }

                if (!SeasonAllows(def))
                {
                    return CommandResult.Fail(CommandError.SeasonNotAllowed, entity: plot);
                }

                if (_gold < def.SeedCost)
                {
                    return CommandResult.Fail(CommandError.InsufficientGold, def.SeedCost - _gold, entity: plot);
                }

                return CommandResult.Ok(-def.SeedCost, plot);
            }

            case WaterPlot water:
                if (!_world.TryGet(water.Plot, out Soil _))
                {
                    return CommandResult.Fail(CommandError.NotAPlot, entity: water.Plot);
                }

                if (!_world.Has<Crop>(water.Plot))
                {
                    return CommandResult.Fail(CommandError.NoCrop, entity: water.Plot);
                }

                return CommandResult.Ok(entity: water.Plot);

            case HarvestPlot harvest:
                if (!_world.TryGet(harvest.Plot, out Soil _))
                {
                    return CommandResult.Fail(CommandError.NotAPlot, entity: harvest.Plot);
                }

                if (!_world.TryGet(harvest.Plot, out Crop crop))
                {
                    return CommandResult.Fail(CommandError.NoCrop, entity: harvest.Plot);
                }

                if (!crop.Mature)
                {
                    return CommandResult.Fail(CommandError.CropNotMature, entity: harvest.Plot);
                }

                return CommandResult.Ok(entity: harvest.Plot, amount: _content.Crops[crop.CropHandle].YieldUnits);

            case TillPlot till:
                return ValidateTill(till);

            case FallowPlot fallow:
                return ValidateFallow(fallow);

            case SetPlotPlan plan:
                return ValidateSetPlan(plan);

            case SetPreferredWorker preferred:
                return ValidateSetPreferredWorker(preferred);

            case SellCrop sell:
                if (!_content.Crops.TryGet(sell.CropId, out CropDef sellDef, out _))
                {
                    return CommandResult.Fail(CommandError.UnknownContent);
                }

                if (sell.Units <= 0)
                {
                    return CommandResult.Fail(CommandError.InvalidArgument);
                }

                int stock = StockOf(sell.CropId);
                if (stock < sell.Units)
                {
                    return CommandResult.Fail(CommandError.NotEnoughStock, sell.Units - stock);
                }

                return CommandResult.Ok(sell.Units * sellDef.SellPrice);

            case StartFactoryJob start:
                return ValidateStartFactory(start);

            case Combine combine:
                return ValidateCombine(combine);

            case Gather gather:
                return ValidateGather(gather);

            case BuyVehicle buyVehicle:
                return ValidateBuyVehicle(buyVehicle);

            case UpgradeVehicle upgradeVehicle:
                return ValidateUpgradeVehicle(upgradeVehicle);

            case FeedAnimals feed:
                return ValidateFeed(feed);

            case BuyAnimal buy:
                return ValidateBuyAnimal(buy);

            case BuyItem buyItem:
                return ValidateBuyItem(buyItem);

            case UseItem useItem:
                return ValidateUseItem(useItem);

            case UseItemAt useItemAt:
                return ValidateUseItemAt(useItemAt);

            case GrantItem grantItem:
                return ValidateGrantItem(grantItem);

            case AcceptRequest accept:
                return ValidateAcceptRequest(accept);

            case DeliverRequestAll deliver:
                return ValidateDeliverRequestAll(deliver);

            case DeliverRequest deliver:
                return ValidateDeliverRequest(deliver);

            case SetSpeed setSpeed:
                return _content.Time.SpeedMultipliers.Contains(setSpeed.Speed)
                    ? CommandResult.Ok()
                    : CommandResult.Fail(CommandError.InvalidSpeed);

            case BuySkill buy:
                return ValidateBuySkill(buy);

            case RefreshSkillShop:
                return _gold < _content.SkillShop.RefreshCost
                    ? CommandResult.Fail(
                        CommandError.InsufficientGold,
                        _content.SkillShop.RefreshCost - _gold)
                    : CommandResult.Ok(-_content.SkillShop.RefreshCost);

            case PurchaseLicense license:
                return ValidatePurchaseLicense(license);

            case PurchaseResearch research:
                return ValidatePurchaseResearch(research);

            case OpenPlace place:
                return ValidateOpenPlace(place);

            case PurchaseInvestment investment:
                return ValidatePurchaseInvestment(investment);

            case DiscoverTours:
                // 发现没有失败码：条件不满足时只是新发现 0 处。
                return CommandResult.Ok();

            case ExecuteTour tour:
                return ValidateExecuteTour(tour);

            case EnterContest enter:
                return ValidateEnterContest(enter);

            case SubmitContest submit:
                return ValidateSubmitContest(submit);

            case ChooseStory story:
                return ValidateChooseStory(story);

            case FulfillDelivery:
                return ValidateFulfillDelivery();

            case GrantSkill grantSkill:
                if (!_content.Skills.TryGetHandle(grantSkill.SkillId, out int grantSkillHandle))
                {
                    return CommandResult.Fail(CommandError.UnknownContent);
                }

                return IsSkillGranted(grantSkillHandle)
                    ? CommandResult.Fail(CommandError.SkillAlreadyGranted)
                    : CommandResult.Ok();

            case ScheduleDelayedEvent delayed:
                return _content.DelayedEvents.TryGetHandle(delayed.DelayedEventId, out _)
                    ? CommandResult.Ok()
                    : CommandResult.Fail(CommandError.UnknownContent);

            case AppendEventLog appendLog:
                return _content.EventLogs.TryGetHandle(appendLog.LogId, out _)
                    ? CommandResult.Ok()
                    : CommandResult.Fail(CommandError.UnknownContent);

            case PlaceBuilding place:
                return ValidatePlaceBuilding(place.BuildingId, place.X, place.Y);

            case PlaceBuildingAtNextFree next:
            {
                if (!_content.Buildings.TryGet(next.BuildingId, out BuildingDef def, out int handle))
                {
                    return CommandResult.Fail(CommandError.UnknownContent);
                }

                if (!_rules.IsBuildingAllowed(handle))
                {
                    return CommandResult.Fail(CommandError.BuildingLocked);
                }

                if (_gold < def.BuildCost)
                {
                    return CommandResult.Fail(CommandError.InsufficientGold, def.BuildCost - _gold);
                }

                return TryFindFreeOrigin(next.BuildingId, out _, out _)
                    ? CommandResult.Ok(-def.BuildCost)
                    : CommandResult.Fail(CommandError.NoFreeCell);
            }

            case DemolishBuilding demolish:
                return ValidateDemolish(demolish.X, demolish.Y);

            case PlaceRoad road:
                return ValidatePlaceRoad(road.X, road.Y);

            case RemoveRoad road:
                return ValidateRemoveRoad(road.X, road.Y);

            case PlaceRoadAny:
            {
                if (!TryFindRoadCell(out _, out _))
                {
                    return CommandResult.Fail(CommandError.NoFreeCell);
                }

                long cost = _content.Constants.RoadCost;
                return _gold < cost
                    ? CommandResult.Fail(CommandError.InsufficientGold, cost - _gold)
                    : CommandResult.Ok(-cost);
            }

            case RemoveRoadAny:
                return TryFindRemoveRoadCell(out _, out _)
                    ? CommandResult.Ok(-_content.Constants.RoadRemovalCost)
                    : CommandResult.Fail(CommandError.NoRoad);

            case DiscoverBibleEntry discover:
                if (!_content.Bibles.TryGet(discover.BibleId, out BibleDef _, out _))
                {
                    return CommandResult.Fail(CommandError.UnknownContent);
                }

                return discover.Count <= 0
                    ? CommandResult.Fail(CommandError.InvalidArgument)
                    : CommandResult.Ok();

            case BuyLand buy:
                return ValidateBuyLand(buy);

            case ClearObstacle clear:
                return ValidateClearObstacle(clear);

            case HireWorker hire:
            {
                if (!_content.Workers.TryGet(hire.WorkerId, out WorkerDef def, out _))
                {
                    return CommandResult.Fail(CommandError.UnknownContent);
                }

                // 机器人不占住房；住房容量与占用都走契约规则接口，表现层/假模拟器不另算。
                if (!def.IsRobot && _rules.Workers.HousingUsed() >= _rules.Workers.HousingCapacity())
                {
                    return CommandResult.Fail(CommandError.HousingFull);
                }

                if (_gold < def.HireCost)
                {
                    return CommandResult.Fail(CommandError.InsufficientGold, def.HireCost - _gold);
                }

                return CommandResult.Ok(-def.HireCost);
            }

            case FireWorker fire:
                return _world.Has<Worker>(fire.Worker)
                    ? CommandResult.Ok()
                    : CommandResult.Fail(CommandError.NotAWorker, entity: fire.Worker);

            case BuyEquipment equipment:
            {
                if (!_world.TryGet(equipment.Worker, out Worker worker))
                {
                    return CommandResult.Fail(CommandError.NotAWorker, entity: equipment.Worker);
                }

                if (!_content.Equipment.TryGet(equipment.EquipmentId, out EquipmentDef def, out int handle))
                {
                    return CommandResult.Fail(CommandError.UnknownContent);
                }

                if (worker.EquipmentHandle == handle)
                {
                    return CommandResult.Fail(CommandError.AlreadyEquipped, entity: equipment.Worker);
                }

                if (_gold < def.Cost)
                {
                    return CommandResult.Fail(CommandError.InsufficientGold, def.Cost - _gold);
                }

                return CommandResult.Ok(-def.Cost);
            }

            case GrantGold grant:
                return grant.Amount == 0
                    ? CommandResult.Fail(CommandError.InvalidArgument)
                    : CommandResult.Ok(grant.Amount);

            default:
                return CommandResult.Fail(CommandError.InvalidArgument);
        }
    }
}
