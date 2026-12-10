namespace Funfun.Sim.Content;

/// <summary>
/// 调参常量（<c>tuning.json</c>）：原实现里硬编码在代码中的可调参数，全部搬到这里。
/// </summary>
/// <remarks>
/// 这里只放数值与开关；公式形状、哈希种子、邻居顺序、平局规则等影响确定性的部分不进数据。
/// 每个分组都有默认值，整份 <c>tuning.json</c> 可以只写要改的项。
/// </remarks>
public sealed record TuningDef
{
    /// <summary>工人：体力、休息、移动、午饭与牵引力。</summary>
    public WorkerTuning Worker { get; init; } = new();

    /// <summary>车辆：移动与载重。</summary>
    public VehicleTuning Vehicle { get; init; } = new();

    /// <summary>游客：满意度。</summary>
    public VisitorTuning Visitor { get; init; } = new();

    /// <summary>排行榜：估值、奖励档位与名次上限。</summary>
    public RankingTuning Ranking { get; init; } = new();

    /// <summary>建筑组合：加成封顶与判定。</summary>
    public CombinationTuning Combination { get; init; } = new();

    /// <summary>技能：各项效果的封顶。</summary>
    public SkillTuning Skill { get; init; } = new();

    /// <summary>道具加成：封顶与衰减。</summary>
    public ItemBonusTuning ItemBonus { get; init; } = new();

    /// <summary>害虫：判定与惩罚的封顶。</summary>
    public PestTuning Pest { get; init; } = new();

    /// <summary>事件日志：保留条数与占位符。</summary>
    public EventLogTuning EventLog { get; init; } = new();

    /// <summary>评鉴：奖金比例与对手分数的随机量。</summary>
    public ContestTuning Contest { get; init; } = new();

    /// <summary>角色：满足度与到访加成。</summary>
    public CharacterTuning Character { get; init; } = new();

    /// <summary>产量：各地块与连片加成。</summary>
    public YieldTuning Yield { get; init; } = new();

    /// <summary>品质：等级上限与胁迫封顶。</summary>
    public QualityTuning Quality { get; init; } = new();

    /// <summary>售价：钳制。</summary>
    public PriceTuning Price { get; init; } = new();

    /// <summary>交货：订单节奏与口味溢价。</summary>
    public DeliveryTuning Delivery { get; init; } = new();

    /// <summary>投资：加价与结算上限。</summary>
    public InvestmentTuning Investment { get; init; } = new();

    /// <summary>观光：评分与掉落。</summary>
    public TourTuning Tour { get; init; } = new();

    /// <summary>畜牧：补产上限。</summary>
    public AnimalTuning Animal { get; init; } = new();

    /// <summary>采集：单次产出。</summary>
    public GatherTuning Gather { get; init; } = new();

    /// <summary>加工：元素与成品品质。</summary>
    public FactoryTuning Factory { get; init; } = new();

    /// <summary>土地：肥力与拆除退款。</summary>
    public LandTuning Land { get; init; } = new();

    /// <summary>寻路：步代价与穿角规则。</summary>
    public PathTuning Path { get; init; } = new();

    /// <summary>在线推进：单次 <see cref="ISimulation.Update"/> 的 tick 上限。</summary>
    public OfflineTuning Offline { get; init; } = new();
}

/// <summary>工人调参。</summary>
public sealed record WorkerTuning
{
    /// <summary>干活时每多少 tick 扣 1 点体力。</summary>
    public int StaminaDrainTicks { get; init; } = 10;

    /// <summary>休息时每多少 tick 恢复一次体力。</summary>
    public int RestTicks { get; init; } = 5;

    /// <summary>每次休息恢复「体力上限 / 本值」（至少 1 点）。</summary>
    public int RestDivisor { get; init; } = 50;

    /// <summary>力量与脑力的上限（所有按力量缩短工量的公式都以它为满值）。</summary>
    public int PowerMax { get; init; } = 999;

    /// <summary>每 tick 基础移动格数。</summary>
    public int StepsPerTick { get; init; } = 1;

    /// <summary>站在道路上时额外的移动格数。</summary>
    public int RoadStepBonus { get; init; } = 1;

    /// <summary>天气对工人打理效率的最低百分比（防止零速卡死）。</summary>
    public int WeatherMinPercent { get; init; } = 1;

    /// <summary>工人一次派工的最大直线距离（格）。</summary>
    public int WalkRange { get; init; } = 5;

