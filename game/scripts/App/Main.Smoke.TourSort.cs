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
    /// 第 112 项 smoke：观光面板排序切换（默认 / 名称 / 费用↑ / 费用↓）。
    /// 期望顺序全部从现场 sim.Content.Tours 的 Id / Name / ExecCost 与内容表原索引逐条现算，
    /// 不写死条数、名称或顺序；排序只改 _list 子节点顺序，与名称搜索 / 状态筛选叠加；
    /// 整段零命令、不触发 DiscoverTours / ExecuteTour 相关事件，
    /// 不改金币 / 发现状态 / 冷却 / 执行次数 / 最佳评分与行文案 / 标题 / 金币标签。
    /// </summary>
    private bool RunTourSortSmoke(ISimulation live, out string report)
    {
        const string panelPath = "SafeMargin/VBox/InfoSlot/TourPanel";
        const string vboxPath = panelPath + "/TourVBox";
        const string headerPath = vboxPath + "/HeaderRow";
        const string titlePath = headerPath + "/TourTitle";
        const string goldPath = headerPath + "/TourGoldLabel";
        const string searchRowPath = vboxPath + "/TourSearchRow";
        const string filterRowPath = vboxPath + "/TourFilterRow";
        const string scrollPath = vboxPath + "/TourScroll";

        ISimulation simulation = _simHost.Simulation;
        IContentTable<TourDef> tours = simulation.Content.Tours;
        int total = tours.Count;

        var tourIds = new string[total];
        var tourNames = new string[total];
        var tourCosts = new long[total];
        var valid = new bool[total];
        var discovered = new bool[total];
        var cooling = new bool[total];
        for (int i = 0; i < total; i++)
        {
            string id = tours[i].Id;
            tourIds[i] = id;
            tourNames[i] = string.Empty;
            tourCosts[i] = 0;
            if (tours.TryGet(id, out TourDef? definition, out int handle)
                && definition is not null)
            {
                valid[i] = true;
                tourNames[i] = definition.Name ?? string.Empty;
                tourCosts[i] = definition.ExecCost;
                discovered[i] = live.Rules.Tours.IsTourDiscovered(handle);
                cooling[i] = live.Rules.Tours.IsTourOnCooldown(handle);
            }
        }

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
                tourNames[a].ToLowerInvariant(),
                tourNames[b].ToLowerInvariant());
            if (primary != 0)
            {
                return primary;
            }

            int exact = string.CompareOrdinal(tourNames[a], tourNames[b]);
            return exact != 0 ? exact : a.CompareTo(b);
        });
        int[] costAscOrder = BuildOrder((a, b) =>
        {
            int primary = tourCosts[a].CompareTo(tourCosts[b]);
            return primary != 0 ? primary : a.CompareTo(b);
        });
        int[] costDescOrder = BuildOrder((a, b) =>
        {
            int primary = tourCosts[b].CompareTo(tourCosts[a]);
            return primary != 0 ? primary : a.CompareTo(b);
        });

        bool NameHit(int i, string normalizedQuery) =>
            valid[i] && (normalizedQuery.Length == 0
                || tourNames[i].ToLowerInvariant()
                    .Contains(normalizedQuery, StringComparison.Ordinal));

        int NameMatchCount(string normalizedQuery)
        {
            int count = 0;
            for (int i = 0; i < total; i++)
            {
                if (NameHit(i, normalizedQuery))
                {
                    count++;
                }
            }

            return count;
        }

        bool FilterAccepts(int i, string key) =>
            key.Length == 0
            || (valid[i]
                && ((key == "undiscovered" && !discovered[i])
                    || (key == "discovered" && discovered[i] && !cooling[i])
                    || (key == "cooldown" && discovered[i] && cooling[i])));

        int hudDiscoverEvents = 0;
        int hudExecuteEvents = 0;
        int panelDiscoverEvents = 0;
        int panelTourEvents = 0;
        int panelDetailEvents = 0;
        int panelCloseEvents = 0;
        int panelNextStepEvents = 0;
        int simDiscoveredEvents = 0;
        int simExecutedEvents = 0;

        Hud.DiscoverToursRequestedEventHandler onHudDiscover = () => hudDiscoverEvents++;
        Hud.ExecuteTourRequestedEventHandler onHudExecute = _ => hudExecuteEvents++;
        TourPanel? tourPanelNode = _hud.GetNodeOrNull<TourPanel>(panelPath);
        TourPanel.DiscoverRequestedEventHandler onPanelDiscover = () => panelDiscoverEvents++;
        TourPanel.TourRequestedEventHandler onPanelTour = _ => panelTourEvents++;
        TourPanel.TourDetailRequestedEventHandler onPanelDetail = _ => panelDetailEvents++;
        TourPanel.CloseRequestedEventHandler onPanelClose = () => panelCloseEvents++;
        TourPanel.NextStepRequestedEventHandler onPanelNextStep = _ => panelNextStepEvents++;
        void OnTourDiscovered(int tourHandle) => simDiscoveredEvents++;
        void OnTourExecuted(
            int tourHandle,
            int score,
            long gold,
            int research,
            int itemHandle,
            int itemUnits) => simExecutedEvents++;

        _hud.DiscoverToursRequested += onHudDiscover;
        _hud.ExecuteTourRequested += onHudExecute;
        if (tourPanelNode is not null)
        {
            tourPanelNode.DiscoverRequested += onPanelDiscover;
            tourPanelNode.TourRequested += onPanelTour;
            tourPanelNode.TourDetailRequested += onPanelDetail;
            tourPanelNode.CloseRequested += onPanelClose;
            tourPanelNode.NextStepRequested += onPanelNextStep;
        }

        _simHost.TourDiscovered += OnTourDiscovered;
        _simHost.TourExecuted += OnTourExecuted;

        _hud.OpenTours();
        _hud.SetTourSearch(string.Empty);
        _hud.SetTourFilter(string.Empty);
        _hud.SetTourSort(string.Empty);
        _hud.RefreshTours();
        SettleTourSearchLayoutForSmoke();
        _hud.RefreshTours();

        Control? panel = _hud.GetNodeOrNull<Control>(panelPath);
        Control? vbox = _hud.GetNodeOrNull<Control>(vboxPath);
        Control? header = _hud.GetNodeOrNull<Control>(headerPath);
        Control? searchRowNode = _hud.GetNodeOrNull<Control>(searchRowPath);
        Control? filterRowNode = _hud.GetNodeOrNull<Control>(filterRowPath);
        Control? scroll = _hud.GetNodeOrNull<Control>(scrollPath);
        Label? title = _hud.GetNodeOrNull<Label>(titlePath);
        Label? goldLabel = _hud.GetNodeOrNull<Label>(goldPath);

        Rect2 panelRect = panel?.GetGlobalRect() ?? default;
        bool InsidePanel(Rect2 inner) =>
            inner.Position.X >= panelRect.Position.X - 0.5f
            && inner.Position.Y >= panelRect.Position.Y - 0.5f
            && inner.End.X <= panelRect.End.X + 0.5f
            && inner.End.Y <= panelRect.End.Y + 0.5f;

        var baselineRowText = new string[total];
        var baselineActionEnabled = new bool[total];
        var baselineDetailEnabled = new bool[total];
        for (int i = 0; i < total; i++)
        {
            baselineRowText[i] = _hud.TourRowText(tourIds[i]);
            baselineActionEnabled[i] = _hud.TourActionEnabled(tourIds[i]);
            baselineDetailEnabled[i] = _hud.TourDetailEnabled(tourIds[i]);
        }

        long baselineGold = GoldOf(live);
        int baselineFound = live.Rules.Tours.FoundCount();
        int baselineFinished = live.Rules.Tours.FinishedCount();
        bool baselineDiscoverEnabled = _hud.TourDiscoverEnabled;
        string baselineTitle = title?.Text ?? string.Empty;
        string baselineGoldLabel = goldLabel?.Text ?? string.Empty;
        bool baselineFilterEmpty = _hud.TourFilterEmpty;
        bool baselineFilterEmptyVisible = _hud.TourFilterEmptyVisible;
        bool baselineSearchEmpty = _hud.TourSearchEmpty;
        bool baselineSearchEmptyVisible = _hud.TourSearchEmptyVisible;
        var baselineTourStates = new Dictionary<int, (int ExecNum, int BestScore)>();
        foreach (EntityId entity in live.World.EntitiesWith<TourState>())
        {
            TourState state = live.World.Get<TourState>(entity);
            baselineTourStates[entity.Value] = (state.ExecNum, state.BestScore);
        }

        bool SameTourStates()
        {
            int count = 0;
            foreach (EntityId entity in live.World.EntitiesWith<TourState>())
            {
                if (!baselineTourStates.TryGetValue(entity.Value, out var baseline))
                {
                    return false;
                }

                TourState state = live.World.Get<TourState>(entity);
                if (state.ExecNum != baseline.ExecNum
                    || state.BestScore != baseline.BestScore)
                {
                    return false;
                }

                count++;
            }

            return count == baselineTourStates.Count;
        }

        bool NoCommandUnchanged()
        {
            if (hudDiscoverEvents != 0
                || hudExecuteEvents != 0
                || panelDiscoverEvents != 0
                || panelTourEvents != 0
                || panelDetailEvents != 0
                || panelCloseEvents != 0
                || panelNextStepEvents != 0
                || simDiscoveredEvents != 0
                || simExecutedEvents != 0
                || GoldOf(live) != baselineGold
                || live.Rules.Tours.FoundCount() != baselineFound
                || live.Rules.Tours.FinishedCount() != baselineFinished
                || !SameTourStates()
                || _hud.TourRowCount != total
                || _hud.TourDiscoverEnabled != baselineDiscoverEnabled
                || (title?.Text ?? string.Empty) != baselineTitle
                || (goldLabel?.Text ?? string.Empty) != baselineGoldLabel
                || _hud.TourFilterEmpty != baselineFilterEmpty
                || _hud.TourFilterEmptyVisible != baselineFilterEmptyVisible
                || _hud.TourSearchEmpty != baselineSearchEmpty
                || _hud.TourSearchEmptyVisible != baselineSearchEmptyVisible)
            {
                return false;
            }

            for (int i = 0; i < total; i++)
            {
                if (_hud.TourRowText(tourIds[i]) != baselineRowText[i]
                    || _hud.TourActionEnabled(tourIds[i]) != baselineActionEnabled[i]
                    || _hud.TourDetailEnabled(tourIds[i]) != baselineDetailEnabled[i])
                {
                    return false;
                }
            }

            return true;
        }

        bool OrderOk(int[] expected)
        {
            if (_hud.TourRowCount != total)
            {
                return false;
            }

            for (int pos = 0; pos < total; pos++)
            {
                if (_hud.TourRowIdAt(pos) != tourIds[expected[pos]])
                {
                    return false;
                }
            }

            return _hud.TourRowIdAt(total) == string.Empty
                && _hud.TourRowIdAt(-1) == string.Empty
                && _hud.TourRowIdAt(total + 5) == string.Empty;
        }

        bool LabelIs(string expected) =>
            _hud.TourSortLabel == expected
            && _hud.TourSortButtonNode is not null
            && _hud.TourSortButtonNode.Text == expected;

        bool noCommandOk = NoCommandUnchanged();

        // field：排序按钮运行期挂在 TourFilterRow 第 5 位（0..3 为四个状态 tab），
        // 170×56 TouchTarget、默认文案「排序：默认」、非 ToggleMode / 无 ButtonGroup；
        // TourSearchRow 仍 2 子节点、TourVBox 子序不变、面板高仍 508；默认行序 = 内容表原序。
        Button sortButton = _hud.TourSortButtonNode;
        Rect2 sortRect = sortButton is not null ? sortButton.GetGlobalRect() : default;
        bool headerOrderOk = vbox is not null
            && header is not null
            && searchRowNode is not null
            && filterRowNode is not null
            && scroll is not null
            && header.GetParent() == vbox
            && searchRowNode.GetParent() == vbox
            && filterRowNode.GetParent() == vbox
            && scroll.GetParent() == vbox
            && header.GetIndex() < searchRowNode.GetIndex()
            && searchRowNode.GetIndex() < filterRowNode.GetIndex()
            && filterRowNode.GetIndex() < scroll.GetIndex()
            && searchRowNode.GetChildCount() == 2;

        bool filterRowOrderOk = filterRowNode is not null
            && filterRowNode == _hud.TourFilterRowNode
            && filterRowNode.GetChildCount() == 5
            && filterRowNode.GetChild(0).Name == "TourFilterButton0"
            && filterRowNode.GetChild(1).Name == "TourFilterButton1"
            && filterRowNode.GetChild(2).Name == "TourFilterButton2"
            && filterRowNode.GetChild(3).Name == "TourFilterButton3"
            && filterRowNode.GetChild(4).Name == "TourSortButton";

        bool filterRowPlacementOk = panel is not null
            && vbox is not null
            && filterRowNode is not null
            && filterRowNode.GetParent() == vbox;

        bool baselineRowsOk = true;
        for (int i = 0; i < total; i++)
        {
            baselineRowsOk &= _hud.TourRowText(tourIds[i]) == baselineRowText[i]
                && _hud.TourActionEnabled(tourIds[i]) == baselineActionEnabled[i]
                && _hud.TourDetailEnabled(tourIds[i]) == baselineDetailEnabled[i];
        }

        bool fieldOk = _hud.TourSort == string.Empty
            && LabelIs("排序：默认")
            && sortButton is TouchTarget sortTarget
            && sortButton == _hud.TourSortButtonNode
            && sortButton.Name == "TourSortButton"
            && sortButton.GetParent() == filterRowNode
            && sortButton.Visible
            && sortButton.IsVisibleInTree()
            && sortButton.Text == "排序：默认"
            && !sortTarget.ToggleMode
            && sortButton.ButtonGroup is null
            && sortButton.Size.X >= 170f - 0.5f
            && sortButton.Size.Y >= 56f - 0.5f
            && sortRect.Size.X > 0f
            && sortRect.Size.Y > 0f
            && InsidePanel(sortRect)
            && filterRowOrderOk
            && headerOrderOk
            && _hud.TourFilterTabs == 4
            && _hud.TourFilter == string.Empty
            && _hud.TourFilterPressedAt(0)
            && filterRowPlacementOk
            && OrderOk(defaultOrder)
            && _hud.TourRowCount == total
            && _hud.TourVisibleRowCount == total
            && baselineRowsOk;

        // label：四档文案 + 归一（大小写 / 空白 / 非法值 / null 一律回到默认）。
        bool labelOk = true;
        _hud.SetTourSort("name");
        labelOk &= _hud.TourSort == "name" && LabelIs("排序：名称");
        _hud.SetTourSort("costAsc");
        labelOk &= _hud.TourSort == "costAsc" && LabelIs("排序：费用↑");
        _hud.SetTourSort("costDesc");
        labelOk &= _hud.TourSort == "costDesc" && LabelIs("排序：费用↓");
        _hud.SetTourSort(string.Empty);
        labelOk &= _hud.TourSort == string.Empty && LabelIs("排序：默认");
        _hud.SetTourSort("NAME");
        labelOk &= _hud.TourSort == "name" && LabelIs("排序：名称");
        _hud.SetTourSort(" CostAsc ");
        labelOk &= _hud.TourSort == "costAsc" && LabelIs("排序：费用↑");
        _hud.SetTourSort("COSTDESC");
        labelOk &= _hud.TourSort == "costDesc" && LabelIs("排序：费用↓");
        _hud.SetTourSort("cost");
        labelOk &= _hud.TourSort == string.Empty && LabelIs("排序：默认");
        _hud.SetTourSort("score");
        labelOk &= _hud.TourSort == string.Empty && LabelIs("排序：默认");
        _hud.SetTourSort("  ");
        labelOk &= _hud.TourSort == string.Empty && LabelIs("排序：默认");
        _hud.SetTourSort(null);
        labelOk &= _hud.TourSort == string.Empty && LabelIs("排序：默认");

        // cycle：真实 Pressed 信号链走一圈，再用 CycleTourSort 转发走一圈；
        // 每步断言档位 / 文案 / 视觉顺序。
        bool cycleOk = true;
        _hud.SetTourSort(string.Empty);
        cycleOk &= _hud.TourSort == string.Empty;
        _hud.TourSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.TourSort == "name" && LabelIs("排序：名称")
            && OrderOk(nameOrder);
        _hud.TourSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.TourSort == "costAsc" && LabelIs("排序：费用↑")
            && OrderOk(costAscOrder);
        _hud.TourSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.TourSort == "costDesc" && LabelIs("排序：费用↓")
            && OrderOk(costDescOrder);
        _hud.TourSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.TourSort == string.Empty && LabelIs("排序：默认")
            && OrderOk(defaultOrder);
        _hud.CycleTourSort();
        cycleOk &= _hud.TourSort == "name" && LabelIs("排序：名称")
            && OrderOk(nameOrder);
        _hud.CycleTourSort();
        cycleOk &= _hud.TourSort == "costAsc" && LabelIs("排序：费用↑")
            && OrderOk(costAscOrder);
        _hud.CycleTourSort();
        cycleOk &= _hud.TourSort == "costDesc" && LabelIs("排序：费用↓")
            && OrderOk(costDescOrder);
        _hud.CycleTourSort();
        cycleOk &= _hud.TourSort == string.Empty && LabelIs("排序：默认")
            && OrderOk(defaultOrder);

        // order：四档逐档断言视觉顺序、幂等重复、RefreshTours 后再收口；
        // 全程行数 / 可见数 / 逐条文案与可用性不变。
        bool orderOk = true;
        string[] sortKeys = { string.Empty, "name", "costAsc", "costDesc" };
        string[] sortLabels = { "排序：默认", "排序：名称", "排序：费用↑", "排序：费用↓" };
        int[][] sortOrders = { defaultOrder, nameOrder, costAscOrder, costDescOrder };
        for (int k = 0; k < sortKeys.Length; k++)
        {
            _hud.SetTourSort(sortKeys[k]);
            orderOk &= _hud.TourSort == sortKeys[k]
                && LabelIs(sortLabels[k])
                && OrderOk(sortOrders[k])
                && _hud.TourRowCount == total
                && _hud.TourVisibleRowCount == total
                && !_hud.TourSearchEmptyVisible
                && !_hud.TourFilterEmptyVisible;
            for (int i = 0; i < total; i++)
            {
                orderOk &= _hud.TourRowText(tourIds[i]) == baselineRowText[i]
                    && _hud.TourActionEnabled(tourIds[i]) == baselineActionEnabled[i]
                    && _hud.TourDetailEnabled(tourIds[i]) == baselineDetailEnabled[i];
            }

            _hud.SetTourSort(sortKeys[k]);
            orderOk &= _hud.TourSort == sortKeys[k] && OrderOk(sortOrders[k]);
            _hud.RefreshTours();
            orderOk &= _hud.TourSort == sortKeys[k] && OrderOk(sortOrders[k]);
        }

        // compose：排序与名称搜索 / 状态筛选叠加；可见行相对顺序必须等于对应 order 过滤后的序列。
        string query = string.Empty;
        for (int i = 0; i < total && query.Length == 0; i++)
        {
            string norm = tourNames[i].ToLowerInvariant().Trim();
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
            _hud.SetTourSearch(query);
            string[] composeFilters = { string.Empty, "undiscovered", "discovered", "cooldown" };
            string[] composeSorts = { string.Empty, "name", "costAsc", "costDesc" };
            int[][] composeOrders = { defaultOrder, nameOrder, costAscOrder, costDescOrder };
            int expectedMatchCount = NameMatchCount(query);
            for (int f = 0; f < composeFilters.Length; f++)
            {
                for (int s = 0; s < composeSorts.Length; s++)
                {
                    _hud.SetTourFilter(composeFilters[f]);
                    _hud.SetTourSort(composeSorts[s]);
                    int expectedVisible = 0;
                    bool rowsOk = true;
                    for (int i = 0; i < total; i++)
                    {
                        bool visible = NameHit(i, query) && FilterAccepts(i, composeFilters[f]);
                        if (visible)
                        {
                            expectedVisible++;
                        }

                        rowsOk &= _hud.TourRowVisible(tourIds[i]) == visible;
                    }

                    var visibleIds = new List<string>();
                    for (int pos = 0; pos < total; pos++)
                    {
                        string id = _hud.TourRowIdAt(pos);
                        if (id.Length > 0 && _hud.TourRowVisible(id))
                        {
                            visibleIds.Add(id);
                        }
                    }

                    var expectedIds = new List<string>();
                    for (int pos = 0; pos < total; pos++)
                    {
                        int idx = composeOrders[s][pos];
                        if (NameHit(idx, query) && FilterAccepts(idx, composeFilters[f]))
                        {
                            expectedIds.Add(tourIds[idx]);
                        }
                    }

                    composeOk &= _hud.TourSearchMatchCount == expectedMatchCount
                        && _hud.TourSearch == query
                        && _hud.TourSort == composeSorts[s]
                        && _hud.TourFilter == composeFilters[f]
                        && _hud.TourVisibleRowCount == expectedVisible
                        && rowsOk
                        && string.Join(",", visibleIds) == string.Join(",", expectedIds);
                }
            }

            _hud.ClearTourSearch();
            _hud.SetTourFilter(string.Empty);
            _hud.SetTourSort(string.Empty);
        }

        noCommandOk &= NoCommandUnchanged();

        // restore：关面板再开保持当前档；Refresh 不丢档；Cycle 走一档；
        // 最后回默认并确认可见数与关闭态。
        bool restoreOk = true;
        _hud.SetTourSort("costDesc");
        _hud.CloseTours();
        _hud.OpenTours();
        restoreOk &= _hud.TourSort == "costDesc"
            && LabelIs("排序：费用↓")
            && OrderOk(costDescOrder);
        _hud.SetTourSort("name");
        _hud.RefreshTours();
        restoreOk &= _hud.TourSort == "name"
            && LabelIs("排序：名称")
            && OrderOk(nameOrder);
        _hud.CycleTourSort();
        restoreOk &= _hud.TourSort == "costAsc"
            && LabelIs("排序：费用↑")
            && OrderOk(costAscOrder);
        _hud.SetTourSort(string.Empty);
        restoreOk &= _hud.TourSort == string.Empty
            && LabelIs("排序：默认")
            && OrderOk(defaultOrder)
            && _hud.TourVisibleRowCount == total;
        _hud.CloseTours();
        restoreOk &= !_hud.ToursPanelOpen;

        noCommandOk &= NoCommandUnchanged();

        _hud.SetTourSearch(string.Empty);
        _hud.SetTourFilter(string.Empty);
        _hud.SetTourSort(string.Empty);
        _hud.RefreshTours();
        _hud.CloseTours();

        _simHost.TourDiscovered -= OnTourDiscovered;
        _simHost.TourExecuted -= OnTourExecuted;
        _hud.DiscoverToursRequested -= onHudDiscover;
        _hud.ExecuteTourRequested -= onHudExecute;
        if (tourPanelNode is not null)
        {
            tourPanelNode.DiscoverRequested -= onPanelDiscover;
            tourPanelNode.TourRequested -= onPanelTour;
            tourPanelNode.TourDetailRequested -= onPanelDetail;
            tourPanelNode.CloseRequested -= onPanelClose;
            tourPanelNode.NextStepRequested -= onPanelNextStep;
        }

        bool ok = fieldOk
            && labelOk
            && cycleOk
            && orderOk
            && composeOk
            && noCommandOk
            && restoreOk;
        report = "tourSort: field=" + fieldOk
            + " label=" + labelOk
            + " cycle=" + cycleOk
            + " order=" + orderOk
            + " compose=" + composeOk
            + " noCommand=" + noCommandOk
            + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        if (total == 0)
        {
            report += "tourSortNote: total=0 order skipped\n";
        }

        if (composeSkipped)
        {
            report += "tourSortNote: compose skipped (no distinguishable query)\n";
        }

        return ok;
    }
}
