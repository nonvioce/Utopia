using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Spatial;
using Funfun.Sim.State;
using Funfun.Sim.Time;

namespace Funfun.Sim.Rules;

/// <summary>规则计算共用的单位常量。</summary>
public static class RuleUnits
{
    /// <summary>万分比基数（10000 = 1 倍）。</summary>
    public const int BasisPoints = 10000;

    /// <summary>
    /// 进度单位：满效率 1 tick = <c>1_000_000</c>。工量与生长进度共用这一单位
    /// （原「100 工量 = 1 满效率 tick」）。
    /// </summary>
    public const long ProgressPerTick = 1_000_000L;
}

/// <summary>
/// 只读规则查询：把模拟层的纯计算暴露给上层，用于界面预览与显示。
/// 上层不得自行重算这些值；所有数值与模拟层内部结算使用同一套公式。
/// </summary>
public interface IRules
{
    /// <summary>世界视图。</summary>
    IWorldView World { get; }

    /// <summary>内容表。</summary>
    IContent Content { get; }

    /// <summary>日历。</summary>
    ICalendar Calendar { get; }

    /// <summary>计算所依据的 tick。</summary>
    long Tick { get; }

    /// <summary>当前日历。</summary>
    GameDate Date { get; }

    /// <summary>售价与卖货结算。</summary>
    IPriceRules Price { get; }

    /// <summary>作物、播种与收获预估。</summary>
    ICropRules Crops { get; }

    /// <summary>生长、水分与工量。</summary>
    IGrowthRules Growth { get; }

    /// <summary>地块、建筑与组合加成。</summary>
    IFieldRules Field { get; }

    /// <summary>工人与住房。</summary>
    IWorkerRules Workers { get; }

    /// <summary>执照、研究与场所的解锁判定。</summary>
    IUnlockRules Unlocks { get; }

    /// <summary>技能。</summary>
    ISkillRules Skills { get; }

    /// <summary>仓库与道具库存。</summary>
    IInventoryRules Inventory { get; }

    /// <summary>金币、周期性收入与委托进度。</summary>
    IEconomyRules Economy { get; }

    /// <summary>排行榜。</summary>
    IRankingRules Rankings { get; }

    /// <summary>观光与角色。</summary>
    ITourRules Tours { get; }

    /// <summary>评鉴。</summary>
    IContestRules Contests { get; }

    /// <summary>畜牧、采集与车辆。</summary>
    IProductionRules Production { get; }

    /// <summary>地图、道路与寻路。</summary>
    IMapRules Map { get; }
}

/// <summary>
/// 售价规则。所有渠道共用同一条单价链：
/// 基础价（含夺冠加价）→ 三选一互斥（冻结加价 / 口味加成 / 品质倍率）→ 全局售价加成 → 渠道加价。
/// </summary>
public interface IPriceRules
{
    /// <summary>基础售价：作物售价加上已夺冠评鉴的加价。</summary>
    long BasePrice(int cropHandle);

    /// <summary>评鉴夺冠带来的加价合计（金额）。</summary>
    long ContestBonus(int cropHandle);

    /// <summary>全局售价加成（万分比）：研究、投资、场所、组合、技能之和，含作物专属研究。</summary>
    int SaleBonusBp(int cropHandle);

    /// <summary>仓库一摞货的单价（三选一互斥后乘全局售价加成）。</summary>
    long UnitPrice(in BarnSlot stack);

    /// <summary>游客零售单价：<see cref="UnitPrice"/> 再乘场所零售加价。</summary>
    long RetailUnitPrice(in BarnSlot stack);

    /// <summary>按标价卖出若干单位的收入。</summary>
    long SaleValue(in BarnSlot stack, int units);

    /// <summary>顾客订单结算：货物金额 + 顾客加成 + 顾客口味溢价。</summary>
    long DeliveryPay(int customerHandle, int cropHandle, long goodsGold);

    /// <summary>按默认扣货顺序从仓库卖出这些单位的收入；库存不足时按现有库存计。</summary>
    long SellValue(int cropHandle, int units, int quality = -1);

    /// <summary>按默认扣货顺序向顾客订单交付这些单位的收入；库存不足时按现有库存计。</summary>
    long DeliveryPayout(int customerHandle, int cropHandle, int units);
}

/// <summary>作物规则：播种条件与收获预估。</summary>
public interface ICropRules
{
    /// <summary>作物在指定季节是否可种（只看数据：可种标记与季节表）。</summary>
    bool IsPlantable(int cropHandle, int seasonIndex);

