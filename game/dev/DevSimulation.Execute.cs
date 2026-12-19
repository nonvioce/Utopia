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

    public CommandResult Execute(ICommand command)
    {
        if (command is null)
        {
            throw new ArgumentNullException(nameof(command));
        }

        CommandResult check = Validate(command);
        if (!check.IsSuccess)
        {
            return check;
        }

        switch (command)
        {
            case PlantCrop plant:
                Plant(plant);
                return check;

            case WaterPlot water:
                Water(water);
                return check;

            case HarvestPlot harvest:
                return Harvest(harvest);

            case TillPlot till:
                return Till(till);

            case FallowPlot fallow:
                return Fallow(fallow);

            case SetPlotPlan plan:
                return SetPlan(plan);

            case SetPreferredWorker preferred:
                return SetPreferredWorker(preferred);

            case SellCrop sell:
                return Sell(sell);

            case StartFactoryJob start:
                return StartFactory(start);

            case Combine combine:
                return CombineNow(combine);

            case Gather gather:
                return GatherNow(gather);

            case BuyVehicle buyVehicle:
                return BuyVehicleNow(buyVehicle);

            case UpgradeVehicle upgradeVehicle:
                return UpgradeVehicleNow(upgradeVehicle);

            case FeedAnimals feed:
                return Feed(feed);

            case BuyAnimal buy:
                return Buy(buy);

            case BuyItem buyItem:
                return BuyOneItem(buyItem);

            case UseItem useItem:
                return UseOneItem(useItem);

            case UseItemAt useItemAt:
                return UseOneItemAt(useItemAt);

            case GrantItem grantItem:
                return GrantOneItem(grantItem);

            case AcceptRequest accept:
                return Accept(accept);

            case DeliverRequestAll deliver:
                return DeliverAll(deliver);

            case DeliverRequest deliver:
                return DeliverOne(deliver);

            case SetSpeed setSpeed:
                _speed = setSpeed.Speed;
                Emit(new SpeedChanged(_tick, ++_seq, _speed));
                return check;

            case BuySkill buy:
                return BuySkillFromShop(buy);

            case RefreshSkillShop:
                return RefreshSkillShopNow(paid: true);

            case PurchaseLicense license:
                return PurchaseLicenseNow(license);

            case PurchaseResearch research:
                return PurchaseResearchNow(research);

            case OpenPlace place:
                return OpenPlaceNow(place);

            case PurchaseInvestment investment:
                return PurchaseInvestmentNow(investment);

            case DiscoverTours:
                return DiscoverToursNow();

            case ExecuteTour tour:
                return ExecuteTourNow(tour);

            case EnterContest enter:
                return EnterContestNow(enter);

            case SubmitContest submit:
                return SubmitContestNow(submit);

            case ChooseStory story:
                return ChooseStoryNow(story);

            case FulfillDelivery delivery:
                return FulfillDeliveryNow(delivery);

            case PlaceBuilding place:
                return PlaceBuildingNow(place.BuildingId, place.X, place.Y);

            case PlaceBuildingAtNextFree next:
            {
                if (!TryFindFreeOrigin(next.BuildingId, out int x, out int y))
                {
                    return CommandResult.Fail(CommandError.NoFreeCell);
                }

                return PlaceBuildingNow(next.BuildingId, x, y);
            }

            case DemolishBuilding demolish:
                return DemolishBuildingNow(demolish.X, demolish.Y);

            case PlaceRoad road:
                return PlaceRoadNow(road.X, road.Y);

            case RemoveRoad road:
                return RemoveRoadNow(road.X, road.Y);

            case PlaceRoadAny:
            {
                if (!TryFindRoadCell(out int x, out int y))
                {
                    return CommandResult.Fail(CommandError.NoFreeCell);
                }

                return PlaceRoadNow(x, y);
            }

            case RemoveRoadAny:
            {
                if (!TryFindRemoveRoadCell(out int x, out int y))
                {
                    return CommandResult.Fail(CommandError.NoRoad);
                }

                return RemoveRoadNow(x, y);
            }

            case DiscoverBibleEntry discover:
                return DiscoverBible(discover);

            case BuyLand buy:
                return BuyLandNow(buy);

            case ClearObstacle clear:
                return ClearObstacleNow(clear);

            case HireWorker hire:
                return HireWorkerNow(hire);

            case FireWorker fire:
                return FireWorkerNow(fire);

            case BuyEquipment equipment:
                return BuyEquipmentNow(equipment);

            case GrantGold grant:
                SetGold(_gold + grant.Amount);
                return check;

            case GrantSkill grantSkill:
                return GrantSkillNow(grantSkill);

            case ScheduleDelayedEvent:
                // dev 内容表没有延迟事件定义；这里保留契约失败码，等正式内容接入。
                return CommandResult.Fail(CommandError.UnknownContent);

            case AppendEventLog appendLog:
                return AppendEventLogNow(appendLog);

            default:
                return CommandResult.Fail(CommandError.InvalidArgument);
        }
    }
}
