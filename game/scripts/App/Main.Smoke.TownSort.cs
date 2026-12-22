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
    /// 第 115 项 smoke：城镇面板排序切换（默认 / 名称 / 费用↑ / 费用↓）。
    /// 期望顺序全部从现场 live.Content.Places / Investments 的 Id / Name / Cost 与内容表
    /// 原索引逐条现算，不写死条数、名称或顺序；排序只改 _placeList / _investmentList 子节点顺序，
    /// 与第 101 项名称搜索 / 第 104 项状态筛选叠加；整段零命令、不触发开放 / 入股 / 详情 /
    /// 关闭 / 下一步信号，不改金币 / 场所开放状态 / 份额 / 行文案 / 可用性 / 标题 / 金币标签。
    /// </summary>
    private bool RunTownSortSmoke(out string report)
    {
        const string panelPath = "SafeMargin/VBox/InfoSlot/TownPanel";
        const string vboxPath = panelPath + "/TownVBox";
        const string headerPath = vboxPath + "/HeaderRow";
        const string titlePath = headerPath + "/TownTitle";
        const string goldPath = headerPath + "/TownGoldLabel";
        const string scrollPath = vboxPath + "/TownScroll";

        ISimulation live = _simHost.Simulation;
        IContent content = live.Content;
        IContentTable<PlaceDef> places = content.Places;
        IContentTable<InvestmentDef> investments = content.Investments;
        int placeTotal = places.Count;
        int investmentTotal = investments.Count;
        int total = placeTotal + investmentTotal;

        static string Normalize(string? text) =>
            (text ?? string.Empty).Trim().ToLowerInvariant();

        static bool NameMatches(string? name, string normalizedQuery) =>
            normalizedQuery.Length == 0
            || (name ?? string.Empty).ToLowerInvariant()
                .Contains(normalizedQuery, StringComparison.Ordinal);

        var placeIds = new string[placeTotal];
        var placeNames = new string[placeTotal];
        var placeCosts = new long[placeTotal];
        var placeHandles = new int[placeTotal];
        var placeValid = new bool[placeTotal];
        var placeDone = new bool[placeTotal];
        var placeCanDo = new bool[placeTotal];
        for (int i = 0; i < placeTotal; i++)
        {
            string id = places[i].Id;
            placeIds[i] = id;
            placeHandles[i] = -1;
            if (places.TryGet(id, out PlaceDef? definition, out int handle)
                && handle >= 0
                && definition is not null)
            {
                placeValid[i] = true;
                placeHandles[i] = handle;
                placeNames[i] = definition.Name ?? string.Empty;
                placeCosts[i] = definition.Cost;
                placeDone[i] = live.Rules.Unlocks.IsPlaceOpened(handle);
                placeCanDo[i] = !placeDone[i] && _simHost.ValidateOpenPlace(id).IsSuccess;
            }
        }

        var investmentIds = new string[investmentTotal];
        var investmentNames = new string[investmentTotal];
        var investmentCosts = new long[investmentTotal];
        var investmentHandles = new int[investmentTotal];
        var investmentValid = new bool[investmentTotal];
        var investmentDone = new bool[investmentTotal];
        var investmentCanDo = new bool[investmentTotal];
        for (int i = 0; i < investmentTotal; i++)
        {
            string id = investments[i].Id;
            investmentIds[i] = id;
            investmentHandles[i] = -1;
            if (investments.TryGet(id, out InvestmentDef? definition, out int handle)
                && handle >= 0
                && definition is not null)
            {
                investmentValid[i] = true;
                investmentHandles[i] = handle;
                investmentNames[i] = definition.Name ?? string.Empty;
                investmentCosts[i] = definition.Cost;
                int shares = TownPanel.SharesOf(live, handle);
                investmentDone[i] = shares > 0 && definition.CostUpPercent <= 0;
                investmentCanDo[i] = !investmentDone[i]
                    && _simHost.ValidatePurchaseInvestment(id).IsSuccess;
            }
        }

        int[] BuildOrder(int count, Comparison<int> compare)
        {
            var list = new List<int>(count);
            for (int i = 0; i < count; i++)
            {
                list.Add(i);
            }

            list.Sort(compare);
            return list.ToArray();
        }

        int[] OrderFor(string[] names, long[] costs, string sort)
        {
            int count = names.Length;
            if (sort == "name")
            {
                return BuildOrder(count, (a, b) =>
                {
                    int primary = string.CompareOrdinal(
                        names[a].ToLowerInvariant(),
                        names[b].ToLowerInvariant());
                    if (primary != 0)
                    {
                        return primary;
                    }

                    int exact = string.CompareOrdinal(names[a], names[b]);
                    return exact != 0 ? exact : a.CompareTo(b);
                });
            }

            if (sort == "costAsc")
            {
                return BuildOrder(count, (a, b) =>
                {
                    int primary = costs[a].CompareTo(costs[b]);
                    return primary != 0 ? primary : a.CompareTo(b);
                });
            }

            if (sort == "costDesc")
            {
                return BuildOrder(count, (a, b) =>
                {
                    int primary = costs[b].CompareTo(costs[a]);
                    return primary != 0 ? primary : a.CompareTo(b);
                });
            }

            return BuildOrder(count, (a, b) => a.CompareTo(b));
        }

        int[] defaultPlaceOrder = OrderFor(placeNames, placeCosts, string.Empty);
        int[] namePlaceOrder = OrderFor(placeNames, placeCosts, "name");
        int[] costAscPlaceOrder = OrderFor(placeNames, placeCosts, "costAsc");
        int[] costDescPlaceOrder = OrderFor(placeNames, placeCosts, "costDesc");
        int[] defaultInvestmentOrder = OrderFor(investmentNames, investmentCosts, string.Empty);
        int[] nameInvestmentOrder = OrderFor(investmentNames, investmentCosts, "name");
        int[] costAscInvestmentOrder = OrderFor(investmentNames, investmentCosts, "costAsc");
        int[] costDescInvestmentOrder = OrderFor(investmentNames, investmentCosts, "costDesc");

        bool PlaceNameHit(int i, string normalizedQuery) =>
            placeValid[i] && NameMatches(placeNames[i], normalizedQuery);

        bool InvestmentNameHit(int i, string normalizedQuery) =>
            investmentValid[i] && NameMatches(investmentNames[i], normalizedQuery);

        int NameMatchCount(string normalizedQuery)
        {
            if (normalizedQuery.Length == 0)
            {
                return total;
            }

            int count = 0;
            for (int i = 0; i < placeTotal; i++)
            {
                if (PlaceNameHit(i, normalizedQuery))
                {
                    count++;
                }
            }

            for (int i = 0; i < investmentTotal; i++)
            {
                if (InvestmentNameHit(i, normalizedQuery))
                {
                    count++;
                }
            }

            return count;
        }

        bool PlaceFilterOk(int i, string key) =>
            key.Length == 0
            || (key == "done" && placeDone[i])
            || (key == "todo" && placeCanDo[i]);

        bool InvestmentFilterOk(int i, string key) =>
            key.Length == 0
            || (key == "done" && investmentDone[i])
            || (key == "todo" && investmentCanDo[i]);

        int hudOpenEvents = 0;
        int hudBuyEvents = 0;
        int panelOpenEvents = 0;
        int panelBuyEvents = 0;
        int panelPlaceDetailEvents = 0;
        int panelInvestmentDetailEvents = 0;
        int panelCloseEvents = 0;
        int panelNextStepEvents = 0;
        int simPlaceOpenedEvents = 0;
        int simInvestmentPurchasedEvents = 0;
        Hud.OpenPlaceRequestedEventHandler onHudOpen = _ => hudOpenEvents++;
        Hud.BuyInvestmentRequestedEventHandler onHudBuy = _ => hudBuyEvents++;
        TownPanel? townPanelNode = _hud.GetNodeOrNull<TownPanel>(panelPath);
        TownPanel.OpenPlaceRequestedEventHandler onPanelOpen = _ => panelOpenEvents++;
        TownPanel.BuyInvestmentRequestedEventHandler onPanelBuy = _ => panelBuyEvents++;
        TownPanel.PlaceDetailRequestedEventHandler onPanelPlaceDetail =
            _ => panelPlaceDetailEvents++;
        TownPanel.InvestmentDetailRequestedEventHandler onPanelInvestmentDetail =
            _ => panelInvestmentDetailEvents++;
        TownPanel.CloseRequestedEventHandler onPanelClose = () => panelCloseEvents++;
        TownPanel.NextStepRequestedEventHandler onPanelNextStep = _ => panelNextStepEvents++;
        void OnPlaceOpened(int placeHandle) => simPlaceOpenedEvents++;
        void OnInvestmentPurchased(int investmentHandle, int shares, long cost) =>
            simInvestmentPurchasedEvents++;
        _hud.OpenPlaceRequested += onHudOpen;
        _hud.BuyInvestmentRequested += onHudBuy;
        if (townPanelNode is not null)
        {
            townPanelNode.OpenPlaceRequested += onPanelOpen;
            townPanelNode.BuyInvestmentRequested += onPanelBuy;
            townPanelNode.PlaceDetailRequested += onPanelPlaceDetail;
            townPanelNode.InvestmentDetailRequested += onPanelInvestmentDetail;
            townPanelNode.CloseRequested += onPanelClose;
            townPanelNode.NextStepRequested += onPanelNextStep;
        }

        _simHost.PlaceOpened += OnPlaceOpened;
        _simHost.InvestmentPurchased += OnInvestmentPurchased;

        _hud.OpenTown();
        _hud.ClearTownSearch();
        _hud.SetTownFilter(string.Empty);
        _hud.SetTownSort(string.Empty);
        _hud.RefreshTown();
        SettleTownFilterLayoutForSmoke();
        _hud.RefreshTown();

        Control? panel = _hud.GetNodeOrNull<Control>(panelPath);
        Control? vbox = _hud.GetNodeOrNull<Control>(vboxPath);
        Control? header = _hud.GetNodeOrNull<Control>(headerPath);
        Control? scroll = _hud.GetNodeOrNull<Control>(scrollPath);
        Label? title = _hud.GetNodeOrNull<Label>(titlePath);
        Label? goldLabel = _hud.GetNodeOrNull<Label>(goldPath);
        Control? searchRow = _hud.TownSearchRowNode;
        HBoxContainer filterRow = _hud.TownFilterRowNode;

        long baselineGold = GoldOf(live);
        string baselineTitle = title?.Text ?? string.Empty;
        string baselineGoldLabel = goldLabel?.Text ?? string.Empty;
        string baselineSearchEmptyText = _hud.TownSearchEmptyText;
        string baselineFilterEmptyText = _hud.TownFilterEmptyText;
        int baselinePlaceCount = content.Places.Count;
        int baselineInvestmentCount = content.Investments.Count;
        var baselinePlaceText = new string[placeTotal];
        var baselinePlaceOpenEnabled = new bool[placeTotal];
        var baselinePlaceOpened = new bool[placeTotal];
        for (int i = 0; i < placeTotal; i++)
        {
            baselinePlaceText[i] = _hud.PlaceRowText(placeIds[i]);
            baselinePlaceOpenEnabled[i] = _hud.PlaceOpenEnabled(placeIds[i]);
            baselinePlaceOpened[i] = placeHandles[i] >= 0
                && live.Rules.Unlocks.IsPlaceOpened(placeHandles[i]);
        }

        var baselineInvestmentText = new string[investmentTotal];
        var baselineInvestmentBuyEnabled = new bool[investmentTotal];
        var baselineInvestmentShares = new int[investmentTotal];
        for (int i = 0; i < investmentTotal; i++)
        {
            baselineInvestmentText[i] = _hud.InvestmentRowText(investmentIds[i]);
            baselineInvestmentBuyEnabled[i] = _hud.InvestmentBuyEnabled(investmentIds[i]);
            baselineInvestmentShares[i] = investmentHandles[i] >= 0
                ? TownPanel.SharesOf(live, investmentHandles[i])
                : 0;
        }

        bool RowsUnchangedBaseline()
        {
            for (int i = 0; i < placeTotal; i++)
            {
                if (_hud.PlaceRowText(placeIds[i]) != baselinePlaceText[i]
                    || _hud.PlaceOpenEnabled(placeIds[i]) != baselinePlaceOpenEnabled[i])
                {
                    return false;
                }
            }

            for (int i = 0; i < investmentTotal; i++)
            {
                if (_hud.InvestmentRowText(investmentIds[i]) != baselineInvestmentText[i]
                    || _hud.InvestmentBuyEnabled(investmentIds[i])
                        != baselineInvestmentBuyEnabled[i])
                {
                    return false;
                }
            }

            return true;
        }

        bool NoCommandUnchanged()
        {
            if (hudOpenEvents != 0
                || hudBuyEvents != 0
                || panelOpenEvents != 0
                || panelBuyEvents != 0
                || panelPlaceDetailEvents != 0
                || panelInvestmentDetailEvents != 0
                || panelCloseEvents != 0
                || panelNextStepEvents != 0
                || simPlaceOpenedEvents != 0
                || simInvestmentPurchasedEvents != 0
                || GoldOf(live) != baselineGold
                || content.Places.Count != baselinePlaceCount
                || content.Investments.Count != baselineInvestmentCount
                || (title?.Text ?? string.Empty) != baselineTitle
                || (goldLabel?.Text ?? string.Empty) != baselineGoldLabel
                || _hud.TownSearchEmptyText != baselineSearchEmptyText
                || _hud.TownFilterEmptyText != baselineFilterEmptyText
                || !RowsUnchangedBaseline())
            {
                return false;
            }

            for (int i = 0; i < placeTotal; i++)
            {
                bool openedNow = placeHandles[i] >= 0
                    && live.Rules.Unlocks.IsPlaceOpened(placeHandles[i]);
                if (openedNow != baselinePlaceOpened[i])
                {
                    return false;
                }
            }

            for (int i = 0; i < investmentTotal; i++)
            {
                int sharesNow = investmentHandles[i] >= 0
                    ? TownPanel.SharesOf(live, investmentHandles[i])
                    : 0;
                if (sharesNow != baselineInvestmentShares[i])
                {
                    return false;
                }
            }

            return true;
        }

        bool PlaceOrderOk(int[] expected)
        {
            if (placeTotal == 0)
            {
                return true;
            }

            if (_hud.PlaceRowCount != placeTotal)
            {
                return false;
            }

            for (int pos = 0; pos < placeTotal; pos++)
            {
                if (_hud.TownPlaceIdAt(pos) != placeIds[expected[pos]])
                {
                    return false;
                }
            }

            return _hud.TownPlaceIdAt(placeTotal) == string.Empty
                && _hud.TownPlaceIdAt(-1) == string.Empty
                && _hud.TownPlaceIdAt(placeTotal + 5) == string.Empty;
        }

        bool InvestmentOrderOk(int[] expected)
        {
            if (investmentTotal == 0)
            {
                return true;
            }

            if (_hud.InvestmentRowCount != investmentTotal)
            {
                return false;
            }

            for (int pos = 0; pos < investmentTotal; pos++)
            {
                if (_hud.TownInvestmentIdAt(pos) != investmentIds[expected[pos]])
                {
                    return false;
                }
            }

            return _hud.TownInvestmentIdAt(investmentTotal) == string.Empty
                && _hud.TownInvestmentIdAt(-1) == string.Empty
                && _hud.TownInvestmentIdAt(investmentTotal + 5) == string.Empty;
        }

        bool LabelIs(string expected) =>
            _hud.TownSortLabel == expected
            && _hud.TownSortButtonNode is not null
            && _hud.TownSortButtonNode.Text == expected;

        bool noCommandOk = NoCommandUnchanged();

        // field：排序按钮运行期挂在 TownFilterRow 行尾（3 个状态 tab 之后），170×56 TouchTarget、
        // 默认文案「排序：默认」、非 ToggleMode / 无 ButtonGroup；搜索行仍 2 子节点、
        // TownVBox 子序不变；默认行序 = 内容表原序。
        Button sortButton = _hud.TownSortButtonNode;
        Rect2 sortRect = sortButton is not null ? sortButton.GetGlobalRect() : default;

        bool panelOrderOk = vbox is not null
            && header is not null
            && searchRow is not null
            && scroll is not null
            && header.GetParent() == vbox
            && searchRow.GetParent() == vbox
            && filterRow.GetParent() == vbox
            && scroll.GetParent() == vbox
            && header.GetIndex() < searchRow.GetIndex()
            && searchRow.GetIndex() < filterRow.GetIndex()
            && filterRow.GetIndex() < scroll.GetIndex()
            && searchRow.GetChildCount() == 2
            && searchRow.GetChild(0) == _hud.TownSearchField
            && searchRow.GetChild(1) == _hud.TownSearchClearButton;

        bool filterRowOrderOk = filterRow == _hud.TownFilterRowNode
            && filterRow.GetChildCount() == 3 + 1
            && filterRow.GetChild(3) == sortButton;
        for (int i = 0; i < 3; i++)
        {
            filterRowOrderOk &= filterRow.GetChild(i) == _hud.TownFilterButtonAt(i);
        }

        bool fieldOk = _hud.TownSort == string.Empty
            && LabelIs("排序：默认")
            && sortButton is TouchTarget sortTarget
            && sortButton == _hud.TownSortButtonNode
            && sortButton.Name == "TownSortButton"
            && sortButton.GetParent() == _hud.TownFilterRowNode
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
            && _hud.TownFilterTabs == 3
            && _hud.TownFilter == string.Empty
            && _hud.TownFilterPressedAt(0)
            && PlaceOrderOk(defaultPlaceOrder)
            && InvestmentOrderOk(defaultInvestmentOrder)
            && _hud.TownVisibleRowCount == total
            && !_hud.TownSearchEmpty
            && !_hud.TownFilterEmpty
            && RowsUnchangedBaseline();

        // label：四档文案 + 归一（大小写 / 空白 / 非法值 / null 一律回到默认）。
        bool labelOk = true;
        _hud.SetTownSort("name");
        labelOk &= _hud.TownSort == "name" && LabelIs("排序：名称");
        _hud.SetTownSort("costAsc");
        labelOk &= _hud.TownSort == "costAsc" && LabelIs("排序：费用↑");
        _hud.SetTownSort("costDesc");
        labelOk &= _hud.TownSort == "costDesc" && LabelIs("排序：费用↓");
        _hud.SetTownSort(string.Empty);
        labelOk &= _hud.TownSort == string.Empty && LabelIs("排序：默认");
        _hud.SetTownSort("NAME");
        labelOk &= _hud.TownSort == "name" && LabelIs("排序：名称");
        _hud.SetTownSort(" CostAsc ");
        labelOk &= _hud.TownSort == "costAsc" && LabelIs("排序：费用↑");
        _hud.SetTownSort("COSTDESC");
        labelOk &= _hud.TownSort == "costDesc" && LabelIs("排序：费用↓");
        _hud.SetTownSort("cost");
        labelOk &= _hud.TownSort == string.Empty && LabelIs("排序：默认");
        _hud.SetTownSort("todo");
        labelOk &= _hud.TownSort == string.Empty && LabelIs("排序：默认");
        _hud.SetTownSort("done");
        labelOk &= _hud.TownSort == string.Empty && LabelIs("排序：默认");
        _hud.SetTownSort("  ");
        labelOk &= _hud.TownSort == string.Empty && LabelIs("排序：默认");
        _hud.SetTownSort(null);
        labelOk &= _hud.TownSort == string.Empty && LabelIs("排序：默认");

        // cycle：真实 Pressed 信号链走一圈，再用 CycleTownSort 转发走一圈；
        // 每步断言档位 / 文案 / 两段视觉顺序。
        bool cycleOk = true;
        _hud.SetTownSort(string.Empty);
        cycleOk &= _hud.TownSort == string.Empty;
        _hud.TownSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.TownSort == "name" && LabelIs("排序：名称")
            && PlaceOrderOk(namePlaceOrder) && InvestmentOrderOk(nameInvestmentOrder);
        _hud.TownSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.TownSort == "costAsc" && LabelIs("排序：费用↑")
            && PlaceOrderOk(costAscPlaceOrder)
            && InvestmentOrderOk(costAscInvestmentOrder);
        _hud.TownSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.TownSort == "costDesc" && LabelIs("排序：费用↓")
            && PlaceOrderOk(costDescPlaceOrder)
            && InvestmentOrderOk(costDescInvestmentOrder);
        _hud.TownSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.TownSort == string.Empty && LabelIs("排序：默认")
            && PlaceOrderOk(defaultPlaceOrder)
            && InvestmentOrderOk(defaultInvestmentOrder);
        _hud.CycleTownSort();
        cycleOk &= _hud.TownSort == "name" && LabelIs("排序：名称")
            && PlaceOrderOk(namePlaceOrder) && InvestmentOrderOk(nameInvestmentOrder);
        _hud.CycleTownSort();
        cycleOk &= _hud.TownSort == "costAsc" && LabelIs("排序：费用↑")
            && PlaceOrderOk(costAscPlaceOrder)
            && InvestmentOrderOk(costAscInvestmentOrder);
        _hud.CycleTownSort();
        cycleOk &= _hud.TownSort == "costDesc" && LabelIs("排序：费用↓")
            && PlaceOrderOk(costDescPlaceOrder)
            && InvestmentOrderOk(costDescInvestmentOrder);
        _hud.CycleTownSort();
        cycleOk &= _hud.TownSort == string.Empty && LabelIs("排序：默认")
            && PlaceOrderOk(defaultPlaceOrder)
            && InvestmentOrderOk(defaultInvestmentOrder);

        // order：四档逐档断言两段视觉顺序、幂等重复、RefreshTown 后再收口；
        // 全程行数 / 可见数 / 逐条文案与可用性不变。
        bool orderOk = true;
        string[] sortKeys = { string.Empty, "name", "costAsc", "costDesc" };
        string[] sortLabels = { "排序：默认", "排序：名称", "排序：费用↑", "排序：费用↓" };
        int[][] placeSortOrders =
        {
            defaultPlaceOrder, namePlaceOrder, costAscPlaceOrder, costDescPlaceOrder,
        };
        int[][] investmentSortOrders =
        {
            defaultInvestmentOrder, nameInvestmentOrder, costAscInvestmentOrder,
            costDescInvestmentOrder,
        };
        for (int k = 0; k < sortKeys.Length; k++)
        {
            _hud.SetTownSort(sortKeys[k]);
            orderOk &= _hud.TownSort == sortKeys[k]
                && LabelIs(sortLabels[k])
                && PlaceOrderOk(placeSortOrders[k])
                && InvestmentOrderOk(investmentSortOrders[k])
                && _hud.PlaceRowCount == placeTotal
                && _hud.InvestmentRowCount == investmentTotal
                && _hud.TownVisibleRowCount == total
                && !_hud.TownSearchEmptyVisible
                && !_hud.TownFilterEmptyVisible
                && RowsUnchangedBaseline()
                && (title?.Text ?? string.Empty) == baselineTitle
                && (goldLabel?.Text ?? string.Empty) == baselineGoldLabel;

            _hud.SetTownSort(sortKeys[k]);
            orderOk &= _hud.TownSort == sortKeys[k]
                && PlaceOrderOk(placeSortOrders[k])
                && InvestmentOrderOk(investmentSortOrders[k]);
            _hud.RefreshTown();
            orderOk &= _hud.TownSort == sortKeys[k]
                && PlaceOrderOk(placeSortOrders[k])
                && InvestmentOrderOk(investmentSortOrders[k]);
        }

        // compose：排序与名称搜索 / 状态筛选叠加；两段可见行相对顺序必须等于对应 order 过滤后的序列。
        string query = string.Empty;
        for (int i = 0; i < placeTotal && query.Length == 0; i++)
        {
            string norm = placeNames[i].Trim().ToLowerInvariant();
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

        for (int i = 0; i < investmentTotal && query.Length == 0; i++)
        {
            string norm = investmentNames[i].Trim().ToLowerInvariant();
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
            string normalizedQuery = Normalize(query);
            _hud.SetTownSearch(query);
            string[] composeFilters = { string.Empty, "todo", "done" };
            string[] composeSorts = { string.Empty, "name", "costAsc", "costDesc" };
            int expectedMatchCount = NameMatchCount(normalizedQuery);
            for (int f = 0; f < composeFilters.Length; f++)
            {
                for (int s = 0; s < composeSorts.Length; s++)
                {
                    _hud.SetTownFilter(composeFilters[f]);
                    _hud.SetTownSort(composeSorts[s]);
                    int expectedVisible = 0;
                    bool rowsOk = true;
                    for (int i = 0; i < placeTotal; i++)
                    {
                        bool visible = PlaceNameHit(i, normalizedQuery)
                            && PlaceFilterOk(i, composeFilters[f]);
                        if (visible)
                        {
                            expectedVisible++;
                        }

                        rowsOk &= _hud.PlaceRowVisible(placeIds[i]) == visible;
                    }

                    for (int i = 0; i < investmentTotal; i++)
                    {
                        bool visible = InvestmentNameHit(i, normalizedQuery)
                            && InvestmentFilterOk(i, composeFilters[f]);
                        if (visible)
                        {
                            expectedVisible++;
                        }

                        rowsOk &= _hud.InvestmentRowVisible(investmentIds[i]) == visible;
                    }

                    var visiblePlaceIds = new List<string>();
                    for (int pos = 0; pos < placeTotal; pos++)
                    {
                        string id = _hud.TownPlaceIdAt(pos);
                        if (id.Length > 0 && _hud.PlaceRowVisible(id))
                        {
                            visiblePlaceIds.Add(id);
                        }
                    }

                    var expectedPlaceIds = new List<string>();
                    for (int pos = 0; pos < placeTotal; pos++)
                    {
                        int idx = placeSortOrders[s][pos];
                        if (PlaceNameHit(idx, normalizedQuery)
                            && PlaceFilterOk(idx, composeFilters[f]))
                        {
                            expectedPlaceIds.Add(placeIds[idx]);
                        }
                    }

                    var visibleInvestmentIds = new List<string>();
                    for (int pos = 0; pos < investmentTotal; pos++)
                    {
                        string id = _hud.TownInvestmentIdAt(pos);
                        if (id.Length > 0 && _hud.InvestmentRowVisible(id))
                        {
                            visibleInvestmentIds.Add(id);
                        }
                    }

                    var expectedInvestmentIds = new List<string>();
                    for (int pos = 0; pos < investmentTotal; pos++)
                    {
                        int idx = investmentSortOrders[s][pos];
                        if (InvestmentNameHit(idx, normalizedQuery)
                            && InvestmentFilterOk(idx, composeFilters[f]))
                        {
                            expectedInvestmentIds.Add(investmentIds[idx]);
                        }
                    }

                    composeOk &= _hud.TownSearchMatchCount == expectedMatchCount
                        && _hud.TownSearch == normalizedQuery
                        && _hud.TownSort == composeSorts[s]
                        && _hud.TownFilter == composeFilters[f]
                        && _hud.TownVisibleRowCount == expectedVisible
                        && _hud.PlaceRowCount == placeTotal
                        && _hud.InvestmentRowCount == investmentTotal
                        && rowsOk
                        && string.Join(",", visiblePlaceIds)
                            == string.Join(",", expectedPlaceIds)
                        && string.Join(",", visibleInvestmentIds)
                            == string.Join(",", expectedInvestmentIds);
                }
            }

            _hud.ClearTownSearch();
            _hud.SetTownFilter(string.Empty);
            _hud.SetTownSort(string.Empty);
        }

        noCommandOk &= NoCommandUnchanged();

        // restore：关面板再开保持当前档；Refresh 不丢档；Cycle 走一档；
        // 最后回默认并确认可见数与关闭态。
        bool restoreOk = true;
        _hud.SetTownSort("costDesc");
        _hud.CloseTown();
        _hud.OpenTown();
        restoreOk &= _hud.TownSort == "costDesc"
            && LabelIs("排序：费用↓")
            && PlaceOrderOk(costDescPlaceOrder)
            && InvestmentOrderOk(costDescInvestmentOrder);
        _hud.SetTownSort("name");
        _hud.RefreshTown();
        restoreOk &= _hud.TownSort == "name"
            && LabelIs("排序：名称")
            && PlaceOrderOk(namePlaceOrder)
            && InvestmentOrderOk(nameInvestmentOrder);
        _hud.CycleTownSort();
        restoreOk &= _hud.TownSort == "costAsc"
            && LabelIs("排序：费用↑")
            && PlaceOrderOk(costAscPlaceOrder)
            && InvestmentOrderOk(costAscInvestmentOrder);
        _hud.SetTownSort(string.Empty);
        restoreOk &= _hud.TownSort == string.Empty
            && LabelIs("排序：默认")
            && PlaceOrderOk(defaultPlaceOrder)
            && InvestmentOrderOk(defaultInvestmentOrder)
            && _hud.TownVisibleRowCount == total;
        _hud.CloseTown();
        restoreOk &= !_hud.TownPanelOpen;

        noCommandOk &= NoCommandUnchanged();

        _hud.ClearTownSearch();
        _hud.SetTownFilter(string.Empty);
        _hud.SetTownSort(string.Empty);
        _hud.RefreshTown();
        _hud.CloseTown();

        _simHost.PlaceOpened -= OnPlaceOpened;
        _simHost.InvestmentPurchased -= OnInvestmentPurchased;
        _hud.OpenPlaceRequested -= onHudOpen;
        _hud.BuyInvestmentRequested -= onHudBuy;
        if (townPanelNode is not null)
        {
            townPanelNode.OpenPlaceRequested -= onPanelOpen;
            townPanelNode.BuyInvestmentRequested -= onPanelBuy;
            townPanelNode.PlaceDetailRequested -= onPanelPlaceDetail;
            townPanelNode.InvestmentDetailRequested -= onPanelInvestmentDetail;
            townPanelNode.CloseRequested -= onPanelClose;
            townPanelNode.NextStepRequested -= onPanelNextStep;
        }

        bool ok = fieldOk
            && labelOk
            && cycleOk
            && orderOk
            && composeOk
            && noCommandOk
            && restoreOk;
        report = "townSort: field=" + fieldOk
            + " label=" + labelOk
            + " cycle=" + cycleOk
            + " order=" + orderOk
            + " compose=" + composeOk
            + " noCommand=" + noCommandOk
            + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        if (placeTotal == 0)
        {
            report += "townSortNote: place total=0 order skipped\n";
        }

        if (investmentTotal == 0)
        {
            report += "townSortNote: investment total=0 order skipped\n";
        }

        if (composeSkipped)
        {
            report += "townSortNote: compose skipped (no distinguishable query)\n";
        }

        return ok;
    }
}
