using System;
using System.Collections.Generic;
using Funfun.Game.UI;
using Funfun.Sim;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 89 批 smoke：仓库名称搜索框（名称子串匹配 / 归一 / 三轴叠加 / 选中回落 /
    /// 搜索空态 / 零命令副作用）。期望值全部从现场 sim.Content.Crops / Rules.Inventory / Rules.Price 计算。
    /// </summary>
    private bool RunWarehouseSearchSmoke(out string report)
    {
        ISimulation sim = _simHost.Simulation;
        _hud.OpenWarehouse();
        _hud.SetWarehouseFilter("all");
        _hud.SetWarehouseSort("qty");
        _hud.ClearWarehouseSearch();
        _hud.RefreshWarehouse();

        const string panelPath = "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/WarehousePanel";
        Control panel = _hud.GetNode<Control>(panelPath);
        Control header = _hud.GetNode<Control>(panelPath + "/WarehouseHeader");
        Control scroll = _hud.GetNode<Control>(panelPath + "/WarehouseScroll");
        Control? searchRow = _hud.GetNodeOrNull<Control>(panelPath + "/WarehouseSearchRow");
        LineEdit? searchEdit = _hud.GetNodeOrNull<LineEdit>(panelPath + "/WarehouseSearchRow/SearchEdit");
        Button? clearButton = _hud.GetNodeOrNull<Button>(panelPath + "/WarehouseSearchRow/SearchClearButton");

        // smoke 为同步段，不做像素布局（由 --fontcheck 等帧后断言几何）；
        // 这里校验场景树归属与子节点顺序：Header < SearchRow < Scroll。
        bool fieldOk = searchRow is HBoxContainer
            && searchEdit is not null
            && clearButton is not null
            && searchEdit.PlaceholderText == "搜索名称"
            && clearButton.Text == "清除"
            && clearButton is TouchTarget
            && searchRow.GetParent() == panel
            && panel.IsAncestorOf(searchEdit)
            && panel.IsAncestorOf(clearButton)
            && header.GetIndex() < searchRow.GetIndex()
            && searchRow.GetIndex() < scroll.GetIndex();

        string expectedAllQty = ExpectedWarehouseSearchOrder(sim, "all", "qty", string.Empty);
        long goldBefore = GoldOf(sim);
        int unitsBefore = TotalWarehouseUnits(sim);
        var baselineUnits = new Dictionary<string, int>();
        var baselineCounts = new Dictionary<string, string>();
        for (int handle = 0; handle < sim.Content.Crops.Count; handle++)
        {
            CropDef definition = sim.Content.Crops[handle];
            int units = sim.Rules.Inventory.CountUnits(handle);
            baselineUnits[definition.Id] = units;
            baselineCounts[definition.Id] = "×" + units;
        }

        bool InventoryUnchanged()
        {
            if (GoldOf(sim) != goldBefore || TotalWarehouseUnits(sim) != unitsBefore)
            {
                return false;
            }

            var visible = new HashSet<string>(
                _hud.WarehouseCellOrderText.Split(',', StringSplitOptions.RemoveEmptyEntries));
            for (int handle = 0; handle < sim.Content.Crops.Count; handle++)
            {
                CropDef definition = sim.Content.Crops[handle];
                string id = definition.Id;
                if (!baselineUnits.TryGetValue(id, out int expectedUnits)
                    || sim.Rules.Inventory.CountUnits(handle) != expectedUnits)
                {
                    return false;
                }

                string cellText = _hud.WarehouseCellCountText(id);
                if (visible.Contains(id))
                {
                    if (!baselineCounts.TryGetValue(id, out string? expectedText)
                        || cellText != expectedText)
                    {
                        return false;
                    }
                }
                else if (cellText.Length != 0)
                {
                    return false;
                }
            }

            return true;
        }

        bool EveryVisibleMatches(string orderText, string query)
        {
            string normalizedQuery = query.Trim().ToLowerInvariant();
            if (normalizedQuery.Length == 0)
            {
                return true;
            }

            string[] ids = orderText.Split(',', StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < ids.Length; i++)
            {
                if (!sim.Content.Crops.TryGet(ids[i], out CropDef? definition, out _)
                    || definition is null
                    || !definition.Name.ToLowerInvariant().Contains(normalizedQuery, StringComparison.Ordinal))
                {
                    return false;
                }
            }

            return true;
        }

        bool HiddenCellsCleared(string orderText)
        {
            var visible = new HashSet<string>(
                orderText.Split(',', StringSplitOptions.RemoveEmptyEntries));
            for (int handle = 0; handle < sim.Content.Crops.Count; handle++)
            {
                string id = sim.Content.Crops[handle].Id;
                if (!visible.Contains(id) && _hud.WarehouseCellCountText(id).Length != 0)
                {
                    return false;
                }
            }

            return true;
        }

        bool SelectionQueryHides(string orderText, string pickedId)
        {
            string[] ids = orderText.Split(',', StringSplitOptions.RemoveEmptyEntries);
            return Array.IndexOf(ids, pickedId) < 0
                && _hud.WarehouseCellCountText(pickedId).Length == 0;
        }

        bool noCommandOk = true;

        // narrow：取现有库存里首个可读名称的前 2 字做查询；可见集合收窄且其余格子确实隐藏。
        CropDef? sample = null;
        for (int handle = 0; handle < sim.Content.Crops.Count; handle++)
        {
            CropDef definition = sim.Content.Crops[handle];
            if (!string.IsNullOrWhiteSpace(definition.Name)
                && sim.Rules.Inventory.CountUnits(handle) > 0)
            {
                sample = definition;
                break;
            }
        }

        if (sample is null)
        {
            for (int handle = 0; handle < sim.Content.Crops.Count; handle++)
            {
                CropDef definition = sim.Content.Crops[handle];
                if (!string.IsNullOrWhiteSpace(definition.Name))
                {
                    sample = definition;
                    break;
                }
            }
        }

        string sampleName = sample?.Name ?? string.Empty;
        string query = sampleName.Length <= 2 ? sampleName : sampleName.Substring(0, 2);
        string normalizedQuery = query.Trim().ToLowerInvariant();
        _hud.SetWarehouseSearch(query);
        string expectedNarrow = ExpectedWarehouseSearchOrder(sim, "all", "qty", query);
        bool narrowOk = query.Length > 0
            && _hud.WarehouseSearch == normalizedQuery
            && _hud.WarehouseCellCount == CountWarehouseSearchEntries(sim, "all", query)
            && _hud.WarehouseCellOrderText == expectedNarrow
            && !_hud.WarehouseSearchEmpty
            && EveryVisibleMatches(_hud.WarehouseCellOrderText, query)
            && HiddenCellsCleared(_hud.WarehouseCellOrderText);
        noCommandOk &= InventoryUnchanged();

        // normalize：前后空白 / 大小写归一；纯空白与空串回到全量。
        string spacedName = "  " + sampleName + "  ";
        string lowerName = sampleName.ToLowerInvariant();
        string upperName = sampleName.ToUpperInvariant();
        string normalizedName = sampleName.Trim().ToLowerInvariant();
        _hud.SetWarehouseSearch(spacedName);
        string spacedOrder = _hud.WarehouseCellOrderText;
        bool spacedOk = sampleName.Length > 0
            && _hud.WarehouseSearch == normalizedName
            && _hud.WarehouseSearchText == spacedName;
        _hud.SetWarehouseSearch(lowerName);
        string lowerOrder = _hud.WarehouseCellOrderText;
        bool lowerOk = _hud.WarehouseSearch == normalizedName;
        _hud.SetWarehouseSearch(upperName);
        bool upperOk = _hud.WarehouseSearch == normalizedName
            && _hud.WarehouseCellOrderText == lowerOrder;
        bool spacedSame = spacedOrder == lowerOrder;
        _hud.SetWarehouseSearch("   ");
        bool spacesBlankOk = _hud.WarehouseSearch == string.Empty
            && _hud.WarehouseCellCount == sim.Content.Crops.Count
            && _hud.WarehouseCellOrderText == expectedAllQty
            && !_hud.WarehouseSearchEmpty;
        _hud.SetWarehouseSearch(string.Empty);
        bool emptyBlankOk = _hud.WarehouseSearch == string.Empty
            && _hud.WarehouseCellCount == sim.Content.Crops.Count
            && _hud.WarehouseCellOrderText == expectedAllQty;
        bool normalizeOk = spacedOk && lowerOk && upperOk && spacedSame
            && spacesBlankOk && emptyBlankOk;
        noCommandOk &= InventoryUnchanged();

        // combo：搜索 × 来源筛选 × 排序三轴交集；切筛选/排序不清空搜索词。
        string comboQuery = FindSharedWarehouseSearchChar(sim) ?? query;
        _hud.SetWarehouseFilter("all");
        _hud.SetWarehouseSort("qty");
        _hud.SetWarehouseSearch(comboQuery);
        string comboSearch = _hud.WarehouseSearch;
        _hud.SetWarehouseFilter("product");
        bool productKeptSearch = _hud.WarehouseSearch == comboSearch;
        _hud.SetWarehouseSort("priceAsc");
        bool productSortKeptSearch = _hud.WarehouseSearch == comboSearch;
        string expectedProduct = ExpectedWarehouseSearchOrder(sim, "product", "priceAsc", comboQuery);
        bool productOk = _hud.WarehouseFilter == "product"
            && _hud.WarehouseCellCount == CountWarehouseSearchEntries(sim, "product", comboQuery)
            && _hud.WarehouseCellOrderText == expectedProduct;
        _hud.SetWarehouseFilter("crop");
        bool cropKeptSearch = _hud.WarehouseSearch == comboSearch;
        _hud.SetWarehouseSort("qtyAsc");
        bool cropSortKeptSearch = _hud.WarehouseSearch == comboSearch;
        string expectedCrop = ExpectedWarehouseSearchOrder(sim, "crop", "qtyAsc", comboQuery);
        bool cropOk = _hud.WarehouseFilter == "crop"
            && _hud.WarehouseCellCount == CountWarehouseSearchEntries(sim, "crop", comboQuery)
            && _hud.WarehouseCellOrderText == expectedCrop;
        bool comboOk = comboQuery.Length > 0
            && comboSearch == comboQuery.Trim().ToLowerInvariant()
            && productKeptSearch
            && productSortKeptSearch
            && cropKeptSearch
            && cropSortKeptSearch
            && productOk
            && cropOk;
        noCommandOk &= InventoryUnchanged();

        // selection：选中非首项 → 搜索隐藏它 → 回落到可见集合首项；清空搜索保持回落口径。
        _hud.SetWarehouseFilter("all");
        _hud.SetWarehouseSort("qty");
        _hud.ClearWarehouseSearch();
        string fullOrder = _hud.WarehouseCellOrderText;
        string[] allIds = fullOrder.Split(',', StringSplitOptions.RemoveEmptyEntries);
        string pickedId = allIds.Length > 1 ? allIds[1] : string.Empty;
        string pickedNameLower = string.Empty;
        if (pickedId.Length > 0
            && sim.Content.Crops.TryGet(pickedId, out CropDef? pickedDefinition, out _)
            && pickedDefinition is not null)
        {
            pickedNameLower = pickedDefinition.Name.ToLowerInvariant();
        }

        string selectionQuery = string.Empty;
        for (int handle = 0; handle < sim.Content.Crops.Count; handle++)
        {
            string candidate = sim.Content.Crops[handle].Name.Trim().ToLowerInvariant();
            if (pickedNameLower.Length > 0
                && candidate.Length > 0
                && !pickedNameLower.Contains(candidate, StringComparison.Ordinal)
                && CountWarehouseSearchEntries(sim, "all", candidate) > 0)
            {
                selectionQuery = candidate;
                break;
            }
        }

        bool pickedSelected = false;
        if (pickedId.Length > 0)
        {
            _hud.SelectWarehouseCrop(pickedId);
            pickedSelected = _hud.SelectedWarehouseCropId == pickedId;
        }

        _hud.SetWarehouseSearch(selectionQuery);
        string expectedSelection = ExpectedWarehouseSearchOrder(sim, "all", "qty", selectionQuery);
        string firstAfterSearch = FirstId(expectedSelection);
        bool hiddenPicked = selectionQuery.Length > 0
            && pickedId.Length > 0
            && SelectionQueryHides(_hud.WarehouseCellOrderText, pickedId);
        bool fallbackOk = expectedSelection.Length > 0
            && _hud.WarehouseCellOrderText == expectedSelection
            && _hud.SelectedWarehouseCropId == firstAfterSearch;
        string fallbackSelected = _hud.SelectedWarehouseCropId;
        _hud.ClearWarehouseSearch();
        bool afterClearOk = _hud.WarehouseSearch == string.Empty
            && _hud.WarehouseCellOrderText == fullOrder
            && fallbackSelected.Length > 0
            && _hud.SelectedWarehouseCropId == fallbackSelected;
        bool selectionOk = pickedSelected && selectionQuery.Length > 0
            && hiddenPicked && fallbackOk && afterClearOk;
        noCommandOk &= InventoryUnchanged();

        // empty：无命中 → 搜索空态文案/按钮；优先级 搜索空 > 筛选空；真实 Pressed 信号清空恢复。
        _hud.SetWarehouseFilter("all");
        _hud.SetWarehouseSort("qty");
        _hud.ClearWarehouseSearch();
        _hud.SetWarehouseSearch("zzzz-no-match");
        EmptyState emptyState = _hud.GetNode<EmptyState>(panelPath + "/EmptyState");
        bool searchEmptyOk = _hud.WarehouseSearch == "zzzz-no-match"
            && _hud.WarehouseSearchEmpty
            && _hud.WarehouseCellCount == 0
            && _hud.WarehouseCellOrderText == string.Empty
            && emptyState.IsVisibleInTree()
            && emptyState.MessageText == "没有匹配的物品"
            && emptyState.ActionText == "清除搜索"
            && emptyState.ActionVisible
            && emptyState.ActionEnabled;
        _hud.SetWarehouseFilter("product");
        bool priorityOk = _hud.WarehouseSearchEmpty
            && _hud.WarehouseSearch == "zzzz-no-match"
            && emptyState.IsVisibleInTree()
            && emptyState.MessageText == "没有匹配的物品"
            && emptyState.ActionText == "清除搜索"
            && _hud.WarehouseCellCount == 0;
        _hud.SetWarehouseFilter("all");
        _hud.PressWarehouseSearchClear();
        bool clearRealOk = _hud.WarehouseSearch == string.Empty
            && _hud.WarehouseSearchText == string.Empty
            && !_hud.WarehouseSearchEmpty
            && _hud.WarehouseCellCount == sim.Content.Crops.Count
            && _hud.WarehouseCellOrderText == expectedAllQty;
        _hud.SetWarehouseFilter("crop");
        string expectedCropNoSearch = ExpectedWarehouseSearchOrder(sim, "crop", "qty", string.Empty);
        bool filterCopyOk = _hud.WarehouseFilter == "crop"
            && _hud.WarehouseFilterOptionText == "作物"
            && !_hud.WarehouseSearchEmpty
            && _hud.WarehouseCellOrderText == expectedCropNoSearch;
        _hud.SetWarehouseFilter("all");
        bool emptyOk = searchEmptyOk && priorityOk && clearRealOk && filterCopyOk;
        noCommandOk &= InventoryUnchanged();

        // restore：回到 all + qty + 空搜索，并收到底栏操作 tab。
        _hud.ClearWarehouseSearch();
        _hud.SetWarehouseFilter("all");
        _hud.SetWarehouseSort("qty");
        _hud.RefreshWarehouse();
        bool restoreOk = _hud.WarehouseFilter == "all"
            && _hud.WarehouseSort == "qty"
            && _hud.WarehouseSearch == string.Empty
            && _hud.WarehouseSearchText == string.Empty
            && !_hud.WarehouseSearchEmpty
            && _hud.WarehouseCellOrderText == expectedAllQty;
        noCommandOk &= InventoryUnchanged();
        _hud.OpenActions();

        bool ok = fieldOk
            && narrowOk
            && normalizeOk
            && comboOk
            && selectionOk
            && emptyOk
            && noCommandOk
            && restoreOk;
        report = "warehouseSearch: field=" + fieldOk
            + " narrow=" + narrowOk
            + " normalize=" + normalizeOk
            + " combo=" + comboOk
            + " selection=" + selectionOk
            + " empty=" + emptyOk
            + " noCommand=" + noCommandOk
            + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        return ok;
    }

    private static string ExpectedWarehouseSearchOrder(ISimulation sim, string filter, string sort, string query)
    {
        string normalizedQuery = query.Trim().ToLowerInvariant();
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

            if (normalizedQuery.Length > 0
                && !definition.Name.ToLowerInvariant().Contains(normalizedQuery, StringComparison.Ordinal))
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

    private static int CountWarehouseSearchEntries(ISimulation sim, string filter, string query)
    {
        string normalizedQuery = query.Trim().ToLowerInvariant();
        int count = 0;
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

            if (normalizedQuery.Length > 0
                && !definition.Name.ToLowerInvariant().Contains(normalizedQuery, StringComparison.Ordinal))
            {
                continue;
            }

            count++;
        }

        return count;
    }

    private static string? FindSharedWarehouseSearchChar(ISimulation sim)
    {
        for (int i = 0; i < sim.Content.Crops.Count; i++)
        {
            CropDef crop = sim.Content.Crops[i];
            if (!crop.Plantable)
            {
                continue;
            }

            string cropName = crop.Name.ToLowerInvariant();
            for (int c = 0; c < cropName.Length; c++)
            {
                char candidate = cropName[c];
                if (char.IsWhiteSpace(candidate))
                {
                    continue;
                }

                for (int j = 0; j < sim.Content.Crops.Count; j++)
                {
                    CropDef product = sim.Content.Crops[j];
                    if (!product.Plantable
                        && product.Name.ToLowerInvariant().Contains(candidate))
                    {
                        return candidate.ToString();
                    }
                }
            }
        }

        return null;
    }
}