    /// <summary>牵引力第一档上限：力量低于它时牵引力固定为 <see cref="PullLowValue"/>。</summary>
    public int PullTierLow { get; init; } = 30;

    /// <summary>牵引力第二档上限：力量低于它时牵引力 = 力量 / 10。</summary>
    public int PullTierMid { get; init; } = 100;

    /// <summary>牵引力第三档上限：力量低于它时牵引力 = 力量 × 99 / 999，向下取整到「力量 / 100 + 1」的倍数。</summary>
    public int PullTierHigh { get; init; } = 500;

    /// <summary>第一档的固定牵引力。</summary>
    public int PullLowValue { get; init; } = 2;

    /// <summary>最高档牵引力向下取整到的倍数。</summary>
    public int PullHighMultiple { get; init; } = 5;

    /// <summary>搬运折算：每级滚动扣减的百分比（牵引力 ×（100 − 级别 × 本值）/ 100）。</summary>
    public int CarryRollPercent { get; init; } = 10;

    /// <summary>搬运折算的最大级别（0..本值）。</summary>
    public int CarryRollMax { get; init; } = 2;

    /// <summary>午饭属性效果触发门：掷点小于「本值」才触发。</summary>
    public int LunchGateDivisor { get; init; } = 10;

    /// <summary>午饭属性分支的掷点范围（0..本值-1）。</summary>
    public int LunchRollRange { get; init; } = 100;

    /// <summary>午饭菜单评分权重：体力、力量、脑力、满意度。</summary>
    public IReadOnlyList<int> LunchMenuWeights { get; init; } = [1, 2, 2, 3];

    /// <summary>工人满意度上限。</summary>
    public int SatisfactionMax { get; init; } = 100;
}

/// <summary>车辆调参。</summary>
public sealed record VehicleTuning
{
    /// <summary>单 tick 最多移动的格数。</summary>
    public int MaxStepsPerTick { get; init; } = 4;

    /// <summary>单 tick 至少移动的格数（速度再慢也走 1 格）。</summary>
    public int MinStepsPerTick { get; init; } = 1;

    /// <summary>速度累进的基数（万分比）：每 tick 累加车辆的速度值，累满本值走 1 格。</summary>
    public int SpeedCreditBp { get; init; } = 10000;
}

/// <summary>游客调参。</summary>
public sealed record VisitorTuning
{
    /// <summary>当日满意度基准。</summary>
    public int SatisfactionBase { get; init; } = 50;

    /// <summary>观光吸引力除以本值后计入满意度。</summary>
    public int SatisfactionAppealDivisor { get; init; } = 5;

    /// <summary>每栋建筑计入满意度的点数。</summary>
    public int SatisfactionBuildingWeight { get; init; } = 2;

    /// <summary>场所满意度除以本值后计入满意度。</summary>
    public int SatisfactionPlaceDivisor { get; init; } = 2;

    /// <summary>满意度上限。</summary>
    public int SatisfactionCap { get; init; } = 100;
}

/// <summary>排行榜调参。</summary>
public sealed record RankingTuning
{
    /// <summary>每栋建筑计入农场价值分的分数。</summary>
    public long BuildingValue { get; init; } = 50;

    /// <summary>每条图鉴计入农场价值分的分数。</summary>
    public long BibleValue { get; init; } = 10;

    /// <summary>每项研究计入农场价值分的分数。</summary>
    public long ResearchValue { get; init; } = 20;

    /// <summary>农场榜名次上限（超出视为未上榜）。</summary>
    public int RankLimit { get; init; } = 999;

    /// <summary>榜单展示的前 N 名。</summary>
    public int TopCount { get; init; } = 10;

    /// <summary>作物产量榜名次上限。</summary>
    public int CropRankLimit { get; init; } = 100;

    /// <summary>作物产量榜 11..上限 名之间的线性插值档数。</summary>
    public int CropRankSpan { get; init; } = 90;

    /// <summary>农场榜金币档奖励的下限。</summary>
    public long FarmBonusFloorGold { get; init; } = 20000;

    /// <summary>农场榜研究点档奖励的下限。</summary>
    public long FarmBonusFloorResearch { get; init; } = 3;

    /// <summary>农场榜金币档奖励的取整粒度。</summary>
    public long FarmBonusStep { get; init; } = 20000;

