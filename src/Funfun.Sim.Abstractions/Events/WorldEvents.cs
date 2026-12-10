using Funfun.Sim.Ecs;

namespace Funfun.Sim.Events;

/// <summary>月末财务结算。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="MonthIndex">结算的月序号。</param>
/// <param name="Wages">工资总额。</param>
/// <param name="Upkeep">维护费总额。</param>
/// <param name="Unpaid">因余额不足未扣的金额。</param>
/// <param name="GoldBefore">结算前余额。</param>
/// <param name="GoldAfter">结算后余额。</param>
public readonly record struct MonthlyFinanceSettled(
    long Tick,
    long Seq,
    int MonthIndex,
    long Wages,
    long Upkeep,
    long Unpaid,
    long GoldBefore,
    long GoldAfter) : ISimEvent;

/// <summary>结算了一个月的观光门票。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="MonthIndex">结算的月序号。</param>
/// <param name="Visitors">当月到访人次。</param>
/// <param name="Gold">门票收入。</param>
public readonly record struct TourismIncomePaid(long Tick, long Seq, int MonthIndex, int Visitors, long Gold) : ISimEvent;

/// <summary>触发了一次月度事件。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="EventHandle">月度事件句柄。</param>
/// <param name="Reward">事件奖励明细。</param>
public readonly record struct MonthlyEventTriggered(long Tick, long Seq, int EventHandle, RewardSummary Reward) : ISimEvent;

/// <summary>一条延迟事件到期。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="DelayHandle">延迟事件句柄。</param>
/// <param name="Reward">事件奖励明细。</param>
public readonly record struct DelayedEventFired(long Tick, long Seq, int DelayHandle, RewardSummary Reward) : ISimEvent;

/// <summary>作物产量榜年度结算。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="RankingHandle">榜单句柄。</param>
/// <param name="Rank">本年名次（1..100；0 = 未上榜）。</param>
/// <param name="BestRank">历史最佳名次。</param>
/// <param name="BonusGold">本年发放的档位奖励。</param>
public readonly record struct RankingCropSettled(
    long Tick,
    long Seq,
    int RankingHandle,
    int Rank,
    int BestRank,
    long BonusGold) : ISimEvent;

/// <summary>农场榜名次刷新。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="RankingHandle">榜单句柄。</param>
/// <param name="Rank">当前名次（1..999）。</param>
/// <param name="BestRank">历史最佳名次。</param>
/// <param name="BonusGold">本次发放的里程碑奖励。</param>
public readonly record struct RankingFarmImproved(
    long Tick,
    long Seq,
    int RankingHandle,
    int Rank,
    int BestRank,
    long BonusGold) : ISimEvent;

/// <summary>农场价值分年度结算。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="YearIndex">结算的年序号。</param>
/// <param name="Score">本年价值分。</param>
/// <param name="Rank">本年名次（1 = 第一）。</param>
/// <param name="BestScore">历史最佳价值分。</param>
/// <param name="TotalRanked">参与排名的总数（玩家 + 对手）。</param>
public readonly record struct FarmScoreSettled(
    long Tick,
    long Seq,
    int YearIndex,
    long Score,
    int Rank,
    long BestScore,
    int TotalRanked) : ISimEvent;

/// <summary>一名游客入园。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Visitor">游客实体。</param>
/// <param name="VisitorIndex">当天的到访序号。</param>
/// <param name="Satisfaction">入园满意度（0..100）。</param>
public readonly record struct VisitorArrived(
    long Tick,
    long Seq,
    EntityId Visitor,
    int VisitorIndex,
    int Satisfaction) : ISimEvent;

/// <summary>一名游客买了东西。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Visitor">游客实体。</param>
/// <param name="CropHandle">买走的作物句柄。</param>
/// <param name="Units">买走的单位数。</param>
/// <param name="Gold">零售收入。</param>
public readonly record struct VisitorPurchased(
    long Tick,
    long Seq,
    EntityId Visitor,
    int CropHandle,
    int Units,
    long Gold) : ISimEvent;

/// <summary>一名游客离园。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Visitor">已销毁的游客实体 id。</param>
/// <param name="SpentGold">本次消费金额。</param>
public readonly record struct VisitorDeparted(long Tick, long Seq, EntityId Visitor, long SpentGold) : ISimEvent;

/// <summary>事件日志追加了一条记录。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="LogHandle">日志模板句柄。</param>
/// <param name="Value">模板里的数值占位。</param>
public readonly record struct EventLogAppended(long Tick, long Seq, int LogHandle, long Value) : ISimEvent;

/// <summary>mod 系统改了金币。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="SystemId">mod 系统 id。</param>
/// <param name="GoldDelta">金币变化。</param>
public readonly record struct ModGoldChanged(long Tick, long Seq, string SystemId, long GoldDelta) : ISimEvent;

/// <summary>mod 系统销毁了一个实体。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="SystemId">mod 系统 id。</param>
/// <param name="Entity">已销毁的实体 id。</param>
public readonly record struct ModEntityDestroyed(long Tick, long Seq, string SystemId, EntityId Entity) : ISimEvent;

/// <summary>一个 mod 系统因运行期故障被永久禁用。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="SystemId">mod 系统 id。</param>
/// <param name="Reason">诊断文本。</param>
public readonly record struct ModSystemDisabled(long Tick, long Seq, string SystemId, string Reason) : ISimEvent;
