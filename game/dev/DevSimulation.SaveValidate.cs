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

    private SaveError ValidateSaveBody(DevSaveBody body, out string message)
    {
        message = string.Empty;
        for (int i = 0; i < body.Plots.Count; i++)
        {
            DevPlotSave plot = body.Plots[i];
            if (!_plotIdByCell.ContainsKey((plot.X, plot.Y))
                && _rules.Map.PlotSlotIndex(plot.X, plot.Y) < 0)
            {
                message = "存档地块 (" + plot.X + "," + plot.Y + ") 不在当前地图里。";
                return SaveError.IncompatibleContent;
            }

            if (plot.Crop is not null && !_content.Crops.TryGetHandle(plot.Crop.CropId, out _))
            {
                message = "存档作物 " + plot.Crop.CropId + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }

            if (plot.PlanEnabled && !_content.Crops.TryGetHandle(plot.PlanCropId, out _))
            {
                message = "存档种植计划作物 " + plot.PlanCropId + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }

            if (plot.PreferredWorkerIndex < -1 || plot.PreferredWorkerIndex >= body.Workers.Count)
            {
                message = "存档指定工人下标越界。";
                return SaveError.Malformed;
            }
        }

        foreach (DevLandSave land in body.Lands ?? new List<DevLandSave>())
        {
            if (!_content.LandParcels.TryGetHandle(land.Id, out _))
            {
                message = "存档土地 " + land.Id + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }
        }

        foreach (string placeId in body.Places ?? new List<string>())
        {
            if (!_content.Places.TryGetHandle(placeId, out _))
            {
                message = "存档场所 " + placeId + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }
        }

        foreach (DevInvestmentSave investment in body.Investments ?? new List<DevInvestmentSave>())
        {
            if (!_content.Investments.TryGetHandle(investment.Id, out _))
            {
                message = "存档投资 " + investment.Id + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }

            if (investment.Shares <= 0 || investment.LastPaidMonth < -1)
            {
                message = "存档投资 " + investment.Id + " 的份额或结清月份不合法。";
                return SaveError.Malformed;
            }
        }

        foreach (DevTourSave tour in body.Tours ?? new List<DevTourSave>())
        {
            if (!_content.Tours.TryGetHandle(tour.Id, out _))
            {
                message = "存档观光点 " + tour.Id + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }

            if ((tour.Phase != (int)TourPhase.Found && tour.Phase != (int)TourPhase.Finished)
                || tour.ExecNum < 0
                || tour.BestScore < 0
                || tour.LastExecMonth < -1)
            {
                message = "存档观光点 " + tour.Id + " 的阶段或计数不合法。";
                return SaveError.Malformed;
            }

            if (tour.Phase == (int)TourPhase.Finished && tour.ExecNum <= 0)
            {
                message = "存档观光点 " + tour.Id + " 已完成但执行次数为 0。";
                return SaveError.Malformed;
            }
        }

        foreach (DevContestSave contest in body.Contests ?? new List<DevContestSave>())
        {
            if (!_content.Contests.TryGetHandle(contest.Id, out _))
            {
                message = "存档评鉴 " + contest.Id + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }

            if (contest.Phase is < (int)ContestPhase.Hidden or > (int)ContestPhase.Judged
                || contest.LastMonthIndex < 0
                || contest.EnteredTick < 0
                || contest.Score < 0
                || contest.Quality < 0
                || contest.PrizeGold < 0
                || contest.Rank < 0
                || contest.RivalCount < 0)
            {
                message = "存档评鉴 " + contest.Id + " 的阶段或计分字段不合法。";
                return SaveError.Malformed;
            }

            if (contest.Phase == (int)ContestPhase.Judged && contest.Rank <= 0)
            {
                message = "存档评鉴 " + contest.Id + " 已评但名次为 0。";
                return SaveError.Malformed;
            }
        }

        foreach (DevStorySave story in body.Stories ?? new List<DevStorySave>())
        {
            if (!_content.Stories.TryGetHandle(story.Id, out int storyHandle))
            {
                message = "存档剧情 " + story.Id + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }

            int nodeCount = _content.Stories[storyHandle].Nodes.Count;
            if (story.NodeIndex < 0
                || story.NodeIndex > nodeCount
                || story.ChoiceIndex < -1
                || (story.Resolved && story.ChoiceIndex < 0))
            {
                message = "存档剧情 " + story.Id + " 的节点或选项下标不合法。";
                return SaveError.Malformed;
            }
        }

        if (body.Delivery is not null)
        {
            if (!_content.Customers.TryGetHandle(body.Delivery.CustomerId, out _))
            {
                message = "存档顾客 " + body.Delivery.CustomerId + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }

            if (body.Delivery.Phase is < (int)DeliveryPhase.None or > (int)DeliveryPhase.Expired
                || body.Delivery.DayIndex < -1
                || body.Delivery.Required < 0
                || body.Delivery.PaidGold < 0)
            {
                message = "存档顾客订单的阶段或数值不合法。";
                return SaveError.Malformed;
            }
        }

        for (int i = 0; i < body.Tiles.Count; i++)
        {
            if (body.Tiles[i].Kind is < 0 or > 3)
            {
                message = "存档地块类型 " + body.Tiles[i].Kind + " 不合法。";
                return SaveError.Malformed;
            }
        }

        for (int i = 0; i < body.Buildings.Count; i++)
        {
            if (!_content.Buildings.TryGetHandle(body.Buildings[i].BuildingId, out _))
            {
                message = "存档建筑 " + body.Buildings[i].BuildingId + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }
        }

        for (int i = 0; i < body.Animals.Count; i++)
        {
            if (!_content.Animals.TryGetHandle(body.Animals[i].AnimalId, out _))
            {
                message = "存档动物 " + body.Animals[i].AnimalId + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }
        }

        for (int i = 0; i < body.Barn.Count; i++)
        {
            if (!_content.Crops.TryGetHandle(body.Barn[i].CropId, out _))
            {
                message = "存档库存 " + body.Barn[i].CropId + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }
        }

        for (int i = 0; i < (body.Items?.Count ?? 0); i++)
        {
            DevItemSave item = body.Items![i];
            if (!_content.Items.TryGetHandle(item.Id, out _))
            {
                message = "存档道具 " + item.Id + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }

            if (item.Units <= 0)
            {
                message = "存档道具 " + item.Id + " 的持有数不合法。";
                return SaveError.Malformed;
            }
        }

        for (int i = 0; i < body.Jobs.Count; i++)
        {
            if (!_content.FactoryRecipes.TryGetHandle(body.Jobs[i].RecipeId, out _))
            {
                message = "存档配方 " + body.Jobs[i].RecipeId + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }
        }

        for (int i = 0; i < body.Workers.Count; i++)
        {
            DevWorkerSave worker = body.Workers[i];
            if (worker.PlotX.HasValue != worker.PlotY.HasValue)
            {
                message = "存档工人作业地块坐标不完整。";
                return SaveError.Malformed;
            }

            if (worker.PlotX.HasValue && !_plotIdByCell.ContainsKey((worker.PlotX.Value, worker.PlotY!.Value)))
            {
                message = "存档工人作业地块不在当前地图里。";
                return SaveError.IncompatibleContent;
            }
        }

        if (body.Weather is not null
            && !_content.Weathers.TryGetHandle(body.Weather.WeatherId, out _))
        {
            message = "存档天气 " + body.Weather.WeatherId + " 不在当前内容表里。";
            return SaveError.IncompatibleContent;
        }

        for (int i = 0; i < body.Visitors.Count; i++)
        {
            string goods = body.Visitors[i].GoodsCropId;
            if (!string.IsNullOrEmpty(goods) && !_content.Crops.TryGetHandle(goods, out _))
            {
                message = "存档游客商品 " + goods + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }
        }

        for (int i = 0; i < body.Requests.Count; i++)
        {
            DevRequestSave request = body.Requests[i];
            if (!_content.Requests.TryGetHandle(request.Id, out _))
            {
                message = "存档委托 " + request.Id + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }

            if (request.Phase is < (int)RequestPhase.Hidden or > (int)RequestPhase.Expired)
            {
                message = "存档委托 " + request.Id + " 的阶段不合法。";
                return SaveError.Malformed;
            }

            for (int r = 0; r < request.Requirements.Count; r++)
            {
                DevRequestRequirementSave requirement = request.Requirements[r];
                if (!_content.Crops.TryGetHandle(requirement.CropId, out _)
                    || requirement.Delivered < 0)
                {
                    message = "存档委托需求 " + requirement.CropId + " 不合法。";
                    return SaveError.IncompatibleContent;
                }
            }
        }

        for (int i = 0; i < body.Skills.Count; i++)
        {
            DevSkillSave skill = body.Skills[i];
            if (!_content.Skills.TryGetHandle(skill.Id, out _))
            {
                message = "存档技能 " + skill.Id + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }
        }

        foreach (string licenseId in body.Licenses ?? new List<string>())
        {
            if (!_content.Licenses.TryGetHandle(licenseId, out _))
            {
                message = "存档执照 " + licenseId + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }
        }

        foreach (string researchId in body.Research ?? new List<string>())
        {
            if (!_content.Research.TryGetHandle(researchId, out _))
            {
                message = "存档研究 " + researchId + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }
        }

        for (int i = 0; i < (body.Bibles?.Count ?? 0); i++)
        {
            DevBibleSave bible = body.Bibles![i];
            if (!_content.Bibles.TryGetHandle(bible.Id, out _))
            {
                message = "存档图鉴 " + bible.Id + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }

            if (bible.Count < 0)
            {
                message = "存档图鉴 " + bible.Id + " 的次数不合法。";
                return SaveError.Malformed;
            }
        }

        if (body.SkillShop is not null
            && (body.SkillShop.RefreshCount < 0 || body.SkillShop.NextRefreshTick < 0))
        {
            message = "存档技能商店状态不合法。";
            return SaveError.Malformed;
        }

        int slotCount = Math.Max(1, _content.SkillShop.SlotCount);
        var seenSlots = new HashSet<int>();
        for (int i = 0; i < body.SkillOffers.Count; i++)
        {
            DevSkillOfferSave offer = body.SkillOffers[i];
            if (offer.Slot < 0 || offer.Slot >= slotCount || !seenSlots.Add(offer.Slot))
            {
                message = "存档技能货架槽位不合法。";
                return SaveError.Malformed;
            }

            if (!string.IsNullOrEmpty(offer.SkillId)
                && !_content.Skills.TryGetHandle(offer.SkillId, out _))
            {
                message = "存档技能货架 " + offer.SkillId + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }
        }

        // 旧档没有 Logs 字段时按空列表处理；有日志时句柄必须能在模板表里找到。
        for (int i = 0; i < (body.Logs?.Count ?? 0); i++)
        {
            DevLogSave log = body.Logs![i];
            if (!_content.EventLogs.Contains(log.LogHandle))
            {
                message = "存档日志句柄 " + log.LogHandle + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }
            if (log.Seq <= 0 || log.DayIndex < 0)
            {
                message = "存档日志序号不合法。";
                return SaveError.Malformed;
            }
        }

        return SaveError.None;
    }

    private void DestroyAll<T>() where T : struct, IComponent
    {
        IReadOnlyList<EntityId> entities = _world.EntitiesWith<T>();
        for (int i = 0; i < entities.Count; i++)
        {
            _world.Destroy(entities[i].Value);
        }
    }

    private static GridPoint[] ToPath(List<DevCellSave> cells)
    {
        var path = new GridPoint[cells.Count];
        for (int i = 0; i < cells.Count; i++)
        {
            path[i] = new GridPoint(cells[i].X, cells[i].Y);
        }

        return path;
    }

    private string CropIdOf(int handle) =>
        _content.Crops.Contains(handle) ? _content.Crops[handle].Id : "unknown";

    private string WeatherIdOf(int handle) =>
        _content.Weathers.Contains(handle) ? _content.Weathers[handle].Id : string.Empty;
}
