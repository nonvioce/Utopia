using Funfun.Sim.Ecs;

namespace Funfun.Sim.Events;

/// <summary>解锁了一张执照。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="LicenseHandle">执照句柄。</param>
public readonly record struct LicensePurchased(long Tick, long Seq, int LicenseHandle) : ISimEvent;

/// <summary>完成了一项研究。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="ResearchHandle">研究句柄。</param>
public readonly record struct ResearchPurchased(long Tick, long Seq, int ResearchHandle) : ISimEvent;

/// <summary>开放了一处场所。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="PlaceHandle">场所句柄。</param>
public readonly record struct PlaceOpened(long Tick, long Seq, int PlaceHandle) : ISimEvent;

/// <summary>入股了一家公司。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="InvestmentHandle">投资句柄。</param>
/// <param name="Shares">入股后的累计份额。</param>
/// <param name="Cost">本次入股金额（正数）。</param>
public readonly record struct InvestmentPurchased(
    long Tick,
    long Seq,
    int InvestmentHandle,
    int Shares,
    long Cost) : ISimEvent;

/// <summary>收到一笔投资分红。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="InvestmentHandle">投资句柄。</param>
/// <param name="MonthIndex">结算的月序号。</param>
/// <param name="Gold">分红金额。</param>
public readonly record struct InvestmentDividendPaid(
    long Tick,
    long Seq,
    int InvestmentHandle,
    int MonthIndex,
    long Gold) : ISimEvent;

/// <summary>登记了一次图鉴发现。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="BibleHandle">图鉴句柄。</param>
/// <param name="FirstTime">是否首次发现。</param>
/// <param name="Count">累计次数。</param>
public readonly record struct BibleDiscovered(long Tick, long Seq, int BibleHandle, bool FirstTime, int Count) : ISimEvent;

/// <summary>获得了一项技能。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="SkillHandle">技能句柄。</param>
/// <param name="Paid">是否付费购买（否则是系统授予）。</param>
/// <param name="Price">购买价；系统授予时为 0。</param>
public readonly record struct SkillGranted(long Tick, long Seq, int SkillHandle, bool Paid, long Price) : ISimEvent;

/// <summary>技能商店的货架刷新了。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Paid">是否付费手动刷新（否则是新档首次上架或到期自动刷新）。</param>
/// <param name="Cost">本次刷新扣的金币（自动刷新为 0）。</param>
/// <param name="Offers">本次上架的技能数。</param>
public readonly record struct SkillShopRefreshed(long Tick, long Seq, bool Paid, long Cost, int Offers) : ISimEvent;

/// <summary>首次发现一名角色。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="CharacterHandle">角色句柄。</param>
public readonly record struct CharacterDiscovered(long Tick, long Seq, int CharacterHandle) : ISimEvent;

/// <summary>一名角色到访。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="CharacterHandle">角色句柄。</param>
/// <param name="SatisfactionGain">本次增加的满足度进度。</param>
/// <param name="Level">到访后的满足等级。</param>
public readonly record struct CharacterVisited(
    long Tick,
    long Seq,
    int CharacterHandle,
    int SatisfactionGain,
    int Level) : ISimEvent;

/// <summary>发现了一个观光点。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="TourHandle">观光点句柄。</param>
public readonly record struct TourDiscovered(long Tick, long Seq, int TourHandle) : ISimEvent;

/// <summary>执行了一次观光。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="TourHandle">观光点句柄。</param>
/// <param name="Score">本次评分。</param>
/// <param name="Gold">奖励金币（已扣执行费）。</param>
/// <param name="ResearchPoints">奖励研究点（1 点折 1 金计入收入）。</param>
/// <param name="ItemHandle">奖励道具句柄；-1 表示没有。</param>
/// <param name="ItemUnits">奖励道具数量。</param>
public readonly record struct TourExecuted(
    long Tick,
    long Seq,
    int TourHandle,
    int Score,
    long Gold,
    int ResearchPoints,
    int ItemHandle,
    int ItemUnits) : ISimEvent;
