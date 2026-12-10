using System.Text.Json.Serialization;

namespace Funfun.Sim.Content;

/// <summary>月度事件（<c>events.json</c>）：每月触发一次。</summary>
public sealed record EventDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>事件正文（表现层用）。</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>金币变化（正数为收入）。</summary>
    public long GoldDelta { get; init; }

    /// <summary>赠礼作物 id；空表示没有赠礼。</summary>
    public string GiftCrop { get; init; } = string.Empty;

    /// <summary>赠礼单位数。</summary>
    public int GiftUnits { get; init; }

    /// <summary>是否给全田作物补满水分。</summary>
    public bool WaterAll { get; init; }

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>剧情（<c>stories.json</c>）：到月份后上架，玩家逐节点选择。</summary>
public sealed record StoryDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>标题。</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>出现的月序号。</summary>
    public int Month { get; init; }

    /// <summary>根层正文。</summary>
    public string Body { get; init; } = string.Empty;

    /// <summary>根层选项。</summary>
    public IReadOnlyList<StoryChoiceDef> Choices { get; init; } = [];

    /// <summary>分支节点（按声明顺序编号；状态里的节点下标 0 表示根层，n ≥ 1 表示第 n-1 项）。</summary>
    public IReadOnlyList<StoryNodeDef> Nodes { get; init; } = [];

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>剧情的一个分支节点。</summary>
/// <param name="Id">节点 id（选项的 <c>next</c> 指向它）。</param>
/// <param name="Body">节点正文。</param>
/// <param name="Choices">节点选项。</param>
public sealed record StoryNodeDef(string Id, string Body, IReadOnlyList<StoryChoiceDef> Choices);

/// <summary>剧情的一个选项。</summary>
public sealed record StoryChoiceDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>选项文本。</summary>
    public string Label { get; init; } = string.Empty;

    /// <summary>跳转的节点 id；空表示剧情到此结束。</summary>
    public string Next { get; init; } = string.Empty;

    /// <summary>金币变化（正数为收入；余额不足时截断）。</summary>
    public long GoldDelta { get; init; }

    /// <summary>赠礼作物 id；空表示没有赠礼。</summary>
    public string GiftCrop { get; init; } = string.Empty;

    /// <summary>赠礼单位数。</summary>
    public int GiftUnits { get; init; }

    /// <summary>是否给全田作物补满水分。</summary>
    public bool WaterAll { get; init; }
}

/// <summary>延迟事件的效果类型。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<DelayedEffect>))]
public enum DelayedEffect
{
    /// <summary>金币变化。</summary>
    [JsonStringEnumMemberName("gold")]
    Gold = 0,

    /// <summary>赠送作物（品质 0，并登记图鉴）。</summary>
    [JsonStringEnumMemberName("crop")]
    Crop = 1,

    /// <summary>给全田作物补满水分并清除干旱与涝害计数。</summary>
    [JsonStringEnumMemberName("water")]
    Water = 2,
}

/// <summary>延迟事件（<c>delayed_events.json</c>）：排期后到点触发。</summary>
public sealed record DelayedEventDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>排期后延迟多少 tick 触发。</summary>
    public int WaitTicks { get; init; }

    /// <summary>效果类型。</summary>
    public DelayedEffect Effect { get; init; } = DelayedEffect.Gold;

    /// <summary>效果数值（金币变化量或赠礼数量）。</summary>
    public int EffectValue { get; init; }

    /// <summary>赠礼作物 id（<see cref="DelayedEffect.Crop"/> 必填）。</summary>
    public string Crop { get; init; } = string.Empty;

    /// <summary>只在当天这个小时触发；-1 表示不限。</summary>
    public int Hour { get; init; } = -1;

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>
/// 事件日志模板（<c>event_log.json</c>）。模拟层在对应事件发生时自动追加一条记录；
/// <see cref="Trigger"/> 为 <see cref="LogTrigger.None"/> 的模板只能通过命令追加。
/// </summary>
public sealed record EventLogDef
{
    /// <summary>稳定 id。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>显示名。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>日志正文；<c>{0}</c> 会被替换成 <see cref="State.EventLogEntry.Value"/>。</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>触发器。</summary>
    public LogTrigger Trigger { get; init; } = LogTrigger.None;

