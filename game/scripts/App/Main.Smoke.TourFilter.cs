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
    /// 第 106 项 smoke：观光面板状态筛选（全部 / 未发现 / 已发现 / 冷却中）+ 筛选空态一键看全部。
    /// 期望值全部从现场 live.Content.Tours 与 live.Rules.Tours.IsTourDiscovered /
    /// IsTourOnCooldown 逐条现算，不写死条数与状态；整段零命令、不发发现/执行/详情/关闭/
    /// 下一步信号，不改金币、观光状态、行文案与可用性。
    /// </summary>
    private bool RunTourFilterSmoke(ISimulation live, out string report)
    {
        const string panelPath = "SafeMargin/VBox/InfoSlot/TourPanel";
        const string vboxPath = panelPath + "/TourVBox";
        const string headerPath = vboxPath + "/HeaderRow";
        const string titlePath = headerPath + "/TourTitle";
        const string goldPath = headerPath + "/TourGoldLabel";
        const string filterRowPath = vboxPath + "/TourFilterRow";
        const string scrollPath = vboxPath + "/TourScroll";
        const string rowsPath = scrollPath + "/TourRows";
        const string tourListPath = rowsPath + "/TourList";
        const string filterEmptyPath = panelPath + "/EmptyStateFilter";

        ISimulation simulation = _simHost.Simulation;
        IContent content = simulation.Content;
        IContentTable<TourDef> tours = content.Tours;
        int tourTotal = tours.Count;

        var tourIds = new string[tourTotal];
        var valid = new bool[tourTotal];
        var discovered = new bool[tourTotal];
        var cooling = new bool[tourTotal];
        int allCount = 0;
        int undiscoveredCount = 0;
        int discoveredCount = 0;
        int cooldownCount = 0;
        for (int i = 0; i < tourTotal; i++)
        {
            string id = tours[i].Id;
            tourIds[i] = id;
            if (tours.TryGet(id, out TourDef? definition, out int handle)
                && definition is not null)
            {
                valid[i] = true;
                allCount++;
                discovered[i] = live.Rules.Tours.IsTourDiscovered(handle);
                cooling[i] = live.Rules.Tours.IsTourOnCooldown(handle);
                if (!discovered[i])
                {
                    undiscoveredCount++;
                }
                else if (cooling[i])
                {
                    cooldownCount++;
                }
                else
                {
                    discoveredCount++;
                }
            }
        }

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
        _hud.SetTourFilter(string.Empty);
        _hud.RefreshTours();
        SettleTourFilterLayoutForSmoke();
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
        HBoxContainer filterRow = _hud.TourFilterRowNode;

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

        // field：筛选行位于 HeaderRow 与 TourScroll 之间；四个按钮 88/144/144/144 × 56、
        // 共享 ButtonGroup、都在面板内且两两不重叠；默认「全部」按下且全量可见。
        string[] expectedLabels = { "全部", "未发现", "已发现", "冷却中" };
        float[] expectedWidths = { 88f, 144f, 144f, 144f };
        Button firstFilterButton = _hud.TourFilterButtonAt(0);
        ButtonGroup? filterGroup = firstFilterButton?.ButtonGroup;
        bool fieldOk = _hud.TourFilterTabs == 4
            && filterRowNode is HBoxContainer
            && filterRow == filterRowNode
            && vbox is not null
            && filterRow.GetParent() == vbox
            && header is not null
            && scroll is not null
            && header.GetIndex() < filterRow.GetIndex()
            && filterRow.GetIndex() < scroll.GetIndex()
            && panel is not null
            && Mathf.Abs(panelRect.Size.Y - 508f) <= 1f
            && filterGroup is not null
            && !filterGroup.AllowUnpress
            && _hud.TourFilter == string.Empty
            && _hud.TourFilterPressedAt(0)
            && !_hud.TourFilterPressedAt(1)
            && !_hud.TourFilterPressedAt(2)
            && !_hud.TourFilterPressedAt(3)
            && _hud.TourVisibleRowCount == allCount
            && _hud.TourRowCount == tourTotal
            && !_hud.TourFilterEmpty
            && !_hud.TourFilterEmptyVisible;
        var filterRects = new List<Rect2>();
        for (int i = 0; i < 4; i++)
        {
            Button button = _hud.TourFilterButtonAt(i);
            Rect2 buttonRect = button.GetGlobalRect();
            fieldOk &= button is TouchTarget target
                && target.ToggleMode
                && button.ButtonGroup == filterGroup
                && button.Name == "TourFilterButton" + i
                && _hud.TourFilterTextAt(i) == expectedLabels[i]
                && button.Text == expectedLabels[i]
                && button.GetParent() == filterRow
                && button.Size.X >= expectedWidths[i] - 0.5f
                && button.Size.Y >= 56f - 0.5f
                && InsidePanel(buttonRect);
            for (int j = 0; j < filterRects.Count; j++)
            {
                fieldOk &= !OverlapBeyondHalf(filterRects[j], buttonRect);
            }

            filterRects.Add(buttonRect);
        }

        // tabs：走四个筛选按钮的 Pressed 真实信号链切档，按钮互斥且状态键归一。
        bool tabsOk = true;
        _hud.PressTourFilter(1);
        tabsOk &= _hud.TourFilter == "undiscovered"
            && _hud.TourFilterPressedAt(1)
            && !_hud.TourFilterPressedAt(0)
            && !_hud.TourFilterPressedAt(2)
            && !_hud.TourFilterPressedAt(3);
        _hud.PressTourFilter(2);
        tabsOk &= _hud.TourFilter == "discovered"
            && _hud.TourFilterPressedAt(2)
            && !_hud.TourFilterPressedAt(0)
            && !_hud.TourFilterPressedAt(1)
            && !_hud.TourFilterPressedAt(3);
        _hud.PressTourFilter(3);
        tabsOk &= _hud.TourFilter == "cooldown"
            && _hud.TourFilterPressedAt(3)
            && !_hud.TourFilterPressedAt(0)
            && !_hud.TourFilterPressedAt(1)
            && !_hud.TourFilterPressedAt(2);
        _hud.PressTourFilter(0);
        tabsOk &= _hud.TourFilter == string.Empty
            && _hud.TourFilterPressedAt(0)
            && !_hud.TourFilterPressedAt(1)
            && !_hud.TourFilterPressedAt(2)
            && !_hud.TourFilterPressedAt(3);

        // filter：逐条核对行显隐（只看现场 Rules.Tours 的状态），隐藏行文案与可用性照旧。
        bool rowsMatchBaselineOk = true;
        bool FilterCheck(string key, Func<int, bool> expectedAt, int expectedVisible)
        {
            _hud.SetTourFilter(key);
            bool ok = _hud.TourFilter == key;
            int expectedRows = 0;
            for (int i = 0; i < tourTotal; i++)
            {
                bool expected = expectedAt(i);
                if (expected)
                {
                    expectedRows++;
                }

                ok &= _hud.TourRowVisible(tourIds[i]) == expected;
                rowsMatchBaselineOk &= _hud.TourRowText(tourIds[i]) == baselineRowText[i]
                    && _hud.TourActionEnabled(tourIds[i]) == baselineActionEnabled[i]
                    && _hud.TourDetailEnabled(tourIds[i]) == baselineDetailEnabled[i];
            }

            ok &= expectedRows == expectedVisible
                && _hud.TourVisibleRowCount == expectedVisible
                && _hud.TourRowCount == tourTotal;
            return ok;
        }

        bool filterOk = FilterCheck(
                "undiscovered",
                i => valid[i] && !discovered[i],
                undiscoveredCount)
            && FilterCheck(
                "discovered",
                i => valid[i] && discovered[i] && !cooling[i],
                discoveredCount)
            && FilterCheck(
                "cooldown",
                i => valid[i] && discovered[i] && cooling[i],
                cooldownCount)
            && rowsMatchBaselineOk;
        _hud.SetTourFilter("invalid");
        filterOk &= _hud.TourFilter == string.Empty
            && _hud.TourFilterPressedAt(0)
            && _hud.TourVisibleRowCount == allCount;
        _hud.SetTourFilter("  ");
        filterOk &= _hud.TourFilter == string.Empty
            && _hud.TourFilterPressedAt(0)
            && _hud.TourVisibleRowCount == allCount;
        _hud.SetTourFilter(null);
        filterOk &= _hud.TourFilter == string.Empty
            && _hud.TourFilterPressedAt(0)
            && _hud.TourVisibleRowCount == allCount;

        // empty：找现场 0 行档（discovered 优先，再 cooldown，再 undiscovered）；
        // 有空态档时严格断言，无则跳过并记注记。
        int zeroTabIndex = -1;
        string zeroTabKey = string.Empty;
        if (allCount > 0 && discoveredCount == 0)
        {
            zeroTabIndex = 2;
            zeroTabKey = "discovered";
        }
        else if (allCount > 0 && cooldownCount == 0)
        {
            zeroTabIndex = 3;
            zeroTabKey = "cooldown";
        }
        else if (allCount > 0 && undiscoveredCount == 0)
        {
            zeroTabIndex = 1;
            zeroTabKey = "undiscovered";
        }

        Control? filterEmptyNode = _hud.GetNodeOrNull<Control>(filterEmptyPath);
        bool emptyOk;
        bool actionOk = true;
        if (zeroTabIndex >= 0)
        {
            emptyOk = filterEmptyNode is EmptyState
                && panel is not null
                && filterEmptyNode.GetParent() == panel
                && scroll is not null
                && filterEmptyNode.GetParent() != scroll
                && rows is not null
                && rows.GetNodeOrNull("EmptyStateFilter") is null
                && tourList is not null
                && tourList.GetNodeOrNull("EmptyStateFilter") is null
                && _hud.TourFilterEmptyText == "这一类还没有条目"
                && _hud.TourFilterEmptyActionText == "看全部"
                && _hud.TourFilterEmptyActionNode is not null;
            _hud.SetTourFilter(zeroTabKey);
            emptyOk &= filterEmptyNode is not null
                && filterEmptyNode.Visible
                && filterEmptyNode.IsVisibleInTree()
                && _hud.TourFilterEmpty
                && _hud.TourFilterEmptyVisible
                && _hud.TourVisibleRowCount == 0;
            _hud.SetTourFilter(string.Empty);
            emptyOk &= filterEmptyNode is not null
                && !filterEmptyNode.Visible
                && !_hud.TourFilterEmpty
                && !_hud.TourFilterEmptyVisible
                && _hud.TourVisibleRowCount == allCount;

            _hud.SetTourFilter(zeroTabKey);
            _hud.PressTourFilterEmptyAction();
            actionOk = _hud.TourFilter == string.Empty
                && _hud.TourFilterPressedAt(0)
                && !_hud.TourFilterPressedAt(1)
                && !_hud.TourFilterPressedAt(2)
                && !_hud.TourFilterPressedAt(3)
                && _hud.TourVisibleRowCount == allCount
                && !_hud.TourFilterEmpty
                && !_hud.TourFilterEmptyVisible;
        }
        else
        {
            emptyOk = true;
            actionOk = true;
            _hud.SetTourFilter("undiscovered");
            emptyOk &= !_hud.TourFilterEmpty && !_hud.TourFilterEmptyVisible;
            _hud.SetTourFilter("discovered");
            emptyOk &= !_hud.TourFilterEmpty && !_hud.TourFilterEmptyVisible;
            _hud.SetTourFilter("cooldown");
            emptyOk &= !_hud.TourFilterEmpty && !_hud.TourFilterEmptyVisible;
            _hud.SetTourFilter(string.Empty);
        }

        // counts：标题与金币标签全表口径各档一致；行数恒为内容表条数；
        // 发现 / 执行计数与「发现观光点」可用性不因筛选改变。
        bool countsOk = title is not null
            && title.Text == expectedTitle
            && title.Text == baselineTitle;
        string[] allKeys = { string.Empty, "undiscovered", "discovered", "cooldown" };
        for (int i = 0; i < allKeys.Length; i++)
        {
            _hud.SetTourFilter(allKeys[i]);
            countsOk &= title is not null
                && title.Text == expectedTitle
                && goldLabel is not null
                && goldLabel.Text == baselineGoldLabel
                && _hud.TourDiscoverEnabled == baselineDiscoverEnabled
                && _hud.TourRowCount == tourTotal
                && live.Rules.Tours.FoundCount() == baselineFound
                && live.Rules.Tours.FinishedCount() == baselineFinished;
        }

        noCommandOk &= NoCommandUnchanged();

        // restore：复位筛选并收面板；重绑路径（Bind）把筛选复位回「全部」。
        _hud.SetTourFilter(string.Empty);
        _hud.RefreshTours();
        bool restoreOk = _hud.TourFilter == string.Empty
            && _hud.TourFilterPressedAt(0)
            && !_hud.TourFilterPressedAt(1)
            && !_hud.TourFilterPressedAt(2)
            && !_hud.TourFilterPressedAt(3)
            && _hud.TourVisibleRowCount == allCount
            && _hud.TourRowCount == tourTotal
            && !_hud.TourFilterEmpty
            && !_hud.TourFilterEmptyVisible
            && title is not null
            && title.Text == expectedTitle;
        _hud.SetTourFilter("discovered");
        _hud.RefreshTours();
        _hud.BindTours(_simHost);
        restoreOk &= _hud.TourFilter == string.Empty
            && _hud.TourFilterPressedAt(0)
            && !_hud.TourFilterPressedAt(1)
            && !_hud.TourFilterPressedAt(2)
            && !_hud.TourFilterPressedAt(3)
            && _hud.TourVisibleRowCount == allCount
            && _hud.TourRowCount == tourTotal
            && !_hud.TourFilterEmptyVisible;
        _hud.OpenTours();
        _hud.SetTourFilter(string.Empty);
        _hud.RefreshTours();
        restoreOk &= _hud.TourFilter == string.Empty && _hud.TourFilterPressedAt(0);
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
            && tabsOk
            && filterOk
            && emptyOk
            && actionOk
            && countsOk
            && noCommandOk
            && restoreOk;
        report = "tourFilter: field=" + fieldOk
            + " tabs=" + tabsOk
            + " filter=" + filterOk
            + " empty=" + emptyOk
            + " action=" + actionOk
            + " counts=" + countsOk
            + " noCommand=" + noCommandOk
            + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        if (zeroTabIndex < 0)
        {
            report += "tourFilterNote: empty=none skipped\n";
        }

        return ok;
    }

    /// <summary>smoke 同步布局夹具：只触发容器排序与最小尺寸，不改生产几何。</summary>
    private void SettleTourFilterLayoutForSmoke()
    {
        Control? safe = _hud.GetNodeOrNull<Control>("SafeMargin");
        Control? vbox = _hud.GetNodeOrNull<Control>("SafeMargin/VBox");
        Control? infoSlot = vbox?.GetNodeOrNull<Control>("InfoSlot");
        Control? panel = infoSlot?.GetNodeOrNull<Control>("TourPanel");
        Control? tourVBox = panel?.GetNodeOrNull<Control>("TourVBox");
        Control? header = tourVBox?.GetNodeOrNull<Control>("HeaderRow");
        Control? filterRow = tourVBox?.GetNodeOrNull<Control>("TourFilterRow");
        Control? scroll = tourVBox?.GetNodeOrNull<Control>("TourScroll");
        Control? rows = scroll?.GetNodeOrNull<Control>("TourRows");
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
        filterRow?.Notification((int)Container.NotificationSortChildren);
        scroll?.Notification((int)Container.NotificationSortChildren);
        rows?.Notification((int)Container.NotificationSortChildren);
        filterRow?.UpdateMinimumSize();
        tourVBox?.UpdateMinimumSize();
        panel?.UpdateMinimumSize();
    }
}
