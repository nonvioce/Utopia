namespace Funfun.Sim;

/// <summary>
/// 内置系统 id 与固定执行顺序：一个 tick 内按 <see cref="All"/> 的顺序依次执行。
/// </summary>
/// <remarks>
/// <para>顺序写死是确定性的前提：同一 tick 内的状态变化只取决于这个序列，与 mod 加载顺序无关。</para>
/// <para>mod 系统只能挂在某个内置系统的 <c>before:&lt;systemId&gt;</c> 或 <c>after:&lt;systemId&gt;</c>；
/// 同一挂点内按 <c>(priority, modId, systemId)</c> 排序。id 区分大小写。</para>
/// <para>玩家命令在调用时立即生效，不进 tick 队列，因此没有命令挂点；命令造成的变化从下一个 tick 起对 mod 系统可见。</para>
/// </remarks>
public static class SystemIds
{
    /// <summary>推进 tick、解析日历边界，产生日/月/年开始事件。</summary>
    public const string TimeAdvance = "time.advance";

    /// <summary>进入新周时结算天气与灾害。</summary>
    public const string WeatherWeek = "weather.week";

    /// <summary>每日害虫判定与到期清除。</summary>
    public const string PestDaily = "pest.daily";

    /// <summary>生成当天的顾客订单，过期昨天的订单。</summary>
    public const string DeliveryAdvance = "delivery.advance";

    /// <summary>委托上架与过期。</summary>
    public const string RequestRefresh = "request.refresh";

    /// <summary>评鉴月度重置与开放。</summary>
    public const string ContestRefresh = "contest.refresh";

    /// <summary>剧情到月上架。</summary>
    public const string StoryRefresh = "story.refresh";

    /// <summary>技能商店货架到期刷新。</summary>
    public const string SkillShopRefresh = "skillshop.refresh";

    /// <summary>月度事件触发。</summary>
    public const string EventMonthly = "event.monthly";

    /// <summary>延迟事件到期。</summary>
    public const string DelayedFire = "delayed.fire";

    /// <summary>水分周期结算、干旱与涝害累计与致死。</summary>
    public const string WaterSettle = "water.settle";

    /// <summary>道具加成的保持、衰减与移除。</summary>
    public const string CropBonus = "crop.bonus";

    /// <summary>工人找活与派工。</summary>
    public const string WorkerAssign = "worker.assign";

    /// <summary>工人与车辆移动（共用一张阻挡表），车辆到仓卸货。</summary>
    public const string WorkerMove = "worker.move";

    /// <summary>工人作业：播种、打理、收获与装车。</summary>
    public const string WorkerWork = "worker.work";

    /// <summary>工人午饭。</summary>
    public const string WorkerLunch = "worker.lunch";

    /// <summary>自然生长（世界里没有工人时由它推进作物）。</summary>
    public const string CropGrowth = "crop.growth";

    /// <summary>工地完工。</summary>
    public const string BuildingAdvance = "building.advance";

    /// <summary>加工产出入仓。</summary>
    public const string FactoryAdvance = "factory.advance";

    /// <summary>动物产出入仓。</summary>
    public const string AnimalAdvance = "animal.advance";

    /// <summary>采集点再生。</summary>
    public const string GatherRegrow = "gather.regrow";

    /// <summary>开园、游客到访、排队、购物与离园。</summary>
    public const string VisitorAdvance = "visitor.advance";

    /// <summary>角色到访。</summary>
    public const string CharacterAdvance = "character.advance";

    /// <summary>观光点发现。</summary>
    public const string TourDiscover = "tour.discover";

    /// <summary>月末财务、观光门票与投资分红。</summary>
    public const string EconomyMonthly = "economy.monthly";

    /// <summary>农场价值分、农场榜与作物产量榜结算。</summary>
    public const string RankingAdvance = "ranking.advance";

    /// <summary>全部内置系统 id，按执行顺序。</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        TimeAdvance,
        WeatherWeek,
        PestDaily,
        DeliveryAdvance,
        RequestRefresh,
        ContestRefresh,
        StoryRefresh,
        SkillShopRefresh,
        EventMonthly,
        DelayedFire,
        WaterSettle,
        CropBonus,
        WorkerAssign,
        WorkerMove,
        WorkerWork,
        WorkerLunch,
        CropGrowth,
        BuildingAdvance,
        FactoryAdvance,
        AnimalAdvance,
        GatherRegrow,
        VisitorAdvance,
        CharacterAdvance,
        TourDiscover,
        EconomyMonthly,
        RankingAdvance,
    ];

    /// <summary>是否是内置系统 id。</summary>
    public static bool IsBuiltIn(string systemId)
    {
        for (int i = 0; i < All.Count; i++)
        {
            if (string.Equals(All[i], systemId, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
