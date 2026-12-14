using System;
using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Sim;
using Funfun.Game.UI;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 50 批 smoke：顶栏饥饿动物徽标与一键喂食。
    /// 开局推进到鸡第一次产出后徽标出现；点一次只走契约命令，鸡恢复产出且徽标计数下降；
    /// 同 tick 再点不重复扣饲料；玉米只够鸡不够牛时牛模板失败、红色提示、牛仍饥饿；
    /// FeedCycles == -1 不计入；存档往返后徽标计数保持一致。
    /// </summary>
    private bool RunFeedBadgeSmoke(out string detail)
    {
        if (_factory is null || _content is null)
        {
            detail = "feedBadge: factoryUnavailable\n";
            return false;
        }

        ISimulationFactory factory = _factory;
        IContent content = _content;
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        bool hasChicken = content.Animals.TryGet("chicken", out AnimalDef? chickenDef, out int chickenHandle)
            && chickenDef is not null;
        bool hasCow = content.Animals.TryGet("cow", out AnimalDef? cowDef, out int cowHandle)
            && cowDef is not null;
        if (!hasChicken || !hasCow)
        {
            detail = "feedBadge: missingDevAnimals chicken=" + hasChicken + " cow=" + hasCow + "\n";
            return false;
        }

        // —— 场景 A：开局推进到鸡第一次产出后（FeedCycles == 0）——
        ISimulation simA = factory.CreateNew(content, new NewGameOptions(now));
        ApplyLoadedSimulation(simA);
        int chickenTicks = Math.Max(1, chickenDef!.ProduceTicks);
        _simHost.StepTicks(chickenTicks + 10);
        _hud.RefreshFeedBadge();

        int expectedTypesA = ExpectedHungry(simA, out int expectedHeadsA, out int negativeA);
        int typeA = _world.HungryAnimalTypes().Count;
        int headsA = _world.HungryAnimalCount();
        int chickenBefore = FeedCyclesOf(simA, chickenHandle);
        string badgeTextA = _hud.FeedBadgeText;
        string badgeTipA = _hud.FeedBadgeTooltip;
        bool tooltipOk = badgeTipA == "待喂食 " + typeA + " 种 · 共 " + headsA + " 头饥饿动物"
            && badgeTipA.Contains("共 " + headsA + " 头饥饿动物", StringComparison.Ordinal);
        bool badgeA = _hud.FeedBadgeVisible
            && _hud.FeedBadgeInteractable
            && _hud.FeedBadgeTypeCount == typeA
            && _hud.FeedBadgeHeadCount == headsA
            && typeA >= 1
            && headsA >= 1
            && typeA == expectedTypesA
            && headsA == expectedHeadsA
            && negativeA == 0
            && chickenBefore == 0
            && badgeTextA == "喂" + typeA
            && tooltipOk;

        int cornA = StockOf(simA, "corn");
        _hud.ClearNotices();
        _hud.PressFeedBadge();
        ISimulation afterA = _simHost.Simulation;
        int chickenAfter = FeedCyclesOf(afterA, chickenHandle);
        int cornAfter = StockOf(afterA, "corn");
        int typeAfterA = _world.HungryAnimalTypes().Count;
        int headsAfterA = _world.HungryAnimalCount();
        string noticeA = _hud.CurrentNotice;
        string summaryA = "喂了 " + typeA + " 种 · " + headsA + " 头";
        bool feedA = chickenAfter > 0
            && cornAfter == cornA - chickenDef.FeedUnits * CountAnimalsOf(simA, chickenHandle)
            && typeAfterA < typeA
            && headsAfterA < headsA
            && _hud.FeedBadgeTypeCount == typeAfterA
            && _hud.FeedBadgeHeadCount == headsAfterA
            && _hud.HasNotice(summaryA);

        // 同一 tick 再点两次：徽标已隐藏/置灰，必须不重复扣饲料、不改计数。
        int cornRepeatBefore = StockOf(_simHost.Simulation, "corn");
        _hud.PressFeedBadge();
        _hud.PressFeedBadge();
        int cornRepeatAfter = StockOf(_simHost.Simulation, "corn");
        bool reentrantA = cornRepeatAfter == cornRepeatBefore
            && _world.HungryAnimalCount() == headsAfterA
            && _hud.FeedBadgeHeadCount == headsAfterA
            && !_hud.FeedBadgeVisible;

        // —— 场景 B：玉米只够鸡不够牛，牛模板失败但整批不中断 ——
        ISimulation simB = factory.CreateNew(content, new NewGameOptions(now));
        ApplyLoadedSimulation(simB);
        int cowTicks = Math.Max(1, cowDef!.ProduceTicks);
        _simHost.StepTicks(Math.Max(chickenTicks, cowTicks) + 10);
        _hud.RefreshFeedBadge();

        int chickenTotal = CountAnimalsOf(simB, chickenHandle);
        int chickenNeed = chickenDef.FeedUnits * chickenTotal;
        int cowNeed = cowDef.FeedUnits * CountAnimalsOf(simB, cowHandle);
        int cornB = StockOf(simB, "corn");
        int keepCorn = chickenNeed;
        bool partialConstructible = cornB >= keepCorn
            && keepCorn < cowNeed
            && cornB > keepCorn
            && simB.Execute(new SellCrop("corn", cornB - keepCorn)).IsSuccess;
        simB.DrainEvents();

        int expectedTypesB = ExpectedHungry(_simHost.Simulation, out int expectedHeadsB, out int negativeB);
        int typeB = _world.HungryAnimalTypes().Count;
        int headsB = _world.HungryAnimalCount();
        bool badgeB = partialConstructible
            && _hud.FeedBadgeVisible
            && _hud.FeedBadgeInteractable
            && typeB == expectedTypesB
            && headsB == expectedHeadsB
            && typeB >= 2
            && headsB > chickenTotal
            && StockOf(_simHost.Simulation, "corn") == keepCorn;

        _hud.ClearNotices();
        _hud.PressFeedBadge();
        ISimulation afterB = _simHost.Simulation;
        int typeAfterB = _world.HungryAnimalTypes().Count;
        int headsAfterB = _world.HungryAnimalCount();
        int cowCyclesAfter = FeedCyclesOf(afterB, cowHandle);
        int chickenCyclesAfterB = FeedCyclesOf(afterB, chickenHandle);
        IReadOnlyList<int> remainingTypes = _world.HungryAnimalTypes();
        string noticeB = _hud.CurrentNotice;
        ToastKind partialKind = _hud.CurrentNoticeKind;
        string summaryB = "喂了 1 种 · " + chickenTotal + " 头";
        bool partialOk = badgeB
            && chickenCyclesAfterB > 0
            && cowCyclesAfter == 0
            && remainingTypes.Count == 1
            && remainingTypes[0] == cowHandle
            && _hud.FeedBadgeVisible
            && _hud.FeedBadgeInteractable
            && _hud.FeedBadgeTypeCount == typeAfterB
            && _hud.FeedBadgeHeadCount == headsAfterB
            && typeAfterB == typeB - 1
            && headsB - headsAfterB == chickenTotal
            && negativeB == 0
            && partialKind == ToastKind.Failure
            && noticeB.Contains("饲料", StringComparison.Ordinal)
            && _hud.HasNotice(summaryB);

        // —— 存档往返：徽标类型数/头数/文案与读档前一致 ——
        int typeBeforeSave = _hud.FeedBadgeTypeCount;
        int headsBeforeSave = _hud.FeedBadgeHeadCount;
        string textBeforeSave = _hud.FeedBadgeText;
        string tipBeforeSave = _hud.FeedBadgeTooltip;
        string saved = _simHost.Simulation.Save();
        SimulationLoadResult loadedFeed = factory.Load(content, saved, now);
        bool saveOk = loadedFeed.IsSuccess && loadedFeed.Simulation is not null;
        if (saveOk)
        {
            ApplyLoadedSimulation(loadedFeed.Simulation!);
            _hud.RefreshFeedBadge();
            saveOk = _hud.FeedBadgeTypeCount == typeBeforeSave
                && _hud.FeedBadgeHeadCount == headsBeforeSave
                && _hud.FeedBadgeText == textBeforeSave
                && _hud.FeedBadgeTooltip == tipBeforeSave;
        }

        bool ok = badgeA && feedA && reentrantA && partialOk && saveOk;
        detail = "feedBadge: type=" + typeA + " heads=" + headsA
            + " expected=" + expectedTypesA + "/" + expectedHeadsA
            + " text=[" + badgeTextA + "] tooltip=[" + badgeTipA + "]"
            + " tooltipOk=" + tooltipOk
            + " badgeOk=" + badgeA
            + " chickenCycles=" + chickenBefore + "->" + chickenAfter
            + " corn=" + cornA + "->" + cornAfter
            + " afterType=" + typeAfterA + " afterHeads=" + headsAfterA
            + " summary=[" + noticeA + "]"
            + " repeatCorn=" + cornRepeatBefore + "->" + cornRepeatAfter
            + " reentrantOk=" + reentrantA + "\n"
            + "feedPartial: constructible=" + partialConstructible
            + " need=" + chickenNeed + "/" + cowNeed + " cornKeep=" + keepCorn
            + " types=" + typeB + "->" + typeAfterB
            + " heads=" + headsB + "->" + headsAfterB
            + " expected=" + expectedTypesB + "/" + expectedHeadsB
            + " chickenCycles=" + chickenCyclesAfterB + " cowCycles=" + cowCyclesAfter
            + " notice=[" + noticeB + "] kind=" + partialKind
            + " partialOk=" + partialOk
            + " saveOk=" + saveOk + " allOk=" + ok + "\n";
        return ok;
    }

    /// <summary>独立重算饥饿类型数/头数，用于交叉校验 WorldRoot 的只读方法；同时统计 -1 存栏。</summary>
    private static int ExpectedHungry(ISimulation sim, out int heads, out int negatives)
    {
        var types = new List<int>();
        heads = 0;
        negatives = 0;
        foreach (EntityId entity in sim.World.EntitiesWith<Animal>())
        {
            if (!sim.World.TryGet(entity, out Animal animal))
            {
                continue;
            }

            if (animal.FeedCycles < 0)
            {
                negatives++;
            }

            if (animal.AnimalHandle < 0 || !sim.Content.Animals.Contains(animal.AnimalHandle))
            {
                continue;
            }

            AnimalDef definition = sim.Content.Animals[animal.AnimalHandle];
            bool needsFeed = !string.IsNullOrEmpty(definition.FeedCrop) && definition.FeedUnits > 0;
            if (!needsFeed || animal.FeedCycles != 0)
            {
                continue;
            }

            heads++;
            if (!types.Contains(animal.AnimalHandle))
            {
                types.Add(animal.AnimalHandle);
            }
        }

        return types.Count;
    }

    /// <summary>取某模板所有存栏的最低 FeedCycles；全饿/全喂同一口径，避免只看单头。</summary>
    private static int FeedCyclesOf(ISimulation sim, int handle)
    {
        int cycles = int.MinValue;
        foreach (EntityId entity in sim.World.EntitiesWith<Animal>())
        {
            if (sim.World.TryGet(entity, out Animal animal) && animal.AnimalHandle == handle)
            {
                cycles = cycles == int.MinValue ? animal.FeedCycles : Math.Min(cycles, animal.FeedCycles);
            }
        }

        return cycles;
    }

    private static int CountAnimalsOf(ISimulation sim, int handle)
    {
        int count = 0;
        foreach (EntityId entity in sim.World.EntitiesWith<Animal>())
        {
            if (sim.World.TryGet(entity, out Animal animal) && animal.AnimalHandle == handle)
            {
                count++;
            }
        }

        return count;
    }

    private static int StockOf(ISimulation sim, string cropId)
    {
        return sim.Content.Crops.TryGetHandle(cropId, out int handle)
            ? sim.Rules.Inventory.CountUnits(handle)
            : 0;
    }
}
