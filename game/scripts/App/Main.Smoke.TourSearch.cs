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
    /// 第 107 项 smoke：观光面板名称搜索框（按 TourDef.Name 归一化子串匹配 / 搜索空态 /
    /// 清除 / 与状态筛选叠加 / 零命令副作用）。期望值全部从现场 live.Content.Tours 与
    /// live.Rules.Tours.IsTourDiscovered / IsTourOnCooldown 逐条现算，不写死条数与名称；
    /// 整段零命令、不发发现/执行/详情/关闭/下一步信号，不改金币、观光状态、行文案与可用性。
    /// </summary>
    private bool RunTourSearchSmoke(ISimulation live, out string report)
    {
        const string panelPath = "SafeMargin/VBox/InfoSlot/TourPanel";
        const string vboxPath = panelPath + "/TourVBox";
        const string headerPath = vboxPath + "/HeaderRow";
        const string titlePath = headerPath + "/TourTitle";
        const string goldPath = headerPath + "/TourGoldLabel";
        const string searchRowPath = vboxPath + "/TourSearchRow";
        const string filterRowPath = vboxPath + "/TourFilterRow";
        const string scrollPath = vboxPath + "/TourScroll";
        const string rowsPath = scrollPath + "/TourRows";
        const string tourListPath = rowsPath + "/TourList";
        const string searchEmptyPath = panelPath + "/EmptyStateSearch";

        ISimulation simulation = _simHost.Simulation;
        IContent content = simulation.Content;
        IContentTable<TourDef> tours = content.Tours;
        int tourTotal = tours.Count;

        var tourIds = new string[tourTotal];
        var valid = new bool[tourTotal];
        var discovered = new bool[tourTotal];
        var cooling = new bool[tourTotal];
        var normName = new string[tourTotal];
        int allCount = 0;
        for (int i = 0; i < tourTotal; i++)
        {
            string id = tours[i].Id;
            tourIds[i] = id;
            normName[i] = string.Empty;
            if (tours.TryGet(id, out TourDef? definition, out int handle)
                && definition is not null)
            {
                valid[i] = true;
                allCount++;
                discovered[i] = live.Rules.Tours.IsTourDiscovered(handle);
                cooling[i] = live.Rules.Tours.IsTourOnCooldown(handle);
                normName[i] = (definition.Name ?? string.Empty).ToLowerInvariant();
            }
        }

        bool Matched(int i, string normalizedQuery) =>
            valid[i] && (normalizedQuery.Length == 0
                || normName[i].Contains(normalizedQuery, StringComparison.Ordinal));

        int MatchCount(string normalizedQuery)
        {
            int count = 0;
            for (int i = 0; i < tourTotal; i++)
            {
                if (Matched(i, normalizedQuery))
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

        bool VisibleAt(int i, string normalizedQuery, string key) =>
            Matched(i, normalizedQuery) && FilterAccepts(i, key);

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
        _hud.ClearTourSearch();
        _hud.SetTourFilter(string.Empty);
        _hud.RefreshTours();
        SettleTourSearchLayoutForSmoke();
        _hud.RefreshTours();

        Control? panel = _hud.GetNodeOrNull<Control>(panelPath);
        Control? vbox = _hud.GetNodeOrNull<Control>(vboxPath);
        Control? header = _hud.GetNodeOrNull<Control>(headerPath);
        Control? scroll = _hud.GetNodeOrNull<Control>(scrollPath);
        Control? rows = _hud.GetNodeOrNull<Control>(rowsPath);
        Control? tourList = _hud.GetNodeOrNull<Control>(tourListPath);
        Label? title = _hud.GetNodeOrNull<Label>(titlePath);
        Label? goldLabel = _hud.GetNodeOrNull<Label>(goldPath);
        HBoxContainer? filterRowNode = _hud.GetNodeOrNull<HBoxContainer>(filterRowPath);
        HBoxContainer? searchRowNode = _hud.GetNodeOrNull<HBoxContainer>(searchRowPath);
        HBoxContainer? searchRow = _hud.TourSearchRowNode;
        LineEdit? searchEdit = _hud.TourSearchField;
        Button? searchClear = _hud.TourSearchClearButton;
        Control? searchEmptyNode = _hud.GetNodeOrNull<Control>(searchEmptyPath);

        Rect2 panelRect = panel?.GetGlobalRect() ?? default;
        bool InsidePanel(Rect2 inner) =>
            inner.Position.X >= panelRect.Position.X - 0.5f
            && inner.Position.Y >= panelRect.Position.Y - 0.5f
            && inner.End.X <= panelRect.End.X + 0.5f
            && inner.End.Y <= panelRect.End.Y + 0.5f;
        bool OverlapBeyondHalf(Rect2 a, Rect2 b) =>
            MathF.Min(a.End.X, b.End.X) - MathF.Max(a.Position.X, b.Position.X) > 0.5f
            && MathF.Min(a.End.Y, b.End.Y) - MathF.Max(a.Position.Y, b.Position.Y) > 0.5f;

        var baselineRowText = new string[tourTotal];
        var baselineActionEnabled = new bool[tourTotal];
        var baselineDetailEnabled = new bool[tourTotal];
        for (int i = 0; i < tourTotal; i++)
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
        var baselineTourStates = new Dictionary<int, (int ExecNum, int BestScore)>();
        foreach (EntityId entity in live.World.EntitiesWith<TourState>())
        {
            TourState state = live.World.Get<TourState>(entity);
            baselineTourStates[entity.Value] = (state.ExecNum, state.BestScore);
        }

        string expectedTitle = "观光 · 已发现 " + baselineFound + "/" + tourTotal
            + " · 已执行 " + baselineFinished + "/" + tourTotal;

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
                || _hud.TourRowCount != tourTotal
                || _hud.TourDiscoverEnabled != baselineDiscoverEnabled
                || (title?.Text ?? string.Empty) != baselineTitle
                || (goldLabel?.Text ?? string.Empty) != baselineGoldLabel)
            {
                return false;
            }

            for (int i = 0; i < tourTotal; i++)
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

        bool noCommandOk = NoCommandUnchanged();

        // field：搜索行位于 HeaderRow 与 TourFilterRow 之间，行序 HeaderRow < TourSearchRow
        // < TourFilterRow < TourScroll；输入框 56 高 + 清除按钮 88×56；
        // 默认空搜索全量可见、两个空态都隐藏、EmptyStateSearch 挂 TourPanel 自身。
        Rect2 searchRowRect = searchRow?.GetGlobalRect() ?? default;
        Rect2 searchEditRect = searchEdit?.GetGlobalRect() ?? default;
        Rect2 searchClearRect = searchClear?.GetGlobalRect() ?? default;
        bool defaultStateOk = _hud.TourSearch == string.Empty
            && _hud.TourSearchText == string.Empty
            && searchEdit is not null
            && searchEdit.Text == string.Empty
            && _hud.TourSearchMatchCount == allCount
            && _hud.TourVisibleRowCount == allCount
            && _hud.TourRowCount == tourTotal
            && !_hud.TourSearchEmpty
            && !_hud.TourSearchEmptyVisible;
        bool fieldOk = searchRow is HBoxContainer
            && searchRow == searchRowNode
            && searchRow == _hud.TourSearchRowNode
            && vbox is not null
            && searchRow.GetParent() == vbox
            && searchRow.GetChildCount() == 2
            && searchEdit is not null
            && searchClear is not null
            && searchEdit == _hud.TourSearchField
            && searchClear == _hud.TourSearchClearButton
            && searchEdit.GetParent() == searchRow
            && searchClear.GetParent() == searchRow
            && searchEdit.PlaceholderText == "搜索名称"
            && searchEdit.ClearButtonEnabled
            && searchEdit.Size.Y >= 56f - 0.5f
            && searchClear is TouchTarget
            && searchClear.Text == "清除"
            && searchClear.Size.X >= 88f - 0.5f
            && searchClear.Size.Y >= 56f - 0.5f
            && InsidePanel(searchRowRect)
            && InsidePanel(searchEditRect)
            && InsidePanel(searchClearRect)
            && !OverlapBeyondHalf(searchEditRect, searchClearRect)
            && header is not null
            && filterRowNode is not null
            && scroll is not null
            && header.GetIndex() < searchRow.GetIndex()
            && searchRow.GetIndex() < filterRowNode.GetIndex()
            && filterRowNode.GetIndex() < scroll.GetIndex()
            && panel is not null
            && Mathf.Abs(panelRect.Size.Y - 508f) <= 1f
            && _hud.TourSearchEmptyActionNode is not null
            && _hud.TourSearchEmptyActionNode.Name == "Action"
            && searchEmptyNode is EmptyState
            && searchEmptyNode.GetParent() == panel
            && scroll.GetNodeOrNull("EmptyStateSearch") is null
            && rows is not null
            && rows.GetNodeOrNull("EmptyStateSearch") is null
            && tourList is not null
            && tourList.GetNodeOrNull("EmptyStateSearch") is null
            && defaultStateOk;

        // 现场取一条有效行归一后名称的前 1–2 字作查询；无可搜名称则跳过 narrow。
        string query = string.Empty;
        for (int i = 0; i < tourTotal && query.Length == 0; i++)
        {
            if (!valid[i] || normName[i].Length == 0)
            {
                continue;
            }

            string candidate = normName[i].Length >= 2
                ? normName[i].Substring(0, 2)
                : normName[i];
            if (MatchCount(candidate) > 0)
            {
                query = candidate;
            }
        }

        int narrowHits = query.Length > 0 ? MatchCount(query) : 0;
        bool narrowOk = true;
        bool narrowSkipped = false;
        if (query.Length > 0 && narrowHits > 0)
        {
            // narrow：只按 Name 匹配；行数不变；再叠加 undiscovered 筛选，
            // 搜索命中数不随筛选变化，行文案与可用性保持基线。
            _hud.SetTourSearch(query);
            bool narrowRowsOk = true;
            for (int i = 0; i < tourTotal; i++)
            {
                narrowRowsOk &= _hud.TourRowVisible(tourIds[i]) == Matched(i, query);
            }

            narrowOk &= _hud.TourSearch == query
                && _hud.TourSearchText == query
                && _hud.TourSearchMatchCount == narrowHits
                && _hud.TourVisibleRowCount == narrowHits
                && narrowRowsOk
                && _hud.TourRowCount == tourTotal
                && !_hud.TourSearchEmpty
                && !_hud.TourSearchEmptyVisible;

            _hud.SetTourFilter("undiscovered");
            int undiscoveredExpected = 0;
            bool overlayOk = _hud.TourFilter == "undiscovered"
                && _hud.TourSearchMatchCount == narrowHits;
            for (int i = 0; i < tourTotal; i++)
            {
                bool expected = VisibleAt(i, query, "undiscovered");
                if (expected)
                {
                    undiscoveredExpected++;
                }

                overlayOk &= _hud.TourRowVisible(tourIds[i]) == expected;
                overlayOk &= _hud.TourRowText(tourIds[i]) == baselineRowText[i]
                    && _hud.TourActionEnabled(tourIds[i]) == baselineActionEnabled[i]
                    && _hud.TourDetailEnabled(tourIds[i]) == baselineDetailEnabled[i];
            }

            overlayOk &= _hud.TourVisibleRowCount == undiscoveredExpected
                && _hud.TourRowCount == tourTotal;
            if (undiscoveredExpected == 0 && narrowHits > 0)
            {
                overlayOk &= !_hud.TourSearchEmpty
                    && !_hud.TourSearchEmptyVisible
                    && _hud.TourFilterEmpty
                    && _hud.TourFilterEmptyVisible;
            }

            narrowOk &= overlayOk;
            _hud.SetTourFilter(string.Empty);
            narrowOk &= _hud.TourFilter == string.Empty
                && _hud.TourVisibleRowCount == narrowHits;
        }
        else
        {
            narrowSkipped = true;
        }

        noCommandOk &= NoCommandUnchanged();

        // normalize：两侧去空白 + 小写；纯空白不过滤；无命中词与清空复位。
        bool normalizeOk = true;
        if (query.Length > 0)
        {
            string spacedUpper = "  " + query.ToUpperInvariant() + "  ";
            _hud.SetTourSearch(spacedUpper);
            normalizeOk &= _hud.TourSearch == query
                && _hud.TourSearchText == spacedUpper
                && _hud.TourSearchMatchCount == narrowHits
                && _hud.TourVisibleRowCount == narrowHits;
        }

        _hud.SetTourSearch("ZZ-NoSuchTour-zz");
        normalizeOk &= _hud.TourSearch == "zz-nosuchtour-zz"
            && _hud.TourSearchMatchCount == 0
            && _hud.TourVisibleRowCount == 0;
        _hud.SetTourSearch("   ");
        normalizeOk &= _hud.TourSearch == string.Empty
            && _hud.TourSearchMatchCount == allCount
            && _hud.TourVisibleRowCount == allCount;
        _hud.SetTourSearch(string.Empty);
        normalizeOk &= _hud.TourSearch == string.Empty
            && _hud.TourVisibleRowCount == allCount;
        _hud.ClearTourSearch();
        normalizeOk &= _hud.TourSearch == string.Empty
            && _hud.TourSearchText == string.Empty
            && _hud.TourVisibleRowCount == allCount;
        noCommandOk &= NoCommandUnchanged();

        // empty：无命中显示搜索空态（优先于筛选空）；节点挂 TourPanel 自身；
        // 有名称命中但被筛选切空时显示筛选空态。
        bool emptyOk = true;
        _hud.SetTourSearch("zz-nosuchtour-zz");
        emptyOk &= _hud.TourSearch == "zz-nosuchtour-zz"
            && _hud.TourSearchEmpty
            && _hud.TourSearchEmptyVisible
            && _hud.TourSearchEmptyText == "没有匹配的条目"
            && _hud.TourSearchEmptyActionText == "清除搜索"
            && _hud.TourVisibleRowCount == 0
            && !_hud.TourFilterEmptyVisible
            && searchEmptyNode is EmptyState
            && panel is not null
            && searchEmptyNode.GetParent() == panel
            && scroll is not null
            && scroll.GetNodeOrNull("EmptyStateSearch") is null
            && rows is not null
            && rows.GetNodeOrNull("EmptyStateSearch") is null
            && tourList is not null
            && tourList.GetNodeOrNull("EmptyStateSearch") is null
            && searchEmptyNode.Visible
            && searchEmptyNode.IsVisibleInTree();
        _hud.SetTourFilter("undiscovered");
        emptyOk &= _hud.TourSearchEmpty
            && _hud.TourSearchEmptyVisible
            && !_hud.TourFilterEmptyVisible
            && _hud.TourVisibleRowCount == 0;
        _hud.SetTourFilter(string.Empty);
        emptyOk &= !_hud.TourFilterEmptyVisible && _hud.TourSearchEmptyVisible;

        string[] tierKeys = { "discovered", "cooldown", "undiscovered" };
        int filterEmptyTier = -1;
        string filterEmptyQuery = string.Empty;
        for (int t = 0; t < tierKeys.Length && filterEmptyTier < 0; t++)
        {
            string key = tierKeys[t];
            for (int i = 0; i < tourTotal && filterEmptyTier < 0; i++)
            {
                if (!valid[i] || normName[i].Length == 0)
                {
                    continue;
                }

                for (int len = 1; len <= normName[i].Length && filterEmptyTier < 0; len++)
                {
                    string candidate = normName[i].Substring(0, len);
                    if (MatchCount(candidate) == 0)
                    {
                        continue;
                    }

                    int overlayVisible = 0;
                    for (int j = 0; j < tourTotal; j++)
                    {
                        if (VisibleAt(j, candidate, key))
                        {
                            overlayVisible++;
                        }
                    }

                    if (overlayVisible == 0)
                    {
                        filterEmptyTier = t;
                        filterEmptyQuery = candidate;
                    }
                }
            }
        }

        bool filterEmptySkipped = false;
        if (filterEmptyTier >= 0)
        {
            string key = tierKeys[filterEmptyTier];
            int overlayHits = MatchCount(filterEmptyQuery);
            _hud.SetTourSearch(filterEmptyQuery);
            _hud.SetTourFilter(key);
            emptyOk &= !_hud.TourSearchEmpty
                && !_hud.TourSearchEmptyVisible
                && _hud.TourFilterEmpty
                && _hud.TourFilterEmptyVisible
                && _hud.TourVisibleRowCount == 0
                && _hud.TourSearchMatchCount == overlayHits;
            _hud.SetTourFilter(string.Empty);
            emptyOk &= !_hud.TourFilterEmptyVisible
                && _hud.TourVisibleRowCount == overlayHits;
        }
        else
        {
            filterEmptySkipped = true;
        }

        _hud.ClearTourSearch();
        emptyOk &= _hud.TourSearch == string.Empty
            && _hud.TourVisibleRowCount == allCount
            && !_hud.TourSearchEmptyVisible
            && !_hud.TourFilterEmptyVisible;
        noCommandOk &= NoCommandUnchanged();

        // clear：走清除按钮真实 Pressed 信号链与空态 Action 真实信号链复位。
        bool clearOk = true;
        if (query.Length > 0)
        {
            _hud.SetTourSearch(query);
            _hud.PressTourSearchClear();
            clearOk &= _hud.TourSearch == string.Empty
                && _hud.TourSearchText == string.Empty
                && _hud.TourSearchMatchCount == allCount
                && _hud.TourVisibleRowCount == allCount
                && !_hud.TourSearchEmpty
                && !_hud.TourSearchEmptyVisible;
        }

        _hud.SetTourSearch("zz-nosuchtour-zz");
        Button? emptyAction = _hud.TourSearchEmptyActionNode;
        emptyAction?.EmitSignal(Button.SignalName.Pressed);
        clearOk &= emptyAction is not null
            && _hud.TourSearch == string.Empty
            && _hud.TourSearchText == string.Empty
            && _hud.TourSearchMatchCount == allCount
            && _hud.TourVisibleRowCount == allCount
            && !_hud.TourSearchEmpty
            && !_hud.TourSearchEmptyVisible;
        noCommandOk &= NoCommandUnchanged();

        // restore：搜索 + 筛选后走 BindTours 重绑路径复位；开合面板后关面板。
        string restoreQuery = query.Length > 0 ? query : "zz-nosuchtour-zz";
        _hud.SetTourSearch(restoreQuery);
        _hud.SetTourFilter("undiscovered");
        _hud.BindTours(_simHost);
        bool restoreOk = _hud.TourSearch == string.Empty
            && _hud.TourSearchText == string.Empty
            && _hud.TourFilter == string.Empty
            && _hud.TourFilterPressedAt(0)
            && _hud.TourVisibleRowCount == allCount
            && _hud.TourRowCount == tourTotal
            && !_hud.TourSearchEmpty
            && !_hud.TourSearchEmptyVisible
            && !_hud.TourFilterEmpty
            && !_hud.TourFilterEmptyVisible
            && title is not null
            && title.Text == expectedTitle;
        _hud.OpenTours();
        _hud.SetTourSearch(string.Empty);
        _hud.SetTourFilter(string.Empty);
        _hud.RefreshTours();
        restoreOk &= _hud.TourSearch == string.Empty
            && _hud.TourFilter == string.Empty
            && _hud.TourFilterPressedAt(0)
            && _hud.TourVisibleRowCount == allCount;
        _hud.CloseTours();
        restoreOk &= !_hud.ToursPanelOpen;
        noCommandOk &= NoCommandUnchanged();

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
            && narrowOk
            && normalizeOk
            && emptyOk
            && clearOk
            && noCommandOk
            && restoreOk;
        report = "tourSearch: field=" + fieldOk
            + " narrow=" + narrowOk
            + " normalize=" + normalizeOk
            + " empty=" + emptyOk
            + " clear=" + clearOk
            + " noCommand=" + noCommandOk
            + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        if (narrowSkipped)
        {
            report += "tourSearchNote: narrow skipped (no valid tour name)\n";
        }

        if (filterEmptySkipped)
        {
            report += "tourSearchNote: filter-empty skipped (no zero-overlap tier)\n";
        }

        return ok;
    }

    /// <summary>smoke 同步布局夹具：只触发容器排序与最小尺寸，不改生产几何。</summary>
    private void SettleTourSearchLayoutForSmoke()
    {
        Control? safe = _hud.GetNodeOrNull<Control>("SafeMargin");
        Control? vbox = _hud.GetNodeOrNull<Control>("SafeMargin/VBox");
        Control? infoSlot = vbox?.GetNodeOrNull<Control>("InfoSlot");
        Control? panel = infoSlot?.GetNodeOrNull<Control>("TourPanel");
        Control? tourVBox = panel?.GetNodeOrNull<Control>("TourVBox");
        Control? header = tourVBox?.GetNodeOrNull<Control>("HeaderRow");
        Control? searchRow = tourVBox?.GetNodeOrNull<Control>("TourSearchRow");
        Control? filterRow = tourVBox?.GetNodeOrNull<Control>("TourFilterRow");
        Control? scroll = tourVBox?.GetNodeOrNull<Control>("TourScroll");
        Control? rows = scroll?.GetNodeOrNull<Control>("TourRows");
        Control? searchEdit = searchRow?.GetNodeOrNull<Control>("TourSearchEdit");
        Control? searchClear = searchRow?.GetNodeOrNull<Control>("TourSearchClearButton");
        searchEdit?.UpdateMinimumSize();
        searchClear?.UpdateMinimumSize();
        searchRow?.UpdateMinimumSize();
        if (filterRow is not null)
        {
            for (int i = 0; i < filterRow.GetChildCount(); i++)
            {
                if (filterRow.GetChild(i) is Control button)
                {
                    button.UpdateMinimumSize();
                }
            }
        }

        safe?.Notification((int)Container.NotificationSortChildren);
        vbox?.Notification((int)Container.NotificationSortChildren);
        infoSlot?.Notification((int)Container.NotificationSortChildren);
        panel?.Notification((int)Container.NotificationSortChildren);
        tourVBox?.Notification((int)Container.NotificationSortChildren);
        header?.Notification((int)Container.NotificationSortChildren);
        searchRow?.Notification((int)Container.NotificationSortChildren);
        filterRow?.Notification((int)Container.NotificationSortChildren);
        scroll?.Notification((int)Container.NotificationSortChildren);
        rows?.Notification((int)Container.NotificationSortChildren);
        filterRow?.UpdateMinimumSize();
        tourVBox?.UpdateMinimumSize();
        panel?.UpdateMinimumSize();
    }
}
