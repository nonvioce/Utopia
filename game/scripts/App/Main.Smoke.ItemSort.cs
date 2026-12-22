using System;
using System.Collections.Generic;
using Funfun.Game.Sim;
using Funfun.Game.UI;
using Funfun.Sim;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 113 项 smoke：道具面板排序切换（默认 / 名称 / 单价↑ / 单价↓）。
    /// 期望顺序全部从现场 sim.Content.Items 的 Id / Name / Price 与内容表原索引逐条现算，
    /// 不写死条数、名称或顺序；排序只改 _rowBox 子节点顺序，与名称搜索 / 类型筛选叠加；
    /// 整段零命令、不触发 BuyItem / UseItem / UseItemAt 相关事件，
    /// 不改金币 / 库存 / 选中地块 / 行文案 / 可用性。
    /// </summary>
    private bool RunItemSortSmoke(out string report)
    {
        ISimulation sim = _simHost.Simulation;
        IContentTable<ItemDef> items = sim.Content.Items;
        int total = items.Count;

        static string KindKey(ItemKind kind) => kind switch
        {
            ItemKind.Water => "water",
            ItemKind.Work => "work",
            ItemKind.Price => "price",
            ItemKind.Quantity => "quantity",
            _ => string.Empty,
        };

        static bool NameMatches(string? name, string normalizedQuery) =>
            normalizedQuery.Length == 0
            || (name ?? string.Empty).ToLowerInvariant()
                .Contains(normalizedQuery, StringComparison.Ordinal);

        var itemIds = new string[total];
        var itemNames = new string[total];
        var itemCosts = new long[total];
        var itemKindKeys = new string[total];
        var kindCounts = new Dictionary<string, int>();
        for (int handle = 0; handle < total; handle++)
        {
            ItemDef definition = items[handle];
            string key = KindKey(definition.Kind);
            itemIds[handle] = definition.Id;
            itemNames[handle] = definition.Name ?? string.Empty;
            itemCosts[handle] = definition.Price;
            itemKindKeys[handle] = key;
            kindCounts[key] = kindCounts.TryGetValue(key, out int count) ? count + 1 : 1;
        }

        int CountOfKind(string key) => kindCounts.TryGetValue(key, out int count) ? count : 0;

        ItemKind[] kindOrder =
        {
            ItemKind.Water,
            ItemKind.Work,
            ItemKind.Price,
            ItemKind.Quantity,
        };
        int kindTypesPresent = 0;
        for (int k = 0; k < kindOrder.Length; k++)
        {
            if (CountOfKind(KindKey(kindOrder[k])) > 0)
            {
                kindTypesPresent++;
            }
        }

        int expectedTabs = 1 + kindTypesPresent;

        int[] BuildOrder(Comparison<int> compare)
        {
            var list = new List<int>(total);
            for (int i = 0; i < total; i++)
            {
                list.Add(i);
            }

            list.Sort(compare);
            return list.ToArray();
        }

        int[] defaultOrder = BuildOrder((a, b) => a.CompareTo(b));
        int[] nameOrder = BuildOrder((a, b) =>
        {
            int primary = string.CompareOrdinal(
                itemNames[a].ToLowerInvariant(),
                itemNames[b].ToLowerInvariant());
            if (primary != 0)
            {
                return primary;
            }

            int exact = string.CompareOrdinal(itemNames[a], itemNames[b]);
            return exact != 0 ? exact : a.CompareTo(b);
        });
        int[] priceAscOrder = BuildOrder((a, b) =>
        {
            int primary = itemCosts[a].CompareTo(itemCosts[b]);
            return primary != 0 ? primary : a.CompareTo(b);
        });
        int[] priceDescOrder = BuildOrder((a, b) =>
        {
            int primary = itemCosts[b].CompareTo(itemCosts[a]);
            return primary != 0 ? primary : a.CompareTo(b);
        });

        int NameMatchCount(string normalizedQuery)
        {
            int count = 0;
            for (int i = 0; i < total; i++)
            {
                if (NameMatches(itemNames[i], normalizedQuery))
                {
                    count++;
                }
            }

            return count;
        }

        bool FilterOk(int i, string key) =>
            key.Length == 0 || itemKindKeys[i] == key;

        int boughtEvents = 0;
        int usedEvents = 0;
        SimHost.ItemBoughtEventHandler onBought = (itemHandle, units) =>
        {
            boughtEvents++;
        };
        SimHost.ItemUsedEventHandler onUsed = (itemHandle, plotValue, affectedPlots) =>
        {
            usedEvents++;
        };
        _simHost.ItemBought += onBought;
        _simHost.ItemUsed += onUsed;

        int hudBuyEvents = 0;
        int hudUseEvents = 0;
        int hudUseAtEvents = 0;
        int panelBuyEvents = 0;
        int panelUseEvents = 0;
        int panelUseAtEvents = 0;
        int panelDetailEvents = 0;
        int panelNextStepEvents = 0;
        Hud.ItemBuyRequestedEventHandler onHudBuy = _ => hudBuyEvents++;
        Hud.ItemUseRequestedEventHandler onHudUse = _ => hudUseEvents++;
        Hud.ItemUseAtRequestedEventHandler onHudUseAt = (itemId, plotValue) => hudUseAtEvents++;
        ItemPanel? itemPanelNode = _hud.GetNodeOrNull<ItemPanel>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ItemPanel");
        ItemPanel.ItemBuyRequestedEventHandler onPanelBuy = _ => panelBuyEvents++;
        ItemPanel.ItemUseRequestedEventHandler onPanelUse = _ => panelUseEvents++;
        ItemPanel.ItemUseAtRequestedEventHandler onPanelUseAt = (itemId, plotValue) => panelUseAtEvents++;
        ItemPanel.ItemDetailRequestedEventHandler onPanelDetail = _ => panelDetailEvents++;
        ItemPanel.NextStepRequestedEventHandler onPanelNextStep = _ => panelNextStepEvents++;
        _hud.ItemBuyRequested += onHudBuy;
        _hud.ItemUseRequested += onHudUse;
        _hud.ItemUseAtRequested += onHudUseAt;
        if (itemPanelNode is not null)
        {
            itemPanelNode.ItemBuyRequested += onPanelBuy;
            itemPanelNode.ItemUseRequested += onPanelUse;
            itemPanelNode.ItemUseAtRequested += onPanelUseAt;
            itemPanelNode.ItemDetailRequested += onPanelDetail;
            itemPanelNode.NextStepRequested += onPanelNextStep;
        }

        _hud.OpenItems();
        _hud.SetItemSearch(string.Empty);
        _hud.SetItemFilter(string.Empty);
        _hud.SetItemSort(string.Empty);
        _hud.RefreshItems();
        SettleItemPanelLayoutForSmoke();
        _hud.RefreshItems();

        const string panelPath = "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ItemPanel";
        Control? panel = _hud.GetNodeOrNull<Control>(panelPath);
        Control? header = _hud.GetNodeOrNull<Control>(panelPath + "/ItemHeader");
        Control? searchRow = _hud.GetNodeOrNull<Control>(panelPath + "/ItemSearchRow");
        Control? filterRow = _hud.GetNodeOrNull<Control>(panelPath + "/ItemFilterRow");
        Control? scroll = _hud.GetNodeOrNull<Control>(panelPath + "/ItemScroll");

        long baselineGold = GoldOf(sim);
        int baselineCount = items.Count;
        string baselineTarget = _hud.ItemTargetLabel;
        string baselineSearchEmptyText = _hud.ItemSearchEmptyText;
        string baselineFilterEmptyText = _hud.ItemFilterEmptyText;
        var baselineLabel = new string[total];
        var baselineBuyEnabled = new bool[total];
        var baselineUseEnabled = new bool[total];
        var baselineUseAtEnabled = new bool[total];
        for (int handle = 0; handle < total; handle++)
        {
            string id = itemIds[handle];
            baselineLabel[handle] = _hud.ItemInventoryLabel(id);
            baselineBuyEnabled[handle] = _hud.ItemBuyEnabled(id);
            baselineUseEnabled[handle] = _hud.ItemUseEnabled(id);
            baselineUseAtEnabled[handle] = _hud.ItemUseAtEnabled(id);
        }

        bool RowsUnchangedBaseline()
        {
            for (int handle = 0; handle < total; handle++)
            {
                string id = itemIds[handle];
                if (_hud.ItemInventoryLabel(id) != baselineLabel[handle]
                    || _hud.ItemBuyEnabled(id) != baselineBuyEnabled[handle]
                    || _hud.ItemUseEnabled(id) != baselineUseEnabled[handle]
                    || _hud.ItemUseAtEnabled(id) != baselineUseAtEnabled[handle])
                {
                    return false;
                }
            }

            return true;
        }

        bool NoCommandUnchanged()
        {
            if (boughtEvents != 0
                || usedEvents != 0
                || hudBuyEvents != 0
                || hudUseEvents != 0
                || hudUseAtEvents != 0
                || panelBuyEvents != 0
                || panelUseEvents != 0
                || panelUseAtEvents != 0
                || panelDetailEvents != 0
                || panelNextStepEvents != 0
                || GoldOf(sim) != baselineGold
                || sim.Content.Items.Count != baselineCount
                || _hud.ItemTargetLabel != baselineTarget
                || _hud.ItemSearchEmptyText != baselineSearchEmptyText
                || _hud.ItemFilterEmptyText != baselineFilterEmptyText)
            {
                return false;
            }

            return RowsUnchangedBaseline();
        }

        bool OrderOk(int[] expected)
        {
            if (_hud.ItemRowCount != total)
            {
                return false;
            }

            for (int pos = 0; pos < total; pos++)
            {
                if (_hud.ItemRowIdAt(pos) != itemIds[expected[pos]])
                {
                    return false;
                }
            }

            return _hud.ItemRowIdAt(total) == string.Empty
                && _hud.ItemRowIdAt(-1) == string.Empty
                && _hud.ItemRowIdAt(total + 5) == string.Empty;
        }

        bool LabelIs(string expected) =>
            _hud.ItemSortLabel == expected
            && _hud.ItemSortButtonNode is not null
            && _hud.ItemSortButtonNode.Text == expected;

        bool noCommandOk = NoCommandUnchanged();

        // field：排序按钮运行期挂在 ItemFilterRow 行尾（类型 tab 之后），170×56 TouchTarget、
        // 默认文案「排序：默认」、非 ToggleMode / 无 ButtonGroup；ItemSearchRow 仍 2 子节点、
        // ItemPanel 子序不变；默认行序 = 内容表原序。
        Button sortButton = _hud.ItemSortButtonNode;
        Rect2 sortRect = sortButton is not null ? sortButton.GetGlobalRect() : default;
        bool panelOrderOk = panel is not null
            && header is not null
            && searchRow is not null
            && filterRow is not null
            && scroll is not null
            && header.GetParent() == panel
            && searchRow.GetParent() == panel
            && filterRow.GetParent() == panel
            && scroll.GetParent() == panel
            && header.GetIndex() < searchRow.GetIndex()
            && searchRow.GetIndex() < filterRow.GetIndex()
            && filterRow.GetIndex() < scroll.GetIndex()
            && searchRow.GetChildCount() == 2;

        bool filterRowOrderOk = filterRow is not null
            && filterRow == _hud.ItemFilterRowNode
            && filterRow.GetChildCount() == expectedTabs + 1
            && filterRow.GetChild(expectedTabs) == sortButton;
        for (int i = 0; i < expectedTabs; i++)
        {
            filterRowOrderOk &= filterRow is not null
                && filterRow.GetChild(i).Name == "ItemFilterButton" + i;
        }

        bool fieldOk = _hud.ItemSort == string.Empty
            && LabelIs("排序：默认")
            && sortButton is TouchTarget sortTarget
            && sortButton == _hud.ItemSortButtonNode
            && sortButton.Name == "ItemSortButton"
            && sortButton.GetParent() == filterRow
            && sortButton.Visible
            && sortButton.IsVisibleInTree()
            && sortButton.Text == "排序：默认"
            && !sortTarget.ToggleMode
            && sortButton.ButtonGroup is null
            && sortButton.Size.X >= 170f - 0.5f
            && sortButton.Size.Y >= 56f - 0.5f
            && sortRect.Size.X > 0f
            && sortRect.Size.Y > 0f
            && filterRowOrderOk
            && panelOrderOk
            && _hud.ItemFilterTabs == expectedTabs
            && _hud.ItemFilter == string.Empty
            && _hud.ItemFilterPressedAt(0)
            && OrderOk(defaultOrder)
            && _hud.ItemRowCount == total
            && _hud.ItemVisibleRowCount == total
            && RowsUnchangedBaseline();

        // label：四档文案 + 归一（大小写 / 空白 / 非法值 / null 一律回到默认）。
        bool labelOk = true;
        _hud.SetItemSort("name");
        labelOk &= _hud.ItemSort == "name" && LabelIs("排序：名称");
        _hud.SetItemSort("priceAsc");
        labelOk &= _hud.ItemSort == "priceAsc" && LabelIs("排序：单价↑");
        _hud.SetItemSort("priceDesc");
        labelOk &= _hud.ItemSort == "priceDesc" && LabelIs("排序：单价↓");
        _hud.SetItemSort(string.Empty);
        labelOk &= _hud.ItemSort == string.Empty && LabelIs("排序：默认");
        _hud.SetItemSort("NAME");
        labelOk &= _hud.ItemSort == "name" && LabelIs("排序：名称");
        _hud.SetItemSort(" PriceAsc ");
        labelOk &= _hud.ItemSort == "priceAsc" && LabelIs("排序：单价↑");
        _hud.SetItemSort("PRICEDESC");
        labelOk &= _hud.ItemSort == "priceDesc" && LabelIs("排序：单价↓");
        _hud.SetItemSort("price");
        labelOk &= _hud.ItemSort == string.Empty && LabelIs("排序：默认");
        _hud.SetItemSort("hold");
        labelOk &= _hud.ItemSort == string.Empty && LabelIs("排序：默认");
        _hud.SetItemSort("  ");
        labelOk &= _hud.ItemSort == string.Empty && LabelIs("排序：默认");
        _hud.SetItemSort(null);
        labelOk &= _hud.ItemSort == string.Empty && LabelIs("排序：默认");

        // cycle：真实 Pressed 信号链走一圈，再用 CycleItemSort 转发走一圈；
        // 每步断言档位 / 文案 / 视觉顺序。
        bool cycleOk = true;
        _hud.SetItemSort(string.Empty);
        cycleOk &= _hud.ItemSort == string.Empty;
        _hud.ItemSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.ItemSort == "name" && LabelIs("排序：名称")
            && OrderOk(nameOrder);
        _hud.ItemSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.ItemSort == "priceAsc" && LabelIs("排序：单价↑")
            && OrderOk(priceAscOrder);
        _hud.ItemSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.ItemSort == "priceDesc" && LabelIs("排序：单价↓")
            && OrderOk(priceDescOrder);
        _hud.ItemSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.ItemSort == string.Empty && LabelIs("排序：默认")
            && OrderOk(defaultOrder);
        _hud.CycleItemSort();
        cycleOk &= _hud.ItemSort == "name" && LabelIs("排序：名称")
            && OrderOk(nameOrder);
        _hud.CycleItemSort();
        cycleOk &= _hud.ItemSort == "priceAsc" && LabelIs("排序：单价↑")
            && OrderOk(priceAscOrder);
        _hud.CycleItemSort();
        cycleOk &= _hud.ItemSort == "priceDesc" && LabelIs("排序：单价↓")
            && OrderOk(priceDescOrder);
        _hud.CycleItemSort();
        cycleOk &= _hud.ItemSort == string.Empty && LabelIs("排序：默认")
            && OrderOk(defaultOrder);

        // order：四档逐档断言视觉顺序、幂等重复、RefreshItems 后再收口；
        // 全程行数 / 可见数 / 逐条文案与可用性不变。
        bool orderOk = true;
        string[] sortKeys = { string.Empty, "name", "priceAsc", "priceDesc" };
        string[] sortLabels = { "排序：默认", "排序：名称", "排序：单价↑", "排序：单价↓" };
        int[][] sortOrders = { defaultOrder, nameOrder, priceAscOrder, priceDescOrder };
        for (int k = 0; k < sortKeys.Length; k++)
        {
            _hud.SetItemSort(sortKeys[k]);
            orderOk &= _hud.ItemSort == sortKeys[k]
                && LabelIs(sortLabels[k])
                && OrderOk(sortOrders[k])
                && _hud.ItemRowCount == total
                && _hud.ItemVisibleRowCount == total
                && !_hud.ItemSearchEmptyVisible
                && !_hud.ItemFilterEmptyVisible;
            orderOk &= RowsUnchangedBaseline();

            _hud.SetItemSort(sortKeys[k]);
            orderOk &= _hud.ItemSort == sortKeys[k] && OrderOk(sortOrders[k]);
            _hud.RefreshItems();
            orderOk &= _hud.ItemSort == sortKeys[k] && OrderOk(sortOrders[k]);
        }

        // compose：排序与名称搜索 / 类型筛选叠加；可见行相对顺序必须等于对应 order 过滤后的序列。
        string query = string.Empty;
        for (int i = 0; i < total && query.Length == 0; i++)
        {
            string norm = itemNames[i].ToLowerInvariant().Trim();
            for (int len = 1; len <= norm.Length && query.Length == 0; len++)
            {
                string candidate = norm.Substring(0, len);
                int hits = NameMatchCount(candidate);
                if (hits > 0 && hits < total)
                {
                    query = candidate;
                }
            }
        }

        bool composeOk = true;
        bool composeSkipped = query.Length == 0;
        if (!composeSkipped)
        {
            _hud.SetItemSearch(query);
            string[] composeFilters = { string.Empty, "water", "work", "price", "quantity" };
            string[] composeSorts = { string.Empty, "name", "priceAsc", "priceDesc" };
            int[][] composeOrders = { defaultOrder, nameOrder, priceAscOrder, priceDescOrder };
            int expectedMatchCount = NameMatchCount(query);
            for (int f = 0; f < composeFilters.Length; f++)
            {
                for (int s = 0; s < composeSorts.Length; s++)
                {
                    _hud.SetItemFilter(composeFilters[f]);
                    _hud.SetItemSort(composeSorts[s]);
                    int expectedVisible = 0;
                    bool rowsOk = true;
                    for (int i = 0; i < total; i++)
                    {
                        bool hit = NameMatches(itemNames[i], query);
                        bool visible = hit && FilterOk(i, composeFilters[f]);
                        if (visible)
                        {
                            expectedVisible++;
                        }

                        rowsOk &= _hud.ItemRowVisible(itemIds[i]) == visible;
                    }

                    var visibleIds = new List<string>();
                    for (int pos = 0; pos < total; pos++)
                    {
                        string id = _hud.ItemRowIdAt(pos);
                        if (id.Length > 0 && _hud.ItemRowVisible(id))
                        {
                            visibleIds.Add(id);
                        }
                    }

                    var expectedIds = new List<string>();
                    for (int pos = 0; pos < total; pos++)
                    {
                        int idx = composeOrders[s][pos];
                        if (NameMatches(itemNames[idx], query) && FilterOk(idx, composeFilters[f]))
                        {
                            expectedIds.Add(itemIds[idx]);
                        }
                    }

                    composeOk &= _hud.ItemSearchMatchCount == expectedMatchCount
                        && _hud.ItemSearch == query
                        && _hud.ItemSort == composeSorts[s]
                        && _hud.ItemFilter == composeFilters[f]
                        && _hud.ItemVisibleRowCount == expectedVisible
                        && _hud.ItemRowCount == total
                        && rowsOk
                        && string.Join(",", visibleIds) == string.Join(",", expectedIds);
                }
            }

            _hud.SetItemSearch(string.Empty);
            _hud.SetItemFilter(string.Empty);
            _hud.SetItemSort(string.Empty);
        }

        noCommandOk &= NoCommandUnchanged();

        // restore：关面板再开保持当前档；Refresh 不丢档；Cycle 走一档；
        // 最后回默认并确认可见数与关闭态。
        bool restoreOk = true;
        _hud.SetItemSort("priceDesc");
        _hud.OpenActions();
        _hud.OpenItems();
        restoreOk &= _hud.ItemSort == "priceDesc"
            && LabelIs("排序：单价↓")
            && OrderOk(priceDescOrder);
        _hud.SetItemSort("name");
        _hud.RefreshItems();
        restoreOk &= _hud.ItemSort == "name"
            && LabelIs("排序：名称")
            && OrderOk(nameOrder);
        _hud.CycleItemSort();
        restoreOk &= _hud.ItemSort == "priceAsc"
            && LabelIs("排序：单价↑")
            && OrderOk(priceAscOrder);
        _hud.SetItemSort(string.Empty);
        restoreOk &= _hud.ItemSort == string.Empty
            && LabelIs("排序：默认")
            && OrderOk(defaultOrder)
            && _hud.ItemVisibleRowCount == total;
        _hud.OpenActions();
        restoreOk &= !_hud.ItemPanelOpen;

        noCommandOk &= NoCommandUnchanged();

        _hud.SetItemSearch(string.Empty);
        _hud.SetItemFilter(string.Empty);
        _hud.SetItemSort(string.Empty);
        _hud.RefreshItems();
        _hud.OpenActions();

        _simHost.ItemBought -= onBought;
        _simHost.ItemUsed -= onUsed;
        _hud.ItemBuyRequested -= onHudBuy;
        _hud.ItemUseRequested -= onHudUse;
        _hud.ItemUseAtRequested -= onHudUseAt;
        if (itemPanelNode is not null)
        {
            itemPanelNode.ItemBuyRequested -= onPanelBuy;
            itemPanelNode.ItemUseRequested -= onPanelUse;
            itemPanelNode.ItemUseAtRequested -= onPanelUseAt;
            itemPanelNode.ItemDetailRequested -= onPanelDetail;
            itemPanelNode.NextStepRequested -= onPanelNextStep;
        }

        bool ok = fieldOk
            && labelOk
            && cycleOk
            && orderOk
            && composeOk
            && noCommandOk
            && restoreOk;
        report = "itemSort: field=" + fieldOk
            + " label=" + labelOk
            + " cycle=" + cycleOk
            + " order=" + orderOk
            + " compose=" + composeOk
            + " noCommand=" + noCommandOk
            + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        if (total == 0)
        {
            report += "itemSortNote: total=0 order skipped\n";
        }

        if (composeSkipped)
        {
            report += "itemSortNote: compose skipped (no distinguishable query)\n";
        }

        return ok;
    }
}
