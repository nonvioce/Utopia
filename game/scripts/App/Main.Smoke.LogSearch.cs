using System;
using System.Collections.Generic;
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
    /// 第 91 项 smoke：事件日志关键词搜索框（行文本子串匹配 / 归一 / 分类 × 搜索叠加 /
    /// 搜索空态与清除 / 零命令副作用 / 未读不触发）。期望值全部从现场 sim 实体与内容表计算。
    /// </summary>
    private bool RunLogSearchSmoke(out string report)
    {
        ISimulation sim = _simHost.Simulation;
        _hud.OpenLog();
        _hud.SetLogFilter(string.Empty);
        _hud.ClearLogSearch();
        _hud.RefreshLog();

        const string logVBoxPath = "SafeMargin/VBox/InfoSlot/LogPanel/LogVBox";
        Control? filterRow = _hud.GetNodeOrNull<Control>(logVBoxPath + "/FilterRow");
        Control? searchRow = _hud.GetNodeOrNull<Control>(logVBoxPath + "/LogSearchRow");
        Control? logScroll = _hud.GetNodeOrNull<Control>(logVBoxPath + "/LogScroll");
        LineEdit? searchEdit = searchRow?.GetNodeOrNull<LineEdit>("LogSearchEdit");
        Button? searchClear = searchRow?.GetNodeOrNull<Button>("LogSearchClearButton");
        EventLogPanel logPanel = _hud.GetNode<EventLogPanel>(
            "SafeMargin/VBox/InfoSlot/LogPanel");

        bool fieldOk = searchRow is HBoxContainer
            && searchEdit is not null
            && searchClear is not null
            && searchClear is TouchTarget
            && searchEdit.PlaceholderText == "搜索记录"
            && searchClear.Text == "清除"
            && filterRow is not null
            && logScroll is not null
            && searchRow.GetParent() == filterRow.GetParent()
            && searchRow.GetIndex() > filterRow.GetIndex()
            && searchRow.GetIndex() < logScroll.GetIndex()
            && _hud.LogFilterTabs == 5;
        if (fieldOk)
        {
            SettleLogPanelLayoutForSmoke();
            Rect2 searchRect = searchRow!.GetGlobalRect();
            Rect2 filterRect = filterRow!.GetGlobalRect();
            Rect2 scrollRect = logScroll!.GetGlobalRect();
            fieldOk = searchRect.Size.X > 0f
                && searchRect.Size.Y > 0f
                && filterRect.Size.Y > 0f
                && scrollRect.Size.Y > 0f
                && searchRect.Position.Y >= filterRect.End.Y - 0.5f
                && searchRect.End.Y <= scrollRect.Position.Y + 0.5f;
        }

        IContentTable<EventLogDef> defs = sim.Content.EventLogs;

        string BodyOf(EventLogEntry entry) => defs.Contains(entry.LogHandle)
            ? ResolveLogText(defs[entry.LogHandle], entry.Value)
            : "记录 #" + entry.Seq;

        string RowText(EventLogEntry entry) =>
            "第 " + (entry.DayIndex + 1) + " 天 · " + BodyOf(entry);

        string KindOf(EventLogEntry entry) => defs.Contains(entry.LogHandle)
            ? (defs[entry.LogHandle].Kind ?? string.Empty)
            : string.Empty;

        List<EventLogEntry> Entries()
        {
            var list = new List<EventLogEntry>();
            foreach (EntityId entity in sim.World.EntitiesWith<EventLogEntry>())
            {
                if (sim.World.TryGet(entity, out EventLogEntry entry))
                {
                    list.Add(entry);
                }
            }

            list.Sort((a, b) => b.Seq.CompareTo(a.Seq));
            return list;
        }

        List<EventLogEntry> Expected(string kind, string query)
        {
            string normalizedQuery = (query ?? string.Empty).Trim().ToLowerInvariant();
            var result = new List<EventLogEntry>();
            List<EventLogEntry> all = Entries();
            for (int i = 0; i < all.Count; i++)
            {
                EventLogEntry entry = all[i];
                if (kind.Length > 0 && KindOf(entry) != kind)
                {
                    continue;
                }

                if (normalizedQuery.Length > 0
                    && !RowText(entry).ToLowerInvariant()
                        .Contains(normalizedQuery, StringComparison.Ordinal))
                {
                    continue;
                }

                result.Add(entry);
            }

            return result;
        }

        long MaxSeq()
        {
            long max = 0;
            foreach (EntityId entity in sim.World.EntitiesWith<EventLogEntry>())
            {
                if (sim.World.TryGet(entity, out EventLogEntry entry) && entry.Seq > max)
                {
                    max = entry.Seq;
                }
            }

            return max;
        }

        // 起手若现场尚无日志（非 debug 等场景），先用既有命令入口产一条真实日志；
        // 生成动作发生在基线捕获之前，不计入 noCommand 断言。
        if (Entries().Count == 0)
        {
            string sellCrop = FindSellableCrop(sim);
            if (sellCrop.Length > 0)
            {
                _simHost.TrySell(sellCrop, 1);
                _simHost.StepTicks(0);
                _hud.SetLogFilter(string.Empty);
                _hud.ClearLogSearch();
                _hud.RefreshLog();
            }
        }

        List<EventLogEntry> baselineEntries = Entries();
        int baselineRows = Math.Min(20, baselineEntries.Count);
        long baselineGold = GoldOf(sim);
        int baselineLogCount = sim.World.Count<EventLogEntry>();
        long baselineMaxSeq = MaxSeq();
        int baselineUnread = _hud.UnreadCount;
        bool baselineUnreadVisible = _hud.UnreadVisible;

        bool CommandStateUnchanged() => GoldOf(sim) == baselineGold
            && sim.World.Count<EventLogEntry>() == baselineLogCount
            && MaxSeq() == baselineMaxSeq
            && _hud.LogFilterTabs == 5;

        bool UnreadUnchanged() => _hud.UnreadCount == baselineUnread
            && _hud.UnreadVisible == baselineUnreadVisible;

        bool narrowOk = false;
        bool normalizeOk = false;
        bool comboOk = false;
        bool emptyOk = false;
        bool noCommandOk = CommandStateUnchanged();
        bool unreadOk = baselineUnread == 0 && !baselineUnreadVisible && UnreadUnchanged();
        bool restoreOk = false;

        if (baselineEntries.Count > 0)
        {
            // narrow：取已渲染首行正文前 2 字（不足取整段）作为查询，期望行数与首行现场计算。
            EventLogEntry sample = baselineEntries[0];
            for (int i = 0; i < baselineEntries.Count; i++)
            {
                if (BodyOf(baselineEntries[i]).Trim().Length > 0)
                {
                    sample = baselineEntries[i];
                    break;
                }
            }

            string sampleBody = BodyOf(sample).Trim();
            string source = sampleBody.Length > 0 ? sampleBody : RowText(sample);
            string query = source.Length >= 2 ? source.Substring(0, 2) : source;
            string normalizedQuery = query.Trim().ToLowerInvariant();
            List<EventLogEntry> narrowExpected = Expected(string.Empty, query);
            _hud.SetLogSearch(query);
            narrowOk = narrowExpected.Count > 0
                && _hud.LogSearch == normalizedQuery
                && _hud.LogSearchText == query
                && _hud.LogRowCount == Math.Min(20, narrowExpected.Count)
                && logPanel.FilteredTotal() == narrowExpected.Count
                && _hud.LogTopText == RowText(narrowExpected[0])
                && !_hud.LogSearchEmpty;
            noCommandOk &= CommandStateUnchanged();
            unreadOk &= UnreadUnchanged();

            // normalize：两侧空白 / 大小写归一后结果一致；纯空白与空串不过滤。
            string spacedQuery = "  " + query + "  ";
            _hud.SetLogSearch(spacedQuery);
            bool spacedOk = _hud.LogSearch == normalizedQuery
                && _hud.LogSearchText == spacedQuery
                && _hud.LogRowCount == Math.Min(20, narrowExpected.Count)
                && _hud.LogTopText == RowText(narrowExpected[0]);
            _hud.SetLogSearch(query.ToLowerInvariant());
            bool lowerOk = _hud.LogSearch == normalizedQuery
                && _hud.LogRowCount == Math.Min(20, narrowExpected.Count)
                && _hud.LogTopText == RowText(narrowExpected[0]);
            _hud.SetLogSearch(query.ToUpperInvariant());
            bool upperOk = _hud.LogSearch == normalizedQuery
                && _hud.LogRowCount == Math.Min(20, narrowExpected.Count)
                && _hud.LogTopText == RowText(narrowExpected[0]);
            _hud.SetLogSearch("   ");
            bool spacesBlankOk = _hud.LogSearch == string.Empty
                && _hud.LogRowCount == baselineRows
                && _hud.LogTopText == RowText(baselineEntries[0])
                && !_hud.LogSearchEmpty;
            _hud.SetLogSearch(string.Empty);
            bool emptyBlankOk = _hud.LogSearch == string.Empty
                && _hud.LogRowCount == baselineRows
                && _hud.LogTopText == RowText(baselineEntries[0]);
            normalizeOk = spacedOk && lowerOk && upperOk && spacesBlankOk && emptyBlankOk;
            noCommandOk &= CommandStateUnchanged();
            unreadOk &= UnreadUnchanged();

            // combo：取现场真实存在且至少有一条日志的 Kind，叠加该分类某条正文子串查询。
            string comboKind = string.Empty;
            string comboQuery = string.Empty;
            for (int i = 0; i < baselineEntries.Count; i++)
            {
                string kind = KindOf(baselineEntries[i]);
                string body = BodyOf(baselineEntries[i]).Trim();
                if (kind.Length > 0 && body.Length > 0)
                {
                    comboKind = kind;
                    comboQuery = body.Length >= 2 ? body.Substring(0, 2) : body;
                    break;
                }
            }

            string comboNormalized = comboQuery.Trim().ToLowerInvariant();
            List<EventLogEntry> comboExpected = Expected(comboKind, comboQuery);
            List<EventLogEntry> allWithCombo = Expected(string.Empty, comboQuery);
            _hud.SetLogFilter(comboKind);
            bool filterSetKeptSearch = _hud.LogFilter == comboKind
                && _hud.LogSearch == string.Empty;
            _hud.SetLogSearch(comboQuery);
            bool comboFilteredOk = comboKind.Length > 0
                && comboExpected.Count > 0
                && _hud.LogFilter == comboKind
                && _hud.LogSearch == comboNormalized
                && _hud.LogRowCount == Math.Min(20, comboExpected.Count)
                && logPanel.FilteredTotal() == comboExpected.Count
                && _hud.LogTopText == RowText(comboExpected[0]);
            _hud.SetLogFilter(string.Empty);
            bool filterSwitchKeptSearch = _hud.LogFilter == string.Empty
                && _hud.LogSearch == comboNormalized
                && _hud.LogRowCount == Math.Min(20, allWithCombo.Count)
                && _hud.LogTopText == RowText(allWithCombo[0]);
            _hud.SetLogFilter(comboKind);
            string spacedCombo = " " + comboQuery.ToUpperInvariant() + " ";
            _hud.SetLogSearch(spacedCombo);
            bool searchKeptFilter = _hud.LogFilter == comboKind
                && _hud.LogSearch == comboNormalized
                && _hud.LogRowCount == Math.Min(20, comboExpected.Count)
                && _hud.LogTopText == RowText(comboExpected[0]);
            _hud.SetLogSearch(string.Empty);
            _hud.SetLogFilter(string.Empty);
            comboOk = filterSetKeptSearch
                && comboFilteredOk
                && filterSwitchKeptSearch
                && searchKeptFilter;
            noCommandOk &= CommandStateUnchanged();
            unreadOk &= UnreadUnchanged();
        }

        // empty：搜索无命中空态 → 真实信号一键清除；不存在分类空态不回归。
        _hud.SetLogSearch("zzzz-no-match");
        bool searchEmptyOk = _hud.LogRowCount == 0
            && _hud.LogSearchEmpty
            && _hud.LogEmptyVisible
            && _hud.LogEmptyMessage == "没有匹配的记录"
            && _hud.LogEmptyActionText == "清除搜索";
        _hud.PressLogSearchClear();
        bool clearOk = _hud.LogSearch == string.Empty
            && _hud.LogSearchText == string.Empty
            && _hud.LogRowCount == baselineRows
            && !_hud.LogSearchEmpty
            && !_hud.LogEmptyVisible;
        _hud.SetLogFilter("__none__");
        bool categoryEmptyOk = _hud.LogFilter == "__none__"
            && _hud.LogRowCount == 0
            && _hud.LogEmptyVisible
            && _hud.LogEmptyMessage == "这一类还没有记录"
            && _hud.LogEmptyActionText == "看全部"
            && !_hud.LogSearchEmpty;
        bool categoryActionOk = _hud.PressLogEmptyAction()
            && _hud.LogFilter == string.Empty
            && _hud.LogRowCount == baselineRows
            && !_hud.LogEmptyVisible;
        _hud.SetLogFilter(string.Empty);
        emptyOk = searchEmptyOk && clearOk && categoryEmptyOk && categoryActionOk;
        noCommandOk &= CommandStateUnchanged();
        unreadOk &= UnreadUnchanged();

        // restore：清搜索 + 全部 + 刷新 + 关闭，避免影响后续 smoke 段。
        _hud.ClearLogSearch();
        _hud.SetLogFilter(string.Empty);
        _hud.RefreshLog();
        int restoredRows = _hud.LogRowCount;
        _hud.CloseLog();
        restoreOk = _hud.LogSearch == string.Empty
            && _hud.LogSearchText == string.Empty
            && !_hud.LogSearchEmpty
            && !_hud.LogOpen
            && _hud.LogFilter == string.Empty
            && restoredRows == baselineRows
            && !_hud.LogEmptyVisible
            && _hud.LogFilterTabs == 5;
        noCommandOk &= CommandStateUnchanged();
        unreadOk &= UnreadUnchanged();

        bool ok = fieldOk
            && narrowOk
            && normalizeOk
            && comboOk
            && emptyOk
            && noCommandOk
            && unreadOk
            && restoreOk;
        report = "logSearch: field=" + fieldOk
            + " narrow=" + narrowOk
            + " normalize=" + normalizeOk
            + " combo=" + comboOk
            + " empty=" + emptyOk
            + " noCommand=" + noCommandOk
            + " unread=" + unreadOk
            + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        return ok;
    }

    /// <summary>
    /// 无帧 smoke 环境下强制完成一次日志面板容器布局（仅测试夹具，不改生产几何/落点口径）。
    /// </summary>
    private void SettleLogPanelLayoutForSmoke()
    {
        Control safe = _hud.GetNode<Control>("SafeMargin");
        Control vbox = _hud.GetNode<Control>("SafeMargin/VBox");
        Control infoSlot = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot");
        Control panel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/LogPanel");
        Control logVBox = panel.GetNode<Control>("LogVBox");
        Control header = logVBox.GetNode<Control>("HeaderRow");
        Control filter = logVBox.GetNode<Control>("FilterRow");
        Control search = logVBox.GetNode<Control>("LogSearchRow");
        Control scroll = logVBox.GetNode<Control>("LogScroll");
        Control rows = scroll.GetNode<Control>("LogRows");
        safe.Notification((int)Container.NotificationSortChildren);
        vbox.Notification((int)Container.NotificationSortChildren);
        infoSlot.Notification((int)Container.NotificationSortChildren);
        panel.Notification((int)Container.NotificationSortChildren);
        logVBox.Notification((int)Container.NotificationSortChildren);
        header.Notification((int)Container.NotificationSortChildren);
        filter.Notification((int)Container.NotificationSortChildren);
        search.Notification((int)Container.NotificationSortChildren);
        scroll.Notification((int)Container.NotificationSortChildren);
        rows.UpdateMinimumSize();
        search.UpdateMinimumSize();
        filter.UpdateMinimumSize();
        scroll.UpdateMinimumSize();
        logVBox.UpdateMinimumSize();
        panel.UpdateMinimumSize();
    }
}
