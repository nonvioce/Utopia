using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Events;
using Funfun.Sim.Rules;
using Funfun.Sim.Spatial;
using Funfun.Sim.State;
using Funfun.Sim.Time;

namespace Funfun.Game.DevSim;

/// <summary>
/// dev-only 的最小模拟：8×8 地块、钱包、时间推进、作物阶段生长、事件队列与最小命令集。
/// 只用于给表现层喂数据，不代表真实玩法规则。
/// </summary>
public sealed class DevSimulation : ISimulation
{
    private const int StageTicks = 150;
    private const int NewGameStartHour = 9;
    private const int FeedCyclesPerFeed = 1;
    private const long ProgressPerTick = RuleUnits.ProgressPerTick / StageTicks;

    /// <summary>事件日志上限：超出按 Seq 淘汰最旧一条。</summary>
    public const int MaxLogEntries = 50;

    // 畜栏范围与 BuildAnimals 的摆位一致：x=1..5、y=22..26。
    // 空位查找只服务 dev 假模拟器，正式模拟层有自己的畜栏规则。
    private const int PenLeft = 1;
    private const int PenRight = 5;
    private const int PenTop = 22;
    private const int PenBottom = 26;

    // 压测布局：20 栋建筑全部避让 64 块耕地（x1..8 / y3..10）与顶部动物区。
    // 坐标是占地左上角，占地尺寸仍由 DevContent.Buildings 决定，表现层不重算。
    private static readonly (string Id, int X, int Y)[] StressBuildingLayout =
    {
        ("house_b", 10, 0), ("barn", 18, 0),
        ("shop", 25, 0), ("shop", 25, 4), ("shop", 25, 8),
        ("shop", 10, 8), ("shop", 14, 8), ("shop", 18, 8),
        ("house_b", 1, 12), ("barn", 10, 12), ("house_a", 18, 12), ("workshop", 24, 12),
        ("granary", 28, 12), ("granary", 28, 18), ("granary", 28, 24),
        ("coop", 1, 20), ("warehouse", 5, 20), ("house_a", 10, 20),
        ("house_b", 15, 20), ("workshop", 23, 20),
    };

    // 压测动物：顶部 3 行、x1..9；避开右侧建筑区（x>=10）。
    private static readonly (string Id, int X, int Y)[] StressAnimalLayout =
    {
        ("chicken", 1, 0), ("chicken", 2, 0), ("chicken", 3, 0), ("chicken", 4, 0),
        ("chicken", 5, 0), ("cow", 6, 0), ("chicken", 7, 0), ("chicken", 8, 0), ("cow", 9, 0),
        ("chicken", 1, 1), ("chicken", 2, 1), ("cow", 3, 1), ("chicken", 4, 1),
        ("chicken", 5, 1), ("cow", 6, 1), ("chicken", 7, 1),
        ("chicken", 1, 2), ("chicken", 2, 2), ("cow", 3, 2), ("chicken", 4, 2),
    };

    // 压测工人沿 y=11 的空行走廊来回，避免穿建筑/耕地的视觉噪声。
    private static readonly GridPoint[] StressWorkerPath =
    {
        new(1, 11), new(10, 11),
    };

    private sealed class WorkerAgent
    {
        public EntityId Entity;
        public GridPoint[] Path = Array.Empty<GridPoint>();
        public int PathIndex;
        public int TicksInPhase;
        public string Phase = "move";
        public int NextMoveTick;
        public int LunchDay = -1;
        public GridPoint LastCell;
    }

    private sealed class VisitorAgent
    {
        public EntityId Entity;
        public GridPoint[] Path = Array.Empty<GridPoint>();
        public int PathIndex;
        public int NextMoveTick;
        public long LeaveTick;
        public int Index;
    }

    /// <summary>dev 委托运行时：阶段、截止 tick 与「作物句柄 → 已交数」。</summary>
    private sealed class RequestRuntime
    {
        public RequestPhase Phase;
        public long AcceptedTick;
        public long DeadlineTick;
        public readonly Dictionary<int, int> Delivered = new();
    }

    private readonly DevWorld _world = new();
    private readonly List<ISimEvent> _events = new();
    private readonly List<int> _plotIds = new();
    private readonly Dictionary<(int X, int Y), int> _plotIdByCell = new();
    private readonly Dictionary<int, int> _landStateIds = new();
    private readonly Dictionary<int, int> _obstacleStateIds = new();
    private readonly Dictionary<int, int> _licenseStateIds = new();
    private readonly Dictionary<int, int> _researchStateIds = new();
    private readonly Dictionary<int, int> _placeStateIds = new();
    private readonly Dictionary<int, int> _investmentStateIds = new();
    private readonly Dictionary<int, int> _tourStateIds = new();
    private readonly Dictionary<int, int> _contestStateIds = new();
    private readonly Dictionary<int, int> _storyStateIds = new();
    private readonly Dictionary<string, int> _barn = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _barnSlotIds = new(StringComparer.Ordinal);
    // 道具持有数按内容表句柄存；实体 id 同步维护，0 持有即销毁 ItemStack 实体。
    private readonly Dictionary<int, int> _itemUnits = new();
    private readonly Dictionary<int, int> _itemStackIds = new();
    private readonly List<EntityId> _jobs = new();
    private readonly List<WorkerAgent> _workers = new();
    private readonly List<VisitorAgent> _visitors = new();
    private readonly List<RequestRuntime> _requests = new();
    private readonly List<int> _skillOfferIds = new();
    private readonly List<int> _bibleIds = new();
    private readonly List<int> _grantOrder = new();
    private readonly Dictionary<int, long> _grantedTicks = new();
    private readonly DevContent _content;
    private readonly DevCalendar _calendar;
    private readonly DevRules _rules;

    private long _tick;
    private long _seq;
    private long _logSeq;
    private long _gold;
    private long _lastUpdateMs = -1;
    private long _pendingMs;
    private int _speed = 1;
    private bool _paused;
    private int _walletId;
    private int _clockId;
    private int _weatherId;
    private int _weatherHandle = -1;
    private int _skillShopId;
    private int _deliveryId;
    private int _nextVisitorIndex = 1;
    private long _nextVisitorSpawnTick = 240;

    public DevSimulation(DevContent content, long startRealUnixMs)
    {
        _content = content;
        _calendar = new DevCalendar(content.Time);
        _rules = new DevRules(this);
        _lastUpdateMs = startRealUnixMs;
        // dev 新档从白天 09:00 开始：首屏不是夜晚，也不影响正式模拟层口径。
        _tick = NewGameStartTick(content.Time);
        _nextVisitorSpawnTick = _tick + 240;
        InitializeRequests();
        BuildWorld(content.NewGame.Gold);
        // 新档先生成当天顾客订单；事件先入队列，等 SimHost 绑定后统一消费。
        InitializeDelivery(announce: true);
        // 新档在构造期就把本月及更早月份上架的剧情放进世界；
        // StoryAvailable 先入事件队列，等 SimHost 绑定后统一消费。
        ActivateDueStories(announce: true);
    }

    /// <summary>按内容表重建委托运行时；开局可接的进入 Available，其余先 Hidden。</summary>
    private void InitializeRequests()
    {
        _requests.Clear();
        long monthIndex = _calendar.MonthIndex(_tick);
        for (int i = 0; i < _content.Requests.Count; i++)
        {
            RequestDef def = _content.Requests[i];
            bool available = def.AvailableAtStart
                || (def.AvailableMonth > 0 && monthIndex >= def.AvailableMonth);
            _requests.Add(new RequestRuntime
            {
                Phase = available ? RequestPhase.Available : RequestPhase.Hidden,
            });
        }
    }

    private static long NewGameStartTick(TimeDef time)
    {
        long ticksPerHour = Math.Max(1, time.TicksPerDay / time.HoursPerDay);
        return ticksPerHour * NewGameStartHour;
    }

    internal DevContent ContentTyped => _content;

    internal DevWorld WorldTyped => _world;

    internal Dictionary<string, int> Barn => _barn;

    internal long Gold => _gold;

    internal int WorkerCount => _workers.Count;

    internal RequestPhase RequestPhaseOf(int requestHandle) =>
        requestHandle >= 0 && requestHandle < _requests.Count
            ? _requests[requestHandle].Phase
            : RequestPhase.Hidden;

    internal long RequestDeadlineTick(int requestHandle) =>
        requestHandle >= 0 && requestHandle < _requests.Count
            ? _requests[requestHandle].DeadlineTick
            : 0;

    internal int RequestDeliveredUnits(int requestHandle, int cropHandle)
    {
        if (requestHandle < 0 || requestHandle >= _requests.Count)
        {
            return 0;
        }

        return _requests[requestHandle].Delivered.TryGetValue(cropHandle, out int delivered)
            ? delivered
            : 0;
    }

    internal SkillShopState ShopStateTyped =>
        _world.TryGet(new EntityId(_skillShopId), out SkillShopState state) ? state : default;

    internal SkillOffer SkillOfferAt(int slot)
    {
        if (slot < 0 || slot >= _skillOfferIds.Count
            || !_world.TryGet(new EntityId(_skillOfferIds[slot]), out SkillOffer offer))
        {
            return new SkillOffer { SkillHandle = -1 };
        }

        return offer;
    }

    internal bool IsSkillGranted(int skillHandle) => _grantedTicks.ContainsKey(skillHandle);

    internal IReadOnlyList<int> GrantedSkillHandles => _grantOrder;

    internal bool IsLicenseStateUnlocked(int licenseHandle) =>
        _licenseStateIds.TryGetValue(licenseHandle, out int licenseEntity)
        && _world.TryGet(new EntityId(licenseEntity), out LicenseState license)
        && license.Unlocked;

    internal bool IsResearchStateUnlocked(int researchHandle) =>
        _researchStateIds.TryGetValue(researchHandle, out int researchEntity)
        && _world.TryGet(new EntityId(researchEntity), out ResearchState research)
        && research.Unlocked;

    internal PlacePhase PlacePhaseOf(int placeHandle) =>
        _placeStateIds.TryGetValue(placeHandle, out int placeEntity)
        && _world.TryGet(new EntityId(placeEntity), out PlaceState place)
            ? place.Phase
            : PlacePhase.Unopened;

    /// <summary>当前份额；没有投资状态时按 0 处理。</summary>
    internal int InvestmentShares(int investmentHandle) =>
        _investmentStateIds.TryGetValue(investmentHandle, out int investmentEntity)
        && _world.TryGet(new EntityId(investmentEntity), out InvestmentState investment)
            ? investment.ExecCount
            : 0;

    /// <summary>观光点状态；没有状态实体时按未发现处理。</summary>
    internal TourState TourStateOf(int tourHandle) =>
        _tourStateIds.TryGetValue(tourHandle, out int tourEntity)
        && _world.TryGet(new EntityId(tourEntity), out TourState tour)
            ? tour
            : default;

    /// <summary>评鉴状态；没有状态实体时按未开放处理。</summary>
    internal ContestState ContestStateOf(int contestHandle) =>
        _contestStateIds.TryGetValue(contestHandle, out int contestEntity)
        && _world.TryGet(new EntityId(contestEntity), out ContestState contest)
            ? contest
            : default;

    /// <summary>剧情进度；没有状态实体表示该剧情还没上架。</summary>
    internal StoryState StoryStateOf(int storyHandle) =>
        _storyStateIds.TryGetValue(storyHandle, out int storyEntity)
        && _world.TryGet(new EntityId(storyEntity), out StoryState story)
            ? story
            : default;

    internal bool HasStoryState(int storyHandle) => _storyStateIds.ContainsKey(storyHandle);

    public SimApiVersion ApiVersion => SimApiVersion.Current;

    public IWorldView World => _world;

    public IContent Content => _content;

    public ICalendar Calendar => _calendar;

    public IRules Rules => _rules;

    public long Tick => _tick;

    public GameDate Date => _calendar.Resolve(_tick);

    public int Speed => _speed;

    public bool IsPaused => _paused;

    public IReadOnlyList<ModSystemFailure> ModSystemFailures => Array.Empty<ModSystemFailure>();

    public void SetPaused(bool paused)
    {
        _paused = paused;
        _pendingMs = 0;
        _lastUpdateMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    }

    public TickAdvanceResult Update(long realNowUnixMs)
    {
        if (_paused)
        {
            _lastUpdateMs = realNowUnixMs;
            return new TickAdvanceResult(0, 0, false, false, 0, 0);
        }

        if (_lastUpdateMs < 0)
        {
            _lastUpdateMs = realNowUnixMs;
            return new TickAdvanceResult(0, 0, false, false, 0, 0);
        }

        long delta = realNowUnixMs - _lastUpdateMs;
        _lastUpdateMs = realNowUnixMs;
        if (delta < 0)
        {
            _pendingMs = 0;
            return new TickAdvanceResult(0, delta, false, true, 0, 0);
        }

        _pendingMs += delta * _speed;
        long totalTicks = _pendingMs / Calendar.RealMsPerTick;
        _pendingMs %= Calendar.RealMsPerTick;
        long run = Math.Min(totalTicks, 600);
        if (totalTicks > run)
        {
            _pendingMs += (totalTicks - run) * Calendar.RealMsPerTick;
        }

        for (long i = 0; i < run; i++)
        {
            StepOne();
        }

        return new TickAdvanceResult((int)run, delta, false, false, 0, 0);
    }

    public void Step(int ticks = 1)
    {
        if (ticks < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(ticks));
        }