    /// <summary>地块现在能否播种该作物（地块状态、季节或全季组合、解锁）。</summary>
    bool CanPlant(EntityId plot, int cropHandle);

    /// <summary>8 邻接连片的同种作物数量（含自身）。</summary>
    int ConnectCount(EntityId plot, int cropHandle);

    /// <summary>按当前局面预估一次收获的产量。</summary>
    int HarvestUnits(EntityId plot, int cropHandle);

    /// <summary>按当前局面预估一次收获的品质（0..4）。</summary>
    int HarvestQuality(EntityId plot, int cropHandle);

    /// <summary>按当前局面预估收获时冻结进仓库的加价（金额）。</summary>
    int HarvestPriceBonus(EntityId plot, int cropHandle);

    /// <summary>作物生长阶段数。</summary>
    int StageCount(int cropHandle);

    /// <summary>某阶段的标准工量（工量单位，100 = 1 满效率 tick）。</summary>
    int StageWorkload(int cropHandle, int stage);

    /// <summary>某阶段不受力量影响的最低工量。</summary>
    int MinStageWorkload(int cropHandle, int stage);

    /// <summary>按工人力量缩短后的收获工量。</summary>
    int HarvestWorkload(int cropHandle, int power);

    /// <summary>播种所需的总进度。</summary>
    long SowRequirement(int cropHandle);
}

/// <summary>生长与水分规则。</summary>
public interface IGrowthRules
{
    /// <summary>世界里是否存在工人（存在时生长归工人，当前所有权口径）。</summary>
    bool IsGrowthOwnedByWorkers();

    /// <summary>当前所有权下，作物某阶段所需的总进度。</summary>
    long StageRequirement(int cropHandle, int stage);

    /// <summary>自然生长速率：每 tick 获得的进度（受天气、浇水窗口、技能影响）。</summary>
    long NaturalRate(EntityId plot);

    /// <summary>工人作业速率：每 tick 获得的进度（打理受天气、虫害、装备影响）。</summary>
    long WorkRate(EntityId worker, EntityId plot, WorkKind task);

    /// <summary>自然生长下预计还要多少 tick 成熟；已成熟返回 0；速率恒为 0 返回 -1。</summary>
    long TicksToMature(EntityId plot);

    /// <summary>有效水分：作物水分加上建筑与组合的水分加成，封顶到水分上限。</summary>
    int EffectiveWater(EntityId plot);

    /// <summary>每次水分结算的增量（天气水分 + 季节偏移）。</summary>
    int WaterDelta();

    /// <summary>作物当前的水分健康状态（0 正常 / 1 干旱 / 2 涝害），按有效水分判定。</summary>
    int HealthState(EntityId plot, int cropHandle);

    /// <summary>浇水窗口时长（tick，含技能加成）。</summary>
    long WaterWindowTicks();
}

/// <summary>地块、建筑与组合规则。</summary>
public interface IFieldRules
{
    /// <summary>该格是否是保留格（水塘、地块槽位）：不可建、不可铺路。</summary>
    bool IsReservedCell(int x, int y);

    /// <summary>该格是否已被占用（建筑、工地、道路、山石、耕地）。</summary>
    bool IsOccupiedCell(int x, int y);

    /// <summary>该格是否可通行。</summary>
    bool IsWalkable(int x, int y);

    /// <summary>覆盖或 8 邻接该格的建筑提供的地力（封顶 100）。</summary>
    int GroundPowerAt(int x, int y);

    /// <summary>覆盖或 8 邻接该格的建筑与组合提供的当季产量加成（百分比，封顶 100）。</summary>
    int SeasonBonusPercentAt(int x, int y, int seasonIndex);

    /// <summary>覆盖或 8 邻接该格的建筑提供的组合产量加成（百分比）。</summary>
    int CombinationQuantityPercentAt(int x, int y);

    /// <summary>覆盖或 8 邻接该格的建筑提供的售价加成（百分比）。</summary>
    int PricePercentAt(int x, int y);

    /// <summary>覆盖或 8 邻接该格的建筑提供的口味加成（百分比）。</summary>
    int TastePercentAt(int x, int y, int tasteIndex);

    /// <summary>覆盖或 8 邻接该格的建筑提供的水分加成（点值）。</summary>
    int WaterBonusAt(int x, int y);

    /// <summary>该格是否因组合获得全季生长。</summary>
    bool AllSeasonAt(int x, int y);

    /// <summary>已建成建筑数（工地不计）。</summary>
    int BuildingCount();

    /// <summary>在建工地数。</summary>
    int SiteCount();

