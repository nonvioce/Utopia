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
    /// 第 105 项 smoke：工人面板状态筛选（全部 / 可雇 / 在岗）+ 筛选空态一键看全部。
    /// 期望值全部从现场 Content.Workers、在岗 Worker 实体与 _simHost.ValidateHireWorker
    /// 逐条现算，不写死条数与状态；整段零命令、不发雇/解雇/装备/详情/定位/下一步/关闭信号、
    /// 不改金币 / 住房 / 工人集合 / 行文案与可用性。
    /// </summary>
    private bool RunWorkerFilterSmoke(out string report)
    {
        const string panelPath = "SafeMargin/VBox/InfoSlot/WorkerPanel";
        const string vboxPath = panelPath + "/WorkerVBox";
        const string headerPath = vboxPath + "/HeaderRow";
        const string titlePath = headerPath + "/WorkerTitle";
        const string goldPath = headerPath + "/WorkerGoldLabel";
        const string filterRowPath = vboxPath + "/WorkerFilterRow";
        const string scrollPath = vboxPath + "/WorkerScroll";
        const string rowsPath = scrollPath + "/WorkerRows";
        const string hireListPath = rowsPath + "/HireList";
        const string workerListPath = rowsPath + "/WorkerList";
        const string filterEmptyPath = panelPath + "/EmptyStateFilter";

        ISimulation live = _simHost.Simulation;
        IContent content = live.Content;
        IContentTable<WorkerDef> workers = content.Workers;
        int hireTotal = workers.Count;

        var hireIds = new string[hireTotal];
        var hireValid = new bool[hireTotal];
        var canHire = new bool[hireTotal];
        int hireValidCount = 0;
        int canHireVisible = 0;
        for (int i = 0; i < hireTotal; i++)
        {
            string id = workers[i].Id;
            hireIds[i] = id;
            if (workers.TryGet(id, out WorkerDef? definition, out _)
                && definition is not null)
            {
                hireValid[i] = true;
                hireValidCount++;
                canHire[i] = _simHost.ValidateHireWorker(id).IsSuccess;
            }

            if (canHire[i])
            {
                canHireVisible++;
            }
        }

        var workerIds = new List<int>();
        foreach (EntityId entity in live.World.EntitiesWith<Worker>())
        {
            workerIds.Add(entity.Value);
        }

        workerIds.Sort();
        int workerTotal = workerIds.Count;
        var workerValid = new bool[workerTotal];
        var onDuty = new bool[workerTotal];
        int onDutyVisible = 0;
        for (int i = 0; i < workerTotal; i++)
        {
            if (live.World.TryGet(new EntityId(workerIds[i]), out Worker worker)
                && workers.Contains(worker.WorkerHandle)
                && workers[worker.WorkerHandle] is WorkerDef)
            {
                workerValid[i] = true;
                onDuty[i] = true;
                onDutyVisible++;
            }
        }

        int allVisible = hireValidCount + onDutyVisible;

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
        int panelCloseEvents = 0;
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
        WorkerPanel.CloseRequestedEventHandler onPanelClose = () => panelCloseEvents++;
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
            workerPanelNode.CloseRequested += onPanelClose;
        }

        _simHost.WorkerHired += OnWorkerHired;
        _simHost.WorkerFired += OnWorkerFired;
        _simHost.WorkerEquipmentBought += OnEquipmentBought;

        _hud.OpenWorkers();
        _hud.SetWorkerFilter(string.Empty);
        _hud.ClearWorkerSearch();
        _hud.RefreshWorkers();
        SettleWorkerFilterLayoutForSmoke();
        _hud.RefreshWorkers();

        Control? panel = _hud.GetNodeOrNull<Control>(panelPath);
        Control? vbox = _hud.GetNodeOrNull<Control>(vboxPath);
        Control? header = _hud.GetNodeOrNull<Control>(headerPath);
        Control? scroll = _hud.GetNodeOrNull<Control>(scrollPath);
        Control? rows = _hud.GetNodeOrNull<Control>(rowsPath);
        Control? hireList = _hud.GetNodeOrNull<Control>(hireListPath);
        Control? workerList = _hud.GetNodeOrNull<Control>(workerListPath);
        Label? title = _hud.GetNodeOrNull<Label>(titlePath);
        Label? goldLabel = _hud.GetNodeOrNull<Label>(goldPath);
        Control? searchRow = _hud.WorkerSearchRowNode;
        HBoxContainer? filterRowNode = _hud.GetNodeOrNull<HBoxContainer>(filterRowPath);
        HBoxContainer filterRow = _hud.WorkerFilterRowNode;

        Rect2 panelRect = panel?.GetGlobalRect() ?? default;
        bool InsidePanel(Rect2 inner) =>
            inner.Position.X >= panelRect.Position.X - 0.5f
            && inner.Position.Y >= panelRect.Position.Y - 0.5f
            && inner.End.X <= panelRect.End.X + 0.5f
            && inner.End.Y <= panelRect.End.Y + 0.5f;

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
        string baselineTitle = title?.Text ?? string.Empty;
        string baselineGoldLabel = goldLabel?.Text ?? string.Empty;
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
                || panelCloseEvents != 0
                || workerHiredEvents != 0
                || workerFiredEvents != 0
                || equipmentBoughtEvents != 0
                || GoldOf(live) != baselineGold
                || live.Rules.Workers.HousingUsed() != baselineHousingUsed
                || live.Rules.Workers.HousingCapacity() != baselineHousingCapacity
                || !SameWorkerIds()
                || _hud.WorkerHireRowCount != hireTotal
                || _hud.WorkerRowCount != workerTotal
                || _hud.WorkerDetailOpen
                || workerPanelNode is null
                || workerPanelNode.GuidanceText != baselineGuidance
                || workerPanelNode.GuidanceVisible != baselineGuidanceVisible
                || (title?.Text ?? string.Empty) != baselineTitle
                || (goldLabel?.Text ?? string.Empty) != baselineGoldLabel)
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

        bool noCommandOk = NoCommandUnchanged();

        // field：筛选行位于搜索行与滚动区之间；三个按钮 88/120/120 × 56、都在面板内；
        // 默认「全部」按下且全量可见。
        string[] expectedLabels = { "全部", "可雇", "在岗" };
        float[] expectedWidths = { 88f, 120f, 120f };
        bool fieldOk = _hud.WorkerFilterTabs == 3
            && filterRowNode is HBoxContainer
            && filterRow == filterRowNode
            && vbox is not null
            && filterRow.GetParent() == vbox
            && header is not null
            && searchRow is not null
            && scroll is not null
            && header.GetIndex() < searchRow.GetIndex()
            && searchRow.GetIndex() < filterRow.GetIndex()
            && filterRow.GetIndex() < scroll.GetIndex()
            && _hud.WorkerFilter == string.Empty
            && _hud.WorkerFilterPressedAt(0)
            && !_hud.WorkerFilterPressedAt(1)
            && !_hud.WorkerFilterPressedAt(2)
            && _hud.WorkerVisibleRowCount == allVisible
            && _hud.WorkerHireRowCount == hireTotal
            && _hud.WorkerRowCount == workerTotal
            && !_hud.WorkerFilterEmpty
            && !_hud.WorkerFilterEmptyVisible
            && !_hud.WorkerSearchEmpty
            && !_hud.WorkerSearchEmptyVisible;
        for (int i = 0; i < 3; i++)
        {
            Button button = _hud.WorkerFilterButtonAt(i);
            fieldOk &= button is TouchTarget
                && button.Name == "WorkerFilterButton" + i
                && _hud.WorkerFilterTextAt(i) == expectedLabels[i]
                && button.Text == expectedLabels[i]
                && button.GetParent() == filterRow
                && button.Size.X >= expectedWidths[i] - 0.5f
                && button.Size.Y >= 56f - 0.5f
                && InsidePanel(button.GetGlobalRect());
        }

        // tabs：走三个筛选按钮的 Pressed 真实信号链切档，按钮互斥且状态键归一。
        bool tabsOk = true;
        _hud.PressWorkerFilter(1);
        tabsOk &= _hud.WorkerFilter == "canHire"
            && _hud.WorkerFilterPressedAt(1)
            && !_hud.WorkerFilterPressedAt(0)
            && !_hud.WorkerFilterPressedAt(2);
        _hud.PressWorkerFilter(2);
        tabsOk &= _hud.WorkerFilter == "onDuty"
            && _hud.WorkerFilterPressedAt(2)
            && !_hud.WorkerFilterPressedAt(0)
            && !_hud.WorkerFilterPressedAt(1);
        _hud.PressWorkerFilter(0);
        tabsOk &= _hud.WorkerFilter == string.Empty
            && _hud.WorkerFilterPressedAt(0)
            && !_hud.WorkerFilterPressedAt(1)
            && !_hud.WorkerFilterPressedAt(2);

        // filter：逐条核对行显隐（只看 CanHire / OnDuty），隐藏行文案与可用性照旧。
        bool rowsMatchBaselineOk = true;
        bool FilterCheck(string key, bool canHireFilter, int expectedVisible)
        {
            _hud.SetWorkerFilter(key);
            int expectedHiresVisible = 0;
            int expectedWorkersVisible = 0;
            bool ok = _hud.WorkerFilter == key;
            for (int i = 0; i < hireTotal; i++)
            {
                bool expected = canHireFilter && canHire[i];
                if (expected)
                {
                    expectedHiresVisible++;
                }

                ok &= _hud.WorkerHireRowVisible(hireIds[i]) == expected;
                rowsMatchBaselineOk &= _hud.WorkerHireEnabled(hireIds[i])
                    == baselineHireEnabled[i];
            }

            for (int i = 0; i < workerTotal; i++)
            {
                int id = workerIds[i];
                bool expected = !canHireFilter && onDuty[i];
                if (expected)
                {
                    expectedWorkersVisible++;
                }

                ok &= _hud.WorkerRowVisible(id) == expected;
                rowsMatchBaselineOk &= _hud.WorkerFireEnabled(id)
                        == baselineWorkerFireEnabled[i]
                    && _hud.WorkerRowName(id) == baselineWorkerName[i]
                    && _hud.WorkerRowStatus(id) == baselineWorkerStatus[i]
                    && _hud.WorkerRowEquipment(id) == baselineWorkerEquip[i];
            }

            bool emptyExpected = expectedVisible == 0 && allVisible > 0;
            ok &= _hud.VisibleWorkerHireRowCount == expectedHiresVisible
                && _hud.VisibleWorkerRowCount == expectedWorkersVisible
                && _hud.WorkerVisibleRowCount == expectedVisible
                && _hud.WorkerVisibleRowCount
                    == expectedHiresVisible + expectedWorkersVisible
                && _hud.WorkerHireRowCount == hireTotal
                && _hud.WorkerRowCount == workerTotal
                && _hud.WorkerFilterEmpty == emptyExpected
                && _hud.WorkerFilterEmptyVisible == emptyExpected;
            return ok;
        }

        bool filterOk = FilterCheck("canHire", true, canHireVisible)
            && FilterCheck("onDuty", false, onDutyVisible)
            && rowsMatchBaselineOk;
        _hud.SetWorkerFilter("invalid");
        filterOk &= _hud.WorkerFilter == string.Empty
            && _hud.WorkerFilterPressedAt(0)
            && _hud.WorkerVisibleRowCount == allVisible;
        _hud.SetWorkerFilter("  ");
        filterOk &= _hud.WorkerFilter == string.Empty
            && _hud.WorkerFilterPressedAt(0)
            && _hud.WorkerVisibleRowCount == allVisible;
        _hud.SetWorkerFilter(null);
        filterOk &= _hud.WorkerFilter == string.Empty
            && _hud.WorkerFilterPressedAt(0)
            && _hud.WorkerVisibleRowCount == allVisible;

        // sections：某段可见 0 行且该段有内容时隐藏段标题；切回全部两段标题都可见。
        _hud.SetWorkerFilter("canHire");
        bool sectionsOk = _hud.WorkerHireTitleVisible == (hireTotal == 0 || canHireVisible > 0)
            && _hud.WorkerListTitleVisible == (workerTotal == 0);
        _hud.SetWorkerFilter("onDuty");
        sectionsOk &= _hud.WorkerListTitleVisible == (workerTotal == 0 || onDutyVisible > 0)
            && _hud.WorkerHireTitleVisible == (hireTotal == 0);
        _hud.SetWorkerFilter(string.Empty);
        sectionsOk &= _hud.WorkerHireTitleVisible && _hud.WorkerListTitleVisible;

        // empty：找现场 0 行档（canHire 优先，再 onDuty）；有空态档时严格断言，无则跳过只记标记。
        int zeroTabIndex = -1;
        string zeroTabKey = string.Empty;
        if (allVisible > 0 && canHireVisible == 0)
        {
            zeroTabIndex = 1;
            zeroTabKey = "canHire";
        }
        else if (allVisible > 0 && onDutyVisible == 0)
        {
            zeroTabIndex = 2;
            zeroTabKey = "onDuty";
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

        Control? filterEmptyNode = _hud.GetNodeOrNull<Control>(filterEmptyPath);
        bool emptyOk;
        bool actionOk = true;
        if (zeroTabIndex >= 0)
        {
            emptyOk = filterEmptyNode is EmptyState
                && panel is not null
                && filterEmptyNode.GetParent() == panel
                && rows is not null
                && rows.GetNodeOrNull("EmptyStateFilter") is null
                && hireList is not null
                && hireList.GetNodeOrNull("EmptyStateFilter") is null
                && workerList is not null
                && workerList.GetNodeOrNull("EmptyStateFilter") is null
                && scroll is not null
                && filterEmptyNode.GetParent() != scroll
                && _hud.WorkerFilterEmptyText == "这一类还没有条目"
                && _hud.WorkerFilterEmptyActionText == "看全部"
                && _hud.WorkerFilterEmptyActionNode is not null;
            _hud.SetWorkerFilter(zeroTabKey);
            emptyOk &= filterEmptyNode is not null
                && filterEmptyNode.Visible
                && filterEmptyNode.IsVisibleInTree()
                && _hud.WorkerFilterEmpty
                && _hud.WorkerFilterEmptyVisible
                && _hud.WorkerVisibleRowCount == 0
                && !_hud.WorkerSearchEmpty
                && !_hud.WorkerSearchEmptyVisible
                && workerEmptyNode is not null
                && !workerEmptyNode.Visible
                && (hireEmptyNode is null || !hireEmptyNode.Visible);
            _hud.SetWorkerFilter(string.Empty);
            emptyOk &= filterEmptyNode is not null
                && !filterEmptyNode.Visible
                && !_hud.WorkerFilterEmpty
                && !_hud.WorkerFilterEmptyVisible
                && _hud.WorkerVisibleRowCount == allVisible;

            _hud.SetWorkerFilter(zeroTabKey);
            _hud.PressWorkerFilterEmptyAction();
            actionOk = _hud.WorkerFilter == string.Empty
                && _hud.WorkerFilterPressedAt(0)
                && !_hud.WorkerFilterPressedAt(1)
                && !_hud.WorkerFilterPressedAt(2)
                && _hud.WorkerVisibleRowCount == allVisible
                && !_hud.WorkerFilterEmpty
                && !_hud.WorkerFilterEmptyVisible;
        }
        else
        {
            emptyOk = true;
            actionOk = true;
            _hud.SetWorkerFilter("canHire");
            emptyOk &= !_hud.WorkerFilterEmpty && !_hud.WorkerFilterEmptyVisible;
            _hud.SetWorkerFilter("onDuty");
            emptyOk &= !_hud.WorkerFilterEmpty && !_hud.WorkerFilterEmptyVisible;
            _hud.SetWorkerFilter(string.Empty);
        }

        // counts：标题与金币标签全表口径三档一致；行数恒为内容表条数 / 在岗实体数。
        string expectedTitle = "工人 · 住房 "
            + live.Rules.Workers.HousingUsed() + "/"
            + live.Rules.Workers.HousingCapacity();
        bool countsOk = title is not null
            && title.Text == expectedTitle
            && title.Text == baselineTitle;
        string[] allKeys = { string.Empty, "canHire", "onDuty" };
        for (int i = 0; i < allKeys.Length; i++)
        {
            _hud.SetWorkerFilter(allKeys[i]);
            countsOk &= title is not null
                && title.Text == expectedTitle
                && goldLabel is not null
                && goldLabel.Text == baselineGoldLabel
                && _hud.WorkerHireRowCount == live.Content.Workers.Count
                && _hud.WorkerRowCount == live.Rules.Workers.WorkerCount()
                && _hud.VisibleWorkerHireRowCount + _hud.VisibleWorkerRowCount
                    == _hud.WorkerVisibleRowCount
                && _hud.WorkerSearchMatchCount == allVisible;
        }

        noCommandOk &= NoCommandUnchanged();

        // restore：复位筛选并收面板。
        _hud.SetWorkerFilter(string.Empty);
        _hud.RefreshWorkers();
        bool restoreOk = _hud.WorkerFilter == string.Empty
            && _hud.WorkerFilterPressedAt(0)
            && !_hud.WorkerFilterPressedAt(1)
            && !_hud.WorkerFilterPressedAt(2)
            && _hud.WorkerVisibleRowCount == allVisible
            && _hud.WorkerHireRowCount == hireTotal
            && _hud.WorkerRowCount == workerTotal
            && !_hud.WorkerFilterEmpty
            && !_hud.WorkerFilterEmptyVisible
            && !_hud.WorkerSearchEmptyVisible
            && _hud.WorkerHireTitleVisible
            && _hud.WorkerListTitleVisible
            && title is not null
            && title.Text == expectedTitle;
        _hud.CloseWorkers();
        restoreOk &= !_hud.WorkerPanelOpen;
        noCommandOk &= NoCommandUnchanged();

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
            workerPanelNode.CloseRequested -= onPanelClose;
        }

        bool ok = fieldOk
            && tabsOk
            && filterOk
            && sectionsOk
            && emptyOk
            && actionOk
            && countsOk
            && noCommandOk
            && restoreOk;
        report = "workerFilter: field=" + fieldOk
            + " tabs=" + tabsOk
            + " filter=" + filterOk
            + " sections=" + sectionsOk
            + " empty=" + emptyOk
            + " action=" + actionOk
            + " counts=" + countsOk
            + " noCommand=" + noCommandOk
            + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        if (zeroTabIndex < 0)
        {
            report += "workerFilterNote: empty=none skipped\n";
        }

        return ok;
    }

    /// <summary>smoke 同步布局夹具：只触发容器排序与最小尺寸，不改生产几何。</summary>
    private void SettleWorkerFilterLayoutForSmoke()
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
        Control? filterRow = workerVBox?.GetNodeOrNull<Control>("WorkerFilterRow");
        Control? scroll = workerVBox?.GetNodeOrNull<Control>("WorkerScroll");
        Control? rows = scroll?.GetNodeOrNull<Control>("WorkerRows");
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

        searchEdit?.UpdateMinimumSize();
        searchClear?.UpdateMinimumSize();
        searchRow?.UpdateMinimumSize();
        filterRow?.UpdateMinimumSize();
        safe?.Notification((int)Container.NotificationSortChildren);
        vbox?.Notification((int)Container.NotificationSortChildren);
        infoSlot?.Notification((int)Container.NotificationSortChildren);
        panel?.Notification((int)Container.NotificationSortChildren);
        workerVBox?.Notification((int)Container.NotificationSortChildren);
        header?.Notification((int)Container.NotificationSortChildren);
        searchRow?.Notification((int)Container.NotificationSortChildren);
        filterRow?.Notification((int)Container.NotificationSortChildren);
        scroll?.Notification((int)Container.NotificationSortChildren);
        rows?.Notification((int)Container.NotificationSortChildren);
        filterRow?.UpdateMinimumSize();
        workerVBox?.UpdateMinimumSize();
        panel?.UpdateMinimumSize();
    }
}
