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
public sealed partial class DevSimulation : ISimulation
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
}