    /// <summary>是否建过某种建筑。</summary>
    bool HasBuilding(int buildingHandle);

    /// <summary>当前生效的组合数量。</summary>
    int ActiveCombinationCount();

    /// <summary>生效组合提供的全局售价加成（万分比，每条组合只计一次）。</summary>
    int ActiveSaleBonusBp();

    /// <summary>全部已建成建筑提供的每 tick 额外移动格数。</summary>
    int MoveBonus();

    /// <summary>全部已建成建筑提供的收获量加成（万分比）。</summary>
    int HarvestBonusBp();

    /// <summary>某栋建筑的人气（含组合与内置物件加成）。</summary>
    int PopularOf(EntityId building);

    /// <summary>某栋建筑的吸引力（含组合与内置物件加成）。</summary>
    int AppealOf(EntityId building);

    /// <summary>该格覆盖或 8 邻接的建筑里是否有指定效果。</summary>
    bool HasEffectNear(BuildingEffect effect, int x, int y);
}

/// <summary>工人与住房规则。</summary>
public interface IWorkerRules
{
    /// <summary>住房容量（基础容量 + 已建成建筑的住房）。</summary>
    int HousingCapacity();

    /// <summary>占用住房的工人数（机器人不计）。</summary>
    int HousingUsed();

    /// <summary>是否还有空房。</summary>
    bool HasHousingCapacity();

    /// <summary>在岗工人总数。</summary>
    int WorkerCount();

    /// <summary>全部在岗工人的月薪合计。</summary>
    long TotalWages();

    /// <summary>全部已建成建筑的月维护费合计。</summary>
    long TotalUpkeep();

    /// <summary>力量对应的牵引力（决定车辆实际载重）。</summary>
    int PullPower(int power);
}

/// <summary>解锁规则：执照、研究与场所。</summary>
public interface IUnlockRules
{
    /// <summary>作物是否可用（研究与执照都满足）。</summary>
    bool IsCropAllowed(int cropHandle);

    /// <summary>建筑是否可用（执照）。</summary>
    bool IsBuildingAllowed(int buildingHandle);

    /// <summary>加工配方是否可用（执照）。</summary>
    bool IsRecipeAllowed(int recipeHandle);

    /// <summary>组合配方是否可用（执照）。</summary>
    bool IsCombinationAllowed(int recipeHandle);

    /// <summary>执照是否已解锁（含默认解锁）。</summary>
    bool IsLicenseUnlocked(int licenseHandle);

    /// <summary>研究是否已完成。</summary>
    bool IsResearchUnlocked(int researchHandle);

    /// <summary>研究的前置是否已完成。</summary>
    bool IsResearchPrerequisiteMet(int researchHandle);

    /// <summary>场所是否已开放。</summary>
    bool IsPlaceOpened(int placeHandle);

    /// <summary>场所的开放条件是否满足（不看金币）。</summary>
    bool ArePlaceConditionsMet(int placeHandle);

    /// <summary>已解锁执照数。</summary>
    int UnlockedLicenseCount();

    /// <summary>已完成研究数。</summary>
    int UnlockedResearchCount();

    /// <summary>已开放场所数。</summary>
    int OpenedPlaceCount();
}

/// <summary>技能规则。</summary>
public interface ISkillRules
{
    /// <summary>已拥有技能合成出的修饰器。</summary>
    SkillModifiers Modifiers { get; }

    /// <summary>是否拥有该技能。</summary>
    bool IsGranted(int skillHandle);

    /// <summary>已拥有的技能句柄（按获得顺序）。</summary>
    IReadOnlyList<int> Granted { get; }

    /// <summary>技能商店的货架槽位数。</summary>
    int ShopSlotCount { get; }

    /// <summary>货架第 slot 槽位上的技能句柄；空槽为 -1。</summary>
    int ShopSkillAt(int slot);

    /// <summary>货架第 slot 槽位上的售价；空槽为 0。</summary>
    long ShopPriceAt(int slot);

    /// <summary>货架第 slot 槽位是否已售出。</summary>
    bool IsShopSlotSold(int slot);

    /// <summary>手动刷新货架的费用。</summary>
    long ShopRefreshCost { get; }

    /// <summary>距离下次自动刷新还有多少 tick（0 表示当前 tick 就会刷新）。</summary>
    long TicksUntilShopRefresh();
}

/// <summary>仓库与道具库存规则。</summary>
public interface IInventoryRules
{
    /// <summary>仓库里某作物的总单位数（所有品质合计）。</summary>
    int CountUnits(int cropHandle);

    /// <summary>仓库里某作物某品质的单位数。</summary>
    int CountUnits(int cropHandle, int quality);

