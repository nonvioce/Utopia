using System;
using System.Collections.Generic;
using Funfun.Game.Sim;
using Funfun.Game.UI;
using Funfun.Game.World;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 65 批 smoke：仓库分类筛选/数量与单价排序/行内单价、地块信息条状态色标签、
    /// 技能稀有度与图鉴分类标签。全部只读 Content/Rules/World，不重算规则数值。
    /// </summary>
    private bool RunVisualInfoSmoke(out string report)
    {
        bool warehouseOk = RunWarehouseVisualSmoke(out string warehouseDetail);
        bool warehouseSortOk = RunWarehouseSortSmoke(out string warehouseSortReport);
        bool warehouseSearchOk = RunWarehouseSearchSmoke(out string warehouseSearchReport);
        bool plotTagOk = RunPlotStatusTagSmoke(out string plotStatusDetail);
        bool tagOk = RunReadOnlyTagSmoke(out string tagDetail);
        report = warehouseDetail + warehouseSortReport + warehouseSearchReport + plotStatusDetail + tagDetail;
        return warehouseOk && warehouseSortOk && warehouseSearchOk && plotTagOk && tagOk;
    }

    private bool RunWarehouseVisualSmoke(out string detail)
    {
        ISimulation sim = _simHost.Simulation;
        _hud.OpenWarehouse();
        _hud.SetWarehouseFilter("all");
        _hud.SetWarehouseSort("qty");
        _hud.RefreshWarehouse();

        bool defaultOk = _hud.WarehouseFilter == "all"
            && _hud.WarehouseSort == "qty"
            && _hud.WarehouseFilterOptionText == "全部"
            && _hud.WarehouseSortOptionText == "数量↓";

        string allQtyOrder = ExpectedWarehouseOrder(sim, "all", "qty");
        bool allOk = _hud.WarehouseCellOrderText == allQtyOrder
            && _hud.WarehouseCellCount == sim.Content.Crops.Count
            && CellsShowRulePrices(sim, _hud.WarehouseCellOrderText);

        _hud.SetWarehouseFilter("crop");
        string cropQtyOrder = ExpectedWarehouseOrder(sim, "crop", "qty");
        bool cropFilterOk = _hud.WarehouseFilter == "crop"
            && _hud.WarehouseFilterOptionText == "作物"
            && _hud.WarehouseCellOrderText == cropQtyOrder
            && _hud.WarehouseCellCount == CountEntries(sim, "crop")
            && _hud.WarehouseCellCount > 0
            && OrderOnlyMatches(sim, _hud.WarehouseCellOrderText, cropOnly: true)
            && CellsShowRulePrices(sim, _hud.WarehouseCellOrderText);

        string firstCropId = FirstId(cropQtyOrder);
        if (firstCropId.Length > 0)
        {
            _hud.SelectWarehouseCrop(firstCropId);
        }

        _hud.SetWarehouseFilter("product");
        string productQtyOrder = ExpectedWarehouseOrder(sim, "product", "qty");
        string productSelectedAfterFilter = _hud.SelectedWarehouseCropId;
        bool productFilterOk = _hud.WarehouseFilter == "product"
            && _hud.WarehouseFilterOptionText == "产物"
            && _hud.WarehouseCellOrderText == productQtyOrder
            && _hud.WarehouseCellCount == CountEntries(sim, "product")
            && _hud.WarehouseCellCount > 0
            && OrderOnlyMatches(sim, _hud.WarehouseCellOrderText, cropOnly: false)
            && productSelectedAfterFilter == FirstId(productQtyOrder)
            && CellsShowRulePrices(sim, _hud.WarehouseCellOrderText);

        _hud.SetWarehouseSort("price");
        string productPriceOrder = ExpectedWarehouseOrder(sim, "product", "price");
        bool priceSortOk = _hud.WarehouseSort == "price"
            && _hud.WarehouseSortOptionText == "单价↓"
            && _hud.WarehouseFilter == "product"
            && _hud.WarehouseCellOrderText == productPriceOrder
            && PricesNonIncreasing(sim, _hud.WarehouseCellOrderText)
            && CellsShowRulePrices(sim, _hud.WarehouseCellOrderText);

        _hud.SetWarehouseSort("qty");
        bool restoreSortOk = _hud.WarehouseSort == "qty"
            && _hud.WarehouseCellOrderText == productQtyOrder;
        _hud.SetWarehouseFilter("all");
        _hud.SetWarehouseSort("qty");
        bool restoreOk = _hud.WarehouseFilter == "all"
            && _hud.WarehouseSort == "qty"
            && _hud.WarehouseCellOrderText == allQtyOrder;
        _hud.OpenActions();

        bool ok = defaultOk && allOk && cropFilterOk && productFilterOk
            && priceSortOk && restoreSortOk && restoreOk;
        detail = "visualWarehouse: default=" + defaultOk
            + " allQty=" + allOk
            + " crop=[" + cropQtyOrder + "] cropOk=" + cropFilterOk
            + " product=[" + productQtyOrder + "] selected=" + productSelectedAfterFilter
            + " productOk=" + productFilterOk
            + " price=[" + productPriceOrder + "] priceOk=" + priceSortOk
            + " restoreSort=" + restoreSortOk + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        return ok;
    }

    private static string ExpectedWarehouseOrder(ISimulation sim, string filter, string sort)
    {
        var entries = new List<(string Id, int Units, long Price)>();
        for (int handle = 0; handle < sim.Content.Crops.Count; handle++)
        {
            CropDef definition = sim.Content.Crops[handle];
            if (filter == "crop" && !definition.Plantable)
            {
                continue;
            }

            if (filter == "product" && definition.Plantable)
            {
                continue;
            }

            int units = sim.Rules.Inventory.CountUnits(handle);
            long price = units > 0
                ? sim.Rules.Price.SellValue(handle, 1)
                : sim.Rules.Price.BasePrice(handle);
            entries.Add((definition.Id, units, price));
        }

        entries.Sort((a, b) =>
        {
            int primary = sort == "price"
                ? b.Price.CompareTo(a.Price)
                : b.Units.CompareTo(a.Units);
            if (primary != 0)
            {
                return primary;
            }

            int secondary = sort == "price"
                ? b.Units.CompareTo(a.Units)
                : b.Price.CompareTo(a.Price);
            return secondary != 0 ? secondary : string.CompareOrdinal(a.Id, b.Id);
        });

        var ids = new List<string>(entries.Count);
        for (int i = 0; i < entries.Count; i++)
        {
            ids.Add(entries[i].Id);
        }

        return string.Join(",", ids);
    }

    private static int CountEntries(ISimulation sim, string filter)
    {
        int count = 0;
        for (int handle = 0; handle < sim.Content.Crops.Count; handle++)
        {
            CropDef definition = sim.Content.Crops[handle];
            if (filter == "crop" && definition.Plantable)
            {
                count++;
            }
            else if (filter == "product" && !definition.Plantable)
            {
                count++;
            }
        }

        return count;
    }

    private static string FirstId(string orderText)
    {
        int comma = orderText.IndexOf(',');
        return comma < 0 ? orderText : orderText.Substring(0, comma);
    }

    private static bool OrderOnlyMatches(ISimulation sim, string orderText, bool cropOnly)
    {
        string[] ids = orderText.Split(',', StringSplitOptions.RemoveEmptyEntries);
        if (ids.Length == 0)
        {
            return false;
        }

        for (int i = 0; i < ids.Length; i++)
        {
            if (!sim.Content.Crops.TryGet(ids[i], out CropDef? definition, out _)
                || definition is null
                || definition.Plantable != cropOnly)
            {
                return false;
            }
        }

        return true;
    }

    private bool CellsShowRulePrices(ISimulation sim, string orderText)
    {
        string[] ids = orderText.Split(',', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < ids.Length; i++)
        {
            if (!sim.Content.Crops.TryGet(ids[i], out CropDef? definition, out int handle)
                || definition is null)
            {
                return false;
            }

            int units = sim.Rules.Inventory.CountUnits(handle);
            long price = units > 0
                ? sim.Rules.Price.SellValue(handle, 1)
                : sim.Rules.Price.BasePrice(handle);
            string expectedPrice = price + "金";
            if (_hud.WarehouseCellPriceText(ids[i]) != expectedPrice
                || _hud.WarehouseCellCountText(ids[i]) != "×" + units)
            {
                return false;
            }
        }

        return true;
    }

    private static bool PricesNonIncreasing(ISimulation sim, string orderText)
    {
        string[] ids = orderText.Split(',', StringSplitOptions.RemoveEmptyEntries);
        long previous = long.MaxValue;
        for (int i = 0; i < ids.Length; i++)
        {
            if (!sim.Content.Crops.TryGet(ids[i], out CropDef? definition, out int handle)
                || definition is null)
            {
                return false;
            }

            int units = sim.Rules.Inventory.CountUnits(handle);
            long price = units > 0
                ? sim.Rules.Price.SellValue(handle, 1)
                : sim.Rules.Price.BasePrice(handle);
            if (price > previous)
            {
                return false;
            }

            previous = price;
        }

        return true;
    }

    private bool RunPlotStatusTagSmoke(out string detail)
    {
        ISimulation live = _simHost.Simulation;
        int plot = 0;
        foreach (EntityId entity in live.World.EntitiesWith<Soil, GridPosition>())
        {
            if (live.World.Has<Crop>(entity)
                || !live.World.TryGet(entity, out Soil soil)
                || soil.Fallowed
                || !live.Validate(new FallowPlot(entity)).IsSuccess)
            {
                continue;
            }

            plot = entity.Value;
            break;
        }

        bool emptyOk = false;
        bool fallowOk = false;
        bool tillOk = false;
        string fallowText = string.Empty;
        string fallowVariation = string.Empty;
        if (plot != 0)
        {
            _world.SelectPlot(plot);
            _hud.ShowPlot(_world.GetPlotInfo(plot));
            emptyOk = _hud.PlotPanelOpen && !_hud.InfoStatusTagVisible;

            bool fallowed = _simHost.TryFallowPlot(plot);
            _world.RefreshPlot(plot);
            _hud.ShowPlot(_world.GetPlotInfo(plot));
            fallowText = _hud.InfoStatusTagText;
            fallowVariation = _hud.InfoStatusTagVariation;
            fallowOk = fallowed
                && _hud.PlotPanelOpen
                && _hud.InfoStatusTagVisible
                && fallowText == "撂荒"
                && fallowVariation == "TagLabelMuted";

            bool tilled = _simHost.TryTillPlot(plot);
            _world.RefreshPlot(plot);
            _hud.ShowPlot(_world.GetPlotInfo(plot));
            tillOk = tilled && !_hud.InfoStatusTagVisible;
        }

        bool dryOk = false;
        bool matureOk = false;
        bool estimateKeptOk = false;
        string dryText = string.Empty;
        string dryVariation = string.Empty;
        string matureText = string.Empty;
        string matureVariation = string.Empty;
        string dryValueText = string.Empty;
        int growPlot = TryPlantCentralPlot(live, out string cropName);
        if (growPlot != 0)
        {
            _simHost.StepTicks(160);
            PlotInfo growing = _world.GetPlotInfo(growPlot);
            _world.SelectPlot(growPlot);
            _world.RefreshPlot(growPlot);
            _hud.ShowPlot(growing);
            dryText = _hud.InfoStatusTagText;
            dryVariation = _hud.InfoStatusTagVariation;
            dryValueText = _hud.InfoValueText;
            dryOk = growing.HasCrop
                && !growing.Mature
                && growing.WaterNeeded
                && _hud.InfoStatusTagVisible
                && dryText == "缺水"
                && dryVariation == "TagLabelWarning";
            estimateKeptOk = _hud.InfoValueText.Contains("本阶段还差", StringComparison.Ordinal);

            for (int step = 0; step < 8 && !_world.GetPlotInfo(growPlot).Mature; step++)
            {
                _simHost.StepTicks(100);
            }

            PlotInfo matured = _world.GetPlotInfo(growPlot);
            _world.SelectPlot(growPlot);
            _world.RefreshPlot(growPlot);
            _hud.ShowPlot(matured);
            matureText = _hud.InfoStatusTagText;
            matureVariation = _hud.InfoStatusTagVariation;
            matureOk = matured.Mature
                && _hud.InfoStatusTagVisible
                && matureText == "可收获"
                && matureVariation == "TagLabelGold"
                && _hud.InfoValueText.Contains("预计", StringComparison.Ordinal);
        }

        _world.ClearSelection();
        bool ok = emptyOk && fallowOk && tillOk && dryOk && matureOk && estimateKeptOk;
        detail = "plotStatusTag: plot=" + plot
            + " emptyHidden=" + emptyOk
            + " fallow=[" + fallowText + "/" + fallowVariation + "] fallowOk=" + fallowOk
            + " tillHidden=" + tillOk
            + " growPlot=" + growPlot + " crop=" + cropName
            + " dry=[" + dryText + "/" + dryVariation + "] value=[" + dryValueText + "]"
            + " dryOk=" + dryOk + " estimateKept=" + estimateKeptOk
            + " mature=[" + matureText + "/" + matureVariation + "] matureOk=" + matureOk
            + " ok=" + ok + "\n";
        return ok;
    }

    private bool RunReadOnlyTagSmoke(out string detail)
    {
        ISimulation sim = _simHost.Simulation;

        // 技能商店：稀有度标签文案与主题变体只读 SkillDef.Rarity。
        _hud.OpenSkillShop();
        _hud.RefreshSkillShop();
        int skillSlots = sim.Rules.Skills.ShopSlotCount;
        int skillFilled = 0;
        bool skillOk = true;
        for (int slot = 0; slot < skillSlots; slot++)
        {
            int handle = sim.Rules.Skills.ShopSkillAt(slot);
            if (handle < 0 || !sim.Content.Skills.Contains(handle))
            {
                continue;
            }

            skillFilled++;
            SkillDef definition = sim.Content.Skills[handle];
            string expectedText = RarityNameOf(definition.Rarity);
            string expectedVariation = definition.Rarity switch
            {
                SkillRarity.Rare => "TagLabelRare",
                SkillRarity.Legendary => "TagLabelLegendary",
                _ => "TagLabelCommon",
            };
            skillOk &= _hud.SkillShopRarityText(slot) == expectedText
                && _hud.SkillShopRarityVariation(slot) == expectedVariation;
        }

        var probe = new Label();
        UiStyles.ApplyRarityTag(probe, SkillRarity.Rare);
        skillOk &= probe.ThemeTypeVariation == "TagLabelRare";
        UiStyles.ApplyRarityTag(probe, SkillRarity.Legendary);
        skillOk &= probe.ThemeTypeVariation == "TagLabelLegendary";
        UiStyles.ApplyRarityTag(probe, SkillRarity.Common);
        skillOk &= probe.ThemeTypeVariation == "TagLabelCommon";
        probe.Free();
        skillOk &= skillFilled > 0;
        _hud.CloseSkillShop();

        // 图鉴：已发现条目的分类标签按 Kind 着色（作物/产物），未发现保持弱化。
        bool hasDiscoveredCrop = false;
        bool hasDiscoveredProduct = false;
        for (int handle = 0; handle < sim.Content.Bibles.Count; handle++)
        {
            BibleDef definition = sim.Content.Bibles[handle];
            bool discovered = sim.World.TryFind<BibleEntry>(handle, out EntityId entity)
                && sim.World.Get<BibleEntry>(entity).Discovered;
            if (!discovered)
            {
                continue;
            }

            hasDiscoveredCrop |= definition.Kind == "crop";
            hasDiscoveredProduct |= definition.Kind == "product";
        }

        if (!hasDiscoveredCrop || !hasDiscoveredProduct)
        {
            for (int handle = 0; handle < sim.Content.Bibles.Count; handle++)
            {
                BibleDef definition = sim.Content.Bibles[handle];
                bool needed = (!hasDiscoveredCrop && definition.Kind == "crop")
                    || (!hasDiscoveredProduct && definition.Kind == "product");
                if (!needed)
                {
                    continue;
                }

                if (sim.Execute(new DiscoverBibleEntry(definition.Id)).IsSuccess)
                {
                    hasDiscoveredCrop |= definition.Kind == "crop";
                    hasDiscoveredProduct |= definition.Kind == "product";
                }
            }
        }

        _hud.OpenBible();
        bool bibleOk = true;
        int cropRows = 0;
        int productRows = 0;
        int hiddenRows = 0;
        for (int handle = 0; handle < sim.Content.Bibles.Count; handle++)
        {
            BibleDef definition = sim.Content.Bibles[handle];
            bool discovered = sim.World.TryFind<BibleEntry>(handle, out EntityId entity)
                && sim.World.Get<BibleEntry>(entity).Discovered;
            string expectedText;
            string expectedVariation;
            if (!discovered)
            {
                expectedText = "未发现";
                expectedVariation = "TagLabelDenseMuted";
                hiddenRows++;
            }
            else if (definition.Kind == "crop")
            {
                expectedText = "作物";
                expectedVariation = "TagLabelDenseSuccess";
                cropRows++;
            }
            else if (definition.Kind == "product")
            {
                expectedText = "产物";
                expectedVariation = "TagLabelDenseGold";
                productRows++;
            }
            else
            {
                expectedText = definition.Kind;
                expectedVariation = "TagLabelDenseMuted";
            }

            bibleOk &= _hud.BibleKindText(handle) == expectedText
                && _hud.BibleKindVariation(handle) == expectedVariation;
        }

        bibleOk &= cropRows > 0 && productRows > 0;
        _hud.CloseBible();

        bool ok = skillOk && bibleOk;
        detail = "readOnlyTags: skills=" + skillFilled + " skillOk=" + skillOk
            + " bibleCropRows=" + cropRows + " bibleProductRows=" + productRows
            + " bibleHiddenRows=" + hiddenRows
            + " bibleOk=" + bibleOk + " ok=" + ok + "\n";
        return ok;
    }

    private static string RarityNameOf(SkillRarity rarity) => rarity switch
    {
        SkillRarity.Common => "普通",
        SkillRarity.Rare => "稀有",
        SkillRarity.Legendary => "传说",
        _ => string.Empty,
    };
}