    /// <summary>农场榜里程碑名次（升序）。</summary>
    public IReadOnlyList<int> FarmMilestones { get; init; } = [1, 2, 3, 10, 50, 100, 300];

    /// <summary>作物产量榜的奖励档位（升序）。</summary>
    public IReadOnlyList<int> CropBonusTiers { get; init; } = [1, 10, 30];
}

/// <summary>建筑组合调参。</summary>
public sealed record CombinationTuning
{
    /// <summary>正加成不足本值时按本值计（百分比）。</summary>
    public int MinAddPercent { get; init; } = 1;

    /// <summary>水分加成封顶（点值）。</summary>
    public int WaterCap { get; init; } = 200;

    /// <summary>单维元素加成封顶（点值）。</summary>
    public int ElementCap { get; init; } = 50;

    /// <summary>地力加成封顶。</summary>
    public int GroundPowerCap { get; init; } = 999;

    /// <summary>人气加成封顶。</summary>
    public int PopularCap { get; init; } = 999;

    /// <summary>吸引力加成封顶。</summary>
    public int AppealCap { get; init; } = 999;

    /// <summary>口味加成封顶。</summary>
    public int TasteCap { get; init; } = 999;

    /// <summary>组合配方要求的原料组数。</summary>
    public int InputsRequired { get; init; } = 2;

    /// <summary>组合消耗原料的最低品质。</summary>
    public int MinQuality { get; init; } = 4;
}

/// <summary>技能调参：各项效果的封顶。</summary>
public sealed record SkillTuning
{
    /// <summary>生长速度加成上限（万分比，默认 99 倍）。</summary>
    public int GrowBpCap { get; init; } = 990_000;

    /// <summary>每次收获额外单位数上限。</summary>
    public int YieldFlatCap { get; init; } = 999;

    /// <summary>收获产量加成上限（万分比，默认 9 倍）。</summary>
    public int YieldBpCap { get; init; } = 90_000;

    /// <summary>售价加成上限（万分比，默认 9 倍）。</summary>
    public int SellBpCap { get; init; } = 90_000;

    /// <summary>浇水窗口时长加成上限（万分比，默认 9 倍）。</summary>
    public int WaterWindowBpCap { get; init; } = 90_000;

    /// <summary>额外开垦地块数上限。</summary>
    public int ExtraPlotsCap { get; init; } = 32;

    /// <summary>技能生效后每次收获的最低单位数。</summary>
    public int HarvestMinUnits { get; init; } = 1;
}

/// <summary>道具加成调参：封顶与衰减。</summary>
public sealed record ItemBonusTuning
{
    /// <summary>口味加成上限（点值）。</summary>
    public int TasteCap { get; init; } = 999;

    /// <summary>售价加成上限（金额）。</summary>
    public int PriceCap { get; init; } = 99999;

    /// <summary>产量加成上限（单位）。</summary>
    public int QuantityCap { get; init; } = 999;

    /// <summary>加成生效后保持不变的 tick 数。</summary>
    public int DecayHoldTicks { get; init; } = 20;

    /// <summary>加成开始衰减后多少 tick 移除。</summary>
    public int DecayRemoveTicks { get; init; } = 40;

    /// <summary>每 tick 衰减「当前值 / 本值」（不足 1 时按 ±1 计）。</summary>
    public int DecayStepDivisor { get; init; } = 5;

    /// <summary>
    /// 「工量」类道具每点折算的满效率 tick 数（默认 20，即默认时间参数下的现实 1 秒）。
    /// </summary>
    public int WorkTicksPerPoint { get; init; } = 20;
}

/// <summary>害虫调参。</summary>
public sealed record PestTuning
{
    /// <summary>虫害生长倍率上限（万分比）。</summary>
    public int GrowthBpCap { get; init; } = 10000;

    /// <summary>虫害品质扣减上限（级）。</summary>
    public int QualityPenaltyCap { get; init; } = 4;

    /// <summary>虫害发生概率上限（万分比）。</summary>
    public int ChanceBpCap { get; init; } = 10000;

    /// <summary>当天判定出虫害但没有匹配害虫时的发生时刻（小时）。</summary>
    public int DefaultSpawnHour { get; init; } = 6;
}

/// <summary>事件日志调参。</summary>
public sealed record EventLogTuning
{
    /// <summary>日志保留条数（默认 20；小于 1 时按 1 计）。</summary>
    public int MaxEntries { get; init; } = 20;

