using System;
using System.Collections.Generic;
using Funfun.Game.Sim;
using Funfun.Game.UI;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 98 项 smoke：道具面板类型筛选（全部 / 浇水 / 工量 / 加价 / 增产）+ 与名称搜索叠加
    /// + 筛选空态「看全部」。期望值全部从现场 sim.Content.Items 逐条计算，不写死条数与类型存在性；
    /// 整段零命令、不改金币/库存/选中地块。
    /// </summary>
    private bool RunItemFilterSmoke(out string report)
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

        static string KindLabel(string key) => key switch
        {
            "water" => "浇水",
            "work" => "工量",
            "price" => "加价",
            "quantity" => "增产",
            _ => "全部",
        };

        static bool NameMatches(string? name, string normalizedQuery) =>
            normalizedQuery.Length == 0
            || (name ?? string.Empty).ToLowerInvariant()
                .Contains(normalizedQuery, StringComparison.Ordinal);

        var rowIds = new string[total];
        var rowNames = new string[total];
        var rowKindKeys = new string[total];
        var kindCounts = new Dictionary<string, int>();
        for (int handle = 0; handle < total; handle++)
        {
            ItemDef definition = items[handle];
            string key = KindKey(definition.Kind);
            rowIds[handle] = definition.Id;
            rowNames[handle] = definition.Name ?? string.Empty;
            rowKindKeys[handle] = key;
            kindCounts[key] = kindCounts.TryGetValue(key, out int count) ? count + 1 : 1;
        }

        int CountOfKind(string key) => kindCounts.TryGetValue(key, out int count) ? count : 0;

        // 面板里实际出现的类型档：固定按 ItemKind 枚举顺序（Water → Work → Price → Quantity）。
        ItemKind[] kindOrder =
        {
            ItemKind.Water,
            ItemKind.Work,
            ItemKind.Price,
            ItemKind.Quantity,
        };
        var kindKeys = new List<string>();
        var kindExpectedCounts = new List<int>();
        for (int k = 0; k < kindOrder.Length; k++)
        {
            string key = KindKey(kindOrder[k]);
            int count = CountOfKind(key);
            if (count > 0)
            {
                kindKeys.Add(key);
                kindExpectedCounts.Add(count);
            }
        }

        int expectedTabs = 1 + kindKeys.Count;
        var expectedLabels = new string[expectedTabs];
        expectedLabels[0] = "全部";
        for (int t = 0; t < kindKeys.Count; t++)
        {
            expectedLabels[t + 1] = KindLabel(kindKeys[t]);
        }

        // 整段事件计数：道具面板的类型筛选 / 搜索 / 空态动作一律不得发命令。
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

        _hud.OpenItems();
        _hud.SetItemFilter(string.Empty);
        _hud.SetItemSearch(string.Empty);
        _hud.RefreshItems();
        SettleItemPanelLayoutForSmoke();

        const string panelPath = "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ItemPanel";
        Control? panel = _hud.GetNodeOrNull<Control>(panelPath);
        Control? header = _hud.GetNodeOrNull<Control>(panelPath + "/ItemHeader");
        Control? searchRow = _hud.GetNodeOrNull<Control>(panelPath + "/ItemSearchRow");
        Control? filterRow = _hud.GetNodeOrNull<Control>(panelPath + "/ItemFilterRow");
        Control? scroll = _hud.GetNodeOrNull<Control>(panelPath + "/ItemScroll");
        Control? rows = _hud.GetNodeOrNull<Control>(panelPath + "/ItemScroll/ItemRows");

        Rect2 panelRect = panel?.GetGlobalRect() ?? default;
        bool InsidePanel(Rect2 inner) =>
            inner.Position.X >= panelRect.Position.X - 0.5f
            && inner.Position.Y >= panelRect.Position.Y - 0.5f
            && inner.End.X <= panelRect.End.X + 0.5f
            && inner.End.Y <= panelRect.End.Y + 0.5f;

        Rect2 searchRowRect = searchRow?.GetGlobalRect() ?? default;
        Rect2 filterRowRect = filterRow?.GetGlobalRect() ?? default;
        Rect2 scrollRect = scroll?.GetGlobalRect() ?? default;

        // 基线：筛选/搜索前的每行文案、可用性与校验结果；整段前后核对不改状态。
        long baselineGold = GoldOf(sim);
        int baselineCount = items.Count;
        string baselineTarget = _hud.ItemTargetLabel;
        var baselineLabel = new string[total];
        var baselineBuyEnabled = new bool[total];
        var baselineUseEnabled = new bool[total];
        var baselineUseAtEnabled = new bool[total];
        var baselineBuyOk = new bool[total];
        var baselineBuyErr = new CommandError[total];
        var baselineUseOk = new bool[total];
        var baselineUseErr = new CommandError[total];
        var baselineInventory = new int[total];
        for (int handle = 0; handle < total; handle++)
        {
            string id = rowIds[handle];
            baselineLabel[handle] = _hud.ItemInventoryLabel(id);
            baselineBuyEnabled[handle] = _hud.ItemBuyEnabled(id);
            baselineUseEnabled[handle] = _hud.ItemUseEnabled(id);
            baselineUseAtEnabled[handle] = _hud.ItemUseAtEnabled(id);
            CommandResult buyCheck = _simHost.ValidateBuyItem(id);
            baselineBuyOk[handle] = buyCheck.IsSuccess;
            baselineBuyErr[handle] = buyCheck.Error;
            CommandResult useCheck = _simHost.ValidateUseItem(id);
            baselineUseOk[handle] = useCheck.IsSuccess;
            baselineUseErr[handle] = useCheck.Error;
            items.TryGet(id, out _, out int itemHandle);
            baselineInventory[handle] = sim.Rules.Inventory.CountItems(itemHandle);
        }

        bool NoCommandUnchanged()
        {
            if (boughtEvents != 0
                || usedEvents != 0
                || GoldOf(sim) != baselineGold
                || sim.Content.Items.Count != baselineCount
                || _hud.ItemTargetLabel != baselineTarget)
            {
                return false;
            }

            for (int handle = 0; handle < baselineCount; handle++)
            {
                string id = rowIds[handle];
                CommandResult buyCheck = _simHost.ValidateBuyItem(id);
                CommandResult useCheck = _simHost.ValidateUseItem(id);
                items.TryGet(id, out _, out int itemHandle);
                if (sim.Rules.Inventory.CountItems(itemHandle) != baselineInventory[handle]
                    || buyCheck.IsSuccess != baselineBuyOk[handle]
                    || buyCheck.Error != baselineBuyErr[handle]
                    || useCheck.IsSuccess != baselineUseOk[handle]
                    || useCheck.Error != baselineUseErr[handle])
                {
                    return false;
                }
            }

            return true;
        }

        bool noCommandOk = NoCommandUnchanged();

        bool defaultPressedOk = _hud.ItemFilterPressedAt(0);
        for (int i = 1; i < expectedTabs; i++)
        {
            defaultPressedOk &= !_hud.ItemFilterPressedAt(i);
        }

        // field：筛选行位于 ItemSearchRow 与 ItemScroll 之间；默认「全部」按下；
        // 按钮为 TouchTarget、依次「全部」+ 枚举顺序类型名，尺寸 88/112×56 且在面板内。
        bool fieldOk = panel is not null
            && header is not null
            && searchRow is not null
            && scroll is not null
            && filterRow is not null
            && rows is not null
            && filterRow is HBoxContainer
            && _hud.ItemFilterRowNode == filterRow
            && filterRow.GetParent() == panel
            && header.GetIndex() < searchRow.GetIndex()
            && searchRow.GetIndex() < filterRow.GetIndex()
            && filterRow.GetIndex() < scroll.GetIndex()
            && searchRowRect.Size.Y > 0f
            && filterRowRect.Size.Y > 0f
            && filterRowRect.Size.Y <= 56.5f
            && filterRowRect.Position.Y >= searchRowRect.End.Y - 0.5f
            && filterRowRect.End.Y <= scrollRect.Position.Y + 0.5f
            && _hud.ItemFilterTabs == expectedTabs
            && _hud.ItemFilter == string.Empty
            && defaultPressedOk
            && _hud.ItemVisibleRowCount == total
            && _hud.ItemRowCount == total
            && _hud.ItemRowCount == items.Count
            && !_hud.ItemFilterEmpty
            && !_hud.ItemFilterEmptyVisible
            && !_hud.ItemSearchEmptyVisible;
        for (int i = 0; i < expectedTabs; i++)
        {
            Button button = _hud.ItemFilterButton(i);
            float expectedWidth = i == 0 ? 88f : 112f;
            fieldOk &= button is TouchTarget
                && _hud.ItemFilterTextAt(i) == expectedLabels[i]
                && button.Text == expectedLabels[i]
                && button.GetParent() == filterRow
                && button.Size.X >= expectedWidth - 0.5f
                && button.Size.Y >= 56f - 0.5f
                && InsidePanel(button.GetGlobalRect());
        }

        // tabs：走 Pressed 真实信号逐个切档；命中 0 行档断言显示筛选空态。
        bool tabsOk = true;
        for (int t = 0; t < kindKeys.Count; t++)
        {
            int index = t + 1;
            _hud.PressItemFilter(index);
            bool pressedOk = _hud.ItemFilterPressedAt(index);
            for (int other = 0; other < expectedTabs; other++)
            {
                if (other != index)
                {
                    pressedOk &= !_hud.ItemFilterPressedAt(other);
                }
            }

            int expectedCount = kindExpectedCounts[t];
            bool countOk = expectedCount > 0
                ? _hud.ItemVisibleRowCount == expectedCount && !_hud.ItemFilterEmptyVisible
                : _hud.ItemVisibleRowCount == 0
                    && _hud.ItemFilterEmpty
                    && _hud.ItemFilterEmptyVisible;
            tabsOk &= _hud.ItemFilter == kindKeys[t]
                && pressedOk
                && countOk
                && _hud.ItemRowCount == total;
        }

        _hud.PressItemFilter(0);
        tabsOk &= _hud.ItemFilter == string.Empty
            && _hud.ItemFilterPressedAt(0)
            && _hud.ItemVisibleRowCount == total
            && _hud.ItemRowCount == total
            && !_hud.ItemFilterEmptyVisible;
        for (int i = 1; i < expectedTabs; i++)
        {
            tabsOk &= !_hud.ItemFilterPressedAt(i);
        }

        // filter：逐条核对行显隐（只读 ItemDef.Kind）；每行可用性与持有数文案隐藏行照算。
        bool rowsUnchangedOk = true;
        bool KindFilterCheck(string key)
        {
            _hud.SetItemFilter(key);
            bool ok = _hud.ItemFilter == key
                && _hud.ItemVisibleRowCount == CountOfKind(key)
                && _hud.ItemRowCount == total;
            for (int handle = 0; handle < total; handle++)
            {
                string id = rowIds[handle];
                ok &= _hud.ItemRowVisible(id) == (rowKindKeys[handle] == key);
                rowsUnchangedOk &= _hud.ItemBuyEnabled(id) == baselineBuyEnabled[handle]
                    && _hud.ItemUseEnabled(id) == baselineUseEnabled[handle]
                    && _hud.ItemUseAtEnabled(id) == baselineUseAtEnabled[handle]
                    && _hud.ItemInventoryLabel(id) == baselineLabel[handle];
            }

            return ok;
        }

        bool filterOk = KindFilterCheck("water")
            && KindFilterCheck("work")
            && KindFilterCheck("price")
            && KindFilterCheck("quantity")
            && rowsUnchangedOk;
        _hud.SetItemFilter("invalid_key");
        filterOk &= _hud.ItemFilter == string.Empty
            && _hud.ItemVisibleRowCount == total
            && _hud.ItemRowCount == total;
        _hud.SetItemFilter("  ");
        filterOk &= _hud.ItemFilter == string.Empty
            && _hud.ItemVisibleRowCount == total
            && _hud.ItemRowCount == total;

        // combined：取第一条有名称道具名的前 2 字作查询，与每个类型档叠加核对交集行数。
        string query = string.Empty;
        for (int handle = 0; handle < total && query.Length == 0; handle++)
        {
            string name = rowNames[handle].Trim();
            if (name.Length > 0)
            {
                query = name.Length >= 2 ? name.Substring(0, 2) : name;
            }
        }

        string normalizedQuery = query.Trim().ToLowerInvariant();
        var nameHits = new bool[total];
        int nameHitCount = 0;
        if (normalizedQuery.Length > 0)
        {
            for (int handle = 0; handle < total; handle++)
            {
                nameHits[handle] = NameMatches(rowNames[handle], normalizedQuery);
                if (nameHits[handle])
                {
                    nameHitCount++;
                }
            }
        }

        bool combinedOk = true;
        if (query.Length > 0)
        {
            _hud.SetItemSearch(query);
            combinedOk = nameHitCount > 0
                && _hud.ItemSearch == normalizedQuery
                && _hud.ItemVisibleRowCount == nameHitCount
                && _hud.ItemSearchMatchCount == nameHitCount
                && _hud.ItemRowCount == total
                && !_hud.ItemFilterEmptyVisible
                && !_hud.ItemSearchEmptyVisible;
            for (int t = 0; t < kindKeys.Count; t++)
            {
                string key = kindKeys[t];
                int expectedIntersection = 0;
                for (int handle = 0; handle < total; handle++)
                {
                    if (nameHits[handle] && rowKindKeys[handle] == key)
                    {
                        expectedIntersection++;
                    }
                }

                _hud.SetItemFilter(key);
                combinedOk &= _hud.ItemFilter == key
                    && _hud.ItemVisibleRowCount == expectedIntersection
                    && _hud.ItemRowCount == total
                    && (expectedIntersection > 0
                        ? !_hud.ItemFilterEmptyVisible
                        : _hud.ItemFilterEmpty
                            && _hud.ItemFilterEmptyVisible
                            && !_hud.ItemSearchEmptyVisible);
            }

            _hud.SetItemFilter(string.Empty);
            combinedOk &= _hud.ItemVisibleRowCount == nameHitCount
                && !_hud.ItemFilterEmptyVisible;
            _hud.ClearItemSearch();
            combinedOk &= _hud.ItemSearch == string.Empty
                && _hud.ItemFilter == string.Empty
                && _hud.ItemVisibleRowCount == total
                && !_hud.ItemSearchEmptyVisible;
        }

        // empty：筛选空态节点挂 ItemPanel 自身、不进 ItemRows。
        // 有现场 0 行的类型档就切该档断言；否则（当前 dev 内容四类都有行）用
        // 「搜索命中某名称 ∩ 切到名称零命中的类型档」复现同一空态语义。
        int zeroTabIndex = -1;
        string zeroTabKey = string.Empty;
        for (int t = 0; t < kindKeys.Count; t++)
        {
            if (kindExpectedCounts[t] == 0)
            {
                zeroTabIndex = t + 1;
                zeroTabKey = kindKeys[t];
                break;
            }
        }

        string emptyQuery = string.Empty;
        string emptyKey = string.Empty;
        int emptyQueryHits = 0;
        if (zeroTabIndex < 0)
        {
            for (int handle = 0; handle < total && emptyQuery.Length == 0; handle++)
            {
                string candidate = rowNames[handle].Trim();
                if (candidate.Length == 0)
                {
                    continue;
                }

                string candidateNormalized = candidate.ToLowerInvariant();
                for (int t = 0; t < kindKeys.Count; t++)
                {
                    string key = kindKeys[t];
                    int hits = 0;
                    int intersection = 0;
                    for (int other = 0; other < total; other++)
                    {
                        if (!NameMatches(rowNames[other], candidateNormalized))
                        {
                            continue;
                        }

                        hits++;
                        if (rowKindKeys[other] == key)
                        {
                            intersection++;
                        }
                    }

                    if (hits > 0 && intersection == 0)
                    {
                        emptyQuery = candidate;
                        emptyKey = key;
                        emptyQueryHits = hits;
                        break;
                    }
                }
            }
        }

        Control? filterEmptyNode = _hud.GetNodeOrNull<Control>(panelPath + "/EmptyStateFilter");
        bool emptyOk = filterEmptyNode is EmptyState
            && panel is not null
            && filterEmptyNode.GetParent() == panel
            && rows is not null
            && rows.GetNodeOrNull("EmptyStateFilter") is null
            && rows.GetChildCount() == total
            && _hud.ItemFilterEmptyText == "这一类的道具还没有"
            && _hud.ItemFilterEmptyActionText == "看全部"
            && _hud.ItemFilterEmptyActionNode is not null;
        if (zeroTabIndex >= 0)
        {
            _hud.SetItemFilter(zeroTabKey);
            emptyOk &= filterEmptyNode is not null
                && filterEmptyNode.Visible
                && filterEmptyNode.IsVisibleInTree()
                && _hud.ItemFilterEmpty
                && _hud.ItemFilterEmptyVisible
                && _hud.ItemVisibleRowCount == 0;
            _hud.SetItemFilter(string.Empty);
            emptyOk &= filterEmptyNode is not null
                && !filterEmptyNode.Visible
                && !_hud.ItemFilterEmpty
                && !_hud.ItemFilterEmptyVisible
                && _hud.ItemVisibleRowCount == total;
        }
        else if (emptyQuery.Length > 0)
        {
            _hud.SetItemFilter(emptyKey);
            _hud.SetItemSearch(emptyQuery);
            emptyOk &= filterEmptyNode is not null
                && filterEmptyNode.Visible
                && filterEmptyNode.IsVisibleInTree()
                && _hud.ItemFilterEmpty
                && _hud.ItemFilterEmptyVisible
                && _hud.ItemVisibleRowCount == 0
                && _hud.ItemSearchMatchCount == emptyQueryHits
                && !_hud.ItemSearchEmptyVisible;
            _hud.SetItemFilter(string.Empty);
            _hud.ClearItemSearch();
            emptyOk &= filterEmptyNode is not null
                && !filterEmptyNode.Visible
                && !_hud.ItemFilterEmpty
                && !_hud.ItemFilterEmptyVisible
                && _hud.ItemVisibleRowCount == total;
        }
        else
        {
            _hud.SetItemFilter(string.Empty);
            emptyOk &= filterEmptyNode is not null
                && !filterEmptyNode.Visible
                && !_hud.ItemFilterEmpty
                && !_hud.ItemFilterEmptyVisible
                && _hud.ItemVisibleRowCount == total;
        }

        // searchEmpty：搜索空优先级高于筛选空，筛选空态不显示；清搜索后回该档正常可见数。
        bool searchEmptyOk;
        if (kindKeys.Count > 0)
        {
            string probeKey = kindKeys[0];
            _hud.SetItemFilter(probeKey);
            _hud.SetItemSearch("__none__");
            searchEmptyOk = _hud.ItemSearchEmpty
                && _hud.ItemSearchEmptyVisible
                && _hud.ItemVisibleRowCount == 0
                && !_hud.ItemFilterEmpty
                && !_hud.ItemFilterEmptyVisible
                && _hud.ItemSearchMatchCount == 0
                && _hud.ItemRowCount == total;
            _hud.ClearItemSearch();
            searchEmptyOk &= _hud.ItemFilter == probeKey
                && _hud.ItemVisibleRowCount == kindExpectedCounts[0]
                && !_hud.ItemSearchEmptyVisible
                && !_hud.ItemFilterEmptyVisible;
        }
        else
        {
            _hud.SetItemFilter(string.Empty);
            _hud.SetItemSearch("__none__");
            searchEmptyOk = _hud.ItemVisibleRowCount == 0
                && !_hud.ItemFilterEmptyVisible
                && _hud.ItemSearchEmpty == (total > 0);
            _hud.ClearItemSearch();
            searchEmptyOk &= _hud.ItemVisibleRowCount == total && !_hud.ItemSearchEmptyVisible;
        }

        // action：筛选空态「看全部」只复位类型筛选回「全部」，不清搜索词。
        bool actionOk = true;
        if (zeroTabIndex >= 0)
        {
            _hud.SetItemFilter(zeroTabKey);
            _hud.PressItemFilterEmptyAction();
            actionOk = _hud.ItemFilter == string.Empty
                && _hud.ItemFilterPressedAt(0)
                && _hud.ItemVisibleRowCount == _hud.ItemRowCount
                && _hud.ItemRowCount == total
                && !_hud.ItemFilterEmpty
                && !_hud.ItemFilterEmptyVisible;
            for (int i = 1; i < expectedTabs; i++)
            {
                actionOk &= !_hud.ItemFilterPressedAt(i);
            }
        }
        else if (emptyQuery.Length > 0)
        {
            _hud.SetItemFilter(emptyKey);
            _hud.SetItemSearch(emptyQuery);
            string emptyNormalized = emptyQuery.Trim().ToLowerInvariant();
            _hud.PressItemFilterEmptyAction();
            actionOk = _hud.ItemFilter == string.Empty
                && _hud.ItemFilterPressedAt(0)
                && _hud.ItemSearch == emptyNormalized
                && _hud.ItemVisibleRowCount == emptyQueryHits
                && emptyQueryHits > 0
                && _hud.ItemSearchMatchCount == emptyQueryHits
                && !_hud.ItemFilterEmpty
                && !_hud.ItemFilterEmptyVisible
                && !_hud.ItemSearchEmptyVisible;
            for (int i = 1; i < expectedTabs; i++)
            {
                actionOk &= !_hud.ItemFilterPressedAt(i);
            }

            _hud.ClearItemSearch();
            actionOk &= _hud.ItemFilter == string.Empty
                && _hud.ItemVisibleRowCount == total
                && _hud.ItemSearch == string.Empty;
        }

        noCommandOk &= NoCommandUnchanged();

        // restore：复位筛选与搜索并收面板。
        _hud.SetItemFilter(string.Empty);
        _hud.ClearItemSearch();
        _hud.RefreshItems();
        bool restoreOk = _hud.ItemFilter == string.Empty
            && _hud.ItemFilterPressedAt(0)
            && _hud.ItemVisibleRowCount == total
            && _hud.ItemRowCount == total
            && !_hud.ItemFilterEmpty
            && !_hud.ItemFilterEmptyVisible
            && !_hud.ItemSearchEmpty
            && !_hud.ItemSearchEmptyVisible
            && _hud.ItemSearch == string.Empty;
        _hud.OpenActions();
        restoreOk &= !_hud.ItemPanelOpen;
        noCommandOk &= NoCommandUnchanged();

        _simHost.ItemBought -= onBought;
        _simHost.ItemUsed -= onUsed;

        bool ok = fieldOk
            && tabsOk
            && filterOk
            && combinedOk
            && emptyOk
            && searchEmptyOk
            && actionOk
            && noCommandOk
            && restoreOk;
        report = "itemFilter: field=" + fieldOk
            + " tabs=" + tabsOk
            + " filter=" + filterOk
            + " combined=" + combinedOk
            + " empty=" + emptyOk
            + " searchEmpty=" + searchEmptyOk
            + " action=" + actionOk
            + " noCommand=" + noCommandOk
            + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        return ok;
    }

    /// <summary>
    /// 无帧 smoke 环境下强制完成一次道具面板容器布局（仅测试夹具，不改生产几何/落点口径）。
    /// </summary>
    private void SettleItemPanelLayoutForSmoke()
    {
        Control safe = _hud.GetNode<Control>("SafeMargin");
        Control vbox = _hud.GetNode<Control>("SafeMargin/VBox");
        Control actionBar = _hud.GetNode<Control>("SafeMargin/VBox/ActionBar");
        Control bottomVBox = actionBar.GetNode<Control>("BottomVBox");
        Control panelBody = bottomVBox.GetNode<Control>("PanelBody");
        Control panel = panelBody.GetNode<Control>("ItemPanel");
        Control header = panel.GetNode<Control>("ItemHeader");
        Control searchRow = panel.GetNode<Control>("ItemSearchRow");
        Control filterRow = panel.GetNode<Control>("ItemFilterRow");
        Control scroll = panel.GetNode<Control>("ItemScroll");
        Control rows = scroll.GetNode<Control>("ItemRows");
        safe.Notification((int)Container.NotificationSortChildren);
        vbox.Notification((int)Container.NotificationSortChildren);
        actionBar.Notification((int)Container.NotificationSortChildren);
        bottomVBox.Notification((int)Container.NotificationSortChildren);
        panelBody.Notification((int)Container.NotificationSortChildren);
        panel.Notification((int)Container.NotificationSortChildren);
        header.Notification((int)Container.NotificationSortChildren);
        searchRow.Notification((int)Container.NotificationSortChildren);
        filterRow.Notification((int)Container.NotificationSortChildren);
        scroll.Notification((int)Container.NotificationSortChildren);
        rows.UpdateMinimumSize();
        header.UpdateMinimumSize();
        searchRow.UpdateMinimumSize();
        filterRow.UpdateMinimumSize();
        scroll.UpdateMinimumSize();
        panel.UpdateMinimumSize();
    }
}
