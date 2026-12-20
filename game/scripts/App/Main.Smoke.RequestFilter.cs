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
    /// 第 96 项 smoke：委托面板状态筛选（全部/待接单/已接单）+ 与名称搜索叠加 + 筛选空态一键看全部。
    /// 期望值全部从现场 sim.Content.Requests 与 sim.Validate(new AcceptRequest(id)).IsSuccess 计算。
    /// </summary>
    private bool RunRequestFilterSmoke(out string report)
    {
        ISimulation sim = _simHost.Simulation;
        IContentTable<RequestDef> requests = sim.Content.Requests;
        int total = requests.Count;
        int expectedCropRows = 0;
        for (int handle = 0; handle < total; handle++)
        {
            expectedCropRows += requests[handle].Requirements.Count;
        }

        bool Pending(string requestId) => sim.Validate(new AcceptRequest(requestId)).IsSuccess;

        int pendingCount = 0;
        for (int handle = 0; handle < total; handle++)
        {
            if (Pending(requests[handle].Id))
            {
                pendingCount++;
            }
        }

        int acceptedCount = total - pendingCount;

        static bool NameMatches(string? name, string normalizedQuery) =>
            (name ?? string.Empty).ToLowerInvariant()
                .Contains(normalizedQuery, StringComparison.Ordinal);

        _hud.OpenRequests();
        _hud.SetRequestSearch(string.Empty);
        _hud.SetRequestStatusFilter(string.Empty);
        _hud.RefreshRequests();

        const string requestPanelPath = "SafeMargin/VBox/InfoSlot/RequestPanel";
        Control? panel = _hud.GetNodeOrNull<Control>(requestPanelPath);
        Control? searchRow = _hud.GetNodeOrNull<Control>(
            requestPanelPath + "/RequestVBox/RequestSearchRow");
        Button? searchClear = _hud.GetNodeOrNull<Button>(
            requestPanelPath + "/RequestVBox/RequestSearchRow/RequestSearchClearButton");
        Control? rows = _hud.GetNodeOrNull<Control>(
            requestPanelPath + "/RequestVBox/RequestScroll/RequestRows");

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
                || sim.Content.Requests.Count != baselineCount)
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

        // field：三个筛选按钮挂在 RequestSearchRow 内、搜索清除按钮之后，默认「全部」按下。
        string[] expectedLabels = { "全部", "待接单", "已接单" };
        bool fieldOk = _hud.RequestStatusFilterTabs == 3;
        for (int i = 0; i < 3; i++)
        {
            Button button = _hud.RequestStatusFilterButton(i);
            fieldOk &= button is TouchTarget
                && _hud.RequestStatusFilterTextAt(i) == expectedLabels[i]
                && button.Text == expectedLabels[i]
                && searchRow is not null
                && button.GetParent() == searchRow
                && searchClear is not null
                && button.GetIndex() > searchClear.GetIndex();
        }

        fieldOk &= _hud.RequestStatusFilter == string.Empty
            && _hud.RequestStatusFilterPressedAt(0)
            && !_hud.RequestStatusFilterPressedAt(1)
            && !_hud.RequestStatusFilterPressedAt(2)
            && _hud.RequestVisibleRowCount == total
            && _hud.RequestRowCount == total
            && _hud.RequestRowCount == requests.Count
            && _hud.RequestCropRowCount == expectedCropRows
            && !_hud.RequestStatusFilterEmpty
            && !_hud.RequestStatusFilterEmptyVisible;

        // tabs：走 Pressed 真实信号切档；零条那一档断言显示筛选空态。
        _hud.PressRequestStatusFilter(1);
        bool tabsOk = _hud.RequestStatusFilter == "pending"
            && _hud.RequestStatusFilterPressedAt(1)
            && !_hud.RequestStatusFilterPressedAt(0)
            && !_hud.RequestStatusFilterPressedAt(2)
            && _hud.RequestSearchMatchCount == requests.Count
            && (pendingCount > 0
                ? _hud.RequestVisibleRowCount == pendingCount && !_hud.RequestStatusFilterEmptyVisible
                : _hud.RequestVisibleRowCount == 0 && _hud.RequestStatusFilterEmptyVisible);

        _hud.PressRequestStatusFilter(2);
        tabsOk &= _hud.RequestStatusFilter == "accepted"
            && _hud.RequestStatusFilterPressedAt(2)
            && !_hud.RequestStatusFilterPressedAt(0)
            && !_hud.RequestStatusFilterPressedAt(1)
            && (acceptedCount > 0
                ? _hud.RequestVisibleRowCount == acceptedCount && !_hud.RequestStatusFilterEmptyVisible
                : _hud.RequestVisibleRowCount == 0 && _hud.RequestStatusFilterEmptyVisible);

        _hud.PressRequestStatusFilter(0);
        tabsOk &= _hud.RequestStatusFilter == string.Empty
            && _hud.RequestStatusFilterPressedAt(0)
            && !_hud.RequestStatusFilterPressedAt(1)
            && !_hud.RequestStatusFilterPressedAt(2)
            && _hud.RequestVisibleRowCount == total;

        // filter：逐条核对行显隐与需求行按钮/文案；每行照算 Validate 结果。
        _hud.SetRequestStatusFilter("pending");
        bool filterOk = _hud.RequestStatusFilter == "pending"
            && _hud.RequestVisibleRowCount == pendingCount
            && _hud.RequestRowCount == total
            && _hud.RequestCropRowCount == expectedCropRows;
        for (int handle = 0; handle < total; handle++)
        {
            RequestDef definition = requests[handle];
            bool expectedPending = Pending(definition.Id);
            filterOk &= _hud.RequestRowVisible(definition.Id) == expectedPending;
            for (int r = 0; r < definition.Requirements.Count; r++)
            {
                string cropId = definition.Requirements[r].Crop;
                if (baselineHandIn.TryGetValue((definition.Id, cropId), out (bool Enabled, string Text) before))
                {
                    filterOk &= _hud.RequestHandInEnabled(definition.Id, cropId) == before.Enabled
                        && _hud.RequestHandInText(definition.Id, cropId) == before.Text;
                }
            }
        }

        _hud.SetRequestStatusFilter("invalid_key");
        filterOk &= _hud.RequestStatusFilter == string.Empty
            && _hud.RequestVisibleRowCount == total
            && _hud.RequestRowCount == total
            && _hud.RequestCropRowCount == expectedCropRows;
        _hud.SetRequestStatusFilter("  ");
        filterOk &= _hud.RequestStatusFilter == string.Empty
            && _hud.RequestVisibleRowCount == total;

        // 现场取待接单与已接单行名，构造只命中待接单类名的查询子串。
        string acceptedName = string.Empty;
        for (int handle = 0; handle < total; handle++)
        {
            if (!Pending(requests[handle].Id))
            {
                acceptedName = (requests[handle].Name ?? string.Empty).Trim();
                if (acceptedName.Length > 0)
                {
                    break;
                }
            }
        }

        string queryP = string.Empty;
        for (int handle = 0; handle < total && queryP.Length == 0; handle++)
        {
            if (!Pending(requests[handle].Id))
            {
                continue;
            }

            string name = (requests[handle].Name ?? string.Empty).Trim();
            for (int len = 1; len <= Math.Min(2, name.Length); len++)
            {
                string candidate = name.Substring(0, len);
                string normalized = candidate.ToLowerInvariant();
                bool hitsPending = false;
                bool hitsAccepted = false;
                for (int other = 0; other < total; other++)
                {
                    if (!NameMatches(requests[other].Name, normalized))
                    {
                        continue;
                    }

                    if (Pending(requests[other].Id))
                    {
                        hitsPending = true;
                    }
                    else
                    {
                        hitsAccepted = true;
                    }
                }

                if (hitsPending && !hitsAccepted)
                {
                    queryP = candidate;
                    break;
                }
            }
        }

        bool hasCombined = queryP.Length > 0 && acceptedName.Length > 0;
        bool combinedOk = true;
        bool emptyOk = true;
        if (hasCombined)
        {
            _hud.SetRequestSearch(queryP);
            _hud.SetRequestStatusFilter("accepted");
            combinedOk = _hud.RequestVisibleRowCount == 0
                && _hud.RequestSearchMatchCount > 0
                && _hud.RequestStatusFilterEmpty
                && _hud.RequestStatusFilterEmptyVisible
                && !_hud.RequestSearchEmpty
                && !_hud.RequestSearchEmptyVisible;

            // empty：状态筛选空态节点挂 RequestPanel 自身，不在 RequestRows 内。
            Control? filterEmptyNode = _hud.GetNodeOrNull<Control>(
                requestPanelPath + "/EmptyStateFilter");
            emptyOk = filterEmptyNode is EmptyState
                && filterEmptyNode.Visible
                && filterEmptyNode.IsVisibleInTree()
                && filterEmptyNode.GetParent() == panel
                && rows is not null
                && rows.GetNodeOrNull("EmptyStateFilter") is null
                && _hud.RequestStatusFilterEmptyText == "这一类还没有委托"
                && _hud.RequestStatusFilterEmptyActionText == "看全部"
                && _hud.RequestRowCount == requests.Count
                && _hud.RequestCropRowCount == expectedCropRows;

            _hud.SetRequestStatusFilter("pending");
            int hits = _hud.RequestSearchMatchCount;
            combinedOk &= _hud.RequestVisibleRowCount == hits
                && hits >= 1
                && !_hud.RequestStatusFilterEmpty
                && !_hud.RequestStatusFilterEmptyVisible;
        }

        // searchEmpty：搜索空优先级高于状态筛选空；纯空白清除搜索并按名称全量命中。
        _hud.SetRequestStatusFilter(string.Empty);
        _hud.SetRequestSearch("__none__");
        bool searchEmptyOk = _hud.RequestSearchEmpty
            && _hud.RequestSearchEmptyVisible
            && !_hud.RequestStatusFilterEmpty
            && !_hud.RequestStatusFilterEmptyVisible
            && _hud.RequestVisibleRowCount == 0
            && _hud.RequestSearchMatchCount == 0;
        _hud.SetRequestSearch("   ");
        searchEmptyOk &= _hud.RequestSearch == string.Empty
            && _hud.RequestSearchMatchCount == requests.Count
            && _hud.RequestVisibleRowCount == total;

        // action：筛选空态「看全部」只复位状态筛选、保持搜索词不清。
        bool actionOk = true;
        if (hasCombined)
        {
            _hud.SetRequestSearch(queryP);
            _hud.SetRequestStatusFilter("accepted");
            string searchBefore = _hud.RequestSearch;
            string searchTextBefore = _hud.RequestSearchField.Text;
            int hitsBefore = _hud.RequestSearchMatchCount;
            _hud.PressRequestStatusFilterEmptyAction();
            actionOk = _hud.RequestStatusFilter == string.Empty
                && _hud.RequestStatusFilterPressedAt(0)
                && !_hud.RequestStatusFilterPressedAt(1)
                && !_hud.RequestStatusFilterPressedAt(2)
                && _hud.RequestSearch == searchBefore
                && _hud.RequestSearchField.Text == searchTextBefore
                && _hud.RequestVisibleRowCount == hitsBefore
                && hitsBefore > 0
                && !_hud.RequestStatusFilterEmpty
                && !_hud.RequestStatusFilterEmptyVisible;
            _hud.ClearRequestSearch();
            actionOk &= _hud.RequestSearch == string.Empty
                && _hud.RequestVisibleRowCount == total
                && !_hud.RequestSearchEmptyVisible
                && !_hud.RequestStatusFilterEmptyVisible;
        }
        else
        {
            _hud.ClearRequestSearch();
            _hud.SetRequestStatusFilter(string.Empty);
        }

        bool noCommandOk = NoCommandUnchanged();

        // restore：复位筛选与搜索并收面板。
        _hud.SetRequestStatusFilter(string.Empty);
        _hud.ClearRequestSearch();
        _hud.RefreshRequests();
        bool restoreOk = _hud.RequestVisibleRowCount == total
            && _hud.RequestStatusFilter == string.Empty
            && _hud.RequestSearch == string.Empty
            && !_hud.RequestStatusFilterEmpty
            && !_hud.RequestStatusFilterEmptyVisible
            && !_hud.RequestSearchEmpty
            && !_hud.RequestSearchEmptyVisible
            && _hud.RequestRowCount == total
            && _hud.RequestCropRowCount == expectedCropRows;
        _hud.CloseRequests();
        restoreOk &= !_hud.RequestPanelOpen;
        noCommandOk &= NoCommandUnchanged();

        _simHost.RequestAccepted -= onAccepted;
        _simHost.RequestCompleted -= onCompleted;

        bool ok = fieldOk
            && tabsOk
            && filterOk
            && combinedOk
            && emptyOk
            && searchEmptyOk
            && actionOk
            && noCommandOk
            && restoreOk;
        report = "requestFilter: field=" + fieldOk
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
}
