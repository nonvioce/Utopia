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
    /// 第 103 项 smoke：采集面板名称搜索框（按 GatheringNodeDef.Name 归一后子串匹配 /
    /// 与第 97 项状态筛选合取 / 搜索空态与筛选空态互斥 / 清除 / 零命令副作用）。
    /// 期望值全部从现场 live.Content.GatheringNodes 与 live.Validate(new Gather(id))
    /// 逐条现算，不写死条数与命中数；整段零命令、不改金币 / 采集点状态。
    /// </summary>
    private bool RunGatherSearchSmoke(ISimulation live, out string report)
    {
        const string panelPath = "SafeMargin/VBox/InfoSlot/GatherPanel";
        const string vboxPath = panelPath + "/GatherVBox";
        const string headerPath = vboxPath + "/HeaderRow";
        const string searchRowPath = vboxPath + "/GatherSearchRow";
        const string filterRowPath = vboxPath + "/GatherFilterRow";
        const string scrollPath = vboxPath + "/GatherScroll";
        const string rowsPath = scrollPath + "/GatherRows";
        const string titlePath = headerPath + "/GatherTitle";
        const string searchEmptyPath = panelPath + "/EmptyStateSearch";

        IContent content = live.Content;
        IContentTable<GatheringNodeDef> nodes = content.GatheringNodes;
        int total = nodes.Count;

        static string Normalize(string? text) =>
            (text ?? string.Empty).Trim().ToLowerInvariant();

        static bool NameMatches(string? name, string normalizedQuery) =>
            normalizedQuery.Length == 0
            || (name ?? string.Empty).ToLowerInvariant()
                .Contains(normalizedQuery, StringComparison.Ordinal);

        CommandResult CheckOf(string nodeId) => live.Validate(new Gather(nodeId));

        string StateOf(string nodeId)
        {
            CommandResult check = CheckOf(nodeId);
            if (check.IsSuccess)
            {
                return "ready";
            }

            return check.Error == CommandError.SeasonClosed ? "closed" : "cooldown";
        }

        var nodeIds = new string[total];
        var nodeNames = new string[total];
        var nodeValid = new bool[total];
        var handles = new int[total];
        var states = new string[total];
        int readyCount = 0;
        for (int i = 0; i < total; i++)
        {
            string id = nodes[i].Id;
            nodeIds[i] = id;
            nodeNames[i] = string.Empty;
            nodeValid[i] = false;
            handles[i] = -1;
            if (nodes.TryGet(id, out GatheringNodeDef? definition, out int handle)
                && definition is not null)
            {
                nodeValid[i] = true;
                nodeNames[i] = definition.Name ?? string.Empty;
                handles[i] = handle;
            }

            states[i] = StateOf(id);
            if (states[i] == "ready")
            {
                readyCount++;
            }
        }

        string expectedTitle = "采集 · 可采 " + readyCount + "/" + total;

        int NameMatchCount(string normalizedQuery)
        {
            int count = 0;
            for (int i = 0; i < total; i++)
            {
                if (nodeValid[i] && NameMatches(nodeNames[i], normalizedQuery))
                {
                    count++;
                }
            }

            return count;
        }

        int hudGatherEvents = 0;
        int hudNodeEvents = 0;
        int hudAllEvents = 0;
        int panelGatherEvents = 0;
        int panelDetailEvents = 0;
        int panelAllEvents = 0;
        int panelCloseEvents = 0;
        int panelNextStepEvents = 0;
        int gatheredEvents = 0;

        Hud.GatherRequestedEventHandler onHudGather = () => hudGatherEvents++;
        Hud.GatherNodeRequestedEventHandler onHudNode = _ => hudNodeEvents++;
        Hud.GatherAllRequestedEventHandler onHudAll = () => hudAllEvents++;
        GatherPanel? gatherPanelNode = _hud.GetNodeOrNull<GatherPanel>(panelPath);
        GatherPanel.GatherRequestedEventHandler onPanelGather = _ => panelGatherEvents++;
        GatherPanel.GatherDetailRequestedEventHandler onPanelDetail = _ => panelDetailEvents++;
        GatherPanel.GatherAllRequestedEventHandler onPanelAll = () => panelAllEvents++;
        GatherPanel.CloseRequestedEventHandler onPanelClose = () => panelCloseEvents++;
        GatherPanel.NextStepRequestedEventHandler onPanelNextStep = _ => panelNextStepEvents++;
        void OnGathered(int nodeHandle, int cropHandle, int units, long gold) => gatheredEvents++;

        _hud.GatherRequested += onHudGather;
        _hud.GatherNodeRequested += onHudNode;
        _hud.GatherAllRequested += onHudAll;
        if (gatherPanelNode is not null)
        {
            gatherPanelNode.GatherRequested += onPanelGather;
            gatherPanelNode.GatherDetailRequested += onPanelDetail;
            gatherPanelNode.GatherAllRequested += onPanelAll;
            gatherPanelNode.CloseRequested += onPanelClose;
            gatherPanelNode.NextStepRequested += onPanelNextStep;
        }

        _simHost.Gathered += OnGathered;

        _hud.OpenGathering();
        _hud.ClearGatherSearch();
        _hud.SetGatherFilter(string.Empty);
        SettleGatherPanelLayoutForSmoke();
        _hud.RefreshGathering();

        Control? panel = _hud.GetNodeOrNull<Control>(panelPath);
        Control? vbox = _hud.GetNodeOrNull<Control>(vboxPath);
        Control? header = _hud.GetNodeOrNull<Control>(headerPath);
        Control? filterRow = _hud.GetNodeOrNull<Control>(filterRowPath);
        Control? scroll = _hud.GetNodeOrNull<Control>(scrollPath);
        Control? rows = _hud.GetNodeOrNull<Control>(rowsPath);
        Label? title = _hud.GetNodeOrNull<Label>(titlePath);
        Control? searchRowNode = _hud.GetNodeOrNull<Control>(searchRowPath);
        LineEdit? searchEditNode =
            _hud.GetNodeOrNull<LineEdit>(searchRowPath + "/GatherSearchEdit");
        Button? searchClearNode =
            _hud.GetNodeOrNull<Button>(searchRowPath + "/GatherSearchClearButton");
        HBoxContainer? searchRow = _hud.GatherSearchRowNode;
        LineEdit? searchEdit = _hud.GatherSearchField;
        Button? searchClear = _hud.GatherSearchClearButton;

        long baselineGold = GoldOf(live);
        int baselineReadyCount = _hud.GatherReadyCount;
        bool baselineAllEnabled = _hud.GatherAllEnabled;
        string baselineAllLabel = _hud.GatherAllLabel;
        string baselineTitle = title?.Text ?? string.Empty;
        var baselineEnabled = new bool[total];
        var baselineText = new string[total];
        var baselineRemaining = new int[total];
        var baselineRegrow = new long[total];
        var baselineReady = new bool[total];
        for (int i = 0; i < total; i++)
        {
            baselineEnabled[i] = _hud.GatherEnabled(nodeIds[i]);
            baselineText[i] = _hud.GatherRowText(nodeIds[i]);
            baselineRemaining[i] = handles[i] >= 0
                ? live.Rules.Production.NodeRemaining(handles[i])
                : 0;
            baselineRegrow[i] = handles[i] >= 0
                ? live.Rules.Production.NodeTicksUntilRegrow(handles[i])
                : 0;
            baselineReady[i] = CheckOf(nodeIds[i]).IsSuccess;
        }

        bool NoCommandUnchanged()
        {
            if (hudGatherEvents != 0
                || hudNodeEvents != 0
                || hudAllEvents != 0
                || panelGatherEvents != 0
                || panelDetailEvents != 0
                || panelAllEvents != 0
                || panelCloseEvents != 0
                || panelNextStepEvents != 0
                || gatheredEvents != 0
                || GoldOf(live) != baselineGold
                || live.Content.GatheringNodes.Count != total
                || _hud.GatherRowCount != total
                || !_hud.GatherPanelOpen
                || _hud.GatherReadyCount != baselineReadyCount
                || _hud.GatherAllEnabled != baselineAllEnabled
                || _hud.GatherAllLabel != baselineAllLabel
                || title is null
                || title.Text != baselineTitle)
            {
                return false;
            }

            for (int i = 0; i < total; i++)
            {
                if ((handles[i] >= 0
                        && (live.Rules.Production.NodeRemaining(handles[i]) != baselineRemaining[i]
                            || live.Rules.Production.NodeTicksUntilRegrow(handles[i]) != baselineRegrow[i]))
                    || CheckOf(nodeIds[i]).IsSuccess != baselineReady[i]
                    || StateOf(nodeIds[i]) != states[i]
                    || _hud.GatherEnabled(nodeIds[i]) != baselineEnabled[i]
                    || _hud.GatherRowText(nodeIds[i]) != baselineText[i])
                {
                    return false;
                }
            }

            return true;
        }

        // field：搜索行挂在 HeaderRow 与 GatherFilterRow 之间；输入框 + 清除按钮几何；
        // 默认空搜索全量可见、无空态。
        bool defaultStateOk = _hud.GatherSearch == string.Empty
            && _hud.GatherSearchText == string.Empty
            && searchEdit is not null
            && searchEdit.Text == string.Empty
            && _hud.GatherSearchMatchCount == _hud.GatherRowCount
            && _hud.GatherVisibleRowCount == _hud.GatherRowCount
            && _hud.GatherRowCount == live.Content.GatheringNodes.Count
            && !_hud.GatherSearchEmpty
            && !_hud.GatherSearchEmptyVisible
            && !_hud.GatherFilterEmpty
            && !_hud.GatherFilterEmptyVisible;
        bool fieldOk = searchRow is not null
            && searchRow == searchRowNode
            && searchRowNode is HBoxContainer
            && searchRow == _hud.GatherSearchRowNode
            && vbox is not null
            && searchRow.GetParent() == vbox
            && searchEdit is not null
            && searchClear is not null
            && searchEditNode == searchEdit
            && searchClearNode == searchClear
            && _hud.GatherSearchField == searchEdit
            && _hud.GatherSearchClearButton == searchClear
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
            && filterRow is not null
            && scroll is not null
            && header.GetIndex() < searchRow.GetIndex()
            && searchRow.GetIndex() < filterRow.GetIndex()
            && filterRow.GetIndex() < scroll.GetIndex()
            && defaultStateOk;

        // 现场取一个能命中至少 1 条 Name 的 1–2 字子串作查询。
        string query = string.Empty;
        for (int i = 0; i < total && query.Length == 0; i++)
        {
            string name = (nodeNames[i] ?? string.Empty).Trim();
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
        int expectedHits = NameMatchCount(normalizedQuery);
        bool narrowOk = false;
        bool normalizeOk = false;
        bool combineOk = false;
        bool emptyOk = false;
        bool clearOk = false;
        var notes = new List<string>();

        if (query.Length > 0)
        {
            // narrow：只按 Name 匹配；行数不变；其余行隐藏但可用性照旧。
            _hud.SetGatherSearch(query);
            bool rowsMatch = true;
            for (int i = 0; i < total; i++)
            {
                bool expected = nodeValid[i] && NameMatches(nodeNames[i], normalizedQuery);
                rowsMatch &= _hud.GatherRowVisible(nodeIds[i]) == expected;
            }

            narrowOk = expectedHits > 0
                && _hud.GatherSearch == normalizedQuery
                && _hud.GatherSearchText == query
                && _hud.GatherSearchMatchCount == expectedHits
                && _hud.GatherVisibleRowCount == expectedHits
                && rowsMatch
                && _hud.GatherRowCount == total
                && !_hud.GatherSearchEmpty
                && !_hud.GatherSearchEmptyVisible
                && !_hud.GatherFilterEmpty
                && !_hud.GatherFilterEmptyVisible;
        }

        // normalize：两侧空白 + 大小写归一；纯空白不过滤；Id / 状态 / 按钮 / 金币文案不作匹配对象。
        string spacedUpper = "  " + query.ToUpperInvariant() + "  ";
        _hud.SetGatherSearch(spacedUpper);
        bool spacedUpperOk = query.Length > 0
            && _hud.GatherSearch == normalizedQuery
            && _hud.GatherSearchText == spacedUpper
            && _hud.GatherSearchMatchCount == expectedHits
            && _hud.GatherVisibleRowCount == expectedHits;
        _hud.SetGatherSearch("   ");
        bool blankOk = _hud.GatherSearch == string.Empty
            && _hud.GatherVisibleRowCount == _hud.GatherRowCount
            && !_hud.GatherSearchEmpty;

        bool idProbeOk = true;
        string probeId = string.Empty;
        for (int i = 0; i < total && probeId.Length == 0; i++)
        {
            string candidateId = nodeIds[i];
            string normalizedId = Normalize(candidateId);
            if (normalizedId.Length > 0 && NameMatchCount(normalizedId) == 0)
            {
                probeId = candidateId;
            }
        }

        if (probeId.Length > 0)
        {
            _hud.SetGatherSearch(probeId);
            idProbeOk = _hud.GatherSearch == Normalize(probeId)
                && _hud.GatherSearchMatchCount == 0
                && _hud.GatherVisibleRowCount == 0
                && _hud.GatherSearchEmpty == (total > 0)
                && _hud.GatherSearchEmptyVisible == (total > 0);
        }
        else
        {
            notes.Add("id skipped (every id appears in a gathering node name)");
        }

        bool noMatchTextOk = true;
        string[] noMatchSamples = { "可采", "冷却", "季节关闭", "tick", "详情", "采集", "金币" };
        for (int i = 0; i < noMatchSamples.Length; i++)
        {
            string sample = noMatchSamples[i];
            string normalizedSample = Normalize(sample);
            if (NameMatchCount(normalizedSample) > 0)
            {
                notes.Add(sample + " skipped (appears in a gathering node name)");
                continue;
            }

            _hud.SetGatherSearch(sample);
            noMatchTextOk &= _hud.GatherSearch == normalizedSample
                && _hud.GatherSearchMatchCount == 0
                && _hud.GatherVisibleRowCount == 0
                && _hud.GatherSearchEmpty == (total > 0)
                && _hud.GatherSearchEmptyVisible == (total > 0);
        }

        _hud.ClearGatherSearch();
        normalizeOk = query.Length > 0
            && spacedUpperOk
            && blankOk
            && idProbeOk
            && noMatchTextOk
            && _hud.GatherSearch == string.Empty
            && _hud.GatherSearchText == string.Empty
            && _hud.GatherVisibleRowCount == _hud.GatherRowCount
            && !_hud.GatherSearchEmpty;

        // combine：名称命中 ∩ 状态筛选；筛选空态在搜索无命中时让位，搜索有命中但被筛选挡掉时接管。
        _hud.ClearGatherSearch();
        _hud.SetGatherFilter(string.Empty);
        int pairA = -1;
        int pairB = -1;
        string pairQuery = string.Empty;
        for (int a = 0; a < total && pairA < 0; a++)
        {
            if (!nodeValid[a] || string.IsNullOrWhiteSpace(nodeNames[a]))
            {
                continue;
            }

            string trimmedName = nodeNames[a].Trim();
            string[] candidates =
            {
                trimmedName,
                trimmedName.Length >= 2 ? trimmedName.Substring(0, 2) : trimmedName,
                trimmedName.Substring(0, 1),
            };
            for (int b = 0; b < total && pairA < 0; b++)
            {
                if (a == b || states[a] == states[b])
                {
                    continue;
                }

                for (int c = 0; c < candidates.Length; c++)
                {
                    string normalizedCandidate = Normalize(candidates[c]);
                    if (normalizedCandidate.Length == 0
                        || !NameMatches(nodeNames[a], normalizedCandidate))
                    {
                        continue;
                    }

                    bool hitsFilteredState = false;
                    for (int k = 0; k < total; k++)
                    {
                        if (nodeValid[k]
                            && NameMatches(nodeNames[k], normalizedCandidate)
                            && states[k] == states[b])
                        {
                            hitsFilteredState = true;
                            break;
                        }
                    }

                    if (!hitsFilteredState)
                    {
                        pairA = a;
                        pairB = b;
                        pairQuery = candidates[c];
                        break;
                    }
                }
            }
        }

        if (pairA >= 0)
        {
            string normalizedPairQuery = Normalize(pairQuery);
            int expectedPairHits = NameMatchCount(normalizedPairQuery);
            _hud.SetGatherSearch(pairQuery);
            _hud.SetGatherFilter(states[pairB]);
            combineOk = _hud.GatherSearch == normalizedPairQuery
                && _hud.GatherFilter == states[pairB]
                && _hud.GatherSearchMatchCount >= 1
                && _hud.GatherSearchMatchCount == expectedPairHits
                && _hud.GatherVisibleRowCount == 0
                && _hud.GatherRowVisible(nodeIds[pairA]) == false
                && _hud.GatherRowCount == total
                && _hud.GatherFilterEmpty
                && _hud.GatherFilterEmptyVisible
                && _hud.GatherFilterEmptyText == "这一类还没有采集点"
                && _hud.GatherFilterEmptyActionText == "看全部"
                && !_hud.GatherSearchEmpty
                && !_hud.GatherSearchEmptyVisible;
            _hud.PressGatherFilterEmptyAction();
            combineOk &= _hud.GatherFilter == string.Empty
                && _hud.GatherFilterPressedAt(0)
                && _hud.GatherSearch == normalizedPairQuery
                && _hud.GatherVisibleRowCount == _hud.GatherSearchMatchCount
                && !_hud.GatherFilterEmpty
                && !_hud.GatherFilterEmptyVisible
                && !_hud.GatherSearchEmpty;
        }
        else
        {
            _hud.ClearGatherSearch();
            _hud.SetGatherFilter(string.Empty);
            combineOk = !_hud.GatherSearchEmpty
                && _hud.GatherFilter == string.Empty
                && _hud.GatherFilterPressedAt(0);
            notes.Add("combine=none skipped combine/filterEmpty");
        }

        _hud.SetGatherFilter(string.Empty);

        // empty：无命中显示搜索空态；节点挂 GatherPanel 自身，不进 GatherScroll / GatherRows；
        // 筛选空态隐藏；行数 / 标题 / 全部采集按钮 / 隐藏行可用性与文案仍按全表口径。
        _hud.SetGatherSearch("__none__");
        Control? searchEmptyNode = _hud.GetNodeOrNull<Control>(searchEmptyPath);
        bool hiddenRowsOk = true;
        for (int i = 0; i < total; i++)
        {
            hiddenRowsOk &= !_hud.GatherRowVisible(nodeIds[i])
                && _hud.GatherEnabled(nodeIds[i]) == baselineEnabled[i]
                && _hud.GatherRowText(nodeIds[i]) == baselineText[i];
        }

        emptyOk = NameMatchCount("__none__") == 0
            && _hud.GatherSearch == "__none__"
            && _hud.GatherVisibleRowCount == 0
            && _hud.GatherSearchMatchCount == 0
            && _hud.GatherSearchEmpty
            && _hud.GatherSearchEmptyVisible
            && _hud.GatherSearchEmptyText == "没有匹配的条目"
            && _hud.GatherSearchEmptyActionText == "清除搜索"
            && _hud.GatherSearchEmptyActionNode is not null
            && searchEmptyNode is EmptyState
            && panel is not null
            && searchEmptyNode.GetParent() == panel
            && searchEmptyNode.Visible
            && searchEmptyNode.IsVisibleInTree()
            && rows is not null
            && rows.GetNodeOrNull("EmptyStateSearch") is null
            && scroll is not null
            && scroll.GetNodeOrNull("EmptyStateSearch") is null
            && _hud.GatherRowCount == live.Content.GatheringNodes.Count
            && !_hud.GatherFilterEmpty
            && !_hud.GatherFilterEmptyVisible
            && _hud.GatherAllEnabled == baselineAllEnabled
            && _hud.GatherReadyCount == baselineReadyCount
            && _hud.GatherAllLabel == baselineAllLabel
            && title is not null
            && title.Text == expectedTitle
            && hiddenRowsOk;

        // clear：搜索空态下走清除按钮真实 Pressed 信号还原；SetSearch + ClearSearch 同样还原。
        _hud.PressGatherSearchClear();
        bool pressClearOk = _hud.GatherSearchField.Text == string.Empty
            && _hud.GatherSearchText == string.Empty
            && _hud.GatherSearch == string.Empty
            && _hud.GatherVisibleRowCount == _hud.GatherRowCount
            && _hud.GatherSearchMatchCount == _hud.GatherRowCount
            && !_hud.GatherSearchEmpty
            && !_hud.GatherSearchEmptyVisible;
        _hud.SetGatherSearch(query);
        _hud.ClearGatherSearch();
        bool apiClearOk = _hud.GatherSearch == string.Empty
            && _hud.GatherSearchText == string.Empty
            && _hud.GatherVisibleRowCount == _hud.GatherRowCount
            && _hud.GatherSearchMatchCount == _hud.GatherRowCount
            && !_hud.GatherSearchEmpty
            && !_hud.GatherSearchEmptyVisible;
        clearOk = pressClearOk && apiClearOk;

        bool noCommandOk = NoCommandUnchanged();

        // restore：清搜索 + 复位筛选 + 刷新并收面板。
        _hud.ClearGatherSearch();
        _hud.SetGatherFilter(string.Empty);
        _hud.RefreshGathering();
        bool restoreOk = _hud.GatherSearch == string.Empty
            && _hud.GatherSearchText == string.Empty
            && _hud.GatherSearchMatchCount == _hud.GatherRowCount
            && _hud.GatherVisibleRowCount == _hud.GatherRowCount
            && _hud.GatherRowCount == total
            && !_hud.GatherSearchEmpty
            && !_hud.GatherSearchEmptyVisible
            && !_hud.GatherFilterEmpty
            && !_hud.GatherFilterEmptyVisible
            && _hud.GatherFilterPressedAt(0)
            && title is not null
            && title.Text == expectedTitle;
        noCommandOk &= NoCommandUnchanged();
        _hud.CloseGathering();
        restoreOk &= !_hud.GatherPanelOpen;

        _simHost.Gathered -= OnGathered;
        _hud.GatherRequested -= onHudGather;
        _hud.GatherNodeRequested -= onHudNode;
        _hud.GatherAllRequested -= onHudAll;
        if (gatherPanelNode is not null)
        {
            gatherPanelNode.GatherRequested -= onPanelGather;
            gatherPanelNode.GatherDetailRequested -= onPanelDetail;
            gatherPanelNode.GatherAllRequested -= onPanelAll;
            gatherPanelNode.CloseRequested -= onPanelClose;
            gatherPanelNode.NextStepRequested -= onPanelNextStep;
        }

        bool ok = fieldOk
            && narrowOk
            && normalizeOk
            && combineOk
            && emptyOk
            && clearOk
            && noCommandOk
            && restoreOk;
        report = "gatherSearch: field=" + fieldOk
            + " narrow=" + narrowOk
            + " normalize=" + normalizeOk
            + " combine=" + combineOk
            + " empty=" + emptyOk
            + " clear=" + clearOk
            + " noCommand=" + noCommandOk
            + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        for (int i = 0; i < notes.Count; i++)
        {
            report += "gatherSearchNote: " + notes[i] + "\n";
        }

        return ok;
    }
}
