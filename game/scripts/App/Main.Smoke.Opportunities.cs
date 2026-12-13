using System;
using System.Text;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Rules;
using Funfun.Sim.State;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>四类限时机会的独立期望值（smoke 里按契约另算一遍，防止 HUD 口径漂移）。</summary>
    private readonly record struct OpportunityExpectation(
        int Delivery,
        int Contests,
        int Requests,
        int Stories)
    {
        public int Total => Delivery + Contests + Requests + Stories;
    }

    /// <summary>
    /// 第 49 批 smoke：顶栏限时机会红点。
    /// 在独立新档上按契约现算期望值，逐步清空订单 / 评鉴 / 剧情，
    /// 每一步都断言「徽标 == 独立期望」，最后归零并在新的一天恢复可见。
    /// </summary>
    private bool RunOpportunitiesSmoke(out string detail)
    {
        var log = new StringBuilder();
        if (_factory is null || _content is null)
        {
            detail = "opportunities: factoryUnavailable=True\n";
            return false;
        }

        // 前面的读档/槽位用例会替换 SimHost 实例；先记下当前活动实例，测完原样恢复。
        ISimulation live = _simHost.Simulation;
        ISimulation sim = _factory.CreateNew(
            _content,
            new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        bool ok = true;
        try
        {
            _simHost.Bind(sim);
            _hud.RefreshOpportunities();

            OpportunityExpectation initial = ComputeOpportunityExpectation(sim);
            bool initialCheck = CheckOpportunities("initial", sim, initial, log);
            // 新档四类机会都应存在：当天订单、评鉴全开、两条开局委托、丰收节剧情。
            bool initialOk = initial.Delivery == 1
                && initial.Contests > 0
                && initial.Requests > 0
                && initial.Stories > 0;
            log.Append("initialOk=").Append(initialOk).Append("; ");
            ok &= initialCheck && initialOk;
            int expectedAfterDelivery;
            int expectedAfterContest;
            int expectedAfterStory;

            // —— 准备：清委托、种草莓、攒鸡蛋，保留「订单 + 评鉴 + 剧情」三项用于逐步断言 ——
            ok &= ClearRequests(sim, log);
            ok &= PrepareStrawberries(sim, log);
            ok &= PrepareEggs(sim, log);
            ok &= KeepOnlyFestivalStory(sim, log);
            RefreshAndDrain(sim);

            OpportunityExpectation setup = ComputeOpportunityExpectation(sim);
            bool setupCheck = CheckOpportunities("setup", sim, setup, log);
            bool setupOk = setup.Delivery == 1 && setup.Stories == 1 && setup.Requests == 0
                && setup.Contests > 0;
            log.Append("setupOk=").Append(setupOk).Append("; ");
            ok &= setupCheck && setupOk;

            // —— 1) 交付当天订单：总数 -1，菜单文案同步 ——
            int beforeDelivery = setup.Total;
            bool delivered = _simHost.TryFulfillDelivery();
            _hud.RefreshOpportunities();
            OpportunityExpectation afterDelivery = ComputeOpportunityExpectation(sim);
            expectedAfterDelivery = beforeDelivery - 1;
            bool deliveryCheck = CheckOpportunities("delivered", sim, afterDelivery, log);
            bool deliveryOk = delivered
                && afterDelivery.Delivery == 0
                && afterDelivery.Total == expectedAfterDelivery;
            log.Append("deliveryOk=").Append(deliveryOk).Append("; ");
            ok &= deliveryOk && deliveryCheck;

            // —— 2) 报名并提交一场评鉴：每提交一场总数 -1 ——
            int contestsCleared = 0;
            for (int handle = 0; handle < sim.Content.Contests.Count; handle++)
            {
                ContestDef contest = sim.Content.Contests[handle];
                IContestRules rules = sim.Rules.Contests;
                bool judged = rules.IsJudged(handle);
                bool entered = rules.IsEntered(handle);
                bool open = rules.IsOpen(handle);
                if (judged || (!open && !entered))
                {
                    continue;
                }

                OpportunityExpectation beforeContest = ComputeOpportunityExpectation(sim);
                if (!entered)
                {
                    ok &= _simHost.TryEnterContest(contest.Id);
                }

                bool submitted = _simHost.TrySubmitContest(contest.Id);
                _hud.RefreshOpportunities();
                OpportunityExpectation afterContest = ComputeOpportunityExpectation(sim);
                bool contestDeltaOk = afterContest.Contests == beforeContest.Contests - 1
                    && afterContest.Total == beforeContest.Total - 1;
                log.Append("contestTry ").Append(contest.Id)
                    .Append(" open=").Append(open)
                    .Append(" entered=").Append(entered)
                    .Append(" submitted=").Append(submitted)
                    .Append(" deltaOk=").Append(contestDeltaOk)
                    .Append(" before=").Append(beforeContest.Total)
                    .Append(" after=").Append(afterContest.Total)
                    .Append("; ");
                ok &= submitted && contestDeltaOk
                    && CheckOpportunities("contest:" + contest.Id, sim, afterContest, log);
                if (submitted)
                {
                    contestsCleared++;
                }
            }

            expectedAfterContest = ComputeOpportunityExpectation(sim).Total;
            bool contestsTotalOk = contestsCleared > 0
                && expectedAfterContest == expectedAfterDelivery - contestsCleared;
            log.Append("contestsCleared=").Append(contestsCleared)
                .Append(" expectedAfterContest=").Append(expectedAfterContest)
                .Append(" contestsTotalOk=").Append(contestsTotalOk).Append("; ");
            ok &= contestsTotalOk;

            // —— 3) 把已上架剧情全部选到 Resolved：总数 -1 ——
            int beforeStory = ComputeOpportunityExpectation(sim).Total;
            int storiesResolved = ResolveAllStories(sim);
            log.Append("storyResolved=").Append(storiesResolved)
                .Append(" before=").Append(beforeStory).Append("; ");
            _hud.RefreshOpportunities();
            OpportunityExpectation afterStory = ComputeOpportunityExpectation(sim);
            expectedAfterStory = beforeStory - storiesResolved;
            bool storyCheck = CheckOpportunities("story", sim, afterStory, log);
            bool storyOk = storiesResolved > 0
                && afterStory.Stories == 0
                && afterStory.Total == expectedAfterStory;
            log.Append("storyOk=").Append(storyOk).Append("; ");
            ok &= storyOk && storyCheck;

            // —— 三项全清：总数 0、菜单角标不可见、单类角标也全部隐藏 ——
            bool zero = _hud.OppTotal == 0
                && !_hud.OppMenuVisible
                && _hud.OppMenuText.Length == 0
                && !_hud.OppStoryVisible
                && !_hud.OppRequestVisible
                && !_hud.OppContestVisible;
            ok &= zero;
            log.Append("zero total=").Append(_hud.OppTotal)
                .Append(" menuVisible=").Append(_hud.OppMenuVisible)
                .Append(" ok=").Append(zero).Append("; ");

            // —— 再推一天生成新订单：徽标恢复可见，且仍等于独立期望 ——
            long dayBefore = sim.Calendar.DayIndex(sim.Tick);
            sim.Step(sim.Calendar.TicksPerDay);
            sim.DrainEvents();
            _hud.RefreshOpportunities();
            long dayAfter = sim.Calendar.DayIndex(sim.Tick);
            OpportunityExpectation nextDay = ComputeOpportunityExpectation(sim);
            bool nextDayCheck = CheckOpportunities("nextDay", sim, nextDay, log);
            bool regenerated = dayAfter == dayBefore + 1
                && nextDay.Delivery == 1
                && nextDay.Total > 0
                && _hud.OppMenuVisible;
            log.Append("day=").Append(dayBefore).Append("->").Append(dayAfter)
                .Append(" nextDayDelivery=").Append(nextDay.Delivery)
                .Append(" regenerated=").Append(regenerated).Append("; ");
            ok &= regenerated && nextDayCheck;
        }
        catch (Exception exception)
        {
            ok = false;
            log.Append("exception=").Append(exception.Message).Append("; ");
        }
        finally
        {
            // 恢复主实例：后续命令覆盖与报告仍要看原本的世界。
            _simHost.Bind(live);
            _hud.RefreshOpportunities();
            _hud.RefreshOrder();
            _hud.RefreshHarvestBadge();
        }

        bool restoreOk = CheckOpportunities("restored", live, ComputeOpportunityExpectation(live), log);
        ok &= restoreOk;
        detail = "opportunities: " + log.ToString().TrimEnd(' ')
            + " allOk=" + ok + "\n";
        return ok;
    }

    /// <summary>新档先接受两条可接委托并尽量交齐；交不齐的接单后也不再计入可接。</summary>
    private static bool ClearRequests(ISimulation sim, StringBuilder log)
    {
        bool ok = true;
        IContentTable<RequestDef> requests = sim.Content.Requests;
        for (int handle = 0; handle < requests.Count; handle++)
        {
            string id = requests[handle].Id;
            if (!sim.Validate(new AcceptRequest(id)).IsSuccess)
            {
                continue;
            }

            ok &= sim.Execute(new AcceptRequest(id)).IsSuccess;
            sim.DrainEvents();
            if (sim.Validate(new DeliverRequestAll(id)).IsSuccess)
            {
                ok &= sim.Execute(new DeliverRequestAll(id)).IsSuccess;
                sim.DrainEvents();
            }
        }

        log.Append("clearRequests ok=").Append(ok).Append("; ");
        return ok;
    }

    /// <summary>买草莓执照、在空地块种一株、推进到可收获并收下（至少 2 个单位）。</summary>
    private static bool PrepareStrawberries(ISimulation sim, StringBuilder log)
    {
        if (!sim.Content.Crops.TryGetHandle("strawberry", out _))
        {
            log.Append("strawberry missing; ");
            return false;
        }

        bool bought = sim.Execute(new PurchaseLicense("strawberry_license")).IsSuccess;
        sim.DrainEvents();
        EntityId plot = EntityId.None;
        foreach (EntityId entity in sim.World.EntitiesWith<Soil>())
        {
            if (!sim.World.Has<Crop>(entity))
            {
                plot = entity;
                break;
            }
        }

        bool planted = plot != EntityId.None
            && sim.Execute(new PlantCrop(plot, "strawberry")).IsSuccess;
        sim.DrainEvents();
        bool mature = false;
        for (int step = 0; planted && step < 24 && !mature; step++)
        {
            sim.Step(60);
            sim.DrainEvents();
            mature = sim.Validate(new HarvestPlot(plot)).IsSuccess;
        }

        bool harvested = mature && sim.Execute(new HarvestPlot(plot)).IsSuccess;
        sim.DrainEvents();
        bool enough = false;
        if (sim.Content.Crops.TryGetHandle("strawberry", out int berryHandle))
        {
            enough = sim.Rules.Inventory.CountUnits(berryHandle) >= 2;
        }

        bool ok = bought && planted && mature && harvested && enough;
        log.Append("strawberry buy=").Append(bought)
            .Append(" plant=").Append(planted)
            .Append(" mature=").Append(mature)
            .Append(" harvest=").Append(harvested)
            .Append(" ok=").Append(ok).Append("; ");
        return ok;
    }

    /// <summary>喂一次鸡（开局每只 1 个产出周期），推进一个产出周期攒鸡蛋。</summary>
    private static bool PrepareEggs(ISimulation sim, StringBuilder log)
    {
        bool fed = sim.Validate(new FeedAnimals("chicken")).IsSuccess
            && sim.Execute(new FeedAnimals("chicken")).IsSuccess;
        sim.DrainEvents();
        if (fed)
        {
            sim.Step(130);
            sim.DrainEvents();
        }

        bool enough = false;
        if (sim.Content.Crops.TryGetHandle("egg", out int eggHandle))
        {
            enough = sim.Rules.Inventory.CountUnits(eggHandle) >= 2;
        }

        bool ok = fed && enough;
        log.Append("eggs fed=").Append(fed).Append(" ok=").Append(ok).Append("; ");
        return ok;
    }

    /// <summary>只把非丰收节剧情选到结束，保留 festival_invite 供后面的剧情减 1 断言。</summary>
    private static bool KeepOnlyFestivalStory(ISimulation sim, StringBuilder log)
    {
        int resolved = 0;
        for (int guard = 0; guard < 16; guard++)
        {
            bool acted = false;
            foreach (EntityId entity in sim.World.EntitiesWith<StoryState>())
            {
                if (!sim.World.TryGet(entity, out StoryState story) || story.Resolved)
                {
                    continue;
                }

                if (!sim.Content.Stories.Contains(story.StoryHandle))
                {
                    continue;
                }

                string id = sim.Content.Stories[story.StoryHandle].Id;
                if (string.Equals(id, "festival_invite", StringComparison.Ordinal))
                {
                    continue;
                }

                for (int choice = 0; choice < 8; choice++)
                {
                    var command = new ChooseStory(id, choice);
                    if (!sim.Validate(command).IsSuccess)
                    {
                        continue;
                    }

                    if (sim.Execute(command).IsSuccess)
                    {
                        resolved++;
                        acted = true;
                    }

                    sim.DrainEvents();
                    break;
                }
            }

            if (!acted)
            {
                break;
            }
        }

        log.Append("keepFestival resolvedOthers=").Append(resolved).Append("; ");
        return true;
    }

    /// <summary>把当前所有未结束剧情逐个选项推到 Resolved，返回结束条数。</summary>
    private int ResolveAllStories(ISimulation sim)
    {
        int resolved = 0;
        for (int guard = 0; guard < 32; guard++)
        {
            bool acted = false;
            foreach (EntityId entity in sim.World.EntitiesWith<StoryState>())
            {
                if (!sim.World.TryGet(entity, out StoryState story) || story.Resolved)
                {
                    continue;
                }

                if (!sim.Content.Stories.Contains(story.StoryHandle))
                {
                    continue;
                }

                string id = sim.Content.Stories[story.StoryHandle].Id;
                bool resolvedHere = false;
                for (int choice = 0; choice < 8; choice++)
                {
                    if (!_simHost.CanChooseStory(id, choice))
                    {
                        continue;
                    }

                    if (_simHost.TryChooseStory(id, choice))
                    {
                        acted = true;
                    }

                    resolvedHere = true;
                    break;
                }

                if (resolvedHere && StoryResolved(sim, id))
                {
                    resolved++;
                }
            }

            if (!acted)
            {
                break;
            }
        }

        return resolved;
    }

    private static bool StoryResolved(ISimulation sim, string id)
    {
        if (!sim.Content.Stories.TryGetHandle(id, out int handle))
        {
            return false;
        }

        foreach (EntityId entity in sim.World.EntitiesWith<StoryState>())
        {
            if (sim.World.TryGet(entity, out StoryState story)
                && story.StoryHandle == handle)
            {
                return story.Resolved;
            }
        }

        return false;
    }

    private void RefreshAndDrain(ISimulation sim)
    {
        sim.DrainEvents();
        _hud.RefreshOpportunities();
    }

    /// <summary>同一口径独立算一遍：订单 / 评鉴 / 委托 / 剧情四项贡献相加。</summary>
    private static OpportunityExpectation ComputeOpportunityExpectation(ISimulation sim)
    {
        int delivery = sim.Validate(new FulfillDelivery()).IsSuccess ? 1 : 0;
        IContestRules contests = sim.Rules.Contests;
        int contestCount = 0;
        for (int handle = 0; handle < sim.Content.Contests.Count; handle++)
        {
            bool open = contests.IsOpen(handle);
            bool entered = contests.IsEntered(handle);
            bool judged = contests.IsJudged(handle);
            if ((open && !entered && !judged) || (entered && !judged))
            {
                contestCount++;
            }
        }

        int requestCount = 0;
        for (int handle = 0; handle < sim.Content.Requests.Count; handle++)
        {
            string id = sim.Content.Requests[handle].Id;
            if (sim.Validate(new AcceptRequest(id)).IsSuccess
                || sim.Validate(new DeliverRequestAll(id)).IsSuccess)
            {
                requestCount++;
            }
        }

        int storyCount = 0;
        foreach (EntityId entity in sim.World.EntitiesWith<StoryState>())
        {
            if (sim.World.TryGet(entity, out StoryState story) && !story.Resolved)
            {
                storyCount++;
            }
        }

        return new OpportunityExpectation(delivery, contestCount, requestCount, storyCount);
    }

    /// <summary>把 HUD 四个角标与独立期望逐项对齐；任何一项漂移都算失败。</summary>
    private bool CheckOpportunities(
        string stage,
        ISimulation sim,
        OpportunityExpectation expected,
        StringBuilder log)
    {
        string expectedMenu = expected.Total <= 0
            ? string.Empty
            : expected.Total > 9 ? "9+" : expected.Total.ToString();
        string expectedSingle = "!";
        bool ok = _hud.OppTotal == expected.Total
            && _hud.OppDeliveryCount == expected.Delivery
            && _hud.OppContestCount == expected.Contests
            && _hud.OppRequestCount == expected.Requests
            && _hud.OppStoryCount == expected.Stories
            && _hud.OppMenuVisible == (expected.Total > 0)
            && _hud.OppMenuText == expectedMenu
            && _hud.OppContestVisible == (expected.Contests > 0)
            && _hud.OppContestText == (expected.Contests > 0 ? expectedSingle : string.Empty)
            && _hud.OppRequestVisible == (expected.Requests > 0)
            && _hud.OppRequestText == (expected.Requests > 0 ? expectedSingle : string.Empty)
            && _hud.OppStoryVisible == (expected.Stories > 0)
            && _hud.OppStoryText == (expected.Stories > 0 ? expectedSingle : string.Empty);
        log.Append(stage)
            .Append("@").Append(sim.Tick)
            .Append(" hud=").Append(_hud.OppTotal)
            .Append("(d").Append(_hud.OppDeliveryCount)
            .Append(",c").Append(_hud.OppContestCount)
            .Append(",r").Append(_hud.OppRequestCount)
            .Append(",s").Append(_hud.OppStoryCount).Append(")")
            .Append(" exp=").Append(expected.Total)
            .Append("(").Append(expected.Delivery)
            .Append(',').Append(expected.Contests)
            .Append(',').Append(expected.Requests)
            .Append(',').Append(expected.Stories).Append(")")
            .Append(" menu=[").Append(_hud.OppMenuText).Append("]")
            .Append(" ok=").Append(ok).Append("; ");
        return ok;
    }
}