    /// <summary>图标编号（表现层用）。</summary>
    public int Icon { get; init; }

    /// <summary>分类标记（表现层用）。</summary>
    public string Kind { get; init; } = string.Empty;

    /// <summary>原样透传：类型编号。</summary>
    public int Type { get; init; }

    /// <summary>原样透传：清理点数。</summary>
    public int ClearPoint { get; init; }

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}

/// <summary>
/// 事件日志触发器：哪种事件发生时追加这条模板。数值列是写入日志的
/// <see cref="State.EventLogEntry.Value"/> 的含义。
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<LogTrigger>))]
public enum LogTrigger
{
    /// <summary>不自动触发。</summary>
    [JsonStringEnumMemberName("none")]
    None = 0,

    /// <summary>作物种下；数值 = 1。</summary>
    [JsonStringEnumMemberName("crop_planted")]
    CropPlanted = 1,

    /// <summary>作物成熟；数值 = 1。</summary>
    [JsonStringEnumMemberName("crop_matured")]
    CropMatured = 2,

    /// <summary>作物死亡；数值 = 死亡原因。</summary>
    [JsonStringEnumMemberName("crop_died")]
    CropDied = 3,

    /// <summary>作物收获；数值 = 收获单位数。</summary>
    [JsonStringEnumMemberName("crop_harvested")]
    CropHarvested = 4,

    /// <summary>出现虫害；数值 = 1。</summary>
    [JsonStringEnumMemberName("pest_appeared")]
    PestAppeared = 5,

    /// <summary>虫害结束；数值 = 1。</summary>
    [JsonStringEnumMemberName("pest_cleared")]
    PestCleared = 6,

    /// <summary>天气改变；数值 = 天气句柄。</summary>
    [JsonStringEnumMemberName("weather_changed")]
    WeatherChanged = 7,

    /// <summary>发生灾害；数值 = 被清除的作物数。</summary>
    [JsonStringEnumMemberName("disaster_started")]
    DisasterStarted = 8,

    /// <summary>雇了工人；数值 = 1。</summary>
    [JsonStringEnumMemberName("worker_hired")]
    WorkerHired = 9,

    /// <summary>解雇工人；数值 = 1。</summary>
    [JsonStringEnumMemberName("worker_fired")]
    WorkerFired = 10,

    /// <summary>工人吃午饭；数值 = 体力恢复量。</summary>
    [JsonStringEnumMemberName("worker_ate_lunch")]
    WorkerAteLunch = 11,

    /// <summary>工人买装备；数值 = 1。</summary>
    [JsonStringEnumMemberName("worker_equipment_bought")]
    WorkerEquipmentBought = 12,

    /// <summary>放置建筑；数值 = 建造费。</summary>
    [JsonStringEnumMemberName("building_placed")]
    BuildingPlaced = 13,

    /// <summary>建筑完工；数值 = 1。</summary>
    [JsonStringEnumMemberName("building_completed")]
    BuildingCompleted = 14,

    /// <summary>拆除建筑；数值 = 金币变化。</summary>
    [JsonStringEnumMemberName("building_demolished")]
    BuildingDemolished = 15,

    /// <summary>铺路；数值 = 铺路费。</summary>
    [JsonStringEnumMemberName("road_placed")]
    RoadPlaced = 16,

    /// <summary>拆路；数值 = 金币变化。</summary>
    [JsonStringEnumMemberName("road_removed")]
    RoadRemoved = 17,

    /// <summary>买地；数值 = 地价。</summary>
    [JsonStringEnumMemberName("land_purchased")]
    LandPurchased = 18,

    /// <summary>清理山石；数值 = 清理费。</summary>
    [JsonStringEnumMemberName("obstacle_cleared")]
    ObstacleCleared = 19,

