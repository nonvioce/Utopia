using Funfun.Sim.Ecs;

namespace Funfun.Sim.Commands;

/// <summary>
/// 购买一张执照，解锁它覆盖的作物、建筑或配方。
/// </summary>
/// <param name="LicenseId">执照 id。</param>
/// <remarks>
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.AlreadyUnlocked"/>、
/// <see cref="CommandError.InsufficientGold"/>。
/// </remarks>
public sealed record PurchaseLicense(string LicenseId) : ICommand;

/// <summary>
/// 完成一项研究。
/// </summary>
/// <param name="ResearchId">研究 id。</param>
/// <remarks>
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.AlreadyUnlocked"/>、
/// <see cref="CommandError.PrerequisiteNotMet"/>、<see cref="CommandError.InsufficientGold"/>。
/// </remarks>
public sealed record PurchaseResearch(string ResearchId) : ICommand;

/// <summary>
/// 开放一处场所（满足开放条件后付费开放）。
/// </summary>
/// <param name="PlaceId">场所 id。</param>
/// <remarks>
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.ConditionsNotMet"/>、
/// <see cref="CommandError.AlreadyOpened"/>、<see cref="CommandError.InsufficientGold"/>。
/// </remarks>
public sealed record OpenPlace(string PlaceId) : ICommand;

/// <summary>
/// 入股一家公司；已入股且该公司允许追加入股时再次购买会增加份额并涨价。
/// </summary>
/// <param name="InvestmentId">投资 id。</param>
/// <remarks>
/// 成功：<see cref="CommandResult.GoldDelta"/> = -本次入股金额，<see cref="CommandResult.Amount"/> = 累计份额。
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.AlreadyInvested"/>、
/// <see cref="CommandError.InsufficientGold"/>。
/// </remarks>
public sealed record PurchaseInvestment(string InvestmentId) : ICommand;

/// <summary>
/// 直接授予一项技能（系统与调试入口）。
/// </summary>
/// <param name="SkillId">技能 id。</param>
/// <remarks>
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.SkillAlreadyGranted"/>。
/// </remarks>
public sealed record GrantSkill(string SkillId) : ICommand;

/// <summary>
/// 从技能商店的货架上买下一项技能并立即生效。
/// </summary>
/// <param name="SkillId">技能 id。</param>
/// <remarks>
/// 成功：<see cref="CommandResult.GoldDelta"/> = -售价，<see cref="CommandResult.Entity"/> = 售出的货架槽位实体，
/// <see cref="CommandResult.Amount"/> = 槽位下标。槽位售出后保持「已售」直到下一次刷新。
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.SkillAlreadyGranted"/>、
/// <see cref="CommandError.SkillNotInShop"/>、<see cref="CommandError.InsufficientGold"/>。
/// </remarks>
public sealed record BuySkill(string SkillId) : ICommand;

/// <summary>
/// 付费立即重掷技能商店的货架，不等待自动刷新。
/// </summary>
/// <remarks>
/// 成功：<see cref="CommandResult.GoldDelta"/> = -刷新费，<see cref="CommandResult.Amount"/> = 本次上架的技能数。
/// 失败：<see cref="CommandError.InsufficientGold"/>。
/// </remarks>
public sealed record RefreshSkillShop() : ICommand;

/// <summary>
/// 登记一次图鉴发现（系统与调试入口；正常玩法在收获、产出、赠礼时自动登记）。
/// </summary>
/// <param name="BibleId">图鉴条目 id。</param>
/// <param name="Count">累计次数增量（正数）。</param>
/// <remarks>
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.InvalidArgument"/>。
/// </remarks>
public sealed record DiscoverBibleEntry(string BibleId, int Count = 1) : ICommand;

/// <summary>
/// 立即检查全部观光点的发现条件，把满足条件的标记为已发现。
/// </summary>
/// <remarks>
/// 成功：<see cref="CommandResult.Amount"/> = 本次新发现的观光点数。
/// </remarks>
public sealed record DiscoverTours() : ICommand;

/// <summary>
/// 执行一次观光：按当前局面评分并发放奖励。
/// </summary>
/// <param name="TourId">观光点 id。</param>
/// <remarks>
/// 成功：<see cref="CommandResult.GoldDelta"/> = 奖励金币减去执行费的净额，
/// <see cref="CommandResult.Amount"/> = 本次评分。
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.TourNotFound"/>、
/// <see cref="CommandError.TourOnCooldown"/>、<see cref="CommandError.InsufficientGold"/>。
/// </remarks>
public sealed record ExecuteTour(string TourId) : ICommand;