    /// <summary>某道具的持有数。</summary>
    int CountItems(int itemHandle);

    /// <summary>仓库全部存货按标价估算的总价值。</summary>
    long BarnValue();

    /// <summary>仓库摞数。</summary>
    int BarnSlotCount();
}

/// <summary>经济规则：金币、周期性收入与委托进度。</summary>
public interface IEconomyRules
{
    /// <summary>当前金币。</summary>
    long Gold { get; }

    /// <summary>现在再入股一次某公司需要的金额。</summary>
    long InvestmentCost(int investmentHandle);

    /// <summary>某公司某月的分红（按当前份额）。</summary>
    long InvestmentDividend(int investmentHandle, int monthIndex);

    /// <summary>当前每月的投资分红合计。</summary>
    long MonthlyInvestmentIncome();

    /// <summary>当前每月的观光门票收入。</summary>
    long MonthlyTourismIncome();

    /// <summary>当前每月的观光访客数。</summary>
    int MonthlyVisitors();

    /// <summary>今天预计到访的游客数。</summary>
    int DailyVisitors();

    /// <summary>当日的游客满意度（0..100）。</summary>
    int VisitorSatisfaction();

    /// <summary>历史累计的游客平均满意度（0..100）。</summary>
    int AverageVisitorSatisfaction();

    /// <summary>委托总进度（0..100）。</summary>
    int RequestProgressPercent(int requestHandle);

    /// <summary>委托对某作物还差多少单位。</summary>
    int RequestRemaining(int requestHandle, int cropHandle);

    /// <summary>委托的需求是否已全部交齐。</summary>
    bool IsRequestCompleted(int requestHandle);

    /// <summary>委托距离截止还剩多少个月（向上取整；已过期为 0）。</summary>
    int RequestRemainingMonths(int requestHandle);
}

/// <summary>排行榜规则。</summary>
public interface IRankingRules
{
    /// <summary>农场价值分。</summary>
    long FarmScore();

    /// <summary>农场价值分名次（1 = 第一）。</summary>
    int FarmRank();

    /// <summary>参与排名的总数（玩家 + 对手）。</summary>
    int TotalRanked();

    /// <summary>历史最佳价值分。</summary>
    long BestFarmScore();

    /// <summary>作物产量榜的当前名次（1..100；0 = 未上榜）。</summary>
    int CropRankingRank(int rankingHandle);

    /// <summary>作物产量榜的历史最佳名次。</summary>
    int CropRankingBest(int rankingHandle);

    /// <summary>农场榜的当前数值；榜单类型未知时为 -1。</summary>
    long FarmRankingValue(int rankingHandle);

    /// <summary>农场榜的当前名次（1..999）。</summary>
    int FarmRankingRank(int rankingHandle);

    /// <summary>农场榜的历史最佳名次。</summary>
    int FarmRankingBest(int rankingHandle);
}

/// <summary>观光与角色规则。</summary>
public interface ITourRules
{
    /// <summary>按当前局面预估某观光点的评分。</summary>
    int TourScore(int tourHandle);

    /// <summary>已发现观光点的吸引力合计。</summary>
    int TourAppeal();

    /// <summary>观光点是否已发现。</summary>
    bool IsTourDiscovered(int tourHandle);

    /// <summary>观光点是否还在冷却中。</summary>
    bool IsTourOnCooldown(int tourHandle);

    /// <summary>已发现的观光点数。</summary>
    int FoundCount();

    /// <summary>已执行过的观光点数。</summary>
    int FinishedCount();

    /// <summary>已发现角色的平均满足等级。</summary>
    int AverageCharacterSatisfaction();
}

/// <summary>评鉴规则。</summary>
public interface IContestRules
{
    /// <summary>评鉴本月是否开放。</summary>
    bool IsOpen(int contestHandle);

    /// <summary>是否已报名。</summary>
    bool IsEntered(int contestHandle);

    /// <summary>本月是否已提交作品。</summary>
    bool IsJudged(int contestHandle);

    /// <summary>某月第 N 个对手的分数。</summary>
    int RivalScore(int contestHandle, int monthIndex, int rivalIndex);

    /// <summary>某月玩家分数对应的名次（1 = 第一）。</summary>
    int RankOf(int contestHandle, int monthIndex, int playerScore);

    /// <summary>夺冠作物的人气加成合计。</summary>
    int CropPopularBonus(int cropHandle);
}

/// <summary>畜牧、采集与车辆规则。</summary>
public interface IProductionRules
{
    /// <summary>某种动物的存栏头数。</summary>
    int AnimalCount(int animalHandle);

