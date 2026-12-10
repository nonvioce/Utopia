namespace Funfun.Sim.Commands;

/// <summary>
/// 接下一条委托：期限从此刻起按委托的月数计算。
/// </summary>
/// <param name="RequestId">委托 id。</param>
/// <remarks>
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.RequestNotAvailable"/>。
/// </remarks>
public sealed record AcceptRequest(string RequestId) : ICommand;

/// <summary>
/// 向已接的委托交付指定数量的某种作物。
/// </summary>
/// <param name="RequestId">委托 id。</param>
/// <param name="CropId">作物 id。</param>
/// <param name="Units">交付数量（正数）。</param>
/// <remarks>
/// 扣货顺序：品质升序、冻结加价升序、实体 id 升序。交齐全部需求时结算奖励。
/// 成功：<see cref="CommandResult.Amount"/> = 实际交付数；交齐时 <see cref="CommandResult.GoldDelta"/> = 奖励。
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.RequestNotAccepted"/>、
/// <see cref="CommandError.CropNotRequested"/>、<see cref="CommandError.NothingToDeliver"/>、
/// <see cref="CommandError.NotEnoughStock"/>。
/// </remarks>
public sealed record DeliverRequest(string RequestId, string CropId, int Units) : ICommand;

/// <summary>
/// 向已接的委托交付所有还差的数量（按需求逐项交齐）。
/// </summary>
/// <param name="RequestId">委托 id。</param>
/// <remarks>
/// 成功：<see cref="CommandResult.Amount"/> = 实际交付总数；交齐时 <see cref="CommandResult.GoldDelta"/> = 奖励。
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.RequestNotAccepted"/>、
/// <see cref="CommandError.NothingToDeliver"/>。
/// </remarks>
public sealed record DeliverRequestAll(string RequestId) : ICommand;

/// <summary>
/// 交付当前的顾客订单。
/// </summary>
/// <remarks>
/// 先按顾客单价链算清总金额，再一次性扣货，没有中间态。
/// 成功：<see cref="CommandResult.GoldDelta"/> = 收入，<see cref="CommandResult.Amount"/> = 交付单位数。
/// 失败：<see cref="CommandError.NoActiveOrder"/>、<see cref="CommandError.OrderAlreadyFulfilled"/>、
/// <see cref="CommandError.NotEnoughStock"/>（<see cref="CommandResult.Required"/> = 缺口）。
/// </remarks>
public sealed record FulfillDelivery() : ICommand;

/// <summary>
/// 报名参加本月开放的评鉴，扣报名费。
/// </summary>
/// <param name="ContestId">评鉴 id。</param>
/// <remarks>
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.ContestNotOpen"/>、
/// <see cref="CommandError.InsufficientGold"/>。
/// </remarks>
public sealed record EnterContest(string ContestId) : ICommand;

/// <summary>
/// 提交本月评鉴作品：从仓库取指定数量的参赛作物（高品质优先），评分并结算奖金与名次。
/// </summary>
/// <param name="ContestId">评鉴 id。</param>
/// <remarks>
/// 成功：<see cref="CommandResult.GoldDelta"/> = 奖金，<see cref="CommandResult.Amount"/> = 名次（1 = 第一）。
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.NotEntered"/>、
/// <see cref="CommandError.AlreadyJudged"/>、<see cref="CommandError.NotEnoughProduce"/>。
/// </remarks>
public sealed record SubmitContest(string ContestId) : ICommand;

/// <summary>
/// 在剧情的当前节点选择一个选项。
/// </summary>
/// <param name="StoryId">剧情 id。</param>
/// <param name="ChoiceIndex">当前节点的选项下标（从 0 起）。</param>
/// <remarks>
/// 成功：<see cref="CommandResult.GoldDelta"/> = 剧情金币变化（余额不足时截断到 0），
/// <see cref="CommandResult.Amount"/> = 1 表示剧情已结束，0 表示还有后续节点。
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.StoryNotAvailable"/>、
/// <see cref="CommandError.StoryResolved"/>、<see cref="CommandError.InvalidChoice"/>。
/// </remarks>
public sealed record ChooseStory(string StoryId, int ChoiceIndex) : ICommand;
