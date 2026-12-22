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
    /// 第 118 项 smoke：评鉴面板排序切换（默认 / 名称 / 奖励↑ / 奖励↓）。
    /// 期望顺序全部从现场 sim.Content.Contests 的 Id / Name / PrizeGold 与内容表原索引逐条现算，
    /// 不写死条数、名称或顺序；排序只改 _list（ContestList）子节点顺序；
    /// 整段零命令、不触发 ContestsRequested / EnterContestRequested / SubmitContestRequested、
    /// 面板 5 个信号与 ContestEntered / ContestJudged，
    /// 不改金币 / 报名与评鉴状态 / 行文案与按钮可用性 / 标题 / 金币标签。
    /// </summary>
    private bool RunContestSortSmoke(ISimulation live, out string report)
    {
        const string panelPath = "SafeMargin/VBox/InfoSlot/ContestPanel";
        const string vboxPath = panelPath + "/ContestVBox";
        const string headerPath = vboxPath + "/HeaderRow";
        const string titlePath = headerPath + "/ContestTitle";
        const string goldPath = headerPath + "/ContestGoldLabel";

        IContentTable<ContestDef> contests = live.Content.Contests;
        int total = contests.Count;

        var contestIds = new string[total];
        var contestNames = new string[total];
        var contestRewards = new long[total];
        var valid = new bool[total];
        for (int i = 0; i < total; i++)
        {
            string id = contests[i].Id;
            contestIds[i] = id;
            contestNames[i] = string.Empty;
            contestRewards[i] = 0;
            if (contests.TryGet(id, out ContestDef? definition, out _)
                && definition is not null)
            {
                valid[i] = true;
                contestNames[i] = definition.Name ?? string.Empty;
                contestRewards[i] = definition.PrizeGold;
            }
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
        _hud.SetContestSort(string.Empty);
        _hud.RefreshContests();
        Control? panel = _hud.GetNodeOrNull<Control>(panelPath);
        Control? header = _hud.GetNodeOrNull<Control>(headerPath);
        Label? title = _hud.GetNodeOrNull<Label>(titlePath);
        Label? goldLabel = _hud.GetNodeOrNull<Label>(goldPath);
        header?.Notification((int)Container.NotificationSortChildren);
        _hud.RefreshContests();

        Rect2 panelRect = panel?.GetGlobalRect() ?? default;
        bool InsidePanel(Rect2 inner) =>
            inner.Position.X >= panelRect.Position.X - 0.5f
            && inner.Position.Y >= panelRect.Position.Y - 0.5f
            && inner.End.X <= panelRect.End.X + 0.5f
            && inner.End.Y <= panelRect.End.Y + 0.5f;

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
            if (valid[i] && contests.TryGet(contestIds[i], out _, out int handle))
            {
                baselineOpen[i] = live.Rules.Contests.IsOpen(handle);
                baselineEntered[i] = live.Rules.Contests.IsEntered(handle);
                baselineJudged[i] = live.Rules.Contests.IsJudged(handle);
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

                if (valid[i] && contests.TryGet(contestIds[i], out _, out int handle))
                {
                    if (live.Rules.Contests.IsOpen(handle) != baselineOpen[i]
                        || live.Rules.Contests.IsEntered(handle) != baselineEntered[i]
                        || live.Rules.Contests.IsJudged(handle) != baselineJudged[i])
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
                return true;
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

        bool noCommandOk = NoCommandUnchanged();

        // field：排序按钮在 HeaderRow 第 3 位（标题 / 金币 / 排序 / 关闭），
        // 170×56 TouchTarget、默认文案「排序：默认」、非 ToggleMode / 无 ButtonGroup；
        // 默认行序 = 内容表句柄序；标题按现场 Rules.Contests.IsOpen / IsJudged 现算。
        Button sortButton = _hud.ContestSortButtonNode;
        Rect2 sortRect = sortButton is not null ? sortButton.GetGlobalRect() : default;
        bool headerOrderOk = header is not null
            && header.GetChildCount() == 4
            && header.GetChild(0).Name == "ContestTitle"
            && header.GetChild(1).Name == "ContestGoldLabel"
            && header.GetChild(2).Name == "ContestSortButton"
            && header.GetChild(3).Name == "ContestCloseButton"
            && header.GetChild(2) == sortButton;

        bool baselineRowsOk = true;
        for (int i = 0; i < total; i++)
        {
            baselineRowsOk &= _hud.ContestRowText(contestIds[i]) == baselineRowText[i]
                && _hud.ContestEnterEnabled(contestIds[i]) == baselineEnterEnabled[i]
                && _hud.ContestSubmitEnabled(contestIds[i]) == baselineSubmitEnabled[i];
        }

        bool fieldOk = _hud.ContestSort == string.Empty
            && LabelIs("排序：默认")
            && sortButton is TouchTarget sortTarget
            && sortButton == _hud.ContestSortButtonNode
            && sortButton.Name == "ContestSortButton"
            && sortButton.GetParent() == header
            && sortButton.Visible
            && sortButton.IsVisibleInTree()
            && sortButton.Text == "排序：默认"
            && !sortTarget.ToggleMode
            && sortButton.ButtonGroup is null
            && sortButton.Size.X >= 170f - 0.5f
            && sortButton.Size.Y >= 56f - 0.5f
            && sortRect.Size.X > 0f
            && sortRect.Size.Y > 0f
            && InsidePanel(sortRect)
            && headerOrderOk
            && _hud.ContestRowCount == total
            && OrderOk(defaultOrder)
            && _hud.ContestsPanelOpen
            && (title?.Text ?? string.Empty) == expectedTitle
            && baselineRowsOk;

        // label：四档文案 + 归一（大小写 / 空白 / 非法值 / null 一律回到默认）。
        bool labelOk = true;
        _hud.SetContestSort("name");
        labelOk &= _hud.ContestSort == "name" && LabelIs("排序：名称");
        _hud.SetContestSort("rewardAsc");
        labelOk &= _hud.ContestSort == "rewardAsc" && LabelIs("排序：奖励↑");
        _hud.SetContestSort("rewardDesc");
        labelOk &= _hud.ContestSort == "rewardDesc" && LabelIs("排序：奖励↓");
        _hud.SetContestSort(string.Empty);
        labelOk &= _hud.ContestSort == string.Empty && LabelIs("排序：默认");
        _hud.SetContestSort("NAME");
        labelOk &= _hud.ContestSort == "name" && LabelIs("排序：名称");
        _hud.SetContestSort(" RewardAsc ");
        labelOk &= _hud.ContestSort == "rewardAsc" && LabelIs("排序：奖励↑");
        _hud.SetContestSort("REWARDDESC");
        labelOk &= _hud.ContestSort == "rewardDesc" && LabelIs("排序：奖励↓");
        _hud.SetContestSort("reward");
        labelOk &= _hud.ContestSort == string.Empty && LabelIs("排序：默认");
        _hud.SetContestSort("fee");
        labelOk &= _hud.ContestSort == string.Empty && LabelIs("排序：默认");
        _hud.SetContestSort("open");
        labelOk &= _hud.ContestSort == string.Empty && LabelIs("排序：默认");
        _hud.SetContestSort("  ");
        labelOk &= _hud.ContestSort == string.Empty && LabelIs("排序：默认");
        _hud.SetContestSort(null);
        labelOk &= _hud.ContestSort == string.Empty && LabelIs("排序：默认");

        // cycle：真实 Pressed 信号链走两圈，再用 CycleContestSort 转发走一圈；
        // 每步断言档位 / 文案 / 视觉顺序。
        bool cycleOk = true;
        _hud.SetContestSort(string.Empty);
        cycleOk &= _hud.ContestSort == string.Empty;
        for (int round = 0; round < 2; round++)
        {
            _hud.ContestSortButtonNode.EmitSignal(Button.SignalName.Pressed);
            cycleOk &= _hud.ContestSort == "name" && LabelIs("排序：名称")
                && OrderOk(nameOrder);
            _hud.ContestSortButtonNode.EmitSignal(Button.SignalName.Pressed);
            cycleOk &= _hud.ContestSort == "rewardAsc" && LabelIs("排序：奖励↑")
                && OrderOk(rewardAscOrder);
            _hud.ContestSortButtonNode.EmitSignal(Button.SignalName.Pressed);
            cycleOk &= _hud.ContestSort == "rewardDesc" && LabelIs("排序：奖励↓")
                && OrderOk(rewardDescOrder);
            _hud.ContestSortButtonNode.EmitSignal(Button.SignalName.Pressed);
            cycleOk &= _hud.ContestSort == string.Empty && LabelIs("排序：默认")
                && OrderOk(defaultOrder);
        }

        _hud.CycleContestSort();
        cycleOk &= _hud.ContestSort == "name" && LabelIs("排序：名称")
            && OrderOk(nameOrder);
        _hud.CycleContestSort();
        cycleOk &= _hud.ContestSort == "rewardAsc" && LabelIs("排序：奖励↑")
            && OrderOk(rewardAscOrder);
        _hud.CycleContestSort();
        cycleOk &= _hud.ContestSort == "rewardDesc" && LabelIs("排序：奖励↓")
            && OrderOk(rewardDescOrder);
        _hud.CycleContestSort();
        cycleOk &= _hud.ContestSort == string.Empty && LabelIs("排序：默认")
            && OrderOk(defaultOrder);

        // order：四档逐档断言视觉顺序、幂等重复、RefreshContests 后再收口；
        // 全程行数 / 逐条文案与可用性 / 标题 / 金币标签不变。
        bool orderOk = true;
        string[] sortKeys = { string.Empty, "name", "rewardAsc", "rewardDesc" };
        string[] sortLabels = { "排序：默认", "排序：名称", "排序：奖励↑", "排序：奖励↓" };
        int[][] sortOrders = { defaultOrder, nameOrder, rewardAscOrder, rewardDescOrder };
        for (int k = 0; k < sortKeys.Length; k++)
        {
            _hud.SetContestSort(sortKeys[k]);
            orderOk &= _hud.ContestSort == sortKeys[k]
                && LabelIs(sortLabels[k])
                && OrderOk(sortOrders[k])
                && _hud.ContestRowCount == total
                && (title?.Text ?? string.Empty) == baselineTitle
                && (goldLabel?.Text ?? string.Empty) == baselineGoldLabel;
            for (int i = 0; i < total; i++)
            {
                orderOk &= _hud.ContestRowText(contestIds[i]) == baselineRowText[i]
                    && _hud.ContestEnterEnabled(contestIds[i]) == baselineEnterEnabled[i]
                    && _hud.ContestSubmitEnabled(contestIds[i]) == baselineSubmitEnabled[i];
            }

            _hud.SetContestSort(sortKeys[k]);
            orderOk &= _hud.ContestSort == sortKeys[k] && OrderOk(sortOrders[k]);
            _hud.RefreshContests();
            orderOk &= _hud.ContestSort == sortKeys[k] && OrderOk(sortOrders[k]);
        }

        noCommandOk &= NoCommandUnchanged();

        // restore：关面板再开保持当前档；Refresh 不丢档；Cycle 走一档；
        // 最后回默认并确认关闭态。
        bool restoreOk = true;
        _hud.SetContestSort("rewardDesc");
        _hud.CloseContests();
        _hud.OpenContests();
        restoreOk &= _hud.ContestSort == "rewardDesc"
            && LabelIs("排序：奖励↓")
            && OrderOk(rewardDescOrder);
        _hud.SetContestSort("name");
        _hud.RefreshContests();
        restoreOk &= _hud.ContestSort == "name"
            && LabelIs("排序：名称")
            && OrderOk(nameOrder);
        _hud.CycleContestSort();
        restoreOk &= _hud.ContestSort == "rewardAsc"
            && LabelIs("排序：奖励↑")
            && OrderOk(rewardAscOrder);
        _hud.SetContestSort(string.Empty);
        restoreOk &= _hud.ContestSort == string.Empty
            && LabelIs("排序：默认")
            && OrderOk(defaultOrder);
        _hud.CloseContests();
        restoreOk &= !_hud.ContestsPanelOpen;

        noCommandOk &= NoCommandUnchanged();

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
            && labelOk
            && cycleOk
            && orderOk
            && noCommandOk
            && restoreOk;
        report = "contestSort: field=" + fieldOk
            + " label=" + labelOk
            + " cycle=" + cycleOk
            + " order=" + orderOk
            + " noCommand=" + noCommandOk
            + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        if (total == 0)
        {
            report += "contestSortNote: total=0 order skipped\n";
        }

        return ok;
    }
}
