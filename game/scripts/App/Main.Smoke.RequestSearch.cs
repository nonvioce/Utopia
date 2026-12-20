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
    /// 第 95 项 smoke：委托面板名称搜索框（委托名子串匹配 / 归一 / 搜索空态与清除 /
    /// 详情兼容 / 零命令副作用）。期望值全部从现场 sim.Content.Requests 与 Rules 计算。
    /// </summary>
    private bool RunRequestSearchSmoke(out string report)
    {
        ISimulation sim = _simHost.Simulation;
        IContentTable<RequestDef> requests = sim.Content.Requests;
        int total = requests.Count;
        int expectedCropRows = 0;
        for (int handle = 0; handle < total; handle++)
        {
            expectedCropRows += requests[handle].Requirements.Count;
        }

        static string Normalize(string? text) =>
            (text ?? string.Empty).Trim().ToLowerInvariant();

        static bool NameMatches(string? name, string normalizedQuery) =>
            normalizedQuery.Length == 0
            || (name ?? string.Empty).ToLowerInvariant()
                .Contains(normalizedQuery, StringComparison.Ordinal);

        int ExpectedVisible(string query)
        {
            string normalizedQuery = Normalize(query);
            int visible = 0;
            for (int handle = 0; handle < total; handle++)
            {
                if (NameMatches(requests[handle].Name, normalizedQuery))
                {
                    visible++;
                }
            }

            return visible;
        }

        _hud.OpenRequests();
        _hud.ClearRequestSearch();
        _hud.RefreshRequests();

        const string requestPanelPath = "SafeMargin/VBox/InfoSlot/RequestPanel";
        Control? panel = _hud.GetNodeOrNull<Control>(requestPanelPath);
        Control? vbox = _hud.GetNodeOrNull<Control>(requestPanelPath + "/RequestVBox");
        Control? header = _hud.GetNodeOrNull<Control>(requestPanelPath + "/RequestVBox/HeaderRow");
        Control? scroll = _hud.GetNodeOrNull<Control>(requestPanelPath + "/RequestVBox/RequestScroll");
        Control? rows = _hud.GetNodeOrNull<Control>(
            requestPanelPath + "/RequestVBox/RequestScroll/RequestRows");
        Control? searchRow = _hud.GetNodeOrNull<Control>(
            requestPanelPath + "/RequestVBox/RequestSearchRow");
        LineEdit? searchEdit = _hud.GetNodeOrNull<LineEdit>(
            requestPanelPath + "/RequestVBox/RequestSearchRow/RequestSearchEdit");
        Button? searchClear = _hud.GetNodeOrNull<Button>(
            requestPanelPath + "/RequestVBox/RequestSearchRow/RequestSearchClearButton");

        bool fieldOk = searchRow is HBoxContainer
            && searchEdit is not null
            && searchClear is not null
            && searchClear is TouchTarget
            && searchEdit.PlaceholderText == "搜索名称"
            && searchEdit.ClearButtonEnabled
            && searchClear.Text == "清除"
            && vbox is not null
            && header is not null
            && scroll is not null
            && rows is not null
            && panel is not null
            && searchRow.GetParent() == vbox
            && header.GetIndex() < searchRow.GetIndex()
            && searchRow.GetIndex() < scroll.GetIndex()
            && _hud.RequestSearchField == searchEdit
            && _hud.RequestSearchClearButton == searchClear
            && _hud.RequestSearch == string.Empty
            && _hud.RequestSearchText == string.Empty
            && _hud.RequestVisibleRowCount == total
            && _hud.RequestRowCount == total
            && _hud.RequestCropRowCount == expectedCropRows
            && !_hud.RequestSearchEmpty
            && !_hud.RequestSearchEmptyVisible
            && _hud.RequestSearchEmptyText == "没有匹配的委托"
            && _hud.RequestSearchEmptyActionText == "清除搜索";

        long baselineGold = GoldOf(sim);
        int baselineCount = requests.Count;
        var baselineProgress = new int[total];
        var baselineRemaining = new int[total];
        var baselineCompleted = new bool[total];
        var baselineHandIn = new List<(string RequestId, string CropId, bool Enabled, string Text)>();
        for (int handle = 0; handle < total; handle++)
        {
            RequestDef definition = requests[handle];
            baselineProgress[handle] = sim.Rules.Economy.RequestProgressPercent(handle);
            baselineRemaining[handle] = sim.Rules.Economy.RequestRemainingMonths(handle);
            baselineCompleted[handle] = sim.Rules.Economy.IsRequestCompleted(handle);
            for (int r = 0; r < definition.Requirements.Count; r++)
            {
                string cropId = definition.Requirements[r].Crop;
                baselineHandIn.Add((
                    definition.Id,
                    cropId,
                    _hud.RequestHandInEnabled(definition.Id, cropId),
                    _hud.RequestHandInText(definition.Id, cropId)));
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

            for (int i = 0; i < baselineHandIn.Count; i++)
            {
                (string requestId, string cropId, bool enabled, string text) = baselineHandIn[i];
                if (_hud.RequestHandInEnabled(requestId, cropId) != enabled
                    || _hud.RequestHandInText(requestId, cropId) != text)
                {
                    return false;
                }
            }

            return true;
        }

        bool noCommandOk = NoCommandUnchanged();

        // narrow：取能命中至少 1 条委托名的 1–2 字子串（优先第一条名称的前两字/首字）。
        string query = string.Empty;
        int narrowExpected = 0;
        for (int handle = 0; handle < total && query.Length == 0; handle++)
        {
            string name = (requests[handle].Name ?? string.Empty).Trim();
            if (name.Length == 0)
            {
                continue;
            }

            string two = name.Length >= 2 ? name.Substring(0, 2) : name;
            if (ExpectedVisible(two) > 0)
            {
                query = two;
                narrowExpected = ExpectedVisible(two);
                break;
            }

            string one = name.Substring(0, 1);
            if (ExpectedVisible(one) > 0)
            {
                query = one;
                narrowExpected = ExpectedVisible(one);
                break;
            }
        }

        string normalizedQuery = Normalize(query);
        bool narrowOk = false;
        bool normalizeOk = false;
        bool emptyOk = false;
        bool clearOk = false;
        bool detailOk = false;
        bool restoreOk = false;
        string hitId = string.Empty;
        string hiddenId = string.Empty;
        if (query.Length > 0)
        {
            _hud.SetRequestSearch(query);
            bool rowsMatch = true;
            for (int handle = 0; handle < total; handle++)
            {
                RequestDef definition = requests[handle];
                bool expectedVisible = NameMatches(definition.Name, normalizedQuery);
                rowsMatch &= _hud.RequestRowVisible(definition.Id) == expectedVisible;
                if (expectedVisible && hitId.Length == 0)
                {
                    hitId = definition.Id;
                }

                if (!expectedVisible && hiddenId.Length == 0)
                {
                    hiddenId = definition.Id;
                }
            }

            narrowOk = narrowExpected > 0
                && hitId.Length > 0
                && _hud.RequestSearch == normalizedQuery
                && _hud.RequestSearchText == query
                && _hud.RequestVisibleRowCount == narrowExpected
                && _hud.RequestRowCount == total
                && _hud.RequestCropRowCount == expectedCropRows
                && rowsMatch
                && !_hud.RequestSearchEmpty
                && !_hud.RequestSearchEmptyVisible;
            noCommandOk &= NoCommandUnchanged();

            // normalize：两侧空白 + 大小写归一；纯空白不过滤；Id / 需求作物名不作匹配对象。
            string spacedUpper = "  " + query.ToUpperInvariant() + "  ";
            _hud.SetRequestSearch(spacedUpper);
            bool spacedUpperOk = _hud.RequestSearch == normalizedQuery
                && _hud.RequestSearchText == spacedUpper
                && _hud.RequestVisibleRowCount == narrowExpected
                && _hud.RequestRowCount == total;
            _hud.SetRequestSearch("   ");
            bool blankOk = _hud.RequestSearch == string.Empty
                && _hud.RequestSearchText == "   "
                && _hud.RequestVisibleRowCount == total
                && _hud.RequestRowCount == total
                && !_hud.RequestSearchEmpty;

            string idProbe = string.Empty;
            for (int handle = 0; handle < total && idProbe.Length == 0; handle++)
            {
                string candidateId = requests[handle].Id;
                if (string.IsNullOrEmpty(candidateId))
                {
                    continue;
                }

                string candidateLower = candidateId.ToLowerInvariant();
                bool appearsInName = false;
                for (int other = 0; other < total; other++)
                {
                    if ((requests[other].Name ?? string.Empty).ToLowerInvariant()
                        .Contains(candidateLower, StringComparison.Ordinal))
                    {
                        appearsInName = true;
                        break;
                    }
                }

                if (!appearsInName)
                {
                    idProbe = candidateId;
                }
            }

            bool idNotMatched = false;
            if (idProbe.Length > 0)
            {
                _hud.SetRequestSearch(idProbe);
                idNotMatched = _hud.RequestSearch == Normalize(idProbe)
                    && _hud.RequestVisibleRowCount == 0
                    && _hud.RequestSearchEmpty
                    && _hud.RequestSearchEmptyVisible;
            }

            string cropProbe = string.Empty;
            for (int handle = 0; handle < total && cropProbe.Length == 0; handle++)
            {
                for (int r = 0; r < requests[handle].Requirements.Count && cropProbe.Length == 0; r++)
                {
                    string cropId = requests[handle].Requirements[r].Crop;
                    if (!sim.Content.Crops.TryGet(cropId, out CropDef? crop, out _)
                        || crop is null
                        || string.IsNullOrEmpty(crop.Name))
                    {
                        continue;
                    }

                    string cropLower = crop.Name.ToLowerInvariant();
                    bool appearsInName = false;
                    for (int other = 0; other < total; other++)
                    {
                        if ((requests[other].Name ?? string.Empty).ToLowerInvariant()
                            .Contains(cropLower, StringComparison.Ordinal))
                        {
                            appearsInName = true;
                            break;
                        }
                    }

                    if (!appearsInName)
                    {
                        cropProbe = crop.Name;
                    }
                }
            }

            bool cropNotMatched = false;
            if (cropProbe.Length > 0)
            {
                _hud.SetRequestSearch(cropProbe);
                cropNotMatched = _hud.RequestSearch == Normalize(cropProbe)
                    && _hud.RequestVisibleRowCount == 0
                    && _hud.RequestSearchEmpty
                    && _hud.RequestSearchEmptyVisible;
            }

            normalizeOk = spacedUpperOk
                && blankOk
                && idNotMatched
                && cropNotMatched;
            noCommandOk &= NoCommandUnchanged();

            // empty：无命中显示搜索空态，既有行数不重建；空态节点挂 RequestPanel 自身。
            _hud.SetRequestSearch("__none__");
            Control? searchEmptyNode = _hud.GetNodeOrNull<Control>(
                requestPanelPath + "/EmptyStateSearch");
            emptyOk = _hud.RequestSearch == "__none__"
                && _hud.RequestVisibleRowCount == 0
                && _hud.RequestRowCount == total
                && _hud.RequestCropRowCount == expectedCropRows
                && _hud.RequestSearchEmpty
                && _hud.RequestSearchEmptyVisible
                && _hud.RequestSearchEmptyText == "没有匹配的委托"
                && _hud.RequestSearchEmptyActionText == "清除搜索"
                && searchEmptyNode is EmptyState
                && searchEmptyNode.Visible
                && searchEmptyNode.Name == "EmptyStateSearch"
                && searchEmptyNode.GetParent() == panel
                && rows is not null
                && rows.GetNodeOrNull("EmptyStateSearch") is null;

            // clear：搜索空态下走清除按钮真实 Pressed 信号还原；SetSearch + ClearSearch 同样还原。
            _hud.PressRequestSearchClear();
            bool pressClearOk = _hud.RequestSearch == string.Empty
                && _hud.RequestSearchText == string.Empty
                && _hud.RequestVisibleRowCount == _hud.RequestRowCount
                && !_hud.RequestSearchEmpty
                && !_hud.RequestSearchEmptyVisible;
            _hud.SetRequestSearch(query);
            _hud.ClearRequestSearch();
            bool apiClearOk = _hud.RequestSearch == string.Empty
                && _hud.RequestSearchText == string.Empty
                && _hud.RequestVisibleRowCount == total
                && !_hud.RequestSearchEmpty
                && !_hud.RequestSearchEmptyVisible;
            clearOk = pressClearOk && apiClearOk;

            // detail：命中态下命中行仍可打开详情；关闭后搜索与可见数保持；隐藏行详情语义不变。
            _hud.SetRequestSearch(query);
            bool detailEnabled = _hud.RequestDetailEnabled(hitId);
            string searchBeforeDetail = _hud.RequestSearch;
            int visibleBeforeDetail = _hud.RequestVisibleRowCount;
            _hud.PressRequestDetail(hitId);
            bool detailOpened = _hud.RequestDetailOpen;
            _hud.PressRequestDetailClose();
            bool detailClosed = !_hud.RequestDetailOpen;
            bool detailKept = _hud.RequestSearch == searchBeforeDetail
                && _hud.RequestVisibleRowCount == visibleBeforeDetail;
            bool hiddenDetailStillEnabled = hiddenId.Length == 0
                || (_hud.RequestRowVisible(hiddenId) == false
                    && _hud.RequestDetailEnabled(hiddenId));
            detailOk = detailEnabled
                && detailOpened
                && detailClosed
                && detailKept
                && hiddenDetailStillEnabled;
            noCommandOk &= NoCommandUnchanged();

            // restore：清搜索还原全量并收面板。
            _hud.ClearRequestSearch();
            _hud.RefreshRequests();
            restoreOk = _hud.RequestSearch == string.Empty
                && _hud.RequestSearchText == string.Empty
                && _hud.RequestVisibleRowCount == total
                && !_hud.RequestSearchEmpty
                && !_hud.RequestSearchEmptyVisible;
            noCommandOk &= NoCommandUnchanged();
            _hud.CloseRequests();
            restoreOk &= !_hud.RequestPanelOpen;

            _simHost.RequestAccepted -= onAccepted;
            _simHost.RequestCompleted -= onCompleted;

            bool ok = fieldOk
                && narrowOk
                && normalizeOk
                && emptyOk
                && clearOk
                && detailOk
                && noCommandOk
                && restoreOk;
            report = "requestSearch: field=" + fieldOk
                + " narrow=" + narrowOk
                + " normalize=" + normalizeOk
                + " empty=" + emptyOk
                + " clear=" + clearOk
                + " detail=" + detailOk
                + " noCommand=" + noCommandOk
                + " restore=" + restoreOk
                + " ok=" + ok + "\n";
            return ok;
        }

        noCommandOk &= NoCommandUnchanged();
        _hud.ClearRequestSearch();
        _hud.RefreshRequests();
        _hud.CloseRequests();
        _simHost.RequestAccepted -= onAccepted;
        _simHost.RequestCompleted -= onCompleted;
        report = "requestSearch: field=" + fieldOk
            + " narrow=False normalize=False empty=False clear=False detail=False"
            + " noCommand=" + noCommandOk + " restore=True ok=False\n";
        return false;
    }
}
