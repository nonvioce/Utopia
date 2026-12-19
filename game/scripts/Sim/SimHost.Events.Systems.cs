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

    /// <summary>事件翻译分组：由 ProcessEvents 统一派发，未命中返回 false。</summary>
    private bool DispatchSystemEvent(ISimEvent simEvent)
    {
        switch (simEvent)
        {
            case Funfun.Sim.Events.StoryAvailable story:
                EmitSignal(SignalName.StoryAvailable, story.StoryHandle);
                EmitSignal(SignalName.Notice, "新剧情 " + StoryName(story.StoryHandle));
                return true;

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
                return true;

            case Funfun.Sim.Events.StoryResolved storyResolved:
                EmitSignal(SignalName.StoryResolved, storyResolved.StoryHandle);
                EmitSignal(SignalName.Notice, "剧情结束 " + StoryName(storyResolved.StoryHandle));
                return true;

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
                return true;

            case Funfun.Sim.Events.DeliveryOrderExpired deliveryExpired:
                EmitSignal(SignalName.DeliveryOrderExpired, deliveryExpired.CustomerHandle);
                EmitSignal(SignalName.Notice, "顾客订单过期");
                return true;

            case Funfun.Sim.Events.DeliveryOrderFulfilled deliveryFulfilled:
                EmitSignal(
                    SignalName.DeliveryOrderFulfilled,
                    deliveryFulfilled.CustomerHandle,
                    deliveryFulfilled.CropHandle,
                    deliveryFulfilled.Units,
                    deliveryFulfilled.Gold);
                EmitSignal(SignalName.Notice, "订单交付 +" + deliveryFulfilled.Gold + " 金");
                return true;

            case Funfun.Sim.Events.BibleDiscovered bible:
                EmitSignal(SignalName.BibleDiscovered, bible.BibleHandle, bible.FirstTime, bible.Count);
                return true;

            case Funfun.Sim.Events.ItemBought bought:
                EmitSignal(SignalName.ItemBought, bought.ItemHandle, bought.Units);
                return true;

            case Funfun.Sim.Events.ItemUsed used:
                EmitSignal(SignalName.ItemUsed, used.ItemHandle, used.Plot.Value, used.AffectedPlots);
                return true;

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
                return true;

            case Funfun.Sim.Events.BuildingCompleted completed:
                EmitSignal(
                    SignalName.BuildingCompleted,
                    completed.Building.Value,
                    completed.BuildingHandle);
                EmitSignal(SignalName.Notice, "完工 " + BuildingName(completed.BuildingHandle));
                return true;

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
                return true;

            case Funfun.Sim.Events.RoadPlaced road:
                EmitSignal(SignalName.RoadPlaced, road.X, road.Y);
                EmitSignal(SignalName.Notice, "铺路");
                return true;

            case Funfun.Sim.Events.RoadRemoved road:
                EmitSignal(SignalName.RoadRemoved, road.X, road.Y, road.GoldDelta);
                EmitSignal(SignalName.Notice, "拆路" + GoldDeltaText(road.GoldDelta));
                return true;

            case Funfun.Sim.Events.LandPurchased land:
                EmitSignal(SignalName.LandPurchased, land.LandHandle, land.Plot.Value);
                EmitSignal(SignalName.Notice, "买下 " + LandName(land.LandHandle));
                return true;

            case Funfun.Sim.Events.ObstacleCleared obstacle:
                EmitSignal(SignalName.ObstacleCleared, obstacle.LandHandle);
                EmitSignal(SignalName.Notice, "清障 " + LandName(obstacle.LandHandle));
                return true;

            case Funfun.Sim.Events.SkillGranted granted:
                EmitSignal(SignalName.SkillGranted, granted.SkillHandle, granted.Paid, granted.Price);
                EmitSignal(
                    SignalName.Notice,
                    granted.Paid
                        ? "买到技能 " + SkillName(granted.SkillHandle) + " · " + granted.Price + " 金"
                        : "获得技能 " + SkillName(granted.SkillHandle));
                return true;

            case Funfun.Sim.Events.SkillShopRefreshed refreshed:
                EmitSignal(SignalName.SkillShopRefreshed, refreshed.Paid, refreshed.Cost, refreshed.Offers);
                EmitSignal(
                    SignalName.Notice,
                    refreshed.Paid
                        ? "货架刷新 · -" + refreshed.Cost + " 金"
                        : "货架自动刷新");
                return true;

            case Funfun.Sim.Events.LicensePurchased license:
                EmitSignal(SignalName.LicensePurchased, license.LicenseHandle);
                EmitSignal(SignalName.Notice, "买下执照 " + LicenseName(license.LicenseHandle));
                return true;

            case Funfun.Sim.Events.ResearchPurchased research:
                EmitSignal(SignalName.ResearchPurchased, research.ResearchHandle);
                EmitSignal(SignalName.Notice, "完成研究 " + ResearchName(research.ResearchHandle));
                return true;

            case Funfun.Sim.Events.PlaceOpened place:
                EmitSignal(SignalName.PlaceOpened, place.PlaceHandle);
                EmitSignal(SignalName.Notice, "开放场所 " + PlaceName(place.PlaceHandle));
                return true;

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
                return true;

            case Funfun.Sim.Events.TourDiscovered discovered:
                EmitSignal(SignalName.TourDiscovered, discovered.TourHandle);
                EmitSignal(SignalName.Notice, "发现观光点 " + TourName(discovered.TourHandle));
                return true;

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
                return true;
            }

            case Funfun.Sim.Events.ContestOpened contestOpened:
                EmitSignal(SignalName.ContestOpened, contestOpened.ContestHandle);
                EmitSignal(SignalName.Notice, "评鉴开放 " + ContestName(contestOpened.ContestHandle));
                return true;

            case Funfun.Sim.Events.ContestEntered contestEntered:
                EmitSignal(
                    SignalName.ContestEntered,
                    contestEntered.ContestHandle,
                    contestEntered.Fee);
                EmitSignal(
                    SignalName.Notice,
                    "报名 " + ContestName(contestEntered.ContestHandle)
                        + " -" + contestEntered.Fee + " 金");
                return true;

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
                return true;

            case Funfun.Sim.Events.RequestAppeared appeared:
                EmitSignal(SignalName.RequestsChanged);
                return true;

            case Funfun.Sim.Events.RequestAccepted accepted:
                EmitSignal(SignalName.RequestsChanged);
                EmitSignal(SignalName.RequestAccepted, accepted.RequestHandle, accepted.DeadlineTick);
                EmitSignal(SignalName.Notice, "接单 " + RequestName(accepted.RequestHandle));
                return true;

            case Funfun.Sim.Events.RequestDelivered delivered:
                EmitSignal(SignalName.RequestsChanged);
                EmitSignal(
                    SignalName.RequestDelivered,
                    delivered.RequestHandle,
                    delivered.CropHandle,
                    delivered.Units);
                return true;

            case Funfun.Sim.Events.RequestCompleted completed:
                EmitSignal(SignalName.RequestsChanged);
                EmitSignal(SignalName.RequestCompleted, completed.RequestHandle, completed.RewardGold);
                EmitSignal(
                    SignalName.Notice,
                    "委托完成 " + RequestName(completed.RequestHandle) + " +" + completed.RewardGold + " 金");
                return true;

            case Funfun.Sim.Events.RequestExpired expired:
                EmitSignal(SignalName.RequestsChanged);
                EmitSignal(SignalName.RequestExpired, expired.RequestHandle);
                EmitSignal(SignalName.Notice, "委托过期 " + RequestName(expired.RequestHandle));
                return true;

            case Funfun.Sim.Events.DisasterStarted disaster:
                EmitSignal(SignalName.Notice, "灾害清除了 " + disaster.KilledCrops + " 株作物");
                return true;

            case Funfun.Sim.Events.OfflineSettled offline:
                EmitSignal(SignalName.Notice, "挂机结算 " + offline.OfflineTicks + " tick");
                return true;

            case Funfun.Sim.Events.ClockRolledBack:
                EmitSignal(SignalName.Notice, "检测到系统时间回拨");
                return true;

            default:
                return false;
        }
    }
}
