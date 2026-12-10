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
    private const long ProgressPerTick = RuleUnits.ProgressPerTick / StageTicks;

    private readonly DevWorld _world = new();
    private readonly List<ISimEvent> _events = new();
    private readonly List<int> _plotIds = new();
    private readonly Dictionary<string, int> _barn = new(StringComparer.Ordinal);
    private readonly DevContent _content;
    private readonly DevCalendar _calendar;
    private readonly DevRules _rules;

    private long _tick;
    private long _seq;
    private long _gold;
    private long _lastUpdateMs = -1;
    private long _pendingMs;
    private int _speed = 1;
    private bool _paused;
    private int _walletId;
    private int _clockId;

    public DevSimulation(DevContent content, long startRealUnixMs)
    {
        _content = content;
        _calendar = new DevCalendar(content.Time);
        _rules = new DevRules(this);
        _lastUpdateMs = startRealUnixMs;
        BuildWorld(content.NewGame.Gold);
    }

    internal DevContent ContentTyped => _content;

    internal DevWorld WorldTyped => _world;

    internal Dictionary<string, int> Barn => _barn;

    internal long Gold => _gold;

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

            case SellCrop sell:
                return Sell(sell);

            case SetSpeed setSpeed:
                _speed = setSpeed.Speed;
                Emit(new SpeedChanged(_tick, ++_seq, _speed));
                return check;

            case GrantGold grant:
                SetGold(_gold + grant.Amount);
                return check;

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
                if (!_content.Crops.TryGet(plant.CropId, out CropDef def, out _))
                {
                    return CommandResult.Fail(CommandError.UnknownContent);
                }

                EntityId plot = plant.Plot;
                if (!_world.TryGet(plot, out Soil _))
                {
                    return CommandResult.Fail(CommandError.NotAPlot, entity: plot);
                }

                if (_world.Has<Crop>(plot))
                {
                    return CommandResult.Fail(CommandError.PlotOccupied, entity: plot);
                }

                if (!def.Plantable)
                {
                    return CommandResult.Fail(CommandError.CropNotPlantable, entity: plot);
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

            case SetSpeed setSpeed:
                return _content.Time.SpeedMultipliers.Contains(setSpeed.Speed)
                    ? CommandResult.Ok()
                    : CommandResult.Fail(CommandError.InvalidSpeed);

            case GrantGold grant:
                return grant.Amount == 0
                    ? CommandResult.Fail(CommandError.InvalidArgument)
                    : CommandResult.Ok(grant.Amount);

            default:
                return CommandResult.Fail(CommandError.InvalidArgument);
        }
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

    public string Save() => "{\"dev\":true,\"tick\":" + _tick + ",\"gold\":" + _gold + "}";

    public Snapshot CaptureSnapshot() => new(_tick, 0, _world.EntityCount, string.Empty);

    private void BuildWorld(long gold)
    {
        _gold = gold;

        _walletId = _world.Create();
        _world.Add(_walletId, new Wallet { Gold = gold });
        _clockId = _world.Create();
        _world.Add(_clockId, new SimClock { Tick = 0, EventSeq = 0 });

        foreach (PlotSlotDef slot in _content.Map.Plots)
        {
            int id = _world.Create();
            _world.Add(id, new Soil { Fallowed = false, FertilityBp = 10000, TilledTick = 0 });
            _world.Add(id, new GridPosition { X = slot.X, Y = slot.Y });
            _plotIds.Add(id);
        }

        foreach (GridPoint road in _content.Map.InitialRoads)
        {
            int id = _world.Create();
            _world.Add(id, new Tile { Kind = TileKind.Road, Blocked = false });
            _world.Add(id, new GridPosition { X = road.X, Y = road.Y });
        }

        int workerId = _world.Create();
        _world.Add(workerId, new Worker
        {
            WorkerHandle = 0,
            Power = 100,
            Brain = 100,
            Satisfaction = 80,
            Stamina = 100,
            StaminaMax = 100,
            Activity = WorkerActivity.Idle,
            Plot = EntityId.None,
            Task = WorkKind.None,
            GridX = _content.Map.WorkerSpawn.X,
            GridY = _content.Map.WorkerSpawn.Y,
            LastLunchDay = -1,
            LunchHandle = -1,
            EquipmentHandle = -1,
        });

        // 开局预种 8 株，保证第一帧就有作物可见。
        for (int i = 0; i < 8; i++)
        {
            int plotId = _plotIds[(i + 1) * 7 % _plotIds.Count];
            if (_world.Has<Crop>(new EntityId(plotId)))
            {
                continue;
            }

            int cropHandle = i % _content.Crops.Count;
            _world.Add(plotId, new Crop
            {
                CropHandle = cropHandle,
                PlantedTick = 0,
                Stage = i % 3,
                StageProgress = 0,
                Mature = false,
                Harvests = 0,
                Water = 50,
                WateredFromTick = 0,
                WateredUntilTick = StageTicks,
                BonusPrice = 0,
                BonusQuantity = 0,
            });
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
        }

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
            }
            else
            {
                crop.Stage++;
                _world.Set(plot, crop);
                Emit(new CropStageAdvanced(_tick, ++_seq, plot, crop.CropHandle, crop.Stage));
            }
        }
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

    private CommandResult Harvest(HarvestPlot harvest)
    {
        _world.TryGet(harvest.Plot, out Crop crop);
        CropDef def = _content.Crops[crop.CropHandle];
        int units = def.YieldUnits;
        _barn[def.Id] = StockOf(def.Id) + units;
        Emit(new CropHarvested(_tick, ++_seq, harvest.Plot, crop.CropHandle, units, 0, 0, false, EntityId.None));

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
        _barn[def.Id] = StockOf(def.Id) - sell.Units;
        SetGold(_gold + income);
        Emit(new CropSold(_tick, ++_seq, handle, sell.Units, income));
        return CommandResult.Ok(income, EntityId.None, sell.Units);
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
