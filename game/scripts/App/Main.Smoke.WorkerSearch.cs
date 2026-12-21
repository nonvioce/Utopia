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
    /// 第 102 项 smoke：工人面板名称搜索框（可雇模板 / 在岗工人名称子串匹配、归一 /
    /// 搜索空态与清除 / 零命令副作用）。
    /// 期望值全部从现场 Content.Workers、在岗 Worker 实体与规则接口逐条现算，不写死条数。
    /// </summary>
    private bool RunWorkerSearchSmoke(out string report)
    {
        const string panelPath = "SafeMargin/VBox/InfoSlot/WorkerPanel";
        const string vboxPath = panelPath + "/WorkerVBox";
        const string headerPath = vboxPath + "/HeaderRow";
        const string scrollPath = vboxPath + "/WorkerScroll";
        const string rowsPath = scrollPath + "/WorkerRows";
        const string hireListPath = rowsPath + "/HireList";
        const string workerListPath = rowsPath + "/WorkerList";
        const string titlePath = headerPath + "/WorkerTitle";
        const string searchEmptyPath = panelPath + "/EmptyStateSearch";

        ISimulation live = _simHost.Simulation;
        IContent content = live.Content;
        IContentTable<WorkerDef> workers = content.Workers;
        int hireTotal = workers.Count;

        static string Normalize(string? text) =>
            (text ?? string.Empty).Trim().ToLowerInvariant();

        static bool NameMatches(string? name, string normalizedQuery) =>
            normalizedQuery.Length == 0
            || (name ?? string.Empty).ToLowerInvariant()
                .Contains(normalizedQuery, StringComparison.Ordinal);

        var hireIds = new string[hireTotal];
        var hireNames = new string[hireTotal];
        var hireValid = new bool[hireTotal];
        for (int i = 0; i < hireTotal; i++)
        {
            string id = workers[i].Id;
            hireIds[i] = id;
            hireNames[i] = string.Empty;
            if (workers.TryGet(id, out WorkerDef? definition, out _)
                && definition is not null)
            {
                hireValid[i] = true;
                hireNames[i] = definition.Name ?? string.Empty;
            }
        }

        var workerIds = new List<int>();
        foreach (EntityId entity in live.World.EntitiesWith<Worker>())
        {
            workerIds.Add(entity.Value);
        }

        workerIds.Sort();
        int workerTotal = workerIds.Count;
        var workerNames = new string[workerTotal];
        var workerValid = new bool[workerTotal];
        for (int i = 0; i < workerTotal; i++)
        {
            workerNames[i] = string.Empty;
            if (live.World.TryGet(new EntityId(workerIds[i]), out Worker worker)
                && workers.Contains(worker.WorkerHandle))
            {
                workerValid[i] = true;
                workerNames[i] = workers[worker.WorkerHandle].Name ?? string.Empty;
            }
        }

        int NameMatchCount(string normalizedQuery)
        {
            int count = 0;
            for (int i = 0; i < hireTotal; i++)
            {
                if (hireValid[i] && NameMatches(hireNames[i], normalizedQuery))
                {
                    count++;
                }
            }

            for (int i = 0; i < workerTotal; i++)
            {
                if (workerValid[i] && NameMatches(workerNames[i], normalizedQuery))
                {
                    count++;
                }
            }

            return count;
        }

        int hudHireEvents = 0;
        int hudFireEvents = 0;
        int hudBuyEquipEvents = 0;
        int hudLocateEvents = 0;
        int panelHireEvents = 0;
        int panelDetailEvents = 0;
        int panelEntityDetailEvents = 0;
        int panelFireEvents = 0;
        int panelBuyEquipEvents = 0;
        int panelLocateEvents = 0;
        int panelNextStepEvents = 0;
        int workerHiredEvents = 0;
        int workerFiredEvents = 0;
        int equipmentBoughtEvents = 0;

        Hud.HireWorkerRequestedEventHandler onHudHire = _ => hudHireEvents++;
        Hud.FireWorkerRequestedEventHandler onHudFire = _ => hudFireEvents++;
        Hud.BuyEquipmentRequestedEventHandler onHudBuyEquip = (_, _) => hudBuyEquipEvents++;
        Hud.WorkerLocateRequestedEventHandler onHudLocate = _ => hudLocateEvents++;
        WorkerPanel? workerPanelNode = _hud.GetNodeOrNull<WorkerPanel>(panelPath);
        WorkerPanel.HireRequestedEventHandler onPanelHire = _ => panelHireEvents++;
        WorkerPanel.DetailRequestedEventHandler onPanelDetail = _ => panelDetailEvents++;
        WorkerPanel.EntityDetailRequestedEventHandler onPanelEntityDetail =
            _ => panelEntityDetailEvents++;
        WorkerPanel.FireRequestedEventHandler onPanelFire = _ => panelFireEvents++;
        WorkerPanel.BuyEquipmentRequestedEventHandler onPanelBuyEquip =
            (_, _) => panelBuyEquipEvents++;
        WorkerPanel.LocateRequestedEventHandler onPanelLocate = _ => panelLocateEvents++;
        WorkerPanel.NextStepRequestedEventHandler onPanelNextStep = _ => panelNextStepEvents++;
        void OnWorkerHired(int workerId, int workerHandle) => workerHiredEvents++;
        void OnWorkerFired(int workerId, int workerHandle) => workerFiredEvents++;
        void OnEquipmentBought(int workerId, int equipmentHandle) => equipmentBoughtEvents++;

        _hud.HireWorkerRequested += onHudHire;
        _hud.FireWorkerRequested += onHudFire;
        _hud.BuyEquipmentRequested += onHudBuyEquip;
        _hud.WorkerLocateRequested += onHudLocate;
        if (workerPanelNode is not null)
        {
            workerPanelNode.HireRequested += onPanelHire;
            workerPanelNode.DetailRequested += onPanelDetail;
            workerPanelNode.EntityDetailRequested += onPanelEntityDetail;
            workerPanelNode.FireRequested += onPanelFire;
            workerPanelNode.BuyEquipmentRequested += onPanelBuyEquip;
            workerPanelNode.LocateRequested += onPanelLocate;
            workerPanelNode.NextStepRequested += onPanelNextStep;
        }

        _simHost.WorkerHired += OnWorkerHired;
        _simHost.WorkerFired += OnWorkerFired;
        _simHost.WorkerEquipmentBought += OnEquipmentBought;

        _hud.OpenWorkers();
        _hud.ClearWorkerSearch();
        _hud.RefreshWorkers();
        SettleWorkerSearchLayoutForSmoke();
        _hud.RefreshWorkers();

        Control? panel = _hud.GetNodeOrNull<Control>(panelPath);
        Control? vbox = _hud.GetNodeOrNull<Control>(vboxPath);
        Control? header = _hud.GetNodeOrNull<Control>(headerPath);
        Control? scroll = _hud.GetNodeOrNull<Control>(scrollPath);
        Control? rows = _hud.GetNodeOrNull<Control>(rowsPath);
        Control? hireList = _hud.GetNodeOrNull<Control>(hireListPath);
        Control? workerList = _hud.GetNodeOrNull<Control>(workerListPath);
        Label? title = _hud.GetNodeOrNull<Label>(titlePath);
        Control? searchRowNode = _hud.GetNodeOrNull<Control>(vboxPath + "/WorkerSearchRow");
        LineEdit? searchEditNode =
            _hud.GetNodeOrNull<LineEdit>(vboxPath + "/WorkerSearchRow/WorkerSearchEdit");
        Button? searchClearNode =
            _hud.GetNodeOrNull<Button>(vboxPath + "/WorkerSearchRow/WorkerSearchClearButton");
        HBoxContainer? searchRow = _hud.WorkerSearchRowNode;
        LineEdit? searchEdit = _hud.WorkerSearchField;
        Button? searchClear = _hud.WorkerSearchClearButton;

        var baselineHireEnabled = new bool[hireTotal];
        for (int i = 0; i < hireTotal; i++)
        {
            baselineHireEnabled[i] = _hud.WorkerHireEnabled(hireIds[i]);
        }

        var baselineWorkerFireEnabled = new bool[workerTotal];
        var baselineWorkerName = new string[workerTotal];
        var baselineWorkerStatus = new string[workerTotal];
        var baselineWorkerEquip = new string[workerTotal];
        for (int i = 0; i < workerTotal; i++)
        {
            int id = workerIds[i];
            baselineWorkerFireEnabled[i] = _hud.WorkerFireEnabled(id);
            baselineWorkerName[i] = _hud.WorkerRowName(id);
            baselineWorkerStatus[i] = _hud.WorkerRowStatus(id);
            baselineWorkerEquip[i] = _hud.WorkerRowEquipment(id);
        }

        long baselineGold = GoldOf(live);
        int baselineHousingUsed = live.Rules.Workers.HousingUsed();
        int baselineHousingCapacity = live.Rules.Workers.HousingCapacity();
        string baselineGuidance = workerPanelNode?.GuidanceText ?? string.Empty;
        bool baselineGuidanceVisible = workerPanelNode is not null && workerPanelNode.GuidanceVisible;
        var baselineWorkerIdSet = new HashSet<int>(workerIds);

        bool SameWorkerIds()
        {
            int count = 0;
            foreach (EntityId entity in live.World.EntitiesWith<Worker>())
            {
                if (!baselineWorkerIdSet.Contains(entity.Value))
                {
                    return false;
                }

                count++;
            }

            return count == workerTotal;
        }

        bool NoCommandUnchanged()
        {
            if (hudHireEvents != 0
                || hudFireEvents != 0
                || hudBuyEquipEvents != 0
                || hudLocateEvents != 0
                || panelHireEvents != 0
                || panelDetailEvents != 0
                || panelEntityDetailEvents != 0
                || panelFireEvents != 0
                || panelBuyEquipEvents != 0
                || panelLocateEvents != 0
                || panelNextStepEvents != 0
                || workerHiredEvents != 0
                || workerFiredEvents != 0
                || equipmentBoughtEvents != 0
                || GoldOf(live) != baselineGold
                || live.Rules.Workers.HousingUsed() != baselineHousingUsed
                || live.Rules.Workers.HousingCapacity() != baselineHousingCapacity
                || !SameWorkerIds()
                || _hud.WorkerHireRowCount != hireTotal
                || _hud.WorkerRowCount != workerTotal
                || !_hud.WorkerPanelOpen
                || _hud.WorkerDetailOpen
                || workerPanelNode is null
                || workerPanelNode.GuidanceText != baselineGuidance
                || workerPanelNode.GuidanceVisible != baselineGuidanceVisible)
            {
                return false;
            }

            for (int i = 0; i < hireTotal; i++)
            {
                if (_hud.WorkerHireEnabled(hireIds[i]) != baselineHireEnabled[i])
                {
                    return false;
                }
            }

            for (int i = 0; i < workerTotal; i++)
            {
                int id = workerIds[i];
                if (_hud.WorkerFireEnabled(id) != baselineWorkerFireEnabled[i]
                    || _hud.WorkerRowName(id) != baselineWorkerName[i]
                    || _hud.WorkerRowStatus(id) != baselineWorkerStatus[i]
                    || _hud.WorkerRowEquipment(id) != baselineWorkerEquip[i])
                {
                    return false;
                }
            }

            return true;
        }

        int total = hireTotal + workerTotal;
        bool defaultStateOk = _hud.WorkerSearch == string.Empty
            && _hud.WorkerSearchText == string.Empty
            && searchEdit is not null
            && searchEdit.Text == string.Empty
            && _hud.WorkerSearchMatchCount == total
            && _hud.WorkerVisibleRowCount == total
            && _hud.VisibleWorkerHireRowCount == hireTotal
            && _hud.VisibleWorkerRowCount == workerTotal
            && _hud.WorkerHireRowCount == hireTotal
            && _hud.WorkerRowCount == workerTotal
            && _hud.WorkerRowCount == live.Rules.Workers.WorkerCount()
            && !_hud.WorkerSearchEmpty
            && !_hud.WorkerSearchEmptyVisible
            && _hud.WorkerHireTitleVisible
            && _hud.WorkerListTitleVisible;
        bool fieldOk = searchRow is not null
            && searchRow == _hud.WorkerSearchRowNode
            && searchRowNode is HBoxContainer
            && searchRowNode == searchRow
            && vbox is not null
            && searchRow.GetParent() == vbox
            && searchEdit is not null
            && searchClear is not null
            && searchEditNode == searchEdit
            && searchClearNode == searchClear
            && _hud.WorkerSearchField == searchEdit
            && _hud.WorkerSearchClearButton == searchClear
            && searchEdit.GetParent() == searchRow
            && searchClear.GetParent() == searchRow
            && searchEdit.PlaceholderText == "搜索名称"
            && searchEdit.ClearButtonEnabled
            && searchEdit.Size.Y >= 56f - 0.5f
            && searchClear is TouchTarget
            && searchClear.Text == "清除"
            && searchClear.Size.X >= 88f - 0.5f
            && searchClear.Size.Y >= 56f - 0.5f
            && header is not null
            && scroll is not null
            && header.GetIndex() < searchRow.GetIndex()
            && searchRow.GetIndex() < scroll.GetIndex()
            && defaultStateOk;

        string query = string.Empty;
        for (int i = 0; i < hireTotal && query.Length == 0; i++)
        {
            string name = (hireNames[i] ?? string.Empty).Trim();
            if (name.Length == 0)
            {
                continue;
            }

            string two = name.Length >= 2 ? name.Substring(0, 2) : name;
            if (NameMatchCount(Normalize(two)) > 0)
            {
                query = two;
                break;
            }

            string one = name.Substring(0, 1);
            if (one != two && NameMatchCount(Normalize(one)) > 0)
            {
                query = one;
            }
        }

        string normalizedQuery = Normalize(query);
        int expectedHireHits = 0;
        int expectedWorkerHits = 0;
        for (int i = 0; i < hireTotal; i++)
        {
            if (hireValid[i] && NameMatches(hireNames[i], normalizedQuery))
            {
                expectedHireHits++;
            }
        }

        for (int i = 0; i < workerTotal; i++)
        {
            if (workerValid[i] && NameMatches(workerNames[i], normalizedQuery))
            {
                expectedWorkerHits++;
            }
        }

        int expectedHits = expectedHireHits + expectedWorkerHits;
        bool narrowOk = false;
        bool normalizeOk = false;
        bool emptyOk = false;
        bool clearOk = false;
        var skippedNotes = new List<string>();

        if (query.Length > 0)
        {
            _hud.SetWorkerSearch(query);
            bool rowsMatch = true;
            for (int i = 0; i < hireTotal; i++)
            {
                bool expected = hireValid[i] && NameMatches(hireNames[i], normalizedQuery);
                rowsMatch &= _hud.WorkerHireRowVisible(hireIds[i]) == expected;
            }

            for (int i = 0; i < workerTotal; i++)
            {
                bool expected = workerValid[i] && NameMatches(workerNames[i], normalizedQuery);
                rowsMatch &= _hud.WorkerRowVisible(workerIds[i]) == expected;
            }

            bool titlesOk = _hud.WorkerHireTitleVisible == (hireTotal == 0 || expectedHireHits > 0)
                && _hud.WorkerListTitleVisible == (workerTotal == 0 || expectedWorkerHits > 0);
            narrowOk = expectedHits > 0
                && _hud.WorkerSearch == normalizedQuery
                && _hud.WorkerSearchText == query
                && _hud.WorkerSearchMatchCount == expectedHits
                && _hud.WorkerVisibleRowCount == expectedHits
                && _hud.VisibleWorkerHireRowCount == expectedHireHits
                && _hud.VisibleWorkerRowCount == expectedWorkerHits
                && rowsMatch
                && titlesOk
                && _hud.WorkerHireRowCount == hireTotal
                && _hud.WorkerRowCount == workerTotal
                && !_hud.WorkerSearchEmpty
                && !_hud.WorkerSearchEmptyVisible;
        }

        string spacedUpper = "  " + query.ToUpperInvariant() + "  ";
        _hud.SetWorkerSearch(spacedUpper);
        bool upperOk = query.Length > 0
            && _hud.WorkerSearch == normalizedQuery
            && _hud.WorkerSearchText == spacedUpper
            && _hud.WorkerSearchMatchCount == expectedHits
            && _hud.WorkerVisibleRowCount == expectedHits;
        _hud.SetWorkerSearch("   ");
        bool blankOk = _hud.WorkerSearch == string.Empty
            && _hud.WorkerVisibleRowCount == total
            && _hud.WorkerSearchMatchCount == total
            && !_hud.WorkerSearchEmpty;

        bool idProbeOk = true;
        string probeId = string.Empty;
        for (int i = 0; i < hireTotal && probeId.Length == 0; i++)
        {
            string candidateId = hireIds[i];
            string normalizedId = Normalize(candidateId);
            if (normalizedId.Length > 0 && NameMatchCount(normalizedId) == 0)
            {
                probeId = candidateId;
            }
        }

        if (probeId.Length > 0)
        {
            _hud.SetWorkerSearch(probeId);
            idProbeOk = _hud.WorkerSearch == Normalize(probeId)
                && _hud.WorkerSearchMatchCount == 0
                && _hud.WorkerVisibleRowCount == 0
                && _hud.WorkerSearchEmpty == (total > 0)
                && _hud.WorkerSearchEmptyVisible == (total > 0);
        }
        else
        {
            skippedNotes.Add("id skipped (every id appears in a name)");
        }

        bool noMatchTextOk = true;
        string[] noMatchSamples = { "力量", "金", "作业中", "休息", "空闲" };
        for (int i = 0; i < noMatchSamples.Length; i++)
        {
            string sample = noMatchSamples[i];
            string normalizedSample = Normalize(sample);
            if (NameMatchCount(normalizedSample) > 0)
            {
                skippedNotes.Add(sample + " skipped (appears in a worker name)");
                continue;
            }

            _hud.SetWorkerSearch(sample);
            noMatchTextOk &= _hud.WorkerSearch == normalizedSample
                && _hud.WorkerSearchMatchCount == 0
                && _hud.WorkerVisibleRowCount == 0
                && _hud.WorkerSearchEmpty == (total > 0)
                && _hud.WorkerSearchEmptyVisible == (total > 0);
        }

        _hud.ClearWorkerSearch();
        normalizeOk = query.Length > 0
            && upperOk
            && blankOk
            && idProbeOk
            && noMatchTextOk
            && _hud.WorkerSearch == string.Empty
            && _hud.WorkerSearchText == string.Empty
            && _hud.WorkerVisibleRowCount == total
            && !_hud.WorkerSearchEmpty;

        _hud.SetWorkerSearch("__none__");
        Control? searchEmptyNode = _hud.GetNodeOrNull<Control>(searchEmptyPath);
        bool hiddenRowsOk = true;
        for (int i = 0; i < hireTotal; i++)
        {
            hiddenRowsOk &= !_hud.WorkerHireRowVisible(hireIds[i])
                && _hud.WorkerHireEnabled(hireIds[i]) == baselineHireEnabled[i];
        }

        for (int i = 0; i < workerTotal; i++)
        {
            int id = workerIds[i];
            hiddenRowsOk &= !_hud.WorkerRowVisible(id)
                && _hud.WorkerFireEnabled(id) == baselineWorkerFireEnabled[i]
                && _hud.WorkerRowName(id) == baselineWorkerName[i]
                && _hud.WorkerRowStatus(id) == baselineWorkerStatus[i]
                && _hud.WorkerRowEquipment(id) == baselineWorkerEquip[i];
        }

        EmptyState? hireEmptyNode = null;
        if (hireList is not null)
        {
            foreach (Node child in hireList.GetChildren())
            {
                if (child is EmptyState state)
                {
                    hireEmptyNode = state;
                }
            }
        }

        EmptyState? workerEmptyNode = null;
        if (workerList is not null)
        {
            foreach (Node child in workerList.GetChildren())
            {
                if (child is EmptyState state)
                {
                    workerEmptyNode = state;
                }
            }
        }

        emptyOk = NameMatchCount("__none__") == 0
            && _hud.WorkerSearch == "__none__"
            && _hud.WorkerVisibleRowCount == 0
            && _hud.VisibleWorkerHireRowCount == 0
            && _hud.VisibleWorkerRowCount == 0
            && _hud.WorkerSearchMatchCount == 0
            && _hud.WorkerSearchEmpty
            && _hud.WorkerSearchEmptyVisible
            && _hud.WorkerSearchEmptyText == "没有匹配的条目"
            && _hud.WorkerSearchEmptyActionText == "清除搜索"
            && _hud.WorkerSearchEmptyActionNode is not null
            && searchEmptyNode is EmptyState
            && panel is not null
            && searchEmptyNode.GetParent() == panel
            && searchEmptyNode.Visible
            && searchEmptyNode.IsVisibleInTree()
            && rows is not null
            && rows.GetNodeOrNull("EmptyStateSearch") is null
            && hireList is not null
            && hireList.GetNodeOrNull("EmptyStateSearch") is null
            && workerList is not null
            && workerList.GetNodeOrNull("EmptyStateSearch") is null
            && _hud.WorkerHireRowCount == hireTotal
            && _hud.WorkerRowCount == workerTotal
            && _hud.WorkerHireTitleVisible == (hireTotal == 0)
            && _hud.WorkerListTitleVisible == (workerTotal == 0)
            && workerEmptyNode is not null
            && !workerEmptyNode.Visible
            && (hireEmptyNode is null || !hireEmptyNode.Visible)
            && hiddenRowsOk;

        _hud.PressWorkerSearchClear();
        bool pressClearOk = _hud.WorkerSearchField.Text == string.Empty
            && _hud.WorkerSearchText == string.Empty
            && _hud.WorkerSearch == string.Empty
            && _hud.WorkerVisibleRowCount == total
            && _hud.WorkerSearchMatchCount == total
            && !_hud.WorkerSearchEmpty
            && !_hud.WorkerSearchEmptyVisible
            && _hud.WorkerHireTitleVisible
            && _hud.WorkerListTitleVisible;
        _hud.SetWorkerSearch(query);
        _hud.ClearWorkerSearch();
        bool apiClearOk = _hud.WorkerSearch == string.Empty
            && _hud.WorkerSearchText == string.Empty
            && _hud.WorkerVisibleRowCount == total
            && _hud.WorkerSearchMatchCount == total
            && !_hud.WorkerSearchEmpty
            && !_hud.WorkerSearchEmptyVisible
            && _hud.WorkerHireTitleVisible
            && _hud.WorkerListTitleVisible;
        clearOk = pressClearOk && apiClearOk;

        bool noCommandOk = NoCommandUnchanged();

        _hud.ClearWorkerSearch();
        _hud.RefreshWorkers();
        string expectedTitle = "工人 · 住房 "
            + live.Rules.Workers.HousingUsed() + "/"
            + live.Rules.Workers.HousingCapacity();
        bool restoreOk = _hud.WorkerSearch == string.Empty
            && _hud.WorkerSearchText == string.Empty
            && _hud.WorkerSearchMatchCount == total
            && _hud.WorkerVisibleRowCount == total
            && _hud.WorkerHireRowCount == hireTotal
            && _hud.WorkerRowCount == workerTotal
            && !_hud.WorkerSearchEmpty
            && !_hud.WorkerSearchEmptyVisible
            && _hud.WorkerHireTitleVisible
            && _hud.WorkerListTitleVisible
            && title is not null
            && title.Text == expectedTitle;
        noCommandOk &= NoCommandUnchanged();
        _hud.CloseWorkers();
        restoreOk &= !_hud.WorkerPanelOpen;

        _simHost.WorkerHired -= OnWorkerHired;
        _simHost.WorkerFired -= OnWorkerFired;
        _simHost.WorkerEquipmentBought -= OnEquipmentBought;
        _hud.HireWorkerRequested -= onHudHire;
        _hud.FireWorkerRequested -= onHudFire;
        _hud.BuyEquipmentRequested -= onHudBuyEquip;
        _hud.WorkerLocateRequested -= onHudLocate;
        if (workerPanelNode is not null)
        {
            workerPanelNode.HireRequested -= onPanelHire;
            workerPanelNode.DetailRequested -= onPanelDetail;
            workerPanelNode.EntityDetailRequested -= onPanelEntityDetail;
            workerPanelNode.FireRequested -= onPanelFire;
            workerPanelNode.BuyEquipmentRequested -= onPanelBuyEquip;
            workerPanelNode.LocateRequested -= onPanelLocate;
            workerPanelNode.NextStepRequested -= onPanelNextStep;
        }

        bool ok = fieldOk
            && narrowOk
            && normalizeOk
            && emptyOk
            && clearOk
            && noCommandOk
            && restoreOk;
        report = "workerSearch: field=" + fieldOk
            + " narrow=" + narrowOk
            + " normalize=" + normalizeOk
            + " empty=" + emptyOk
            + " clear=" + clearOk
            + " noCommand=" + noCommandOk
            + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        for (int i = 0; i < skippedNotes.Count; i++)
        {
            report += "workerSearchNote: " + skippedNotes[i] + "\n";
        }

        return ok;
    }

    /// <summary>smoke 同步布局夹具：只触发容器排序与最小尺寸，不改生产几何。</summary>
    private void SettleWorkerSearchLayoutForSmoke()
    {
        Control? safe = _hud.GetNodeOrNull<Control>("SafeMargin");
        Control? vbox = _hud.GetNodeOrNull<Control>("SafeMargin/VBox");
        Control? infoSlot = vbox?.GetNodeOrNull<Control>("InfoSlot");
        Control? panel = infoSlot?.GetNodeOrNull<Control>("WorkerPanel");
        Control? workerVBox = panel?.GetNodeOrNull<Control>("WorkerVBox");
        Control? header = workerVBox?.GetNodeOrNull<Control>("HeaderRow");
        Control? searchRow = workerVBox?.GetNodeOrNull<Control>("WorkerSearchRow");
        Control? searchEdit = searchRow?.GetNodeOrNull<Control>("WorkerSearchEdit");
        Control? searchClear = searchRow?.GetNodeOrNull<Control>("WorkerSearchClearButton");
        Control? scroll = workerVBox?.GetNodeOrNull<Control>("WorkerScroll");
        Control? rows = scroll?.GetNodeOrNull<Control>("WorkerRows");
        searchEdit?.UpdateMinimumSize();
        searchClear?.UpdateMinimumSize();
        searchRow?.UpdateMinimumSize();
        safe?.Notification((int)Container.NotificationSortChildren);
        vbox?.Notification((int)Container.NotificationSortChildren);
        infoSlot?.Notification((int)Container.NotificationSortChildren);
        panel?.Notification((int)Container.NotificationSortChildren);
        workerVBox?.Notification((int)Container.NotificationSortChildren);
        header?.Notification((int)Container.NotificationSortChildren);
        searchRow?.Notification((int)Container.NotificationSortChildren);
        scroll?.Notification((int)Container.NotificationSortChildren);
        rows?.Notification((int)Container.NotificationSortChildren);
    }
}
