using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Rules;
using Funfun.Sim.Spatial;
using Funfun.Sim.State;
using Funfun.Sim.Time;

namespace Funfun.Game.DevSim;

/// <summary>
/// dev-only 的规则查询：只实现表现层与假模拟器自身用得到的部分，
/// 其余返回 0 / false / 空。明确是假数据，不冒充真实规则。
/// </summary>
public sealed class DevRules :
    IRules,
    IPriceRules,
    ICropRules,
    IGrowthRules,
    IFieldRules,
    IWorkerRules,
    IUnlockRules,
    ISkillRules,
    IInventoryRules,
    IEconomyRules,
    IRankingRules,
    ITourRules,
    IContestRules,
    IProductionRules,
    IMapRules
{
    private readonly DevSimulation _owner;

    public DevRules(DevSimulation owner)
    {
        _owner = owner;
    }

    private DevContent Content => _owner.ContentTyped;

    private long Tick => _owner.Tick;

    private GameDate Date => _owner.Date;

    public IWorldView World => _owner.WorldTyped;

    IContent IRules.Content => Content;

    ICalendar IRules.Calendar => _owner.Calendar;

    long IRules.Tick => Tick;

    GameDate IRules.Date => Date;

    public IPriceRules Price => this;

    public ICropRules Crops => this;

    public IGrowthRules Growth => this;

    public IFieldRules Field => this;

    public IWorkerRules Workers => this;

    public IUnlockRules Unlocks => this;

    public ISkillRules Skills => this;

    public IInventoryRules Inventory => this;

    public IEconomyRules Economy => this;

    public IRankingRules Rankings => this;

    public ITourRules Tours => this;

    public IContestRules Contests => this;

    public IProductionRules Production => this;

    public IMapRules Map => this;

    // —— IPriceRules ——

    public long BasePrice(int cropHandle) =>
        Content.Crops[cropHandle].SellPrice + ContestBonus(cropHandle);

    /// <summary>夺冠加价：每场已夺冠赛事按作物原价 × 百分比累加，永久生效。</summary>
    public long ContestBonus(int cropHandle)
    {
        if (!Content.Crops.Contains(cropHandle))
        {
            return 0;
        }

        string cropId = Content.Crops[cropHandle].Id;
        long price = Content.Crops[cropHandle].SellPrice;
        long total = 0;
        for (int handle = 0; handle < Content.Contests.Count; handle++)
        {
            ContestDef def = Content.Contests[handle];
            if (!string.Equals(def.Crop, cropId, StringComparison.Ordinal)
                || !_owner.ContestStateOf(handle).Won)
            {
                continue;
            }

            total += price * Math.Max(0, def.PriceBonusPercent) / 100;
        }

        return total;
    }

    public int SaleBonusBp(int cropHandle) => 0;

    public long UnitPrice(in BarnSlot stack) => BasePrice(stack.CropHandle);

    public long RetailUnitPrice(in BarnSlot stack) => UnitPrice(stack);

    public long SaleValue(in BarnSlot stack, int units) => UnitPrice(stack) * units;

    public long DeliveryPay(int customerHandle, int cropHandle, long goodsGold) => goodsGold;

    public long SellValue(int cropHandle, int units, int quality = -1)
    {
        int available = CountUnits(cropHandle);
        int sold = Math.Min(Math.Max(units, 0), available);
        return BasePrice(cropHandle) * sold;
    }

    public long DeliveryPayout(int customerHandle, int cropHandle, int units) => SellValue(cropHandle, units);

    // —— ICropRules ——

    public bool IsPlantable(int cropHandle, int seasonIndex)
    {
        if (!Content.Crops.Contains(cropHandle) || !IsCropAllowed(cropHandle))
        {
            return false;
        }

        CropDef def = Content.Crops[cropHandle];
        return def.Plantable && SeasonAllows(def, seasonIndex);
    }

    public bool CanPlant(EntityId plot, int cropHandle)
    {
        if (!World.TryGet(plot, out Soil soil)
            || soil.Fallowed
            || World.Has<Crop>(plot)
            || !Content.Crops.Contains(cropHandle)
            || !IsCropAllowed(cropHandle))
        {
            return false;
        }

        CropDef def = Content.Crops[cropHandle];
        return def.Plantable && SeasonAllows(def, Date.SeasonIndex);
    }

    public int ConnectCount(EntityId plot, int cropHandle) => 1;

    public int HarvestUnits(EntityId plot, int cropHandle) => Content.Crops[cropHandle].YieldUnits;

    public int HarvestQuality(EntityId plot, int cropHandle) => 0;

    public int HarvestPriceBonus(EntityId plot, int cropHandle) => 0;

    public int StageCount(int cropHandle) => Content.Crops[cropHandle].StageCount;

    public int StageWorkload(int cropHandle, int stage) => 40;

    public int MinStageWorkload(int cropHandle, int stage) => 0;

    public int HarvestWorkload(int cropHandle, int power) => Content.Crops[cropHandle].HarvestWorkload;

    public long SowRequirement(int cropHandle) => RuleUnits.ProgressPerTick;

    // —— IGrowthRules ——

    public bool IsGrowthOwnedByWorkers() => false;

    public long StageRequirement(int cropHandle, int stage) => RuleUnits.ProgressPerTick;

    public long NaturalRate(EntityId plot) => RuleUnits.ProgressPerTick / 150;

    public long WorkRate(EntityId worker, EntityId plot, WorkKind task) => NaturalRate(plot);

    public long TicksToMature(EntityId plot)
    {
        if (!World.TryGet(plot, out Crop crop))
        {
            return 0;
        }

        if (crop.Mature)
        {
            return 0;
        }

        CropDef def = Content.Crops[crop.CropHandle];
        long remaining = (long)(def.StageCount - 1 - crop.Stage) * RuleUnits.ProgressPerTick
            + (RuleUnits.ProgressPerTick - crop.StageProgress);
        long rate = NaturalRate(plot);
        return rate <= 0 ? -1 : (remaining + rate - 1) / rate;
    }

    public int EffectiveWater(EntityId plot) => World.TryGet(plot, out Crop crop) ? crop.Water : 0;

    public int WaterDelta() => 0;

    public int HealthState(EntityId plot, int cropHandle) => 0;

    public long WaterWindowTicks() => Content.Constants.WaterWindowTicks;

    // —— IFieldRules ——

    public bool IsReservedCell(int x, int y) => false;

    public bool IsOccupiedCell(int x, int y) => false;

    public bool IsWalkable(int x, int y) => IsInBounds(x, y);

    public int GroundPowerAt(int x, int y) => 100;

    public int SeasonBonusPercentAt(int x, int y, int seasonIndex) => 0;

    public int CombinationQuantityPercentAt(int x, int y) => 0;

    public int PricePercentAt(int x, int y) => 0;

    public int TastePercentAt(int x, int y, int tasteIndex) => 0;

    public int WaterBonusAt(int x, int y) => 0;

    public bool AllSeasonAt(int x, int y) => false;

    public int BuildingCount() => 0;

    public int SiteCount() => 0;

    public bool HasBuilding(int buildingHandle) => false;

    public int ActiveCombinationCount() => 0;

    public int ActiveSaleBonusBp() => 0;

    public int MoveBonus() => 0;

    public int HarvestBonusBp() => 0;

    public int PopularOf(EntityId building) => 0;

    public int AppealOf(EntityId building) => 0;

    public bool HasEffectNear(BuildingEffect effect, int x, int y) => false;

    // —— IWorkerRules ——

    /// <summary>住房容量 = 已建成建筑的 Housing 之和；dev 开局两栋住宅共 3 个床位。</summary>
    public int HousingCapacity()
    {
        int capacity = 0;
        foreach (EntityId entity in World.EntitiesWith<Building>())
        {
            Building building = World.Get<Building>(entity);
            if (Content.Buildings.Contains(building.BuildingHandle))
            {
                capacity += Content.Buildings[building.BuildingHandle].Housing;
            }
        }

        return capacity;
    }

    /// <summary>只有非机器人占住房；模板缺失时按占住房处理，避免容量被静默放大。</summary>
    public int HousingUsed()
    {
        int used = 0;
        foreach (EntityId entity in World.EntitiesWith<Worker>())
        {
            Worker worker = World.Get<Worker>(entity);
            if (!Content.Workers.Contains(worker.WorkerHandle)
                || !Content.Workers[worker.WorkerHandle].IsRobot)
            {
                used++;
            }
        }

        return used;
    }

    public bool HasHousingCapacity() => HousingUsed() < HousingCapacity();

    public int WorkerCount() => _owner.WorkerCount;

    public long TotalWages()
    {
        long wages = 0;
        foreach (EntityId entity in World.EntitiesWith<Worker>())
        {
            Worker worker = World.Get<Worker>(entity);
            if (Content.Workers.Contains(worker.WorkerHandle)
                && !Content.Workers[worker.WorkerHandle].IsRobot)
            {
                wages += Content.Workers[worker.WorkerHandle].Salary;
            }
        }

        return wages;
    }

    public long TotalUpkeep() => 0;

    public int PullPower(int power) => power;

    // —— IUnlockRules ——

    /// <summary>
    /// dev 口径：作物只要被某张 Crop 执照列进 Targets，就必须先解锁该执照；
    /// 没有任何执照列它的作物不受执照限制。研究同理：
    /// 显式 <see cref="CropDef.RequiresResearch"/> 必须完成；若有 UnlockCrop 研究指向它，
    /// 至少完成其中一项。两条都满足才可种。
    /// </summary>
    public bool IsCropAllowed(int cropHandle)
    {
        if (!Content.Crops.Contains(cropHandle))
        {
            return false;
        }

        CropDef def = Content.Crops[cropHandle];
        return LicenseAllows(LicenseKind.Crop, def.Id) && ResearchAllowsCrop(def);
    }

    public bool IsBuildingAllowed(int buildingHandle) =>
        Content.Buildings.Contains(buildingHandle)
        && LicenseAllows(LicenseKind.Building, Content.Buildings[buildingHandle].Id);

    public bool IsRecipeAllowed(int recipeHandle) =>
        Content.FactoryRecipes.Contains(recipeHandle)
        && LicenseAllows(LicenseKind.Recipe, Content.FactoryRecipes[recipeHandle].Id);

    public bool IsCombinationAllowed(int recipeHandle) =>
        Content.CombinationRecipes.Contains(recipeHandle)
        && LicenseAllows(LicenseKind.Recipe, Content.CombinationRecipes[recipeHandle].Id);

    public bool IsLicenseUnlocked(int licenseHandle) =>
        Content.Licenses.Contains(licenseHandle)
        && _owner.IsLicenseStateUnlocked(licenseHandle);

    public bool IsResearchUnlocked(int researchHandle) =>
        Content.Research.Contains(researchHandle)
        && _owner.IsResearchStateUnlocked(researchHandle);

    public bool IsResearchPrerequisiteMet(int researchHandle)
    {
        if (!Content.Research.Contains(researchHandle))
        {
            return false;
        }

        string requires = Content.Research[researchHandle].Requires;
        return string.IsNullOrEmpty(requires)
            || (Content.Research.TryGet(requires, out _, out int required)
                && IsResearchUnlocked(required));
    }

    public bool IsPlaceOpened(int placeHandle) =>
        Content.Places.Contains(placeHandle)
        && _owner.PlacePhaseOf(placeHandle) == PlacePhase.Opened;

    /// <summary>
    /// 场所开放条件：建筑总数、指定建筑、指定研究三项都满足。
    /// 只读世界组件与内容表，不缓存判定结果。
    /// </summary>
    public bool ArePlaceConditionsMet(int placeHandle)
    {
        if (!Content.Places.Contains(placeHandle))
        {
            return false;
        }

        PlaceDef def = Content.Places[placeHandle];
        if (def.RequiresBuildings > 0 && World.Count<Building>() < def.RequiresBuildings)
        {
            return false;
        }

        if (!string.IsNullOrEmpty(def.RequiresBuilding) && !HasBuilding(def.RequiresBuilding))
        {
            return false;
        }

        if (!string.IsNullOrEmpty(def.RequiresResearch))
        {
            if (!Content.Research.TryGet(def.RequiresResearch, out _, out int researchHandle)
                || !IsResearchUnlocked(researchHandle))
            {
                return false;
            }
        }

        return true;
    }

    public int UnlockedLicenseCount()
    {
        int count = 0;
        for (int handle = 0; handle < Content.Licenses.Count; handle++)
        {
            if (IsLicenseUnlocked(handle))
            {
                count++;
            }
        }

        return count;
    }

    public int UnlockedResearchCount()
    {
        int count = 0;
        for (int handle = 0; handle < Content.Research.Count; handle++)
        {
            if (IsResearchUnlocked(handle))
            {
                count++;
            }
        }

        return count;
    }

    public int OpenedPlaceCount()
    {
        int count = 0;
        for (int handle = 0; handle < Content.Places.Count; handle++)
        {
            if (IsPlaceOpened(handle))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>世界里是否已有指定 id 的已建成建筑（工地不算）。</summary>
    private bool HasBuilding(string buildingId)
    {
        if (!Content.Buildings.TryGetHandle(buildingId, out int expected))
        {
            return false;
        }

        IReadOnlyList<EntityId> buildings = World.EntitiesWith<Building>();
        for (int i = 0; i < buildings.Count; i++)
        {
            if (World.Get<Building>(buildings[i]).BuildingHandle == expected)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 执照覆盖：目标 id 没被任何同类别执照列出 → 不设门；被列出 → 任一执照已解锁即可。
    /// </summary>
    private bool LicenseAllows(LicenseKind kind, string targetId)
    {
        bool gated = false;
        for (int handle = 0; handle < Content.Licenses.Count; handle++)
        {
            LicenseDef def = Content.Licenses[handle];
            if (def.Kind != kind || !TargetsContains(def, targetId))
            {
                continue;
            }

            gated = true;
            if (IsLicenseUnlocked(handle))
            {
                return true;
            }
        }

        return !gated;
    }

    private static bool TargetsContains(LicenseDef def, string targetId)
    {
        for (int i = 0; i < def.Targets.Count; i++)
        {
            if (string.Equals(def.Targets[i], targetId, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private bool ResearchAllowsCrop(CropDef def)
    {
        bool directOk = true;
        if (!string.IsNullOrEmpty(def.RequiresResearch))
        {
            directOk = Content.Research.TryGet(def.RequiresResearch, out _, out int required)
                && IsResearchUnlocked(required);
        }

        bool unlockGated = false;
        bool unlockOk = false;
        for (int handle = 0; handle < Content.Research.Count; handle++)
        {
            ResearchDef research = Content.Research[handle];
            if (research.Effect != ResearchEffect.UnlockCrop
                || !string.Equals(research.Target, def.Id, StringComparison.Ordinal))
            {
                continue;
            }

            unlockGated = true;
            if (IsResearchUnlocked(handle))
            {
                unlockOk = true;
            }
        }

        return directOk && (!unlockGated || unlockOk);
    }

    // —— ISkillRules ——

    // 本批只做「买技能 / 刷货架」闭环；技能数值加成尚未接入种植、收获与售价公式。
    public SkillModifiers Modifiers => SkillModifiers.None;

    public bool IsGranted(int skillHandle) => _owner.IsSkillGranted(skillHandle);

    public IReadOnlyList<int> Granted => _owner.GrantedSkillHandles;

    public int ShopSlotCount => Content.SkillShop.SlotCount;

    public int ShopSkillAt(int slot) => _owner.SkillOfferAt(slot).SkillHandle;

    public long ShopPriceAt(int slot) => _owner.SkillOfferAt(slot).Price;

    public bool IsShopSlotSold(int slot) => _owner.SkillOfferAt(slot).Sold;

    public long ShopRefreshCost => Content.SkillShop.RefreshCost;

    public long TicksUntilShopRefresh()
    {
        long until = _owner.ShopStateTyped.NextRefreshTick - Tick;
        return until > 0 ? until : 0;
    }

    // —— IInventoryRules ——

    public int CountUnits(int cropHandle)
    {
        if (!Content.Crops.Contains(cropHandle))
        {
            return 0;
        }

        return _owner.Barn.TryGetValue(Content.Crops[cropHandle].Id, out int units) ? units : 0;
    }

    public int CountUnits(int cropHandle, int quality) => quality == 0 ? CountUnits(cropHandle) : 0;

    public int CountItems(int itemHandle) =>
        Content.Items.Contains(itemHandle) ? _owner.ItemUnitsOf(itemHandle) : 0;

    public long BarnValue()
    {
        long total = 0;
        foreach (KeyValuePair<string, int> pair in _owner.Barn)
        {
            if (Content.Crops.TryGet(pair.Key, out CropDef def, out _))
            {
                total += def.SellPrice * pair.Value;
            }
        }

        return total;
    }

    public int BarnSlotCount()
    {
        int count = 0;
        foreach (int units in _owner.Barn.Values)
        {
            if (units > 0)
            {
                count++;
            }
        }

        return count;
    }

    // —— IEconomyRules ——

    public long Gold => _owner.Gold;

    /// <summary>当前份额下的再入股金额：每次按成本上涨百分比线性加价。</summary>
    public long InvestmentCost(int investmentHandle)
    {
        if (!Content.Investments.Contains(investmentHandle))
        {
            return 0;
        }

        InvestmentDef def = Content.Investments[investmentHandle];
        int shares = _owner.InvestmentShares(investmentHandle);
        long cost = def.Cost
            * (100L + Math.Max(0, def.CostUpPercent) * (long)shares)
            / 100L;
        return Math.Max(0, cost);
    }

    /// <summary>
    /// 某公司某月的分红：基础月分红 × 份额，再按波动万分比做确定性偏移。
    /// dev 不在月末真正结算，只供面板展示。
    /// </summary>
    public long InvestmentDividend(int investmentHandle, int monthIndex)
    {
        if (!Content.Investments.Contains(investmentHandle))
        {
            return 0;
        }

        int shares = _owner.InvestmentShares(investmentHandle);
        if (shares <= 0)
        {
            return 0;
        }

        InvestmentDef def = Content.Investments[investmentHandle];
        long amount = def.MonthlyDividend * shares;
        if (def.VolatilityBp <= 0 || amount <= 0)
        {
            return amount;
        }

        long span = amount * def.VolatilityBp / 10000;
        if (span <= 0)
        {
            return amount;
        }

        long hash = ((long)(investmentHandle + 1) * 73856093L)
            ^ ((long)(monthIndex + 1) * 19349663L);
        hash &= 0x7fffffffL;
        long offset = hash % (2 * span + 1) - span;
        return Math.Max(0, amount + offset);
    }

    public long MonthlyInvestmentIncome()
    {
        int monthIndex = (int)_owner.Calendar.MonthIndex(Tick);
        long total = 0;
        for (int handle = 0; handle < Content.Investments.Count; handle++)
        {
            total += InvestmentDividend(handle, monthIndex);
        }

        return total;
    }

    public long MonthlyTourismIncome() => 0;

    public int MonthlyVisitors() => 0;

    public int DailyVisitors() => 0;

    public int VisitorSatisfaction() => 0;

    public int AverageVisitorSatisfaction() => 0;

    public int RequestProgressPercent(int requestHandle)
    {
        if (!Content.Requests.Contains(requestHandle))
        {
            return 0;
        }

        RequestDef def = Content.Requests[requestHandle];
        int required = 0;
        int delivered = 0;
        for (int i = 0; i < def.Requirements.Count; i++)
        {
            RequestRequirementDef requirement = def.Requirements[i];
            if (!Content.Crops.TryGetHandle(requirement.Crop, out int cropHandle))
            {
                continue;
            }

            required += requirement.Units;
            delivered += Math.Min(
                requirement.Units,
                _owner.RequestDeliveredUnits(requestHandle, cropHandle));
        }

        return required <= 0 ? 0 : (int)((long)delivered * 100 / required);
    }

    public int RequestRemaining(int requestHandle, int cropHandle)
    {
        if (!Content.Requests.Contains(requestHandle) || !Content.Crops.Contains(cropHandle))
        {
            return 0;
        }

        string cropId = Content.Crops[cropHandle].Id;
        RequestDef def = Content.Requests[requestHandle];
        for (int i = 0; i < def.Requirements.Count; i++)
        {
            if (string.Equals(def.Requirements[i].Crop, cropId, StringComparison.Ordinal))
            {
                return Math.Max(
                    0,
                    def.Requirements[i].Units - _owner.RequestDeliveredUnits(requestHandle, cropHandle));
            }
        }

        return 0;
    }

    public bool IsRequestCompleted(int requestHandle) =>
        _owner.RequestPhaseOf(requestHandle) == RequestPhase.Finished;

    public int RequestRemainingMonths(int requestHandle)
    {
        if (!Content.Requests.Contains(requestHandle)
            || _owner.RequestPhaseOf(requestHandle) != RequestPhase.Accepted)
        {
            return 0;
        }

        long remaining = _owner.RequestDeadlineTick(requestHandle) - _owner.Tick;
        if (remaining <= 0)
        {
            return 0;
        }

        int ticksPerMonth = Math.Max(1, _owner.Calendar.TicksPerMonth);
        return (int)((remaining + ticksPerMonth - 1) / ticksPerMonth);
    }

    // —— IRankingRules ——

    public long FarmScore() => 0;

    public int FarmRank() => 0;

    public int TotalRanked() => 0;

    public long BestFarmScore() => 0;

    public int CropRankingRank(int rankingHandle) => 0;

    public int CropRankingBest(int rankingHandle) => 0;

    public long FarmRankingValue(int rankingHandle) => -1;

    public int FarmRankingRank(int rankingHandle) => 0;

    public int FarmRankingBest(int rankingHandle) => 0;

    // —— ITourRules ——

    /// <summary>
    /// 按当前局面评分：评分基数 + 吸引力 + 人气 + 建筑贡献 + 角色满足度贡献，
    /// 每一项按 <see cref="TourTuning.ComponentCap"/> 截断，最后按评分上限截断。
    /// dev 没有角色与生效组合，角色项恒 0，组合项不接；正式口径由模拟层负责。
    /// </summary>
    public int TourScore(int tourHandle)
    {
        if (!Content.Tours.Contains(tourHandle))
        {
            return 0;
        }

        TourDef def = Content.Tours[tourHandle];
        TourTuning tuning = Content.Tuning.Tour;
        int score = def.ScoreBase;
        score += Math.Min(tuning.ComponentCap, Math.Max(0, def.Appeal));
        score += Math.Min(tuning.ComponentCap, Math.Max(0, def.Popular));
        score += Math.Min(
            tuning.ComponentCap,
            World.Count<Building>() * tuning.RebuildBuildingScore);
        score += Math.Min(
            tuning.ComponentCap,
            AverageCharacterSatisfaction() / Math.Max(1, tuning.RebuildCharacterDivisor));
        return Math.Clamp(score, 0, tuning.ScoreCap);
    }

    /// <summary>已发现观光点的吸引力合计；未发现的点不计入。</summary>
    public int TourAppeal()
    {
        int total = 0;
        for (int handle = 0; handle < Content.Tours.Count; handle++)
        {
            if (IsTourDiscovered(handle))
            {
                total += Math.Max(0, Content.Tours[handle].Appeal);
            }
        }

        return total;
    }

    public bool IsTourDiscovered(int tourHandle) =>
        Content.Tours.Contains(tourHandle)
        && _owner.TourStateOf(tourHandle).Phase != TourPhase.Unfound;

    /// <summary>从未执行过不冷却；冷却月数按绝对月序号比较，跨年不会回绕。</summary>
    public bool IsTourOnCooldown(int tourHandle)
    {
        if (!Content.Tours.Contains(tourHandle))
        {
            return false;
        }

        TourDef def = Content.Tours[tourHandle];
        TourState state = _owner.TourStateOf(tourHandle);
        if (state.Phase == TourPhase.Unfound
            || state.LastExecMonth < 0
            || def.CooldownMonths <= 0)
        {
            return false;
        }

        long monthIndex = _owner.Calendar.MonthIndex(Tick);
        return monthIndex < (long)state.LastExecMonth + def.CooldownMonths;
    }

    public int FoundCount()
    {
        int count = 0;
        for (int handle = 0; handle < Content.Tours.Count; handle++)
        {
            if (IsTourDiscovered(handle))
            {
                count++;
            }
        }

        return count;
    }

    public int FinishedCount()
    {
        int count = 0;
        for (int handle = 0; handle < Content.Tours.Count; handle++)
        {
            if (Content.Tours.Contains(handle)
                && _owner.TourStateOf(handle).Phase == TourPhase.Finished)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>dev 没有角色内容，平均满足度固定为 0。</summary>
    public int AverageCharacterSatisfaction() => 0;

    // —— IContestRules ——

    /// <summary>本月是否开放：本月记录存在且不是隐藏阶段；已评后仍算本月赛事。</summary>
    public bool IsOpen(int contestHandle)
    {
        if (!Content.Contests.Contains(contestHandle))
        {
            return false;
        }

        ContestState state = _owner.ContestStateOf(contestHandle);
        long monthIndex = _owner.Calendar.MonthIndex(Tick);
        return state.Phase != ContestPhase.Hidden
            && state.LastMonthIndex == monthIndex;
    }

    public bool IsEntered(int contestHandle)
    {
        if (!Content.Contests.Contains(contestHandle))
        {
            return false;
        }

        ContestPhase phase = _owner.ContestStateOf(contestHandle).Phase;
        return phase is ContestPhase.Entered or ContestPhase.Judged;
    }

    public bool IsJudged(int contestHandle) =>
        Content.Contests.Contains(contestHandle)
        && _owner.ContestStateOf(contestHandle).Phase == ContestPhase.Judged;

    /// <summary>
    /// 第 N 位对手的分数：没有评分表时按底分 + 确定性浮动。
    /// 随机量由「赛事 id + 月序号 + 对手下标」的 FNV-1a 种子驱动。
    /// </summary>
    public int RivalScore(int contestHandle, int monthIndex, int rivalIndex)
    {
        if (!Content.Contests.Contains(contestHandle))
        {
            return 0;
        }

        ContestDef def = Content.Contests[contestHandle];
        if (rivalIndex < 0 || rivalIndex >= ContestRivalCount(def))
        {
            return 0;
        }

        int spread = Math.Max(0, def.RivalSpread);
        uint seed = DevSimulation.Fnv1a(def.Id + ":" + monthIndex + ":" + rivalIndex);
        int roll = spread > 0 ? (int)(seed % (uint)(spread + 1)) : 0;
        return Math.Max(0, def.RivalBaseScore + roll);
    }

    /// <summary>名次 = 1 + 分数严格高于玩家的对手数（同分对手排在玩家之后）。</summary>
    public int RankOf(int contestHandle, int monthIndex, int playerScore)
    {
        if (!Content.Contests.Contains(contestHandle))
        {
            return 0;
        }

        ContestDef def = Content.Contests[contestHandle];
        int rank = 1;
        int count = ContestRivalCount(def);
        for (int i = 0; i < count; i++)
        {
            if (RivalScore(contestHandle, monthIndex, i) > playerScore)
            {
                rank++;
            }
        }

        return rank;
    }

    /// <summary>对手数：有评分表按行数，否则按 RivalCount，统一受 RivalCountMax 截断。</summary>
    internal int ContestRivalCount(ContestDef def)
    {
        int count = def.Judgement.Count > 0 && def.RivalTaste.Count > 0
            ? def.RivalTaste.Count
            : def.RivalCount;
        return Math.Clamp(count, 0, Math.Max(0, Content.Tuning.Contest.RivalCountMax));
    }

    /// <summary>已夺冠赛事给该作物的人气加成百分比合计。</summary>
    public int CropPopularBonus(int cropHandle)
    {
        if (!Content.Crops.Contains(cropHandle))
        {
            return 0;
        }

        string cropId = Content.Crops[cropHandle].Id;
        int total = 0;
        for (int handle = 0; handle < Content.Contests.Count; handle++)
        {
            ContestDef def = Content.Contests[handle];
            if (string.Equals(def.Crop, cropId, StringComparison.Ordinal)
                && _owner.ContestStateOf(handle).Won)
            {
                total += Math.Max(0, def.PopularBonusPercent);
            }
        }

        return total;
    }

    // —— IProductionRules ——

    public int AnimalCount(int animalHandle)
    {
        int count = 0;
        IReadOnlyList<EntityId> animals = World.EntitiesWith<Animal>();
        for (int i = 0; i < animals.Count; i++)
        {
            if (World.Get<Animal>(animals[i]).AnimalHandle == animalHandle)
            {
                count++;
            }
        }

        return count;
    }

    public int HungryAnimalCount(int animalHandle)
    {
        int count = 0;
        IReadOnlyList<EntityId> animals = World.EntitiesWith<Animal>();
        for (int i = 0; i < animals.Count; i++)
        {
            Animal animal = World.Get<Animal>(animals[i]);
            if (animal.AnimalHandle == animalHandle && animal.FeedCycles <= 0)
            {
                count++;
            }
        }

        return count;
    }

    public long FeedUnitsNeeded(int animalHandle)
    {
        if (!Content.Animals.Contains(animalHandle))
        {
            return 0;
        }

        AnimalDef def = Content.Animals[animalHandle];
        return string.IsNullOrEmpty(def.FeedCrop) || def.FeedUnits <= 0
            ? 0
            : (long)def.FeedUnits * HungryAnimalCount(animalHandle);
    }

    public bool IsNodeReady(int nodeHandle) =>
        World.TryFind<GatherNode>(nodeHandle, out EntityId node)
        && World.Get<GatherNode>(node).Remaining > 0;

    public int NodeRemaining(int nodeHandle) =>
        World.TryFind<GatherNode>(nodeHandle, out EntityId node)
            ? World.Get<GatherNode>(node).Remaining
            : 0;

    public long NodeTicksUntilRegrow(int nodeHandle)
    {
        if (!World.TryFind<GatherNode>(nodeHandle, out EntityId entity))
        {
            return -1;
        }

        GatherNode node = World.Get<GatherNode>(entity);
        if (node.Remaining > 0 || node.RegrowTick <= 0)
        {
            return -1;
        }

        return Math.Max(0, node.RegrowTick - Tick);
    }

    public int VehicleCapacity(EntityId vehicle)
    {
        if (!World.TryGet(vehicle, out Vehicle state)
            || !Content.Vehicles.Contains(state.VehicleHandle))
        {
            return 0;
        }

        VehicleDef definition = Content.Vehicles[state.VehicleHandle];
        int maxLevel = Math.Max(1, definition.MaxLevel);
        int level = Math.Clamp(state.Level, 1, maxLevel);
        return definition.Capacity + (level - 1) * definition.UpgradeCapacity;
    }

    public long VehicleUpgradeCost(EntityId vehicle)
    {
        if (!World.TryGet(vehicle, out Vehicle state)
            || !Content.Vehicles.Contains(state.VehicleHandle))
        {
            return -1;
        }

        VehicleDef definition = Content.Vehicles[state.VehicleHandle];
        if (state.Level >= Math.Max(1, definition.MaxLevel))
        {
            return -1;
        }

        return definition.UpgradeCost * Math.Max(1, state.Level);
    }

    // —— IMapRules ——

    public bool IsInBounds(int x, int y) => x >= 0 && y >= 0 && x < Content.Map.Width && y < Content.Map.Height;

    public bool IsRoad(int x, int y)
    {
        IReadOnlyList<EntityId> tiles = World.EntitiesWith<Tile, GridPosition>();
        for (int i = 0; i < tiles.Count; i++)
        {
            GridPosition at = World.Get<GridPosition>(tiles[i]);
            Tile tile = World.Get<Tile>(tiles[i]);
            if (at.X == x && at.Y == y)
            {
                return tile.Kind == TileKind.Road;
            }
        }

        return false;
    }

    public int RoadMask(int x, int y) => 0;

    public int RoadCount()
    {
        int count = 0;
        IReadOnlyList<EntityId> tiles = World.EntitiesWith<Tile>();
        for (int i = 0; i < tiles.Count; i++)
        {
            if (World.Get<Tile>(tiles[i]).Kind == TileKind.Road)
            {
                count++;
            }
        }

        return count;
    }

    public bool IsPlotSlot(int x, int y) => PlotSlotIndex(x, y) >= 0;

    public int PlotSlotIndex(int x, int y)
    {
        IReadOnlyList<PlotSlotDef> slots = Content.Map.Plots;
        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i].X == x && slots[i].Y == y)
            {
                return i;
            }
        }

        return -1;
    }

    public GridPoint PlotSlotCell(int slotIndex) =>
        slotIndex >= 0 && slotIndex < Content.Map.Plots.Count
            ? new GridPoint(Content.Map.Plots[slotIndex].X, Content.Map.Plots[slotIndex].Y)
            : new GridPoint(0, 0);

    public GridPoint QueueCell(int queueIndex) =>
        queueIndex >= 0 && queueIndex < Content.Map.VisitorQueue.Count
            ? Content.Map.VisitorQueue[queueIndex]
            : new GridPoint(0, 0);

    public IReadOnlyList<GridPoint> FindPath(GridPoint from, GridPoint to) => Array.Empty<GridPoint>();

    public int PathCost(IReadOnlyList<GridPoint> path) => path is { Count: > 1 } ? (path.Count - 1) * 10 : -1;

    private static bool SeasonAllows(CropDef def, int seasonIndex)
    {
        if (def.Seasons.Count == 0)
        {
            return true;
        }

        for (int i = 0; i < def.Seasons.Count; i++)
        {
            if (def.Seasons[i] == seasonIndex)
            {
                return true;
            }
        }

        return false;
    }
}