        for (int i = 0; i < ticks; i++)
        {
            StepOne();
        }
    }

    public CommandResult Execute(ICommand command)
    {
        if (command is null)
        {
            throw new ArgumentNullException(nameof(command));
        }

        CommandResult check = Validate(command);
        if (!check.IsSuccess)
        {
            return check;
        }

        switch (command)
        {
            case PlantCrop plant:
                Plant(plant);
                return check;

            case WaterPlot water:
                Water(water);
                return check;

            case HarvestPlot harvest:
                return Harvest(harvest);

            case TillPlot till:
                return Till(till);

            case FallowPlot fallow:
                return Fallow(fallow);

            case SetPlotPlan plan:
                return SetPlan(plan);

            case SetPreferredWorker preferred:
                return SetPreferredWorker(preferred);

            case SellCrop sell:
                return Sell(sell);

            case StartFactoryJob start:
                return StartFactory(start);

            case Combine combine:
                return CombineNow(combine);

            case Gather gather:
                return GatherNow(gather);

            case BuyVehicle buyVehicle:
                return BuyVehicleNow(buyVehicle);

            case UpgradeVehicle upgradeVehicle:
                return UpgradeVehicleNow(upgradeVehicle);

            case FeedAnimals feed:
                return Feed(feed);

            case BuyAnimal buy:
                return Buy(buy);

            case BuyItem buyItem:
                return BuyOneItem(buyItem);

            case UseItem useItem:
                return UseOneItem(useItem);

            case UseItemAt useItemAt:
                return UseOneItemAt(useItemAt);

            case GrantItem grantItem:
                return GrantOneItem(grantItem);

            case AcceptRequest accept:
                return Accept(accept);

            case DeliverRequestAll deliver:
                return DeliverAll(deliver);

            case DeliverRequest deliver:
                return DeliverOne(deliver);

            case SetSpeed setSpeed:
                _speed = setSpeed.Speed;
                Emit(new SpeedChanged(_tick, ++_seq, _speed));
                return check;

            case BuySkill buy:
                return BuySkillFromShop(buy);

            case RefreshSkillShop:
                return RefreshSkillShopNow(paid: true);

            case PurchaseLicense license:
                return PurchaseLicenseNow(license);

            case PurchaseResearch research:
                return PurchaseResearchNow(research);

            case OpenPlace place:
                return OpenPlaceNow(place);

            case PurchaseInvestment investment:
                return PurchaseInvestmentNow(investment);

            case DiscoverTours:
                return DiscoverToursNow();

            case ExecuteTour tour:
                return ExecuteTourNow(tour);

            case EnterContest enter:
                return EnterContestNow(enter);

            case SubmitContest submit:
                return SubmitContestNow(submit);

            case ChooseStory story:
                return ChooseStoryNow(story);

            case FulfillDelivery delivery:
                return FulfillDeliveryNow(delivery);

            case PlaceBuilding place:
                return PlaceBuildingNow(place.BuildingId, place.X, place.Y);

            case PlaceBuildingAtNextFree next:
            {
                if (!TryFindFreeOrigin(next.BuildingId, out int x, out int y))
                {
                    return CommandResult.Fail(CommandError.NoFreeCell);
                }

                return PlaceBuildingNow(next.BuildingId, x, y);
            }

            case DemolishBuilding demolish:
                return DemolishBuildingNow(demolish.X, demolish.Y);

            case PlaceRoad road:
                return PlaceRoadNow(road.X, road.Y);

            case RemoveRoad road:
                return RemoveRoadNow(road.X, road.Y);

            case PlaceRoadAny:
            {
                if (!TryFindRoadCell(out int x, out int y))
                {
                    return CommandResult.Fail(CommandError.NoFreeCell);
                }

                return PlaceRoadNow(x, y);
            }

            case RemoveRoadAny:
            {
                if (!TryFindRemoveRoadCell(out int x, out int y))
                {
                    return CommandResult.Fail(CommandError.NoRoad);
                }

                return RemoveRoadNow(x, y);
            }

            case DiscoverBibleEntry discover:
                return DiscoverBible(discover);

            case BuyLand buy:
                return BuyLandNow(buy);

            case ClearObstacle clear:
                return ClearObstacleNow(clear);

            case HireWorker hire:
                return HireWorkerNow(hire);

            case FireWorker fire:
                return FireWorkerNow(fire);

            case BuyEquipment equipment:
                return BuyEquipmentNow(equipment);

            case GrantGold grant:
                SetGold(_gold + grant.Amount);
                return check;

            case GrantSkill grantSkill:
                return GrantSkillNow(grantSkill);

            case ScheduleDelayedEvent:
                // dev 内容表没有延迟事件定义；这里保留契约失败码，等正式内容接入。
                return CommandResult.Fail(CommandError.UnknownContent);

            case AppendEventLog appendLog:
                return AppendEventLogNow(appendLog);

            default:
                return CommandResult.Fail(CommandError.InvalidArgument);
        }
    }

    public CommandResult Validate(ICommand command)
    {
        if (command is null)
        {
            throw new ArgumentNullException(nameof(command));
        }

        switch (command)
        {
            case PlantCrop plant:
            {
                if (!_content.Crops.TryGet(plant.CropId, out CropDef def, out int cropHandle))
                {
                    return CommandResult.Fail(CommandError.UnknownContent);
                }

                EntityId plot = plant.Plot;
                if (!_world.TryGet(plot, out Soil plantSoil))
                {
                    return CommandResult.Fail(CommandError.NotAPlot, entity: plot);
                }

                if (plantSoil.Fallowed)
                {
                    return CommandResult.Fail(CommandError.PlotFallowed, entity: plot);
                }

                if (_world.Has<Crop>(plot))
                {
                    return CommandResult.Fail(CommandError.PlotOccupied, entity: plot);
                }

                if (!def.Plantable)
                {
                    return CommandResult.Fail(CommandError.CropNotPlantable, entity: plot);
                }

                if (!_rules.IsCropAllowed(cropHandle))
                {
                    return CommandResult.Fail(CommandError.CropLocked, entity: plot);
                }

                if (!SeasonAllows(def))
                {
                    return CommandResult.Fail(CommandError.SeasonNotAllowed, entity: plot);
                }

                if (_gold < def.SeedCost)
                {
                    return CommandResult.Fail(CommandError.InsufficientGold, def.SeedCost - _gold, entity: plot);
                }

                return CommandResult.Ok(-def.SeedCost, plot);
            }

            case WaterPlot water:
                if (!_world.TryGet(water.Plot, out Soil _))
                {
                    return CommandResult.Fail(CommandError.NotAPlot, entity: water.Plot);
                }

                if (!_world.Has<Crop>(water.Plot))
                {
                    return CommandResult.Fail(CommandError.NoCrop, entity: water.Plot);
                }

                return CommandResult.Ok(entity: water.Plot);

            case HarvestPlot harvest:
                if (!_world.TryGet(harvest.Plot, out Soil _))
                {
                    return CommandResult.Fail(CommandError.NotAPlot, entity: harvest.Plot);
                }

                if (!_world.TryGet(harvest.Plot, out Crop crop))
                {
                    return CommandResult.Fail(CommandError.NoCrop, entity: harvest.Plot);
                }

                if (!crop.Mature)
                {
                    return CommandResult.Fail(CommandError.CropNotMature, entity: harvest.Plot);
                }

                return CommandResult.Ok(entity: harvest.Plot, amount: _content.Crops[crop.CropHandle].YieldUnits);

            case TillPlot till:
                return ValidateTill(till);

            case FallowPlot fallow:
                return ValidateFallow(fallow);

            case SetPlotPlan plan:
                return ValidateSetPlan(plan);

            case SetPreferredWorker preferred:
                return ValidateSetPreferredWorker(preferred);

            case SellCrop sell:
                if (!_content.Crops.TryGet(sell.CropId, out CropDef sellDef, out _))
                {
                    return CommandResult.Fail(CommandError.UnknownContent);
                }

                if (sell.Units <= 0)
                {
                    return CommandResult.Fail(CommandError.InvalidArgument);
                }

                int stock = StockOf(sell.CropId);
                if (stock < sell.Units)
                {
                    return CommandResult.Fail(CommandError.NotEnoughStock, sell.Units - stock);
                }

                return CommandResult.Ok(sell.Units * sellDef.SellPrice);

            case StartFactoryJob start:
                return ValidateStartFactory(start);

            case Combine combine:
                return ValidateCombine(combine);

            case Gather gather:
                return ValidateGather(gather);

            case BuyVehicle buyVehicle:
                return ValidateBuyVehicle(buyVehicle);

            case UpgradeVehicle upgradeVehicle:
                return ValidateUpgradeVehicle(upgradeVehicle);

            case FeedAnimals feed:
                return ValidateFeed(feed);

            case BuyAnimal buy:
                return ValidateBuyAnimal(buy);

            case BuyItem buyItem:
                return ValidateBuyItem(buyItem);

            case UseItem useItem:
                return ValidateUseItem(useItem);

            case UseItemAt useItemAt:
                return ValidateUseItemAt(useItemAt);

            case GrantItem grantItem:
                return ValidateGrantItem(grantItem);

            case AcceptRequest accept:
                return ValidateAcceptRequest(accept);

            case DeliverRequestAll deliver:
                return ValidateDeliverRequestAll(deliver);

            case DeliverRequest deliver:
                return ValidateDeliverRequest(deliver);

            case SetSpeed setSpeed:
                return _content.Time.SpeedMultipliers.Contains(setSpeed.Speed)
                    ? CommandResult.Ok()
                    : CommandResult.Fail(CommandError.InvalidSpeed);

            case BuySkill buy:
                return ValidateBuySkill(buy);

            case RefreshSkillShop:
                return _gold < _content.SkillShop.RefreshCost
                    ? CommandResult.Fail(
                        CommandError.InsufficientGold,
                        _content.SkillShop.RefreshCost - _gold)
                    : CommandResult.Ok(-_content.SkillShop.RefreshCost);

            case PurchaseLicense license:
                return ValidatePurchaseLicense(license);

            case PurchaseResearch research:
                return ValidatePurchaseResearch(research);

            case OpenPlace place:
                return ValidateOpenPlace(place);

            case PurchaseInvestment investment:
                return ValidatePurchaseInvestment(investment);

            case DiscoverTours:
                // 发现没有失败码：条件不满足时只是新发现 0 处。
                return CommandResult.Ok();

            case ExecuteTour tour:
                return ValidateExecuteTour(tour);

            case EnterContest enter:
                return ValidateEnterContest(enter);

            case SubmitContest submit:
                return ValidateSubmitContest(submit);

            case ChooseStory story:
                return ValidateChooseStory(story);

            case FulfillDelivery:
                return ValidateFulfillDelivery();

            case GrantSkill grantSkill:
                if (!_content.Skills.TryGetHandle(grantSkill.SkillId, out int grantSkillHandle))
                {
                    return CommandResult.Fail(CommandError.UnknownContent);
                }

                return IsSkillGranted(grantSkillHandle)
                    ? CommandResult.Fail(CommandError.SkillAlreadyGranted)
                    : CommandResult.Ok();

            case ScheduleDelayedEvent delayed:
                return _content.DelayedEvents.TryGetHandle(delayed.DelayedEventId, out _)
                    ? CommandResult.Ok()
                    : CommandResult.Fail(CommandError.UnknownContent);

            case AppendEventLog appendLog:
                return _content.EventLogs.TryGetHandle(appendLog.LogId, out _)
                    ? CommandResult.Ok()
                    : CommandResult.Fail(CommandError.UnknownContent);

            case PlaceBuilding place:
                return ValidatePlaceBuilding(place.BuildingId, place.X, place.Y);

            case PlaceBuildingAtNextFree next:
            {
                if (!_content.Buildings.TryGet(next.BuildingId, out BuildingDef def, out int handle))
                {
                    return CommandResult.Fail(CommandError.UnknownContent);
                }

                if (!_rules.IsBuildingAllowed(handle))
                {
                    return CommandResult.Fail(CommandError.BuildingLocked);
                }

                if (_gold < def.BuildCost)
                {
                    return CommandResult.Fail(CommandError.InsufficientGold, def.BuildCost - _gold);
                }

                return TryFindFreeOrigin(next.BuildingId, out _, out _)
                    ? CommandResult.Ok(-def.BuildCost)
                    : CommandResult.Fail(CommandError.NoFreeCell);
            }

            case DemolishBuilding demolish:
                return ValidateDemolish(demolish.X, demolish.Y);

            case PlaceRoad road:
                return ValidatePlaceRoad(road.X, road.Y);

            case RemoveRoad road:
                return ValidateRemoveRoad(road.X, road.Y);

            case PlaceRoadAny:
            {
                if (!TryFindRoadCell(out _, out _))
                {
                    return CommandResult.Fail(CommandError.NoFreeCell);
                }

                long cost = _content.Constants.RoadCost;
                return _gold < cost
                    ? CommandResult.Fail(CommandError.InsufficientGold, cost - _gold)
                    : CommandResult.Ok(-cost);
            }

            case RemoveRoadAny:
                return TryFindRemoveRoadCell(out _, out _)
                    ? CommandResult.Ok(-_content.Constants.RoadRemovalCost)
                    : CommandResult.Fail(CommandError.NoRoad);

            case DiscoverBibleEntry discover:
                if (!_content.Bibles.TryGet(discover.BibleId, out BibleDef _, out _))
                {
                    return CommandResult.Fail(CommandError.UnknownContent);
                }

                return discover.Count <= 0
                    ? CommandResult.Fail(CommandError.InvalidArgument)
                    : CommandResult.Ok();

            case BuyLand buy:
                return ValidateBuyLand(buy);

            case ClearObstacle clear:
                return ValidateClearObstacle(clear);

            case HireWorker hire:
            {
                if (!_content.Workers.TryGet(hire.WorkerId, out WorkerDef def, out _))
                {
                    return CommandResult.Fail(CommandError.UnknownContent);
                }

                // 机器人不占住房；住房容量与占用都走契约规则接口，表现层/假模拟器不另算。
                if (!def.IsRobot && _rules.Workers.HousingUsed() >= _rules.Workers.HousingCapacity())
                {
                    return CommandResult.Fail(CommandError.HousingFull);
                }

                if (_gold < def.HireCost)
                {
                    return CommandResult.Fail(CommandError.InsufficientGold, def.HireCost - _gold);
                }

                return CommandResult.Ok(-def.HireCost);
            }

            case FireWorker fire:
                return _world.Has<Worker>(fire.Worker)
                    ? CommandResult.Ok()
                    : CommandResult.Fail(CommandError.NotAWorker, entity: fire.Worker);

            case BuyEquipment equipment:
            {
                if (!_world.TryGet(equipment.Worker, out Worker worker))
                {
                    return CommandResult.Fail(CommandError.NotAWorker, entity: equipment.Worker);
                }

                if (!_content.Equipment.TryGet(equipment.EquipmentId, out EquipmentDef def, out int handle))
                {
                    return CommandResult.Fail(CommandError.UnknownContent);
                }

                if (worker.EquipmentHandle == handle)
                {
                    return CommandResult.Fail(CommandError.AlreadyEquipped, entity: equipment.Worker);
                }

                if (_gold < def.Cost)
                {
                    return CommandResult.Fail(CommandError.InsufficientGold, def.Cost - _gold);
                }

                return CommandResult.Ok(-def.Cost);
            }

            case GrantGold grant:
                return grant.Amount == 0
                    ? CommandResult.Fail(CommandError.InvalidArgument)
                    : CommandResult.Ok(grant.Amount);

            default:
                return CommandResult.Fail(CommandError.InvalidArgument);
        }
    }

    private CommandResult ValidateStartFactory(StartFactoryJob start)
    {
        if (!_content.FactoryRecipes.TryGet(start.RecipeId, out FactoryRecipeDef recipe, out int recipeHandle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (!_rules.IsRecipeAllowed(recipeHandle))
        {
            return CommandResult.Fail(CommandError.RecipeLocked);
        }

        if (!_content.Buildings.TryGetHandle(recipe.Building, out _))
        {
            return CommandResult.Fail(CommandError.InvalidRecipe);
        }

        if (!TryFindBuilding(recipe.Building, out GridPosition origin, out _))
        {
            return CommandResult.Fail(CommandError.BuildingRequired);
        }

        if (ActiveJobAt(origin) is not null)
        {
            // dev 的加工坊一次只跑一个作业；正式模拟层若有排队规则以契约为准。
            return CommandResult.Fail(CommandError.RecipeLocked);
        }

        for (int i = 0; i < recipe.Inputs.Count; i++)
        {
            FactoryInputDef input = recipe.Inputs[i];
            if (!_content.Crops.TryGetHandle(input.Crop, out int cropHandle))
            {
                return CommandResult.Fail(CommandError.InvalidRecipe);
            }

            int stock = StockOf(input.Crop);
            if (stock < input.Units)
            {
                return CommandResult.Fail(
                    CommandError.MissingIngredient,
                    required: input.Units - stock,
                    subject: cropHandle);
            }
        }

        return CommandResult.Ok(amount: recipe.OutputUnits);
    }

    /// <summary>
    /// 组合配方校验：内容 → 执照 → 配方结构 → 两组原料 → 金币。
    /// 与契约失败码一一对应，表现层只消费失败码，不重复规则。
    /// </summary>
    private CommandResult ValidateCombine(Combine combine)
    {
        if (!_content.CombinationRecipes.TryGet(
                combine.RecipeId, out CombinationRecipeDef recipe, out int recipeHandle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (!_rules.IsCombinationAllowed(recipeHandle))
        {
            return CommandResult.Fail(CommandError.RecipeLocked);
        }

        if (recipe.Inputs.Count != 2
            || recipe.OutputUnits <= 0
            || !_content.Crops.TryGetHandle(recipe.OutputCrop, out _))
        {
            return CommandResult.Fail(CommandError.InvalidRecipe);
        }

        for (int i = 0; i < recipe.Inputs.Count; i++)
        {
            FactoryInputDef input = recipe.Inputs[i];
            if (input.Units <= 0 || !_content.Crops.TryGetHandle(input.Crop, out int cropHandle))
            {
                return CommandResult.Fail(CommandError.InvalidRecipe);
            }

            int stock = StockOf(input.Crop);
            if (stock < input.Units)
            {
                return CommandResult.Fail(
                    CommandError.MissingIngredient,
                    required: input.Units - stock,
                    subject: cropHandle);
            }
        }

        if (_gold < recipe.GoldCost)
        {
            return CommandResult.Fail(CommandError.InsufficientGold, recipe.GoldCost - _gold);
        }

        return CommandResult.Ok(amount: recipe.OutputUnits);
    }

    private CommandResult ValidateFeed(FeedAnimals feed)
    {
        if (!_content.Animals.TryGet(feed.AnimalId, out AnimalDef animal, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        int count = CountAnimals(handle);
        if (count == 0)
        {
            return CommandResult.Fail(CommandError.NoAnimals);
        }

        if (string.IsNullOrEmpty(animal.FeedCrop) || animal.FeedUnits <= 0
            || !_content.Crops.TryGetHandle(animal.FeedCrop, out int feedHandle))
        {
            return CommandResult.Fail(CommandError.FeedNotConfigured);
        }

        long needed = (long)animal.FeedUnits * count;
        int stock = StockOf(animal.FeedCrop);
        if (stock < needed)
        {
            return CommandResult.Fail(
                CommandError.MissingFeed,
                required: needed - stock,
                subject: feedHandle);
        }

        return CommandResult.Ok(amount: count);
    }

    private CommandResult ValidateBuyAnimal(BuyAnimal buy)
    {
        if (!_content.Animals.TryGet(buy.AnimalId, out AnimalDef animal, out _))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (_gold < animal.BuyCost)
        {
            return CommandResult.Fail(CommandError.InsufficientGold, animal.BuyCost - _gold);
        }

        if (!TryFindPenCell(out _))
        {
            return CommandResult.Fail(CommandError.NoFreeCell);
        }

        return CommandResult.Ok(-animal.BuyCost);
    }

    private CommandResult ValidateBuyItem(BuyItem buy)
    {
        if (!_content.Items.TryGet(buy.ItemId, out ItemDef item, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        int units = ItemUnitsOf(handle);
        if (item.HaveMax > 0 && units >= item.HaveMax)
        {
            return CommandResult.Fail(CommandError.ItemCapReached, required: item.HaveMax);
        }

        if (_gold < item.Price)
        {
            return CommandResult.Fail(CommandError.InsufficientGold, item.Price - _gold);
        }

        return CommandResult.Ok(-item.Price, amount: units + 1);
    }

    private CommandResult ValidateUseItem(UseItem use)
    {
        if (!_content.Items.TryGet(use.ItemId, out ItemDef item, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (ItemUnitsOf(handle) <= 0)
        {
            return CommandResult.Fail(CommandError.ItemOutOfStock);
        }

        int affected = CountCropPlots();
        return affected > 0
            ? CommandResult.Ok(amount: affected)
            : CommandResult.Fail(CommandError.NoCropInField);
    }

    /// <summary>
    /// 单地块使用校验：内容 → 持有 → 是不是地块 → 地块有没有作物。
    /// 无作物与全田版一致，不消耗道具；成功时 <c>Amount = 1</c>。
    /// </summary>
    private CommandResult ValidateUseItemAt(UseItemAt use)
    {
        if (!_content.Items.TryGet(use.ItemId, out ItemDef _, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (ItemUnitsOf(handle) <= 0)
        {
            return CommandResult.Fail(CommandError.ItemOutOfStock);
        }

        if (!_world.TryGet(use.Plot, out Soil _))
        {
            return CommandResult.Fail(CommandError.NotAPlot, entity: use.Plot);
        }

        if (!_world.Has<Crop>(use.Plot))
        {
            return CommandResult.Fail(CommandError.NoCropInField, entity: use.Plot);
        }

        return CommandResult.Ok(amount: 1);
    }

    private CommandResult ValidateGrantItem(GrantItem grant)
    {
        if (!_content.Items.TryGet(grant.ItemId, out ItemDef item, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (grant.Units <= 0)
        {
            return CommandResult.Fail(CommandError.InvalidArgument);
        }

        int units = ItemUnitsOf(handle);
        if (item.HaveMax > 0 && units + grant.Units > item.HaveMax)
        {
            return CommandResult.Fail(CommandError.ItemCapReached, required: item.HaveMax);
        }

        return CommandResult.Ok(amount: units + grant.Units);
    }

    private CommandResult ValidateAcceptRequest(AcceptRequest accept)
    {
        if (!_content.Requests.TryGet(accept.RequestId, out _, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        RequestRuntime runtime = _requests[handle];
        if (runtime.Phase != RequestPhase.Available)
        {
            // 已接、已完成、已过期、未上架都归为「当前不可接」。
            return CommandResult.Fail(CommandError.RequestNotAvailable);
        }

        return CommandResult.Ok();
    }

    private CommandResult ValidateDeliverRequestAll(DeliverRequestAll deliver)
    {
        if (!_content.Requests.TryGet(deliver.RequestId, out RequestDef def, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        RequestRuntime runtime = _requests[handle];
        if (runtime.Phase == RequestPhase.Finished)
        {
            return CommandResult.Fail(CommandError.NothingToDeliver);
        }

        if (runtime.Phase != RequestPhase.Accepted)
        {
            return CommandResult.Fail(CommandError.RequestNotAccepted);
        }

        int deliverable = DeliverableUnits(def, runtime);
        return deliverable > 0
            ? CommandResult.Ok(amount: deliverable)
            : CommandResult.Fail(CommandError.NothingToDeliver);
    }

    /// <summary>当前仓库里能交出的总量：逐项取「还差多少」与库存的较小值。</summary>
    private int DeliverableUnits(RequestDef def, RequestRuntime runtime)
    {
        int total = 0;
        for (int i = 0; i < def.Requirements.Count; i++)
        {
            RequestRequirementDef requirement = def.Requirements[i];
            if (!_content.Crops.TryGetHandle(requirement.Crop, out int cropHandle))
            {
                continue;
            }

            int delivered = runtime.Delivered.TryGetValue(cropHandle, out int units) ? units : 0;
            int remaining = Math.Max(0, requirement.Units - delivered);
            total += Math.Min(remaining, StockOf(requirement.Crop));
        }

        return total;
    }

    private CommandResult Accept(AcceptRequest accept)
    {
        _content.Requests.TryGet(accept.RequestId, out RequestDef def, out int handle);
        RequestRuntime runtime = _requests[handle];
        runtime.Phase = RequestPhase.Accepted;
        runtime.AcceptedTick = _tick;
        runtime.DeadlineTick = _tick + (long)Math.Max(0, def.Months) * _calendar.TicksPerMonth;
        runtime.Delivered.Clear();
        Emit(new RequestAccepted(_tick, ++_seq, handle, runtime.DeadlineTick));
        return CommandResult.Ok(amount: def.Months);
    }

    private CommandResult DeliverAll(DeliverRequestAll deliver)
    {
        _content.Requests.TryGet(deliver.RequestId, out RequestDef def, out int handle);
        RequestRuntime runtime = _requests[handle];
        int total = 0;
        for (int i = 0; i < def.Requirements.Count; i++)
        {
            RequestRequirementDef requirement = def.Requirements[i];
            if (!_content.Crops.TryGetHandle(requirement.Crop, out int cropHandle))
            {
                continue;
            }

            int delivered = runtime.Delivered.TryGetValue(cropHandle, out int units) ? units : 0;
            int remaining = Math.Max(0, requirement.Units - delivered);
            int handIn = Math.Min(remaining, StockOf(requirement.Crop));
            if (handIn <= 0)
            {
                continue;
            }

            AddToBarn(requirement.Crop, -handIn);
            runtime.Delivered[cropHandle] = delivered + handIn;
            total += handIn;
            Emit(new RequestDelivered(_tick, ++_seq, handle, cropHandle, handIn));
        }

        long reward = 0;
        if (IsRequestSatisfied(def, runtime))
        {
            runtime.Phase = RequestPhase.Finished;
            reward = def.RewardGold;
            SetGold(_gold + reward);
            Emit(new RequestCompleted(_tick, ++_seq, handle, reward));
        }

        return CommandResult.Ok(reward, default, total);
    }

    /// <summary>
    /// 单项交付的校验：只处理「已接委托里的某一种作物」，数量超需求时截断到剩余量。
    /// 与一键交齐共用 RequestRuntime.Delivered / StockOf / IsRequestSatisfied，不新增数值。
    /// </summary>
    private CommandResult ValidateDeliverRequest(DeliverRequest deliver)
    {
        if (!_content.Requests.TryGet(deliver.RequestId, out RequestDef def, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (deliver.Units <= 0)
        {
            return CommandResult.Fail(CommandError.InvalidArgument);
        }

        RequestRuntime runtime = _requests[handle];
        if (runtime.Phase == RequestPhase.Finished)
        {
            return CommandResult.Fail(CommandError.NothingToDeliver);
        }

        if (runtime.Phase != RequestPhase.Accepted)
        {
            return CommandResult.Fail(CommandError.RequestNotAccepted);
        }

        if (!TryFindRequirement(def, deliver.CropId, out RequestRequirementDef requirement)
            || !_content.Crops.TryGetHandle(deliver.CropId, out int cropHandle))
        {
            return CommandResult.Fail(CommandError.CropNotRequested);
        }

        int delivered = runtime.Delivered.TryGetValue(cropHandle, out int units) ? units : 0;
        int remaining = Math.Max(0, requirement.Units - delivered);
        if (remaining == 0)
        {
            return CommandResult.Fail(CommandError.NothingToDeliver);
        }

        int handIn = Math.Min(deliver.Units, remaining);
        int stock = StockOf(deliver.CropId);
        if (stock < handIn)
        {
            return CommandResult.Fail(CommandError.NotEnoughStock, handIn - stock);
        }

        return CommandResult.Ok(amount: handIn);
    }

    /// <summary>只交这一种作物的指定数量；交齐全部需求时沿用一键交齐的结算路径。</summary>
    private CommandResult DeliverOne(DeliverRequest deliver)
    {
        if (!_content.Requests.TryGet(deliver.RequestId, out RequestDef def, out int handle)
            || !TryFindRequirement(def, deliver.CropId, out RequestRequirementDef requirement)
            || !_content.Crops.TryGetHandle(deliver.CropId, out int cropHandle))
        {
            // Execute 约定在 Validate 成功后调用；这里兜底防止直接 Execute 时越界。
            return CommandResult.Fail(CommandError.CropNotRequested);
        }

        RequestRuntime runtime = _requests[handle];
        int delivered = runtime.Delivered.TryGetValue(cropHandle, out int units) ? units : 0;
        int remaining = Math.Max(0, requirement.Units - delivered);
        int handIn = Math.Min(deliver.Units, remaining);

        AddToBarn(deliver.CropId, -handIn);
        runtime.Delivered[cropHandle] = delivered + handIn;
        Emit(new RequestDelivered(_tick, ++_seq, handle, cropHandle, handIn));

        long reward = 0;
        if (IsRequestSatisfied(def, runtime))
        {
            runtime.Phase = RequestPhase.Finished;
            reward = def.RewardGold;
            SetGold(_gold + reward);
            Emit(new RequestCompleted(_tick, ++_seq, handle, reward));
        }

        return CommandResult.Ok(reward, default, handIn);
    }

    private static bool TryFindRequirement(
        RequestDef def,
        string cropId,
        out RequestRequirementDef requirement)
    {
        for (int i = 0; i < def.Requirements.Count; i++)
        {
            if (string.Equals(def.Requirements[i].Crop, cropId, StringComparison.Ordinal))
            {
                requirement = def.Requirements[i];
                return true;
            }
        }

        requirement = null;
        return false;
    }

    private bool IsRequestSatisfied(RequestDef def, RequestRuntime runtime)
    {
        for (int i = 0; i < def.Requirements.Count; i++)
        {
            RequestRequirementDef requirement = def.Requirements[i];
            if (!_content.Crops.TryGetHandle(requirement.Crop, out int cropHandle))
            {
                return false;
            }

            int delivered = runtime.Delivered.TryGetValue(cropHandle, out int units) ? units : 0;
            if (delivered < requirement.Units)
            {
                return false;
            }
        }

        return true;
    }

    // —— 技能商店 ——

    /// <summary>新档首次上架：RefreshCount = 0，NextRefreshTick 从 0 起算一个刷新周期。</summary>
    private void InitializeSkillShop()
    {
        _skillShopId = _world.Create();
        _grantOrder.Clear();
        _grantedTicks.Clear();
        long period = Math.Max(1, _content.SkillShop.RefreshTicks);
        _world.Add(_skillShopId, new SkillShopState
        {
            RefreshCount = 0,
            NextRefreshTick = period,
        });
        RerollSkillShop(0);
    }

    private void SetSkillShopState(long refreshCount, long nextRefreshTick)
    {
        _world.Set(_skillShopId, new SkillShopState
        {
            RefreshCount = refreshCount,
            NextRefreshTick = nextRefreshTick,
        });
    }

    private void ClearSkillOffers()
    {
        for (int i = 0; i < _skillOfferIds.Count; i++)
        {
            _world.Destroy(_skillOfferIds[i]);
        }

        _skillOfferIds.Clear();
    }

    /// <summary>按刷新序号确定性重掷货架；返回实际上架的技能数（空槽不计）。</summary>
    private int RerollSkillShop(long refreshCount)
    {
        ClearSkillOffers();
        int[] handles = DrawSkillOffers(refreshCount);
        int offers = 0;
        for (int slot = 0; slot < handles.Length; slot++)
        {
            int handle = handles[slot];
            var offer = new SkillOffer
            {
                Slot = slot,
                SkillHandle = handle,
                Price = handle >= 0 ? _content.Skills[handle].Price : 0,
                Sold = false,
            };
            if (handle >= 0)
            {
                offers++;
            }

            int entity = _world.Create();
            _world.Add(entity, offer);
            _skillOfferIds.Add(entity);
        }

        return offers;
    }

    /// <summary>
    /// 以 RefreshCount 为种子、按「基础权重 × 稀有度权重」不放回抽槽位数。
    /// 排除已拥有与 Weight ≤ 0 的技能；候选不足时剩余槽位为 -1。
    /// </summary>
    private int[] DrawSkillOffers(long refreshCount)
    {
        int slotCount = Math.Max(1, _content.SkillShop.SlotCount);
        var picks = new int[slotCount];
        for (int i = 0; i < picks.Length; i++)
        {
            picks[i] = -1;
        }

        IReadOnlyList<int> rarityBp = _content.SkillShop.RarityWeightBp;
        var candidates = new List<(int Handle, long Weight)>();
        for (int handle = 0; handle < _content.Skills.Count; handle++)
        {
            SkillDef def = _content.Skills[handle];
            if (def.Weight <= 0 || _grantedTicks.ContainsKey(handle))
            {
                continue;
            }

            int rarity = (int)def.Rarity;
            if (rarityBp is null || rarity < 0 || rarity >= rarityBp.Count)
            {
                continue;
            }

            long weight = (long)def.Weight * rarityBp[rarity];
            if (weight <= 0)
            {
                continue;
            }

            candidates.Add((handle, weight));
        }

        // SplitMix64：同一 RefreshCount 必得同一组货架，不依赖 System.Random 的实现细节。
        ulong rng = unchecked(((ulong)refreshCount * 0x9E3779B97F4A7C15UL) + 0xD1B54A32D192ED03UL);
        for (int slot = 0; slot < slotCount && candidates.Count > 0; slot++)
        {
            long total = 0;
            for (int i = 0; i < candidates.Count; i++)
            {
                total += candidates[i].Weight;
            }

            long pick = (long)(NextRandom(ref rng) % (ulong)total);
            int chosen = 0;
            long accumulated = 0;
            for (; chosen < candidates.Count; chosen++)
            {
                accumulated += candidates[chosen].Weight;
                if (pick < accumulated)
                {
                    break;
                }
            }

            if (chosen >= candidates.Count)
            {
                chosen = candidates.Count - 1;
            }

            picks[slot] = candidates[chosen].Handle;
            candidates.RemoveAt(chosen);
        }

        return picks;
    }

    private static ulong NextRandom(ref ulong state)
    {
        state += 0x9E3779B97F4A7C15UL;
        ulong z = state;
        z = unchecked((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL);
        z = unchecked((z ^ (z >> 27)) * 0x94D049BB133111EBUL);
        return z ^ (z >> 31);
    }

    private int FindShopSlot(int skillHandle)
    {
        for (int slot = 0; slot < _skillOfferIds.Count; slot++)
        {
            SkillOffer offer = SkillOfferAt(slot);
            if (!offer.Sold && offer.SkillHandle == skillHandle)
            {
                return slot;
            }
        }

        return -1;
    }

    private CommandResult ValidateBuySkill(BuySkill buy)
    {
        if (!_content.Skills.TryGet(buy.SkillId, out SkillDef _, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (_grantedTicks.ContainsKey(handle))
        {
            return CommandResult.Fail(CommandError.SkillAlreadyGranted);
        }

        int slot = FindShopSlot(handle);
        if (slot < 0)
        {
            return CommandResult.Fail(CommandError.SkillNotInShop);
        }

        long price = SkillOfferAt(slot).Price;
        if (_gold < price)
        {
            return CommandResult.Fail(CommandError.InsufficientGold, price - _gold);
        }

        return CommandResult.Ok(-price, new EntityId(_skillOfferIds[slot]), slot);
    }

    /// <summary>系统/调试入口：直接授予技能，不经过货架、不扣费。</summary>
    private CommandResult GrantSkillNow(GrantSkill grant)
    {
        _content.Skills.TryGet(grant.SkillId, out SkillDef _, out int handle);
        _grantedTicks[handle] = _tick;
        _grantOrder.Add(handle);
        int entity = _world.Create();
        _world.Add(entity, new SkillGrant { SkillHandle = handle, AcquiredTick = _tick });
        Emit(new SkillGranted(_tick, ++_seq, handle, false, 0));
        return CommandResult.Ok(entity: new EntityId(entity));
    }

    private CommandResult BuySkillFromShop(BuySkill buy)
    {
        _content.Skills.TryGet(buy.SkillId, out SkillDef _, out int handle);
        int slot = FindShopSlot(handle);
        SkillOffer offer = SkillOfferAt(slot);
        offer.Sold = true;
        _world.Set(_skillOfferIds[slot], offer);

        _grantedTicks[handle] = _tick;
        _grantOrder.Add(handle);
        int grant = _world.Create();
        _world.Add(grant, new SkillGrant { SkillHandle = handle, AcquiredTick = _tick });

        SetGold(_gold - offer.Price);
        Emit(new SkillGranted(_tick, ++_seq, handle, true, offer.Price));
        return CommandResult.Ok(-offer.Price, new EntityId(_skillOfferIds[slot]), slot);
    }

    /// <summary>付费立即重掷：扣刷新费、RefreshCount++、货架清零已售、下次刷新顺延一个周期。</summary>
    private CommandResult RefreshSkillShopNow(bool paid)
    {
        long cost = paid ? _content.SkillShop.RefreshCost : 0;
        if (paid && _gold < cost)
        {
            return CommandResult.Fail(CommandError.InsufficientGold, cost - _gold);
        }

        SkillShopState state = ShopStateTyped;
        long count = state.RefreshCount + 1;
        long period = Math.Max(1, _content.SkillShop.RefreshTicks);
        SetSkillShopState(count, _tick + period);
        int offers = RerollSkillShop(count);

        if (cost > 0)
        {
            SetGold(_gold - cost);
        }

        Emit(new SkillShopRefreshed(_tick, ++_seq, paid, cost, offers));
        return CommandResult.Ok(-cost, default, offers);
    }

    /// <summary>执照校验：内容 → 是否已解锁 → 金币。默认解锁的执照也走同一失败码。</summary>
    private CommandResult ValidatePurchaseLicense(PurchaseLicense license)
    {
        if (!_content.Licenses.TryGet(license.LicenseId, out LicenseDef def, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (_rules.IsLicenseUnlocked(handle))
        {
            return CommandResult.Fail(CommandError.AlreadyUnlocked);
        }

        if (_gold < def.Cost)
        {
            return CommandResult.Fail(CommandError.InsufficientGold, def.Cost - _gold);
        }

        return CommandResult.Ok(-def.Cost);
    }

    private CommandResult PurchaseLicenseNow(PurchaseLicense license)
    {
        _content.Licenses.TryGet(license.LicenseId, out LicenseDef def, out int handle);
        int entity = _licenseStateIds.TryGetValue(handle, out int stateEntity) ? stateEntity : 0;
        if (entity != 0)
        {
            _world.Set(entity, new LicenseState { LicenseHandle = handle, Unlocked = true });
        }

        SetGold(_gold - def.Cost);
        Emit(new LicensePurchased(_tick, ++_seq, handle));
        return CommandResult.Ok(-def.Cost, new EntityId(entity), handle);
    }

    /// <summary>研究校验：内容 → 已完成 → 前置未满足 → 金币；顺序与契约失败码一一对应。</summary>
    private CommandResult ValidatePurchaseResearch(PurchaseResearch research)
    {
        if (!_content.Research.TryGet(research.ResearchId, out ResearchDef def, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (_rules.IsResearchUnlocked(handle))
        {
            return CommandResult.Fail(CommandError.AlreadyUnlocked);
        }

        if (!_rules.IsResearchPrerequisiteMet(handle))
        {
            return CommandResult.Fail(CommandError.PrerequisiteNotMet);
        }

        if (_gold < def.Cost)
        {
            return CommandResult.Fail(CommandError.InsufficientGold, def.Cost - _gold);
        }

        return CommandResult.Ok(-def.Cost);
    }

    private CommandResult PurchaseResearchNow(PurchaseResearch research)
    {
        _content.Research.TryGet(research.ResearchId, out ResearchDef def, out int handle);
        int entity = _researchStateIds.TryGetValue(handle, out int stateEntity) ? stateEntity : 0;
        if (entity != 0)
        {
            _world.Set(entity, new ResearchState { ResearchHandle = handle, Unlocked = true });
        }

        SetGold(_gold - def.Cost);
        Emit(new ResearchPurchased(_tick, ++_seq, handle));
        return CommandResult.Ok(-def.Cost, new EntityId(entity), handle);
    }

    /// <summary>场所校验：内容 → 已开放 → 开放条件 → 金币；条件判定全部交给 Rules.Unlocks。</summary>
    private CommandResult ValidateOpenPlace(OpenPlace place)
    {
        if (!_content.Places.TryGet(place.PlaceId, out PlaceDef def, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (_rules.IsPlaceOpened(handle))
        {
            return CommandResult.Fail(CommandError.AlreadyOpened);
        }

        if (!_rules.ArePlaceConditionsMet(handle))
        {
            return CommandResult.Fail(CommandError.ConditionsNotMet);
        }

        if (_gold < def.Cost)
        {
            return CommandResult.Fail(CommandError.InsufficientGold, def.Cost - _gold);
        }

        return CommandResult.Ok(-def.Cost);
    }

    private CommandResult OpenPlaceNow(OpenPlace place)
    {
        _content.Places.TryGet(place.PlaceId, out PlaceDef def, out int handle);
        int entity = _placeStateIds.TryGetValue(handle, out int stateEntity) ? stateEntity : 0;
        if (entity != 0)
        {
            _world.Set(entity, new PlaceState { PlaceHandle = handle, Phase = PlacePhase.Opened });
        }

        SetGold(_gold - def.Cost);
        Emit(new PlaceOpened(_tick, ++_seq, handle));
        return CommandResult.Ok(-def.Cost, new EntityId(entity), handle);
    }

    /// <summary>
    /// 投资校验：内容 → 已入股且不允许追加 → 金币。允许追加由内容表的
    /// <see cref="InvestmentDef.CostUpPercent"/> 决定（大于 0 才可追加）。
    /// </summary>
    private CommandResult ValidatePurchaseInvestment(PurchaseInvestment purchase)
    {
        if (!_content.Investments.TryGet(
                purchase.InvestmentId,
                out InvestmentDef def,
                out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (InvestmentShares(handle) > 0 && def.CostUpPercent <= 0)
        {
            return CommandResult.Fail(CommandError.AlreadyInvested);
        }

        long cost = _rules.Economy.InvestmentCost(handle);
        if (_gold < cost)
        {
            return CommandResult.Fail(CommandError.InsufficientGold, cost - _gold);
        }

        return CommandResult.Ok(-cost);
    }

    private CommandResult PurchaseInvestmentNow(PurchaseInvestment purchase)
    {
        _content.Investments.TryGet(
            purchase.InvestmentId,
            out InvestmentDef def,
            out int handle);
        long cost = _rules.Economy.InvestmentCost(handle);
        int shares = InvestmentShares(handle) + 1;
        int entity = _investmentStateIds.TryGetValue(handle, out int stateEntity) ? stateEntity : 0;
        int lastPaidMonth = -1;
        if (entity != 0 && _world.TryGet(new EntityId(entity), out InvestmentState current))
        {
            lastPaidMonth = current.LastPaidMonth;
        }

        if (entity != 0)
        {
            _world.Set(entity, new InvestmentState
            {
                InvestmentHandle = handle,
                Invested = true,
                ExecCount = shares,
                LastPaidMonth = lastPaidMonth,
            });
        }

        SetGold(_gold - cost);
        Emit(new InvestmentPurchased(_tick, ++_seq, handle, shares, cost));
        return CommandResult.Ok(-cost, new EntityId(entity), shares);
    }

    /// <summary>
    /// 发现条件：建筑总数（工地不计）、指定已建成建筑、仓库指定作物三项全部满足。
    /// 表现层不复制这套判定，只调用 <see cref="DiscoverTours"/>。
    /// </summary>
    private bool TourDiscoverable(TourDef def)
    {
        if (def.MinBuildings > 0 && _world.Count<Building>() < def.MinBuildings)
        {
            return false;
        }

        if (!string.IsNullOrEmpty(def.DiscoverBuilding)
            && !TryFindBuilding(def.DiscoverBuilding, out _, out _))
        {
            return false;
        }

        return string.IsNullOrEmpty(def.DiscoverCrop) || StockOf(def.DiscoverCrop) > 0;
    }

    private CommandResult DiscoverToursNow()
    {
        int found = 0;
        for (int handle = 0; handle < _content.Tours.Count; handle++)
        {
            TourState state = TourStateOf(handle);
            if (state.Phase != TourPhase.Unfound || !TourDiscoverable(_content.Tours[handle]))
            {
                continue;
            }

            SetTourState(handle, new TourState
            {
                TourHandle = handle,
                Phase = TourPhase.Found,
                ExecNum = state.ExecNum,
                BestScore = state.BestScore,
                LastExecMonth = state.LastExecMonth,
            });
            Emit(new TourDiscovered(_tick, ++_seq, handle));
            found++;
        }

        return CommandResult.Ok(amount: found);
    }

    /// <summary>观光校验：内容 → 已发现 → 冷却 → 金币，与契约失败码一一对应。</summary>
    private CommandResult ValidateExecuteTour(ExecuteTour tour)
    {
        if (!_content.Tours.TryGet(tour.TourId, out TourDef def, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        TourState state = TourStateOf(handle);
        if (state.Phase == TourPhase.Unfound)
        {
            return CommandResult.Fail(CommandError.TourNotFound);
        }

        if (_rules.Tours.IsTourOnCooldown(handle))
        {
            return CommandResult.Fail(CommandError.TourOnCooldown);
        }

        if (_gold < def.ExecCost)
        {
            return CommandResult.Fail(CommandError.InsufficientGold, def.ExecCost - _gold);
        }

        return CommandResult.Ok(-def.ExecCost);
    }

    private CommandResult ExecuteTourNow(ExecuteTour tour)
    {
        _content.Tours.TryGet(tour.TourId, out TourDef def, out int handle);
        int entity = _tourStateIds.TryGetValue(handle, out int stateEntity) ? stateEntity : 0;
        TourState state = TourStateOf(handle);
        int score = _rules.Tours.TourScore(handle);

        // 金币、研究点与道具都用同一颗确定性种子：同一局面与执行次数必得同一结果。
        ulong rng = TourRollSeed(handle, state.ExecNum);
        long moneyLow = Math.Max(0, def.MoneyMin);
        long moneyHigh = Math.Max(moneyLow, def.MoneyMax);
        long money = moneyLow + (long)(NextRandom(ref rng) % (ulong)(moneyHigh - moneyLow + 1));

        int research = 0;
        if (def.RatioResearchPoint > 0
            && (int)(NextRandom(ref rng) % 100UL) < def.RatioResearchPoint)
        {
            int researchLow = Math.Max(0, def.ResearchMin);
            int researchHigh = Math.Max(researchLow, def.ResearchMax);
            research = researchLow
                + (int)(NextRandom(ref rng) % (ulong)(researchHigh - researchLow + 1));
        }

        int itemHandle = -1;
        int itemUnits = 0;
        if (def.RatioItem > 0
            && def.DropItems.Count > 0
            && (int)(NextRandom(ref rng) % 100UL) < def.RatioItem)
        {
            int rollRange = Math.Max(1, _content.Tuning.Tour.DropRollRange);
            int roll = (int)(NextRandom(ref rng) % (ulong)rollRange);
            int cumulative = 0;
            for (int i = 0; i < def.DropItems.Count; i++)
            {
                TourDropDef drop = def.DropItems[i];
                cumulative += Math.Max(0, drop.ThresholdPercent);
                if (roll < cumulative
                    && _content.Items.TryGetHandle(drop.ItemId, out int droppedHandle))
                {
                    itemHandle = droppedHandle;
                    itemUnits = 1;
                    break;
                }
            }
        }

        long goldDelta = money + research - def.ExecCost;
        int monthIndex = (int)_calendar.MonthIndex(_tick);
        if (entity != 0)
        {
            _world.Set(entity, new TourState
            {
                TourHandle = handle,
                Phase = TourPhase.Finished,
                ExecNum = state.ExecNum + 1,
                BestScore = Math.Max(state.BestScore, score),
                LastExecMonth = monthIndex,
            });
        }

        SetGold(_gold + goldDelta);
        if (itemHandle >= 0)
        {
            SetItemUnits(itemHandle, ItemUnitsOf(itemHandle) + itemUnits);
        }

        Emit(new TourExecuted(
            _tick,
            ++_seq,
            handle,
            score,
            goldDelta,
            research,
            itemHandle,
            itemUnits));
        return CommandResult.Ok(goldDelta, new EntityId(entity), score);
    }

    private void SetTourState(int handle, TourState state)
    {
        if (_tourStateIds.TryGetValue(handle, out int entity))
        {
            _world.Set(entity, state);
        }
    }

    /// <summary>SplitMix64 种子：tick、句柄、已执行次数三者混合，不依赖 System.Random。</summary>
    private ulong TourRollSeed(int handle, int execNum)
    {
        ulong seed = (ulong)(handle + 1) * 0x9E3779B97F4A7C15UL;
        seed ^= (ulong)(execNum + 1) * 0xBF58476D1CE4E5B9UL;
        seed ^= (ulong)(_tick + 1) * 0x94D049BB133111EBUL;
        return seed == 0 ? 1UL : seed;
    }

    /// <summary>FNV-1a：评鉴玩家/对手随机量共用，输入是 UTF-8 文本，跨平台结果一致。</summary>
    internal static uint Fnv1a(string text)
    {
        uint hash = 2166136261u;
        byte[] bytes = System.Text.Encoding.UTF8.GetBytes(text);
        for (int i = 0; i < bytes.Length; i++)
        {
            hash ^= bytes[i];
            hash *= 16777619u;
        }

        return hash;
    }

    /// <summary>报名：只允许在 Phase = Open 时扣费；已报名/已评都按未开放处理。</summary>
    private CommandResult ValidateEnterContest(EnterContest enter)
    {
        if (!_content.Contests.TryGet(enter.ContestId, out ContestDef def, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        ContestState state = ContestStateOf(handle);
        if (state.Phase != ContestPhase.Open)
        {
            return CommandResult.Fail(CommandError.ContestNotOpen);
        }

        if (_gold < def.EntryFee)
        {
            return CommandResult.Fail(CommandError.InsufficientGold, def.EntryFee - _gold);
        }

        return CommandResult.Ok(-def.EntryFee);
    }

    private CommandResult EnterContestNow(EnterContest enter)
    {
        if (!_content.Contests.TryGet(enter.ContestId, out ContestDef def, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        ContestState state = ContestStateOf(handle);
        int monthIndex = (int)_calendar.MonthIndex(_tick);
        SetContestState(handle, new ContestState
        {
            ContestHandle = handle,
            Phase = ContestPhase.Entered,
            LastMonthIndex = monthIndex,
            EnteredTick = _tick,
            Score = state.Score,
            Quality = state.Quality,
            PrizeGold = state.PrizeGold,
            Rank = state.Rank,
            RivalCount = state.RivalCount,
            Won = state.Won,
        });
        SetGold(_gold - def.EntryFee);
        Emit(new ContestEntered(_tick, ++_seq, handle, def.EntryFee));
        return CommandResult.Ok(-def.EntryFee);
    }

    /// <summary>提交：内容 → 已评 → 未报名 → 库存，与契约失败码一一对应。</summary>
    private CommandResult ValidateSubmitContest(SubmitContest submit)
    {
        if (!_content.Contests.TryGet(submit.ContestId, out ContestDef def, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        ContestState state = ContestStateOf(handle);
        if (state.Phase == ContestPhase.Judged)
        {
            return CommandResult.Fail(CommandError.AlreadyJudged);
        }

        if (state.Phase != ContestPhase.Entered)
        {
            return CommandResult.Fail(CommandError.NotEntered);
        }

        int required = Math.Max(0, def.RequiredUnits);
        int stock = StockOf(def.Crop);
        if (stock < required)
        {
            return CommandResult.Fail(CommandError.NotEnoughProduce, required - stock);
        }

        return CommandResult.Ok();
    }

    private CommandResult SubmitContestNow(SubmitContest submit)
    {
        if (!_content.Contests.TryGet(submit.ContestId, out ContestDef def, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        ContestState state = ContestStateOf(handle);
        int required = Math.Max(0, def.RequiredUnits);
        int quality = Math.Max(0, QualityOf(def.Crop));
        int monthIndex = (int)_calendar.MonthIndex(_tick);
        int score = ContestPlayerScore(def, quality, monthIndex);
        int rivalCount = _rules.ContestRivalCount(def);
        int rank = _rules.Contests.RankOf(handle, monthIndex, score);
        long prize = ContestPrize(def, score, rank);
        bool won = rank == 1 && score >= def.MinScore;

        // 提交即从仓库取货：dev 每作物一摞，数量与品质在扣除前一次取出。
        AddToBarn(def.Crop, -required);
        int monthNow = (int)_calendar.MonthIndex(_tick);
        SetContestState(handle, new ContestState
        {
            ContestHandle = handle,
            Phase = ContestPhase.Judged,
            LastMonthIndex = monthNow,
            EnteredTick = state.EnteredTick,
            Score = score,
            Quality = quality,
            PrizeGold = prize,
            Rank = rank,
            RivalCount = rivalCount,
            Won = state.Won || won,
        });

        SetGold(_gold + prize);
        int entity = _contestStateIds.TryGetValue(handle, out int stateEntity) ? stateEntity : 0;
        Emit(new ContestJudged(
            _tick,
            ++_seq,
            handle,
            score,
            quality,
            rank,
            prize,
            rivalCount,
            won));
        return CommandResult.Ok(prize, new EntityId(entity), rank);
    }

    /// <summary>
    /// 玩家得分：口味基数 + 作品基础分，乘品质加成，再加确定性随机量。
    /// 随机量上限来自 <see cref="ContestTuning"/>，种子只用「赛事 id + 月序号」。
    /// </summary>
    private int ContestPlayerScore(ContestDef def, int quality, int monthIndex)
    {
        ContestTuning tuning = _content.Tuning.Contest;
        int tasteBase = ContestTasteBase(def);
        long baseScore = Math.Max(0, tasteBase)
            + (long)Math.Max(0, def.ScorePerUnit) * Math.Max(0, def.RequiredUnits);
        int qualityBp = 10000 + Math.Max(0, quality) * Math.Max(0, def.QualityBonusBp);
        baseScore = baseScore * qualityBp / 10000;

        bool element = def.Type is >= ContestType.Element0 and <= ContestType.Element7;
        int cap = Math.Max(0, element ? tuning.PlayerRandomElement : tuning.PlayerRandomTaste);
        uint seed = Fnv1a(def.Id + ":" + monthIndex + ":player");
        int random = cap > 0 ? (int)(seed % (uint)(cap + 1)) : 0;
        long score = baseScore + random;
        return (int)Math.Clamp(score, 0, int.MaxValue);
    }

    /// <summary>按计分维度取口味基数；元素型需要 8 维表，dev 内容不启用，按 0 计。</summary>
    private int ContestTasteBase(ContestDef def)
    {
        if (!_content.Crops.TryGet(def.Crop, out CropDef crop, out _) || crop is null)
        {
            return 0;
        }

        IReadOnlyList<int> taste = crop.Taste;
        int sum = 0;
        for (int i = 0; i < Math.Min(4, taste.Count); i++)
        {
            sum += Math.Max(0, Math.Min(_content.Tuning.Contest.TasteClamp, taste[i]));
        }

        return def.Type switch
        {
            ContestType.TasteSum or ContestType.TasteSumAlt => sum,
            ContestType.Taste0 => TasteAt(taste, 0),
            ContestType.Taste1 => TasteAt(taste, 1),
            ContestType.Taste2 => TasteAt(taste, 2),
            ContestType.Taste3 => TasteAt(taste, 3),
            _ => 0,
        };
    }

    private int TasteAt(IReadOnlyList<int> taste, int index) =>
        index < taste.Count
            ? Math.Max(0, Math.Min(_content.Tuning.Contest.TasteClamp, taste[index]))
            : 0;

    /// <summary>奖金：低于获奖线为 0，否则按名次取对应比例。</summary>
    private long ContestPrize(ContestDef def, int score, int rank)
    {
        if (score < def.MinScore)
        {
            return 0;
        }

        ContestTuning tuning = _content.Tuning.Contest;
        int bp = rank switch
        {
            1 => tuning.PrizeRank1Bp,
            2 => def.SecondPrizeBp,
            3 => def.ThirdPrizeBp,
            _ => tuning.PrizeOtherBp,
        };
        return Math.Max(0, def.PrizeGold) * Math.Max(0, bp) / 10000;
    }

    private void SetContestState(int handle, ContestState state)
    {
        if (_contestStateIds.TryGetValue(handle, out int entity))
        {
            _world.Set(entity, state);
        }
    }

    /// <summary>跨月把本月赛事重置为 Open（保留夺冠记录），并逐场广播开放事件。</summary>
    private void AdvanceContests()
    {
        int monthIndex = (int)_calendar.MonthIndex(_tick);
        for (int handle = 0; handle < _content.Contests.Count; handle++)
        {
            ContestState state = ContestStateOf(handle);
            if (state.LastMonthIndex >= monthIndex)
            {
                continue;
            }

            SetContestState(handle, new ContestState
            {
                ContestHandle = handle,
                Phase = ContestPhase.Open,
                LastMonthIndex = monthIndex,
                EnteredTick = 0,
                Score = 0,
                Quality = 0,
                PrizeGold = 0,
                Rank = 0,
                RivalCount = 0,
                Won = state.Won,
            });
            Emit(new ContestOpened(_tick, ++_seq, handle));
        }
    }

    private CommandResult ValidateChooseStory(ChooseStory choose)
    {
        if (!_content.Stories.TryGet(choose.StoryId, out StoryDef definition, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (!_storyStateIds.TryGetValue(handle, out int entity)
            || !_world.TryGet(new EntityId(entity), out StoryState state))
        {
            return CommandResult.Fail(CommandError.StoryNotAvailable);
        }

        if (state.Resolved)
        {
            return CommandResult.Fail(CommandError.StoryResolved);
        }

        IReadOnlyList<StoryChoiceDef> choices = ChoicesOf(definition, state.NodeIndex);
        return choose.ChoiceIndex < 0 || choose.ChoiceIndex >= choices.Count
            ? CommandResult.Fail(CommandError.InvalidChoice)
            : CommandResult.Ok();
    }

    /// <summary>
    /// 在剧情当前节点选择：应用金币（不足时截断）、赠礼与全田浇水，
    /// 按 Next 跳到分支节点或结束；节点下标口径与 <see cref="StoryState"/> 一致。
    /// </summary>
    private CommandResult ChooseStoryNow(ChooseStory choose)
    {
        _content.Stories.TryGet(choose.StoryId, out StoryDef definition, out int handle);
        _storyStateIds.TryGetValue(handle, out int entity);
        _world.TryGet(new EntityId(entity), out StoryState state);
        IReadOnlyList<StoryChoiceDef> choices = ChoicesOf(definition, state.NodeIndex);
        StoryChoiceDef choice = choices[choose.ChoiceIndex];

        long goldDelta = choice.GoldDelta;
        if (goldDelta < 0)
        {
            goldDelta = -Math.Min(_gold, -goldDelta);
        }

        if (goldDelta != 0)
        {
            SetGold(_gold + goldDelta);
        }

        int giftHandle = -1;
        int giftUnits = 0;
        if (!string.IsNullOrEmpty(choice.GiftCrop)
            && choice.GiftUnits > 0
            && _content.Crops.TryGetHandle(choice.GiftCrop, out giftHandle))
        {
            giftUnits = choice.GiftUnits;
            AddToBarn(choice.GiftCrop, giftUnits, quality: 0);
            // 赠礼既可能是作物（crop）也可能是蛋奶等产物（product）；各自只登记命中的一条。
            RegisterBibleFor("crop", choice.GiftCrop);
            RegisterBibleFor("product", choice.GiftCrop);
        }

        int wateredPlots = choice.WaterAll ? WaterAllCrops() : 0;
        Emit(new StoryChoiceMade(
            _tick,
            ++_seq,
            handle,
            state.NodeIndex,
            choose.ChoiceIndex,
            new RewardSummary(goldDelta, giftHandle, giftUnits, wateredPlots)));

        bool resolved = string.IsNullOrEmpty(choice.Next);
        int nextNode = state.NodeIndex;
        if (!resolved)
        {
            int nodeIndex = FindStoryNode(definition, choice.Next);
            if (nodeIndex < 0)
            {
                resolved = true;
            }
            else
            {
                nextNode = nodeIndex + 1;
            }
        }

        state.NodeIndex = nextNode;
        state.ChoiceIndex = choose.ChoiceIndex;
        state.Resolved = resolved;
        _world.Set(entity, state);

        if (resolved)
        {
            Emit(new StoryResolved(_tick, ++_seq, handle));
        }

        return CommandResult.Ok(goldDelta: goldDelta, amount: resolved ? 1 : 0);
    }

    private static IReadOnlyList<StoryChoiceDef> ChoicesOf(StoryDef definition, int nodeIndex)
    {
        if (nodeIndex <= 0)
        {
            return definition.Choices;
        }

        int index = nodeIndex - 1;
        return index < definition.Nodes.Count
            ? definition.Nodes[index].Choices
            : Array.Empty<StoryChoiceDef>();
    }

    private static int FindStoryNode(StoryDef definition, string nodeId)
    {
        for (int i = 0; i < definition.Nodes.Count; i++)
        {
            if (string.Equals(definition.Nodes[i].Id, nodeId, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>给全田作物补满水并清掉干旱/涝害计数；返回受影响地块数。</summary>
    private int WaterAllCrops()
    {
        int watered = 0;
        foreach (EntityId entity in _world.EntitiesWith<Crop>())
        {
            Crop crop = _world.Get<Crop>(entity);
            crop.Water = _content.Constants.WaterMax;
            crop.DryTicks = 0;
            crop.FloodTicks = 0;
            crop.WateredFromTick = _tick;
            crop.WateredUntilTick = _tick + _content.Constants.WaterWindowTicks;
            _world.Set(entity, crop);
            watered++;
        }

        return watered;
    }

    /// <summary>把到达出现月份的剧情放进世界；读档恢复时不重播事件。</summary>
    private void ActivateDueStories(bool announce)
    {
        int monthIndex = (int)_calendar.MonthIndex(_tick);
        for (int handle = 0; handle < _content.Stories.Count; handle++)
        {
            if (_storyStateIds.ContainsKey(handle) || _content.Stories[handle].Month > monthIndex)
            {
                continue;
            }

            int entity = _world.Create();
            _world.Add(entity, new StoryState
            {
                StoryHandle = handle,
                Resolved = false,
                NodeIndex = 0,
                ChoiceIndex = -1,
            });
            _storyStateIds[handle] = entity;
            if (announce)
            {
                Emit(new StoryAvailable(_tick, ++_seq, handle));
            }
        }
    }

    // —— 顾客订单 ——

    /// <summary>
    /// 新档创建订单单例并生成第 0 天订单。读档缺 Delivery 字段时也走到这里，
    /// 但 announce 为 false 且不自动补单：没有订单就保持 Phase=None，等下一个日边界。
    /// </summary>
    private void InitializeDelivery(bool announce)
    {
        _deliveryId = _world.Create();
        _world.Add(_deliveryId, new DeliveryOrder
        {
            CustomerHandle = -1,
            DayIndex = -1,
            Phase = DeliveryPhase.None,
            Required = 0,
            PaidGold = 0,
        });

        if (announce)
        {
            CreateDailyDeliveryOrder(announce: true);
        }
    }

    /// <summary>日边界：先让旧订单过期，再生成当天订单；已交付的旧单不发过期事件。</summary>
    private void AdvanceDelivery()
    {
        long day = _calendar.DayIndex(_tick);
        if (_world.TryGet(new EntityId(_deliveryId), out DeliveryOrder order)
            && order.Phase == DeliveryPhase.Available)
        {
            int expireDays = Math.Max(1, _content.Tuning.Delivery.ExpireDays);
            if (day - order.DayIndex >= expireDays)
            {
                order.Phase = DeliveryPhase.Expired;
                _world.Set(_deliveryId, order);
                Emit(new DeliveryOrderExpired(_tick, ++_seq, order.CustomerHandle));
            }
        }

        CreateDailyDeliveryOrder(announce: true);
    }

    /// <summary>按「日序号 % 顾客数」轮换一位顾客下单；没有顾客或 OrdersPerDay ≤ 0 时清空订单。</summary>
    private void CreateDailyDeliveryOrder(bool announce)
    {
        if (!_world.TryGet(new EntityId(_deliveryId), out DeliveryOrder order))
        {
            order = new DeliveryOrder
            {
                CustomerHandle = -1,
                DayIndex = -1,
                Phase = DeliveryPhase.None,
                Required = 0,
                PaidGold = 0,
            };
        }

        int customerCount = _content.Customers.Count;
        if (customerCount <= 0 || _content.Tuning.Delivery.OrdersPerDay <= 0)
        {
            order.CustomerHandle = -1;
            order.DayIndex = -1;
            order.Phase = DeliveryPhase.None;
            order.Required = 0;
            order.PaidGold = 0;
            _world.Set(_deliveryId, order);
            return;
        }

        long day = _calendar.DayIndex(_tick);
        int customerHandle = (int)(day % customerCount);
        CustomerDef customer = _content.Customers[customerHandle];
        order.CustomerHandle = customerHandle;
        order.DayIndex = day;
        order.Phase = DeliveryPhase.Available;
        order.Required = Math.Max(0, customer.Units);
        order.PaidGold = 0;
        _world.Set(_deliveryId, order);

        if (announce)
        {
            int cropHandle = _content.Crops.TryGetHandle(customer.Crop, out int handle) ? handle : -1;
            Emit(new DeliveryOrderCreated(
                _tick,
                ++_seq,
                customerHandle,
                cropHandle,
                order.Required));
        }
    }

    private CommandResult ValidateFulfillDelivery()
    {
        if (!_world.TryGet(new EntityId(_deliveryId), out DeliveryOrder order)
            || order.CustomerHandle < 0
            || !_content.Customers.Contains(order.CustomerHandle))
        {
            return CommandResult.Fail(CommandError.NoActiveOrder);
        }

        if (order.Phase == DeliveryPhase.Fulfilled)
        {
            return CommandResult.Fail(CommandError.OrderAlreadyFulfilled);
        }

        if (order.Phase != DeliveryPhase.Available)
        {
            return CommandResult.Fail(CommandError.NoActiveOrder);
        }

        CustomerDef customer = _content.Customers[order.CustomerHandle];
        if (!_content.Crops.TryGetHandle(customer.Crop, out int cropHandle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        int required = Math.Max(0, order.Required);
        int stock = StockOf(customer.Crop);
        if (stock < required)
        {
            return CommandResult.Fail(CommandError.NotEnoughStock, required - stock);
        }

        long payout = _rules.Price.DeliveryPayout(order.CustomerHandle, cropHandle, required);
        return CommandResult.Ok(payout, default, required);
    }

    /// <summary>一次性扣货并结算；收入只调 <see cref="IRules.Price"/> 的 DeliveryPayout。</summary>
    private CommandResult FulfillDeliveryNow(FulfillDelivery fulfill)
    {
        // Validate 已保证订单可用；这里兜底防止直接 Execute 时越界。
        if (!_world.TryGet(new EntityId(_deliveryId), out DeliveryOrder order)
            || order.Phase != DeliveryPhase.Available
            || order.CustomerHandle < 0
            || !_content.Customers.Contains(order.CustomerHandle))
        {
            return CommandResult.Fail(CommandError.NoActiveOrder);
        }

        CustomerDef customer = _content.Customers[order.CustomerHandle];
        if (!_content.Crops.TryGetHandle(customer.Crop, out int cropHandle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        int units = Math.Max(0, order.Required);
        long payout = _rules.Price.DeliveryPayout(order.CustomerHandle, cropHandle, units);
        AddToBarn(customer.Crop, -units);

        order.Phase = DeliveryPhase.Fulfilled;
        order.PaidGold = payout;
        _world.Set(_deliveryId, order);
        SetGold(_gold + payout);
        Emit(new DeliveryOrderFulfilled(
            _tick,
            ++_seq,
            order.CustomerHandle,
            cropHandle,
            units,
            payout));
        return CommandResult.Ok(payout, default, units);
    }

    /// <summary>自动刷新：跨过 NextRefreshTick 时重掷一次，不扣费。</summary>
    private void AdvanceSkillShop()
    {
        if (!_world.TryGet(new EntityId(_skillShopId), out SkillShopState state)
            || _tick < state.NextRefreshTick)
        {
            return;
        }

        long period = Math.Max(1, _content.SkillShop.RefreshTicks);
        long next = state.NextRefreshTick + period;
        if (next <= _tick)
        {
            next = _tick + period;
        }

        state.RefreshCount++;
        state.NextRefreshTick = next;
        _world.Set(_skillShopId, state);

        int offers = RerollSkillShop(state.RefreshCount);
        Emit(new SkillShopRefreshed(_tick, ++_seq, false, 0, offers));
    }

    public IReadOnlyList<ISimEvent> DrainEvents()
    {
        if (_events.Count == 0)
        {
            return Array.Empty<ISimEvent>();
        }

        ISimEvent[] copy = _events.ToArray();
        _events.Clear();
        return copy;
    }

    public string Save() => DevSaveCodec.Write(BuildSaveBody());

    /// <summary>把当前世界编码成 dev 存档结构；正式模拟层交付后由他们自己实现 Save。</summary>
    internal DevSaveBody BuildSaveBody()
    {
        var body = new DevSaveBody
        {
            Tick = _tick,
            Seq = _seq,
            Gold = _gold,
            Speed = _speed,
            NextVisitorIndex = _nextVisitorIndex,
            NextVisitorSpawnTick = _nextVisitorSpawnTick,
        };

        if (_world.TryGet(new EntityId(_weatherId), out WeatherState weather))
        {
            body.Weather = new DevWeatherSave
            {
                LastWeekIndex = weather.LastWeekIndex,
                WeatherId = WeatherIdOf(weather.WeatherHandle),
                DisasterWeatherId = weather.DisasterHandle >= 0 ? WeatherIdOf(weather.DisasterHandle) : null,
                LastDisasterWeek = weather.LastDisasterWeek,
                LastDisasterKills = weather.LastDisasterKills,
            };
        }

        foreach (EntityId entity in _world.EntitiesWith<Tile, GridPosition>())
        {
            Tile tile = _world.Get<Tile>(entity);
            GridPosition at = _world.Get<GridPosition>(entity);
            body.Tiles.Add(new DevTileSave
            {
                X = at.X,
                Y = at.Y,
                Kind = (int)tile.Kind,
                Blocked = tile.Blocked,
            });
        }

        foreach (EntityId entity in _world.EntitiesWith<Building, GridPosition>())
        {
            Building building = _world.Get<Building>(entity);
            GridPosition at = _world.Get<GridPosition>(entity);
            if (!_content.Buildings.Contains(building.BuildingHandle))
            {
                continue;
            }

            body.Buildings.Add(new DevBuildingSave
            {
                BuildingId = _content.Buildings[building.BuildingHandle].Id,
                X = at.X,
                Y = at.Y,
            });
        }

        for (int handle = 0; handle < _content.LandParcels.Count; handle++)
        {
            body.Lands.Add(new DevLandSave
            {
                Id = _content.LandParcels[handle].Id,
                Purchased = IsLandPurchased(handle),
                ObstacleCleared = IsObstacleCleared(handle),
            });
        }

        foreach (int plotId in _plotIds)
        {
            var entity = new EntityId(plotId);
            if (!_world.TryGet(entity, out Soil soil) || !_world.TryGet(entity, out GridPosition at))
            {
                continue;
            }

            var plot = new DevPlotSave
            {
                X = at.X,
                Y = at.Y,
                Fallowed = soil.Fallowed,
                FertilityBp = soil.FertilityBp,
                LargeBlockPercent = soil.LargeBlockPercent,
                TilledTick = soil.TilledTick,
            };

            if (_world.TryGet(entity, out PlotPlan plan))
            {
                if (plan.Enabled && plan.CropHandle >= 0 && _content.Crops.Contains(plan.CropHandle))
                {
                    plot.PlanCropId = _content.Crops[plan.CropHandle].Id;
                    plot.PlanEnabled = true;
                }

                for (int i = 0; i < _workers.Count; i++)
                {
                    if (_workers[i].Entity == plan.PreferredWorker)
                    {
                        plot.PreferredWorkerIndex = i;
                        break;
                    }
                }
            }

            if (_world.TryGet(entity, out Crop crop))
            {
                plot.Crop = new DevCropSave
                {
                    CropId = CropIdOf(crop.CropHandle),
                    PlantedTick = crop.PlantedTick,
                    Stage = crop.Stage,
                    StageProgress = crop.StageProgress,
                    Mature = crop.Mature,
                    Harvests = crop.Harvests,
                    Water = crop.Water,
                    DryTicks = crop.DryTicks,
                    FloodTicks = crop.FloodTicks,
                    WateredFromTick = crop.WateredFromTick,
                    WateredUntilTick = crop.WateredUntilTick,
                    BonusPrice = crop.BonusPrice,
                    BonusPriceAge = crop.BonusPriceAge,
                    BonusQuantity = crop.BonusQuantity,
                    BonusQuantityAge = crop.BonusQuantityAge,
                };
            }

            body.Plots.Add(plot);
        }

        foreach (EntityId entity in _world.EntitiesWith<Animal, GridPosition>())
        {
            Animal animal = _world.Get<Animal>(entity);
            GridPosition at = _world.Get<GridPosition>(entity);
            if (!_content.Animals.Contains(animal.AnimalHandle))
            {
                continue;
            }

            body.Animals.Add(new DevAnimalSave
            {
                AnimalId = _content.Animals[animal.AnimalHandle].Id,
                X = at.X,
                Y = at.Y,
                FeedCycles = animal.FeedCycles,
                MatureTick = animal.MatureTick,
                NextProduceTick = animal.NextProduceTick,
            });
        }

        foreach (EntityId entity in _world.EntitiesWith<BarnSlot>())
        {
            BarnSlot slot = _world.Get<BarnSlot>(entity);
            if (!_content.Crops.Contains(slot.CropHandle))
            {
                continue;
            }

            body.Barn.Add(new DevBarnSave
            {
                CropId = _content.Crops[slot.CropHandle].Id,
                Units = slot.Units,
                Quality = slot.Quality,
                PriceBonus = slot.PriceBonus,
            });
        }

        // 道具只写持有数 > 0 的条目；句柄按内容表顺序稳定，读档按 id 重建。
        for (int handle = 0; handle < _content.Items.Count; handle++)
        {
            if (!_itemUnits.TryGetValue(handle, out int units) || units <= 0)
            {
                continue;
            }

            body.Items.Add(new DevItemSave
            {
                Id = _content.Items[handle].Id,
                Units = units,
            });
        }

        foreach (EntityId entity in _world.EntitiesWith<Worker>())
        {
            Worker worker = _world.Get<Worker>(entity);
            WorkerAgent agent = null;
            for (int i = 0; i < _workers.Count; i++)
            {
                if (_workers[i].Entity == entity)
                {
                    agent = _workers[i];
                    break;
                }
            }

            if (agent is null)
            {
                continue;
            }

            var saved = new DevWorkerSave
            {
                WorkerHandle = worker.WorkerHandle,
                Power = worker.Power,
                Brain = worker.Brain,
                Satisfaction = worker.Satisfaction,
                Stamina = worker.Stamina,
                StaminaMax = worker.StaminaMax,
                Activity = (int)worker.Activity,
                Task = (int)worker.Task,
                WorkDone = worker.WorkDone,
                WorkRequired = worker.WorkRequired,
                StaminaCounter = worker.StaminaCounter,
                GridX = worker.GridX,
                GridY = worker.GridY,
                LastLunchDay = worker.LastLunchDay,
                LunchHandle = worker.LunchHandle,
                EquipmentHandle = worker.EquipmentHandle,
                WorkBonusBp = worker.WorkBonusBp,
                PathIndex = agent.PathIndex,
                TicksInPhase = agent.TicksInPhase,
                Phase = agent.Phase,
                NextMoveTick = agent.NextMoveTick,
                LunchDay = agent.LunchDay,
                LastCellX = agent.LastCell.X,
                LastCellY = agent.LastCell.Y,
            };

            if (worker.Plot != EntityId.None && _world.TryGet(worker.Plot, out GridPosition plotAt))
            {
                saved.PlotX = plotAt.X;
                saved.PlotY = plotAt.Y;
            }

            for (int i = 0; i < agent.Path.Length; i++)
            {
                saved.Path.Add(new DevCellSave(agent.Path[i].X, agent.Path[i].Y));
            }

            body.Workers.Add(saved);
        }

        for (int i = 0; i < _visitors.Count; i++)
        {
            VisitorAgent agent = _visitors[i];
            if (!_world.TryGet(agent.Entity, out Visitor visitor))
            {
                continue;
            }

            var saved = new DevVisitorSave
            {
                VisitorIndex = visitor.VisitorIndex,
                ArrivedTick = visitor.ArrivedTick,
                LeaveTick = visitor.LeaveTick,
                SpentGold = visitor.SpentGold,
                GoodsCropId = visitor.GoodsCropHandle >= 0 ? CropIdOf(visitor.GoodsCropHandle) : null,
                GoodsUnits = visitor.GoodsUnits,
                GridX = visitor.GridX,
                GridY = visitor.GridY,
                QueueIndex = visitor.QueueIndex,
                Satisfaction = visitor.Satisfaction,
                PathIndex = agent.PathIndex,
                NextMoveTick = agent.NextMoveTick,
            };

            for (int p = 0; p < agent.Path.Length; p++)
            {
                saved.Path.Add(new DevCellSave(agent.Path[p].X, agent.Path[p].Y));
            }

            body.Visitors.Add(saved);
        }

        for (int i = 0; i < _jobs.Count; i++)
        {
            EntityId jobEntity = _jobs[i];
            if (!_world.TryGet(jobEntity, out FactoryJob job) || !_world.TryGet(jobEntity, out GridPosition at)
                || !_content.FactoryRecipes.Contains(job.RecipeHandle))
            {
                continue;
            }

            body.Jobs.Add(new DevJobSave
            {
                RecipeId = _content.FactoryRecipes[job.RecipeHandle].Id,
                X = at.X,
                Y = at.Y,
                StartTick = job.StartTick,
                EndTick = job.EndTick,
                Done = job.Done,
                Quality = job.Quality,
            });
        }

        for (int handle = 0; handle < _content.GatheringNodes.Count; handle++)
        {
            if (!_world.TryFind<GatherNode>(handle, out EntityId nodeEntity)
                || !_world.TryGet(nodeEntity, out GatherNode node))
            {
                continue;
            }

            body.Gathering.Add(new DevGatherNodeSave
            {
                NodeId = _content.GatheringNodes[handle].Id,
                Remaining = node.Remaining,
                RegrowTick = node.RegrowTick,
            });
        }

        foreach (EntityId entity in _world.EntitiesWith<Vehicle>())
        {
            Vehicle vehicle = _world.Get<Vehicle>(entity);
            if (!_content.Vehicles.Contains(vehicle.VehicleHandle))
            {
                continue;
            }

            body.Vehicles.Add(new DevVehicleSave
            {
                VehicleId = _content.Vehicles[vehicle.VehicleHandle].Id,
                Level = vehicle.Level,
                Phase = (int)vehicle.Phase,
                GridX = vehicle.GridX,
                GridY = vehicle.GridY,
                HomeX = vehicle.HomeX,
                HomeY = vehicle.HomeY,
                TargetX = vehicle.TargetX,
                TargetY = vehicle.TargetY,
                CargoCropId = vehicle.CargoCropHandle >= 0
                    ? CropIdOf(vehicle.CargoCropHandle)
                    : string.Empty,
                CargoUnits = vehicle.CargoUnits,
                CargoQuality = vehicle.CargoQuality,
                CargoPriceBonus = vehicle.CargoPriceBonus,
                MoveCreditBp = vehicle.MoveCreditBp,
            });
        }

        // 只存非初始阶段的委托：Available/Hidden 可由内容表与日历重新推导。
        for (int i = 0; i < _requests.Count; i++)
        {
            RequestRuntime runtime = _requests[i];
            if (runtime.Phase is RequestPhase.Available or RequestPhase.Hidden)
            {
                continue;
            }

            var saved = new DevRequestSave
            {
                Id = _content.Requests[i].Id,
                Phase = (int)runtime.Phase,
                AcceptedTick = runtime.AcceptedTick,
                DeadlineTick = runtime.DeadlineTick,
            };
            foreach (KeyValuePair<int, int> pair in runtime.Delivered)
            {
                if (_content.Crops.Contains(pair.Key))
                {
                    saved.Requirements.Add(new DevRequestRequirementSave
                    {
                        CropId = _content.Crops[pair.Key].Id,
                        Delivered = pair.Value,
                    });
                }
            }

            body.Requests.Add(saved);
        }

        for (int handle = 0; handle < _content.Licenses.Count; handle++)
        {
            if (IsLicenseStateUnlocked(handle))
            {
                body.Licenses.Add(_content.Licenses[handle].Id);
            }
        }

        for (int handle = 0; handle < _content.Research.Count; handle++)
        {
            if (IsResearchStateUnlocked(handle))
            {
                body.Research.Add(_content.Research[handle].Id);
            }
        }

        for (int handle = 0; handle < _content.Places.Count; handle++)
        {
            if (PlacePhaseOf(handle) == PlacePhase.Opened)
            {
                body.Places.Add(_content.Places[handle].Id);
            }
        }

        for (int handle = 0; handle < _content.Investments.Count; handle++)
        {
            int shares = InvestmentShares(handle);
            if (shares > 0)
            {
                body.Investments.Add(new DevInvestmentSave
                {
                    Id = _content.Investments[handle].Id,
                    Shares = shares,
                    LastPaidMonth = _investmentStateIds.TryGetValue(handle, out int entity)
                        && _world.TryGet(new EntityId(entity), out InvestmentState state)
                            ? state.LastPaidMonth
                            : -1,
                });
            }
        }

        for (int handle = 0; handle < _content.Tours.Count; handle++)
        {
            TourState state = TourStateOf(handle);
            if (state.Phase == TourPhase.Unfound)
            {
                continue;
            }

            body.Tours.Add(new DevTourSave
            {
                Id = _content.Tours[handle].Id,
                Phase = (int)state.Phase,
                ExecNum = state.ExecNum,
                BestScore = state.BestScore,
                LastExecMonth = state.LastExecMonth,
            });
        }

        for (int handle = 0; handle < _content.Contests.Count; handle++)
        {
            ContestState state = ContestStateOf(handle);
            body.Contests.Add(new DevContestSave
            {
                Id = _content.Contests[handle].Id,
                Phase = (int)state.Phase,
                LastMonthIndex = state.LastMonthIndex,
                EnteredTick = state.EnteredTick,
                Score = state.Score,
                Quality = state.Quality,
                PrizeGold = state.PrizeGold,
                Rank = state.Rank,
                RivalCount = state.RivalCount,
                Won = state.Won,
            });
        }

        for (int handle = 0; handle < _content.Stories.Count; handle++)
        {
            if (!_storyStateIds.TryGetValue(handle, out int storyEntity)
                || !_world.TryGet(new EntityId(storyEntity), out StoryState story))
            {
                continue;
            }

            body.Stories.Add(new DevStorySave
            {
                Id = _content.Stories[handle].Id,
                Resolved = story.Resolved,
                NodeIndex = story.NodeIndex,
                ChoiceIndex = story.ChoiceIndex,
            });
        }

        if (_world.TryGet(new EntityId(_deliveryId), out DeliveryOrder delivery)
            && delivery.CustomerHandle >= 0
            && _content.Customers.Contains(delivery.CustomerHandle))
        {
            body.Delivery = new DevDeliverySave
            {
                CustomerId = _content.Customers[delivery.CustomerHandle].Id,
                DayIndex = delivery.DayIndex,
                Phase = (int)delivery.Phase,
                Required = delivery.Required,
                PaidGold = delivery.PaidGold,
            };
        }

        SkillShopState shop = ShopStateTyped;
        body.SkillShop = new DevSkillShopSave
        {
            NextRefreshTick = shop.NextRefreshTick,
            RefreshCount = shop.RefreshCount,
        };

        for (int i = 0; i < _grantOrder.Count; i++)
        {
            int handle = _grantOrder[i];
            if (_content.Skills.Contains(handle))
            {
                body.Skills.Add(new DevSkillSave
                {
                    Id = _content.Skills[handle].Id,
                    AcquiredTick = _grantedTicks.TryGetValue(handle, out long acquired) ? acquired : 0,
                });
            }
        }

        for (int slot = 0; slot < _skillOfferIds.Count; slot++)
        {
            SkillOffer offer = SkillOfferAt(slot);
            body.SkillOffers.Add(new DevSkillOfferSave
            {
                Slot = offer.Slot,
                SkillId = offer.SkillHandle >= 0 && _content.Skills.Contains(offer.SkillHandle)
                    ? _content.Skills[offer.SkillHandle].Id
                    : string.Empty,
                Price = offer.Price,
                Sold = offer.Sold,
            });
        }

        // 图鉴只写已发现条目；未发现条目读档时按内容表重建为 Count=0。
        foreach (int entity in _bibleIds)
        {
            if (!_world.TryGet(new EntityId(entity), out BibleEntry entry)
                || !entry.Discovered
                || !_content.Bibles.Contains(entry.BibleHandle))
            {
                continue;
            }

            body.Bibles.Add(new DevBibleSave
            {
                Id = _content.Bibles[entry.BibleHandle].Id,
                Count = entry.Count,
            });
        }

        // 事件日志：按 Seq 升序写出，读档后按同一顺序恢复。
        foreach (EntityId logEntity in _world.EntitiesWith<EventLogEntry>()
            .OrderBy(id => _world.Get<EventLogEntry>(id).Seq))
        {
            EventLogEntry entry = _world.Get<EventLogEntry>(logEntity);
            body.Logs.Add(new DevLogSave
            {
                LogHandle = entry.LogHandle,
                DayIndex = entry.DayIndex,
                Seq = entry.Seq,
                Value = entry.Value,
            });
        }

        body.NextLogSeq = _logSeq;
        return body;
    }

    /// <summary>
    /// 把 dev 存档套到当前实例上。先校验内容引用，再清空可变实体并重建；
    /// 返回 <see cref="SaveError.None"/> 表示成功。调用方负责把异常挡在工厂外。
    /// </summary>
    internal SaveError ApplySave(DevSaveBody body, long realNowUnixMs, out string message)
    {
        message = string.Empty;
        SaveError validation = ValidateSaveBody(body, out message);
        if (validation != SaveError.None)
        {
            return validation;
        }

        _tick = body.Tick;
        _seq = body.Seq;
        _logSeq = 0;
        _gold = body.Gold;
        _speed = body.Speed > 0 ? body.Speed : 1;
        _nextVisitorIndex = body.NextVisitorIndex;
        _nextVisitorSpawnTick = body.NextVisitorSpawnTick;
        _paused = false;
        _lastUpdateMs = realNowUnixMs;
        _pendingMs = 0;

        DestroyAll<Tile>();
        DestroyAll<Building>();
        DestroyAll<Animal>();
        DestroyAll<BarnSlot>();
        DestroyAll<ItemStack>();
        DestroyAll<FactoryJob>();
        DestroyAll<Worker>();
        DestroyAll<Visitor>();
        DestroyAll<SkillGrant>();
        DestroyAll<SkillOffer>();
        DestroyAll<BibleEntry>();
        DestroyAll<EventLogEntry>();
        DestroyAll<LandParcelState>();
        DestroyAll<ObstacleState>();
        DestroyAll<GatherNode>();
        DestroyAll<Vehicle>();
        DestroyAll<LicenseState>();
        DestroyAll<ResearchState>();
        DestroyAll<PlaceState>();
        DestroyAll<InvestmentState>();
        DestroyAll<TourState>();
        DestroyAll<ContestState>();
        DestroyAll<StoryState>();
        DestroyAll<DeliveryOrder>();

        _barn.Clear();
        _barnSlotIds.Clear();
        _itemUnits.Clear();
        _itemStackIds.Clear();
        _jobs.Clear();
        _workers.Clear();
        _visitors.Clear();
        _skillOfferIds.Clear();
        _grantOrder.Clear();
        _grantedTicks.Clear();
        _bibleIds.Clear();
        _licenseStateIds.Clear();
        _researchStateIds.Clear();
        _placeStateIds.Clear();
        _investmentStateIds.Clear();
        _tourStateIds.Clear();
        _contestStateIds.Clear();
        _storyStateIds.Clear();

        // 订单单例：旧档缺 Delivery 字段时恢复为「没有订单」，等下一个日边界再补单。
        _deliveryId = _world.Create();
        var deliveryOrder = new DeliveryOrder
        {
            CustomerHandle = -1,
            DayIndex = -1,
            Phase = DeliveryPhase.None,
            Required = 0,
            PaidGold = 0,
        };
        if (body.Delivery is not null
            && _content.Customers.TryGetHandle(body.Delivery.CustomerId, out int deliveryCustomer))
        {
            deliveryOrder.CustomerHandle = deliveryCustomer;
            deliveryOrder.DayIndex = body.Delivery.DayIndex;
            deliveryOrder.Phase = (DeliveryPhase)body.Delivery.Phase;
            deliveryOrder.Required = Math.Max(0, body.Delivery.Required);
            deliveryOrder.PaidGold = Math.Max(0, body.Delivery.PaidGold);
        }

        _world.Add(_deliveryId, deliveryOrder);

        BuildBibles();
        // 土地状态先重建，再按存档恢复；已购土地要在恢复 Plots 之前回到 _plotIdByCell。
        BuildLandStates();
        BuildProgressStates();
        foreach (string licenseId in body.Licenses ?? new List<string>())
        {
            if (_content.Licenses.TryGetHandle(licenseId, out int licenseHandle)
                && _licenseStateIds.TryGetValue(licenseHandle, out int licenseEntity))
            {
                _world.Set(licenseEntity, new LicenseState
                {
                    LicenseHandle = licenseHandle,
                    Unlocked = true,
                });
            }
        }

        foreach (string researchId in body.Research ?? new List<string>())
        {
            if (_content.Research.TryGetHandle(researchId, out int researchHandle)
                && _researchStateIds.TryGetValue(researchHandle, out int researchEntity))
            {
                _world.Set(researchEntity, new ResearchState
                {
                    ResearchHandle = researchHandle,
                    Unlocked = true,
                });
            }
        }

        foreach (string placeId in body.Places ?? new List<string>())
        {
            if (_content.Places.TryGetHandle(placeId, out int placeHandle)
                && _placeStateIds.TryGetValue(placeHandle, out int placeEntity))
            {
                _world.Set(placeEntity, new PlaceState
                {
                    PlaceHandle = placeHandle,
                    Phase = PlacePhase.Opened,
                });
            }
        }

        foreach (DevInvestmentSave save in body.Investments ?? new List<DevInvestmentSave>())
        {
            if (save.Shares <= 0
                || !_content.Investments.TryGetHandle(save.Id, out int investmentHandle)
                || !_investmentStateIds.TryGetValue(investmentHandle, out int investmentEntity))
            {
                continue;
            }

            _world.Set(investmentEntity, new InvestmentState
            {
                InvestmentHandle = investmentHandle,
                Invested = true,
                ExecCount = save.Shares,
                LastPaidMonth = save.LastPaidMonth,
            });
        }

        foreach (DevTourSave save in body.Tours ?? new List<DevTourSave>())
        {
            if (!_content.Tours.TryGetHandle(save.Id, out int tourHandle)
                || !_tourStateIds.TryGetValue(tourHandle, out int tourEntity))
            {
                continue;
            }

            _world.Set(tourEntity, new TourState
            {
                TourHandle = tourHandle,
                Phase = save.Phase == (int)TourPhase.Finished
                    ? TourPhase.Finished
                    : TourPhase.Found,
                ExecNum = Math.Max(0, save.ExecNum),
                BestScore = Math.Max(0, save.BestScore),
                LastExecMonth = save.LastExecMonth,
            });
        }

        foreach (DevContestSave save in body.Contests ?? new List<DevContestSave>())
        {
            if (!_content.Contests.TryGetHandle(save.Id, out int contestHandle)
                || !_contestStateIds.TryGetValue(contestHandle, out int contestEntity))
            {
                continue;
            }

            _world.Set(contestEntity, new ContestState
            {
                ContestHandle = contestHandle,
                Phase = save.Phase is >= (int)ContestPhase.Open and <= (int)ContestPhase.Judged
                    ? (ContestPhase)save.Phase
                    : ContestPhase.Open,
                LastMonthIndex = save.LastMonthIndex,
                EnteredTick = Math.Max(0, save.EnteredTick),
                Score = Math.Max(0, save.Score),
                Quality = Math.Max(0, save.Quality),
                PrizeGold = Math.Max(0, save.PrizeGold),
                Rank = Math.Max(0, save.Rank),
                RivalCount = Math.Max(0, save.RivalCount),
                Won = save.Won,
            });
        }

        foreach (DevStorySave save in body.Stories ?? new List<DevStorySave>())
        {
            if (!_content.Stories.TryGetHandle(save.Id, out int storyHandle))
            {
                continue;
            }

            int nodeIndex = Math.Max(0, Math.Min(save.NodeIndex, _content.Stories[storyHandle].Nodes.Count));
            int storyEntity = _world.Create();
            _world.Add(storyEntity, new StoryState
            {
                StoryHandle = storyHandle,
                Resolved = save.Resolved,
                NodeIndex = nodeIndex,
                ChoiceIndex = Math.Max(-1, save.ChoiceIndex),
            });
            _storyStateIds[storyHandle] = storyEntity;
        }

        // 旧档没有 Stories 字段：按当前月份补上已到期的剧情，不重播上架事件。
        ActivateDueStories(announce: false);

        foreach (DevBibleSave save in body.Bibles ?? new List<DevBibleSave>())
        {
            if (save.Count <= 0 || !_content.Bibles.TryGetHandle(save.Id, out int bibleHandle))
            {
                continue;
            }

            var entity = new EntityId(_bibleIds[bibleHandle]);
            _world.Set(entity, new BibleEntry
            {
                BibleHandle = bibleHandle,
                Discovered = true,
                Count = save.Count,
            });
        }

        InitializeRequests();
        foreach (DevRequestSave save in body.Requests)
        {
            if (!_content.Requests.TryGetHandle(save.Id, out int requestHandle))
            {
                continue;
            }

            RequestRuntime runtime = _requests[requestHandle];
            runtime.Phase = (RequestPhase)save.Phase;
            runtime.AcceptedTick = save.AcceptedTick;
            runtime.DeadlineTick = save.DeadlineTick;
            runtime.Delivered.Clear();
            for (int i = 0; i < save.Requirements.Count; i++)
            {
                DevRequestRequirementSave requirement = save.Requirements[i];
                if (_content.Crops.TryGetHandle(requirement.CropId, out int cropHandle))
                {
                    runtime.Delivered[cropHandle] = requirement.Delivered;
                }
            }
        }

        // 技能：先恢复商店状态与已拥有技能，再按槽位重建货架。
        long skillRefreshCount = body.SkillShop is not null ? body.SkillShop.RefreshCount : 0;
        long skillNextRefresh = body.SkillShop is not null
            ? body.SkillShop.NextRefreshTick
            : Math.Max(1, _content.SkillShop.RefreshTicks);
        SetSkillShopState(skillRefreshCount, skillNextRefresh);
        foreach (DevSkillSave save in body.Skills)
        {
            if (!_content.Skills.TryGetHandle(save.Id, out int handle)
                || _grantedTicks.ContainsKey(handle))
            {
                continue;
            }

            _grantedTicks[handle] = save.AcquiredTick;
            _grantOrder.Add(handle);
            int grant = _world.Create();
            _world.Add(grant, new SkillGrant
            {
                SkillHandle = handle,
                AcquiredTick = save.AcquiredTick,
            });
        }

        int skillSlots = Math.Max(1, _content.SkillShop.SlotCount);
        var savedOffers = new DevSkillOfferSave[skillSlots];
        foreach (DevSkillOfferSave save in body.SkillOffers)
        {
            if (save.Slot >= 0 && save.Slot < skillSlots)
            {
                savedOffers[save.Slot] = save;
            }
        }

        for (int slot = 0; slot < skillSlots; slot++)
        {
            DevSkillOfferSave saved = savedOffers[slot];
            int handle = -1;
            long price = 0;
            bool sold = false;
            if (saved is not null)
            {
                if (!string.IsNullOrEmpty(saved.SkillId))
                {
                    _content.Skills.TryGetHandle(saved.SkillId, out handle);
                }

                price = saved.Price;
                sold = saved.Sold;
            }

            int entity = _world.Create();
            _world.Add(entity, new SkillOffer
            {
                Slot = slot,
                SkillHandle = handle,
                Price = price,
                Sold = sold,
            });
            _skillOfferIds.Add(entity);
        }

        // 已购土地先补回 Soil 实体，后面按 Plots 覆盖作物/肥力时才能找到格子。
        foreach (DevLandSave land in body.Lands ?? new List<DevLandSave>())
        {
            if (!_content.LandParcels.TryGetHandle(land.Id, out int handle))
            {
                continue;
            }

            LandParcelDef definition = _content.LandParcels[handle];
            if (land.Purchased)
            {
                if (TryGetPlotSlot(definition, out PlotSlotDef slot)
                    && !_plotIdByCell.ContainsKey((slot.X, slot.Y)))
                {
                    CreatePlotAt(slot.X, slot.Y, definition.LargeBlockPercent);
                }

                SetLandPurchased(handle);
            }

            if (land.ObstacleCleared)
            {
                SetObstacleCleared(handle);
            }
        }

        // 地块实体保持稳定 id：先全部回到空地，再按存档覆盖。
        for (int i = 0; i < _plotIds.Count; i++)
        {
            int plotId = _plotIds[i];
            _world.Remove<Crop>(plotId);
            _world.Set(plotId, new Soil
            {
                Fallowed = false,
                FertilityBp = 10000,
                LargeBlockPercent = 0,
                TilledTick = 0,
            });
        }

        foreach (DevPlotSave plot in body.Plots)
        {
            int plotId = _plotIdByCell[(plot.X, plot.Y)];
            _world.Set(plotId, new Soil
            {
                Fallowed = plot.Fallowed,
                FertilityBp = plot.FertilityBp,
                LargeBlockPercent = plot.LargeBlockPercent,
                TilledTick = plot.TilledTick,
            });

            int planCrop = -1;
            if (plot.PlanEnabled)
            {
                _content.Crops.TryGetHandle(plot.PlanCropId, out planCrop);
            }

            bool planValid = plot.PlanEnabled && planCrop >= 0;
            if (planValid || plot.PreferredWorkerIndex >= 0)
            {
                _world.Set(plotId, new PlotPlan
                {
                    CropHandle = planValid ? planCrop : -1,
                    Enabled = planValid,
                    PreferredWorker = EntityId.None,
                });
            }

            if (plot.Crop is null)
            {
                continue;
            }

            _content.Crops.TryGetHandle(plot.Crop.CropId, out int cropHandle);
            _world.Add(plotId, new Crop
            {
                CropHandle = cropHandle,
                PlantedTick = plot.Crop.PlantedTick,
                Stage = plot.Crop.Stage,
                StageProgress = plot.Crop.StageProgress,
                Mature = plot.Crop.Mature,
                Harvests = plot.Crop.Harvests,
                Water = plot.Crop.Water,
                DryTicks = plot.Crop.DryTicks,
                FloodTicks = plot.Crop.FloodTicks,
                WateredFromTick = plot.Crop.WateredFromTick,
                WateredUntilTick = plot.Crop.WateredUntilTick,
                BonusPrice = plot.Crop.BonusPrice,
                BonusPriceAge = plot.Crop.BonusPriceAge,
                BonusQuantity = plot.Crop.BonusQuantity,
                BonusQuantityAge = plot.Crop.BonusQuantityAge,
            });
        }

        foreach (DevTileSave tile in body.Tiles)
        {
            int entity = _world.Create();
            _world.Add(entity, new Tile { Kind = (TileKind)tile.Kind, Blocked = tile.Blocked });
            _world.Add(entity, new GridPosition { X = tile.X, Y = tile.Y });
        }

        foreach (DevBuildingSave building in body.Buildings)
        {
            _content.Buildings.TryGetHandle(building.BuildingId, out int handle);
            int entity = _world.Create();
            _world.Add(entity, new Building { BuildingHandle = handle });
            _world.Add(entity, new GridPosition { X = building.X, Y = building.Y });
        }

        foreach (DevAnimalSave animal in body.Animals)
        {
            _content.Animals.TryGetHandle(animal.AnimalId, out int handle);
            int entity = _world.Create();
            _world.Add(entity, new Animal
            {
                AnimalHandle = handle,
                FeedCycles = animal.FeedCycles,
                MatureTick = animal.MatureTick,
                NextProduceTick = animal.NextProduceTick,
            });
            _world.Add(entity, new GridPosition { X = animal.X, Y = animal.Y });
        }

        foreach (DevBarnSave slot in body.Barn)
        {
            _content.Crops.TryGetHandle(slot.CropId, out int cropHandle);
            int entity = _world.Create();
            _world.Add(entity, new BarnSlot
            {
                CropHandle = cropHandle,
                Units = slot.Units,
                Quality = slot.Quality,
                PriceBonus = slot.PriceBonus,
            });
            _barn[slot.CropId] = slot.Units;
            _barnSlotIds[slot.CropId] = entity;
        }

        // 旧档缺 Items 字段时按空列表处理；新档按 id 重建 ItemStack 实体。
        foreach (DevItemSave item in body.Items ?? new List<DevItemSave>())
        {
            if (!_content.Items.TryGetHandle(item.Id, out int itemHandle))
            {
                continue;
            }

            SetItemUnits(itemHandle, item.Units);
        }

        foreach (DevJobSave job in body.Jobs)
        {
            _content.FactoryRecipes.TryGetHandle(job.RecipeId, out int recipeHandle);
            int entity = _world.Create();
            _world.Add(entity, new GridPosition { X = job.X, Y = job.Y });
            _world.Add(entity, new FactoryJob
            {
                RecipeHandle = recipeHandle,
                StartTick = job.StartTick,
                EndTick = job.EndTick,
                Done = job.Done,
                Quality = job.Quality,
            });
            _jobs.Add(new EntityId(entity));
        }

        // 采集点先按内容表重建满次数，再用存档覆盖；旧档缺字段时保持满次数。
        BuildGatherNodes();
        foreach (DevGatherNodeSave save in body.Gathering ?? new List<DevGatherNodeSave>())
        {
            if (!_content.GatheringNodes.TryGetHandle(save.NodeId, out int nodeHandle)
                || !_world.TryFind<GatherNode>(nodeHandle, out EntityId nodeEntity))
            {
                continue;
            }

            _world.Set(nodeEntity, new GatherNode
            {
                NodeHandle = nodeHandle,
                Remaining = Math.Max(0, save.Remaining),
                RegrowTick = save.RegrowTick,
            });
        }

        foreach (DevVehicleSave save in body.Vehicles ?? new List<DevVehicleSave>())
        {
            if (!_content.Vehicles.TryGetHandle(save.VehicleId, out int vehicleHandle))
            {
                continue;
            }

            int cargoHandle = -1;
            if (!string.IsNullOrEmpty(save.CargoCropId))
            {
                _content.Crops.TryGetHandle(save.CargoCropId, out cargoHandle);
            }

            int entity = _world.Create();
            _world.Add(entity, new Vehicle
            {
                VehicleHandle = vehicleHandle,
                Level = Math.Max(1, save.Level),
                Phase = (VehiclePhase)save.Phase,
                GridX = save.GridX,
                GridY = save.GridY,
                HomeX = save.HomeX,
                HomeY = save.HomeY,
                TargetX = save.TargetX,
                TargetY = save.TargetY,
                CargoCropHandle = cargoHandle,
                CargoUnits = save.CargoUnits,
                CargoQuality = save.CargoQuality,
                CargoPriceBonus = save.CargoPriceBonus,
                MoveCreditBp = save.MoveCreditBp,
            });
        }

        foreach (DevWorkerSave worker in body.Workers)
        {
            EntityId plot = EntityId.None;
            if (worker.PlotX.HasValue && worker.PlotY.HasValue)
            {
                plot = new EntityId(_plotIdByCell[(worker.PlotX.Value, worker.PlotY.Value)]);
            }

            int entity = _world.Create();
            _world.Add(entity, new Worker
            {
                WorkerHandle = worker.WorkerHandle,
                Power = worker.Power,
                Brain = worker.Brain,
                Satisfaction = worker.Satisfaction,
                Stamina = worker.Stamina,
                StaminaMax = worker.StaminaMax,
                Activity = (WorkerActivity)worker.Activity,
                Plot = plot,
                Task = (WorkKind)worker.Task,
                WorkDone = worker.WorkDone,
                WorkRequired = worker.WorkRequired,
                StaminaCounter = worker.StaminaCounter,
                GridX = worker.GridX,
                GridY = worker.GridY,
                LastLunchDay = worker.LastLunchDay,
                LunchHandle = worker.LunchHandle,
                EquipmentHandle = worker.EquipmentHandle,
                WorkBonusBp = worker.WorkBonusBp,
            });

            var agent = new WorkerAgent
            {
                Entity = new EntityId(entity),
                Path = ToPath(worker.Path),
                PathIndex = worker.PathIndex,
                TicksInPhase = worker.TicksInPhase,
                Phase = worker.Phase,
                NextMoveTick = (int)worker.NextMoveTick,
                LunchDay = worker.LunchDay,
                LastCell = new GridPoint(worker.LastCellX, worker.LastCellY),
            };
            _workers.Add(agent);
        }

        // 地块的指定工人按 Workers 列表下标存档；工人实体在本次读档里重建，这里再回填。
        for (int i = 0; i < body.Plots.Count; i++)
        {
            DevPlotSave savedPlot = body.Plots[i];
            if (savedPlot.PreferredWorkerIndex < 0 || savedPlot.PreferredWorkerIndex >= _workers.Count)
            {
                continue;
            }

            if (!_plotIdByCell.TryGetValue((savedPlot.X, savedPlot.Y), out int plotId))
            {
                continue;
            }

            var plotEntity = new EntityId(plotId);
            if (!_world.TryGet(plotEntity, out PlotPlan plan))
            {
                plan = default;
            }

            plan.PreferredWorker = _workers[savedPlot.PreferredWorkerIndex].Entity;
            _world.Set(plotEntity, plan);
        }

        foreach (DevVisitorSave visitor in body.Visitors)
        {
            int goodsHandle = -1;
            if (!string.IsNullOrEmpty(visitor.GoodsCropId))
            {
                _content.Crops.TryGetHandle(visitor.GoodsCropId, out goodsHandle);
            }

            int entity = _world.Create();
            _world.Add(entity, new Visitor
            {
                VisitorIndex = visitor.VisitorIndex,
                ArrivedTick = visitor.ArrivedTick,
                LeaveTick = visitor.LeaveTick,
                SpentGold = visitor.SpentGold,
                GoodsCropHandle = goodsHandle,
                GoodsUnits = visitor.GoodsUnits,
                GridX = visitor.GridX,
                GridY = visitor.GridY,
                QueueIndex = visitor.QueueIndex,
                Satisfaction = visitor.Satisfaction,
            });
            _world.Add(entity, new GridPosition { X = visitor.GridX, Y = visitor.GridY });

            _visitors.Add(new VisitorAgent
            {
                Entity = new EntityId(entity),
                Path = ToPath(visitor.Path),
                PathIndex = visitor.PathIndex,
                NextMoveTick = (int)visitor.NextMoveTick,
                LeaveTick = visitor.LeaveTick,
                Index = visitor.VisitorIndex,
            });
        }

        if (body.Weather is not null)
        {
            _content.Weathers.TryGetHandle(body.Weather.WeatherId, out _weatherHandle);
            int disasterHandle = -1;
            if (!string.IsNullOrEmpty(body.Weather.DisasterWeatherId))
            {
                _content.Weathers.TryGetHandle(body.Weather.DisasterWeatherId, out disasterHandle);
            }

            _world.Set(_weatherId, new WeatherState
            {
                LastWeekIndex = body.Weather.LastWeekIndex,
                WeatherHandle = _weatherHandle,
                DisasterHandle = disasterHandle,
                LastDisasterWeek = body.Weather.LastDisasterWeek,
                LastDisasterKills = body.Weather.LastDisasterKills,
            });
        }

        // 事件日志：按 Seq 升序恢复，超过上限只保留最新 MaxLogEntries 条。
        body.Logs ??= new List<DevLogSave>();
        body.Logs.Sort((a, b) => a.Seq.CompareTo(b.Seq));
        _logSeq = body.NextLogSeq;
        foreach (DevLogSave save in body.Logs.Skip(Math.Max(0, body.Logs.Count - MaxLogEntries)))
        {
            _world.Add(_world.Create(), new EventLogEntry
            {
                LogHandle = save.LogHandle,
                DayIndex = save.DayIndex,
                Seq = save.Seq,
                Value = save.Value,
            });
            _logSeq = Math.Max(_logSeq, save.Seq);
        }

        _world.Set(_walletId, new Wallet { Gold = _gold });
        _world.Set(_clockId, new SimClock { Tick = _tick, EventSeq = _seq });

        // 新实例构造时产生的首帧事件不属于存档，读档后从干净队列开始。
        _events.Clear();
        return SaveError.None;
    }

    private SaveError ValidateSaveBody(DevSaveBody body, out string message)
    {
        message = string.Empty;
        for (int i = 0; i < body.Plots.Count; i++)
        {
            DevPlotSave plot = body.Plots[i];
            if (!_plotIdByCell.ContainsKey((plot.X, plot.Y))
                && _rules.Map.PlotSlotIndex(plot.X, plot.Y) < 0)
            {
                message = "存档地块 (" + plot.X + "," + plot.Y + ") 不在当前地图里。";
                return SaveError.IncompatibleContent;
            }

            if (plot.Crop is not null && !_content.Crops.TryGetHandle(plot.Crop.CropId, out _))
            {
                message = "存档作物 " + plot.Crop.CropId + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }

            if (plot.PlanEnabled && !_content.Crops.TryGetHandle(plot.PlanCropId, out _))
            {
                message = "存档种植计划作物 " + plot.PlanCropId + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }

            if (plot.PreferredWorkerIndex < -1 || plot.PreferredWorkerIndex >= body.Workers.Count)
            {
                message = "存档指定工人下标越界。";
                return SaveError.Malformed;
            }
        }

        foreach (DevLandSave land in body.Lands ?? new List<DevLandSave>())
        {
            if (!_content.LandParcels.TryGetHandle(land.Id, out _))
            {
                message = "存档土地 " + land.Id + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }
        }

        foreach (string placeId in body.Places ?? new List<string>())
        {
            if (!_content.Places.TryGetHandle(placeId, out _))
            {
                message = "存档场所 " + placeId + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }
        }

        foreach (DevInvestmentSave investment in body.Investments ?? new List<DevInvestmentSave>())
        {
            if (!_content.Investments.TryGetHandle(investment.Id, out _))
            {
                message = "存档投资 " + investment.Id + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }

            if (investment.Shares <= 0 || investment.LastPaidMonth < -1)
            {
                message = "存档投资 " + investment.Id + " 的份额或结清月份不合法。";
                return SaveError.Malformed;
            }
        }

        foreach (DevTourSave tour in body.Tours ?? new List<DevTourSave>())
        {
            if (!_content.Tours.TryGetHandle(tour.Id, out _))
            {
                message = "存档观光点 " + tour.Id + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }

            if ((tour.Phase != (int)TourPhase.Found && tour.Phase != (int)TourPhase.Finished)
                || tour.ExecNum < 0
                || tour.BestScore < 0
                || tour.LastExecMonth < -1)
            {
                message = "存档观光点 " + tour.Id + " 的阶段或计数不合法。";
                return SaveError.Malformed;
            }

            if (tour.Phase == (int)TourPhase.Finished && tour.ExecNum <= 0)
            {
                message = "存档观光点 " + tour.Id + " 已完成但执行次数为 0。";
                return SaveError.Malformed;
            }
        }

        foreach (DevContestSave contest in body.Contests ?? new List<DevContestSave>())
        {
            if (!_content.Contests.TryGetHandle(contest.Id, out _))
            {
                message = "存档评鉴 " + contest.Id + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }

            if (contest.Phase is < (int)ContestPhase.Hidden or > (int)ContestPhase.Judged
                || contest.LastMonthIndex < 0
                || contest.EnteredTick < 0
                || contest.Score < 0
                || contest.Quality < 0
                || contest.PrizeGold < 0
                || contest.Rank < 0
                || contest.RivalCount < 0)
            {
                message = "存档评鉴 " + contest.Id + " 的阶段或计分字段不合法。";
                return SaveError.Malformed;
            }

            if (contest.Phase == (int)ContestPhase.Judged && contest.Rank <= 0)
            {
                message = "存档评鉴 " + contest.Id + " 已评但名次为 0。";
                return SaveError.Malformed;
            }
        }

        foreach (DevStorySave story in body.Stories ?? new List<DevStorySave>())
        {
            if (!_content.Stories.TryGetHandle(story.Id, out int storyHandle))
            {
                message = "存档剧情 " + story.Id + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }

            int nodeCount = _content.Stories[storyHandle].Nodes.Count;
            if (story.NodeIndex < 0
                || story.NodeIndex > nodeCount
                || story.ChoiceIndex < -1
                || (story.Resolved && story.ChoiceIndex < 0))
            {
                message = "存档剧情 " + story.Id + " 的节点或选项下标不合法。";
                return SaveError.Malformed;
            }
        }

        if (body.Delivery is not null)
        {
            if (!_content.Customers.TryGetHandle(body.Delivery.CustomerId, out _))
            {
                message = "存档顾客 " + body.Delivery.CustomerId + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }

            if (body.Delivery.Phase is < (int)DeliveryPhase.None or > (int)DeliveryPhase.Expired
                || body.Delivery.DayIndex < -1
                || body.Delivery.Required < 0
                || body.Delivery.PaidGold < 0)
            {
                message = "存档顾客订单的阶段或数值不合法。";
                return SaveError.Malformed;
            }
        }

        for (int i = 0; i < body.Tiles.Count; i++)
        {
            if (body.Tiles[i].Kind is < 0 or > 3)
            {
                message = "存档地块类型 " + body.Tiles[i].Kind + " 不合法。";
                return SaveError.Malformed;
            }
        }

        for (int i = 0; i < body.Buildings.Count; i++)
        {
            if (!_content.Buildings.TryGetHandle(body.Buildings[i].BuildingId, out _))
            {
                message = "存档建筑 " + body.Buildings[i].BuildingId + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }
        }

        for (int i = 0; i < body.Animals.Count; i++)
        {
            if (!_content.Animals.TryGetHandle(body.Animals[i].AnimalId, out _))
            {
                message = "存档动物 " + body.Animals[i].AnimalId + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }
        }

        for (int i = 0; i < body.Barn.Count; i++)
        {
            if (!_content.Crops.TryGetHandle(body.Barn[i].CropId, out _))
            {
                message = "存档库存 " + body.Barn[i].CropId + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }
        }

        for (int i = 0; i < (body.Items?.Count ?? 0); i++)
        {
            DevItemSave item = body.Items![i];
            if (!_content.Items.TryGetHandle(item.Id, out _))
            {
                message = "存档道具 " + item.Id + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }

            if (item.Units <= 0)
            {
                message = "存档道具 " + item.Id + " 的持有数不合法。";
                return SaveError.Malformed;
            }
        }

        for (int i = 0; i < body.Jobs.Count; i++)
        {
            if (!_content.FactoryRecipes.TryGetHandle(body.Jobs[i].RecipeId, out _))
            {
                message = "存档配方 " + body.Jobs[i].RecipeId + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }
        }

        for (int i = 0; i < body.Workers.Count; i++)
        {
            DevWorkerSave worker = body.Workers[i];
            if (worker.PlotX.HasValue != worker.PlotY.HasValue)
            {
                message = "存档工人作业地块坐标不完整。";
                return SaveError.Malformed;
            }

            if (worker.PlotX.HasValue && !_plotIdByCell.ContainsKey((worker.PlotX.Value, worker.PlotY!.Value)))
            {
                message = "存档工人作业地块不在当前地图里。";
                return SaveError.IncompatibleContent;
            }
        }

        if (body.Weather is not null
            && !_content.Weathers.TryGetHandle(body.Weather.WeatherId, out _))
        {
            message = "存档天气 " + body.Weather.WeatherId + " 不在当前内容表里。";
            return SaveError.IncompatibleContent;
        }

        for (int i = 0; i < body.Visitors.Count; i++)
        {
            string goods = body.Visitors[i].GoodsCropId;
            if (!string.IsNullOrEmpty(goods) && !_content.Crops.TryGetHandle(goods, out _))
            {
                message = "存档游客商品 " + goods + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }
        }

        for (int i = 0; i < body.Requests.Count; i++)
        {
            DevRequestSave request = body.Requests[i];
            if (!_content.Requests.TryGetHandle(request.Id, out _))
            {
                message = "存档委托 " + request.Id + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }

            if (request.Phase is < (int)RequestPhase.Hidden or > (int)RequestPhase.Expired)
            {
                message = "存档委托 " + request.Id + " 的阶段不合法。";
                return SaveError.Malformed;
            }

            for (int r = 0; r < request.Requirements.Count; r++)
            {
                DevRequestRequirementSave requirement = request.Requirements[r];
                if (!_content.Crops.TryGetHandle(requirement.CropId, out _)
                    || requirement.Delivered < 0)
                {
                    message = "存档委托需求 " + requirement.CropId + " 不合法。";
                    return SaveError.IncompatibleContent;
                }
            }
        }

        for (int i = 0; i < body.Skills.Count; i++)
        {
            DevSkillSave skill = body.Skills[i];
            if (!_content.Skills.TryGetHandle(skill.Id, out _))
            {
                message = "存档技能 " + skill.Id + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }
        }

        foreach (string licenseId in body.Licenses ?? new List<string>())
        {
            if (!_content.Licenses.TryGetHandle(licenseId, out _))
            {
                message = "存档执照 " + licenseId + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }
        }

        foreach (string researchId in body.Research ?? new List<string>())
        {
            if (!_content.Research.TryGetHandle(researchId, out _))
            {
                message = "存档研究 " + researchId + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }
        }

        for (int i = 0; i < (body.Bibles?.Count ?? 0); i++)
        {
            DevBibleSave bible = body.Bibles![i];
            if (!_content.Bibles.TryGetHandle(bible.Id, out _))
            {
                message = "存档图鉴 " + bible.Id + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }

            if (bible.Count < 0)
            {
                message = "存档图鉴 " + bible.Id + " 的次数不合法。";
                return SaveError.Malformed;
            }
        }

        if (body.SkillShop is not null
            && (body.SkillShop.RefreshCount < 0 || body.SkillShop.NextRefreshTick < 0))
        {
            message = "存档技能商店状态不合法。";
            return SaveError.Malformed;
        }

        int slotCount = Math.Max(1, _content.SkillShop.SlotCount);
        var seenSlots = new HashSet<int>();
        for (int i = 0; i < body.SkillOffers.Count; i++)
        {
            DevSkillOfferSave offer = body.SkillOffers[i];
            if (offer.Slot < 0 || offer.Slot >= slotCount || !seenSlots.Add(offer.Slot))
            {
                message = "存档技能货架槽位不合法。";
                return SaveError.Malformed;
            }

            if (!string.IsNullOrEmpty(offer.SkillId)
                && !_content.Skills.TryGetHandle(offer.SkillId, out _))
            {
                message = "存档技能货架 " + offer.SkillId + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }
        }

        // 旧档没有 Logs 字段时按空列表处理；有日志时句柄必须能在模板表里找到。
        for (int i = 0; i < (body.Logs?.Count ?? 0); i++)
        {
            DevLogSave log = body.Logs![i];
            if (!_content.EventLogs.Contains(log.LogHandle))
            {
                message = "存档日志句柄 " + log.LogHandle + " 不在当前内容表里。";
                return SaveError.IncompatibleContent;
            }
            if (log.Seq <= 0 || log.DayIndex < 0)
            {
                message = "存档日志序号不合法。";
                return SaveError.Malformed;
            }
        }

        return SaveError.None;
    }

    private void DestroyAll<T>() where T : struct, IComponent
    {
        IReadOnlyList<EntityId> entities = _world.EntitiesWith<T>();
        for (int i = 0; i < entities.Count; i++)
        {
            _world.Destroy(entities[i].Value);
        }
    }

    private static GridPoint[] ToPath(List<DevCellSave> cells)
    {
        var path = new GridPoint[cells.Count];
        for (int i = 0; i < cells.Count; i++)
        {
            path[i] = new GridPoint(cells[i].X, cells[i].Y);
        }

        return path;
    }

    private string CropIdOf(int handle) =>
        _content.Crops.Contains(handle) ? _content.Crops[handle].Id : "unknown";

    private string WeatherIdOf(int handle) =>
        _content.Weathers.Contains(handle) ? _content.Weathers[handle].Id : string.Empty;

    public Snapshot CaptureSnapshot() => new(_tick, 0, _world.EntityCount, string.Empty);

    private void BuildWorld(long gold)
    {
        _gold = gold;

        _walletId = _world.Create();
        _world.Add(_walletId, new Wallet { Gold = gold });
        _clockId = _world.Create();
        _world.Add(_clockId, new SimClock { Tick = _tick, EventSeq = 0 });

        // 只有 Initial 槽位开局就是耕地；Purchase 槽位在 BuyLand 成功时才创建 Soil。
        foreach (PlotSlotDef slot in _content.Map.Plots)
        {
            if (slot.Unlock == PlotUnlock.Initial)
            {
                CreatePlotAt(slot.X, slot.Y, largeBlockPercent: 0);
            }
        }

        BuildLandStates();
        BuildProgressStates();

        foreach (GridPoint road in _content.Map.InitialRoads)
        {
            AddTile(road.X, road.Y, TileKind.Road, blocked: false);
        }

        foreach (MapBlockDef block in _content.Map.Blocks)
        {
            for (int y = block.Y; y < block.Y + block.Height; y++)
            {
                for (int x = block.X; x < block.X + block.Width; x++)
                {
                    AddTile(x, y, TileKind.Water, blocked: true);
                }
            }
        }

        BuildBuildings();
        BuildAnimals();
        BuildInventory();
        BuildWorkers();
        BuildVisitors();
        BuildWeather();
        InitializeSkillShop();
        BuildBibles();
        BuildGatherNodes();

        if (_content.IsStress)
        {
            PlantStressCrops();
        }
        else
        {
            // 开局预种 8 株，保证第一帧就有作物可见。
            for (int i = 0; i < 8; i++)
            {
                int plotId = _plotIds[(i + 1) * 7 % _plotIds.Count];
                if (_world.Has<Crop>(new EntityId(plotId)))
                {
                    continue;
                }

                int cropHandle = i % 4;
                _world.Add(plotId, new Crop
                {
                    CropHandle = cropHandle,
                    PlantedTick = _tick,
                    Stage = i % 3,
                    StageProgress = 0,
                    Mature = false,
                    Harvests = 0,
                    Water = 50,
                    WateredFromTick = _tick,
                    WateredUntilTick = _tick + StageTicks,
                    BonusPrice = 0,
                    BonusQuantity = 0,
                });
                AppendLog(LogTrigger.CropPlanted, 1);
            }

            // 再补两株成熟作物，首帧就能看到收获态。
            for (int i = 0; i < 2; i++)
            {
                int plotId = _plotIds[(i + 3) * 11 % _plotIds.Count];
                if (_world.Has<Crop>(new EntityId(plotId)))
                {
                    continue;
                }

                _world.Add(plotId, new Crop
                {
                    CropHandle = (i + 2) % 4,
                    PlantedTick = _tick,
                    Stage = 3,
                    StageProgress = RuleUnits.ProgressPerTick,
                    Mature = true,
                    Harvests = 0,
                    Water = 70,
                    WateredFromTick = _tick,
                    WateredUntilTick = _tick + StageTicks,
                    BonusPrice = 0,
                    BonusQuantity = 0,
                });
                AppendLog(LogTrigger.CropPlanted, 1);
            }
        }
    }

    /// <summary>压测档：64 块地全部种上，四种作物按行轮换，最后一排为成熟态。</summary>
    private void PlantStressCrops()
    {
        for (int i = 0; i < _plotIds.Count; i++)
        {
            int plotId = _plotIds[i];
            bool mature = i % 8 == 7;
            _world.Add(plotId, new Crop
            {
                CropHandle = i % 4,
                PlantedTick = _tick,
                Stage = mature ? 3 : i % 3,
                StageProgress = mature ? RuleUnits.ProgressPerTick : 0,
                Mature = mature,
                Harvests = 0,
                Water = 50,
                WateredFromTick = _tick,
                WateredUntilTick = _tick + StageTicks,
                BonusPrice = 0,
                BonusQuantity = 0,
            });
            AppendLog(LogTrigger.CropPlanted, 1);
        }
    }

    /// <summary>创建一块可耕地并登记到 id / 格坐标索引；初始地与买地共用。</summary>
    private EntityId CreatePlotAt(int x, int y, int largeBlockPercent)
    {
        int id = _world.Create();
        _world.Add(id, new Soil
        {
            Fallowed = false,
            FertilityBp = _content.Tuning.Land.FertilityBp,
            LargeBlockPercent = largeBlockPercent,
            TilledTick = 0,
        });
        _world.Add(id, new GridPosition { X = x, Y = y });
        _plotIds.Add(id);
        _plotIdByCell[(x, y)] = id;
        return new EntityId(id);
    }

    /// <summary>每块待售土地一个 LandParcelState；有山石的土地再挂一个 ObstacleState。</summary>
    private void BuildLandStates()
    {
        _landStateIds.Clear();
        _obstacleStateIds.Clear();
        for (int handle = 0; handle < _content.LandParcels.Count; handle++)
        {
            LandParcelDef definition = _content.LandParcels[handle];
            int state = _world.Create();
            _world.Add(state, new LandParcelState { LandHandle = handle, Purchased = false });
            _landStateIds[handle] = state;

            if (definition.Obstacle)
            {
                int obstacle = _world.Create();
                _world.Add(obstacle, new ObstacleState { LandHandle = handle, Cleared = false });
                _obstacleStateIds[handle] = obstacle;
            }
        }
    }

    /// <summary>
    /// 每张执照 / 每项研究一个状态实体。执照按内容表的默认解锁标记初始化，
    /// 研究一律从「未完成」开始；读档时先重建再覆盖。
    /// </summary>
    private void BuildProgressStates()
    {
        _licenseStateIds.Clear();
        _researchStateIds.Clear();
        _placeStateIds.Clear();
        _investmentStateIds.Clear();
        _tourStateIds.Clear();
        _contestStateIds.Clear();
        // 剧情没有「未上架」状态实体：存在即已上架，读档时按 DevStorySave 重建。
        _storyStateIds.Clear();
        for (int handle = 0; handle < _content.Licenses.Count; handle++)
        {
            int entity = _world.Create();
            _world.Add(entity, new LicenseState
            {
                LicenseHandle = handle,
                Unlocked = _content.Licenses[handle].UnlockedByDefault,
            });
            _licenseStateIds[handle] = entity;
        }

        for (int handle = 0; handle < _content.Research.Count; handle++)
        {
            int entity = _world.Create();
            _world.Add(entity, new ResearchState
            {
                ResearchHandle = handle,
                Unlocked = false,
            });
            _researchStateIds[handle] = entity;
        }

        for (int handle = 0; handle < _content.Places.Count; handle++)
        {
            int entity = _world.Create();
            _world.Add(entity, new PlaceState
            {
                PlaceHandle = handle,
                Phase = PlacePhase.Unopened,
            });
            _placeStateIds[handle] = entity;
        }

        for (int handle = 0; handle < _content.Investments.Count; handle++)
        {
            int entity = _world.Create();
            _world.Add(entity, new InvestmentState
            {
                InvestmentHandle = handle,
                Invested = false,
                ExecCount = 0,
                LastPaidMonth = -1,
            });
            _investmentStateIds[handle] = entity;
        }

        for (int handle = 0; handle < _content.Tours.Count; handle++)
        {
            int entity = _world.Create();
            _world.Add(entity, new TourState
            {
                TourHandle = handle,
                Phase = TourPhase.Unfound,
                ExecNum = 0,
                BestScore = 0,
                LastExecMonth = -1,
            });
            _tourStateIds[handle] = entity;
        }

        // 新档本月赛事全部开放；读档时由 DevContestSave 覆盖本月进度。
        int monthIndex = (int)_calendar.MonthIndex(_tick);
        for (int handle = 0; handle < _content.Contests.Count; handle++)
        {
            int entity = _world.Create();
            _world.Add(entity, new ContestState
            {
                ContestHandle = handle,
                Phase = ContestPhase.Open,
                LastMonthIndex = monthIndex,
                EnteredTick = 0,
                Score = 0,
                Quality = 0,
                PrizeGold = 0,
                Rank = 0,
                RivalCount = 0,
                Won = false,
            });
            _contestStateIds[handle] = entity;
        }
    }

    private bool IsLandPurchased(int handle) =>
        _landStateIds.TryGetValue(handle, out int entity)
        && _world.TryGet(new EntityId(entity), out LandParcelState state)
        && state.Purchased;

    private bool IsObstacleCleared(int handle) =>
        _obstacleStateIds.TryGetValue(handle, out int entity)
        && _world.TryGet(new EntityId(entity), out ObstacleState state)
        && state.Cleared;

    private void SetLandPurchased(int handle)
    {
        if (_landStateIds.TryGetValue(handle, out int entity))
        {
            _world.Set(entity, new LandParcelState { LandHandle = handle, Purchased = true });
        }
    }

    private void SetObstacleCleared(int handle)
    {
        if (_obstacleStateIds.TryGetValue(handle, out int entity))
        {
            _world.Set(entity, new ObstacleState { LandHandle = handle, Cleared = true });
        }
    }

    private void AddTile(int x, int y, TileKind kind, bool blocked)
    {
        int id = _world.Create();
        _world.Add(id, new Tile { Kind = kind, Blocked = blocked });
        _world.Add(id, new GridPosition { X = x, Y = y });
    }

    private void BuildBuildings()
    {
        // 右侧三排：x 是占地左上角，y 是占地顶行；具体占地见 DevContent.BuildBuildings。
        (string Id, int X, int Y)[] layout = _content.IsStress
            ? StressBuildingLayout
            : new[]
            {
                ("house_a", 11, 1),
                ("house_b", 16, 1),
                ("granary", 24, 1),
                ("coop", 11, 10),
                ("barn", 15, 10),
                ("shop", 22, 10),
                ("warehouse", 11, 19),
                ("workshop", 16, 19),
            };

        foreach ((string id, int x, int y) in layout)
        {
            if (!_content.Buildings.TryGetHandle(id, out int handle))
            {
                continue;
            }

            int entity = _world.Create();
            _world.Add(entity, new Building { BuildingHandle = handle });
            _world.Add(entity, new GridPosition { X = x, Y = y });
        }

        // 加工作业不再在开局自动循环：由建筑面板的「开工」通过 StartFactoryJob 创建，
        // 这样进度条、原料扣除与完工事件都能从一条真实命令链观察。
    }

    private void BuildAnimals()
    {
        // 普通档畜栏在左下草地 x=1..5 / y=22..26，围栏由表现层按动物包围盒绘制。
        // 压测档 20 只动物全部放在顶部 3 行，验证动物节点的池化规模。
        (string Id, int X, int Y)[] layout = _content.IsStress
            ? StressAnimalLayout
            : new[]
            {
                ("chicken", 2, 23),
                ("chicken", 3, 23),
                ("chicken", 4, 23),
                ("cow", 2, 25),
                ("cow", 4, 25),
            };

        foreach ((string id, int x, int y) in layout)
        {
            if (!_content.Animals.TryGet(id, out AnimalDef def, out int handle))
            {
                continue;
            }

            int entity = _world.Create();
            _world.Add(entity, new Animal
            {
                AnimalHandle = handle,
                // 开局只给一次产出额度：约 600 tick 后动物进入饥饿态，面板与喂食命令可观察。
                FeedCycles = 1,
                MatureTick = _tick,
                NextProduceTick = _tick + def.ProduceTicks,
            });
            _world.Add(entity, new GridPosition { X = x, Y = y });
        }
    }

    /// <summary>每条图鉴内容一个实体，键 = 内容表句柄；新档全部未发现。</summary>
    private void BuildBibles()
    {
        _bibleIds.Clear();
        for (int handle = 0; handle < _content.Bibles.Count; handle++)
        {
            int entity = _world.Create();
            _world.Add(entity, new BibleEntry
            {
                BibleHandle = handle,
                Discovered = false,
                Count = 0,
            });
            _bibleIds.Add(entity);
        }
    }

    /// <summary>每个采集点内容一条实体，键 = 内容表句柄；开局按 MaxUnits 满次数。</summary>
    private void BuildGatherNodes()
    {
        for (int handle = 0; handle < _content.GatheringNodes.Count; handle++)
        {
            GatheringNodeDef definition = _content.GatheringNodes[handle];
            int entity = _world.Create();
            _world.Add(entity, new GatherNode
            {
                NodeHandle = handle,
                Remaining = Math.Max(0, definition.MaxUnits),
                RegrowTick = 0,
            });
        }
    }

    private void BuildInventory()
    {
        if (_content.EmptyLists)
        {
            return;
        }

        // 鸡蛋给 2 级品质：评鉴的品质加成与「高品质优先」取货在 smoke 里可观察；
        // 其余摞保持 0 级，避免影响组合/加工的品质透传断言。
        (string Id, int Units, int Quality)[] stock =
        {
            ("carrot", 12, 0),
            ("corn", 8, 0),
            ("pumpkin", 3, 0),
            ("tomato", 6, 0),
            ("egg", 4, 2),
            ("milk", 2, 0),
            ("flour", 1, 0),
        };

        foreach ((string id, int units, int quality) in stock)
        {
            if (!_content.Crops.TryGetHandle(id, out int cropHandle))
            {
                continue;
            }

            int entity = _world.Create();
            _world.Add(entity, new BarnSlot
            {
                CropHandle = cropHandle,
                Units = units,
                Quality = quality,
                PriceBonus = 0,
            });
            _barn[id] = units;
            _barnSlotIds[id] = entity;
        }

        // 道具库存：每条 ItemDef 按 Have 建 ItemStack 实体；Have == 0 的条目不建空摞。
        _itemUnits.Clear();
        _itemStackIds.Clear();
        for (int handle = 0; handle < _content.Items.Count; handle++)
        {
            ItemDef item = _content.Items[handle];
            if (item.Have <= 0)
            {
                continue;
            }

            int entity = _world.Create();
            _world.Add(entity, new ItemStack { ItemHandle = handle, Units = item.Have });
            _itemUnits[handle] = item.Have;
            _itemStackIds[handle] = entity;
        }
    }

    /// <summary>
    /// dev 工人的巡逻路线：只走农田四周的道路/草地，不穿建筑、不进水池、不踩畜栏。
    /// 新雇工人按当前人数轮换路线，出生点仍取 <see cref="MapDef.WorkerSpawn"/>。
    /// </summary>
    private static readonly GridPoint[][] WorkerPaths =
    {
        new[] { new GridPoint(1, 5), new GridPoint(10, 5), new GridPoint(10, 14), new GridPoint(1, 14), new GridPoint(1, 5) },
        new[] { new GridPoint(1, 4), new GridPoint(10, 4), new GridPoint(10, 15), new GridPoint(1, 15), new GridPoint(1, 4) },
        new[] { new GridPoint(0, 5), new GridPoint(10, 5), new GridPoint(10, 14), new GridPoint(0, 14), new GridPoint(0, 5) },
    };

    private void BuildWorkers()
    {
        _workers.Clear();
        IReadOnlyList<string> starters = _content.NewGame.Workers;
        for (int i = 0; i < starters.Count; i++)
        {
            if (!_content.Workers.TryGet(starters[i], out WorkerDef def, out int handle))
            {
                continue;
            }

            SpawnWorker(def, handle, initial: true, pathIndex: i);
        }
    }

    /// <summary>按模板创建工人实体与 dev 巡逻 agent；开局工人沿用各自路线起点，新雇工人落在出生点。</summary>
    private EntityId SpawnWorker(WorkerDef def, int handle, bool initial, int pathIndex = -1)
    {
        GridPoint[] path = _content.IsStress
            ? StressWorkerPath
            : WorkerPaths[(pathIndex >= 0 ? pathIndex : _workers.Count) % WorkerPaths.Length];
        GridPoint start = initial ? path[0] : _content.Map.WorkerSpawn;
        int staminaMax = def.Stamina > 0 ? def.Stamina : 100;

        int entity = _world.Create();
        _world.Add(entity, new Worker
        {
            WorkerHandle = handle,
            Power = def.Power,
            Brain = def.Brain,
            Satisfaction = 80,
            Stamina = staminaMax,
            StaminaMax = staminaMax,
            Activity = WorkerActivity.Idle,
            Plot = EntityId.None,
            Task = WorkKind.None,
            GridX = start.X,
            GridY = start.Y,
            LastLunchDay = -1,
            LunchHandle = -1,
            EquipmentHandle = -1,
        });

        _workers.Add(new WorkerAgent
        {
            Entity = new EntityId(entity),
            Path = path,
            PathIndex = 0,
            Phase = "move",
            NextMoveTick = (int)_tick + 20 + _workers.Count * 5,
            LastCell = start,
        });

        return new EntityId(entity);
    }

    private void BuildVisitors()
    {
        SpawnVisitor(27, 28, 3);
        SpawnVisitor(26, 28, 4);
    }

    private void SpawnVisitor(int x, int y, int index)
    {
        int entity = _world.Create();
        long leaveTick = _tick + 720 + index * 120;
        _world.Add(entity, new Visitor
        {
            VisitorIndex = index,
            ArrivedTick = _tick,
            LeaveTick = leaveTick,
            SpentGold = 0,
            GoodsCropHandle = -1,
            GoodsUnits = 0,
            GridX = x,
            GridY = y,
            QueueIndex = 0,
            Satisfaction = 75,
        });
        _world.Add(entity, new GridPosition { X = x, Y = y });

        _visitors.Add(new VisitorAgent
        {
            Entity = new EntityId(entity),
            // 入口 → 右侧主路 → 农田顶/底道路 → 回入口；全程道路/草地。
            Path = new[]
            {
                new GridPoint(27, 28), new GridPoint(27, 27), new GridPoint(10, 27),
                new GridPoint(10, 5), new GridPoint(1, 5), new GridPoint(1, 14),
                new GridPoint(10, 14), new GridPoint(10, 27), new GridPoint(27, 27),
                new GridPoint(27, 28),
            },
            PathIndex = 0,
            NextMoveTick = (int)_tick + 30,
            LeaveTick = leaveTick,
            Index = index,
        });

        Emit(new VisitorArrived(_tick, ++_seq, new EntityId(entity), index, 75));
    }

    private void BuildWeather()
    {
        int entity = _world.Create();
        _weatherId = entity;
        ApplyWeatherForTick(force: true);
    }

    private void ApplyWeatherForTick(bool force)
    {
        int hour = _calendar.HourOfDay(_tick);
        IReadOnlyList<string> hourly = _content.Calendar.HourlyWeather;
        string id = hourly.Count == 0 ? "sunny" : hourly[hour % hourly.Count];
        if (!_content.Weathers.TryGetHandle(id, out int handle))
        {
            return;
        }

        if (!force && handle == _weatherHandle)
        {
            return;
        }

        int previous = _weatherHandle;
        _weatherHandle = handle;
        _world.Set(_weatherId, new WeatherState
        {
            LastWeekIndex = _calendar.WeekIndex(_tick),
            WeatherHandle = handle,
            DisasterHandle = -1,
            LastDisasterWeek = -1,
            LastDisasterKills = 0,
        });

        if (!force)
        {
            Emit(new WeatherChanged(_tick, ++_seq, handle, previous));
        }
    }

    private void StepOne()
    {
        _tick++;
        _world.Set(_clockId, new SimClock { Tick = _tick, EventSeq = _seq });

        if (_tick % Calendar.TicksPerDay == 0)
        {
            SetGold(_gold + 10);
            Emit(new DayStarted(_tick, ++_seq, _calendar.DayIndex(_tick)));
            AdvanceDelivery();
        }

        if (_tick % Calendar.TicksPerHour == 0)
        {
            ApplyWeatherForTick(force: false);
        }

        GrowCrops();
        AdvanceWorkers();
        AdvanceVisitors();
        ProduceAnimals();
        RegrowGatherNodes();
        AdvanceFactory();
        CompleteBuildingSites();
        ExpireRequests();
        AdvanceSkillShop();

        if (_tick % Calendar.TicksPerMonth == 0)
        {
            RefreshRequestAvailability();
            AdvanceContests();
            ActivateDueStories(announce: true);
        }
    }

    /// <summary>已接委托超过截止 tick 时置为过期并移除出「已接」集合（dev 用阶段表达）。</summary>
    private void ExpireRequests()
    {
        for (int i = 0; i < _requests.Count; i++)
        {
            RequestRuntime runtime = _requests[i];
            if (runtime.Phase == RequestPhase.Accepted && _tick >= runtime.DeadlineTick)
            {
                runtime.Phase = RequestPhase.Expired;
                Emit(new RequestExpired(_tick, ++_seq, i));
            }
        }
    }

    /// <summary>到上架月份的隐藏委托转为可接；只服务 dev 的 AvailableMonth 口径。</summary>
    private void RefreshRequestAvailability()
    {
        long monthIndex = _calendar.MonthIndex(_tick);
        for (int i = 0; i < _content.Requests.Count; i++)
        {
            RequestDef def = _content.Requests[i];
            RequestRuntime runtime = _requests[i];
            if (runtime.Phase == RequestPhase.Hidden
                && def.AvailableMonth > 0
                && monthIndex >= def.AvailableMonth)
            {
                runtime.Phase = RequestPhase.Available;
                Emit(new RequestAppeared(_tick, ++_seq, i));
            }
        }
    }

    private void GrowCrops()
    {
        IReadOnlyList<EntityId> crops = _world.EntitiesWith<Crop>();
        for (int i = 0; i < crops.Count; i++)
        {
            EntityId plot = crops[i];
            _world.TryGet(plot, out Crop crop);
            if (crop.Mature)
            {
                continue;
            }

            crop.StageProgress += ProgressPerTick;
            if (crop.StageProgress < RuleUnits.ProgressPerTick)
            {
                _world.Set(plot, crop);
                continue;
            }

            crop.StageProgress = 0;
            int stageCount = _content.Crops[crop.CropHandle].StageCount;
            if (crop.Stage + 1 >= stageCount)
            {
                crop.Stage = stageCount - 1;
                crop.Mature = true;
                _world.Set(plot, crop);
                Emit(new CropMatured(_tick, ++_seq, plot, crop.CropHandle));
                AppendLog(LogTrigger.CropMatured, 1);
            }
            else
            {
                crop.Stage++;
                _world.Set(plot, crop);
                Emit(new CropStageAdvanced(_tick, ++_seq, plot, crop.CropHandle, crop.Stage));
            }
        }
    }

    private void AdvanceWorkers()
    {
        bool lunchHour = _calendar.HourOfDay(_tick) is 12 or 13;
        for (int i = 0; i < _workers.Count; i++)
        {
            WorkerAgent agent = _workers[i];
            if (!_world.TryGet(agent.Entity, out Worker worker))
            {
                continue;
            }

            // 机器人不占住房、不领薪、不吃午饭；模板缺失时按普通工人处理。
            bool isRobot = _content.Workers.Contains(worker.WorkerHandle)
                && _content.Workers[worker.WorkerHandle].IsRobot;

            agent.TicksInPhase++;
            if (worker.Activity == WorkerActivity.Idle)
            {
                worker.Activity = WorkerActivity.Moving;
                _world.Set(agent.Entity, worker);
                continue;
            }

            if (agent.Phase == "resting")
            {
                if (agent.TicksInPhase >= 90)
                {
                    agent.Phase = "move";
                    agent.TicksInPhase = 0;
                    worker.Activity = WorkerActivity.Moving;
                    _world.Set(agent.Entity, worker);
                }

                continue;
            }

            if (agent.Phase == "working")
            {
                if (agent.TicksInPhase >= 60)
                {
                    WorkKind finished = worker.Task == WorkKind.None ? WorkKind.Grow : worker.Task;
                    agent.Phase = "move";
                    agent.TicksInPhase = 0;
                    worker.Activity = WorkerActivity.Moving;
                    worker.Task = WorkKind.None;
                    EntityId finishedPlot = worker.Plot;
                    worker.Plot = EntityId.None;
                    _world.Set(agent.Entity, worker);
                    Emit(new WorkerTaskCompleted(_tick, ++_seq, agent.Entity, finishedPlot, finished));
                }

                continue;
            }

            if (!isRobot && lunchHour && agent.LunchDay != _calendar.DayIndex(_tick))
            {
                agent.Phase = "resting";
                agent.TicksInPhase = 0;
                agent.LunchDay = (int)_calendar.DayIndex(_tick);
                worker.Activity = WorkerActivity.Resting;
                _world.Set(agent.Entity, worker);
                Emit(new WorkerAteLunch(_tick, ++_seq, agent.Entity, 0, 20, 1, 1, 5));
                continue;
            }

            // 种植计划：工人找活时优先执行启用的计划；指定了 PreferredWorker 的地块只由该工人播种。
            if (TrySowPlannedPlot(agent, worker))
            {
                continue;
            }

            if (_tick < agent.NextMoveTick)
            {
                continue;
            }

            agent.NextMoveTick = (int)_tick + 15;
            agent.PathIndex = (agent.PathIndex + 1) % agent.Path.Length;
            GridPoint cell = agent.Path[agent.PathIndex];
            worker.GridX = cell.X;
            worker.GridY = cell.Y;
            worker.Activity = WorkerActivity.Moving;
            _world.Set(agent.Entity, worker);
            agent.LastCell = cell;

            // 走到耕地旁边就停下来干一会儿，视图层能看到 Working/Resting 两种状态。
            if (cell.Y >= 5 && cell.Y <= 14 && cell.X <= 10)
            {
                agent.Phase = "working";
                agent.TicksInPhase = 0;
                worker.Activity = WorkerActivity.Working;
                worker.Task = WorkKind.Grow;
                worker.Plot = _plotIds.Count > 0 ? new EntityId(_plotIds[i % _plotIds.Count]) : EntityId.None;
                _world.Set(agent.Entity, worker);
                Emit(new WorkerTaskStarted(_tick, ++_seq, agent.Entity, worker.Plot, WorkKind.Grow));
            }
        }
    }

    /// <summary>
    /// dev 工人按种植计划播种：只挑「计划启用、空地、未撂荒、指定工人匹配、季节允许、金币够」的地块。
    /// 是否可种仍走 <see cref="Rules.ICropRules.CanPlant"/>，种下后按作物表扣种子费并发 CropPlanted(ByWorker)。
    /// </summary>
    private bool TrySowPlannedPlot(WorkerAgent agent, Worker worker)
    {
        for (int i = 0; i < _plotIds.Count; i++)
        {
            var plot = new EntityId(_plotIds[i]);
            if (!_world.TryGet(plot, out PlotPlan plan)
                || !plan.Enabled
                || plan.CropHandle < 0
                || !_content.Crops.Contains(plan.CropHandle))
            {
                continue;
            }

            if (!plan.PreferredWorker.IsNone && plan.PreferredWorker != agent.Entity)
            {
                continue;
            }

            if (!_rules.Crops.CanPlant(plot, plan.CropHandle))
            {
                continue;
            }

            CropDef def = _content.Crops[plan.CropHandle];
            if (_gold < def.SeedCost)
            {
                continue;
            }

            SetGold(_gold - def.SeedCost);
            _world.Add(plot, new Crop
            {
                CropHandle = plan.CropHandle,
                PlantedTick = _tick,
                Stage = 0,
                StageProgress = 0,
                Mature = false,
                Harvests = 0,
                Water = _content.Constants.InitialWater,
                WateredFromTick = _tick,
                WateredUntilTick = _tick + _content.Constants.WaterWindowTicks,
                BonusPrice = 0,
                BonusQuantity = 0,
            });
            Emit(new CropPlanted(_tick, ++_seq, plot, plan.CropHandle, true));
            AppendLog(LogTrigger.CropPlanted, 1);

            worker.Activity = WorkerActivity.Working;
            worker.Plot = plot;
            worker.Task = WorkKind.Sow;
            _world.Set(agent.Entity, worker);
            agent.Phase = "working";
            agent.TicksInPhase = 0;
            Emit(new WorkerTaskStarted(_tick, ++_seq, agent.Entity, plot, WorkKind.Sow));
            return true;
        }

        return false;
    }

    private void AdvanceVisitors()
    {
        for (int i = _visitors.Count - 1; i >= 0; i--)
        {
            VisitorAgent agent = _visitors[i];
            if (!_world.TryGet(agent.Entity, out Visitor visitor))
            {
                _visitors.RemoveAt(i);
                continue;
            }

            if (_tick >= agent.LeaveTick)
            {
                Emit(new VisitorDeparted(_tick, ++_seq, agent.Entity, visitor.SpentGold));
                _world.Destroy(agent.Entity.Value);
                _visitors.RemoveAt(i);
                continue;
            }

            if (_tick < agent.NextMoveTick)
            {
                continue;
            }

            agent.NextMoveTick = (int)_tick + 24;
            agent.PathIndex = (agent.PathIndex + 1) % agent.Path.Length;
            GridPoint cell = agent.Path[agent.PathIndex];
            visitor.GridX = cell.X;
            visitor.GridY = cell.Y;
            _world.Set(agent.Entity, visitor);
            _world.Set(agent.Entity, new GridPosition { X = cell.X, Y = cell.Y });
        }

        if (_visitors.Count == 0 && _tick >= _nextVisitorSpawnTick)
        {
            _nextVisitorSpawnTick = _tick + 240;
            SpawnVisitor(27, 28, _nextVisitorIndex++);
        }
    }

    private void ProduceAnimals()
    {
        IReadOnlyList<EntityId> animals = _world.EntitiesWith<Animal>();
        for (int i = 0; i < animals.Count; i++)
        {
            EntityId entity = animals[i];
            _world.TryGet(entity, out Animal animal);
            if (_tick < animal.NextProduceTick)
            {
                continue;
            }

            if (!_content.Animals.Contains(animal.AnimalHandle))
            {
                continue;
            }

            AnimalDef def = _content.Animals[animal.AnimalHandle];
            if (animal.FeedCycles <= 0)
            {
                // 饥饿：不产出，把计时往后推，喂食后再重新进入产出周期。
                animal.NextProduceTick = _tick + Math.Max(1, def.ProduceTicks);
                _world.Set(entity, animal);
                continue;
            }

            if (!_content.Crops.TryGetHandle(def.Product, out int productHandle))
            {
                continue;
            }

            AddToBarn(def.Product, def.YieldUnits);
            animal.FeedCycles--;
            animal.NextProduceTick = _tick + Math.Max(1, def.ProduceTicks);
            _world.Set(entity, animal);
            Emit(new AnimalProduced(_tick, ++_seq, animal.AnimalHandle, productHandle, def.YieldUnits, 0));
            // 一次产出事件登记一次，不按 YieldUnits 乘数量。
            RegisterBibleFor("product", def.Product);
        }
    }

    private void AdvanceFactory()
    {
        for (int i = 0; i < _jobs.Count; i++)
        {
            EntityId jobEntity = _jobs[i];
            if (!_world.TryGet(jobEntity, out FactoryJob job) || job.Done || _tick < job.EndTick)
            {
                continue;
            }

            if (!_content.FactoryRecipes.Contains(job.RecipeHandle))
            {
                continue;
            }

            FactoryRecipeDef recipe = _content.FactoryRecipes[job.RecipeHandle];
            if (_content.Crops.TryGetHandle(recipe.OutputCrop, out int outputHandle))
            {
                AddToBarn(recipe.OutputCrop, recipe.OutputUnits);
                Emit(new FactoryJobCompleted(_tick, ++_seq, jobEntity, job.RecipeHandle, outputHandle, recipe.OutputUnits, job.Quality));
                AppendLog(LogTrigger.FactoryJobCompleted, recipe.OutputUnits);
                RegisterBibleFor("product", recipe.OutputCrop);
            }

            job.Done = true;
            _world.Set(jobEntity, job);
        }
    }

    /// <summary>采空的采集点到 RegrowTick 后补满；0 表示永不再生。</summary>
    private void RegrowGatherNodes()
    {
        IReadOnlyList<EntityId> nodes = _world.EntitiesWith<GatherNode>();
        for (int i = 0; i < nodes.Count; i++)
        {
            EntityId entity = nodes[i];
            GatherNode node = _world.Get<GatherNode>(entity);
            if (node.Remaining > 0 || node.RegrowTick <= 0 || _tick < node.RegrowTick)
            {
                continue;
            }

            if (!_content.GatheringNodes.Contains(node.NodeHandle))
            {
                continue;
            }

            node.Remaining = Math.Max(0, _content.GatheringNodes[node.NodeHandle].MaxUnits);
            node.RegrowTick = 0;
            _world.Set(entity, node);
        }
    }

    private bool IsSeasonOpen(GatheringNodeDef definition) =>
        definition.Seasons.Count == 0 || definition.Seasons.Contains(Date.SeasonIndex);

    private CommandResult ValidateGather(Gather gather)
    {
        if (!_content.GatheringNodes.TryGet(gather.NodeId, out GatheringNodeDef definition, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (!string.IsNullOrEmpty(definition.Crop)
            && !_content.Crops.TryGetHandle(definition.Crop, out _))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (!IsSeasonOpen(definition))
        {
            return CommandResult.Fail(CommandError.SeasonClosed);
        }

        if (!_world.TryFind<GatherNode>(handle, out EntityId node)
            || _world.Get<GatherNode>(node).Remaining <= 0)
        {
            return CommandResult.Fail(CommandError.NodeNotReady);
        }

        return CommandResult.Ok(
            definition.GatherGold,
            node,
            string.IsNullOrEmpty(definition.Crop) ? 0 : 1);
    }

    /// <summary>采一次：扣次数、产物入仓、加金币；采空后按内容表排再生。</summary>
    private CommandResult GatherNow(Gather gather)
    {
        _content.GatheringNodes.TryGet(gather.NodeId, out GatheringNodeDef definition, out int handle);
        _world.TryFind<GatherNode>(handle, out EntityId entity);
        GatherNode node = _world.Get<GatherNode>(entity);

        int cropHandle = -1;
        int units = 0;
        if (!string.IsNullOrEmpty(definition.Crop)
            && _content.Crops.TryGetHandle(definition.Crop, out cropHandle))
        {
            units = _content.Tuning.Gather.UnitsPerGather;
            AddToBarn(definition.Crop, units);
        }

        node.Remaining--;
        if (node.Remaining <= 0)
        {
            node.RegrowTick = definition.RegrowTicks > 0 ? _tick + definition.RegrowTicks : 0;
        }

        _world.Set(entity, node);
        SetGold(_gold + definition.GatherGold);
        Emit(new Gathered(_tick, ++_seq, handle, cropHandle, units, definition.GatherGold));
        AppendLog(LogTrigger.Gathered, units);
        return CommandResult.Ok(definition.GatherGold, entity, units);
    }

    private CommandResult ValidateBuyVehicle(BuyVehicle buy)
    {
        if (!_content.Vehicles.TryGet(buy.VehicleId, out VehicleDef definition, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        foreach (EntityId entity in _world.EntitiesWith<Vehicle>())
        {
            if (_world.Get<Vehicle>(entity).VehicleHandle == handle)
            {
                return CommandResult.Fail(CommandError.AlreadyOwned);
            }
        }

        if (!TryFindGarageCell(out _))
        {
            return CommandResult.Fail(CommandError.CellOccupied);
        }

        return _gold < definition.BuyCost
            ? CommandResult.Fail(CommandError.InsufficientGold, definition.BuyCost - _gold)
            : CommandResult.Ok(-definition.BuyCost);
    }

    private CommandResult BuyVehicleNow(BuyVehicle buy)
    {
        _content.Vehicles.TryGet(buy.VehicleId, out VehicleDef definition, out int handle);
        if (!TryFindGarageCell(out GridPoint cell))
        {
            return CommandResult.Fail(CommandError.CellOccupied);
        }

        int entity = _world.Create();
        _world.Add(entity, new Vehicle
        {
            VehicleHandle = handle,
            Level = 1,
            Phase = VehiclePhase.Idle,
            GridX = cell.X,
            GridY = cell.Y,
            HomeX = cell.X,
            HomeY = cell.Y,
            TargetX = cell.X,
            TargetY = cell.Y,
            CargoCropHandle = -1,
            CargoUnits = 0,
            CargoQuality = 0,
            CargoPriceBonus = 0,
            MoveCreditBp = 0,
        });

        SetGold(_gold - definition.BuyCost);
        Emit(new VehicleBought(_tick, ++_seq, new EntityId(entity), handle));
        AppendLog(LogTrigger.VehicleBought, 1);
        return CommandResult.Ok(-definition.BuyCost, new EntityId(entity));
    }

    private CommandResult ValidateUpgradeVehicle(UpgradeVehicle upgrade)
    {
        if (!_world.TryGet(upgrade.Vehicle, out Vehicle vehicle)
            || !_content.Vehicles.Contains(vehicle.VehicleHandle))
        {
            return CommandResult.Fail(CommandError.NotAVehicle);
        }

        VehicleDef definition = _content.Vehicles[vehicle.VehicleHandle];
        if (vehicle.Level >= Math.Max(1, definition.MaxLevel))
        {
            return CommandResult.Fail(CommandError.MaxLevel);
        }

        long cost = definition.UpgradeCost * Math.Max(1, vehicle.Level);
        return _gold < cost
            ? CommandResult.Fail(CommandError.InsufficientGold, cost - _gold)
            : CommandResult.Ok(-cost, amount: vehicle.Level + 1);
    }

    private CommandResult UpgradeVehicleNow(UpgradeVehicle upgrade)
    {
        _world.TryGet(upgrade.Vehicle, out Vehicle vehicle);
        VehicleDef definition = _content.Vehicles[vehicle.VehicleHandle];
        long cost = definition.UpgradeCost * Math.Max(1, vehicle.Level);

        vehicle.Level++;
        _world.Set(upgrade.Vehicle, vehicle);
        SetGold(_gold - cost);
        Emit(new VehicleUpgraded(_tick, ++_seq, upgrade.Vehicle, vehicle.Level));
        AppendLog(LogTrigger.VehicleUpgraded, vehicle.Level);
        return CommandResult.Ok(-cost, upgrade.Vehicle, vehicle.Level);
    }

    /// <summary>车库格按声明顺序分配：已购车辆数就是下一个空位下标。</summary>
    private bool TryFindGarageCell(out GridPoint cell)
    {
        int used = _world.Count<Vehicle>();
        IReadOnlyList<GridPoint> garages = _content.Map.Garages;
        if (used >= 0 && used < garages.Count)
        {
            cell = garages[used];
            return true;
        }

        cell = default;
        return false;
    }

    private void AddToBarn(string cropId, int units, int quality = -1)
    {
        int current = StockOf(cropId);
        int next = current + units;
        _barn[cropId] = next;
        if (!_content.Crops.TryGetHandle(cropId, out int cropHandle))
        {
            return;
        }

        if (_barnSlotIds.TryGetValue(cropId, out int slotId))
        {
            int keptQuality = quality >= 0
                ? quality
                : _world.TryGet(new EntityId(slotId), out BarnSlot old)
                    ? old.Quality
                    : 0;
            _world.Set(slotId, new BarnSlot
            {
                CropHandle = cropHandle,
                Units = next,
                Quality = keptQuality,
                PriceBonus = 0,
            });
            return;
        }

        // 新产物第一次入仓时补一个 BarnSlot 实体，保证 Rules.Inventory 与存档能看见。
        int entity = _world.Create();
        _world.Add(entity, new BarnSlot
        {
            CropHandle = cropHandle,
            Units = next,
            Quality = quality >= 0 ? quality : 0,
            PriceBonus = 0,
        });
        _barnSlotIds[cropId] = entity;
    }

    /// <summary>当前库存摞的品质；没有库存时为 0。只服务 dev 的组合品质透传。</summary>
    private int QualityOf(string cropId)
    {
        return _barnSlotIds.TryGetValue(cropId, out int slotId)
            && _world.TryGet(new EntityId(slotId), out BarnSlot slot)
            ? slot.Quality
            : 0;
    }

    private CommandResult StartFactory(StartFactoryJob start)
    {
        _content.FactoryRecipes.TryGet(start.RecipeId, out FactoryRecipeDef recipe, out int recipeHandle);
        if (!TryFindBuilding(recipe.Building, out GridPosition origin, out _))
        {
            return CommandResult.Fail(CommandError.BuildingRequired);
        }

        for (int i = 0; i < recipe.Inputs.Count; i++)
        {
            AddToBarn(recipe.Inputs[i].Crop, -recipe.Inputs[i].Units);
        }

        // 同一格上的旧作业已经完成时清掉，保证「新作业」只有一份可观察进度。
        for (int i = _jobs.Count - 1; i >= 0; i--)
        {
            EntityId old = _jobs[i];
            if (_world.TryGet(old, out FactoryJob oldJob)
                && _world.TryGet(old, out GridPosition oldAt)
                && oldAt.X == origin.X && oldAt.Y == origin.Y
                && oldJob.Done)
            {
                _world.Destroy(old.Value);
                _jobs.RemoveAt(i);
            }
        }

        int duration = Math.Max(1, recipe.DurationTicks);
        int job = _world.Create();
        _world.Add(job, new GridPosition { X = origin.X, Y = origin.Y });
        _world.Add(job, new FactoryJob
        {
            RecipeHandle = recipeHandle,
            StartTick = _tick,
            EndTick = _tick + duration,
            Done = false,
            Quality = 0,
        });
        _jobs.Add(new EntityId(job));
        Emit(new FactoryJobStarted(_tick, ++_seq, new EntityId(job), recipeHandle, _tick + duration));
        return CommandResult.Ok(entity: new EntityId(job), amount: recipe.OutputUnits);
    }

    /// <summary>组合是即时命令：扣两组原料与金币，产物按两组原料的较低品质入仓。</summary>
    private CommandResult CombineNow(Combine combine)
    {
        _content.CombinationRecipes.TryGet(
            combine.RecipeId, out CombinationRecipeDef recipe, out int recipeHandle);

        int quality = int.MaxValue;
        for (int i = 0; i < recipe.Inputs.Count; i++)
        {
            FactoryInputDef input = recipe.Inputs[i];
            quality = Math.Min(quality, QualityOf(input.Crop));
            AddToBarn(input.Crop, -input.Units);
        }

        if (quality == int.MaxValue)
        {
            quality = 0;
        }

        AddToBarn(recipe.OutputCrop, recipe.OutputUnits, quality);
        SetGold(_gold - recipe.GoldCost);
        _content.Crops.TryGetHandle(recipe.OutputCrop, out int outputHandle);
        Emit(new Combined(
            _tick,
            ++_seq,
            recipeHandle,
            outputHandle,
            recipe.OutputUnits,
            quality));
        AppendLog(LogTrigger.Combined, recipe.OutputUnits);
        RegisterBibleFor("product", recipe.OutputCrop);
        return CommandResult.Ok(goldDelta: -recipe.GoldCost, amount: recipe.OutputUnits);
    }

    private CommandResult Feed(FeedAnimals feed)
    {
        _content.Animals.TryGet(feed.AnimalId, out AnimalDef def, out int handle);
        int count = 0;
        IReadOnlyList<EntityId> animals = _world.EntitiesWith<Animal>();
        for (int i = 0; i < animals.Count; i++)
        {
            EntityId entity = animals[i];
            if (!_world.TryGet(entity, out Animal animal) || animal.AnimalHandle != handle)
            {
                continue;
            }

            animal.FeedCycles += FeedCyclesPerFeed;
            _world.Set(entity, animal);
            count++;
        }

        long feedUnits = (long)def.FeedUnits * count;
        AddToBarn(def.FeedCrop, -(int)feedUnits);
        Emit(new AnimalsFed(_tick, ++_seq, handle, count, (int)feedUnits));
        AppendLog(LogTrigger.AnimalsFed, count);
        return CommandResult.Ok(amount: count);
    }

    /// <summary>
    /// 买一头动物：扣买入价，在畜栏空地新建实体，事件交给表现层刷新。
    /// 初始化口径与 <see cref="BuildAnimals"/> 一致。
    /// </summary>
    private CommandResult Buy(BuyAnimal buy)
    {
        _content.Animals.TryGet(buy.AnimalId, out AnimalDef animal, out int handle);
        if (!TryFindPenCell(out GridPoint cell))
        {
            return CommandResult.Fail(CommandError.NoFreeCell);
        }

        SetGold(_gold - animal.BuyCost);
        int entity = _world.Create();
        _world.Add(entity, new Animal
        {
            AnimalHandle = handle,
            FeedCycles = 1,
            MatureTick = _tick,
            NextProduceTick = _tick + animal.ProduceTicks,
        });
        _world.Add(entity, new GridPosition { X = cell.X, Y = cell.Y });
        Emit(new AnimalBought(_tick, ++_seq, new EntityId(entity), handle));
        AppendLog(LogTrigger.AnimalBought, 1);
        return CommandResult.Ok(-animal.BuyCost, new EntityId(entity));
    }

    /// <summary>某道具的当前持有数；0 表示没有库存。</summary>
    public int ItemUnitsOf(int itemHandle) =>
        _itemUnits.TryGetValue(itemHandle, out int units) ? units : 0;

    /// <summary>
    /// 买一件道具：扣价、持有数 +1，并发出 <see cref="ItemBought"/>。
    /// 上限与金币在 <see cref="ValidateBuyItem"/> 里判定，这里不重复算规则。
    /// </summary>
    private CommandResult BuyOneItem(BuyItem buy)
    {
        _content.Items.TryGet(buy.ItemId, out ItemDef item, out int handle);
        int units = ItemUnitsOf(handle) + 1;
        SetGold(_gold - item.Price);
        SetItemUnits(handle, units);
        Emit(new ItemBought(_tick, ++_seq, handle, units));
        AppendLog(LogTrigger.ItemBought, units);
        return CommandResult.Ok(-item.Price, amount: units);
    }

    /// <summary>
    /// 全田使用一件道具：先扣持有数（到 0 销毁 ItemStack 实体），再按 Kind 作用到
    /// 每个带作物的地块；事件只发一条，<see cref="ItemUsed.Plot"/> = None。
    /// </summary>
    private CommandResult UseOneItem(UseItem use)
    {
        _content.Items.TryGet(use.ItemId, out ItemDef item, out int handle);
        int units = ItemUnitsOf(handle);
        SetItemUnits(handle, units - 1);

        IReadOnlyList<EntityId> plots = _world.EntitiesWith<Crop>();
        int affected = 0;
        for (int i = 0; i < plots.Count; i++)
        {
            EntityId plot = plots[i];
            if (!_world.TryGet(plot, out Crop crop))
            {
                continue;
            }

            ApplyItemToCrop(plot, crop, item);
            affected++;
        }

        Emit(new ItemUsed(_tick, ++_seq, handle, EntityId.None, affected));
        return CommandResult.Ok(amount: affected);
    }

    /// <summary>
    /// 单地块使用一件道具：扣 1（到 0 销毁 ItemStack 实体），只对目标地块的作物应用
    /// 与全田版同源的 <see cref="ApplyItemToCrop"/>；事件带目标地块，<c>Amount = 1</c>。
    /// 校验已保证目标有作物，这里不重复判定规则。
    /// </summary>
    private CommandResult UseOneItemAt(UseItemAt use)
    {
        _content.Items.TryGet(use.ItemId, out ItemDef item, out int handle);
        SetItemUnits(handle, ItemUnitsOf(handle) - 1);

        if (_world.TryGet(use.Plot, out Crop crop))
        {
            ApplyItemToCrop(use.Plot, crop, item);
        }

        Emit(new ItemUsed(_tick, ++_seq, handle, use.Plot, 1));
        return CommandResult.Ok(amount: 1);
    }

    /// <summary>把道具效果写到一株作物上；不重算价格/产量，只改契约定义的叠加字段。</summary>
    private void ApplyItemToCrop(EntityId plot, Crop crop, ItemDef item)
    {
        switch (item.Kind)
        {
            case ItemKind.Water:
                crop.Water = _content.Constants.WaterMax;
                crop.WateredFromTick = _tick;
                crop.WateredUntilTick = _tick + _content.Constants.WaterWindowTicks;
                crop.DryTicks = 0;
                break;

            case ItemKind.Work:
                crop.StageProgress += item.Value;
                AdvanceCropByWork(plot, ref crop);
                break;

            case ItemKind.Price:
                crop.BonusPrice += item.Value;
                break;

            case ItemKind.Quantity:
                crop.BonusQuantity += item.Value;
                break;
        }

        _world.Set(plot, crop);
    }

    /// <summary>
    /// 工量道具推进阶段：阈值沿用 <see cref="RuleUnits.ProgressPerTick"/> 与现有
    /// <see cref="GrowCrops"/> 一致；成熟作物只累加进度，不再升阶。
    /// </summary>
    private void AdvanceCropByWork(EntityId plot, ref Crop crop)
    {
        if (crop.Mature)
        {
            return;
        }

        int stageCount = _content.Crops[crop.CropHandle].StageCount;
        while (crop.StageProgress >= RuleUnits.ProgressPerTick)
        {
            crop.StageProgress = 0;
            if (crop.Stage + 1 >= stageCount)
            {
                crop.Stage = stageCount - 1;
                crop.Mature = true;
                Emit(new CropMatured(_tick, ++_seq, plot, crop.CropHandle));
                return;
            }

            crop.Stage++;
            Emit(new CropStageAdvanced(_tick, ++_seq, plot, crop.CropHandle, crop.Stage));
        }
    }

    /// <summary>调试发放道具；不产生购买事件，成功时 Amount = 发放后持有数。</summary>
    private CommandResult GrantOneItem(GrantItem grant)
    {
        _content.Items.TryGet(grant.ItemId, out ItemDef _, out int handle);
        int units = ItemUnitsOf(handle) + grant.Units;
        SetItemUnits(handle, units);
        return CommandResult.Ok(amount: units);
    }

    /// <summary>持有数落地到字典与 ItemStack 实体：0 持有销毁实体，避免空摞残留。</summary>
    private void SetItemUnits(int handle, int units)
    {
        bool hasEntity = _itemStackIds.TryGetValue(handle, out int entity);
        if (units <= 0)
        {
            if (hasEntity)
            {
                _world.Destroy(entity);
                _itemStackIds.Remove(handle);
            }

            _itemUnits.Remove(handle);
            return;
        }

        _itemUnits[handle] = units;
        if (hasEntity)
        {
            _world.Set(entity, new ItemStack { ItemHandle = handle, Units = units });
            return;
        }

        entity = _world.Create();
        _world.Add(entity, new ItemStack { ItemHandle = handle, Units = units });
        _itemStackIds[handle] = entity;
    }

    private int CountCropPlots() => _world.Count<Crop>();

    /// <summary>在畜栏范围里按「先 y 后 x」找第一块没被动物或建筑占用的格子。</summary>
    private bool TryFindPenCell(out GridPoint cell)
    {
        var occupied = new HashSet<(int X, int Y)>();
        foreach (EntityId entity in _world.EntitiesWith<Animal, GridPosition>())
        {
            GridPosition at = _world.Get<GridPosition>(entity);
            occupied.Add((at.X, at.Y));
        }

        foreach (EntityId entity in _world.EntitiesWith<Building, GridPosition>())
        {
            Building building = _world.Get<Building>(entity);
            if (!_content.Buildings.Contains(building.BuildingHandle))
            {
                continue;
            }

            BuildingDef definition = _content.Buildings[building.BuildingHandle];
            GridPosition at = _world.Get<GridPosition>(entity);
            for (int y = at.Y; y < at.Y + definition.HeightCells; y++)
            {
                for (int x = at.X; x < at.X + definition.WidthCells; x++)
                {
                    occupied.Add((x, y));
                }
            }
        }

        for (int y = PenTop; y <= PenBottom; y++)
        {
            for (int x = PenLeft; x <= PenRight; x++)
            {
                if (!occupied.Contains((x, y)))
                {
                    cell = new GridPoint(x, y);
                    return true;
                }
            }
        }

        cell = default;
        return false;
    }

    private int CountAnimals(int handle)
    {
        int count = 0;
        IReadOnlyList<EntityId> animals = _world.EntitiesWith<Animal>();
        for (int i = 0; i < animals.Count; i++)
        {
            if (_world.Get<Animal>(animals[i]).AnimalHandle == handle)
            {
                count++;
            }
        }

        return count;
    }

    private bool TryFindBuilding(string buildingId, out GridPosition origin, out EntityId entity)
    {
        origin = default;
        entity = EntityId.None;
        if (!_content.Buildings.TryGetHandle(buildingId, out int handle))
        {
            return false;
        }

        IReadOnlyList<EntityId> buildings = _world.EntitiesWith<Building, GridPosition>();
        for (int i = 0; i < buildings.Count; i++)
        {
            Building building = _world.Get<Building>(buildings[i]);
            if (building.BuildingHandle != handle)
            {
                continue;
            }

            origin = _world.Get<GridPosition>(buildings[i]);
            entity = buildings[i];
            return true;
        }

        return false;
    }

    private EntityId? ActiveJobAt(GridPosition origin)
    {
        for (int i = 0; i < _jobs.Count; i++)
        {
            EntityId jobEntity = _jobs[i];
            if (_world.TryGet(jobEntity, out FactoryJob job)
                && _world.TryGet(jobEntity, out GridPosition at)
                && !job.Done
                && at.X == origin.X && at.Y == origin.Y)
            {
                return jobEntity;
            }
        }

        return null;
    }

    private void Plant(PlantCrop plant)
    {
        _content.Crops.TryGet(plant.CropId, out CropDef def, out int handle);
        SetGold(_gold - def.SeedCost);
        _world.Add(plant.Plot, new Crop
        {
            CropHandle = handle,
            PlantedTick = _tick,
            Stage = 0,
            StageProgress = 0,
            Mature = false,
            Harvests = 0,
            Water = _content.Constants.InitialWater,
            WateredFromTick = _tick,
            WateredUntilTick = _tick + _content.Constants.WaterWindowTicks,
            BonusPrice = 0,
            BonusQuantity = 0,
        });
        Emit(new CropPlanted(_tick, ++_seq, plant.Plot, handle, false));
        AppendLog(LogTrigger.CropPlanted, 1);
    }

    private void Water(WaterPlot water)
    {
        _world.TryGet(water.Plot, out Crop crop);
        long until = _tick + _content.Constants.WaterWindowTicks;
        crop.WateredFromTick = _tick;
        crop.WateredUntilTick = until;
        _world.Set(water.Plot, crop);
        Emit(new CropWatered(_tick, ++_seq, water.Plot, crop.CropHandle, until, WaterSource.Manual));
    }

    /// <summary>
    /// 手动登记图鉴：一次命令内累计 <paramref name="count"/> 次，只发一条事件，
    /// FirstTime 取登记前的 Discovered。
    /// </summary>
    private CommandResult DiscoverBible(DiscoverBibleEntry discover)
    {
        _content.Bibles.TryGet(discover.BibleId, out BibleDef _, out int handle);
        if (!TryRegisterBible(handle, discover.Count, out EntityId entity, out bool firstTime, out int total))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        Emit(new BibleDiscovered(_tick, ++_seq, handle, firstTime, total));
        // 契约未定义 DiscoverBibleEntry 的成功字段：Entity 指向条目实体，Amount 保持 0。
        return CommandResult.Ok(entity: entity);
    }

    /// <summary>按「Kind + Target」自动登记一次；同一目标只登记第一条图鉴定义。</summary>
    private void RegisterBibleFor(string kind, string target)
    {
        for (int handle = 0; handle < _content.Bibles.Count; handle++)
        {
            BibleDef def = _content.Bibles[handle];
            if (def.Kind != kind || def.Target != target)
            {
                continue;
            }

            if (TryRegisterBible(handle, 1, out _, out bool firstTime, out int total))
            {
                Emit(new BibleDiscovered(_tick, ++_seq, handle, firstTime, total));
            }

            return;
        }
    }

    private bool TryRegisterBible(
        int handle,
        int count,
        out EntityId entity,
        out bool firstTime,
        out int total)
    {
        entity = EntityId.None;
        firstTime = false;
        total = 0;
        if (count <= 0 || !_world.TryFind<BibleEntry>(handle, out entity))
        {
            return false;
        }

        BibleEntry entry = _world.Get<BibleEntry>(entity);
        firstTime = !entry.Discovered;
        entry.Discovered = true;
        entry.Count += count;
        total = entry.Count;
        _world.Set(entity, entry);
        return true;
    }

    /// <summary>追加持久日志：按触发器找模板，缺失静默返回，超上限淘汰最旧。</summary>
    private void AppendLog(LogTrigger trigger, long value)
    {
        int handle = -1;
        for (int i = 0; i < _content.EventLogs.Count && handle < 0; i++)
        {
            handle = _content.EventLogs[i].Trigger == trigger ? i : -1;
        }

        AppendLogEntry(handle, value);
    }

    /// <summary>系统/调试入口：按日志模板 id 直接追加一条记录。</summary>
    private CommandResult AppendEventLogNow(AppendEventLog append)
    {
        _content.EventLogs.TryGetHandle(append.LogId, out int handle);
        AppendLogEntry(handle, append.Value);
        return CommandResult.Ok();
    }

    private void AppendLogEntry(int handle, long value)
    {
        if (handle < 0) return;
        _world.Add(_world.Create(), new EventLogEntry
        {
            LogHandle = handle,
            DayIndex = _calendar.DayIndex(_tick),
            Seq = ++_logSeq,
            Value = value,
        });
        if (_world.Count<EventLogEntry>() > MaxLogEntries)
        {
            EntityId oldest = _world.EntitiesWith<EventLogEntry>()
                .OrderBy(id => _world.Get<EventLogEntry>(id).Seq)
                .First();
            _world.Destroy(oldest.Value);
        }

        Emit(new EventLogAppended(_tick, ++_seq, handle, value));
    }

    private CommandResult ValidateTill(TillPlot till)
    {
        if (!_world.TryGet(till.Plot, out Soil soil))
        {
            return CommandResult.Fail(CommandError.NotAPlot, entity: till.Plot);
        }

        if (!soil.Fallowed)
        {
            return CommandResult.Fail(CommandError.PlotNotFallowed, entity: till.Plot);
        }

        long cost = _content.Constants.TillCost;
        return _gold < cost
            ? CommandResult.Fail(CommandError.InsufficientGold, cost - _gold, entity: till.Plot)
            : CommandResult.Ok(-cost, till.Plot);
    }

    private CommandResult Till(TillPlot till)
    {
        _world.TryGet(till.Plot, out Soil soil);
        long cost = _content.Constants.TillCost;
        soil.Fallowed = false;
        soil.TilledTick = _tick;
        _world.Set(till.Plot, soil);
        SetGold(_gold - cost);
        Emit(new PlotTilled(_tick, ++_seq, till.Plot));
        return CommandResult.Ok(-cost, till.Plot);
    }

    private CommandResult ValidateFallow(FallowPlot fallow)
    {
        if (!_world.TryGet(fallow.Plot, out Soil soil))
        {
            return CommandResult.Fail(CommandError.NotAPlot, entity: fallow.Plot);
        }

        if (soil.Fallowed)
        {
            return CommandResult.Fail(CommandError.PlotFallowed, entity: fallow.Plot);
        }

        if (_world.Has<Crop>(fallow.Plot))
        {
            return CommandResult.Fail(CommandError.PlotOccupied, entity: fallow.Plot);
        }

        if (_world.TryGet(fallow.Plot, out FieldWork work) && !work.Worker.IsNone)
        {
            return CommandResult.Fail(CommandError.PlotClaimed, entity: fallow.Plot);
        }

        return CommandResult.Ok(entity: fallow.Plot);
    }

    private CommandResult Fallow(FallowPlot fallow)
    {
        _world.TryGet(fallow.Plot, out Soil soil);
        soil.Fallowed = true;
        _world.Set(fallow.Plot, soil);
        Emit(new PlotFallowed(_tick, ++_seq, fallow.Plot));
        return CommandResult.Ok(entity: fallow.Plot);
    }

    private CommandResult ValidateSetPlan(SetPlotPlan plan)
    {
        if (!_world.TryGet(plan.Plot, out Soil _))
        {
            return CommandResult.Fail(CommandError.NotAPlot, entity: plan.Plot);
        }

        if (plan.Enabled && !_content.Crops.TryGet(plan.CropId, out _, out _))
        {
            return CommandResult.Fail(CommandError.UnknownContent, entity: plan.Plot);
        }

        return CommandResult.Ok(entity: plan.Plot);
    }

    private CommandResult SetPlan(SetPlotPlan command)
    {
        if (!_world.TryGet(command.Plot, out PlotPlan plan))
        {
            plan = default;
        }

        if (command.Enabled)
        {
            _content.Crops.TryGet(command.CropId, out _, out int handle);
            plan.CropHandle = handle;
            plan.Enabled = true;
        }
        else
        {
            plan.CropHandle = -1;
            plan.Enabled = false;
        }

        _world.Set(command.Plot, plan);
        return CommandResult.Ok(entity: command.Plot);
    }

    private CommandResult ValidateSetPreferredWorker(SetPreferredWorker preferred)
    {
        if (!_world.TryGet(preferred.Plot, out Soil _))
        {
            return CommandResult.Fail(CommandError.NotAPlot, entity: preferred.Plot);
        }

        if (!preferred.Worker.IsNone && !_world.Has<Worker>(preferred.Worker))
        {
            return CommandResult.Fail(CommandError.NotAWorker, entity: preferred.Worker);
        }

        return CommandResult.Ok(entity: preferred.Plot);
    }

    private CommandResult SetPreferredWorker(SetPreferredWorker command)
    {
        if (!_world.TryGet(command.Plot, out PlotPlan plan))
        {
            plan = default;
        }

        plan.PreferredWorker = command.Worker;
        _world.Set(command.Plot, plan);
        return CommandResult.Ok(entity: command.Plot);
    }

    private CommandResult Harvest(HarvestPlot harvest)
    {
        _world.TryGet(harvest.Plot, out Crop crop);
        CropDef def = _content.Crops[crop.CropHandle];
        int units = def.YieldUnits;
        AddToBarn(def.Id, units);
        Emit(new CropHarvested(_tick, ++_seq, harvest.Plot, crop.CropHandle, units, 0, 0, false, EntityId.None));
        AppendLog(LogTrigger.CropHarvested, units);
        RegisterBibleFor("crop", def.Id);

        if (def.MaxHarvests <= 1)
        {
            _world.Remove<Crop>(harvest.Plot.Value);
        }
        else
        {
            crop.Stage = 0;
            crop.StageProgress = 0;
            crop.Mature = false;
            crop.Harvests++;
            _world.Set(harvest.Plot, crop);
        }

        return CommandResult.Ok(0, harvest.Plot, units);
    }

    private CommandResult Sell(SellCrop sell)
    {
        _content.Crops.TryGetHandle(sell.CropId, out int handle);
        CropDef def = _content.Crops[handle];
        long income = def.SellPrice * sell.Units;
        AddToBarn(def.Id, -sell.Units);
        SetGold(_gold + income);
        Emit(new CropSold(_tick, ++_seq, handle, sell.Units, income));
        AppendLog(LogTrigger.CropSold, income);
        return CommandResult.Ok(income, EntityId.None, sell.Units);
    }

    // —— 第 23 批：建造 / 拆除 / 道路（dev 最小实现，规则数值只走内容表）——

    /// <summary>
    /// 买地判定顺序与契约失败码一致：内容 → 已购 → 山石 → 前置地块 → 槽位/占位 → 金币。
    /// 前置关系由地图 Purchase 槽位的下标顺序隐式表达（先买前面的地块）。
    /// </summary>
    private CommandResult ValidateBuyLand(BuyLand buy)
    {
        if (!_content.LandParcels.TryGet(buy.LandId, out LandParcelDef definition, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (IsLandPurchased(handle))
        {
            return CommandResult.Fail(CommandError.AlreadyPurchased);
        }

        if (definition.Obstacle && !IsObstacleCleared(handle))
        {
            return CommandResult.Fail(CommandError.ObstacleInTheWay);
        }

        if (!TryGetPlotSlot(definition, out PlotSlotDef slot) || slot.Unlock != PlotUnlock.Purchase)
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (!IsPreviousLandPurchased(handle))
        {
            return CommandResult.Fail(CommandError.PreviousPlotMissing);
        }

        if (IsCellOccupiedForLand(slot.X, slot.Y))
        {
            return CommandResult.Fail(CommandError.CellOccupied);
        }

        return _gold < definition.Cost
            ? CommandResult.Fail(CommandError.InsufficientGold, definition.Cost - _gold)
            : CommandResult.Ok(-definition.Cost);
    }

    private CommandResult ValidateClearObstacle(ClearObstacle clear)
    {
        if (!_content.LandParcels.TryGet(clear.LandId, out LandParcelDef definition, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (!definition.Obstacle)
        {
            return CommandResult.Fail(CommandError.NoObstacle);
        }

        if (IsObstacleCleared(handle))
        {
            return CommandResult.Fail(CommandError.AlreadyCleared);
        }

        return _gold < definition.ClearCost
            ? CommandResult.Fail(CommandError.InsufficientGold, definition.ClearCost - _gold)
            : CommandResult.Ok(-definition.ClearCost);
    }

    private CommandResult BuyLandNow(BuyLand buy)
    {
        _content.LandParcels.TryGet(buy.LandId, out LandParcelDef definition, out int handle);
        TryGetPlotSlot(definition, out PlotSlotDef slot);
        EntityId plot = CreatePlotAt(slot.X, slot.Y, definition.LargeBlockPercent);
        SetLandPurchased(handle);
        SetGold(_gold - definition.Cost);
        Emit(new LandPurchased(_tick, ++_seq, handle, plot));
        return CommandResult.Ok(-definition.Cost, plot);
    }

    private CommandResult ClearObstacleNow(ClearObstacle clear)
    {
        _content.LandParcels.TryGet(clear.LandId, out LandParcelDef definition, out int handle);
        SetObstacleCleared(handle);
        SetGold(_gold - definition.ClearCost);
        Emit(new ObstacleCleared(_tick, ++_seq, handle));
        return CommandResult.Ok(-definition.ClearCost);
    }

    private CommandResult HireWorkerNow(HireWorker hire)
    {
        _content.Workers.TryGet(hire.WorkerId, out WorkerDef definition, out int handle);
        EntityId worker = SpawnWorker(definition, handle, initial: false);
        SetGold(_gold - definition.HireCost);
        Emit(new WorkerHired(_tick, ++_seq, worker, handle));
        return CommandResult.Ok(-definition.HireCost, worker);
    }

    private CommandResult FireWorkerNow(FireWorker fire)
    {
        _world.TryGet(fire.Worker, out Worker worker);
        int handle = worker.WorkerHandle;

        for (int i = _workers.Count - 1; i >= 0; i--)
        {
            if (_workers[i].Entity == fire.Worker)
            {
                _workers.RemoveAt(i);
            }
        }

        // 工人离职后清掉地块上的指定工人引用，避免 UI 长期显示一个不存在的 id。
        for (int i = 0; i < _plotIds.Count; i++)
        {
            var plot = new EntityId(_plotIds[i]);
            if (_world.TryGet(plot, out PlotPlan plan) && plan.PreferredWorker == fire.Worker)
            {
                plan.PreferredWorker = EntityId.None;
                _world.Set(plot, plan);
            }
        }

        // 作业中的工人立即离岗：dev 不维护 FieldWork 占位，销毁实体后地块自然释放。
        _world.Destroy(fire.Worker.Value);
        Emit(new WorkerFired(_tick, ++_seq, fire.Worker, handle));
        return CommandResult.Ok();
    }

    private CommandResult BuyEquipmentNow(BuyEquipment equipment)
    {
        _world.TryGet(equipment.Worker, out Worker worker);
        _content.Equipment.TryGet(equipment.EquipmentId, out EquipmentDef definition, out int handle);
        worker.EquipmentHandle = handle;
        worker.WorkBonusBp = definition.WorkBonusBp;
        _world.Set(equipment.Worker, worker);
        SetGold(_gold - definition.Cost);
        Emit(new WorkerEquipmentBought(_tick, ++_seq, equipment.Worker, handle));
        return CommandResult.Ok(-definition.Cost);
    }

    private bool TryGetPlotSlot(LandParcelDef definition, out PlotSlotDef slot)
    {
        if (definition.PlotIndex >= 0 && definition.PlotIndex < _content.Map.Plots.Count)
        {
            slot = _content.Map.Plots[definition.PlotIndex];
            return true;
        }

        slot = default!;
        return false;
    }

    /// <summary>前置地块 = 地图里排在本次槽位前一个 Purchase 槽位对应的土地。</summary>
    private bool IsPreviousLandPurchased(int handle)
    {
        LandParcelDef definition = _content.LandParcels[handle];
        int previousSlot = -1;
        for (int i = 0; i < _content.Map.Plots.Count; i++)
        {
            PlotSlotDef slot = _content.Map.Plots[i];
            if (slot.Unlock == PlotUnlock.Purchase
                && i < definition.PlotIndex
                && i > previousSlot)
            {
                previousSlot = i;
            }
        }

        if (previousSlot < 0)
        {
            return true;
        }

        for (int i = 0; i < _content.LandParcels.Count; i++)
        {
            if (_content.LandParcels[i].PlotIndex == previousSlot)
            {
                return IsLandPurchased(i);
            }
        }

        // 前一个 Purchase 槽位没有对应土地内容：视为前置地块缺失。
        return false;
    }

    private bool IsCellOccupiedForLand(int x, int y)
    {
        return IsBuildingFootprintCell(x, y)
            || _plotIdByCell.ContainsKey((x, y))
            || (TryGetTileAt(x, y, out _, out Tile tile)
                && (tile.Kind == TileKind.Road || tile.Kind == TileKind.Water));
    }

    private CommandResult ValidatePlaceBuilding(string buildingId, int x, int y)
    {
        if (!_content.Buildings.TryGet(buildingId, out BuildingDef def, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (!_rules.IsBuildingAllowed(handle))
        {
            return CommandResult.Fail(CommandError.BuildingLocked);
        }

        if (def.WidthCells <= 0 || def.HeightCells <= 0)
        {
            return CommandResult.Fail(CommandError.InvalidArgument);
        }

        CommandResult footprint = CheckFootprint(x, y, def.WidthCells, def.HeightCells);
        if (!footprint.IsSuccess)
        {
            return footprint;
        }

        return _gold < def.BuildCost
            ? CommandResult.Fail(CommandError.InsufficientGold, def.BuildCost - _gold)
            : CommandResult.Ok(-def.BuildCost);
    }

    private CommandResult CheckFootprint(int x, int y, int width, int height)
    {
        for (int yy = y; yy < y + height; yy++)
        {
            for (int xx = x; xx < x + width; xx++)
            {
                if (!_rules.IsInBounds(xx, yy))
                {
                    return CommandResult.Fail(CommandError.OutOfBounds);
                }

                if (IsReservedCell(xx, yy))
                {
                    return CommandResult.Fail(CommandError.CellReserved);
                }

                if (IsOccupiedCell(xx, yy))
                {
                    return CommandResult.Fail(CommandError.CellOccupied);
                }
            }
        }

        return CommandResult.Ok();
    }

    /// <summary>
    /// 保留格：地块槽位（含尚未购买的 Purchase 槽位）与水面；
    /// 建筑/工地/道路算占用，不算保留。
    /// </summary>
    private bool IsReservedCell(int x, int y)
    {
        if (_rules.Map.PlotSlotIndex(x, y) >= 0)
        {
            return true;
        }

        return TryGetTileAt(x, y, out _, out Tile tile) && tile.Kind == TileKind.Water;
    }

    private bool IsOccupiedCell(int x, int y)
    {
        return IsBuildingFootprintCell(x, y)
            || (TryGetTileAt(x, y, out _, out Tile tile) && tile.Kind == TileKind.Road);
    }

    private bool IsBuildingFootprintCell(int x, int y)
    {
        IReadOnlyList<EntityId> buildings = _world.EntitiesWith<Building, GridPosition>();
        for (int i = 0; i < buildings.Count; i++)
        {
            Building building = _world.Get<Building>(buildings[i]);
            if (ContainsCell(buildings[i], building.BuildingHandle, x, y))
            {
                return true;
            }
        }

        IReadOnlyList<EntityId> sites = _world.EntitiesWith<BuildingSite, GridPosition>();
        for (int i = 0; i < sites.Count; i++)
        {
            BuildingSite site = _world.Get<BuildingSite>(sites[i]);
            if (ContainsCell(sites[i], site.BuildingHandle, x, y))
            {
                return true;
            }
        }

        return false;
    }

    private bool ContainsCell(EntityId entity, int buildingHandle, int x, int y)
    {
        if (!_content.Buildings.Contains(buildingHandle)
            || !_world.TryGet(entity, out GridPosition at))
        {
            return false;
        }

        BuildingDef def = _content.Buildings[buildingHandle];
        return x >= at.X && x < at.X + def.WidthCells
            && y >= at.Y && y < at.Y + def.HeightCells;
    }

    private bool TryGetTileAt(int x, int y, out EntityId entity, out Tile tile)
    {
        entity = EntityId.None;
        tile = default;
        IReadOnlyList<EntityId> tiles = _world.EntitiesWith<Tile, GridPosition>();
        for (int i = 0; i < tiles.Count; i++)
        {
            GridPosition at = _world.Get<GridPosition>(tiles[i]);
            if (at.X == x && at.Y == y)
            {
                entity = tiles[i];
                tile = _world.Get<Tile>(tiles[i]);
                return true;
            }
        }

        return false;
    }

    private void SetTileKind(int x, int y, TileKind kind)
    {
        if (TryGetTileAt(x, y, out EntityId entity, out Tile tile))
        {
            tile.Kind = kind;
            tile.Blocked = false;
            _world.Set(entity, tile);
            return;
        }

        AddTile(x, y, kind, blocked: false);
    }

    private bool TryFindFreeOrigin(string buildingId, out int x, out int y)
    {
        x = 0;
        y = 0;
        if (!_content.Buildings.TryGet(buildingId, out BuildingDef def, out _))
        {
            return false;
        }

        for (int yy = 0; yy < _content.Map.Height; yy++)
        {
            for (int xx = 0; xx < _content.Map.Width; xx++)
            {
                if (CheckFootprint(xx, yy, def.WidthCells, def.HeightCells).IsSuccess)
                {
                    x = xx;
                    y = yy;
                    return true;
                }
            }
        }

        return false;
    }

    private CommandResult PlaceBuildingNow(string buildingId, int x, int y)
    {
        _content.Buildings.TryGet(buildingId, out BuildingDef def, out int handle);
        long cost = def.BuildCost;
        SetGold(_gold - cost);

        int entity = _world.Create();
        _world.Add(entity, new GridPosition { X = x, Y = y });
        long finishTick = _tick;
        if (def.BuildTicks > 0)
        {
            finishTick = _tick + def.BuildTicks;
            _world.Add(entity, new BuildingSite
            {
                BuildingHandle = handle,
                FinishTick = finishTick,
            });
        }
        else
        {
            _world.Add(entity, new Building { BuildingHandle = handle });
        }

        var placed = new EntityId(entity);
        Emit(new BuildingPlaced(_tick, ++_seq, placed, handle, x, y, finishTick));
        return CommandResult.Ok(-cost, placed);
    }

    /// <summary>工地到 FinishTick 后转成已建成建筑；dev 只服务表现层联调。</summary>
    private void CompleteBuildingSites()
    {
        IReadOnlyList<EntityId> sites = _world.EntitiesWith<BuildingSite, GridPosition>();
        for (int i = 0; i < sites.Count; i++)
        {
            EntityId entity = sites[i];
            _world.TryGet(entity, out BuildingSite site);
            if (_tick < site.FinishTick)
            {
                continue;
            }

            _world.Remove<BuildingSite>(entity);
            _world.Add(entity, new Building { BuildingHandle = site.BuildingHandle });
            Emit(new BuildingCompleted(_tick, ++_seq, entity, site.BuildingHandle));
        }
    }

    private CommandResult ValidateDemolish(int x, int y)
    {
        return TryFindBuildingAt(x, y, out _, out _, out _, out _)
            ? CommandResult.Ok()
            : CommandResult.Fail(CommandError.NoBuildingAtCell);
    }

    private bool TryFindBuildingAt(
        int x,
        int y,
        out EntityId entity,
        out BuildingDef definition,
        out GridPosition origin,
        out bool site)
    {
        entity = EntityId.None;
        definition = null!;
        origin = default;
        site = false;

        IReadOnlyList<EntityId> buildings = _world.EntitiesWith<Building, GridPosition>();
        for (int i = 0; i < buildings.Count; i++)
        {
            Building building = _world.Get<Building>(buildings[i]);
            if (ContainsCell(buildings[i], building.BuildingHandle, x, y))
            {
                entity = buildings[i];
                definition = _content.Buildings[building.BuildingHandle];
                origin = _world.Get<GridPosition>(buildings[i]);
                return true;
            }
        }

        IReadOnlyList<EntityId> sites = _world.EntitiesWith<BuildingSite, GridPosition>();
        for (int i = 0; i < sites.Count; i++)
        {
            BuildingSite buildingSite = _world.Get<BuildingSite>(sites[i]);
            if (ContainsCell(sites[i], buildingSite.BuildingHandle, x, y))
            {
                entity = sites[i];
                definition = _content.Buildings[buildingSite.BuildingHandle];
                origin = _world.Get<GridPosition>(sites[i]);
                site = true;
                return true;
            }
        }

        return false;
    }

    private CommandResult DemolishBuildingNow(int x, int y)
    {
        if (!TryFindBuildingAt(x, y, out EntityId entity, out BuildingDef def, out GridPosition origin, out bool site))
        {
            return CommandResult.Fail(CommandError.NoBuildingAtCell);
        }

        long goldDelta = site
            ? def.BuildCost * _content.Tuning.Land.BuildRefundPercent / 100
            : -def.Removal;
        SetGold(_gold + goldDelta);
        _world.Destroy(entity.Value);
        _content.Buildings.TryGetHandle(def.Id, out int handle);
        Emit(new BuildingDemolished(_tick, ++_seq, handle, origin.X, origin.Y, goldDelta));
        return CommandResult.Ok(goldDelta);
    }

    /// <summary>铺路几何校验：不看金币，供 Any 扫描与逐格校验复用。</summary>
    private CommandResult ValidatePlaceRoad(int x, int y)
    {
        if (!_rules.IsInBounds(x, y))
        {
            return CommandResult.Fail(CommandError.OutOfBounds);
        }

        if (IsReservedCell(x, y))
        {
            return CommandResult.Fail(CommandError.CellReserved);
        }

        if (IsBuildingFootprintCell(x, y))
        {
            return CommandResult.Fail(CommandError.CellOccupied);
        }

        if (TryGetTileAt(x, y, out _, out Tile tile))
        {
            if (tile.Kind == TileKind.Road)
            {
                return CommandResult.Fail(CommandError.CellOccupied);
            }

            if (tile.Kind == TileKind.Water)
            {
                return CommandResult.Fail(CommandError.CellReserved);
            }

            if (tile.Kind != TileKind.Grass)
            {
                return CommandResult.Fail(CommandError.NotGrass);
            }
        }

        long cost = _content.Constants.RoadCost;
        return _gold < cost
            ? CommandResult.Fail(CommandError.InsufficientGold, cost - _gold)
            : CommandResult.Ok(-cost);
    }

    private CommandResult ValidateRemoveRoad(int x, int y)
    {
        return TryGetTileAt(x, y, out _, out Tile tile) && tile.Kind == TileKind.Road
            ? CommandResult.Ok(-_content.Constants.RoadRemovalCost)
            : CommandResult.Fail(CommandError.NotARoad);
    }

    private bool TryFindRoadCell(out int x, out int y)
    {
        for (int yy = 0; yy < _content.Map.Height; yy++)
        {
            for (int xx = 0; xx < _content.Map.Width; xx++)
            {
                if (!_rules.IsInBounds(xx, yy)
                    || IsReservedCell(xx, yy)
                    || IsBuildingFootprintCell(xx, yy))
                {
                    continue;
                }

                if (!TryGetTileAt(xx, yy, out _, out Tile tile) || tile.Kind == TileKind.Grass)
                {
                    x = xx;
                    y = yy;
                    return true;
                }
            }
        }

        x = 0;
        y = 0;
        return false;
    }

    private bool TryFindRemoveRoadCell(out int x, out int y)
    {
        for (int yy = 0; yy < _content.Map.Height; yy++)
        {
            for (int xx = 0; xx < _content.Map.Width; xx++)
            {
                if (TryGetTileAt(xx, yy, out _, out Tile tile) && tile.Kind == TileKind.Road)
                {
                    x = xx;
                    y = yy;
                    return true;
                }
            }
        }

        x = 0;
        y = 0;
        return false;
    }

    private CommandResult PlaceRoadNow(int x, int y)
    {
        long cost = _content.Constants.RoadCost;
        SetGold(_gold - cost);
        SetTileKind(x, y, TileKind.Road);
        Emit(new RoadPlaced(_tick, ++_seq, x, y));
        return CommandResult.Ok(-cost);
    }

    private CommandResult RemoveRoadNow(int x, int y)
    {
        long cost = _content.Constants.RoadRemovalCost;
        SetGold(_gold - cost);
        SetTileKind(x, y, TileKind.Grass);
        Emit(new RoadRemoved(_tick, ++_seq, x, y, -cost));
        return CommandResult.Ok(-cost);
    }

    private void SetGold(long gold)
    {
        _gold = gold;
        _world.Set(_walletId, new Wallet { Gold = gold });
        _world.Set(_clockId, new SimClock { Tick = _tick, EventSeq = _seq });
    }

    private int StockOf(string cropId) => _barn.TryGetValue(cropId, out int units) ? units : 0;

    private bool SeasonAllows(CropDef def)
    {
        if (def.Seasons.Count == 0)
        {
            return true;
        }

        int season = _calendar.Resolve(_tick).SeasonIndex;
        for (int i = 0; i < def.Seasons.Count; i++)
        {
            if (def.Seasons[i] == season)
            {
                return true;
            }
        }

        return false;
    }

    private void Emit(ISimEvent simEvent)
    {
        _events.Add(simEvent);
        _world.Set(_clockId, new SimClock { Tick = _tick, EventSeq = _seq });
    }
}