    /// <summary>复耕；数值 = 开垦费。</summary>
    [JsonStringEnumMemberName("plot_tilled")]
    PlotTilled = 20,

    /// <summary>撂荒；数值 = 1。</summary>
    [JsonStringEnumMemberName("plot_fallowed")]
    PlotFallowed = 21,

    /// <summary>加工开工；数值 = 成品单位数。</summary>
    [JsonStringEnumMemberName("factory_job_started")]
    FactoryJobStarted = 22,

    /// <summary>加工完成；数值 = 成品单位数。</summary>
    [JsonStringEnumMemberName("factory_job_completed")]
    FactoryJobCompleted = 23,

    /// <summary>组合完成；数值 = 成品单位数。</summary>
    [JsonStringEnumMemberName("combined")]
    Combined = 24,

    /// <summary>买道具；数值 = 买后的持有数。</summary>
    [JsonStringEnumMemberName("item_bought")]
    ItemBought = 25,

    /// <summary>用道具；数值 = 受影响的地块数。</summary>
    [JsonStringEnumMemberName("item_used")]
    ItemUsed = 26,

    /// <summary>买动物；数值 = 1。</summary>
    [JsonStringEnumMemberName("animal_bought")]
    AnimalBought = 27,

    /// <summary>喂动物；数值 = 喂到的头数。</summary>
    [JsonStringEnumMemberName("animals_fed")]
    AnimalsFed = 28,

    /// <summary>动物产出；数值 = 产出单位数。</summary>
    [JsonStringEnumMemberName("animal_produced")]
    AnimalProduced = 29,

    /// <summary>采集；数值 = 采到的单位数。</summary>
    [JsonStringEnumMemberName("gathered")]
    Gathered = 30,

    /// <summary>买车；数值 = 购车费。</summary>
    [JsonStringEnumMemberName("vehicle_bought")]
    VehicleBought = 31,

    /// <summary>升级车辆；数值 = 升级后的等级。</summary>
    [JsonStringEnumMemberName("vehicle_upgraded")]
    VehicleUpgraded = 32,

    /// <summary>卖货；数值 = 收入。</summary>
    [JsonStringEnumMemberName("crop_sold")]
    CropSold = 33,

    /// <summary>解锁执照；数值 = 费用。</summary>
    [JsonStringEnumMemberName("license_purchased")]
    LicensePurchased = 34,

    /// <summary>完成研究；数值 = 费用。</summary>
    [JsonStringEnumMemberName("research_purchased")]
    ResearchPurchased = 35,

    /// <summary>开放场所；数值 = 费用。</summary>
    [JsonStringEnumMemberName("place_opened")]
    PlaceOpened = 36,

    /// <summary>入股；数值 = 本次入股金额。</summary>
    [JsonStringEnumMemberName("investment_purchased")]
    InvestmentPurchased = 37,

    /// <summary>收到分红；数值 = 分红金额。</summary>
    [JsonStringEnumMemberName("investment_dividend_paid")]
    InvestmentDividendPaid = 38,

    /// <summary>图鉴发现；数值 = 累计次数。</summary>
    [JsonStringEnumMemberName("bible_discovered")]
    BibleDiscovered = 39,

    /// <summary>获得技能；数值 = 1。</summary>
    [JsonStringEnumMemberName("skill_granted")]
    SkillGranted = 40,

    /// <summary>发现角色；数值 = 1。</summary>
    [JsonStringEnumMemberName("character_discovered")]
    CharacterDiscovered = 41,

    /// <summary>角色到访；数值 = 满足度增量。</summary>
    [JsonStringEnumMemberName("character_visited")]
    CharacterVisited = 42,

    /// <summary>发现观光点；数值 = 1。</summary>
    [JsonStringEnumMemberName("tour_discovered")]
    TourDiscovered = 43,

    /// <summary>执行观光；数值 = 评分。</summary>
    [JsonStringEnumMemberName("tour_executed")]
    TourExecuted = 44,