    /// <summary>模板里数值占位符的写法（默认 <c>{0}</c>）。</summary>
    public string TextPlaceholder { get; init; } = "{0}";
}

/// <summary>评鉴调参。</summary>
public sealed record ContestTuning
{
    /// <summary>第一名奖金占 <c>prize_gold</c> 的比例（万分比）。</summary>
    public int PrizeRank1Bp { get; init; } = 10000;

    /// <summary>第四名及以后的奖金比例（万分比）。</summary>
    public int PrizeOtherBp { get; init; }

    /// <summary>元素型评鉴里玩家分数的随机量。</summary>
    public int PlayerRandomElement { get; init; } = 3;

    /// <summary>口味型评鉴里玩家分数的随机量。</summary>
    public int PlayerRandomTaste { get; init; } = 10;

    /// <summary>元素型评鉴里对手分数的随机量。</summary>
    public int RivalRandomElement { get; init; } = 3;

    /// <summary>口味型评鉴里对手分数的随机量。</summary>
    public int RivalRandomTaste { get; init; } = 20;

    /// <summary>对手与玩家同分时对手的扣分（避免并列）。</summary>
    public int RivalEqualPenalty { get; init; } = -1;

    /// <summary>口味与元素取值的钳制上限。</summary>
    public int TasteClamp { get; init; } = 999;

    /// <summary>电脑参赛者数量上限。</summary>
    public int RivalCountMax { get; init; } = 64;
}

/// <summary>角色调参。</summary>
public sealed record CharacterTuning
{
    /// <summary>级内满足度进度满值（满则升一级）。</summary>
    public int SatisfactionMax { get; init; } = 100;

    /// <summary>满足等级上限。</summary>
    public int SatisfactionLevelCap { get; init; } = 99;

    /// <summary>到访时增加满足度的概率分母（默认 3，即 2/3）。</summary>
    public int GainProbabilityDenominator { get; init; } = 3;

    /// <summary>角色吸引力上限。</summary>
    public int AppealClamp { get; init; } = 999;

    /// <summary>附近有同作物建筑时满足度增益的倍率。</summary>
    public int LikeCropMultiplier { get; init; } = 2;
}

/// <summary>产量调参。</summary>
public sealed record YieldTuning
{
    /// <summary>最终产量上限（单位）。</summary>
    public int QuantityCap { get; init; } = 999;

    /// <summary>地力基准：只有超出它的部分才产生加成。</summary>
    public int GroundPowerBaseline { get; init; } = 20;

    /// <summary>当季产量加成百分比上限。</summary>
    public int SeasonBonusCapPercent { get; init; } = 100;

    /// <summary>当季产量加成的最低单位数。</summary>
    public int SeasonBonusMinUnits { get; init; } = 2;

    /// <summary>同种作物连片每一处连接的产量加成（百分比）。</summary>
    public int ConnectBonusPercent { get; init; } = 5;

    /// <summary>大地块每多一格边长的产量加成（百分比）。</summary>
    public int LargeBlockPercentPerSide { get; init; } = 5;

    /// <summary>大地块加成的最低单位数。</summary>
    public int LargeBlockMinUnits { get; init; } = 2;

    /// <summary>大地块边长上限（格）。</summary>
    public int LargeBlockMaxSide { get; init; } = 9;

    /// <summary>连作加成的最低单位数（与基础产量取较大者）。</summary>
    public int HousakuBonusMinUnits { get; init; } = 5;

    /// <summary>水分失配时的扣产比例（百分比）。</summary>
    public int HousakuCutPercent { get; init; } = 50;

    /// <summary>水分失配扣产的最低单位数。</summary>
    public int HousakuCutMinUnits { get; init; } = 2;

    /// <summary>每次收获的最低单位数。</summary>
    public int HarvestMinUnits { get; init; } = 1;
}

/// <summary>品质调参。</summary>
public sealed record QualityTuning
{
    /// <summary>品质等级上限（默认 4，即 0..4 五档）。</summary>
    public int MaxGrade { get; init; } = 4;

    /// <summary>受干旱或涝害胁迫时能达到的最高品质。</summary>
    public int StressCap { get; init; } = 2;
}

/// <summary>售价调参。</summary>
public sealed record PriceTuning
{
    /// <summary>单价与总价的钳制上限（金额）。</summary>
    public int Cap { get; init; } = 99999;

