namespace Funfun.Sim.Content;

/// <summary>
/// 技能商店配置（<c>skill_shop.json</c>）：货架槽位、自动刷新周期、手动刷新费与稀有度权重。
/// </summary>
/// <remarks>
/// <para>货架在创建新档时首次上架，之后每 <see cref="RefreshTicks"/> 个 tick 自动重掷一次。
/// <see cref="Commands.BuySkill"/> 买下槽位上的技能，<see cref="Commands.RefreshSkillShop"/> 付费立即重掷。</para>
/// <para>抽取是确定性的：同一份内容、同一个刷新序号得到同一组货架。已拥有的技能不上架，
/// <see cref="SkillDef.Weight"/> 为 0 的技能也不上架；可上架的技能不足槽位数时多余的槽位留空。</para>
/// </remarks>
public sealed record SkillShopDef
{
    /// <summary>货架槽位数（≥ 1）。</summary>
    public int SlotCount { get; init; } = 3;

    /// <summary>自动刷新周期（tick，> 0；默认 1440，即默认时间参数下的一个月）。</summary>
    public long RefreshTicks { get; init; } = 1440;

    /// <summary>手动刷新费用（≥ 0；0 = 免费）。</summary>
    public long RefreshCost { get; init; }

    /// <summary>
    /// 稀有度权重（固定 3 项，依次普通 / 稀有 / 传说）：上架权重 = <see cref="SkillDef.Weight"/>
    /// × 本项 ÷ 10000；0 表示该稀有度不上架。
    /// </summary>
    public IReadOnlyList<int> RarityWeightBp { get; init; } = [10000, 4000, 1000];
}
