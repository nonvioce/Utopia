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
    /// 第 119 项 smoke：评鉴面板名称搜索框（按 ContestDef.Name 归一化子串匹配 / 搜索空态 /
    /// 清除 / 与第 118 项排序叠加 / 零命令副作用）。期望值全部从现场
    /// live.Content.Contests 的 Id / Name / PrizeGold 与 live.Rules.Contests 只读状态逐条
    /// 现算，不写死条数与名称；整段零命令、不发评鉴 / 面板 / 模拟事件信号，不改金币、
    /// 报名与评鉴状态、行文案与按钮可用性、标题与金币标签。
    /// </summary>
    private bool RunContestSearchSmoke(ISimulation live, out string report)
    {
        const string panelPath = "SafeMargin/VBox/InfoSlot/ContestPanel";
        const string vboxPath = panelPath + "/ContestVBox";
        const string headerPath = vboxPath + "/HeaderRow";
        const string titlePath = headerPath + "/ContestTitle";
        const string goldPath = headerPath + "/ContestGoldLabel";
        const string scrollPath = vboxPath + "/ContestScroll";
        const string rowsPath = scrollPath + "/ContestRows";
        const string listPath = rowsPath + "/ContestList";
        const string searchRowPath = vboxPath + "/ContestSearchRow";
        const string searchEmptyPath = panelPath + "/EmptyStateSearch";

        IContentTable<ContestDef> contests = live.Content.Contests;
        int total = contests.Count;

        var contestIds = new string[total];
        var contestNames = new string[total];
        var contestRewards = new long[total];
        var valid = new bool[total];
        var handles = new int[total];
        for (int i = 0; i < total; i++)
        {
            string id = contests[i].Id;
            contestIds[i] = id;
            contestNames[i] = string.Empty;
            contestRewards[i] = 0;
            handles[i] = -1;
            if (contests.TryGet(id, out ContestDef? definition, out int handle)
                && definition is not null)
            {
                valid[i] = true;
                contestNames[i] = definition.Name ?? string.Empty;
                contestRewards[i] = definition.PrizeGold;
                handles[i] = handle;
            }
        }

        string Normalize(string? text) =>
            (text ?? string.Empty).Trim().ToLowerInvariant();

        bool[] ExpectedHits(string? query)
        {
            string normalized = Normalize(query);
            var hits = new bool[total];
            for (int i = 0; i < total; i++)
            {
                hits[i] = normalized.Length == 0
                    || contestNames[i].ToLowerInvariant()
                        .Contains(normalized, StringComparison.Ordinal);
            }

            return hits;
        }

        int HitCount(string? query)
        {
            bool[] hits = ExpectedHits(query);
            int count = 0;
            for (int i = 0; i < total; i++)
            {
                if (hits[i])
                {
                    count++;
                }
            }

            return count;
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
                contestNames[a].ToLowerInvariant(),
                contestNames[b].ToLowerInvariant());
            if (primary != 0)
            {
                return primary;
            }

            int exact = string.CompareOrdinal(contestNames[a], contestNames[b]);
            return exact != 0 ? exact : a.CompareTo(b);
        });
        int[] rewardAscOrder = BuildOrder((a, b) =>
        {
            int primary = contestRewards[a].CompareTo(contestRewards[b]);
            return primary != 0 ? primary : a.CompareTo(b);
        });
        int[] rewardDescOrder = BuildOrder((a, b) =>
        {
            int primary = contestRewards[b].CompareTo(contestRewards[a]);
            return primary != 0 ? primary : a.CompareTo(b);
        });

        int hudContestsEvents = 0;
        int hudEnterEvents = 0;
        int hudSubmitEvents = 0;
        int panelEnterEvents = 0;
        int panelSubmitEvents = 0;
        int panelCloseEvents = 0;
        int panelDetailEvents = 0;
        int panelNextStepEvents = 0;
        int simEnteredEvents = 0;
        int simJudgedEvents = 0;

        Hud.ContestsRequestedEventHandler onHudContests = () => hudContestsEvents++;
        Hud.EnterContestRequestedEventHandler onHudEnter = _ => hudEnterEvents++;
        Hud.SubmitContestRequestedEventHandler onHudSubmit = _ => hudSubmitEvents++;
        ContestPanel? contestPanelNode = _hud.GetNodeOrNull<ContestPanel>(panelPath);
        ContestPanel.EnterRequestedEventHandler onPanelEnter = _ => panelEnterEvents++;
        ContestPanel.SubmitRequestedEventHandler onPanelSubmit = _ => panelSubmitEvents++;
        ContestPanel.CloseRequestedEventHandler onPanelClose = () => panelCloseEvents++;
        ContestPanel.ContestDetailRequestedEventHandler onPanelDetail = _ => panelDetailEvents++;
        ContestPanel.NextStepRequestedEventHandler onPanelNextStep = _ => panelNextStepEvents++;
        void OnContestEntered(int contestHandle, long fee) => simEnteredEvents++;
        void OnContestJudged(
            int contestHandle,
            int score,
            int quality,
            int rank,
            long prizeGold,
            int rivalCount,
            bool won) => simJudgedEvents++;

        _hud.ContestsRequested += onHudContests;
        _hud.EnterContestRequested += onHudEnter;
        _hud.SubmitContestRequested += onHudSubmit;
        if (contestPanelNode is not null)
        {
            contestPanelNode.EnterRequested += onPanelEnter;
            contestPanelNode.SubmitRequested += onPanelSubmit;
            contestPanelNode.CloseRequested += onPanelClose;
            contestPanelNode.ContestDetailRequested += onPanelDetail;
            contestPanelNode.NextStepRequested += onPanelNextStep;
        }

        _simHost.ContestEntered += OnContestEntered;
        _simHost.ContestJudged += OnContestJudged;

        _hud.OpenContests();
        _hud.ClearContestSearch();
        _hud.SetContestSort(string.Empty);
        _hud.RefreshContests();
        SettleContestSearchLayoutForSmoke();
        _hud.RefreshContests();

        Control? panel = _hud.GetNodeOrNull<Control>(panelPath);
        Control? vbox = _hud.GetNodeOrNull<Control>(vboxPath);
        Control? header = _hud.GetNodeOrNull<Control>(headerPath);
        Control? scroll = _hud.GetNodeOrNull<Control>(scrollPath);
        Control? rows = _hud.GetNodeOrNull<Control>(rowsPath);
        Control? contestList = _hud.GetNodeOrNull<Control>(listPath);
        Label? title = _hud.GetNodeOrNull<Label>(titlePath);
        Label? goldLabel = _hud.GetNodeOrNull<Label>(goldPath);
        Control? searchRowNode = _hud.GetNodeOrNull<Control>(searchRowPath);
        HBoxContainer? searchRow = _hud.ContestSearchRowNode;
        LineEdit? searchEdit = _hud.ContestSearchFieldNode;
        Button? searchClear = _hud.ContestSearchClearButtonNode;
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

        var baselineRowText = new string[total];
        var baselineEnterEnabled = new bool[total];
        var baselineSubmitEnabled = new bool[total];
        var baselineOpen = new bool[total];
        var baselineEntered = new bool[total];
        var baselineJudged = new bool[total];
        var baselineValidateEnterOk = new bool[total];
        var baselineValidateEnterError = new CommandError[total];
        var baselineValidateSubmitOk = new bool[total];
        var baselineValidateSubmitError = new CommandError[total];
        for (int i = 0; i < total; i++)
        {
            baselineRowText[i] = _hud.ContestRowText(contestIds[i]);
            baselineEnterEnabled[i] = _hud.ContestEnterEnabled(contestIds[i]);
            baselineSubmitEnabled[i] = _hud.ContestSubmitEnabled(contestIds[i]);
            if (valid[i] && handles[i] >= 0)
            {
                baselineOpen[i] = live.Rules.Contests.IsOpen(handles[i]);
                baselineEntered[i] = live.Rules.Contests.IsEntered(handles[i]);
                baselineJudged[i] = live.Rules.Contests.IsJudged(handles[i]);
            }

            CommandResult enterResult = live.Validate(new EnterContest(contestIds[i]));
            baselineValidateEnterOk[i] = enterResult.IsSuccess;
            baselineValidateEnterError[i] = enterResult.Error;
            CommandResult submitResult = live.Validate(new SubmitContest(contestIds[i]));
            baselineValidateSubmitOk[i] = submitResult.IsSuccess;
            baselineValidateSubmitError[i] = submitResult.Error;
        }

        long baselineGold = GoldOf(live);
        string baselineTitle = title?.Text ?? string.Empty;
        string baselineGoldLabel = goldLabel?.Text ?? string.Empty;
        int baselineOpenCount = 0;
        int baselineJudgedCount = 0;
        for (int i = 0; i < total; i++)
        {
            if (baselineOpen[i])
            {
                baselineOpenCount++;
            }

            if (baselineJudged[i])
            {
                baselineJudgedCount++;
            }
        }

        string expectedTitle = "评鉴 · 开放 " + baselineOpenCount
            + " · 已评 " + baselineJudgedCount + " / 共 " + total + " 场";

        bool NoCommandUnchanged()
        {
            if (hudContestsEvents != 0
                || hudEnterEvents != 0
                || hudSubmitEvents != 0
                || panelEnterEvents != 0
                || panelSubmitEvents != 0
                || panelCloseEvents != 0
                || panelDetailEvents != 0
                || panelNextStepEvents != 0
                || simEnteredEvents != 0
                || simJudgedEvents != 0
                || GoldOf(live) != baselineGold
                || live.Content.Contests.Count != total
                || _hud.ContestRowCount != total
                || (title?.Text ?? string.Empty) != baselineTitle
                || (goldLabel?.Text ?? string.Empty) != baselineGoldLabel)
            {
                return false;
            }

            for (int i = 0; i < total; i++)
            {
                if (_hud.ContestRowText(contestIds[i]) != baselineRowText[i]
                    || _hud.ContestEnterEnabled(contestIds[i]) != baselineEnterEnabled[i]
                    || _hud.ContestSubmitEnabled(contestIds[i]) != baselineSubmitEnabled[i])
                {
                    return false;
                }

                if (valid[i] && handles[i] >= 0)
                {
                    if (live.Rules.Contests.IsOpen(handles[i]) != baselineOpen[i]
                        || live.Rules.Contests.IsEntered(handles[i]) != baselineEntered[i]
                        || live.Rules.Contests.IsJudged(handles[i]) != baselineJudged[i])
                    {
                        return false;
                    }
                }

                CommandResult enterResult = live.Validate(new EnterContest(contestIds[i]));
                CommandResult submitResult = live.Validate(new SubmitContest(contestIds[i]));
                if (enterResult.IsSuccess != baselineValidateEnterOk[i]
                    || enterResult.Error != baselineValidateEnterError[i]
                    || submitResult.IsSuccess != baselineValidateSubmitOk[i]
                    || submitResult.Error != baselineValidateSubmitError[i])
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
                return _hud.ContestRowIdAt(0) == string.Empty;
            }

            if (_hud.ContestRowCount != total)
            {
                return false;
            }

            for (int pos = 0; pos < total; pos++)
            {
                if (_hud.ContestRowIdAt(pos) != contestIds[expected[pos]])
                {
                    return false;
                }
            }

            return _hud.ContestRowIdAt(total) == string.Empty
                && _hud.ContestRowIdAt(-1) == string.Empty
                && _hud.ContestRowIdAt(total + 5) == string.Empty;
        }

        bool LabelIs(string expected) =>
            _hud.ContestSortLabel == expected
            && _hud.ContestSortButtonNode is not null
            && _hud.ContestSortButtonNode.Text == expected;

        bool AllRowsVisible()
        {
            for (int i = 0; i < total; i++)
            {
                if (!_hud.ContestRowVisible(contestIds[i]))
                {
                    return false;
                }
            }

            return true;
        }

        bool RowsUnchangedFromBaseline()
        {
            for (int i = 0; i < total; i++)
            {
                if (_hud.ContestRowText(contestIds[i]) != baselineRowText[i]
                    || _hud.ContestEnterEnabled(contestIds[i]) != baselineEnterEnabled[i]
                    || _hud.ContestSubmitEnabled(contestIds[i]) != baselineSubmitEnabled[i])
                {
                    return false;
                }
            }

            return true;
        }

        bool noCommandOk = NoCommandUnchanged();

        // field：搜索行挂在 ContestVBox 下、位于 HeaderRow 之后、ContestScroll 之前；
        // 输入框 56 高 + 清除按钮 88×56；默认空搜索全量可见、搜索空态隐藏、
        // EmptyStateSearch 挂 ContestPanel 自身；标题按现场 Rules.Contests 现算。
        Rect2 searchRowRect = searchRow?.GetGlobalRect() ?? default;
        Rect2 searchEditRect = searchEdit?.GetGlobalRect() ?? default;
        Rect2 searchClearRect = searchClear?.GetGlobalRect() ?? default;
        bool defaultStateOk = _hud.ContestSearch == string.Empty
            && _hud.ContestSearchText == string.Empty
            && searchEdit is not null
            && searchEdit.Text == string.Empty
            && _hud.ContestSearchMatchCount == total
            && _hud.ContestVisibleRowCount == total
            && _hud.ContestRowCount == total
            && AllRowsVisible()
            && !_hud.ContestSearchEmpty
            && !_hud.ContestSearchEmptyVisible
            && _hud.ContestsPanelOpen
            && (title?.Text ?? string.Empty) == expectedTitle
            && (goldLabel?.Text ?? string.Empty) == baselineGoldLabel
            && _hud.ContestSort == string.Empty
            && LabelIs("排序：默认")
            && RowsUnchangedFromBaseline();
        bool fieldOk = searchRow is HBoxContainer
            && searchRow == searchRowNode
            && searchRow == _hud.ContestSearchRowNode
            && vbox is not null
            && searchRow.GetParent() == vbox
            && searchRow.GetChildCount() == 2
            && searchEdit is not null
            && searchClear is not null
            && searchEdit == _hud.ContestSearchFieldNode
            && searchClear == _hud.ContestSearchClearButtonNode
            && searchEdit.GetParent() == searchRow
            && searchClear.GetParent() == searchRow
            && searchEdit is LineEdit
            && searchEdit.PlaceholderText == "搜索名称"
            && searchEdit.ClearButtonEnabled
            && searchEdit.Size.Y >= 56f - 0.5f
            && searchEdit.SizeFlagsHorizontal == Control.SizeFlags.ExpandFill
            && searchEdit.IsVisibleInTree()
            && searchClear is TouchTarget
            && searchClear.Text == "清除"
            && searchClear.Size.X >= 88f - 0.5f
            && searchClear.Size.Y >= 56f - 0.5f
            && InsidePanel(searchRowRect)
            && InsidePanel(searchEditRect)
            && InsidePanel(searchClearRect)
            && !OverlapBeyondHalf(searchEditRect, searchClearRect)
            && header is not null
            && scroll is not null
            && header.GetIndex() < searchRow.GetIndex()
            && searchRow.GetIndex() < scroll.GetIndex()
            && panel is not null
            && Mathf.Abs(panelRect.Size.Y - 444f) <= 1f
            && searchEmptyNode is EmptyState
            && searchEmptyNode.GetParent() == panel
            && scroll.GetNodeOrNull("EmptyStateSearch") is null
            && rows is not null
            && rows.GetNodeOrNull("EmptyStateSearch") is null
            && contestList is not null
            && contestList.GetNodeOrNull("EmptyStateSearch") is null
            && _hud.ContestSearchEmptyActionNode is not null
            && _hud.ContestSearchEmptyActionNode.Name == "Action"
            && defaultStateOk;

        // 现场取首个有效名称的整串 / 大小写变体 / 子串作查询；无有效名称则跳过 narrow。
        var narrowQueries = new List<string>();
        var seenQueries = new HashSet<string>(StringComparer.Ordinal);
        void AddQuery(string? candidate)
        {
            if (!string.IsNullOrEmpty(candidate) && seenQueries.Add(candidate))
            {
                narrowQueries.Add(candidate);
            }
        }

        for (int i = 0; i < total && narrowQueries.Count == 0; i++)
        {
            if (!valid[i] || contestNames[i].Length == 0)
            {
                continue;
            }

            string rawName = contestNames[i];
            AddQuery(rawName);
            AddQuery(rawName.ToUpperInvariant());
            AddQuery(rawName.ToLowerInvariant());
            string normalizedName = Normalize(rawName);
            if (normalizedName.Length > 1)
            {
                AddQuery(normalizedName.Substring(0, Math.Max(1, normalizedName.Length / 2)));
            }
            else if (normalizedName.Length > 0)
            {
                AddQuery(normalizedName);
            }
        }

        bool narrowOk = true;
        bool narrowSkipped = narrowQueries.Count == 0;
        if (!narrowSkipped)
        {
            for (int q = 0; q < narrowQueries.Count; q++)
            {
                string query = narrowQueries[q];
                string expectedNormalized = Normalize(query);
                bool[] expectedHits = ExpectedHits(query);
                int expectedCount = HitCount(query);
                _hud.SetContestSearch(query);
                bool rowsOk = true;
                for (int i = 0; i < total; i++)
                {
                    rowsOk &= _hud.ContestRowVisible(contestIds[i]) == expectedHits[i];
                }

                narrowOk &= _hud.ContestSearch == expectedNormalized
                    && _hud.ContestSearchText == query
                    && _hud.ContestSearchMatchCount == expectedCount
                    && _hud.ContestVisibleRowCount == expectedCount
                    && rowsOk
                    && _hud.ContestRowCount == total
                    && (title?.Text ?? string.Empty) == baselineTitle
                    && (goldLabel?.Text ?? string.Empty) == baselineGoldLabel
                    && RowsUnchangedFromBaseline();
            }
        }

        noCommandOk &= NoCommandUnchanged();

        // normalize：两侧去空白 + 小写；纯空白 / 空串 / 制表 / null 不过滤。
        bool normalizeOk = true;
        if (narrowQueries.Count > 0)
        {
            string baseQuery = narrowQueries[0];
            string spacedUpper = "  " + baseQuery.ToUpperInvariant() + "  ";
            _hud.SetContestSearch(spacedUpper);
            normalizeOk &= _hud.ContestSearch == Normalize(baseQuery)
                && _hud.ContestSearchText == spacedUpper
                && _hud.ContestSearchMatchCount == HitCount(baseQuery)
                && _hud.ContestVisibleRowCount == HitCount(baseQuery);
        }

        _hud.SetContestSearch("   ");
        normalizeOk &= _hud.ContestSearch == string.Empty
            && _hud.ContestSearchMatchCount == total
            && _hud.ContestVisibleRowCount == total
            && AllRowsVisible();
        _hud.SetContestSearch(string.Empty);
        normalizeOk &= _hud.ContestSearch == string.Empty
            && _hud.ContestSearchMatchCount == total
            && _hud.ContestVisibleRowCount == total
            && AllRowsVisible();
        _hud.SetContestSearch("\t");
        normalizeOk &= _hud.ContestSearch == string.Empty
            && _hud.ContestSearchMatchCount == total
            && _hud.ContestVisibleRowCount == total
            && AllRowsVisible();
        _hud.SetContestSearch(null!);
        normalizeOk &= _hud.ContestSearch == string.Empty
            && _hud.ContestVisibleRowCount == total;
        noCommandOk &= NoCommandUnchanged();

        // empty：无命中显示搜索空态；节点挂 ContestPanel 自身、绝不进滚动 / 列表子树；
        // 真实 Pressed 信号链一键清除；内容空（total == 0）时记注记跳过。
        bool emptyOk = true;
        bool contentEmptySkipped = total == 0;
        if (!contentEmptySkipped)
        {
            const string noMatchQuery = "zzz__no_such_contest__zzz";
            _hud.SetContestSearch(noMatchQuery);
            bool hiddenRowsOk = true;
            for (int i = 0; i < total; i++)
            {
                hiddenRowsOk &= !_hud.ContestRowVisible(contestIds[i]);
            }

            Button? emptyAction = _hud.ContestSearchEmptyActionNode;
            emptyOk = _hud.ContestSearch == noMatchQuery
                && _hud.ContestSearchMatchCount == 0
                && _hud.ContestVisibleRowCount == 0
                && hiddenRowsOk
                && _hud.ContestRowCount == total
                && _hud.ContestSearchEmpty
                && _hud.ContestSearchEmptyVisible
                && _hud.ContestSearchEmptyText == "没有匹配的条目"
                && _hud.ContestSearchEmptyActionText == "清除搜索"
                && emptyAction is TouchTarget
                && emptyAction.Name == "Action"
                && emptyAction.IsVisibleInTree()
                && searchEmptyNode is EmptyState
                && panel is not null
                && searchEmptyNode.GetParent() == panel
                && scroll is not null
                && scroll.GetNodeOrNull("EmptyStateSearch") is null
                && rows is not null
                && rows.GetNodeOrNull("EmptyStateSearch") is null
                && contestList is not null
                && contestList.GetNodeOrNull("EmptyStateSearch") is null
                && searchEmptyNode.Visible
                && searchEmptyNode.IsVisibleInTree();
            emptyAction?.EmitSignal(Button.SignalName.Pressed);
            emptyOk &= emptyAction is not null
                && _hud.ContestSearch == string.Empty
                && _hud.ContestSearchMatchCount == total
                && _hud.ContestVisibleRowCount == total
                && AllRowsVisible()
                && !_hud.ContestSearchEmpty
                && !_hud.ContestSearchEmptyVisible;
        }

        noCommandOk &= NoCommandUnchanged();

        // clear：走搜索清除按钮真实 Pressed 信号链与 ClearContestSearch 复位。
        bool clearOk = true;
        string clearQuery = narrowQueries.Count > 0
            ? narrowQueries[0]
            : "zzz__no_such_contest__zzz";
        _hud.SetContestSearch(clearQuery);
        _hud.PressContestSearchClear();
        clearOk &= _hud.ContestSearch == string.Empty
            && _hud.ContestSearchText == string.Empty
            && _hud.ContestSearchMatchCount == total
            && _hud.ContestVisibleRowCount == total
            && AllRowsVisible()
            && !_hud.ContestSearchEmpty
            && !_hud.ContestSearchEmptyVisible;
        _hud.SetContestSearch(clearQuery);
        _hud.ClearContestSearch();
        clearOk &= _hud.ContestSearch == string.Empty
            && _hud.ContestSearchText == string.Empty
            && _hud.ContestSearchMatchCount == total
            && _hud.ContestVisibleRowCount == total
            && AllRowsVisible()
            && !_hud.ContestSearchEmpty
            && !_hud.ContestSearchEmptyVisible;
        noCommandOk &= NoCommandUnchanged();

        // compose：搜索 + 四档排序叠加，排序对全部行（含隐藏行）生效；
        // 逐位对现场现算顺序、逐条可见性与标签，Refresh 后再收口。
        bool composeOk = true;
        string hitQuery = narrowQueries.Count > 0 ? narrowQueries[0] : string.Empty;
        bool[] hitExpected = ExpectedHits(hitQuery);
        int hitExpectedCount = HitCount(hitQuery);
        string[] sortKeys = { string.Empty, "name", "rewardAsc", "rewardDesc" };
        string[] sortLabels = { "排序：默认", "排序：名称", "排序：奖励↑", "排序：奖励↓" };
        int[][] sortOrders = { defaultOrder, nameOrder, rewardAscOrder, rewardDescOrder };
        for (int k = 0; k < sortKeys.Length; k++)
        {
            _hud.SetContestSearch(hitQuery);
            _hud.SetContestSort(sortKeys[k]);
            bool composeRowsOk = true;
            for (int i = 0; i < total; i++)
            {
                composeRowsOk &= _hud.ContestRowVisible(contestIds[i]) == hitExpected[i];
            }

            composeOk &= _hud.ContestSort == sortKeys[k]
                && LabelIs(sortLabels[k])
                && OrderOk(sortOrders[k])
                && composeRowsOk
                && _hud.ContestSearch == Normalize(hitQuery)
                && _hud.ContestSearchText == hitQuery
                && _hud.ContestSearchMatchCount == hitExpectedCount
                && _hud.ContestVisibleRowCount == hitExpectedCount
                && _hud.ContestRowCount == total
                && RowsUnchangedFromBaseline();
            _hud.RefreshContests();
            bool refreshRowsOk = true;
            for (int i = 0; i < total; i++)
            {
                refreshRowsOk &= _hud.ContestRowVisible(contestIds[i]) == hitExpected[i];
            }

            composeOk &= _hud.ContestSort == sortKeys[k]
                && LabelIs(sortLabels[k])
                && OrderOk(sortOrders[k])
                && refreshRowsOk
                && _hud.ContestVisibleRowCount == hitExpectedCount;
        }

        _hud.SetContestSort(string.Empty);
        _hud.ClearContestSearch();
        composeOk &= _hud.ContestSort == string.Empty
            && LabelIs("排序：默认")
            && OrderOk(defaultOrder)
            && _hud.ContestSearch == string.Empty
            && _hud.ContestSearchText == string.Empty
            && _hud.ContestVisibleRowCount == total
            && AllRowsVisible();
        noCommandOk &= NoCommandUnchanged();

        // restore：搜索 + 排序后关面板再开保持当前词与当前排序档；Refresh 后不变；
        // 清除 + 默认档收尾并关面板（Bind() 复位口径由 Hud.BindContests 承担，smoke 不调全量 Bind）。
        bool restoreOk = true;
        string restoreQuery = narrowQueries.Count > 0
            ? narrowQueries[0]
            : "zzz__no_such_contest__zzz";
        bool[] restoreExpected = ExpectedHits(restoreQuery);
        int restoreCount = HitCount(restoreQuery);
        _hud.SetContestSearch(restoreQuery);
        _hud.SetContestSort("rewardDesc");
        _hud.CloseContests();
        _hud.OpenContests();
        bool restoreRowsOk = true;
        for (int i = 0; i < total; i++)
        {
            restoreRowsOk &= _hud.ContestRowVisible(contestIds[i]) == restoreExpected[i];
        }

        restoreOk &= _hud.ContestSearch == Normalize(restoreQuery)
            && _hud.ContestSearchText == restoreQuery
            && _hud.ContestSearchMatchCount == restoreCount
            && _hud.ContestVisibleRowCount == restoreCount
            && restoreRowsOk
            && _hud.ContestSort == "rewardDesc"
            && LabelIs("排序：奖励↓")
            && OrderOk(rewardDescOrder);
        _hud.RefreshContests();
        restoreOk &= _hud.ContestSearch == Normalize(restoreQuery)
            && _hud.ContestSearchText == restoreQuery
            && _hud.ContestVisibleRowCount == restoreCount
            && _hud.ContestSort == "rewardDesc"
            && OrderOk(rewardDescOrder);
        _hud.ClearContestSearch();
        _hud.SetContestSort(string.Empty);
        restoreOk &= _hud.ContestSearch == string.Empty
            && _hud.ContestSearchText == string.Empty
            && _hud.ContestVisibleRowCount == total
            && AllRowsVisible()
            && _hud.ContestSort == string.Empty
            && LabelIs("排序：默认")
            && OrderOk(defaultOrder);
        _hud.CloseContests();
        restoreOk &= !_hud.ContestsPanelOpen;
        noCommandOk &= NoCommandUnchanged();

        _hud.ClearContestSearch();
        _hud.SetContestSort(string.Empty);
        _hud.RefreshContests();
        _hud.CloseContests();

        _simHost.ContestEntered -= OnContestEntered;
        _simHost.ContestJudged -= OnContestJudged;
        _hud.ContestsRequested -= onHudContests;
        _hud.EnterContestRequested -= onHudEnter;
        _hud.SubmitContestRequested -= onHudSubmit;
        if (contestPanelNode is not null)
        {
            contestPanelNode.EnterRequested -= onPanelEnter;
            contestPanelNode.SubmitRequested -= onPanelSubmit;
            contestPanelNode.CloseRequested -= onPanelClose;
            contestPanelNode.ContestDetailRequested -= onPanelDetail;
            contestPanelNode.NextStepRequested -= onPanelNextStep;
        }

        bool ok = fieldOk
            && narrowOk
            && normalizeOk
            && emptyOk
            && clearOk
            && composeOk
            && noCommandOk
            && restoreOk;
        report = "contestSearch: field=" + fieldOk
            + " narrow=" + narrowOk
            + " normalize=" + normalizeOk
            + " empty=" + emptyOk
            + " clear=" + clearOk
            + " compose=" + composeOk
            + " noCommand=" + noCommandOk
            + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        if (narrowSkipped)
        {
            report += "contestSearchNote: narrow skipped (no valid contest name)\n";
        }

        if (contentEmptySkipped)
        {
            report += "contestSearchNote: content-empty skipped (content Contests empty)\n";
        }

        return ok;
    }

    /// <summary>smoke 同步布局夹具：只触发容器排序与最小尺寸，不改生产几何。</summary>
    private void SettleContestSearchLayoutForSmoke()
    {
        Control? safe = _hud.GetNodeOrNull<Control>("SafeMargin");
        Control? vbox = _hud.GetNodeOrNull<Control>("SafeMargin/VBox");
        Control? infoSlot = vbox?.GetNodeOrNull<Control>("InfoSlot");
        Control? panel = infoSlot?.GetNodeOrNull<Control>("ContestPanel");
        Control? contestVBox = panel?.GetNodeOrNull<Control>("ContestVBox");
        Control? header = contestVBox?.GetNodeOrNull<Control>("HeaderRow");
        Control? searchRow = contestVBox?.GetNodeOrNull<Control>("ContestSearchRow");
        Control? scroll = contestVBox?.GetNodeOrNull<Control>("ContestScroll");
        Control? rows = scroll?.GetNodeOrNull<Control>("ContestRows");
        Control? searchEdit = searchRow?.GetNodeOrNull<Control>("ContestSearchEdit");
        Control? searchClear = searchRow?.GetNodeOrNull<Control>("ContestSearchClearButton");
        searchEdit?.UpdateMinimumSize();
        searchClear?.UpdateMinimumSize();
        searchRow?.UpdateMinimumSize();
        safe?.Notification((int)Container.NotificationSortChildren);
        vbox?.Notification((int)Container.NotificationSortChildren);
        infoSlot?.Notification((int)Container.NotificationSortChildren);
        panel?.Notification((int)Container.NotificationSortChildren);
        contestVBox?.Notification((int)Container.NotificationSortChildren);
        header?.Notification((int)Container.NotificationSortChildren);
        searchRow?.Notification((int)Container.NotificationSortChildren);
        scroll?.Notification((int)Container.NotificationSortChildren);
        rows?.Notification((int)Container.NotificationSortChildren);
        searchRow?.UpdateMinimumSize();
        contestVBox?.UpdateMinimumSize();
        panel?.UpdateMinimumSize();
    }
}