    /// <summary>某种动物里处于饥饿停产状态的头数。</summary>
    int HungryAnimalCount(int animalHandle);

    /// <summary>喂饱某种动物的全部饥饿存栏需要的饲料单位数。</summary>
    long FeedUnitsNeeded(int animalHandle);

    /// <summary>采集点现在能不能采。</summary>
    bool IsNodeReady(int nodeHandle);

    /// <summary>采集点本轮还剩几次可采。</summary>
    int NodeRemaining(int nodeHandle);

    /// <summary>采集点距离补满还有多少 tick；不再生时为 -1。</summary>
    long NodeTicksUntilRegrow(int nodeHandle);

    /// <summary>车辆当前等级下的载重（单位）。</summary>
    int VehicleCapacity(EntityId vehicle);

    /// <summary>车辆升到下一级的费用；已满级时为 -1。</summary>
    long VehicleUpgradeCost(EntityId vehicle);
}

/// <summary>地图、道路与寻路规则。</summary>
public interface IMapRules
{
    /// <summary>坐标是否在地图内。</summary>
    bool IsInBounds(int x, int y);

    /// <summary>该格是否是道路。</summary>
    bool IsRoad(int x, int y);

    /// <summary>该格 8 邻接的道路位掩码（bit i 对应第 i 个邻居，顺序 N、NE、E、SE、S、SW、W、NW）。</summary>
    int RoadMask(int x, int y);

    /// <summary>道路总数。</summary>
    int RoadCount();

    /// <summary>该格是否是地块槽位。</summary>
    bool IsPlotSlot(int x, int y);

    /// <summary>该格对应的地块槽位下标；不是槽位返回 -1。</summary>
    int PlotSlotIndex(int x, int y);

    /// <summary>地块槽位对应的格。</summary>
    GridPoint PlotSlotCell(int slotIndex);

    /// <summary>游客队列第 N 位的格。</summary>
    GridPoint QueueCell(int queueIndex);

    /// <summary>寻路：返回含起点与终点的路径；无路可走时返回空列表。代价正交 10、对角 14，禁穿角。</summary>
    IReadOnlyList<GridPoint> FindPath(GridPoint from, GridPoint to);

    /// <summary>路径代价；路径少于两个点时返回 -1。</summary>
    int PathCost(IReadOnlyList<GridPoint> path);
}

/// <summary>
/// 技能修饰器：已拥有技能的效果合计。各项独立累加，开关项取逻辑或。
/// </summary>
public readonly struct SkillModifiers : IEquatable<SkillModifiers>
{
    /// <summary>没有任何技能。</summary>
    public static SkillModifiers None => default;

    /// <summary>生长速度加成（万分比）。</summary>
    public int GrowBonusBp { get; init; }

    /// <summary>每次收获额外单位数。</summary>
    public int YieldFlat { get; init; }

    /// <summary>收获产量加成（万分比）。</summary>
    public int YieldBonusBp { get; init; }

    /// <summary>售价加成（万分比）。</summary>
    public int SellBonusBp { get; init; }

    /// <summary>浇水窗口时长加成（万分比）。</summary>
    public int WaterWindowBonusBp { get; init; }

    /// <summary>是否自动浇水。</summary>
    public bool AutoWater { get; init; }

    /// <summary>是否自动收获。</summary>
    public bool AutoHarvest { get; init; }

    /// <summary>额外开垦的地块数。</summary>
    public int ExtraPlots { get; init; }

    /// <inheritdoc />
    public bool Equals(SkillModifiers other) =>
        GrowBonusBp == other.GrowBonusBp
        && YieldFlat == other.YieldFlat
        && YieldBonusBp == other.YieldBonusBp
        && SellBonusBp == other.SellBonusBp
        && WaterWindowBonusBp == other.WaterWindowBonusBp
        && AutoWater == other.AutoWater
        && AutoHarvest == other.AutoHarvest
        && ExtraPlots == other.ExtraPlots;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is SkillModifiers other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() =>
        HashCode.Combine(
            GrowBonusBp,
            YieldFlat,
            YieldBonusBp,
            SellBonusBp,
            WaterWindowBonusBp,
            AutoWater,
            AutoHarvest,
            ExtraPlots);

    /// <summary>相等比较。</summary>
    public static bool operator ==(SkillModifiers left, SkillModifiers right) => left.Equals(right);

    /// <summary>不等比较。</summary>
    public static bool operator !=(SkillModifiers left, SkillModifiers right) => !left.Equals(right);
}
