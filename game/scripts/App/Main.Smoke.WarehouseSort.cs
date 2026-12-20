using System;
using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Content;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 88 批 smoke：仓库排序升降序四态（数量↓/数量↑/单价↓/单价↑）与下拉信号链路。
    /// 由 RunVisualInfoSmoke 调用；期望值全部从现场 sim.Content.Crops / Rules.Inventory / Rules.Price 计算。
    /// </summary>
    private bool RunWarehouseSortSmoke(out string report)
    {
        ISimulation sim = _simHost.Simulation;
        _hud.OpenWarehouse();
        _hud.SetWarehouseFilter("all");
        _hud.SetWarehouseSort("qty");
        _hud.RefreshWarehouse();

        bool optionsOk = _hud.WarehouseSortOptionCount == 4
            && _hud.WarehouseSortOptionTextAt(0) == "数量↓"
            && _hud.WarehouseSortOptionTextAt(1) == "数量↑"
            && _hud.WarehouseSortOptionTextAt(2) == "单价↓"
            && _hud.WarehouseSortOptionTextAt(3) == "单价↑"
            && _hud.WarehouseSortOptionTextAt(-1) == string.Empty
            && _hud.WarehouseSortOptionTextAt(4) == string.Empty;

        string allQtyDesc = ExpectedWarehouseSortOrder(sim, "all", "qty");
        bool defaultOk = _hud.WarehouseFilter == "all"
            && _hud.WarehouseSort == "qty"
            && _hud.WarehouseSortOptionText == "数量↓"
            && _hud.WarehouseCellOrderText == allQtyDesc;

        string allQtyAsc = ExpectedWarehouseSortOrder(sim, "all", "qtyAsc");
        _hud.SetWarehouseSort("qtyAsc");
        bool qtyAscOk = _hud.WarehouseSort == "qtyAsc"
            && _hud.WarehouseSortOptionText == "数量↑"
            && _hud.WarehouseCellOrderText == allQtyAsc
            && UnitsNonDecreasing(sim, _hud.WarehouseCellOrderText);

        string allPriceAsc = ExpectedWarehouseSortOrder(sim, "all", "priceAsc");
        _hud.SetWarehouseSort("priceAsc");
        bool priceAscOk = _hud.WarehouseSort == "priceAsc"
            && _hud.WarehouseSortOptionText == "单价↑"
            && _hud.WarehouseCellOrderText == allPriceAsc
            && PricesNonDecreasing(sim, _hud.WarehouseCellOrderText)
            && CellsShowRulePrices(sim, _hud.WarehouseCellOrderText);

        // 下拉信号链路：通过真实 OptionButton.ItemSelected 触发 SetSort；越界索引钳到 0..3。
        _hud.SetWarehouseSort("qty");
        _hud.SelectWarehouseSortOption(1);
        bool selectorQtyAsc = _hud.WarehouseSort == "qtyAsc"
            && _hud.WarehouseSortOptionText == "数量↑"
            && _hud.WarehouseCellOrderText == allQtyAsc;
        _hud.SelectWarehouseSortOption(3);
        bool selectorPriceAsc = _hud.WarehouseSort == "priceAsc"
            && _hud.WarehouseSortOptionText == "单价↑"
            && _hud.WarehouseCellOrderText == allPriceAsc;
        _hud.SelectWarehouseSortOption(0);
        bool selectorQty = _hud.WarehouseSort == "qty"
            && _hud.WarehouseSortOptionText == "数量↓"
            && _hud.WarehouseCellOrderText == allQtyDesc;
        _hud.SelectWarehouseSortOption(99);
        bool selectorClampHigh = _hud.WarehouseSort == "priceAsc"
            && _hud.WarehouseSortOptionText == "单价↑";
        _hud.SelectWarehouseSortOption(-3);
        bool selectorClampLow = _hud.WarehouseSort == "qty"
            && _hud.WarehouseSortOptionText == "数量↓";
        bool selectorOk = selectorQtyAsc && selectorPriceAsc && selectorQty
            && selectorClampHigh && selectorClampLow;

        // 切排序保留筛选：产物 + 单价↑；作物 + 数量↑。
        _hud.SetWarehouseFilter("product");
        _hud.SetWarehouseSort("priceAsc");
        string productPriceAsc = ExpectedWarehouseSortOrder(sim, "product", "priceAsc");
        bool productKeptOk = _hud.WarehouseFilter == "product"
            && _hud.WarehouseCellCount == CountEntries(sim, "product")
            && _hud.WarehouseCellOrderText == productPriceAsc
            && OrderOnlyMatches(sim, _hud.WarehouseCellOrderText, cropOnly: false)
            && CellsShowRulePrices(sim, _hud.WarehouseCellOrderText);

        _hud.SetWarehouseFilter("crop");
        _hud.SetWarehouseSort("qtyAsc");
        string cropQtyAsc = ExpectedWarehouseSortOrder(sim, "crop", "qtyAsc");
        bool cropKeptOk = _hud.WarehouseFilter == "crop"
            && _hud.WarehouseCellCount == CountEntries(sim, "crop")
            && _hud.WarehouseCellOrderText == cropQtyAsc
            && OrderOnlyMatches(sim, _hud.WarehouseCellOrderText, cropOnly: true)
            && CellsShowRulePrices(sim, _hud.WarehouseCellOrderText);
        bool filterKeptOk = productKeptOk && cropKeptOk;

        // 选中态：all + qtyAsc 选非首位作物，切 priceAsc 保持选中；切 product 被筛掉回落首位。
        _hud.SetWarehouseFilter("all");
        _hud.SetWarehouseSort("qtyAsc");
        string[] allQtyAscIds = allQtyAsc.Split(',', StringSplitOptions.RemoveEmptyEntries);
        string picked = string.Empty;
        for (int i = 1; i < allQtyAscIds.Length; i++)
        {
            if (sim.Content.Crops.TryGet(allQtyAscIds[i], out CropDef? candidate, out _)
                && candidate is not null
                && candidate.Plantable)
            {
                picked = allQtyAscIds[i];
                break;
            }
        }

        if (picked.Length == 0 && allQtyAscIds.Length > 0)
        {
            picked = allQtyAscIds[allQtyAscIds.Length - 1];
        }

        bool selectionPickedOk = picked.Length > 0;
        if (picked.Length > 0)
        {
            _hud.SelectWarehouseCrop(picked);
            selectionPickedOk &= _hud.SelectedWarehouseCropId == picked;
        }

        _hud.SetWarehouseSort("priceAsc");
        bool selectionKeptOk = selectionPickedOk && _hud.SelectedWarehouseCropId == picked;
        bool pickedIsProduct = sim.Content.Crops.TryGet(picked, out CropDef? pickedDefinition, out _)
            && pickedDefinition is not null
            && !pickedDefinition.Plantable;
        _hud.SetWarehouseFilter("product");
        string expectedSelectedAfterFilter = pickedIsProduct
            ? picked
            : FirstId(ExpectedWarehouseSortOrder(sim, "product", "priceAsc"));
        bool selectionFallbackOk = _hud.SelectedWarehouseCropId == expectedSelectedAfterFilter;
        bool selectionOk = selectionKeptOk && selectionFallbackOk;

        // 归一：非法/空 → qty；大小写不敏感。
        _hud.SetWarehouseSort("bogus");
        bool normalizeBogus = _hud.WarehouseSort == "qty";
        _hud.SetWarehouseSort(string.Empty);
        bool normalizeEmpty = _hud.WarehouseSort == "qty";
        _hud.SetWarehouseSort("QTYASC");
        bool normalizeUpper = _hud.WarehouseSort == "qtyAsc";
        bool normalizeOk = normalizeBogus && normalizeEmpty && normalizeUpper;

        // 切排序不发命令：金币、库存总量、每格数量文案全程不变。
        _hud.SetWarehouseFilter("all");
        _hud.SetWarehouseSort("qty");
        _hud.RefreshWarehouse();
        long goldBefore = GoldOf(sim);
        int unitsBefore = TotalWarehouseUnits(sim);
        var countsBefore = new Dictionary<string, string>();
        for (int handle = 0; handle < sim.Content.Crops.Count; handle++)
        {
            string id = sim.Content.Crops[handle].Id;
            countsBefore[id] = _hud.WarehouseCellCountText(id);
        }

        bool CountsMatchBaseline()
        {
            for (int handle = 0; handle < sim.Content.Crops.Count; handle++)
            {
                string id = sim.Content.Crops[handle].Id;
                if (!countsBefore.TryGetValue(id, out string? expected)
                    || _hud.WarehouseCellCountText(id) != expected)
                {
                    return false;
                }
            }

            return true;
        }

        bool noCommandOk = true;
        string[] cycleSorts = { "qtyAsc", "price", "priceAsc", "qty" };
        for (int i = 0; i < cycleSorts.Length; i++)
        {
            _hud.SetWarehouseSort(cycleSorts[i]);
            noCommandOk &= GoldOf(sim) == goldBefore
                && TotalWarehouseUnits(sim) == unitsBefore
                && CountsMatchBaseline();
        }

        _hud.SelectWarehouseSortOption(2);
        noCommandOk &= GoldOf(sim) == goldBefore
            && TotalWarehouseUnits(sim) == unitsBefore
            && CountsMatchBaseline();
        _hud.SelectWarehouseSortOption(0);
        noCommandOk &= GoldOf(sim) == goldBefore
            && TotalWarehouseUnits(sim) == unitsBefore
            && CountsMatchBaseline();

        _hud.SetWarehouseFilter("all");
        _hud.SetWarehouseSort("qty");
        _hud.RefreshWarehouse();
        bool restoreOk = _hud.WarehouseFilter == "all"
            && _hud.WarehouseSort == "qty"
            && _hud.WarehouseCellOrderText == allQtyDesc;
        _hud.OpenActions();

        bool ok = optionsOk
            && defaultOk
            && qtyAscOk
            && priceAscOk
            && selectorOk
            && filterKeptOk
            && selectionOk
            && normalizeOk
            && noCommandOk
            && restoreOk;
        report = "warehouseSort: options=" + optionsOk
            + " default=" + defaultOk
            + " qtyAsc=" + qtyAscOk
            + " priceAsc=" + priceAscOk
            + " selector=" + selectorOk
            + " filterKept=" + filterKeptOk
            + " selection=" + selectionOk
            + " normalize=" + normalizeOk
            + " noCommand=" + noCommandOk
            + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        return ok;
    }

    private static string ExpectedWarehouseSortOrder(ISimulation sim, string filter, string sort)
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
            int primary = sort switch
            {
                "qtyAsc" => a.Units.CompareTo(b.Units),
                "price" => b.Price.CompareTo(a.Price),
                "priceAsc" => a.Price.CompareTo(b.Price),
                _ => b.Units.CompareTo(a.Units),
            };
            if (primary != 0)
            {
                return primary;
            }

            int secondary = sort == "price" || sort == "priceAsc"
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

    private static int TotalWarehouseUnits(ISimulation sim)
    {
        int total = 0;
        for (int handle = 0; handle < sim.Content.Crops.Count; handle++)
        {
            total += sim.Rules.Inventory.CountUnits(handle);
        }

        return total;
    }

    private static bool UnitsNonDecreasing(ISimulation sim, string orderText)
    {
        string[] ids = orderText.Split(',', StringSplitOptions.RemoveEmptyEntries);
        int previous = int.MinValue;
        for (int i = 0; i < ids.Length; i++)
        {
            if (!sim.Content.Crops.TryGet(ids[i], out CropDef? definition, out int handle)
                || definition is null)
            {
                return false;
            }

            int units = sim.Rules.Inventory.CountUnits(handle);
            if (units < previous)
            {
                return false;
            }

            previous = units;
        }

        return true;
    }

    private static bool PricesNonDecreasing(ISimulation sim, string orderText)
    {
        string[] ids = orderText.Split(',', StringSplitOptions.RemoveEmptyEntries);
        long previous = long.MinValue;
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
            if (price < previous)
            {
                return false;
            }

            previous = price;
        }

        return true;
    }
}
