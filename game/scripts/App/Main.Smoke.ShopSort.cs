using System;
using System.Collections.Generic;
using Funfun.Game.Sim;
using Funfun.Game.UI;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 110 项 smoke：商店（动物）面板排序切换（默认 / 名称 / 买价↑ / 买价↓）。
    /// 期望顺序全部从现场 live.Content.Animals 的 Name / BuyCost 与内容表原索引逐条现算，
    /// 不写死条数、名称或顺序；排序只改 _rowBox 子节点顺序，与搜索 / 筛选叠加；
    /// 整段零命令、不发购买/详情/关闭/下一步与商店请求信号，
    /// 不改金币 / 实体 / 已养数 / 行文案与购买按钮可用性 / 标题 / 引导与存档。
    /// </summary>
    private bool RunShopSortSmoke(ISimulation live, out string report)
    {
        const string panelPath = "SafeMargin/VBox/InfoSlot/ShopPanel";
        const string vboxPath = panelPath + "/ShopVBox";
        const string headerPath = vboxPath + "/HeaderRow";
        const string titlePath = headerPath + "/ShopTitle";
        const string goldPath = headerPath + "/ShopGoldLabel";
        const string sortPath = headerPath + "/ShopSortButton";
        const string closePath = headerPath + "/ShopCloseButton";
        const string searchRowPath = vboxPath + "/ShopSearchRow";
        const string filterRowPath = vboxPath + "/ShopFilterRow";

        IContentTable<AnimalDef> animals = live.Content.Animals;
        int animalTotal = animals.Count;

        var animalIds = new string[animalTotal];
        var animalNames = new string[animalTotal];
        var animalCosts = new long[animalTotal];
        var valid = new bool[animalTotal];
        var canBuy = new bool[animalTotal];
        var handles = new int[animalTotal];
        int allCount = 0;
        for (int i = 0; i < animalTotal; i++)
        {
            animalIds[i] = animals[i].Id;
            animalNames[i] = animals[i].Name ?? string.Empty;
            animalCosts[i] = animals[i].BuyCost;
            valid[i] = animals.TryGet(animalIds[i], out AnimalDef? def_i, out int handle_i)
                && def_i is not null;
            handles[i] = valid[i] ? handle_i : -1;
            canBuy[i] = valid[i] && _simHost.ValidateBuyAnimal(animalIds[i]).IsSuccess;
            if (valid[i])
            {
                allCount++;
            }
        }

        int[] BuildOrder(Comparison<int> compare)
        {
            var list = new List<int>(animalTotal);
            for (int i = 0; i < animalTotal; i++)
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
                animalNames[a].ToLowerInvariant(),
                animalNames[b].ToLowerInvariant());
            if (primary != 0)
            {
                return primary;
            }

            int exact = string.CompareOrdinal(animalNames[a], animalNames[b]);
            return exact != 0 ? exact : a.CompareTo(b);
        });
        int[] costAscOrder = BuildOrder((a, b) =>
        {
            int primary = animalCosts[a].CompareTo(animalCosts[b]);
            return primary != 0 ? primary : a.CompareTo(b);
        });
        int[] costDescOrder = BuildOrder((a, b) =>
        {
            int primary = animalCosts[b].CompareTo(animalCosts[a]);
            return primary != 0 ? primary : a.CompareTo(b);
        });

        bool NameHit(int i, string normalizedQuery) =>
            normalizedQuery.Length == 0
            || animalNames[i].ToLowerInvariant()
                .Contains(normalizedQuery, StringComparison.Ordinal);

        int NameMatchCount(string normalizedQuery)
        {
            int count = 0;
            for (int i = 0; i < animalTotal; i++)
            {
                if (NameHit(i, normalizedQuery))
                {
                    count++;
                }
            }

            return count;
        }

        bool KeyMatch(int i, string key) =>
            key.Length == 0
            || (key == "canBuy" && canBuy[i])
            || (key == "blocked" && valid[i] && !canBuy[i]);

        int hudBuyAnimalEvents = 0;
        int hudShopEvents = 0;
        int panelBuyEvents = 0;
        int panelDetailEvents = 0;
        int panelCloseEvents = 0;
        int panelNextStepEvents = 0;
        int simBoughtEvents = 0;

        Hud.BuyAnimalRequestedEventHandler onHudBuyAnimal = _ => hudBuyAnimalEvents++;
        Hud.ShopRequestedEventHandler onHudShop = () => hudShopEvents++;
        ShopPanel? shopPanelNode = _hud.GetNodeOrNull<ShopPanel>(panelPath);
        ShopPanel.BuyRequestedEventHandler onPanelBuy = _ => panelBuyEvents++;
        ShopPanel.AnimalDetailRequestedEventHandler onPanelDetail =
            _ => panelDetailEvents++;
        ShopPanel.CloseRequestedEventHandler onPanelClose = () => panelCloseEvents++;
        ShopPanel.NextStepRequestedEventHandler onPanelNextStep =
            _ => panelNextStepEvents++;
        void OnAnimalBought(int animalValue, int animalHandle) => simBoughtEvents++;

        _hud.BuyAnimalRequested += onHudBuyAnimal;
        _hud.ShopRequested += onHudShop;
        if (shopPanelNode is not null)
        {
            shopPanelNode.BuyRequested += onPanelBuy;
            shopPanelNode.AnimalDetailRequested += onPanelDetail;
            shopPanelNode.CloseRequested += onPanelClose;
            shopPanelNode.NextStepRequested += onPanelNextStep;
        }

        _simHost.AnimalBought += OnAnimalBought;

        _hud.SetShopSort(string.Empty);
        _hud.SetShopFilter(string.Empty);
        _hud.ClearShopSearch();
        _hud.OpenShop();
        _hud.ShopSortButtonNode.UpdateMinimumSize();
        SettleShopFilterLayoutForSmoke();
        _hud.RefreshShop();

        Control? panel = _hud.GetNodeOrNull<Control>(panelPath);
        Control? header = _hud.GetNodeOrNull<Control>(headerPath);
        Control? vbox = _hud.GetNodeOrNull<Control>(vboxPath);
        Label? title = _hud.GetNodeOrNull<Label>(titlePath);
        Label? goldLabel = _hud.GetNodeOrNull<Label>(goldPath);
        Button? sortButton = _hud.GetNodeOrNull<Button>(sortPath);
        Control? closeButton = _hud.GetNodeOrNull<Control>(closePath);
        HBoxContainer? searchRow = _hud.GetNodeOrNull<HBoxContainer>(searchRowPath);
        HBoxContainer? filterRow = _hud.GetNodeOrNull<HBoxContainer>(filterRowPath);
        Control? rows = _hud.GetNodeOrNull<Control>(vboxPath + "/ShopScroll/ShopRows");
        Control? scroll = _hud.GetNodeOrNull<Control>(vboxPath + "/ShopScroll");

        var ownedBefore = new int[animalTotal];
        var buyEnabledBefore = new bool[animalTotal];
        var infoBefore = new string[animalTotal];
        for (int i = 0; i < animalTotal; i++)
        {
            ownedBefore[i] = handles[i] >= 0
                ? live.Rules.Production.AnimalCount(handles[i])
                : 0;
            buyEnabledBefore[i] = _hud.ShopBuyEnabled(animalIds[i]);
            infoBefore[i] = _hud.ShopRowInfoText(animalIds[i]);
        }

        long baselineGold = GoldOf(live);
        int baselineAnimals = live.World.Count<Animal>();
        string baselineTitle = title?.Text ?? string.Empty;
        string baselineGoldLabel = goldLabel?.Text ?? string.Empty;
        string baselineGuidance = shopPanelNode?.GuidanceText ?? string.Empty;
        bool baselineGuidanceVisible = shopPanelNode is not null
            && shopPanelNode.GuidanceVisible;

        bool NoCommandUnchanged()
        {
            if (hudBuyAnimalEvents != 0
                || hudShopEvents != 0
                || panelBuyEvents != 0
                || panelDetailEvents != 0
                || panelCloseEvents != 0
                || panelNextStepEvents != 0
                || simBoughtEvents != 0
                || GoldOf(live) != baselineGold
                || live.World.Count<Animal>() != baselineAnimals
                || _hud.ShopRowCount != animalTotal
                || shopPanelNode is null
                || shopPanelNode.GuidanceText != baselineGuidance
                || shopPanelNode.GuidanceVisible != baselineGuidanceVisible
                || (title?.Text ?? string.Empty) != baselineTitle
                || (goldLabel?.Text ?? string.Empty) != baselineGoldLabel)
            {
                return false;
            }

            for (int i = 0; i < animalTotal; i++)
            {
                int ownedNow = handles[i] >= 0
                    ? live.Rules.Production.AnimalCount(handles[i])
                    : 0;
                if (ownedNow != ownedBefore[i]
                    || _hud.ShopBuyEnabled(animalIds[i]) != buyEnabledBefore[i]
                    || _hud.ShopRowInfoText(animalIds[i]) != infoBefore[i])
                {
                    return false;
                }
            }

            return true;
        }

        bool OrderOk(int[] expected)
        {
            if (_hud.ShopRowCount != animalTotal)
            {
                return false;
            }

            for (int pos = 0; pos < animalTotal; pos++)
            {
                if (_hud.ShopRowAnimalIdAt(pos) != animalIds[expected[pos]])
                {
                    return false;
                }
            }

            return _hud.ShopRowAnimalIdAt(animalTotal) == string.Empty
                && _hud.ShopRowAnimalIdAt(-1) == string.Empty
                && _hud.ShopRowAnimalIdAt(animalTotal + 5) == string.Empty;
        }

        bool LabelIs(string expected) =>
            sortButton is not null
            && _hud.ShopSortLabel == expected
            && sortButton.Text == expected;

        bool noCommandOk = NoCommandUnchanged();

        // field：排序按钮位于 HeaderRow 第 2 位（Title / Gold / Sort / Close），
        // 170×56 TouchTarget、默认文案「排序：默认」、面板内与同排不重叠；
        // 默认行序 = 内容表原序；搜索行 / 筛选行子数、面板高不变。
        Rect2 panelRect = panel?.GetGlobalRect() ?? default;
        bool InsidePanel(Rect2 inner) =>
            inner.Position.X >= panelRect.Position.X - 0.5f
            && inner.Position.Y >= panelRect.Position.Y - 0.5f
            && inner.End.X <= panelRect.End.X + 0.5f
            && inner.End.Y <= panelRect.End.Y + 0.5f;
        bool OverlapBeyondHalf(Rect2 a, Rect2 b) =>
            MathF.Min(a.End.X, b.End.X) - MathF.Max(a.Position.X, b.Position.X) > 0.5f
            && MathF.Min(a.End.Y, b.End.Y) - MathF.Max(a.Position.Y, b.Position.Y) > 0.5f;

        Rect2 sortRect = sortButton is not null ? sortButton.GetGlobalRect() : default;
        Rect2 headerRect = header is not null ? header.GetGlobalRect() : default;
        Rect2 goldRect = goldLabel is not null ? goldLabel.GetGlobalRect() : default;
        Rect2 closeRect = closeButton is not null ? closeButton.GetGlobalRect() : default;
        bool InsideHeader(Rect2 inner) =>
            inner.Position.X >= headerRect.Position.X - 0.5f
            && inner.Position.Y >= headerRect.Position.Y - 0.5f
            && inner.End.X <= headerRect.End.X + 0.5f
            && inner.End.Y <= headerRect.End.Y + 0.5f;

        bool headerOrderOk = header is not null
            && header.GetChildCount() == 4
            && header.GetChild(0).Name == "ShopTitle"
            && header.GetChild(1).Name == "ShopGoldLabel"
            && header.GetChild(2).Name == "ShopSortButton"
            && header.GetChild(3).Name == "ShopCloseButton"
            && title is not null && title.GetIndex() == 0
            && goldLabel is not null && goldLabel.GetIndex() == 1
            && sortButton is not null && sortButton.GetIndex() == 2
            && closeButton is not null && closeButton.GetIndex() == 3;

        bool defaultRowsOk = true;
        for (int i = 0; i < animalTotal; i++)
        {
            defaultRowsOk &= _hud.ShopRowVisible(animalIds[i]);
        }

        bool fieldOk = _hud.ShopSort == string.Empty
            && LabelIs("排序：默认")
            && sortButton is TouchTarget
            && sortButton is not null
            && sortButton.GetParent() == header
            && sortButton.Visible
            && sortButton.IsVisibleInTree()
            && sortButton.Text == "排序：默认"
            && sortButton.Size.X >= 170f - 0.5f
            && sortButton.Size.Y >= 56f - 0.5f
            && headerOrderOk
            && sortRect.Size.X > 0f
            && sortRect.Size.Y > 0f
            && InsidePanel(sortRect)
            && InsideHeader(sortRect)
            && !OverlapBeyondHalf(sortRect, goldRect)
            && !OverlapBeyondHalf(sortRect, closeRect)
            && _hud.ShopFilterRowNode is not null
            && _hud.ShopFilterRowNode.GetChildCount() == 3
            && searchRow is not null
            && searchRow.GetChildCount() == 2
            && filterRow is not null
            && filterRow == _hud.ShopFilterRowNode
            && filterRow.GetParent() == vbox
            && panel is not null
            && Mathf.Abs(panelRect.Size.Y - 452f) <= 1f
            && scroll is not null
            && rows is not null
            && OrderOk(defaultOrder)
            && _hud.ShopSearchMatchCount == allCount
            && _hud.ShopVisibleRowCount == allCount
            && _hud.ShopRowCount == animalTotal
            && defaultRowsOk;

        // label：四档文案 + 归一（大小写 / 空白 / 非法值 / null 一律回到默认）。
        bool labelOk = true;
        _hud.SetShopSort("name");
        labelOk &= _hud.ShopSort == "name" && LabelIs("排序：名称");
        _hud.SetShopSort("costAsc");
        labelOk &= _hud.ShopSort == "costAsc" && LabelIs("排序：买价↑");
        _hud.SetShopSort("costDesc");
        labelOk &= _hud.ShopSort == "costDesc" && LabelIs("排序：买价↓");
        _hud.SetShopSort(string.Empty);
        labelOk &= _hud.ShopSort == string.Empty && LabelIs("排序：默认");
        _hud.SetShopSort("NAME");
        labelOk &= _hud.ShopSort == "name" && LabelIs("排序：名称");
        _hud.SetShopSort(" CostAsc ");
        labelOk &= _hud.ShopSort == "costAsc" && LabelIs("排序：买价↑");
        _hud.SetShopSort("COSTDESC");
        labelOk &= _hud.ShopSort == "costDesc" && LabelIs("排序：买价↓");
        _hud.SetShopSort("qty");
        labelOk &= _hud.ShopSort == string.Empty && LabelIs("排序：默认");
        _hud.SetShopSort("  ");
        labelOk &= _hud.ShopSort == string.Empty && LabelIs("排序：默认");
        _hud.SetShopSort(null);
        labelOk &= _hud.ShopSort == string.Empty && LabelIs("排序：默认");
        _hud.SetShopSort("price");
        labelOk &= _hud.ShopSort == string.Empty && LabelIs("排序：默认");

        // cycle：真实 Pressed 信号链走一圈，再用 CycleShopSort 转发走一圈；
        // 每步断言档位 / 文案 / 视觉顺序。
        bool cycleOk = true;
        _hud.SetShopSort(string.Empty);
        cycleOk &= _hud.ShopSort == string.Empty;
        _hud.ShopSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.ShopSort == "name" && LabelIs("排序：名称")
            && OrderOk(nameOrder);
        _hud.ShopSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.ShopSort == "costAsc" && LabelIs("排序：买价↑")
            && OrderOk(costAscOrder);
        _hud.ShopSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.ShopSort == "costDesc" && LabelIs("排序：买价↓")
            && OrderOk(costDescOrder);
        _hud.ShopSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.ShopSort == string.Empty && LabelIs("排序：默认")
            && OrderOk(defaultOrder);
        _hud.CycleShopSort();
        cycleOk &= _hud.ShopSort == "name" && OrderOk(nameOrder);
        _hud.CycleShopSort();
        cycleOk &= _hud.ShopSort == "costAsc" && OrderOk(costAscOrder);
        _hud.CycleShopSort();
        cycleOk &= _hud.ShopSort == "costDesc" && OrderOk(costDescOrder);
        _hud.CycleShopSort();
        cycleOk &= _hud.ShopSort == string.Empty && LabelIs("排序：默认")
            && OrderOk(defaultOrder);

        // order：四档逐档断言视觉顺序、幂等重复、RefreshShop 后再收口；
        // 全程行数 / 命中数 / 可见数 / 逐行文案与购买可用性不变。
        bool orderOk = true;
        string[] sortKeys = { string.Empty, "name", "costAsc", "costDesc" };
        string[] sortLabels = { "排序：默认", "排序：名称", "排序：买价↑", "排序：买价↓" };
        int[][] sortOrders = { defaultOrder, nameOrder, costAscOrder, costDescOrder };
        for (int k = 0; k < sortKeys.Length; k++)
        {
            _hud.SetShopSort(sortKeys[k]);
            orderOk &= _hud.ShopSort == sortKeys[k]
                && LabelIs(sortLabels[k])
                && OrderOk(sortOrders[k])
                && _hud.ShopRowCount == animalTotal
                && _hud.ShopSearchMatchCount == allCount
                && _hud.ShopVisibleRowCount == allCount
                && !_hud.ShopSearchEmpty
                && !_hud.ShopFilterEmpty;
            for (int i = 0; i < animalTotal; i++)
            {
                orderOk &= _hud.ShopRowVisible(animalIds[i])
                    && _hud.ShopBuyEnabled(animalIds[i]) == buyEnabledBefore[i]
                    && _hud.ShopRowInfoText(animalIds[i]) == infoBefore[i];
            }

            _hud.SetShopSort(sortKeys[k]);
            orderOk &= _hud.ShopSort == sortKeys[k] && OrderOk(sortOrders[k]);
            _hud.RefreshShop();
            orderOk &= _hud.ShopSort == sortKeys[k] && OrderOk(sortOrders[k]);
        }

        // compose：排序与名称搜索 / 状态筛选叠加；可见行相对顺序必须等于对应 order 过滤后的序列。
        string query = string.Empty;
        for (int i = 0; i < animalTotal && query.Length == 0; i++)
        {
            string norm = animalNames[i].ToLowerInvariant().Trim();
            for (int len = 1; len <= norm.Length && query.Length == 0; len++)
            {
                string candidate = norm.Substring(0, len);
                int hits = NameMatchCount(candidate);
                if (hits > 0 && hits < animalTotal)
                {
                    query = candidate;
                }
            }
        }

        bool composeOk = true;
        bool composeSkipped = query.Length == 0;
        if (!composeSkipped)
        {
            _hud.SetShopSearch(query);
            string[] composeFilters = { string.Empty, "canBuy", "blocked" };
            string[] composeSorts = { string.Empty, "name", "costAsc", "costDesc" };
            int[][] composeOrders = { defaultOrder, nameOrder, costAscOrder, costDescOrder };
            int expectedMatchCount = NameMatchCount(query);
            for (int f = 0; f < composeFilters.Length; f++)
            {
                for (int s = 0; s < composeSorts.Length; s++)
                {
                    _hud.SetShopFilter(composeFilters[f]);
                    _hud.SetShopSort(composeSorts[s]);
                    int expectedVisible = 0;
                    bool rowsOk = true;
                    for (int i = 0; i < animalTotal; i++)
                    {
                        bool visible = NameHit(i, query) && KeyMatch(i, composeFilters[f]);
                        if (visible)
                        {
                            expectedVisible++;
                        }

                        rowsOk &= _hud.ShopRowVisible(animalIds[i]) == visible;
                    }

                    var visibleIds = new List<string>();
                    for (int pos = 0; pos < animalTotal; pos++)
                    {
                        string id = _hud.ShopRowAnimalIdAt(pos);
                        if (id.Length > 0 && _hud.ShopRowVisible(id))
                        {
                            visibleIds.Add(id);
                        }
                    }

                    var expectedIds = new List<string>();
                    for (int pos = 0; pos < animalTotal; pos++)
                    {
                        int idx = composeOrders[s][pos];
                        if (NameHit(idx, query) && KeyMatch(idx, composeFilters[f]))
                        {
                            expectedIds.Add(animalIds[idx]);
                        }
                    }

                    composeOk &= _hud.ShopSearchMatchCount == expectedMatchCount
                        && _hud.ShopSearch == query
                        && _hud.ShopSort == composeSorts[s]
                        && _hud.ShopFilter == composeFilters[f]
                        && _hud.ShopVisibleRowCount == expectedVisible
                        && rowsOk
                        && string.Join(",", visibleIds) == string.Join(",", expectedIds);
                }
            }

            _hud.ClearShopSearch();
            _hud.SetShopFilter(string.Empty);
            _hud.SetShopSort(string.Empty);
        }

        noCommandOk &= NoCommandUnchanged();

        // restore：关面板再开保持当前档；Refresh 不丢档；Cycle 走一档；
        // 最后回默认并确认可见数与关闭态。
        bool restoreOk = true;
        _hud.SetShopSort("costDesc");
        _hud.CloseShop();
        _hud.OpenShop();
        _hud.ShopSortButtonNode.UpdateMinimumSize();
        SettleShopFilterLayoutForSmoke();
        _hud.RefreshShop();
        restoreOk &= _hud.ShopSort == "costDesc"
            && LabelIs("排序：买价↓")
            && OrderOk(costDescOrder);
        _hud.SetShopSort("name");
        _hud.RefreshShop();
        restoreOk &= _hud.ShopSort == "name"
            && LabelIs("排序：名称")
            && OrderOk(nameOrder);
        _hud.CycleShopSort();
        restoreOk &= _hud.ShopSort == "costAsc"
            && LabelIs("排序：买价↑")
            && OrderOk(costAscOrder);
        _hud.SetShopSort(string.Empty);
        restoreOk &= _hud.ShopSort == string.Empty
            && LabelIs("排序：默认")
            && OrderOk(defaultOrder)
            && _hud.ShopVisibleRowCount == allCount;
        _hud.CloseShop();
        restoreOk &= !_hud.ShopOpen;

        _hud.SetShopSort(string.Empty);
        _hud.SetShopFilter(string.Empty);
        _hud.ClearShopSearch();
        _hud.RefreshShop();
        _hud.CloseShop();
        noCommandOk &= NoCommandUnchanged();

        _simHost.AnimalBought -= OnAnimalBought;
        _hud.BuyAnimalRequested -= onHudBuyAnimal;
        _hud.ShopRequested -= onHudShop;
        if (shopPanelNode is not null)
        {
            shopPanelNode.BuyRequested -= onPanelBuy;
            shopPanelNode.AnimalDetailRequested -= onPanelDetail;
            shopPanelNode.CloseRequested -= onPanelClose;
            shopPanelNode.NextStepRequested -= onPanelNextStep;
        }

        bool ok = fieldOk
            && labelOk
            && cycleOk
            && orderOk
            && composeOk
            && noCommandOk
            && restoreOk;
        report = "shopSort: field=" + fieldOk
            + " label=" + labelOk
            + " cycle=" + cycleOk
            + " order=" + orderOk
            + " compose=" + composeOk
            + " noCommand=" + noCommandOk
            + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        if (composeSkipped)
        {
            report += "shopSortNote: compose skipped (no distinguishable query)\n";
        }

        return ok;
    }
}