    /// <summary>单维口味与元素取值的钳制上限（点值）。</summary>
    public int TasteValueClamp { get; init; } = 100;
}

/// <summary>交货调参。</summary>
public sealed record DeliveryTuning
{
    /// <summary>每天最多生成几张订单。</summary>
    public int OrdersPerDay { get; init; } = 1;

    /// <summary>订单在下一个日边界过期。</summary>
    public int ExpireDays { get; init; } = 1;

    /// <summary>顾客口味溢价的折算分母（口味强度 / 本值）。</summary>
    public int TasteStrengthDivisor { get; init; } = 100;
}

/// <summary>投资调参。</summary>
public sealed record InvestmentTuning
{
    /// <summary>再入股加价时计入的已入股次数上限。</summary>
    public int CostUpCountCap { get; init; } = 50;

    /// <summary>单次结算最多补发的月数。</summary>
    public int PayoutMonthCap { get; init; } = 1200;

    /// <summary>分红波动幅度上限（万分比，校验用）。</summary>
    public int VolatilityBpCap { get; init; } = 10000;

    /// <summary>再入股加价比例上限（百分比，校验用）。</summary>
    public int CostUpRatioMax { get; init; } = 1000;
}

/// <summary>观光调参。</summary>
public sealed record TourTuning
{
    /// <summary>没有评分表时每栋建筑计入的分数。</summary>
    public int RebuildBuildingScore { get; init; } = 5;

    /// <summary>没有评分表时每个生效组合计入的分数。</summary>
    public int RebuildComboScore { get; init; } = 10;

    /// <summary>没有评分表时角色平均满足度除以本值计入分数。</summary>
    public int RebuildCharacterDivisor { get; init; } = 10;

    /// <summary>观光评分上限。</summary>
    public int ScoreCap { get; init; } = 999;

    /// <summary>人气与吸引力单项上限。</summary>
    public int ComponentCap { get; init; } = 50;

    /// <summary>按评分表算出的总分上限。</summary>
    public int TotalCap { get; init; } = 100;

    /// <summary>观光点人气为 0 时按本值计。</summary>
    public int PopularBaseFallback { get; init; } = 1;

    /// <summary>掉落掷点的范围（0..本值-1）。</summary>
    public int DropRollRange { get; init; } = 100;
}

/// <summary>畜牧调参。</summary>
public sealed record AnimalTuning
{
    /// <summary>单次结算最多补产的次数。</summary>
    public int MaxCatchUp { get; init; } = 100;
}

/// <summary>采集调参。</summary>
public sealed record GatherTuning
{
    /// <summary>每次采集的产出单位数。</summary>
    public int UnitsPerGather { get; init; } = 1;
}

/// <summary>加工调参。</summary>
public sealed record FactoryTuning
{
    /// <summary>成品单维元素上限。</summary>
    public int ElementCap { get; init; } = 99999;

    /// <summary>原料单维元素取值的钳制上限。</summary>
    public int ElementClamp { get; init; } = 100;

    /// <summary>每制造一次，元素需求增加的百分比。</summary>
    public int NeedGrowthPercent { get; init; } = 10;
}

/// <summary>土地调参。</summary>
public sealed record LandTuning
{
    /// <summary>新开垦地块的肥力（万分比）。</summary>
    public int FertilityBp { get; init; } = 10000;

    /// <summary>拆除工地时退还的建造费比例（百分比）。</summary>
    public int BuildRefundPercent { get; init; } = 50;

    /// <summary>大地块加成百分比上限（校验用）。</summary>
    public int LargeBlockPercentMax { get; init; } = 40;
}

/// <summary>寻路调参。</summary>
public sealed record PathTuning
{
    /// <summary>正交一步的代价。</summary>
    public int OrthogonalCost { get; init; } = 10;

    /// <summary>对角一步的代价。</summary>
    public int DiagonalCost { get; init; } = 14;

    /// <summary>对角移动是否要求两侧正交格都可通行（禁穿角）。</summary>
    public bool NoCornerCut { get; init; } = true;
}

/// <summary>在线推进调参。</summary>
public sealed record OfflineTuning
{
    /// <summary>
    /// 一次 <see cref="ISimulation.Update"/> 最多推进的 tick 数（默认 600，即默认时间参数下的现实 30 秒）。
    /// 超出部分留到下一次调用，不会丢也不会重复。
    /// </summary>
    public int MaxTicksPerUpdate { get; init; } = 600;
}
