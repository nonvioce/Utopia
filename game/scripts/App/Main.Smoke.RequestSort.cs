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
    /// 第 111 项 smoke：委托面板排序切换（默认 / 名称 / 奖励↑ / 奖励↓）。
    /// 期望顺序全部从现场 sim.Content.Requests 的 Name / RewardGold 与内容表原索引逐条现算，
    /// 不写死条数、名称或顺序；排序只改 _rowBox 子节点顺序，与名称搜索 / 状态筛选叠加；
    /// 整段零命令、不触发 RequestAccepted / RequestCompleted，
    /// 不改金币 / 委托进度 / 剩余月 / 交 1 可用性与文案 / 标题 / 金币标签。
    /// </summary>
    private bool RunRequestSortSmoke(out string report)
    {
        const string panelPath = "SafeMargin/VBox/InfoSlot/RequestPanel";
        const string vboxPath = panelPath + "/RequestVBox";
        const string headerPath = vboxPath + "/HeaderRow";
        const string titlePath = headerPath + "/RequestTitle";
        const string goldPath = headerPath + "/RequestGoldLabel";
        const string sortPath = headerPath + "/RequestSortButton";
        const string closePath = headerPath + "/RequestCloseButton";
        const string searchRowPath = vboxPath + "/RequestSearchRow";
        const string scrollPath = vboxPath + "/RequestScroll";
        const string rowsPath = scrollPath + "/RequestRows";

        ISimulation sim = _simHost.Simulation;
        IContentTable<RequestDef> requests = sim.Content.Requests;
        int total = requests.Count;
        int expectedCropRows = 0;
        for (int handle = 0; handle < total; handle++)
        {
            expectedCropRows += requests[handle].Requirements.Count;
        }

        var requestIds = new string[total];
        var requestNames = new string[total];
        var requestRewards = new long[total];
        var pending = new bool[total];
        for (int i = 0; i < total; i++)
        {
            requestIds[i] = requests[i].Id;
            requestNames[i] = requests[i].Name ?? string.Empty;
            requestRewards[i] = requests[i].RewardGold;
            pending[i] = sim.Validate(new AcceptRequest(requestIds[i])).IsSuccess;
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
                requestNames[a].ToLowerInvariant(),
                requestNames[b].ToLowerInvariant());
            if (primary != 0)
            {
                return primary;
            }

            int exact = string.CompareOrdinal(requestNames[a], requestNames[b]);
            return exact != 0 ? exact : a.CompareTo(b);
        });
        int[] rewardAscOrder = BuildOrder((a, b) =>
        {
            int primary = requestRewards[a].CompareTo(requestRewards[b]);
            return primary != 0 ? primary : a.CompareTo(b);
        });
        int[] rewardDescOrder = BuildOrder((a, b) =>
        {
            int primary = requestRewards[b].CompareTo(requestRewards[a]);
            return primary != 0 ? primary : a.CompareTo(b);
        });

        bool NameHit(int i, string normalizedQuery) =>
            normalizedQuery.Length == 0
            || requestNames[i].ToLowerInvariant()
                .Contains(normalizedQuery, StringComparison.Ordinal);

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

        bool StatusOk(int i, string filter) =>
            filter.Length == 0
            || (filter == "pending" ? pending[i] : !pending[i]);

        _hud.OpenRequests();
        _hud.SetRequestSearch(string.Empty);
        _hud.SetRequestStatusFilter(string.Empty);
        _hud.SetRequestSort(string.Empty);
        _hud.RefreshRequests();
        SettleRequestSortLayoutForSmoke();

        Control? panel = _hud.GetNodeOrNull<Control>(panelPath);
        Control? vbox = _hud.GetNodeOrNull<Control>(vboxPath);
        Control? header = _hud.GetNodeOrNull<Control>(headerPath);
        Label? title = _hud.GetNodeOrNull<Label>(titlePath);
        Label? goldLabel = _hud.GetNodeOrNull<Label>(goldPath);
        Button? sortButton = _hud.GetNodeOrNull<Button>(sortPath);
        Control? closeButton = _hud.GetNodeOrNull<Control>(closePath);
        Control? searchRow = _hud.GetNodeOrNull<Control>(searchRowPath);
        Control? scroll = _hud.GetNodeOrNull<Control>(scrollPath);
        Control? rows = _hud.GetNodeOrNull<Control>(rowsPath);

        long baselineGold = GoldOf(sim);
        int baselineCount = requests.Count;
        var baselineProgress = new int[total];
        var baselineRemaining = new int[total];
        var baselineCompleted = new bool[total];
        var baselineHandIn = new Dictionary<(string RequestId, string CropId), (bool Enabled, string Text)>();
        for (int handle = 0; handle < total; handle++)
        {
            RequestDef definition = requests[handle];
            baselineProgress[handle] = sim.Rules.Economy.RequestProgressPercent(handle);
            baselineRemaining[handle] = sim.Rules.Economy.RequestRemainingMonths(handle);
            baselineCompleted[handle] = sim.Rules.Economy.IsRequestCompleted(handle);
            for (int r = 0; r < definition.Requirements.Count; r++)
            {
                string cropId = definition.Requirements[r].Crop;
                baselineHandIn[(definition.Id, cropId)] = (
                    _hud.RequestHandInEnabled(definition.Id, cropId),
                    _hud.RequestHandInText(definition.Id, cropId));
            }
        }

        string baselineTitle = title?.Text ?? string.Empty;
        string baselineGoldLabel = goldLabel?.Text ?? string.Empty;

        int acceptedEvents = 0;
        int completedEvents = 0;
        SimHost.RequestAcceptedEventHandler onAccepted = (requestHandle, deadlineTick) =>
        {
            acceptedEvents++;
        };
        SimHost.RequestCompletedEventHandler onCompleted = (requestHandle, rewardGold) =>
        {
            completedEvents++;
        };
        _simHost.RequestAccepted += onAccepted;
        _simHost.RequestCompleted += onCompleted;

        bool NoCommandUnchanged()
        {
            if (acceptedEvents != 0
                || completedEvents != 0
                || GoldOf(sim) != baselineGold
                || sim.Content.Requests.Count != baselineCount
                || _hud.RequestRowCount != total
                || (title?.Text ?? string.Empty) != baselineTitle
                || (goldLabel?.Text ?? string.Empty) != baselineGoldLabel)
            {
                return false;
            }

            for (int handle = 0; handle < baselineCount; handle++)
            {
                if (sim.Rules.Economy.RequestProgressPercent(handle) != baselineProgress[handle]
                    || sim.Rules.Economy.RequestRemainingMonths(handle) != baselineRemaining[handle]
                    || sim.Rules.Economy.IsRequestCompleted(handle) != baselineCompleted[handle])
                {
                    return false;
                }
            }

            foreach (KeyValuePair<(string RequestId, string CropId), (bool Enabled, string Text)> pair
                in baselineHandIn)
            {
                if (_hud.RequestHandInEnabled(pair.Key.RequestId, pair.Key.CropId) != pair.Value.Enabled
                    || _hud.RequestHandInText(pair.Key.RequestId, pair.Key.CropId) != pair.Value.Text)
                {
                    return false;
                }
            }

            return true;
        }

        bool OrderOk(int[] expected)
        {
            if (_hud.RequestRowCount != total)
            {
                return false;
            }

            for (int pos = 0; pos < total; pos++)
            {
                if (_hud.RequestRowRequestIdAt(pos) != requestIds[expected[pos]])
                {
                    return false;
                }
            }

            return _hud.RequestRowRequestIdAt(total) == string.Empty
                && _hud.RequestRowRequestIdAt(-1) == string.Empty
                && _hud.RequestRowRequestIdAt(total + 5) == string.Empty;
        }

        bool LabelIs(string expected) =>
            sortButton is not null
            && _hud.RequestSortLabel == expected
            && sortButton.Text == expected;

        bool noCommandOk = NoCommandUnchanged();

        // field：排序按钮位于 HeaderRow 第 2 位（Title / Gold / Sort / Close），
        // 170×56 TouchTarget、默认文案「排序：默认」、面板与 HeaderRow 内且与同排不重叠；
        // RequestVBox 子序不变、面板高仍 324；默认行序 = 内容表原序。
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
            && header.GetChild(0).Name == "RequestTitle"
            && header.GetChild(1).Name == "RequestGoldLabel"
            && header.GetChild(2).Name == "RequestSortButton"
            && header.GetChild(3).Name == "RequestCloseButton"
            && title is not null && title.GetIndex() == 0
            && goldLabel is not null && goldLabel.GetIndex() == 1
            && sortButton is not null && sortButton.GetIndex() == 2
            && closeButton is not null && closeButton.GetIndex() == 3;

        bool vboxOrderOk = vbox is not null
            && header is not null
            && searchRow is not null
            && scroll is not null
            && vbox.GetChildCount() == 3
            && header.GetParent() == vbox
            && searchRow.GetParent() == vbox
            && scroll.GetParent() == vbox
            && header.GetIndex() == 0
            && searchRow.GetIndex() == 1
            && scroll.GetIndex() == 2;

        bool defaultRowsOk = true;
        for (int i = 0; i < total; i++)
        {
            defaultRowsOk &= _hud.RequestRowVisible(requestIds[i]);
        }

        bool fieldOk = _hud.RequestSort == string.Empty
            && LabelIs("排序：默认")
            && sortButton is TouchTarget
            && sortButton == _hud.RequestSortButtonNode
            && sortButton.GetParent() == header
            && sortButton.Visible
            && sortButton.IsVisibleInTree()
            && sortButton.Text == "排序：默认"
            && sortButton.Size.X >= 170f - 0.5f
            && sortButton.Size.Y >= 56f - 0.5f
            && headerOrderOk
            && vboxOrderOk
            && searchRow is not null
            && searchRow.GetChildCount() == 5
            && sortRect.Size.X > 0f
            && sortRect.Size.Y > 0f
            && InsidePanel(sortRect)
            && InsideHeader(sortRect)
            && !OverlapBeyondHalf(sortRect, goldRect)
            && !OverlapBeyondHalf(sortRect, closeRect)
            && panel is not null
            && Mathf.Abs(panelRect.Size.Y - 324f) <= 1f
            && OrderOk(defaultOrder)
            && _hud.RequestRowCount == total
            && _hud.RequestCropRowCount == expectedCropRows
            && _hud.RequestVisibleRowCount == total
            && defaultRowsOk;

        // label：四档文案 + 归一（大小写 / 空白 / 非法值 / null 一律回到默认）。
        bool labelOk = true;
        _hud.SetRequestSort("name");
        labelOk &= _hud.RequestSort == "name" && LabelIs("排序：名称");
        _hud.SetRequestSort("rewardAsc");
        labelOk &= _hud.RequestSort == "rewardAsc" && LabelIs("排序：奖励↑");
        _hud.SetRequestSort("rewardDesc");
        labelOk &= _hud.RequestSort == "rewardDesc" && LabelIs("排序：奖励↓");
        _hud.SetRequestSort(string.Empty);
        labelOk &= _hud.RequestSort == string.Empty && LabelIs("排序：默认");
        _hud.SetRequestSort("NAME");
        labelOk &= _hud.RequestSort == "name" && LabelIs("排序：名称");
        _hud.SetRequestSort(" RewardAsc ");
        labelOk &= _hud.RequestSort == "rewardAsc" && LabelIs("排序：奖励↑");
        _hud.SetRequestSort("REWARDDESC");
        labelOk &= _hud.RequestSort == "rewardDesc" && LabelIs("排序：奖励↓");
        _hud.SetRequestSort("reward");
        labelOk &= _hud.RequestSort == string.Empty && LabelIs("排序：默认");
        _hud.SetRequestSort("  ");
        labelOk &= _hud.RequestSort == string.Empty && LabelIs("排序：默认");
        _hud.SetRequestSort(null);
        labelOk &= _hud.RequestSort == string.Empty && LabelIs("排序：默认");
        _hud.SetRequestSort("months");
        labelOk &= _hud.RequestSort == string.Empty && LabelIs("排序：默认");

        // cycle：真实 Pressed 信号链走一圈，再用 CycleRequestSort 转发走一圈；
        // 每步断言档位 / 文案 / 视觉顺序。
        bool cycleOk = true;
        _hud.SetRequestSort(string.Empty);
        cycleOk &= _hud.RequestSort == string.Empty;
        _hud.RequestSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.RequestSort == "name" && LabelIs("排序：名称")
            && OrderOk(nameOrder);
        _hud.RequestSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.RequestSort == "rewardAsc" && LabelIs("排序：奖励↑")
            && OrderOk(rewardAscOrder);
        _hud.RequestSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.RequestSort == "rewardDesc" && LabelIs("排序：奖励↓")
            && OrderOk(rewardDescOrder);
        _hud.RequestSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.RequestSort == string.Empty && LabelIs("排序：默认")
            && OrderOk(defaultOrder);
        _hud.CycleRequestSort();
        cycleOk &= _hud.RequestSort == "name" && LabelIs("排序：名称")
            && OrderOk(nameOrder);
        _hud.CycleRequestSort();
        cycleOk &= _hud.RequestSort == "rewardAsc" && LabelIs("排序：奖励↑")
            && OrderOk(rewardAscOrder);
        _hud.CycleRequestSort();
        cycleOk &= _hud.RequestSort == "rewardDesc" && LabelIs("排序：奖励↓")
            && OrderOk(rewardDescOrder);
        _hud.CycleRequestSort();
        cycleOk &= _hud.RequestSort == string.Empty && LabelIs("排序：默认")
            && OrderOk(defaultOrder);

        // order：四档逐档断言视觉顺序、幂等重复、RefreshRequests 后再收口；
        // 全程行数 / 可见数 / 逐条交 1 文案与可用性不变。
        bool orderOk = true;
        string[] sortKeys = { string.Empty, "name", "rewardAsc", "rewardDesc" };
        string[] sortLabels = { "排序：默认", "排序：名称", "排序：奖励↑", "排序：奖励↓" };
        int[][] sortOrders = { defaultOrder, nameOrder, rewardAscOrder, rewardDescOrder };
        for (int k = 0; k < sortKeys.Length; k++)
        {
            _hud.SetRequestSort(sortKeys[k]);
            orderOk &= _hud.RequestSort == sortKeys[k]
                && LabelIs(sortLabels[k])
                && OrderOk(sortOrders[k])
                && _hud.RequestRowCount == total
                && _hud.RequestCropRowCount == expectedCropRows
                && _hud.RequestVisibleRowCount == total
                && !_hud.RequestSearchEmpty
                && !_hud.RequestStatusFilterEmpty;
            for (int i = 0; i < total; i++)
            {
                orderOk &= _hud.RequestRowVisible(requestIds[i]);
                RequestDef definition = requests[i];
                for (int r = 0; r < definition.Requirements.Count; r++)
                {
                    string cropId = definition.Requirements[r].Crop;
                    if (baselineHandIn.TryGetValue((definition.Id, cropId), out (bool Enabled, string Text) before))
                    {
                        orderOk &= _hud.RequestHandInEnabled(definition.Id, cropId) == before.Enabled
                            && _hud.RequestHandInText(definition.Id, cropId) == before.Text;
                    }
                }
            }

            _hud.SetRequestSort(sortKeys[k]);
            orderOk &= _hud.RequestSort == sortKeys[k] && OrderOk(sortOrders[k]);
            _hud.RefreshRequests();
            orderOk &= _hud.RequestSort == sortKeys[k] && OrderOk(sortOrders[k]);
        }

        // compose：排序与名称搜索 / 状态筛选叠加；可见行相对顺序必须等于对应 order 过滤后的序列。
        string query = string.Empty;
        for (int i = 0; i < total && query.Length == 0; i++)
        {
            string norm = requestNames[i].ToLowerInvariant().Trim();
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
            _hud.SetRequestSearch(query);
            string[] composeFilters = { string.Empty, "pending", "accepted" };
            string[] composeSorts = { string.Empty, "name", "rewardAsc", "rewardDesc" };
            int[][] composeOrders = { defaultOrder, nameOrder, rewardAscOrder, rewardDescOrder };
            int expectedMatchCount = NameMatchCount(query);
            for (int f = 0; f < composeFilters.Length; f++)
            {
                for (int s = 0; s < composeSorts.Length; s++)
                {
                    _hud.SetRequestStatusFilter(composeFilters[f]);
                    _hud.SetRequestSort(composeSorts[s]);
                    int expectedVisible = 0;
                    bool rowsOk = true;
                    for (int i = 0; i < total; i++)
                    {
                        bool visible = NameHit(i, query) && StatusOk(i, composeFilters[f]);
                        if (visible)
                        {
                            expectedVisible++;
                        }

                        rowsOk &= _hud.RequestRowVisible(requestIds[i]) == visible;
                    }

                    var visibleIds = new List<string>();
                    for (int pos = 0; pos < total; pos++)
                    {
                        string id = _hud.RequestRowRequestIdAt(pos);
                        if (id.Length > 0 && _hud.RequestRowVisible(id))
                        {
                            visibleIds.Add(id);
                        }
                    }

                    var expectedIds = new List<string>();
                    for (int pos = 0; pos < total; pos++)
                    {
                        int idx = composeOrders[s][pos];
                        if (NameHit(idx, query) && StatusOk(idx, composeFilters[f]))
                        {
                            expectedIds.Add(requestIds[idx]);
                        }
                    }

                    composeOk &= _hud.RequestSearchMatchCount == expectedMatchCount
                        && _hud.RequestSearch == query
                        && _hud.RequestSort == composeSorts[s]
                        && _hud.RequestStatusFilter == composeFilters[f]
                        && _hud.RequestVisibleRowCount == expectedVisible
                        && rowsOk
                        && string.Join(",", visibleIds) == string.Join(",", expectedIds);
                }
            }

            _hud.ClearRequestSearch();
            _hud.SetRequestStatusFilter(string.Empty);
            _hud.SetRequestSort(string.Empty);
        }

        noCommandOk &= NoCommandUnchanged();

        // restore：关面板再开保持当前档；Refresh 不丢档；Cycle 走一档；
        // 最后回默认并确认可见数与关闭态。
        bool restoreOk = true;
        _hud.SetRequestSort("rewardDesc");
        _hud.CloseRequests();
        _hud.OpenRequests();
        SettleRequestSortLayoutForSmoke();
        restoreOk &= _hud.RequestSort == "rewardDesc"
            && LabelIs("排序：奖励↓")
            && OrderOk(rewardDescOrder);
        _hud.SetRequestSort("name");
        _hud.RefreshRequests();
        restoreOk &= _hud.RequestSort == "name"
            && LabelIs("排序：名称")
            && OrderOk(nameOrder);
        _hud.CycleRequestSort();
        restoreOk &= _hud.RequestSort == "rewardAsc"
            && LabelIs("排序：奖励↑")
            && OrderOk(rewardAscOrder);
        _hud.SetRequestSort(string.Empty);
        restoreOk &= _hud.RequestSort == string.Empty
            && LabelIs("排序：默认")
            && OrderOk(defaultOrder)
            && _hud.RequestVisibleRowCount == total;
        _hud.CloseRequests();
        restoreOk &= !_hud.RequestPanelOpen;

        _hud.SetRequestSearch(string.Empty);
        _hud.SetRequestStatusFilter(string.Empty);
        _hud.SetRequestSort(string.Empty);
        _hud.RefreshRequests();
        _hud.CloseRequests();
        noCommandOk &= NoCommandUnchanged();

        _simHost.RequestAccepted -= onAccepted;
        _simHost.RequestCompleted -= onCompleted;

        bool ok = fieldOk
            && labelOk
            && cycleOk
            && orderOk
            && composeOk
            && noCommandOk
            && restoreOk;
        report = "requestSort: field=" + fieldOk
            + " label=" + labelOk
            + " cycle=" + cycleOk
            + " order=" + orderOk
            + " compose=" + composeOk
            + " noCommand=" + noCommandOk
            + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        if (total == 0)
        {
            report += "requestSortNote: total=0 order skipped\n";
        }

        if (composeSkipped)
        {
            report += "requestSortNote: compose skipped (no distinguishable query)\n";
        }

        return ok;
    }

    /// <summary>smoke 同步布局夹具：只触发容器排序与最小尺寸，不改生产几何。</summary>
    private void SettleRequestSortLayoutForSmoke()
    {
        Control? safe = _hud.GetNodeOrNull<Control>("SafeMargin");
        Control? vbox = _hud.GetNodeOrNull<Control>("SafeMargin/VBox");
        Control? infoSlot = vbox?.GetNodeOrNull<Control>("InfoSlot");
        Control? panel = infoSlot?.GetNodeOrNull<Control>("RequestPanel");
        Control? requestVBox = panel?.GetNodeOrNull<Control>("RequestVBox");
        Control? header = requestVBox?.GetNodeOrNull<Control>("HeaderRow");
        Control? searchRow = requestVBox?.GetNodeOrNull<Control>("RequestSearchRow");
        Control? scroll = requestVBox?.GetNodeOrNull<Control>("RequestScroll");
        Control? rows = scroll?.GetNodeOrNull<Control>("RequestRows");
        if (header is not null)
        {
            for (int i = 0; i < header.GetChildCount(); i++)
            {
                if (header.GetChild(i) is Control child)
                {
                    child.UpdateMinimumSize();
                }
            }
        }

        if (searchRow is not null)
        {
            for (int i = 0; i < searchRow.GetChildCount(); i++)
            {
                if (searchRow.GetChild(i) is Control child)
                {
                    child.UpdateMinimumSize();
                }
            }
        }

        header?.UpdateMinimumSize();
        searchRow?.UpdateMinimumSize();
        safe?.Notification((int)Container.NotificationSortChildren);
        vbox?.Notification((int)Container.NotificationSortChildren);
        infoSlot?.Notification((int)Container.NotificationSortChildren);
        panel?.Notification((int)Container.NotificationSortChildren);
        requestVBox?.Notification((int)Container.NotificationSortChildren);
        header?.Notification((int)Container.NotificationSortChildren);
        searchRow?.Notification((int)Container.NotificationSortChildren);
        scroll?.Notification((int)Container.NotificationSortChildren);
        rows?.Notification((int)Container.NotificationSortChildren);
        requestVBox?.UpdateMinimumSize();
        panel?.UpdateMinimumSize();
    }
}
