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
    /// 第 116 项 smoke：工人面板排序切换（默认 / 名称 / 力量↑ / 力量↓）。
    /// 期望顺序全部从现场 content.Workers（Id / Name / Power）、在岗 Worker 实体
    /// （模板名 + Worker.Power，与行内「力量 N」同値）与排序后的实体 id 列表逐条现算，
    /// 不写死条数、名称、力量或顺序；排序只改 _hireBox / _workerBox 子节点顺序，与
    /// 第 102 项名称搜索 / 第 105 项状态筛选叠加；整段零命令、不触发雇/解雇/装备/详情/
    /// 定位/下一步/关闭信号，不改金币 / 工人集合 / 在岗数 / 住房占用 / 标题计数 /
    /// 行文案与可用性。
    /// </summary>
    private bool RunWorkerSortSmoke(out string report)
    {
        const string panelPath = "SafeMargin/VBox/InfoSlot/WorkerPanel";
        const string vboxPath = panelPath + "/WorkerVBox";
        const string headerPath = vboxPath + "/HeaderRow";
        const string titlePath = headerPath + "/WorkerTitle";
        const string goldPath = headerPath + "/WorkerGoldLabel";
        const string filterRowPath = vboxPath + "/WorkerFilterRow";
        const string scrollPath = vboxPath + "/WorkerScroll";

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
        var hirePowers = new int[hireTotal];
        var hireValid = new bool[hireTotal];
        var canHire = new bool[hireTotal];
        int hireValidCount = 0;
        for (int i = 0; i < hireTotal; i++)
        {
            WorkerDef workerDef = workers[i];
            string id = workerDef.Id;
            hireIds[i] = id;
            hireNames[i] = workerDef.Name ?? string.Empty;
            hirePowers[i] = workerDef.Power;
            if (workers.TryGet(id, out WorkerDef? definition, out _)
                && definition is not null)
            {
                hireValid[i] = true;
                hireValidCount++;
                canHire[i] = _simHost.ValidateHireWorker(id).IsSuccess;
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
        var workerPowers = new int[workerTotal];
        var workerValid = new bool[workerTotal];
        var onDuty = new bool[workerTotal];
        int onDutyVisible = 0;
        for (int i = 0; i < workerTotal; i++)
        {
            if (live.World.TryGet(new EntityId(workerIds[i]), out Worker worker)
                && content.Workers.Contains(worker.WorkerHandle)
                && content.Workers[worker.WorkerHandle] is WorkerDef workerDef)
            {
                workerValid[i] = true;
                onDuty[i] = true;
                onDutyVisible++;
                workerNames[i] = workerDef.Name ?? string.Empty;
                workerPowers[i] = worker.Power;
            }
        }

        int allVisible = hireValidCount + onDutyVisible;
        int totalRows = hireTotal + workerTotal;

        int[] BuildOrder(string[] names, int[] powers, string sort)
        {
            int count = names.Length;
            var list = new List<int>(count);
            for (int i = 0; i < count; i++)
            {
                list.Add(i);
            }

            if (sort == "name")
            {
                list.Sort((a, b) =>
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
            else if (sort == "powerAsc")
            {
                list.Sort((a, b) =>
                {
                    int primary = powers[a].CompareTo(powers[b]);
                    return primary != 0 ? primary : a.CompareTo(b);
                });
            }
            else if (sort == "powerDesc")
            {
                list.Sort((a, b) =>
                {
                    int primary = powers[b].CompareTo(powers[a]);
                    return primary != 0 ? primary : a.CompareTo(b);
                });
            }
            else
            {
                list.Sort((a, b) => a.CompareTo(b));
            }

            return list.ToArray();
        }

        int[] hireDefaultOrder = BuildOrder(hireNames, hirePowers, string.Empty);
        int[] hireNameOrder = BuildOrder(hireNames, hirePowers, "name");
        int[] hirePowerAscOrder = BuildOrder(hireNames, hirePowers, "powerAsc");
        int[] hirePowerDescOrder = BuildOrder(hireNames, hirePowers, "powerDesc");
        int[] workerDefaultOrder = BuildOrder(workerNames, workerPowers, string.Empty);
        int[] workerNameOrder = BuildOrder(workerNames, workerPowers, "name");
        int[] workerPowerAscOrder = BuildOrder(workerNames, workerPowers, "powerAsc");
        int[] workerPowerDescOrder = BuildOrder(workerNames, workerPowers, "powerDesc");

        bool HireNameHit(int i, string normalizedQuery) =>
            hireValid[i] && NameMatches(hireNames[i], normalizedQuery);

        bool WorkerNameHit(int i, string normalizedQuery) =>
            workerValid[i] && NameMatches(workerNames[i], normalizedQuery);

        int NameMatchCount(string normalizedQuery)
        {
            int count = 0;
            for (int i = 0; i < hireTotal; i++)
            {
                if (HireNameHit(i, normalizedQuery))
                {
                    count++;
                }
            }

            for (int i = 0; i < workerTotal; i++)
            {
                if (WorkerNameHit(i, normalizedQuery))
                {
                    count++;
                }
            }

            return count;
        }

        bool HireFilterOk(int i, string key) =>
            key.Length == 0 || (key == "canHire" && canHire[i]);

        bool WorkerFilterOk(int i, string key) =>
            key.Length == 0 || (key == "onDuty" && onDuty[i]);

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
        _hud.ClearWorkerSearch();
        _hud.SetWorkerFilter(string.Empty);
        _hud.SetWorkerSort(string.Empty);
        _hud.RefreshWorkers();
        SettleWorkerFilterLayoutForSmoke();
        _hud.RefreshWorkers();

        Control? panel = _hud.GetNodeOrNull<Control>(panelPath);
        Control? vbox = _hud.GetNodeOrNull<Control>(vboxPath);
        Control? header = _hud.GetNodeOrNull<Control>(headerPath);
        Control? scroll = _hud.GetNodeOrNull<Control>(scrollPath);
        Label? title = _hud.GetNodeOrNull<Label>(titlePath);
        Label? goldLabel = _hud.GetNodeOrNull<Label>(goldPath);
        Control? searchRow = _hud.WorkerSearchRowNode;
        HBoxContainer filterRow = _hud.WorkerFilterRowNode;
        HBoxContainer? filterRowNode = _hud.GetNodeOrNull<HBoxContainer>(filterRowPath);

        long baselineGold = GoldOf(live);
        int baselineWorkersCount = content.Workers.Count;
        int baselineWorkerCountRule = live.Rules.Workers.WorkerCount();
        int baselineHousingUsed = live.Rules.Workers.HousingUsed();
        int baselineHousingCapacity = live.Rules.Workers.HousingCapacity();
        string baselineTitle = title?.Text ?? string.Empty;
        string baselineGoldLabel = goldLabel?.Text ?? string.Empty;
        string baselineSearchEmptyText = _hud.WorkerSearchEmptyText;
        string baselineFilterEmptyText = _hud.WorkerFilterEmptyText;
        bool baselineHireTitleVisible = _hud.WorkerHireTitleVisible;
        bool baselineWorkerListTitleVisible = _hud.WorkerListTitleVisible;
        string baselineGuidance = workerPanelNode?.GuidanceText ?? string.Empty;
        bool baselineGuidanceVisible = workerPanelNode is not null && workerPanelNode.GuidanceVisible;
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

        bool RowsUnchangedBaseline()
        {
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
                || content.Workers.Count != baselineWorkersCount
                || live.Rules.Workers.WorkerCount() != baselineWorkerCountRule
                || live.Rules.Workers.HousingUsed() != baselineHousingUsed
                || live.Rules.Workers.HousingCapacity() != baselineHousingCapacity
                || !SameWorkerIds()
                || _hud.WorkerDetailOpen
                || workerPanelNode is null
                || workerPanelNode.GuidanceText != baselineGuidance
                || workerPanelNode.GuidanceVisible != baselineGuidanceVisible
                || (title?.Text ?? string.Empty) != baselineTitle
                || (goldLabel?.Text ?? string.Empty) != baselineGoldLabel
                || _hud.WorkerSearchEmptyText != baselineSearchEmptyText
                || _hud.WorkerFilterEmptyText != baselineFilterEmptyText
                || !RowsUnchangedBaseline())
            {
                return false;
            }

            return true;
        }

        bool HireOrderOk(int[] expected)
        {
            if (hireTotal == 0)
            {
                return true;
            }

            if (_hud.WorkerHireRowCount != hireTotal)
            {
                return false;
            }

            for (int pos = 0; pos < hireTotal; pos++)
            {
                if (_hud.WorkerHireIdAt(pos) != hireIds[expected[pos]])
                {
                    return false;
                }
            }

            return _hud.WorkerHireIdAt(hireTotal) == string.Empty
                && _hud.WorkerHireIdAt(-1) == string.Empty
                && _hud.WorkerHireIdAt(hireTotal + 5) == string.Empty;
        }

        bool WorkerOrderOk(int[] expected)
        {
            if (workerTotal == 0)
            {
                return true;
            }

            if (_hud.WorkerRowCount != workerTotal)
            {
                return false;
            }

            for (int pos = 0; pos < workerTotal; pos++)
            {
                if (_hud.WorkerIdAt(pos) != workerIds[expected[pos]])
                {
                    return false;
                }
            }

            return _hud.WorkerIdAt(workerTotal) == 0
                && _hud.WorkerIdAt(-1) == 0
                && _hud.WorkerIdAt(workerTotal + 5) == 0;
        }

        bool LabelIs(string expected) =>
            _hud.WorkerSortLabel == expected
            && _hud.WorkerSortButtonNode is not null
            && _hud.WorkerSortButtonNode.Text == expected;

        bool noCommandOk = NoCommandUnchanged();

        // field：排序按钮运行期挂在 WorkerFilterRow 行尾（3 个状态 tab 之后），170×56
        // TouchTarget、默认文案「排序：默认」、非 ToggleMode / 无 ButtonGroup；
        // WorkerSearchRow 仍 2 子节点、VBox 子序不变；默认行序 = 内容表序 / 实体 id 升序。
        Button sortButton = _hud.WorkerSortButtonNode;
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
            && searchRow.GetChild(0) == _hud.WorkerSearchField
            && searchRow.GetChild(1) == _hud.WorkerSearchClearButton;

        bool filterRowOrderOk = filterRowNode is HBoxContainer
            && filterRow == filterRowNode
            && filterRow.GetChildCount() == 3 + 1
            && filterRow.GetChild(3) == sortButton;
        for (int i = 0; i < 3; i++)
        {
            filterRowOrderOk &= filterRow.GetChild(i) == _hud.WorkerFilterButtonAt(i);
        }

        bool fieldOk = _hud.WorkerSort == string.Empty
            && LabelIs("排序：默认")
            && sortButton is TouchTarget sortTarget
            && sortButton == _hud.WorkerSortButtonNode
            && sortButton.Name == "WorkerSortButton"
            && sortButton.GetParent() == _hud.WorkerFilterRowNode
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
            && _hud.WorkerFilterTabs == 3
            && _hud.WorkerFilter == string.Empty
            && _hud.WorkerFilterPressedAt(0)
            && HireOrderOk(hireDefaultOrder)
            && WorkerOrderOk(workerDefaultOrder)
            && _hud.WorkerVisibleRowCount == allVisible
            && !_hud.WorkerSearchEmpty
            && !_hud.WorkerFilterEmpty
            && RowsUnchangedBaseline();

        // label：四档文案 + 归一（大小写 / 空白 / 非法值 / null 一律回到默认）。
        bool labelOk = true;
        _hud.SetWorkerSort("name");
        labelOk &= _hud.WorkerSort == "name" && LabelIs("排序：名称");
        _hud.SetWorkerSort("powerAsc");
        labelOk &= _hud.WorkerSort == "powerAsc" && LabelIs("排序：力量↑");
        _hud.SetWorkerSort("powerDesc");
        labelOk &= _hud.WorkerSort == "powerDesc" && LabelIs("排序：力量↓");
        _hud.SetWorkerSort(string.Empty);
        labelOk &= _hud.WorkerSort == string.Empty && LabelIs("排序：默认");
        _hud.SetWorkerSort("NAME");
        labelOk &= _hud.WorkerSort == "name" && LabelIs("排序：名称");
        _hud.SetWorkerSort(" PowerAsc ");
        labelOk &= _hud.WorkerSort == "powerAsc" && LabelIs("排序：力量↑");
        _hud.SetWorkerSort("POWERDESC");
        labelOk &= _hud.WorkerSort == "powerDesc" && LabelIs("排序：力量↓");
        _hud.SetWorkerSort("power");
        labelOk &= _hud.WorkerSort == string.Empty && LabelIs("排序：默认");
        _hud.SetWorkerSort("canHire");
        labelOk &= _hud.WorkerSort == string.Empty && LabelIs("排序：默认");
        _hud.SetWorkerSort("onDuty");
        labelOk &= _hud.WorkerSort == string.Empty && LabelIs("排序：默认");
        _hud.SetWorkerSort("  ");
        labelOk &= _hud.WorkerSort == string.Empty && LabelIs("排序：默认");
        _hud.SetWorkerSort(null);
        labelOk &= _hud.WorkerSort == string.Empty && LabelIs("排序：默认");

        // cycle：真实 Pressed 信号链走一圈，再用 CycleWorkerSort 转发走一圈；
        // 每步断言档位 / 文案 / 两段视觉顺序。
        bool cycleOk = true;
        _hud.SetWorkerSort(string.Empty);
        cycleOk &= _hud.WorkerSort == string.Empty;
        _hud.WorkerSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.WorkerSort == "name" && LabelIs("排序：名称")
            && HireOrderOk(hireNameOrder) && WorkerOrderOk(workerNameOrder);
        _hud.WorkerSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.WorkerSort == "powerAsc" && LabelIs("排序：力量↑")
            && HireOrderOk(hirePowerAscOrder) && WorkerOrderOk(workerPowerAscOrder);
        _hud.WorkerSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.WorkerSort == "powerDesc" && LabelIs("排序：力量↓")
            && HireOrderOk(hirePowerDescOrder) && WorkerOrderOk(workerPowerDescOrder);
        _hud.WorkerSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.WorkerSort == string.Empty && LabelIs("排序：默认")
            && HireOrderOk(hireDefaultOrder) && WorkerOrderOk(workerDefaultOrder);
        _hud.CycleWorkerSort();
        cycleOk &= _hud.WorkerSort == "name" && LabelIs("排序：名称")
            && HireOrderOk(hireNameOrder) && WorkerOrderOk(workerNameOrder);
        _hud.CycleWorkerSort();
        cycleOk &= _hud.WorkerSort == "powerAsc" && LabelIs("排序：力量↑")
            && HireOrderOk(hirePowerAscOrder) && WorkerOrderOk(workerPowerAscOrder);
        _hud.CycleWorkerSort();
        cycleOk &= _hud.WorkerSort == "powerDesc" && LabelIs("排序：力量↓")
            && HireOrderOk(hirePowerDescOrder) && WorkerOrderOk(workerPowerDescOrder);
        _hud.CycleWorkerSort();
        cycleOk &= _hud.WorkerSort == string.Empty && LabelIs("排序：默认")
            && HireOrderOk(hireDefaultOrder) && WorkerOrderOk(workerDefaultOrder);

        // order：四档逐档断言两段视觉顺序、幂等重复、RefreshWorkers 后再收口；
        // 全程行数 / 可见数 / 段标题 / 逐条文案与可用性不变。
        bool orderOk = true;
        string[] sortKeys = { string.Empty, "name", "powerAsc", "powerDesc" };
        string[] sortLabels = { "排序：默认", "排序：名称", "排序：力量↑", "排序：力量↓" };
        int[][] hireSortOrders =
        {
            hireDefaultOrder, hireNameOrder, hirePowerAscOrder, hirePowerDescOrder,
        };
        int[][] workerSortOrders =
        {
            workerDefaultOrder, workerNameOrder, workerPowerAscOrder, workerPowerDescOrder,
        };
        for (int k = 0; k < sortKeys.Length; k++)
        {
            _hud.SetWorkerSort(sortKeys[k]);
            orderOk &= _hud.WorkerSort == sortKeys[k]
                && LabelIs(sortLabels[k])
                && HireOrderOk(hireSortOrders[k])
                && WorkerOrderOk(workerSortOrders[k])
                && _hud.WorkerHireRowCount == hireTotal
                && _hud.WorkerRowCount == workerTotal
                && _hud.WorkerVisibleRowCount == allVisible
                && _hud.WorkerHireTitleVisible == baselineHireTitleVisible
                && _hud.WorkerListTitleVisible == baselineWorkerListTitleVisible
                && RowsUnchangedBaseline()
                && (title?.Text ?? string.Empty) == baselineTitle
                && (goldLabel?.Text ?? string.Empty) == baselineGoldLabel;

            _hud.SetWorkerSort(sortKeys[k]);
            orderOk &= _hud.WorkerSort == sortKeys[k]
                && HireOrderOk(hireSortOrders[k])
                && WorkerOrderOk(workerSortOrders[k]);
            _hud.RefreshWorkers();
            orderOk &= _hud.WorkerSort == sortKeys[k]
                && HireOrderOk(hireSortOrders[k])
                && WorkerOrderOk(workerSortOrders[k]);
        }

        // compose：排序与名称搜索 / 状态筛选叠加；两段可见行相对顺序必须等于对应 order
        // 过滤后的序列。
        string query = string.Empty;
        for (int i = 0; i < hireTotal && query.Length == 0; i++)
        {
            string norm = hireNames[i].Trim().ToLowerInvariant();
            for (int len = 1; len <= norm.Length && query.Length == 0; len++)
            {
                string candidate = norm.Substring(0, len);
                int hits = NameMatchCount(candidate);
                if (hits > 0 && hits < totalRows)
                {
                    query = candidate;
                }
            }
        }

        for (int i = 0; i < workerTotal && query.Length == 0; i++)
        {
            string norm = workerNames[i].Trim().ToLowerInvariant();
            for (int len = 1; len <= norm.Length && query.Length == 0; len++)
            {
                string candidate = norm.Substring(0, len);
                int hits = NameMatchCount(candidate);
                if (hits > 0 && hits < totalRows)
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
            _hud.SetWorkerSearch(query);
            string[] composeFilters = { string.Empty, "canHire", "onDuty" };
            string[] composeSorts = { string.Empty, "name", "powerAsc", "powerDesc" };
            int expectedMatchCount = NameMatchCount(normalizedQuery);
            for (int f = 0; f < composeFilters.Length; f++)
            {
                for (int s = 0; s < composeSorts.Length; s++)
                {
                    _hud.SetWorkerFilter(composeFilters[f]);
                    _hud.SetWorkerSort(composeSorts[s]);
                    int expectedVisible = 0;
                    bool rowsOk = true;
                    for (int i = 0; i < hireTotal; i++)
                    {
                        bool visible = HireNameHit(i, normalizedQuery)
                            && HireFilterOk(i, composeFilters[f]);
                        if (visible)
                        {
                            expectedVisible++;
                        }

                        rowsOk &= _hud.WorkerHireRowVisible(hireIds[i]) == visible;
                    }

                    for (int i = 0; i < workerTotal; i++)
                    {
                        bool visible = WorkerNameHit(i, normalizedQuery)
                            && WorkerFilterOk(i, composeFilters[f]);
                        if (visible)
                        {
                            expectedVisible++;
                        }

                        rowsOk &= _hud.WorkerRowVisible(workerIds[i]) == visible;
                    }

                    var visibleHireIds = new List<string>();
                    for (int pos = 0; pos < hireTotal; pos++)
                    {
                        string id = _hud.WorkerHireIdAt(pos);
                        if (id.Length > 0 && _hud.WorkerHireRowVisible(id))
                        {
                            visibleHireIds.Add(id);
                        }
                    }

                    var expectedHireIds = new List<string>();
                    for (int pos = 0; pos < hireTotal; pos++)
                    {
                        int idx = hireSortOrders[s][pos];
                        if (HireNameHit(idx, normalizedQuery)
                            && HireFilterOk(idx, composeFilters[f]))
                        {
                            expectedHireIds.Add(hireIds[idx]);
                        }
                    }

                    var visibleWorkerIds = new List<string>();
                    for (int pos = 0; pos < workerTotal; pos++)
                    {
                        int id = _hud.WorkerIdAt(pos);
                        if (id != 0 && _hud.WorkerRowVisible(id))
                        {
                            visibleWorkerIds.Add(id.ToString());
                        }
                    }

                    var expectedWorkerIds = new List<string>();
                    for (int pos = 0; pos < workerTotal; pos++)
                    {
                        int idx = workerSortOrders[s][pos];
                        if (WorkerNameHit(idx, normalizedQuery)
                            && WorkerFilterOk(idx, composeFilters[f]))
                        {
                            expectedWorkerIds.Add(workerIds[idx].ToString());
                        }
                    }

                    composeOk &= _hud.WorkerSearchMatchCount == expectedMatchCount
                        && _hud.WorkerSearch == normalizedQuery
                        && _hud.WorkerSort == composeSorts[s]
                        && _hud.WorkerFilter == composeFilters[f]
                        && _hud.WorkerVisibleRowCount == expectedVisible
                        && _hud.WorkerHireRowCount == hireTotal
                        && _hud.WorkerRowCount == workerTotal
                        && rowsOk
                        && string.Join(",", visibleHireIds)
                            == string.Join(",", expectedHireIds)
                        && string.Join(",", visibleWorkerIds)
                            == string.Join(",", expectedWorkerIds);
                }
            }

            _hud.ClearWorkerSearch();
            _hud.SetWorkerFilter(string.Empty);
            _hud.SetWorkerSort(string.Empty);
        }

        noCommandOk &= NoCommandUnchanged();

        // restore：关面板再开保持当前档；Refresh 不丢档；Cycle 走一档；
        // 最后回默认并确认可见数与关闭态。
        bool restoreOk = true;
        _hud.SetWorkerSort("powerDesc");
        _hud.CloseWorkers();
        _hud.OpenWorkers();
        restoreOk &= _hud.WorkerSort == "powerDesc"
            && LabelIs("排序：力量↓")
            && HireOrderOk(hirePowerDescOrder)
            && WorkerOrderOk(workerPowerDescOrder);
        _hud.SetWorkerSort("name");
        _hud.RefreshWorkers();
        restoreOk &= _hud.WorkerSort == "name"
            && LabelIs("排序：名称")
            && HireOrderOk(hireNameOrder)
            && WorkerOrderOk(workerNameOrder);
        _hud.CycleWorkerSort();
        restoreOk &= _hud.WorkerSort == "powerAsc"
            && LabelIs("排序：力量↑")
            && HireOrderOk(hirePowerAscOrder)
            && WorkerOrderOk(workerPowerAscOrder);
        _hud.SetWorkerSort(string.Empty);
        restoreOk &= _hud.WorkerSort == string.Empty
            && LabelIs("排序：默认")
            && HireOrderOk(hireDefaultOrder)
            && WorkerOrderOk(workerDefaultOrder)
            && _hud.WorkerVisibleRowCount == allVisible;
        _hud.CloseWorkers();
        restoreOk &= !_hud.WorkerPanelOpen;

        noCommandOk &= NoCommandUnchanged();

        _hud.ClearWorkerSearch();
        _hud.SetWorkerFilter(string.Empty);
        _hud.SetWorkerSort(string.Empty);
        _hud.RefreshWorkers();
        _hud.CloseWorkers();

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
            && labelOk
            && cycleOk
            && orderOk
            && composeOk
            && noCommandOk
            && restoreOk;
        report = "workerSort: field=" + fieldOk
            + " label=" + labelOk
            + " cycle=" + cycleOk
            + " order=" + orderOk
            + " compose=" + composeOk
            + " noCommand=" + noCommandOk
            + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        if (hireTotal == 0)
        {
            report += "workerSortNote: hire total=0 order skipped\n";
        }

        if (workerTotal == 0)
        {
            report += "workerSortNote: worker total=0 order skipped\n";
        }

        if (composeSkipped)
        {
            report += "workerSortNote: compose skipped (no distinguishable query)\n";
        }

        return ok;
    }
}
