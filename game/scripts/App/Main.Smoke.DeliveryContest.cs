using System;
using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 34 批 smoke：顾客订单。
    /// 由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs。
    /// </summary>
    private bool RunDeliverySmoke(ISimulation live, out string report)
    {
        // 第 34 批 smoke：顾客订单（由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs）。
        // 订单单例：新档第 0 天就有一张 Available 订单，顾客按日序号轮换。
        static DeliveryOrder ReadDeliveryOrder(ISimulation simulation) =>
            simulation.World.TryFirst<DeliveryOrder>(out EntityId entity)
                ? simulation.World.Get<DeliveryOrder>(entity)
                : default;

        int deliveryCustomerCount = live.Content.Customers.Count;
        live.Content.Customers.TryGet(
            "egg_breakfast",
            out CustomerDef? breakfastDef,
            out _);
        live.Content.Customers.TryGet(
            "milk_stand",
            out CustomerDef? milkStandDef,
            out _);
        bool deliveryContentOk = deliveryCustomerCount == 2
            && breakfastDef is not null
            && milkStandDef is not null
            && breakfastDef.Units > 0
            && milkStandDef.Units > 0;

        DeliveryOrder liveOrder = ReadDeliveryOrder(live);
        bool deliveryInitialOk = deliveryContentOk
            && liveOrder.Phase == DeliveryPhase.Available
            && liveOrder.CustomerHandle >= 0
            && liveOrder.CustomerHandle < deliveryCustomerCount
            && liveOrder.Required == live.Content.Customers[liveOrder.CustomerHandle].Units;
        CustomerDef? liveOrderCustomer = deliveryInitialOk
            ? live.Content.Customers[liveOrder.CustomerHandle]
            : null;
        int liveOrderCrop = -1;
        if (liveOrderCustomer is not null)
        {
            live.Content.Crops.TryGetHandle(liveOrderCustomer.Crop, out liveOrderCrop);
        }

        _hud.RefreshOrder();
        bool deliveryHudOk = deliveryInitialOk
            && liveOrderCustomer is not null
            && liveOrderCrop >= 0
            && _hud.OrderBarVisible
            && _hud.OrderText.Contains(liveOrderCustomer.Name, StringComparison.Ordinal)
            && _hud.OrderText.Contains(live.Content.Crops[liveOrderCrop].Name, StringComparison.Ordinal)
            && _hud.OrderText.Contains("×" + liveOrder.Required, StringComparison.Ordinal)
            && _hud.OrderText.Contains("单价", StringComparison.Ordinal)
            && _hud.OrderText.Contains("剩余", StringComparison.Ordinal)
            && _hud.OrderDeliverEnabled;

        long deliveryUnitPrice = liveOrderCrop >= 0
            ? live.Rules.Price.DeliveryPayout(liveOrder.CustomerHandle, liveOrderCrop, 1)
            : 0;
        long deliveryExpected = liveOrderCrop >= 0
            ? live.Rules.Price.DeliveryPayout(
                liveOrder.CustomerHandle,
                liveOrderCrop,
                liveOrder.Required)
            : 0;
        long deliveryGoldBefore = GoldOf(live);
        int deliveryStockBefore = liveOrderCrop >= 0
            ? live.Rules.Inventory.CountUnits(liveOrderCrop)
            : 0;
        int deliveryEvents = 0;
        int deliveryEventCustomer = -1;
        int deliveryEventCrop = -1;
        int deliveryEventUnits = 0;
        long deliveryEventGold = 0;
        void OnDeliveryFulfilled(int customerHandle, int cropHandle, int units, long gold)
        {
            deliveryEvents++;
            deliveryEventCustomer = customerHandle;
            deliveryEventCrop = cropHandle;
            deliveryEventUnits = units;
            deliveryEventGold = gold;
        }

        _simHost.DeliveryOrderFulfilled += OnDeliveryFulfilled;
        _hud.PressOrderDeliver();
        _simHost.DeliveryOrderFulfilled -= OnDeliveryFulfilled;
        long deliveryGoldAfter = GoldOf(live);
        int deliveryStockAfter = liveOrderCrop >= 0
            ? live.Rules.Inventory.CountUnits(liveOrderCrop)
            : 0;
        DeliveryOrder liveOrderAfter = ReadDeliveryOrder(live);
        bool deliveryFulfillOk = deliveryInitialOk
            && deliveryEvents == 1
            && deliveryEventCustomer == liveOrder.CustomerHandle
            && deliveryEventCrop == liveOrderCrop
            && deliveryEventUnits == liveOrder.Required
            && deliveryEventGold == deliveryExpected
            && deliveryGoldAfter - deliveryGoldBefore == deliveryExpected
            && deliveryStockBefore - deliveryStockAfter == liveOrder.Required
            && liveOrderAfter.Phase == DeliveryPhase.Fulfilled
            && liveOrderAfter.PaidGold == deliveryExpected
            && !_hud.OrderBarVisible;
        bool deliveryAgainOk = live.Validate(new FulfillDelivery()).Error
            == CommandError.OrderAlreadyFulfilled;

        bool deliverySaveOk = false;
        if (_factory is not null && _content is not null)
        {
            SimulationLoadResult deliveryLoaded = _factory.Load(
                _content,
                live.Save(),
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (deliveryLoaded.IsSuccess && deliveryLoaded.Simulation is not null)
            {
                DeliveryOrder loadedOrder = ReadDeliveryOrder(deliveryLoaded.Simulation);
                deliverySaveOk = loadedOrder.Phase == DeliveryPhase.Fulfilled
                    && loadedOrder.CustomerHandle == liveOrder.CustomerHandle
                    && loadedOrder.Required == liveOrder.Required
                    && loadedOrder.PaidGold == deliveryExpected;
            }
        }

        bool deliveryCreateOk = false;
        bool deliveryExpireOk = false;
        bool deliveryShortOk = false;
        bool deliveryNoOrderOk = false;
        if (_factory is not null && _content is not null)
        {
            ISimulation orderSim = _factory.CreateNew(
                _content,
                new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
            DeliveryOrder firstOrder = ReadDeliveryOrder(orderSim);
            bool firstAvailable = firstOrder.Phase == DeliveryPhase.Available
                && firstOrder.DayIndex == 0;
            orderSim.DrainEvents();
            long toNextDay = orderSim.Calendar.TicksPerDay
                - orderSim.Tick % orderSim.Calendar.TicksPerDay;
            orderSim.Step((int)toNextDay);
            int createdEvents = 0;
            int expiredEvents = 0;
            IReadOnlyList<ISimEvent> orderEvents = orderSim.DrainEvents();
            for (int i = 0; i < orderEvents.Count; i++)
            {
                if (orderEvents[i] is Funfun.Sim.Events.DeliveryOrderCreated)
                {
                    createdEvents++;
                }
                else if (orderEvents[i] is Funfun.Sim.Events.DeliveryOrderExpired)
                {
                    expiredEvents++;
                }
            }

            DeliveryOrder secondOrder = ReadDeliveryOrder(orderSim);
            deliveryCreateOk = firstAvailable
                && createdEvents == 1
                && secondOrder.Phase == DeliveryPhase.Available
                && secondOrder.DayIndex == 1
                && secondOrder.CustomerHandle >= 0
                && secondOrder.CustomerHandle < deliveryCustomerCount;
            deliveryExpireOk = expiredEvents == 1
                && secondOrder.CustomerHandle != firstOrder.CustomerHandle;

            if (deliveryCreateOk)
            {
                CustomerDef secondCustomer = orderSim.Content.Customers[secondOrder.CustomerHandle];
                if (orderSim.Content.Crops.TryGetHandle(secondCustomer.Crop, out int secondCrop))
                {
                    int secondStock = orderSim.Rules.Inventory.CountUnits(secondCrop);
                    if (secondStock > 0)
                    {
                        orderSim.Execute(new SellCrop(secondCustomer.Crop, secondStock));
                    }

                    CommandResult shortOrder = orderSim.Validate(new FulfillDelivery());
                    deliveryShortOk = shortOrder.Error == CommandError.NotEnoughStock
                        && shortOrder.Required == secondOrder.Required;
                }
            }

#if DEBUG
            // 旧档没有 Delivery 字段：读档恢复为 Phase=None，交付返回 NoActiveOrder。
            var noOrderBody = new Funfun.Game.DevSim.DevSaveBody
            {
                Tick = 135,
                Gold = 500,
            };
            SimulationLoadResult noOrder = _factory.Load(
                _content,
                Funfun.Game.DevSim.DevSaveCodec.Write(noOrderBody),
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            deliveryNoOrderOk = noOrder.IsSuccess
                && noOrder.Simulation is not null
                && noOrder.Simulation.Validate(new FulfillDelivery()).Error
                    == CommandError.NoActiveOrder;
#else
            deliveryNoOrderOk = true;
#endif
        }

        bool deliveryAllOk = deliveryContentOk
            && deliveryInitialOk
            && deliveryHudOk
            && deliveryFulfillOk
            && deliveryAgainOk
            && deliverySaveOk
            && deliveryCreateOk
            && deliveryExpireOk
            && deliveryShortOk
            && deliveryNoOrderOk;

        report = "delivery: customers=" + deliveryCustomerCount
            + " order=" + (liveOrderCustomer?.Name ?? "-")
            + " crop=" + (liveOrderCrop >= 0 ? live.Content.Crops[liveOrderCrop].Name : "-")
            + " units=" + liveOrder.Required
            + " unitPrice=" + deliveryUnitPrice
            + " expected=" + deliveryExpected
            + " initialOk=" + deliveryInitialOk + " hudOk=" + deliveryHudOk + "\n"
            + "deliveryFulfill: events=" + deliveryEvents
            + " gold=" + deliveryGoldBefore + "->" + deliveryGoldAfter
            + " stock=" + deliveryStockBefore + "->" + deliveryStockAfter
            + " phase=" + liveOrderAfter.Phase
            + " paid=" + liveOrderAfter.PaidGold
            + " fulfillOk=" + deliveryFulfillOk + " againOk=" + deliveryAgainOk
            + " saveOk=" + deliverySaveOk + "\n"
            + "deliveryCycle: createOk=" + deliveryCreateOk
            + " expireOk=" + deliveryExpireOk
            + " shortOk=" + deliveryShortOk
            + " noOrderOk=" + deliveryNoOrderOk
            + " allOk=" + deliveryAllOk + "\n";
        return deliveryAllOk;
    }

    /// <summary>
    /// 第 32 批 smoke：评鉴。
    /// 由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs。
    /// </summary>
    private bool RunContestSmoke(ISimulation live, out string report)
    {
        // 第 32 批 smoke：评鉴（由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs）。
        // 鸡蛋开局 4 枚（品质 2），动物会继续产蛋；两场蛋类评鉴各取 2 枚。
        int contestRows = _hud.ContestRowCount;
        _hud.OpenContests();
        bool contestPanelOk = _hud.ContestsPanelOpen
            && contestRows == live.Content.Contests.Count
            && contestRows == 3;
        live.Content.Contests.TryGet("egg_show", out ContestDef? eggShowDef, out int eggShowHandle);
        live.Content.Contests.TryGet("egg_expo", out ContestDef? eggExpoDef, out int eggExpoHandle);
        live.Content.Contests.TryGet("berry_show", out ContestDef? berryDef, out int berryShowHandle);
        live.Content.Crops.TryGetHandle("egg", out int eggHandle);
        bool contestInitialOk = eggShowDef is not null
            && eggExpoDef is not null
            && berryDef is not null
            && live.Rules.Contests.IsOpen(eggShowHandle)
            && !live.Rules.Contests.IsEntered(eggShowHandle)
            && !live.Rules.Contests.IsJudged(eggShowHandle)
            && _hud.ContestEnterEnabled("egg_show")
            && !_hud.ContestSubmitEnabled("egg_show")
            && _hud.ContestRowText("egg_show").Contains("鸡蛋×2", StringComparison.Ordinal)
            && _hud.ContestRowText("egg_show").Contains("头名 220 金", StringComparison.Ordinal)
            && _hud.ContestRowText("egg_show").Contains("开放", StringComparison.Ordinal)
            && _hud.ContestRowText("berry_show").Contains("草莓×2", StringComparison.Ordinal);

        bool contestFailuresOk = live.Validate(new EnterContest("no_such_contest")).Error
                == CommandError.UnknownContent
            && live.Validate(new SubmitContest("egg_show")).Error == CommandError.NotEntered;

        int eggEnterEvents = 0;
        long eggEnterFee = 0;
        void OnEggEntered(int contestHandle, long fee)
        {
            if (contestHandle == eggShowHandle)
            {
                eggEnterEvents++;
                eggEnterFee = fee;
            }
        }

        long contestGoldBeforeEnter = GoldOf(live);
        _simHost.ContestEntered += OnEggEntered;
        _hud.PressContestEnter("egg_show");
        _simHost.ContestEntered -= OnEggEntered;
        long contestGoldAfterEnter = GoldOf(live);
        bool contestEnterOk = eggShowDef is not null
            && eggEnterEvents == 1
            && eggEnterFee == eggShowDef.EntryFee
            && contestGoldBeforeEnter - contestGoldAfterEnter == eggShowDef.EntryFee
            && live.Rules.Contests.IsEntered(eggShowHandle)
            && !live.Rules.Contests.IsJudged(eggShowHandle)
            && _hud.ContestSubmitEnabled("egg_show")
            && _hud.ContestRowText("egg_show").Contains("已报名", StringComparison.Ordinal)
            && live.Validate(new EnterContest("egg_show")).Error == CommandError.ContestNotOpen;

        int eggJudgeEvents = 0;
        int eggJudgeScore = 0;
        int eggJudgeQuality = -1;
        int eggJudgeRank = 0;
        long eggJudgePrize = 0;
        int eggJudgeRivals = 0;
        bool eggJudgeWon = false;
        void OnEggJudged(
            int contestHandle,
            int score,
            int quality,
            int rank,
            long prizeGold,
            int rivalCount,
            bool won)
        {
            if (contestHandle != eggShowHandle)
            {
                return;
            }

            eggJudgeEvents++;
            eggJudgeScore = score;
            eggJudgeQuality = quality;
            eggJudgeRank = rank;
            eggJudgePrize = prizeGold;
            eggJudgeRivals = rivalCount;
            eggJudgeWon = won;
        }

        int eggStockBefore = live.Rules.Inventory.CountUnits(eggHandle);
        long contestGoldBeforeSubmit = GoldOf(live);
        _simHost.ContestJudged += OnEggJudged;
        _hud.PressContestSubmit("egg_show");
        _simHost.ContestJudged -= OnEggJudged;
        int eggStockAfter = live.Rules.Inventory.CountUnits(eggHandle);
        long contestGoldAfterSubmit = GoldOf(live);
        long monthIndex = live.Calendar.MonthIndex(live.Tick);
        bool contestSubmitOk = eggShowDef is not null
            && eggJudgeEvents == 1
            && eggJudgeScore > 0
            && eggJudgeQuality == 2
            && eggJudgeRank == 1
            && eggJudgeRivals == eggShowDef.RivalCount
            && eggJudgePrize == eggShowDef.PrizeGold
            && eggJudgeWon
            && eggStockAfter == eggStockBefore - eggShowDef.RequiredUnits
            && contestGoldAfterSubmit - contestGoldBeforeSubmit == eggJudgePrize
            && live.Rules.Contests.IsJudged(eggShowHandle)
            && !_hud.ContestSubmitEnabled("egg_show")
            && !_hud.ContestEnterEnabled("egg_show")
            && _hud.ContestRowText("egg_show").Contains("已评", StringComparison.Ordinal)
            && _hud.ContestRowText("egg_show").Contains(
                "得分 " + eggJudgeScore,
                StringComparison.Ordinal)
            && _hud.ContestRowText("egg_show").Contains("名次 1/3", StringComparison.Ordinal)
            && _hud.ContestRowText("egg_show").Contains("奖金 220 金", StringComparison.Ordinal)
            && live.Validate(new SubmitContest("egg_show")).Error == CommandError.AlreadyJudged
            && live.Rules.Contests.RankOf(eggShowHandle, (int)monthIndex, eggJudgeScore)
                == eggJudgeRank
            && live.Rules.Contests.RivalScore(eggShowHandle, (int)monthIndex, 0) < eggJudgeScore;

        // 第二场：对手底分远高于玩家，名次 > 1 且无奖金；用来锁住 1..N 的 N 侧。
        int expoJudgeEvents = 0;
        int expoJudgeRank = 0;
        long expoJudgePrize = -1;
        int expoJudgeRivals = 0;
        bool expoJudgeWon = true;
        void OnExpoJudged(
            int contestHandle,
            int score,
            int quality,
            int rank,
            long prizeGold,
            int rivalCount,
            bool won)
        {
            if (contestHandle != eggExpoHandle)
            {
                return;
            }

            expoJudgeEvents++;
            expoJudgeRank = rank;
            expoJudgePrize = prizeGold;
            expoJudgeRivals = rivalCount;
            expoJudgeWon = won;
        }

        int expoStockBefore = live.Rules.Inventory.CountUnits(eggHandle);
        _simHost.ContestJudged += OnExpoJudged;
        _hud.PressContestEnter("egg_expo");
        _hud.PressContestSubmit("egg_expo");
        _simHost.ContestJudged -= OnExpoJudged;
        int expoStockAfter = live.Rules.Inventory.CountUnits(eggHandle);
        bool contestLoseOk = eggExpoDef is not null
            && expoJudgeEvents == 1
            && expoJudgeRank >= 2
            && expoJudgeRank <= expoJudgeRivals + 1
            && expoJudgeRank == 4
            && expoJudgePrize == 0
            && !expoJudgeWon
            && expoStockAfter == expoStockBefore - eggExpoDef.RequiredUnits
            && _hud.ContestRowText("egg_expo").Contains("名次 4/4", StringComparison.Ordinal)
            && _hud.ContestRowText("egg_expo").Contains("奖金 0 金", StringComparison.Ordinal);

        // 第三场：草莓库存 0，报名后可提交按钮仍禁用，Validate 明确返回缺口。
        live.Content.Crops.TryGetHandle("strawberry", out int berryCropHandle);
        int berryStock = live.Rules.Inventory.CountUnits(berryCropHandle);
        _hud.PressContestEnter("berry_show");
        CommandResult berrySubmit = live.Validate(new SubmitContest("berry_show"));
        bool contestProduceOk = berryDef is not null
            && live.Rules.Contests.IsEntered(berryShowHandle)
            && !_hud.ContestSubmitEnabled("berry_show")
            && _hud.ContestRowText("berry_show").Contains("已报名", StringComparison.Ordinal)
            && berrySubmit.Error == CommandError.NotEnoughProduce
            && berrySubmit.Required == berryDef.RequiredUnits - berryStock
            && berryStock == 0;

        bool contestSaveOk = false;
        if (_factory is not null && _content is not null)
        {
            SimulationLoadResult contestLoaded = _factory.Load(
                _content,
                live.Save(),
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (contestLoaded.IsSuccess && contestLoaded.Simulation is not null)
            {
                ISimulation loaded = contestLoaded.Simulation;
                ContestState eggLoaded = default;
                ContestState expoLoaded = default;
                ContestState berryLoaded = default;
                foreach (EntityId entity in loaded.World.EntitiesWith<ContestState>())
                {
                    ContestState state = loaded.World.Get<ContestState>(entity);
                    if (state.ContestHandle == eggShowHandle)
                    {
                        eggLoaded = state;
                    }
                    else if (state.ContestHandle == eggExpoHandle)
                    {
                        expoLoaded = state;
                    }
                    else if (state.ContestHandle == berryShowHandle)
                    {
                        berryLoaded = state;
                    }
                }

                contestSaveOk = eggLoaded.Phase == ContestPhase.Judged
                    && eggLoaded.Score == eggJudgeScore
                    && eggLoaded.Rank == 1
                    && eggLoaded.PrizeGold == eggJudgePrize
                    && eggLoaded.Won
                    && expoLoaded.Phase == ContestPhase.Judged
                    && expoLoaded.Rank == 4
                    && expoLoaded.PrizeGold == 0
                    && !expoLoaded.Won
                    && berryLoaded.Phase == ContestPhase.Entered
                    && loaded.Rules.Contests.IsJudged(eggShowHandle)
                    && loaded.Rules.Contests.IsEntered(berryShowHandle)
                    && loaded.Rules.Price.ContestBonus(eggHandle) == 3
                    && loaded.Rules.Contests.CropPopularBonus(eggHandle) == 3;
            }
        }

        bool contestMonthOk = false;
        if (_factory is not null && _content is not null)
        {
            ISimulation monthSim = _factory.CreateNew(
                _content,
                new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
            monthSim.Execute(new EnterContest("egg_show"));
            monthSim.Execute(new SubmitContest("egg_show"));
            monthSim.DrainEvents();
            long toNextMonth = monthSim.Calendar.TicksPerMonth
                - monthSim.Tick % monthSim.Calendar.TicksPerMonth;
            monthSim.Step((int)toNextMonth);
            bool openedEgg = false;
            int openedCount = 0;
            IReadOnlyList<ISimEvent> monthEvents = monthSim.DrainEvents();
            for (int i = 0; i < monthEvents.Count; i++)
            {
                if (monthEvents[i] is Funfun.Sim.Events.ContestOpened opened)
                {
                    openedCount++;
                    openedEgg |= opened.ContestHandle == eggShowHandle;
                }
            }

            ContestState monthEgg = default;
            foreach (EntityId entity in monthSim.World.EntitiesWith<ContestState>())
            {
                ContestState state = monthSim.World.Get<ContestState>(entity);
                if (state.ContestHandle == eggShowHandle)
                {
                    monthEgg = state;
                }
            }

            contestMonthOk = openedEgg
                && openedCount == _content.Contests.Count
                && monthEgg.Phase == ContestPhase.Open
                && monthEgg.Score == 0
                && monthEgg.Rank == 0
                && monthEgg.PrizeGold == 0
                && monthEgg.Won
                && monthSim.Rules.Contests.IsOpen(eggShowHandle)
                && !monthSim.Rules.Contests.IsJudged(eggShowHandle);
        }

        _hud.CloseContests();
        bool contestsAllOk = contestPanelOk
            && contestInitialOk
            && contestFailuresOk
            && contestEnterOk
            && contestSubmitOk
            && contestLoseOk
            && contestProduceOk
            && contestSaveOk
            && contestMonthOk;

        report = "contests: rows=" + contestRows + "/" + live.Content.Contests.Count
            + " panelOk=" + contestPanelOk + " initialOk=" + contestInitialOk
            + " failuresOk=" + contestFailuresOk + " enterOk=" + contestEnterOk + "\n"
            + "contestSubmit: score=" + eggJudgeScore + " quality=" + eggJudgeQuality
            + " rank=" + eggJudgeRank + "/" + (eggJudgeRivals + 1)
            + " prize=" + eggJudgePrize + " events=" + eggJudgeEvents
            + " stock=" + eggStockBefore + "->" + eggStockAfter
            + " submitOk=" + contestSubmitOk + "\n"
            + "contestLose: rank=" + expoJudgeRank + "/" + (expoJudgeRivals + 1)
            + " prize=" + expoJudgePrize + " won=" + expoJudgeWon
            + " loseOk=" + contestLoseOk + "\n"
            + "contestProduce: berryEntered=@b76_contest_berry_entered@"
            + " error=" + berrySubmit.Error + " required=" + berrySubmit.Required
            + " produceOk=" + contestProduceOk
            + " saveOk=" + contestSaveOk + " monthOk=" + contestMonthOk
            + " allOk=" + contestsAllOk + "\n";
        return contestsAllOk;
    }
}
