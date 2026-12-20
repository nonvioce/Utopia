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
    /// 第 97 项 smoke：采集面板状态筛选（全部/可采/冷却/季节关闭）+ 筛选空态一键看全部。
    /// 期望值全部从现场 live.Content.GatheringNodes 与 live.Validate(new Gather(id)) 计算，
    /// 不写死节点条数与各档条数；整段零命令、不改金币/库存/采集点状态。
    /// </summary>
    private bool RunGatherFilterSmoke(ISimulation live, out string report)
    {
        const string panelPath = "SafeMargin/VBox/InfoSlot/GatherPanel";
        const string headerPath = panelPath + "/GatherVBox/HeaderRow";
        const string titlePath = headerPath + "/GatherTitle";
        const string rowsPath = panelPath + "/GatherVBox/GatherScroll/GatherRows";

        IContent content = live.Content;
        IContentTable<GatheringNodeDef> nodes = content.GatheringNodes;
        int total = nodes.Count;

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

        int readyCount = 0;
        int cooldownCount = 0;
        int closedCount = 0;
        var states = new string[total];
        var nodeIds = new string[total];
        var handles = new int[total];
        for (int i = 0; i < total; i++)
        {
            string id = nodes[i].Id;
            nodeIds[i] = id;
            nodes.TryGet(id, out _, out int handle);
            handles[i] = handle;
            states[i] = StateOf(id);
            if (states[i] == "ready")
            {
                readyCount++;
            }
            else if (states[i] == "closed")
            {
                closedCount++;
            }
            else
            {
                cooldownCount++;
            }
        }

        string expectedTitle = "采集 · 可采 " + readyCount + "/" + total;

        _hud.OpenGathering();
        _hud.SetGatherFilter(string.Empty);
        SettleGatherPanelLayoutForSmoke();
        Control filterRow = _hud.GatherFilterRowNode;
        filterRow.Notification((int)Container.NotificationSortChildren);
        _hud.RefreshGathering();

        Control? panel = _hud.GetNodeOrNull<Control>(panelPath);
        Control? header = _hud.GetNodeOrNull<Control>(headerPath);
        Control? scroll = _hud.GetNodeOrNull<Control>(
            panelPath + "/GatherVBox/GatherScroll");
        Control? rows = _hud.GetNodeOrNull<Control>(rowsPath);
        Label title = _hud.GetNode<Label>(titlePath);

        Rect2 panelRect = panel?.GetGlobalRect() ?? default;
        bool InsidePanel(Rect2 inner) =>
            inner.Position.X >= panelRect.Position.X - 0.5f
            && inner.Position.Y >= panelRect.Position.Y - 0.5f
            && inner.End.X <= panelRect.End.X + 0.5f
            && inner.End.Y <= panelRect.End.Y + 0.5f;

        // 基线：筛选前每一行的可用性、文案、全表可采数与标题；整段前后核对不改状态。
        long baselineGold = GoldOf(live);
        int baselineCount = nodes.Count;
        var baselineEnabled = new bool[total];
        var baselineText = new string[total];
        var baselineRemaining = new int[total];
        var baselineRegrow = new long[total];
        var baselineReady = new bool[total];
        for (int i = 0; i < total; i++)
        {
            baselineEnabled[i] = _hud.GatherEnabled(nodeIds[i]);
            baselineText[i] = _hud.GatherRowText(nodeIds[i]);
            baselineRemaining[i] = live.Rules.Production.NodeRemaining(handles[i]);
            baselineRegrow[i] = live.Rules.Production.NodeTicksUntilRegrow(handles[i]);
            baselineReady[i] = CheckOf(nodeIds[i]).IsSuccess;
        }

        int cropCount = content.Crops.Count;
        var baselineUnits = new int[cropCount];
        for (int h = 0; h < cropCount; h++)
        {
            baselineUnits[h] = live.Rules.Inventory.CountUnits(h);
        }

        int gatheredEvents = 0;
        void OnGathered(int nodeHandle, int cropHandle, int units, long gold) => gatheredEvents++;
        _simHost.Gathered += OnGathered;

        bool NoCommandUnchanged()
        {
            if (gatheredEvents != 0
                || GoldOf(live) != baselineGold
                || live.Content.GatheringNodes.Count != baselineCount)
            {
                return false;
            }

            for (int i = 0; i < total; i++)
            {
                if (live.Rules.Production.NodeRemaining(handles[i]) != baselineRemaining[i]
                    || live.Rules.Production.NodeTicksUntilRegrow(handles[i]) != baselineRegrow[i]
                    || CheckOf(nodeIds[i]).IsSuccess != baselineReady[i]
                    || StateOf(nodeIds[i]) != states[i])
                {
                    return false;
                }
            }

            for (int h = 0; h < cropCount; h++)
            {
                if (live.Rules.Inventory.CountUnits(h) != baselineUnits[h])
                {
                    return false;
                }
            }

            return true;
        }

        // field：四个筛选按钮挂在 GatherVBox/GatherFilterRow 下、位于 HeaderRow 与 GatherScroll 之间，
        // 默认「全部」按下；尺寸 88/120/120/144 × 56 且都在面板矩形内。
        string[] expectedLabels = { "全部", "可采", "冷却", "季节关闭" };
        float[] expectedWidths = { 88f, 120f, 120f, 144f };
        bool fieldOk = _hud.GatherFilterTabs == 4
            && filterRow is not null
            && filterRow is HBoxContainer
            && filterRow.GetParent() == panel?.GetNodeOrNull<Control>("GatherVBox")
            && header is not null
            && scroll is not null
            && header.GetIndex() < filterRow.GetIndex()
            && filterRow.GetIndex() < scroll.GetIndex()
            && _hud.GatherFilter == string.Empty
            && _hud.GatherFilterPressedAt(0)
            && !_hud.GatherFilterPressedAt(1)
            && !_hud.GatherFilterPressedAt(2)
            && !_hud.GatherFilterPressedAt(3)
            && _hud.GatherVisibleRowCount == total
            && _hud.GatherRowCount == total
            && _hud.GatherRowCount == nodes.Count
            && !_hud.GatherFilterEmpty
            && !_hud.GatherFilterEmptyVisible;
        for (int i = 0; i < 4; i++)
        {
            Button button = _hud.GatherFilterButton(i);
            fieldOk &= button is TouchTarget
                && _hud.GatherFilterTextAt(i) == expectedLabels[i]
                && button.Text == expectedLabels[i]
                && filterRow is not null
                && button.GetParent() == filterRow
                && button.Size.X >= expectedWidths[i] - 0.5f
                && button.Size.Y >= 56f - 0.5f
                && InsidePanel(button.GetGlobalRect());
        }

        // tabs：走 Pressed 真实信号切档；零条档位断言显示筛选空态（内容空时沿用内容空态优先）。
        bool TabsCheck(int index, string key, int expectedCount)
        {
            _hud.PressGatherFilter(index);
            bool pressedOk = _hud.GatherFilterPressedAt(index);
            for (int other = 0; other < 4; other++)
            {
                if (other != index)
                {
                    pressedOk &= !_hud.GatherFilterPressedAt(other);
                }
            }

            bool countOk;
            if (expectedCount > 0)
            {
                countOk = _hud.GatherVisibleRowCount == expectedCount
                    && !_hud.GatherFilterEmptyVisible;
            }
            else if (total > 0)
            {
                countOk = _hud.GatherVisibleRowCount == 0
                    && _hud.GatherFilterEmpty
                    && _hud.GatherFilterEmptyVisible;
            }
            else
            {
                countOk = _hud.GatherVisibleRowCount == 0 && !_hud.GatherFilterEmptyVisible;
            }

            return _hud.GatherFilter == key && pressedOk && countOk;
        }

        bool tabsOk = TabsCheck(1, "ready", readyCount)
            && TabsCheck(2, "cooldown", cooldownCount)
            && TabsCheck(3, "closed", closedCount);
        _hud.PressGatherFilter(0);
        tabsOk &= _hud.GatherFilter == string.Empty
            && _hud.GatherFilterPressedAt(0)
            && !_hud.GatherFilterPressedAt(1)
            && !_hud.GatherFilterPressedAt(2)
            && !_hud.GatherFilterPressedAt(3)
            && _hud.GatherVisibleRowCount == total
            && !_hud.GatherFilterEmptyVisible;

        // filter：逐条核对行显隐（只读 Validate），每行可用性/文案、全表可采数与标题不随筛选变化。
        bool rowsMatchBaselineOk = true;
        bool StateFilterCheck(string key, int expectedCount)
        {
            _hud.SetGatherFilter(key);
            bool ok = _hud.GatherFilter == key
                && _hud.GatherVisibleRowCount == expectedCount
                && _hud.GatherRowCount == total
                && _hud.GatherReadyCount == readyCount
                && title.Text == expectedTitle;
            for (int i = 0; i < total; i++)
            {
                ok &= _hud.GatherRowVisible(nodeIds[i]) == (states[i] == key);
                rowsMatchBaselineOk &= _hud.GatherEnabled(nodeIds[i]) == baselineEnabled[i]
                    && _hud.GatherRowText(nodeIds[i]) == baselineText[i];
            }

            return ok;
        }

        bool filterOk = StateFilterCheck("ready", readyCount)
            && StateFilterCheck("cooldown", cooldownCount)
            && StateFilterCheck("closed", closedCount)
            && rowsMatchBaselineOk;
        _hud.SetGatherFilter("invalid_key");
        filterOk &= _hud.GatherFilter == string.Empty
            && _hud.GatherVisibleRowCount == total
            && _hud.GatherRowCount == total;
        _hud.SetGatherFilter("  ");
        filterOk &= _hud.GatherFilter == string.Empty
            && _hud.GatherVisibleRowCount == total;

        // batch：「全部采集」可用性只看全表可采数，不随筛选档变化；不按按钮避免改状态。
        bool batchOk = true;
        string[] allKeys = { string.Empty, "ready", "cooldown", "closed" };
        for (int i = 0; i < allKeys.Length; i++)
        {
            _hud.SetGatherFilter(allKeys[i]);
            batchOk &= _hud.GatherAllEnabled == (_hud.GatherReadyCount > 0)
                && _hud.GatherReadyCount == readyCount
                && title.Text == expectedTitle
                && _hud.GatherAllLabel == "全部采集";
        }

        // empty：筛选空态挂在 GatherPanel 自身、不进 GatherRows；在线有几个零行档就逐个验证它。
        Control? filterEmptyNode = _hud.GetNodeOrNull<Control>(
            panelPath + "/EmptyStateFilter");
        int zeroTabIndex = -1;
        string zeroTabKey = string.Empty;
        if (readyCount == 0 && total > 0)
        {
            zeroTabIndex = 1;
            zeroTabKey = "ready";
        }
        else if (cooldownCount == 0 && total > 0)
        {
            zeroTabIndex = 2;
            zeroTabKey = "cooldown";
        }
        else if (closedCount == 0 && total > 0)
        {
            zeroTabIndex = 3;
            zeroTabKey = "closed";
        }

        bool emptyOk = filterEmptyNode is EmptyState
            && panel is not null
            && filterEmptyNode.GetParent() == panel
            && rows is not null
            && rows.GetNodeOrNull("EmptyStateFilter") is null
            && rows.GetChildCount() == total
            && _hud.GatherFilterEmptyText == "这一类还没有采集点"
            && _hud.GatherFilterEmptyActionText == "看全部";
        if (zeroTabIndex >= 0)
        {
            _hud.SetGatherFilter(zeroTabKey);
            emptyOk &= filterEmptyNode is not null
                && filterEmptyNode.Visible
                && filterEmptyNode.IsVisibleInTree()
                && _hud.GatherFilterEmpty
                && _hud.GatherFilterEmptyVisible
                && _hud.GatherVisibleRowCount == 0;
            _hud.SetGatherFilter(string.Empty);
            emptyOk &= filterEmptyNode is not null
                && !filterEmptyNode.Visible
                && !_hud.GatherFilterEmpty
                && !_hud.GatherFilterEmptyVisible
                && _hud.GatherVisibleRowCount == total;
        }
        else
        {
            emptyOk &= filterEmptyNode is not null
                && !filterEmptyNode.Visible
                && !_hud.GatherFilterEmpty
                && !_hud.GatherFilterEmptyVisible;
        }

        // action：筛选空态「看全部」只复位状态筛选回「全部」。
        bool actionOk = true;
        if (zeroTabIndex >= 0)
        {
            _hud.SetGatherFilter(zeroTabKey);
            _hud.PressGatherFilterEmptyAction();
            actionOk = _hud.GatherFilter == string.Empty
                && _hud.GatherFilterPressedAt(0)
                && !_hud.GatherFilterPressedAt(1)
                && !_hud.GatherFilterPressedAt(2)
                && !_hud.GatherFilterPressedAt(3)
                && _hud.GatherVisibleRowCount == _hud.GatherRowCount
                && _hud.GatherRowCount == total
                && !_hud.GatherFilterEmpty
                && !_hud.GatherFilterEmptyVisible;
        }

        bool noCommandOk = NoCommandUnchanged();

        // restore：复位筛选并收面板。
        _hud.SetGatherFilter(string.Empty);
        _hud.RefreshGathering();
        bool restoreOk = _hud.GatherFilter == string.Empty
            && _hud.GatherFilterPressedAt(0)
            && _hud.GatherVisibleRowCount == total
            && _hud.GatherRowCount == total
            && !_hud.GatherFilterEmpty
            && !_hud.GatherFilterEmptyVisible
            && title.Text == expectedTitle;
        _hud.CloseGathering();
        restoreOk &= !_hud.GatherPanelOpen;
        noCommandOk &= NoCommandUnchanged();

        _simHost.Gathered -= OnGathered;

        bool ok = fieldOk
            && tabsOk
            && filterOk
            && batchOk
            && emptyOk
            && actionOk
            && noCommandOk
            && restoreOk;
        report = "gatherFilter: field=" + fieldOk
            + " tabs=" + tabsOk
            + " filter=" + filterOk
            + " batch=" + batchOk
            + " empty=" + emptyOk
            + " action=" + actionOk
            + " noCommand=" + noCommandOk
            + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        return ok;
    }
}
