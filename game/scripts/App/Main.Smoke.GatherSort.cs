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
    /// 第 114 项 smoke：采集面板排序切换（默认 / 名称 / 金币↑ / 金币↓）。
    /// 期望顺序全部从现场 live.Content.GatheringNodes 的 Id / Name / GatherGold 与内容表原索引
    /// 逐条现算，不写死条数、名称或顺序；排序只改 _rowBox 子节点顺序，与名称搜索 / 状态筛选叠加；
    /// 整段零命令、不触发 GatherRequested / GatherDetailRequested / GatherAllRequested /
    /// CloseRequested / NextStepRequested 与 _simHost.Gathered，不改金币 / 采集点剩余次数 /
    /// 再生 tick / 可采数 / 行文案 / 可用性 / 标题。
    /// </summary>
    private bool RunGatherSortSmoke(ISimulation live, out string report)
    {
        const string panelPath = "SafeMargin/VBox/InfoSlot/GatherPanel";
        const string vboxPath = panelPath + "/GatherVBox";
        const string headerPath = vboxPath + "/HeaderRow";
        const string searchRowPath = vboxPath + "/GatherSearchRow";
        const string filterRowPath = vboxPath + "/GatherFilterRow";
        const string scrollPath = vboxPath + "/GatherScroll";
        const string rowsPath = scrollPath + "/GatherRows";
        const string titlePath = headerPath + "/GatherTitle";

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
        var nodeGolds = new long[total];
        var handles = new int[total];
        var nodeValid = new bool[total];
        var states = new string[total];
        for (int i = 0; i < total; i++)
        {
            string id = nodes[i].Id;
            nodeIds[i] = id;
            nodeNames[i] = string.Empty;
            nodeGolds[i] = 0;
            handles[i] = -1;
            nodeValid[i] = false;
            if (nodes.TryGet(id, out GatheringNodeDef? definition, out int handle)
                && definition is not null)
            {
                nodeValid[i] = true;
                handles[i] = handle;
                nodeNames[i] = definition.Name ?? string.Empty;
                nodeGolds[i] = definition.GatherGold;
            }

            states[i] = StateOf(id);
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
                nodeNames[a].ToLowerInvariant(),
                nodeNames[b].ToLowerInvariant());
            if (primary != 0)
            {
                return primary;
            }

            int exact = string.CompareOrdinal(nodeNames[a], nodeNames[b]);
            return exact != 0 ? exact : a.CompareTo(b);
        });
        int[] goldAscOrder = BuildOrder((a, b) =>
        {
            int primary = nodeGolds[a].CompareTo(nodeGolds[b]);
            return primary != 0 ? primary : a.CompareTo(b);
        });
        int[] goldDescOrder = BuildOrder((a, b) =>
        {
            int primary = nodeGolds[b].CompareTo(nodeGolds[a]);
            return primary != 0 ? primary : a.CompareTo(b);
        });

        bool NameHit(int i, string normalizedQuery) =>
            nodeValid[i] && NameMatches(nodeNames[i], normalizedQuery);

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

        bool FilterOk(int i, string key) =>
            key.Length == 0 || states[i] == key;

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
        _hud.SetGatherSort(string.Empty);
        _hud.RefreshGathering();
        SettleGatherPanelLayoutForSmoke();
        _hud.RefreshGathering();

        Control? panel = _hud.GetNodeOrNull<Control>(panelPath);
        Control? vbox = _hud.GetNodeOrNull<Control>(vboxPath);
        Control? header = _hud.GetNodeOrNull<Control>(headerPath);
        Control? searchRowNode = _hud.GetNodeOrNull<Control>(searchRowPath);
        Control? filterRowNode = _hud.GetNodeOrNull<Control>(filterRowPath);
        Control? rows = _hud.GetNodeOrNull<Control>(rowsPath);
        Label? title = _hud.GetNodeOrNull<Label>(titlePath);

        long baselineGold = GoldOf(live);
        int baselineNodeCount = live.Content.GatheringNodes.Count;
        int baselineReadyCount = _hud.GatherReadyCount;
        bool baselineAllEnabled = _hud.GatherAllEnabled;
        string baselineAllLabel = _hud.GatherAllLabel;
        string baselineTitle = title?.Text ?? string.Empty;
        string baselineSearchEmptyText = _hud.GatherSearchEmptyText;
        string baselineFilterEmptyText = _hud.GatherFilterEmptyText;
        var baselineEnabled = new bool[total];
        var baselineText = new string[total];
        var baselineRemaining = new int[total];
        var baselineRegrow = new long[total];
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
        }

        bool RowsUnchangedBaseline()
        {
            for (int i = 0; i < total; i++)
            {
                if (_hud.GatherEnabled(nodeIds[i]) != baselineEnabled[i]
                    || _hud.GatherRowText(nodeIds[i]) != baselineText[i])
                {
                    return false;
                }
            }

            return true;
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
                || live.Content.GatheringNodes.Count != baselineNodeCount
                || _hud.GatherRowCount != total
                || _hud.GatherReadyCount != baselineReadyCount
                || _hud.GatherAllEnabled != baselineAllEnabled
                || _hud.GatherAllLabel != baselineAllLabel
                || title is null
                || title.Text != baselineTitle
                || _hud.GatherSearchEmptyText != baselineSearchEmptyText
                || _hud.GatherFilterEmptyText != baselineFilterEmptyText)
            {
                return false;
            }

            for (int i = 0; i < total; i++)
            {
                if ((handles[i] >= 0
                        && (live.Rules.Production.NodeRemaining(handles[i]) != baselineRemaining[i]
                            || live.Rules.Production.NodeTicksUntilRegrow(handles[i]) != baselineRegrow[i]))
                    || _hud.GatherEnabled(nodeIds[i]) != baselineEnabled[i]
                    || _hud.GatherRowText(nodeIds[i]) != baselineText[i])
                {
                    return false;
                }
            }

            return true;
        }

        bool OrderOk(int[] expected)
        {
            if (total == 0)
            {
                return true;
            }

            if (_hud.GatherRowCount != total)
            {
                return false;
            }

            for (int pos = 0; pos < total; pos++)
            {
                if (_hud.GatherRowIdAt(pos) != nodeIds[expected[pos]])
                {
                    return false;
                }
            }

            return _hud.GatherRowIdAt(total) == string.Empty
                && _hud.GatherRowIdAt(-1) == string.Empty
                && _hud.GatherRowIdAt(total + 5) == string.Empty;
        }

        bool LabelIs(string expected) =>
            _hud.GatherSortLabel == expected
            && _hud.GatherSortButtonNode is not null
            && _hud.GatherSortButtonNode.Text == expected;

        bool noCommandOk = NoCommandUnchanged();

        // field：排序按钮运行期挂在 GatherFilterRow 行尾（4 个状态 tab 之后），170×56 TouchTarget、
        // 默认文案「排序：默认」、非 ToggleMode / 无 ButtonGroup；HeaderRow 按钮仍 2 个、
        // GatherSearchRow 仍 2 子节点、GatherVBox 子序不变；默认行序 = 内容表原序。
        Button sortButton = _hud.GatherSortButtonNode;
        Rect2 sortRect = sortButton is not null ? sortButton.GetGlobalRect() : default;
        int headerButtons = 0;
        if (header is not null)
        {
            foreach (Node child in header.GetChildren())
            {
                if (child is Button)
                {
                    headerButtons++;
                }
            }
        }

        bool panelOrderOk = vbox is not null
            && header is not null
            && searchRowNode is not null
            && filterRowNode is not null
            && rows is not null
            && header.GetParent() == vbox
            && searchRowNode.GetParent() == vbox
            && filterRowNode.GetParent() == vbox
            && header.GetIndex() < searchRowNode.GetIndex()
            && searchRowNode.GetIndex() < filterRowNode.GetIndex()
            && filterRowNode.GetIndex() < rows.GetParent()!.GetIndex()
            && searchRowNode.GetChildCount() == 2
            && searchRowNode.GetChild(0) == _hud.GatherSearchField
            && searchRowNode.GetChild(1) == _hud.GatherSearchClearButton;

        bool filterRowOrderOk = filterRowNode is not null
            && filterRowNode == _hud.GatherFilterRowNode
            && filterRowNode.GetChildCount() == 4 + 1
            && filterRowNode.GetChild(4) == sortButton;
        for (int i = 0; i < 4; i++)
        {
            filterRowOrderOk &= filterRowNode is not null
                && filterRowNode.GetChild(i) == _hud.GatherFilterButton(i);
        }

        bool fieldOk = _hud.GatherSort == string.Empty
            && LabelIs("排序：默认")
            && sortButton is TouchTarget sortTarget
            && sortButton == _hud.GatherSortButtonNode
            && sortButton.Name == "GatherSortButton"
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
            && filterRowOrderOk
            && panelOrderOk
            && headerButtons == 2
            && _hud.GatherFilterTabs == 4
            && _hud.GatherFilter == string.Empty
            && _hud.GatherFilterPressedAt(0)
            && OrderOk(defaultOrder)
            && _hud.GatherRowCount == total
            && _hud.GatherVisibleRowCount == total
            && _hud.GatherReadyCount == baselineReadyCount
            && _hud.GatherAllEnabled == baselineAllEnabled
            && _hud.GatherAllLabel == baselineAllLabel
            && RowsUnchangedBaseline();

        // label：四档文案 + 归一（大小写 / 空白 / 非法值 / null 一律回到默认）。
        bool labelOk = true;
        _hud.SetGatherSort("name");
        labelOk &= _hud.GatherSort == "name" && LabelIs("排序：名称");
        _hud.SetGatherSort("goldAsc");
        labelOk &= _hud.GatherSort == "goldAsc" && LabelIs("排序：金币↑");
        _hud.SetGatherSort("goldDesc");
        labelOk &= _hud.GatherSort == "goldDesc" && LabelIs("排序：金币↓");
        _hud.SetGatherSort(string.Empty);
        labelOk &= _hud.GatherSort == string.Empty && LabelIs("排序：默认");
        _hud.SetGatherSort("NAME");
        labelOk &= _hud.GatherSort == "name" && LabelIs("排序：名称");
        _hud.SetGatherSort(" GoldAsc ");
        labelOk &= _hud.GatherSort == "goldAsc" && LabelIs("排序：金币↑");
        _hud.SetGatherSort("GOLDDESC");
        labelOk &= _hud.GatherSort == "goldDesc" && LabelIs("排序：金币↓");
        _hud.SetGatherSort("GOLDESC");
        labelOk &= _hud.GatherSort == string.Empty && LabelIs("排序：默认");
        _hud.SetGatherSort("gold");
        labelOk &= _hud.GatherSort == string.Empty && LabelIs("排序：默认");
        _hud.SetGatherSort("ready");
        labelOk &= _hud.GatherSort == string.Empty && LabelIs("排序：默认");
        _hud.SetGatherSort("cost");
        labelOk &= _hud.GatherSort == string.Empty && LabelIs("排序：默认");
        _hud.SetGatherSort("  ");
        labelOk &= _hud.GatherSort == string.Empty && LabelIs("排序：默认");
        _hud.SetGatherSort(null);
        labelOk &= _hud.GatherSort == string.Empty && LabelIs("排序：默认");

        // cycle：真实 Pressed 信号链走一圈，再用 CycleGatherSort 转发走一圈；
        // 每步断言档位 / 文案 / 视觉顺序。
        bool cycleOk = true;
        _hud.SetGatherSort(string.Empty);
        cycleOk &= _hud.GatherSort == string.Empty;
        _hud.GatherSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.GatherSort == "name" && LabelIs("排序：名称")
            && OrderOk(nameOrder);
        _hud.GatherSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.GatherSort == "goldAsc" && LabelIs("排序：金币↑")
            && OrderOk(goldAscOrder);
        _hud.GatherSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.GatherSort == "goldDesc" && LabelIs("排序：金币↓")
            && OrderOk(goldDescOrder);
        _hud.GatherSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.GatherSort == string.Empty && LabelIs("排序：默认")
            && OrderOk(defaultOrder);
        _hud.CycleGatherSort();
        cycleOk &= _hud.GatherSort == "name" && LabelIs("排序：名称")
            && OrderOk(nameOrder);
        _hud.CycleGatherSort();
        cycleOk &= _hud.GatherSort == "goldAsc" && LabelIs("排序：金币↑")
            && OrderOk(goldAscOrder);
        _hud.CycleGatherSort();
        cycleOk &= _hud.GatherSort == "goldDesc" && LabelIs("排序：金币↓")
            && OrderOk(goldDescOrder);
        _hud.CycleGatherSort();
        cycleOk &= _hud.GatherSort == string.Empty && LabelIs("排序：默认")
            && OrderOk(defaultOrder);

        // order：四档逐档断言视觉顺序、幂等重复、RefreshGathering 后再收口；
        // 全程行数 / 可见数 / 逐条文案与可用性不变。
        bool orderOk = true;
        string[] sortKeys = { string.Empty, "name", "goldAsc", "goldDesc" };
        string[] sortLabels = { "排序：默认", "排序：名称", "排序：金币↑", "排序：金币↓" };
        int[][] sortOrders = { defaultOrder, nameOrder, goldAscOrder, goldDescOrder };
        for (int k = 0; k < sortKeys.Length; k++)
        {
            _hud.SetGatherSort(sortKeys[k]);
            orderOk &= _hud.GatherSort == sortKeys[k]
                && LabelIs(sortLabels[k])
                && OrderOk(sortOrders[k])
                && _hud.GatherRowCount == total
                && _hud.GatherVisibleRowCount == total
                && !_hud.GatherSearchEmptyVisible
                && !_hud.GatherFilterEmptyVisible
                && RowsUnchangedBaseline()
                && _hud.GatherReadyCount == baselineReadyCount
                && _hud.GatherAllEnabled == baselineAllEnabled
                && (title?.Text ?? string.Empty) == baselineTitle;

            _hud.SetGatherSort(sortKeys[k]);
            orderOk &= _hud.GatherSort == sortKeys[k] && OrderOk(sortOrders[k]);
            _hud.RefreshGathering();
            orderOk &= _hud.GatherSort == sortKeys[k] && OrderOk(sortOrders[k]);
        }

        // compose：排序与名称搜索 / 状态筛选叠加；可见行相对顺序必须等于对应 order 过滤后的序列。
        string query = string.Empty;
        for (int i = 0; i < total && query.Length == 0; i++)
        {
            string norm = nodeNames[i].ToLowerInvariant().Trim();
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
            string normalizedQuery = Normalize(query);
            _hud.SetGatherSearch(query);
            string[] composeFilters = { string.Empty, "ready", "cooldown", "closed" };
            string[] composeSorts = { string.Empty, "name", "goldAsc", "goldDesc" };
            int[][] composeOrders = { defaultOrder, nameOrder, goldAscOrder, goldDescOrder };
            int expectedMatchCount = NameMatchCount(normalizedQuery);
            for (int f = 0; f < composeFilters.Length; f++)
            {
                for (int s = 0; s < composeSorts.Length; s++)
                {
                    _hud.SetGatherFilter(composeFilters[f]);
                    _hud.SetGatherSort(composeSorts[s]);
                    int expectedVisible = 0;
                    bool rowsOk = true;
                    for (int i = 0; i < total; i++)
                    {
                        bool visible = NameHit(i, normalizedQuery)
                            && FilterOk(i, composeFilters[f]);
                        if (visible)
                        {
                            expectedVisible++;
                        }

                        rowsOk &= _hud.GatherRowVisible(nodeIds[i]) == visible;
                    }

                    var visibleIds = new List<string>();
                    for (int pos = 0; pos < total; pos++)
                    {
                        string id = _hud.GatherRowIdAt(pos);
                        if (id.Length > 0 && _hud.GatherRowVisible(id))
                        {
                            visibleIds.Add(id);
                        }
                    }

                    var expectedIds = new List<string>();
                    for (int pos = 0; pos < total; pos++)
                    {
                        int idx = composeOrders[s][pos];
                        if (NameHit(idx, normalizedQuery) && FilterOk(idx, composeFilters[f]))
                        {
                            expectedIds.Add(nodeIds[idx]);
                        }
                    }

                    composeOk &= _hud.GatherSearchMatchCount == expectedMatchCount
                        && _hud.GatherSearch == normalizedQuery
                        && _hud.GatherSort == composeSorts[s]
                        && _hud.GatherFilter == composeFilters[f]
                        && _hud.GatherVisibleRowCount == expectedVisible
                        && _hud.GatherRowCount == total
                        && rowsOk
                        && string.Join(",", visibleIds) == string.Join(",", expectedIds);
                }
            }

            _hud.ClearGatherSearch();
            _hud.SetGatherFilter(string.Empty);
            _hud.SetGatherSort(string.Empty);
        }

        noCommandOk &= NoCommandUnchanged();

        // restore：关面板再开保持当前档；Refresh 不丢档；Cycle 走一档；
        // 最后回默认并确认可见数与关闭态。
        bool restoreOk = true;
        _hud.SetGatherSort("goldDesc");
        _hud.CloseGathering();
        _hud.OpenGathering();
        restoreOk &= _hud.GatherSort == "goldDesc"
            && LabelIs("排序：金币↓")
            && OrderOk(goldDescOrder);
        _hud.SetGatherSort("name");
        _hud.RefreshGathering();
        restoreOk &= _hud.GatherSort == "name"
            && LabelIs("排序：名称")
            && OrderOk(nameOrder);
        _hud.CycleGatherSort();
        restoreOk &= _hud.GatherSort == "goldAsc"
            && LabelIs("排序：金币↑")
            && OrderOk(goldAscOrder);
        _hud.SetGatherSort(string.Empty);
        restoreOk &= _hud.GatherSort == string.Empty
            && LabelIs("排序：默认")
            && OrderOk(defaultOrder)
            && _hud.GatherVisibleRowCount == total;
        _hud.CloseGathering();
        restoreOk &= !_hud.GatherPanelOpen;

        noCommandOk &= NoCommandUnchanged();

        _hud.ClearGatherSearch();
        _hud.SetGatherFilter(string.Empty);
        _hud.SetGatherSort(string.Empty);
        _hud.RefreshGathering();
        _hud.CloseGathering();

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
            && labelOk
            && cycleOk
            && orderOk
            && composeOk
            && noCommandOk
            && restoreOk;
        report = "gatherSort: field=" + fieldOk
            + " label=" + labelOk
            + " cycle=" + cycleOk
            + " order=" + orderOk
            + " compose=" + composeOk
            + " noCommand=" + noCommandOk
            + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        if (total == 0)
        {
            report += "gatherSortNote: total=0 order skipped\n";
        }

        if (composeSkipped)
        {
            report += "gatherSortNote: compose skipped (no distinguishable query)\n";
        }

        return ok;
    }
}
