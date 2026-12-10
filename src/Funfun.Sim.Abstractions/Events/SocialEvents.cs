namespace Funfun.Sim.Events;

/// <summary>
/// 一次奖励结算的明细（月度事件、延迟事件与剧情选项共用）。
/// </summary>
/// <param name="GoldDelta">金币变化（正数为收入）。</param>
/// <param name="GiftCropHandle">赠礼作物句柄；-1 表示没有赠礼。</param>
/// <param name="GiftUnits">赠礼单位数。</param>
/// <param name="WateredPlots">被补水的地块数。</param>
public readonly record struct RewardSummary(long GoldDelta, int GiftCropHandle, int GiftUnits, int WateredPlots);

/// <summary>生成了一张顾客订单。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="CustomerHandle">顾客句柄。</param>
/// <param name="CropHandle">订单作物句柄。</param>
/// <param name="Units">需求数量。</param>
public readonly record struct DeliveryOrderCreated(
    long Tick,
    long Seq,
    int CustomerHandle,
    int CropHandle,
    int Units) : ISimEvent;

/// <summary>顾客订单过期。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="CustomerHandle">顾客句柄。</param>
public readonly record struct DeliveryOrderExpired(long Tick, long Seq, int CustomerHandle) : ISimEvent;

/// <summary>顾客订单已交付。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="CustomerHandle">顾客句柄。</param>
/// <param name="CropHandle">交付作物句柄。</param>
/// <param name="Units">交付单位数。</param>
/// <param name="Gold">收入。</param>
public readonly record struct DeliveryOrderFulfilled(
    long Tick,
    long Seq,
    int CustomerHandle,
    int CropHandle,
    int Units,
    long Gold) : ISimEvent;

/// <summary>一条委托上架。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="RequestHandle">委托句柄。</param>
public readonly record struct RequestAppeared(long Tick, long Seq, int RequestHandle) : ISimEvent;

/// <summary>接下了一条委托。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="RequestHandle">委托句柄。</param>
/// <param name="DeadlineTick">截止 tick。</param>
public readonly record struct RequestAccepted(long Tick, long Seq, int RequestHandle, long DeadlineTick) : ISimEvent;

/// <summary>向委托交付了一批作物。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="RequestHandle">委托句柄。</param>
/// <param name="CropHandle">作物句柄。</param>
/// <param name="Units">交付数量。</param>
public readonly record struct RequestDelivered(
    long Tick,
    long Seq,
    int RequestHandle,
    int CropHandle,
    int Units) : ISimEvent;

/// <summary>委托交齐并结算奖励。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="RequestHandle">委托句柄。</param>
/// <param name="RewardGold">奖励金币。</param>
public readonly record struct RequestCompleted(long Tick, long Seq, int RequestHandle, long RewardGold) : ISimEvent;

/// <summary>委托过期。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="RequestHandle">委托句柄。</param>
public readonly record struct RequestExpired(long Tick, long Seq, int RequestHandle) : ISimEvent;

/// <summary>评鉴本月开放。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="ContestHandle">评鉴句柄。</param>
public readonly record struct ContestOpened(long Tick, long Seq, int ContestHandle) : ISimEvent;

/// <summary>报名参加评鉴。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="ContestHandle">评鉴句柄。</param>
/// <param name="Fee">报名费（正数）。</param>
public readonly record struct ContestEntered(long Tick, long Seq, int ContestHandle, long Fee) : ISimEvent;

/// <summary>评鉴作品已评分。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="ContestHandle">评鉴句柄。</param>
/// <param name="Score">玩家得分。</param>
/// <param name="Quality">参赛作物的平均品质。</param>
/// <param name="Rank">名次（1 = 第一）。</param>
/// <param name="PrizeGold">奖金。</param>
/// <param name="RivalCount">电脑参赛者数。</param>
/// <param name="Won">是否夺冠。</param>
public readonly record struct ContestJudged(
    long Tick,
    long Seq,
    int ContestHandle,
    int Score,
    int Quality,
    int Rank,
    long PrizeGold,
    int RivalCount,
    bool Won) : ISimEvent;

/// <summary>一条剧情到了出现月份。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="StoryHandle">剧情句柄。</param>
public readonly record struct StoryAvailable(long Tick, long Seq, int StoryHandle) : ISimEvent;

/// <summary>在剧情节点上做出了选择。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="StoryHandle">剧情句柄。</param>
/// <param name="NodeIndex">选择所在的节点下标。</param>
/// <param name="ChoiceIndex">选项下标。</param>
/// <param name="Reward">本次选择的奖励明细。</param>
public readonly record struct StoryChoiceMade(
    long Tick,
    long Seq,
    int StoryHandle,
    int NodeIndex,
    int ChoiceIndex,
    RewardSummary Reward) : ISimEvent;

/// <summary>剧情结束。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="StoryHandle">剧情句柄。</param>
public readonly record struct StoryResolved(long Tick, long Seq, int StoryHandle) : ISimEvent;
