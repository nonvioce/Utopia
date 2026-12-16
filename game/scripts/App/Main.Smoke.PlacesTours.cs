using System;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 30 批 smoke：场所 / 投资。
    /// 由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs。
    /// </summary>
    private bool RunTownSmoke(ISimulation live, out string report)
    {
        // 前面的长链路可能花掉金币；这里补一笔，避免断言依赖运行顺序。
        live.Execute(new GrantGold(5000));
        int placeRows = _hud.PlaceRowCount;
        int investmentRows = _hud.InvestmentRowCount;
        _hud.OpenTown();
        bool townPanelOk = _hud.TownPanelOpen
            && placeRows == live.Content.Places.Count
            && investmentRows == live.Content.Investments.Count
            && placeRows == 3
            && investmentRows == 3;

        live.Content.Places.TryGet(
            "farmers_market",
            out PlaceDef? marketDef,
            out int marketHandle);
        live.Content.Investments.TryGet(
            "bakery_bond",
            out InvestmentDef? bakeryDef,
            out int bakeryHandle);
        bool townTextOk = marketDef is not null
            && bakeryDef is not null
            && _hud.PlaceRowText("farmers_market").Contains(
                marketDef.Name,
                StringComparison.Ordinal)
            && _hud.PlaceRowText("farmers_market").Contains(
                "建成任意 3 栋建筑",
                StringComparison.Ordinal)
            && _hud.PlaceRowText("farmers_market").Contains(
                marketDef.Cost + " 金",
                StringComparison.Ordinal)
            && _hud.InvestmentRowText("bakery_bond").Contains(
                bakeryDef.Name,
                StringComparison.Ordinal)
            && _hud.InvestmentRowText("bakery_bond").Contains(
                "月分红",
                StringComparison.Ordinal);

        bool marketConditionsMet = marketDef is not null
            && live.Rules.Unlocks.ArePlaceConditionsMet(marketHandle)
            && _hud.PlaceOpenEnabled("farmers_market");
        CommandResult observatoryBlocked = live.Validate(new OpenPlace("observatory"));
        bool placeConditionsOk = marketConditionsMet
            && observatoryBlocked.Error == CommandError.ConditionsNotMet
            && !_hud.PlaceOpenEnabled("observatory")
            && _hud.PlaceRowText("observatory").Contains(
                "未满足",
                StringComparison.Ordinal);

        long placeGoldBefore = GoldOf(live);
        int placeEvents = 0;
        int placeEventHandle = -1;
        void OnPlaceOpened(int placeHandle)
        {
            if (placeHandle == marketHandle)
            {
                placeEvents++;
                placeEventHandle = placeHandle;
            }
        }

        _simHost.PlaceOpened += OnPlaceOpened;
        _hud.PressPlaceOpen("farmers_market");
        _simHost.PlaceOpened -= OnPlaceOpened;
        bool placeOpenOk = marketDef is not null
            && placeEvents == 1
            && placeEventHandle == marketHandle
            && placeGoldBefore - GoldOf(live) == marketDef.Cost
            && live.Rules.Unlocks.IsPlaceOpened(marketHandle)
            && _hud.PlaceRowText("farmers_market").Contains(
                "已开放",
                StringComparison.Ordinal)
            && !_hud.PlaceOpenEnabled("farmers_market");
        bool placeAlreadyOk = live.Validate(new OpenPlace("farmers_market")).Error
            == CommandError.AlreadyOpened;

        var investmentEvents = new List<(int Handle, int Shares, long Cost)>();
        void OnInvestmentPurchased(int investmentHandle, int shares, long cost)
        {
            investmentEvents.Add((investmentHandle, shares, cost));
        }

        long investmentGoldBefore = GoldOf(live);
        _simHost.InvestmentPurchased += OnInvestmentPurchased;
        _hud.PressInvestmentBuy("bakery_bond");
        long investmentGoldAfter = GoldOf(live);
        long expectedFirstCost = bakeryDef is null ? 0 : bakeryDef.Cost;
        bool firstEventOk = investmentEvents.Count == 1
            && investmentEvents[0].Handle == bakeryHandle
            && investmentEvents[0].Shares == 1
            && investmentEvents[0].Cost == expectedFirstCost;
        bool investmentBuyOk = bakeryDef is not null
            && firstEventOk
            && investmentGoldBefore - investmentGoldAfter == expectedFirstCost
            && _hud.InvestmentRowText("bakery_bond").Contains(
                "份额 1",
                StringComparison.Ordinal)
            && _hud.InvestmentBuyEnabled("bakery_bond");

        long expectedSecondCost = bakeryDef is null
            ? 0
            : bakeryDef.Cost * (100L + bakeryDef.CostUpPercent) / 100L;
        bool secondCostOk = live.Rules.Economy.InvestmentCost(bakeryHandle)
            == expectedSecondCost;
        int firstEventCount = investmentEvents.Count;
        _hud.PressInvestmentBuy("bakery_bond");
        int secondEventCount = investmentEvents.Count - firstEventCount;
        _simHost.InvestmentPurchased -= OnInvestmentPurchased;
        int bakeryEventCount = 0;
        int investmentShares = 0;
        long investmentCost = 0;
        foreach ((int handle, int shares, long cost) in investmentEvents)
        {
            if (handle == bakeryHandle)
            {
                bakeryEventCount++;
                investmentShares = shares;
                investmentCost = cost;
            }
        }

        bool secondEventOk = secondEventCount == 1
            && investmentEvents[investmentEvents.Count - 1].Handle == bakeryHandle
            && investmentEvents[investmentEvents.Count - 1].Shares == 2
            && investmentEvents[investmentEvents.Count - 1].Cost == expectedSecondCost;
        bool investmentAddOk = bakeryDef is not null
            && secondEventOk
            && investmentGoldAfter - GoldOf(live) == expectedSecondCost
            && secondCostOk
            && _hud.InvestmentRowText("bakery_bond").Contains(
                "份额 2",
                StringComparison.Ordinal);

        live.Content.Investments.TryGet(
            "silo_fund",
            out InvestmentDef? siloDef,
            out int siloHandle);
        _hud.PressInvestmentBuy("silo_fund");
        bool investmentOnceOk = siloDef is not null
            && live.Validate(new PurchaseInvestment("silo_fund")).Error
                == CommandError.AlreadyInvested
            && !_hud.InvestmentBuyEnabled("silo_fund")
            && _hud.InvestmentRowText("silo_fund").Contains(
                "已满额",
                StringComparison.Ordinal);

        bool townSaveOk = false;
        if (_factory is not null && _content is not null)
        {
            SimulationLoadResult townLoaded = _factory.Load(
                _content,
                live.Save(),
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (townLoaded.IsSuccess && townLoaded.Simulation is not null)
            {
                int loadedBakeryShares = 0;
                int loadedSiloShares = 0;
                foreach (EntityId entity in townLoaded.Simulation.World
                    .EntitiesWith<InvestmentState>())
                {
                    InvestmentState state = townLoaded.Simulation.World.Get<InvestmentState>(entity);
                    if (state.InvestmentHandle == bakeryHandle)
                    {
                        loadedBakeryShares = state.ExecCount;
                    }
                    else if (state.InvestmentHandle == siloHandle)
                    {
                        loadedSiloShares = state.ExecCount;
                    }
                }

                townSaveOk = townLoaded.Simulation.Rules.Unlocks.IsPlaceOpened(marketHandle)
                    && townLoaded.Simulation.Rules.Unlocks.OpenedPlaceCount() == 1
                    && loadedBakeryShares == 2
                    && loadedSiloShares == 1;
            }
        }

        _hud.CloseTown();
        bool townAllOk = townPanelOk
            && townTextOk
            && placeConditionsOk
            && placeOpenOk
            && placeAlreadyOk
            && investmentBuyOk
            && investmentAddOk
            && investmentOnceOk
            && townSaveOk;

        report = "town: placeRows=" + placeRows + "/" + live.Content.Places.Count
            + " investmentRows=" + investmentRows + "/" + live.Content.Investments.Count
            + " panelOk=" + townPanelOk + " textOk=" + townTextOk
            + " conditionsOk=" + placeConditionsOk + "\n"
            + "place: id=farmers_market cost="
            + (marketDef is not null ? marketDef.Cost : -1)
            + " events=" + placeEvents
            + " gold=" + placeGoldBefore + "->" + (placeGoldBefore - (marketDef?.Cost ?? 0))
            + " opened=" + live.Rules.Unlocks.IsPlaceOpened(marketHandle)
            + " openOk=" + placeOpenOk + " alreadyOk=" + placeAlreadyOk
            + " blocked=" + observatoryBlocked.Error + "\n"
            + "invest: id=bakery_bond events=" + bakeryEventCount
            + " shares=" + investmentShares
            + " cost=" + investmentCost
            + " expectedSecond=" + expectedSecondCost
            + " costOk=" + secondCostOk
            + " goldDelta=@b75_town_gold_delta:" + investmentGoldAfter + "@"
            + " next=" + live.Rules.Economy.InvestmentCost(bakeryHandle)
            + " buyOk=" + investmentBuyOk
            + " addOk=" + investmentAddOk
            + " onceOk=" + investmentOnceOk
            + " saveOk=" + townSaveOk + " allOk=" + townAllOk + "\n";
        return townAllOk;
    }

    /// <summary>
    /// 第 31 批 smoke：观光。
    /// 由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs。
    /// </summary>
    private bool RunToursSmoke(ISimulation live, out string report)
    {
        // 前面的长链路可能花掉金币；这里补一笔，避免执行费断言依赖运行顺序。
        live.Execute(new GrantGold(5000));
        int tourRows = _hud.TourRowCount;
        _hud.OpenTours();
        bool tourPanelOk = _hud.ToursPanelOpen
            && tourRows == live.Content.Tours.Count
            && tourRows == 3;
        live.Content.Tours.TryGet("farm_walk", out TourDef? farmWalkDef, out int farmWalkHandle);
        live.Content.Tours.TryGet("barn_tasting", out TourDef? barnTourDef, out int barnTourHandle);
        live.Content.Tours.TryGet("starlight", out _, out int starlightHandle);
        bool tourInitialOk = farmWalkDef is not null
            && barnTourDef is not null
            && live.Rules.Tours.FoundCount() == 0
            && !_hud.TourActionEnabled("farm_walk")
            && _hud.TourDiscoverEnabled
            && _hud.TourRowText("farm_walk").Contains("未发现", StringComparison.Ordinal)
            && _hud.TourRowText("farm_walk").Contains("评分", StringComparison.Ordinal)
            && _hud.TourRowText("farm_walk").Contains("建筑 3 栋", StringComparison.Ordinal)
            && _hud.TourRowText("farm_walk").Contains(
                farmWalkDef.ExecCost + " 金",
                StringComparison.Ordinal)
            && _hud.TourRowText("starlight").Contains("仓库有 草莓", StringComparison.Ordinal);

        var discoveredTours = new List<int>();
        void OnTourDiscovered(int tourHandle)
        {
            discoveredTours.Add(tourHandle);
        }

        _simHost.TourDiscovered += OnTourDiscovered;
        _hud.PressTourDiscover();
        _simHost.TourDiscovered -= OnTourDiscovered;
        int foundTours = live.Rules.Tours.FoundCount();
        bool tourDiscoverOk = foundTours == 2
            && discoveredTours.Count == 2
            && discoveredTours.Contains(farmWalkHandle)
            && discoveredTours.Contains(barnTourHandle)
            && _hud.TourActionEnabled("farm_walk")
            && _hud.TourActionEnabled("barn_tasting")
            && !_hud.TourActionEnabled("starlight")
            && _hud.TourRowText("farm_walk").Contains("已发现", StringComparison.Ordinal)
            && _hud.TourRowText("starlight").Contains("未发现", StringComparison.Ordinal)
            && _hud.TourDiscoverEnabled;

        bool tourFailuresOk = live.Validate(new ExecuteTour("no_such_tour")).Error
                == CommandError.UnknownContent
            && live.Validate(new ExecuteTour("starlight")).Error == CommandError.TourNotFound;

        int farmScore = live.Rules.Tours.TourScore(farmWalkHandle);
        int farmTourEvents = 0;
        int farmEventScore = 0;
        long farmEventGold = 0;
        int farmEventResearch = 0;
        int farmEventItem = 0;
        int farmEventUnits = 0;
        void OnFarmTourExecuted(
            int tourHandle,
            int score,
            long gold,
            int research,
            int itemHandle,
            int itemUnits)
        {
            if (tourHandle != farmWalkHandle)
            {
                return;
            }

            farmTourEvents++;
            farmEventScore = score;
            farmEventGold = gold;
            farmEventResearch = research;
            farmEventItem = itemHandle;
            farmEventUnits = itemUnits;
        }

        long tourGoldBefore = GoldOf(live);
        _simHost.TourExecuted += OnFarmTourExecuted;
        _hud.PressTourExecute("farm_walk");
        _simHost.TourExecuted -= OnFarmTourExecuted;
        long tourGoldAfter = GoldOf(live);
        long farmGoldDelta = tourGoldAfter - tourGoldBefore;
        bool tourExecuteOk = farmWalkDef is not null
            && farmTourEvents == 1
            && farmEventScore == farmScore
            && farmScore > 0
            && farmEventResearch == 0
            && farmEventItem == -1
            && farmEventUnits == 0
            && farmGoldDelta == farmEventGold
            && farmGoldDelta >= farmWalkDef.MoneyMin - farmWalkDef.ExecCost
            && farmGoldDelta <= farmWalkDef.MoneyMax - farmWalkDef.ExecCost
            && live.Rules.Tours.FinishedCount() == 1
            && live.Rules.Tours.IsTourOnCooldown(farmWalkHandle)
            && !_hud.TourActionEnabled("farm_walk")
            && _hud.TourRowText("farm_walk").Contains("冷却中", StringComparison.Ordinal)
            && _hud.TourRowText("farm_walk").Contains(
                "最佳 " + farmScore,
                StringComparison.Ordinal)
            && live.Validate(new ExecuteTour("farm_walk")).Error
                == CommandError.TourOnCooldown;

        bool tourSaveOk = false;
        if (_factory is not null && _content is not null)
        {
            SimulationLoadResult tourLoaded = _factory.Load(
                _content,
                live.Save(),
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (tourLoaded.IsSuccess && tourLoaded.Simulation is not null)
            {
                TourPhase farmPhase = TourPhase.Unfound;
                int farmExec = 0;
                int farmBest = 0;
                int farmMonth = -1;
                foreach (EntityId entity in tourLoaded.Simulation.World.EntitiesWith<TourState>())
                {
                    TourState state = tourLoaded.Simulation.World.Get<TourState>(entity);
                    if (state.TourHandle == farmWalkHandle)
                    {
                        farmPhase = state.Phase;
                        farmExec = state.ExecNum;
                        farmBest = state.BestScore;
                        farmMonth = state.LastExecMonth;
                    }
                }

                tourSaveOk = farmPhase == TourPhase.Finished
                    && farmExec == 1
                    && farmBest == farmScore
                    && farmMonth >= 0
                    && tourLoaded.Simulation.Rules.Tours.FoundCount() == 2
                    && tourLoaded.Simulation.Rules.Tours.FinishedCount() == 1
                    && tourLoaded.Simulation.Rules.Tours.IsTourDiscovered(barnTourHandle)
                    && !tourLoaded.Simulation.Rules.Tours.IsTourDiscovered(starlightHandle)
                    && tourLoaded.Simulation.Rules.Tours.IsTourOnCooldown(farmWalkHandle);
            }
        }

        _hud.CloseTours();
        bool toursAllOk = tourPanelOk
            && tourInitialOk
            && tourDiscoverOk
            && tourFailuresOk
            && tourExecuteOk
            && tourSaveOk;

        report = "tours: rows=" + tourRows + "/" + live.Content.Tours.Count
            + " found=" + foundTours + " events=" + discoveredTours.Count
            + " panelOk=" + tourPanelOk + " initialOk=" + tourInitialOk
            + " discoverOk=" + tourDiscoverOk + " failuresOk=" + tourFailuresOk + "\n"
            + "tourExec: score=" + farmScore + "/" + farmEventScore
            + " goldDelta=" + farmGoldDelta + "/" + farmEventGold
            + " events=" + farmTourEvents
            + " cooldown=@b75_tour_cooldown@"
            + " executeOk=" + tourExecuteOk + " saveOk=" + tourSaveOk
            + " allOk=" + toursAllOk + "\n";
        return toursAllOk;
    }
}