    /// <summary>生成订单；数值 = 需求数量。</summary>
    [JsonStringEnumMemberName("delivery_order_created")]
    DeliveryOrderCreated = 45,

    /// <summary>订单交货；数值 = 收入。</summary>
    [JsonStringEnumMemberName("delivery_order_fulfilled")]
    DeliveryOrderFulfilled = 46,

    /// <summary>订单过期；数值 = 1。</summary>
    [JsonStringEnumMemberName("delivery_order_expired")]
    DeliveryOrderExpired = 47,

    /// <summary>委托上架；数值 = 1。</summary>
    [JsonStringEnumMemberName("request_appeared")]
    RequestAppeared = 48,

    /// <summary>接下委托；数值 = 1。</summary>
    [JsonStringEnumMemberName("request_accepted")]
    RequestAccepted = 49,

    /// <summary>交付委托；数值 = 交付数量。</summary>
    [JsonStringEnumMemberName("request_delivered")]
    RequestDelivered = 50,

    /// <summary>委托完成；数值 = 奖励金币。</summary>
    [JsonStringEnumMemberName("request_completed")]
    RequestCompleted = 51,

    /// <summary>委托过期；数值 = 1。</summary>
    [JsonStringEnumMemberName("request_expired")]
    RequestExpired = 52,

    /// <summary>评鉴开放；数值 = 1。</summary>
    [JsonStringEnumMemberName("contest_opened")]
    ContestOpened = 53,

    /// <summary>评鉴报名；数值 = 报名费。</summary>
    [JsonStringEnumMemberName("contest_entered")]
    ContestEntered = 54,

    /// <summary>评鉴评分；数值 = 名次。</summary>
    [JsonStringEnumMemberName("contest_judged")]
    ContestJudged = 55,

    /// <summary>剧情上架；数值 = 1。</summary>
    [JsonStringEnumMemberName("story_available")]
    StoryAvailable = 56,

    /// <summary>剧情选择；数值 = 金币变化。</summary>
    [JsonStringEnumMemberName("story_choice_made")]
    StoryChoiceMade = 57,

    /// <summary>剧情结束；数值 = 1。</summary>
    [JsonStringEnumMemberName("story_resolved")]
    StoryResolved = 58,

    /// <summary>月度事件；数值 = 金币变化。</summary>
    [JsonStringEnumMemberName("monthly_event_triggered")]
    MonthlyEventTriggered = 59,

    /// <summary>延迟事件；数值 = 金币变化。</summary>
    [JsonStringEnumMemberName("delayed_event_fired")]
    DelayedEventFired = 60,

    /// <summary>月末财务；数值 = 工资总额。</summary>
    [JsonStringEnumMemberName("monthly_finance_settled")]
    MonthlyFinanceSettled = 61,

    /// <summary>门票结算；数值 = 门票收入。</summary>
    [JsonStringEnumMemberName("tourism_income_paid")]
    TourismIncomePaid = 62,

    /// <summary>作物产量榜结算；数值 = 名次。</summary>
    [JsonStringEnumMemberName("ranking_crop_settled")]
    RankingCropSettled = 63,

    /// <summary>农场榜刷新；数值 = 名次。</summary>
    [JsonStringEnumMemberName("ranking_farm_improved")]
    RankingFarmImproved = 64,

    /// <summary>农场价值分结算；数值 = 价值分。</summary>
    [JsonStringEnumMemberName("farm_score_settled")]
    FarmScoreSettled = 65,

    /// <summary>游客入园；数值 = 1。</summary>
    [JsonStringEnumMemberName("visitor_arrived")]
    VisitorArrived = 66,

    /// <summary>游客购物；数值 = 零售收入。</summary>
    [JsonStringEnumMemberName("visitor_purchased")]
    VisitorPurchased = 67,

    /// <summary>游客离园；数值 = 消费金额。</summary>
    [JsonStringEnumMemberName("visitor_departed")]
    VisitorDeparted = 68,
}
