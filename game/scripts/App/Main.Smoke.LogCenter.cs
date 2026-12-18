using System;
using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Sim;
#if DEBUG
using Funfun.Game.DevSim;
#endif

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 20 / 21 批 smoke：事件日志、分类筛选与未读红点。
    /// 由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs。
    /// </summary>
    private bool RunLogSmoke(out string report)
    {
        // 第 20 / 21 批 smoke：事件日志、分类筛选与未读红点（由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs）。
        bool logOk = false;
        int logInitialCount = 0;
        int logAfterHarvest = 0;
        int logAfterSell = 0;
        int logCappedCount = 0;
        int logMax = 0;
        long logHarvestValue = -1;
        long logSellValue = -1;
        long logSellIncome = -1;
        bool logSeqOk = false;
        bool logDayOk = false;
        bool logHarvestOk = false;
        bool logSellOk = false;
        bool logCapOk = false;
        bool logSaveOk = false;
        bool logHudOk = false;
        int logHudRows = 0;
        string logHudTop = string.Empty;
        bool logHudActionOk = false;
        int logHudNewestHandle = -1;
        long logHudNewestSeq = -1;
        // —— 第 21 批：日志分类筛选 + 未读红点 ——
        int logFilterTabs = 0;
        int logFilterMarketRows = 0;
        string logFilterMarketTop = string.Empty;
        bool logFilterMarketOk = false;
        bool logFilterNoneOk = false;
        bool logFilterReadOnlyOk = false;
        int logUnreadCount = -1;
        string logUnreadText = string.Empty;
        bool logUnreadOk = false;
        bool logUnreadZeroOk = false;
        bool logUnreadTextOk = false;
#if DEBUG
        if (_factory is not null && _content is not null)
        {
            ISimulation logSim = _factory.CreateNew(
                _content,
                new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
            logMax = DevSimulation.MaxLogEntries;

            // 1) 开局预种日志：非空、Seq 严格递增、DayIndex 与日历一致。
            List<EventLogEntry> initialLogs = SortedLogs(logSim);
            logInitialCount = initialLogs.Count;
            logSeqOk = initialLogs.Count > 0;
            logDayOk = initialLogs.Count > 0;
            for (int i = 0; i < initialLogs.Count; i++)
            {
                logSeqOk &= i == 0
                    ? initialLogs[i].Seq > 0
                    : initialLogs[i].Seq > initialLogs[i - 1].Seq;
                logDayOk &= initialLogs[i].DayIndex == logSim.Calendar.DayIndex(logSim.Tick);
            }

            logSim.Content.EventLogs.TryGet("log_harvested", out _, out int logHandleHarvested);
            logSim.Content.EventLogs.TryGet("log_sold", out _, out int logHandleSold);

            // 2) 收一株成熟地 → 条数 +1；最新一条是 log_harvested，Value = units。
            EntityId logPlot = EntityId.None;
            foreach (EntityId entity in logSim.World.EntitiesWith<Crop>())
            {
                if (logSim.World.TryGet(entity, out Crop logCrop) && logCrop.Mature)
                {
                    logPlot = entity;
                    break;
                }
            }

            if (!logPlot.IsNone)
            {
                Crop logCrop = logSim.World.Get<Crop>(logPlot);
                string logCropId = logSim.Content.Crops[logCrop.CropHandle].Id;
                int harvestBefore = logSim.World.Count<EventLogEntry>();
                CommandResult logHarvest = logSim.Execute(new HarvestPlot(logPlot));
                logAfterHarvest = logSim.World.Count<EventLogEntry>();
                if (TryLatestLog(logSim, out EventLogEntry harvestedLog))
                {
                    logHarvestValue = harvestedLog.Value;
                    logHarvestOk = logHarvest.IsSuccess
                        && logAfterHarvest == harvestBefore + 1
                        && harvestedLog.LogHandle == logHandleHarvested
                        && harvestedLog.Value == logHarvest.Amount;
                }

                // 3) 卖 1 单位 → 最新一条是 log_sold，Value = 实际收入。
                long logGoldBefore = GoldOf(logSim);
                int sellBefore = logSim.World.Count<EventLogEntry>();
                CommandResult logSell = logSim.Execute(new SellCrop(logCropId, 1));
                logAfterSell = logSim.World.Count<EventLogEntry>();
                long logGoldAfter = GoldOf(logSim);
                logSellIncome = logGoldAfter - logGoldBefore;
                if (TryLatestLog(logSim, out EventLogEntry soldLog))
                {
                    logSellValue = soldLog.Value;
                    logSellOk = logSell.IsSuccess
                        && logAfterSell == sellBefore + 1
                        && soldLog.LogHandle == logHandleSold
                        && soldLog.Value == logSellIncome;
                }
            }

            // 4) 连续触发（把空地块全部种满，每次成功都写一条日志）→
            //    条数不超过上限，最旧 Seq 被淘汰，Seq 仍严格递增。
            long oldestSeq = initialLogs.Count > 0 ? initialLogs[0].Seq : 0;
            logSim.Execute(new GrantGold(1000000));
            int logTriggers = 0;
            foreach (EntityId plot in logSim.World.EntitiesWith<Soil>())
            {
                if (logSim.World.Has<Crop>(plot))
                {
                    continue;
                }

                if (logSim.Execute(new PlantCrop(plot, "carrot")).IsSuccess)
                {
                    logTriggers++;
                }
            }

            List<EventLogEntry> cappedLogs = SortedLogs(logSim);
            logCappedCount = cappedLogs.Count;
            bool logIncreasing = cappedLogs.Count > 0;
            bool oldestGone = true;
            for (int i = 0; i < cappedLogs.Count; i++)
            {
                logIncreasing &= i == 0
                    ? cappedLogs[i].Seq > oldestSeq
                    : cappedLogs[i].Seq > cappedLogs[i - 1].Seq;
                oldestGone &= cappedLogs[i].Seq != oldestSeq;
            }

            logCapOk = logTriggers >= DevSimulation.MaxLogEntries
                && logCappedCount <= DevSimulation.MaxLogEntries
                && cappedLogs.Count == DevSimulation.MaxLogEntries
                && logIncreasing
                && oldestGone;

            // 5) 存档往返：条数、min/max Seq 与一条抽样完全一致。
            string logSaveText = logSim.Save();
            SimulationLoadResult logLoad = _factory.Load(
                _content,
                logSaveText,
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (logLoad.IsSuccess && logLoad.Simulation is not null)
            {
                List<EventLogEntry> copyLogs = SortedLogs(logLoad.Simulation);
                bool sampleOk = false;
                if (cappedLogs.Count > 0 && copyLogs.Count == cappedLogs.Count)
                {
                    EventLogEntry sample = cappedLogs[cappedLogs.Count / 2];
                    for (int i = 0; i < copyLogs.Count; i++)
                    {
                        if (copyLogs[i].Seq != sample.Seq)
                        {
                            continue;
                        }

                        sampleOk = copyLogs[i].LogHandle == sample.LogHandle
                            && copyLogs[i].DayIndex == sample.DayIndex
                            && copyLogs[i].Value == sample.Value;
                        break;
                    }
                }

                logSaveOk = sampleOk
                    && copyLogs.Count == cappedLogs.Count
                    && copyLogs.Count > 0
                    && copyLogs[0].Seq == cappedLogs[0].Seq
                    && copyLogs[^1].Seq == cappedLogs[^1].Seq;
            }

            // 6) Hud 语义：行数取 min(20, Count)，首行以「第 」开头且包含最新 Value；
            //    关闭后 LogOpen=false；再开不累积旧行。
            logHudActionOk = _simHost.TrySell("carrot", 1);
            int hudLogCount = _simHost.Simulation.World.Count<EventLogEntry>();
            int expectedHudRows = Math.Min(20, hudLogCount);
            EventLogEntry newestLog = default;
            bool hasNewest = TryLatestLog(_simHost.Simulation, out newestLog);
            logHudNewestHandle = hasNewest ? newestLog.LogHandle : -1;
            logHudNewestSeq = hasNewest ? newestLog.Seq : -1;
            _hud.OpenLog();
            bool logOpened = _hud.LogOpen;
            logHudRows = _hud.LogRowCount;
            logHudTop = _hud.LogTopText;
            bool logTopOk = hasNewest
                && logHudTop.StartsWith("第 ", StringComparison.Ordinal)
                && logHudTop.Contains(newestLog.Value.ToString());
            _hud.CloseLog();
            bool logClosed = !_hud.LogOpen;
            _hud.OpenLog();
            bool logRebuilt = _hud.LogRowCount == expectedHudRows;
            _hud.CloseLog();
            logHudOk = logOpened
                && logHudActionOk
                && logHudRows == expectedHudRows
                && logTopOk
                && logClosed
                && logRebuilt;

            // —— 第 21 批：日志分类筛选 + 未读红点（只读契约字段，命令全走 SimHost）——
            int logCountBeforeFilter = _simHost.Simulation.World.Count<EventLogEntry>();
            _hud.OpenLog();
            logFilterTabs = _hud.LogFilterTabs;
            bool logFilterTabsOk = logFilterTabs == 5 && _hud.LogFilter == string.Empty;

            // 市场类条数与最新一条模板文本（与面板同一套 {0} 替换规则）。
            IContentTable<EventLogDef> logDefs = _simHost.Simulation.Content.EventLogs;
            int marketCount = 0;
            EventLogEntry newestMarket = default;
            bool hasMarket = false;
            foreach (EntityId entity in _simHost.Simulation.World.EntitiesWith<EventLogEntry>())
            {
                if (!_simHost.Simulation.World.TryGet(entity, out EventLogEntry entry)
                    || !logDefs.Contains(entry.LogHandle)
                    || logDefs[entry.LogHandle].Kind != "market")
                {
                    continue;
                }

                marketCount++;
                if (!hasMarket || entry.Seq > newestMarket.Seq)
                {
                    newestMarket = entry;
                    hasMarket = true;
                }
            }

            _hud.SetLogFilter("market");
            logFilterMarketRows = _hud.LogRowCount;
            logFilterMarketTop = _hud.LogTopText;
            string newestMarketText = hasMarket
                ? ResolveLogText(logDefs[newestMarket.LogHandle], newestMarket.Value)
                : string.Empty;
            logFilterMarketOk = hasMarket
                && _hud.LogFilter == "market"
                && logFilterMarketRows == Math.Min(20, marketCount)
                && logFilterMarketTop.Contains(newestMarketText);

            // 未知分类 → 空态（图标+说明+下一步「看全部」）；点下一步后恢复全量行数。
            _hud.SetLogFilter("nonexistent_kind");
            bool logFilterNoneRow = _hud.LogRowCount == 0
                && _hud.LogEmptyVisible
                && _hud.LogEmptyMessage == "这一类还没有记录"
                && _hud.LogEmptyActionText == "看全部";
            bool logFilterEmptyAction = _hud.PressLogEmptyAction();
            logFilterNoneRow &= logFilterEmptyAction && _hud.LogFilter == string.Empty;
            _hud.SetLogFilter(string.Empty);
            int logAllCount = _simHost.Simulation.World.Count<EventLogEntry>();
            bool logFilterRestored = _hud.LogFilter == string.Empty
                && _hud.LogRowCount == Math.Min(20, logAllCount);
            logFilterNoneOk = logFilterNoneRow && logFilterRestored;
            // 开合面板、切 tab 都不写世界：条数必须与操作前一致。
            logFilterReadOnlyOk = logAllCount == logCountBeforeFilter;
            logFilterMarketOk &= logFilterTabsOk;

            // 未读：卖 1 单位 → 1；再收 1 株 → 2；打开面板清零，没新记录不涨。
            _hud.CloseLog();
            _hud.MarkLogsSeen();
            bool logUnreadZero = !_hud.UnreadVisible && _hud.UnreadCount == 0;
            string unreadSellCrop = FindSellableCrop(_simHost.Simulation);
            bool unreadSold = unreadSellCrop.Length > 0 && _simHost.TrySell(unreadSellCrop, 1);
            _hud.RefreshLogBadge();
            bool logUnreadOne = unreadSold
                && _hud.UnreadCount == 1
                && _hud.UnreadVisible
                && _hud.UnreadText == "1";

            bool unreadHarvested = false;
            foreach (EntityId entity in _simHost.Simulation.World.EntitiesWith<Crop>())
            {
                if (_simHost.Simulation.World.TryGet(entity, out Crop unreadCrop) && unreadCrop.Mature)
                {
                    unreadHarvested = _simHost.TryHarvest(entity.Value);
                    break;
                }
            }

            _hud.RefreshLogBadge();
            bool logUnreadTwo = unreadHarvested && _hud.UnreadCount == 2;
            logUnreadOk = logUnreadOne && logUnreadTwo;

            _hud.OpenLog();
            bool logUnreadCleared = _hud.UnreadCount == 0 && !_hud.UnreadVisible;
            _hud.RefreshLogBadge();
            bool logUnreadStay = _hud.UnreadCount == 0 && !_hud.UnreadVisible;
            logUnreadZeroOk = logUnreadZero && logUnreadCleared && logUnreadStay;

            // 红点文本上限：连续买道具造 10 条以上真实日志，必须显示「9+」。
            _simHost.Simulation.Execute(new GrantGold(1000000));
            int unreadTriggers = 0;
            for (int i = 0; i < 12; i++)
            {
                string buyId = FindBuyableItem(_simHost.Simulation);
                if (buyId.Length == 0 || !_simHost.TryBuyItem(buyId))
                {
                    break;
                }

                unreadTriggers++;
            }

            _hud.RefreshLogBadge();
            logUnreadCount = _hud.UnreadCount;
            logUnreadText = _hud.UnreadText;
            logUnreadTextOk = unreadTriggers >= 10
                && _hud.UnreadCount == unreadTriggers
                && logUnreadText == "9+";
            _hud.CloseLog();
        }
#endif
        logOk = logInitialCount > 0
            && logSeqOk
            && logDayOk
            && logHarvestOk
            && logSellOk
            && logCapOk
            && logSaveOk
            && logHudOk
            && logFilterMarketOk
            && logFilterNoneOk
            && logFilterReadOnlyOk
            && logUnreadOk
            && logUnreadZeroOk
            && logUnreadTextOk;
        report = "log: initial=" + logInitialCount
        + " seqOk=" + logSeqOk + " dayOk=" + logDayOk
        + " harvest=" + logAfterHarvest + " value=" + logHarvestValue
        + " sell=" + logAfterSell + " income=" + logSellIncome + " value=" + logSellValue
        + " harvestOk=" + logHarvestOk + " sellOk=" + logSellOk + "\n"
        + "logCap: count=" + logCappedCount + "/" + logMax
        + " capOk=" + logCapOk + " saveOk=" + logSaveOk + "\n"
        + "logHud: rows=" + logHudRows + " top=" + logHudTop
        + " actionOk=" + logHudActionOk + " newest=" + logHudNewestHandle + "#" + logHudNewestSeq
        + " hudOk=" + logHudOk + " logOk=" + logOk + "\n"
        + "logFilter: tabs=" + logFilterTabs + " marketRows=" + logFilterMarketRows
        + " marketTop=" + logFilterMarketTop
        + " marketOk=" + logFilterMarketOk + " noneOk=" + logFilterNoneOk
        + " readOnlyOk=" + logFilterReadOnlyOk + "\n"
        + "logUnread: count=" + logUnreadCount + " text=" + logUnreadText
        + " unreadOk=" + logUnreadOk + " zeroOk=" + logUnreadZeroOk
        + " textOk=" + logUnreadTextOk + "\n";
        return logOk;
    }
}
