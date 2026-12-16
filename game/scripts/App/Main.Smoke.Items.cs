using System;
using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Sim;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 17 / 18 批 smoke：道具商店与单地块使用。
    /// 由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs。
    /// </summary>
    private bool RunItemsSmoke(out string report)
    {
        // 第 17 / 18 批 smoke：道具商店与单地块使用（由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs）。
        // 前面的读档断言已经把 _simHost 换成新实例；这里统一走当前活动实例，
        // 保证命令、事件与 HUD 面板看到的是同一个世界。
        ISimulation itemSim = _simHost.Simulation;
        int itemCount = itemSim.Content.Items.Count;
        bool itemContentOk = itemCount == 6;
        int itemKindMask = 0;
        bool itemDefsOk = true;
        for (int i = 0; i < itemCount; i++)
        {
            ItemDef item = itemSim.Content.Items[i];
            itemKindMask |= 1 << (int)item.Kind;
            itemDefsOk &= !string.IsNullOrEmpty(item.Id)
                && !string.IsNullOrEmpty(item.Name)
                && !string.IsNullOrEmpty(item.Description)
                && item.Price > 0
                && item.HaveMax >= 0;
        }

        bool itemKindsOk = itemKindMask == 0b1111;
        bool itemInitialOk = false;
        int wateringHandle = -1;
        int fertilizerHandle = -1;
        int priceTagHandle = -1;
        int growSprayHandle = -1;
        int compostHandle = -1;
        bool itemHandlesOk = itemSim.Content.Items.TryGetHandle("watering_can", out wateringHandle)
            && itemSim.Content.Items.TryGetHandle("fertilizer", out fertilizerHandle)
            && itemSim.Content.Items.TryGetHandle("price_tag", out priceTagHandle)
            && itemSim.Content.Items.TryGetHandle("grow_spray", out growSprayHandle)
            && itemSim.Content.Items.TryGetHandle("compost", out compostHandle);
        if (itemHandlesOk)
        {
            itemInitialOk = itemSim.Rules.Inventory.CountItems(wateringHandle) == 2
                && itemSim.Rules.Inventory.CountItems(fertilizerHandle) == 1
                && itemSim.Rules.Inventory.CountItems(priceTagHandle) == 0;
        }

        // 金币先补足，避免前面批次的花费影响本组断言；不参与任何规则计算。
        long itemGold = GoldOf(itemSim);
        if (itemGold < 500)
        {
            itemSim.Execute(new GrantGold(500 - itemGold));
        }

        int fertilizerBefore = itemHandlesOk ? itemSim.Rules.Inventory.CountItems(fertilizerHandle) : -1;
        int itemBoughtEvents = 0;
        int itemBoughtUnits = -1;
        SimHost.ItemBoughtEventHandler onItemBought = (handle, units) =>
        {
            if (handle == fertilizerHandle)
            {
                itemBoughtEvents++;
                itemBoughtUnits = units;
            }
        };
        _simHost.ItemBought += onItemBought;
        CommandResult itemBuyResult = itemSim.Execute(new BuyItem("fertilizer"));
        _simHost.StepTicks(0);
        _simHost.ItemBought -= onItemBought;
        bool itemBuyOk = itemBuyResult.IsSuccess
            && itemBuyResult.GoldDelta == -60
            && itemBuyResult.Amount == fertilizerBefore + 1
            && itemBoughtEvents == 1
            && itemBoughtUnits == fertilizerBefore + 1;

        bool itemUnknownOk = itemSim.Validate(new BuyItem("no_such_item")).Error
            == CommandError.UnknownContent;

        // price_tag 上限 5：先发到 5，再买一件必须命中 ItemCapReached（Required=5）。
        CommandResult itemGrantResult = itemSim.Execute(new GrantItem("price_tag", 5));
        CommandResult itemCapResult = itemSim.Execute(new BuyItem("price_tag"));
        bool itemCapOk = itemGrantResult.IsSuccess
            && itemCapResult.Error == CommandError.ItemCapReached
            && itemCapResult.Required == 5;

        long goldBeforePoor = GoldOf(itemSim);
        if (goldBeforePoor > 29)
        {
            itemSim.Execute(new GrantGold(29 - goldBeforePoor));
        }

        bool itemPoorOk = itemSim.Validate(new BuyItem("watering_can")).Error
            == CommandError.InsufficientGold;

        // 独立新档清空全部作物，验证 NoCropInField 不消耗道具。
        bool noCropOk = false;
        bool noCropStockOk = false;
        if (_factory is not null && _content is not null && itemHandlesOk)
        {
            ISimulation emptyField = _factory.CreateNew(
                _content,
                new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
            emptyField.Step(650);
            foreach (EntityId entity in emptyField.World.EntitiesWith<Soil>())
            {
                if (emptyField.World.TryGet(entity, out Crop emptyCrop) && emptyCrop.Mature)
                {
                    emptyField.Execute(new HarvestPlot(entity));
                }
            }

            int emptyStock = emptyField.Rules.Inventory.CountItems(wateringHandle);
            CommandResult noCropResult = emptyField.Execute(new UseItem("watering_can"));
            noCropOk = noCropResult.Error == CommandError.NoCropInField;
            noCropStockOk = emptyField.Rules.Inventory.CountItems(wateringHandle) == emptyStock;
        }

        // 全田浇水：记录真实事件里的 Plot=None 与受影响地块数。
        bool itemWaterOk = false;
        if (itemHandlesOk)
        {
            int cropPlots = itemSim.World.Count<Crop>();
            int waterBefore = itemSim.Rules.Inventory.CountItems(wateringHandle);
            EntityId waterPlot = EntityId.None;
            foreach (EntityId entity in itemSim.World.EntitiesWith<Crop>())
            {
                waterPlot = entity;
                break;
            }

            CommandResult waterResult = itemSim.Execute(new UseItem("watering_can"));
            bool sawItemUsed = false;
            int usedAffected = -1;
            bool usedPlotNone = false;
            IReadOnlyList<ISimEvent> waterEvents = itemSim.DrainEvents();
            for (int i = 0; i < waterEvents.Count; i++)
            {
                if (waterEvents[i] is Funfun.Sim.Events.ItemUsed used
                    && used.ItemHandle == wateringHandle)
                {
                    sawItemUsed = true;
                    usedAffected = used.AffectedPlots;
                    usedPlotNone = used.Plot == EntityId.None;
                }
            }

            bool waterStateOk = waterPlot != EntityId.None
                && itemSim.World.TryGet(waterPlot, out Crop wateredCrop)
                && wateredCrop.WateredUntilTick > itemSim.Tick
                && wateredCrop.Water == itemSim.Content.Constants.WaterMax;
            itemWaterOk = waterResult.IsSuccess
                && waterResult.Amount == cropPlots
                && sawItemUsed
                && usedAffected == cropPlots
                && usedPlotNone
                && waterStateOk
                && itemSim.Rules.Inventory.CountItems(wateringHandle) == waterBefore - 1;
        }

        // 工量道具：新种一株（StageProgress=0），用堆肥后进度必须增加。
        bool itemWorkOk = false;
        bool itemWorkStockOk = false;
        bool itemOutOfStockOk = false;
        if (itemHandlesOk)
        {
            itemSim.Execute(new GrantItem("compost", 1));
            int workPlotValue = FindEmptyPlotValue(itemSim);
            bool workPlanted = workPlotValue != 0
                && itemSim.Execute(new PlantCrop(new EntityId(workPlotValue), "carrot")).IsSuccess;
            long progressBefore = 0;
            if (workPlanted && itemSim.World.TryGet(new EntityId(workPlotValue), out Crop workCrop))
            {
                progressBefore = workCrop.StageProgress;
            }

            int compostBefore = itemSim.Rules.Inventory.CountItems(compostHandle);
            CommandResult workResult = itemSim.Execute(new UseItem("compost"));
            itemSim.DrainEvents();
            bool progressGrew = workPlanted
                && itemSim.World.TryGet(new EntityId(workPlotValue), out Crop grownCrop)
                && grownCrop.StageProgress > progressBefore;
            itemWorkOk = workPlanted
                && workResult.IsSuccess
                && progressGrew;
            itemWorkStockOk = itemSim.Rules.Inventory.CountItems(compostHandle) == compostBefore - 1;
            itemOutOfStockOk = itemSim.Validate(new UseItem("grow_spray")).Error
                == CommandError.ItemOutOfStock;
        }

        // —— 第 18 批：单地块使用（真实命令；A/B 两块带作物地块，验证只动目标）——
        bool itemUseAtEmptyOk = false;
        bool itemUseAtBadTargetOk = false;
        bool itemWaterAtOk = false;
        bool itemWaterAtIsolatedOk = false;
        bool itemWorkAtOk = false;
        bool itemWorkAtIsolatedOk = false;
        bool itemOutOfStockAtOk = false;
        bool itemUseAtHudOk = false;
        string itemUseAtDetail = string.Empty;
        if (itemHandlesOk)
        {
            EntityId plotA = EntityId.None;
            EntityId plotB = EntityId.None;
            foreach (EntityId entity in itemSim.World.EntitiesWith<Crop>())
            {
                if (plotA.IsNone)
                {
                    plotA = entity;
                }
                else if (entity != plotA)
                {
                    plotB = entity;
                    break;
                }
            }

            EntityId emptyPlot = EntityId.None;
            foreach (EntityId entity in itemSim.World.EntitiesWith<Soil>())
            {
                if (!itemSim.World.Has<Crop>(entity))
                {
                    emptyPlot = entity;
                    break;
                }
            }

            EntityId badTarget = EntityId.None;
            foreach (EntityId entity in itemSim.World.EntitiesWith<Building>())
            {
                badTarget = entity;
                break;
            }

            bool plotsFound = !plotA.IsNone && !plotB.IsNone;
            itemUseAtDetail = "A=" + plotA.Value + " B=" + plotB.Value
                + " empty=" + emptyPlot.Value + " bad=" + badTarget.Value;

            // 1) 无作物地块：NoCropInField，且不消耗道具。
            if (!emptyPlot.IsNone)
            {
                itemSim.Execute(new GrantItem("watering_can", 1));
                int stockBeforeEmpty = itemSim.Rules.Inventory.CountItems(wateringHandle);
                CommandResult emptyResult = itemSim.Execute(new UseItemAt("watering_can", emptyPlot));
                itemUseAtEmptyOk = emptyResult.Error == CommandError.NoCropInField
                    && itemSim.Rules.Inventory.CountItems(wateringHandle) == stockBeforeEmpty;
            }

            // 2) 非地块实体：NotAPlot，且不消耗道具。
            if (!badTarget.IsNone)
            {
                int stockBeforeBad = itemSim.Rules.Inventory.CountItems(wateringHandle);
                CommandResult badResult = itemSim.Execute(new UseItemAt("watering_can", badTarget));
                itemUseAtBadTargetOk = badResult.Error == CommandError.NotAPlot
                    && itemSim.Rules.Inventory.CountItems(wateringHandle) == stockBeforeBad;
            }

            // 3) 洒水壶只浇 A：事件带目标地块，B 的字段逐项不变。
            if (plotsFound)
            {
                Crop aBefore = itemSim.World.Get<Crop>(plotA);
                Crop bBefore = itemSim.World.Get<Crop>(plotB);
                int stockBeforeAt = itemSim.Rules.Inventory.CountItems(wateringHandle);
                CommandResult atResult = itemSim.Execute(new UseItemAt("watering_can", plotA));
                int usedEvents = 0;
                EntityId usedPlot = EntityId.None;
                int usedAffected = -1;
                IReadOnlyList<ISimEvent> atEvents = itemSim.DrainEvents();
                for (int i = 0; i < atEvents.Count; i++)
                {
                    if (atEvents[i] is Funfun.Sim.Events.ItemUsed used
                        && used.ItemHandle == wateringHandle)
                    {
                        usedEvents++;
                        usedPlot = used.Plot;
                        usedAffected = used.AffectedPlots;
                    }
                }

                bool aWatered = itemSim.World.TryGet(plotA, out Crop aAfter)
                    && aAfter.WateredUntilTick > itemSim.Tick
                    && aAfter.Water == itemSim.Content.Constants.WaterMax;
                bool bUntouched = itemSim.World.TryGet(plotB, out Crop bAfter)
                    && bAfter.Water == bBefore.Water
                    && bAfter.WateredUntilTick == bBefore.WateredUntilTick
                    && bAfter.DryTicks == bBefore.DryTicks
                    && bAfter.Stage == bBefore.Stage
                    && bAfter.StageProgress == bBefore.StageProgress;
                itemWaterAtOk = atResult.IsSuccess
                    && atResult.Amount == 1
                    && itemSim.Rules.Inventory.CountItems(wateringHandle) == stockBeforeAt - 1
                    && usedEvents == 1
                    && usedPlot == plotA
                    && usedAffected == 1
                    && aWatered;
                itemWaterAtIsolatedOk = bUntouched;
            }

            // 4) 堆肥只推进 A：StageProgress 变大或升阶，B 不变。
            if (plotsFound)
            {
                itemSim.Execute(new GrantItem("compost", 1));
                Crop aBeforeWork = itemSim.World.Get<Crop>(plotA);
                Crop bBeforeWork = itemSim.World.Get<Crop>(plotB);
                CommandResult workAtResult = itemSim.Execute(new UseItemAt("compost", plotA));
                bool aGrew = itemSim.World.TryGet(plotA, out Crop aAfterWork)
                    && (aAfterWork.StageProgress > aBeforeWork.StageProgress
                        || aAfterWork.Stage > aBeforeWork.Stage
                        || (aAfterWork.Mature && !aBeforeWork.Mature));
                bool bSameWork = itemSim.World.TryGet(plotB, out Crop bAfterWork)
                    && bAfterWork.Stage == bBeforeWork.Stage
                    && bAfterWork.StageProgress == bBeforeWork.StageProgress
                    && bAfterWork.Mature == bBeforeWork.Mature;
                itemWorkAtOk = workAtResult.IsSuccess && workAtResult.Amount == 1 && aGrew;
                itemWorkAtIsolatedOk = bSameWork;
            }

            // 5) 持有 0：ItemOutOfStock（grow_spray 开局就是 0，不发放）。
            itemOutOfStockAtOk = plotsFound
                && itemSim.Rules.Inventory.CountItems(growSprayHandle) == 0
                && itemSim.Validate(new UseItemAt("grow_spray", plotA)).Error
                    == CommandError.ItemOutOfStock;

            // 6) Hud 语义：未选中全灰且文案为未选中；选中 A 后可用；ClearSelection 回到未选中。
            if (plotsFound)
            {
                _hud.SetItemTarget(0);
                bool unselectedDisabled = !_hud.ItemUseAtEnabled("watering_can");
                bool unselectedLabel = _hud.ItemTargetLabel.Contains("未选中");
                _hud.SetItemTarget(plotA.Value);
                bool selectedEnabled = _hud.ItemUseAtEnabled("watering_can");
                bool selectedLabel = _hud.ItemTargetLabel.Contains("#")
                    && _hud.ItemTargetLabel.Contains(plotA.Value.ToString());
                _hud.ClearSelection();
                bool cleared = _hud.ItemTargetLabel.Contains("未选中")
                    && !_hud.ItemUseAtEnabled("watering_can");
                itemUseAtHudOk = unselectedDisabled && unselectedLabel
                    && selectedEnabled && selectedLabel && cleared;
            }
        }

        // 存档往返：逐条道具持有数一致；HUD 行数取内容表条数。
        bool itemSaveOk = false;
        bool itemRowsOk = _hud.ItemRowCount == itemCount;
        if (_factory is not null && _content is not null && itemContentOk)
        {
            string itemSave = itemSim.Save();
            SimulationLoadResult itemLoad = _factory.Load(
                _content,
                itemSave,
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (itemLoad.IsSuccess && itemLoad.Simulation is not null)
            {
                bool countsMatch = true;
                for (int handle = 0; handle < itemSim.Content.Items.Count; handle++)
                {
                    countsMatch &= itemSim.Rules.Inventory.CountItems(handle)
                        == itemLoad.Simulation.Rules.Inventory.CountItems(handle);
                }

                itemSaveOk = countsMatch;
            }
        }

        bool itemsOk = itemContentOk
            && itemDefsOk
            && itemKindsOk
            && itemInitialOk
            && itemBuyOk
            && itemUnknownOk
            && itemCapOk
            && itemPoorOk
            && noCropOk
            && noCropStockOk
            && itemWaterOk
            && itemWorkOk
            && itemWorkStockOk
            && itemOutOfStockOk
            && itemUseAtEmptyOk
            && itemUseAtBadTargetOk
            && itemWaterAtOk
            && itemWaterAtIsolatedOk
            && itemWorkAtOk
            && itemWorkAtIsolatedOk
            && itemOutOfStockAtOk
            && itemUseAtHudOk
            && itemSaveOk
            && itemRowsOk;

        report = "items: count=" + itemCount + " kinds=" + itemKindMask
            + " contentOk=" + itemContentOk + " defsOk=" + itemDefsOk
            + " kindsOk=" + itemKindsOk + " initialOk=" + itemInitialOk + "\n"
            + "itemsBuy: before=" + fertilizerBefore
            + " goldDelta=" + itemBuyResult.GoldDelta + " amount=" + itemBuyResult.Amount
            + " events=" + itemBoughtEvents + " units=" + itemBoughtUnits
            + " buyOk=" + itemBuyOk + " unknownOk=" + itemUnknownOk + "\n"
            + "itemsCap: capOk=" + itemCapOk + " required=" + itemCapResult.Required
            + " poorOk=" + itemPoorOk + "\n"
            + "itemsUse: noCropOk=" + noCropOk + " noCropStockOk=" + noCropStockOk
            + " waterOk=" + itemWaterOk + " workOk=" + itemWorkOk
            + " workStockOk=" + itemWorkStockOk + " outOfStockOk=" + itemOutOfStockOk + "\n"
            + "itemsAt: empty=" + itemUseAtEmptyOk + " badTarget=" + itemUseAtBadTargetOk
            + " water=" + itemWaterAtOk + " isolated=" + itemWaterAtIsolatedOk
            + " work=" + itemWorkAtOk + " workIsolated=" + itemWorkAtIsolatedOk
            + " outOfStock=" + itemOutOfStockAtOk + " hud=" + itemUseAtHudOk
            + " " + itemUseAtDetail + "\n"
            + "itemsSave: saveOk=" + itemSaveOk + " rowsOk=" + itemRowsOk
            + " rows=@b78_item_rows@/" + itemCount + " itemsOk=" + itemsOk + "\n";
        return itemsOk;
    }
}
