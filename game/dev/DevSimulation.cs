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
    private const long ProgressPerTick = RuleUnits.ProgressPerTick / StageTicks;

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

    private readonly DevWorld _world = new();
    private readonly List<ISimEvent> _events = new();
    private readonly List<int> _plotIds = new();
    private readonly Dictionary<string, int> _barn = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _barnSlotIds = new(StringComparer.Ordinal);
    private readonly List<EntityId> _jobs = new();
    private readonly List<WorkerAgent> _workers = new();
    private readonly List<VisitorAgent> _visitors = new();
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
    private int _weatherId;
    private int _weatherHandle = -1;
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
        BuildWorld(content.NewGame.Gold);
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
        _world.Add(_clockId, new SimClock { Tick = _tick, EventSeq = 0 });

        foreach (PlotSlotDef slot in _content.Map.Plots)
        {
            int id = _world.Create();
            _world.Add(id, new Soil { Fallowed = false, FertilityBp = 10000, TilledTick = 0 });
            _world.Add(id, new GridPosition { X = slot.X, Y = slot.Y });
            _plotIds.Add(id);
        }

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
        (string Id, int X, int Y)[] layout =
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

        if (_content.FactoryRecipes.TryGetHandle("mill_flour", out int recipe))
        {
            FactoryRecipeDef def = _content.FactoryRecipes[recipe];
            int job = _world.Create();
            _world.Add(job, new GridPosition { X = 16, Y = 19 });
            _world.Add(job, new FactoryJob
            {
                RecipeHandle = recipe,
                StartTick = _tick,
                EndTick = _tick + def.DurationTicks,
                Done = false,
                Quality = 0,
            });
            _jobs.Add(new EntityId(job));
            Emit(new FactoryJobStarted(0, ++_seq, new EntityId(job), recipe, def.DurationTicks));
        }
    }

    private void BuildAnimals()
    {
        // 畜栏在左下草地 x=1..5 / y=22..26，围栏由表现层按动物包围盒绘制。
        (string Id, int X, int Y)[] layout =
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
                FeedCycles = 2,
                MatureTick = _tick,
                NextProduceTick = _tick + def.ProduceTicks,
            });
            _world.Add(entity, new GridPosition { X = x, Y = y });
        }
    }

    private void BuildInventory()
    {
        (string Id, int Units)[] stock =
        {
            ("carrot", 12),
            ("corn", 8),
            ("pumpkin", 3),
            ("tomato", 6),
            ("egg", 4),
            ("milk", 2),
            ("flour", 1),
        };

        foreach ((string id, int units) in stock)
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
                Quality = 0,
                PriceBonus = 0,
            });
            _barn[id] = units;
            _barnSlotIds[id] = entity;
        }
    }

    private void BuildWorkers()
    {
        // 只走农田四周的道路/草地，不穿建筑、不进水池、不踩畜栏。
        GridPoint[][] paths =
        {
            new[] { new GridPoint(1, 5), new GridPoint(10, 5), new GridPoint(10, 14), new GridPoint(1, 14), new GridPoint(1, 5) },
            new[] { new GridPoint(1, 4), new GridPoint(10, 4), new GridPoint(10, 15), new GridPoint(1, 15), new GridPoint(1, 4) },
            new[] { new GridPoint(0, 5), new GridPoint(10, 5), new GridPoint(10, 14), new GridPoint(0, 14), new GridPoint(0, 5) },
        };

        for (int i = 0; i < paths.Length; i++)
        {
            int entity = _world.Create();
            GridPoint start = paths[i][0];
            _world.Add(entity, new Worker
            {
                WorkerHandle = i,
                Power = 100 + i * 10,
                Brain = 100,
                Satisfaction = 80,
                Stamina = 100,
                StaminaMax = 100,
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
                Path = paths[i],
                PathIndex = 0,
                Phase = "move",
                NextMoveTick = 20 + i * 5,
                LastCell = start,
            });
        }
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
        }

        if (_tick % Calendar.TicksPerHour == 0)
        {
            ApplyWeatherForTick(force: false);
        }

        GrowCrops();
        AdvanceWorkers();
        AdvanceVisitors();
        ProduceAnimals();
        AdvanceFactory();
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
                    agent.Phase = "move";
                    agent.TicksInPhase = 0;
                    worker.Activity = WorkerActivity.Moving;
                    worker.Task = WorkKind.None;
                    worker.Plot = EntityId.None;
                    _world.Set(agent.Entity, worker);
                    Emit(new WorkerTaskCompleted(_tick, ++_seq, agent.Entity, _plotIds.Count > 0 ? new EntityId(_plotIds[i % _plotIds.Count]) : EntityId.None, WorkKind.Grow));
                }

                continue;
            }

            if (lunchHour && agent.LunchDay != _calendar.DayIndex(_tick))
            {
                agent.Phase = "resting";
                agent.TicksInPhase = 0;
                agent.LunchDay = (int)_calendar.DayIndex(_tick);
                worker.Activity = WorkerActivity.Resting;
                _world.Set(agent.Entity, worker);
                Emit(new WorkerAteLunch(_tick, ++_seq, agent.Entity, 0, 20, 1, 1, 5));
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
            if (!_content.Crops.TryGetHandle(def.Product, out int productHandle))
            {
                continue;
            }

            AddToBarn(def.Product, def.YieldUnits);
            animal.NextProduceTick = _tick + Math.Max(1, def.ProduceTicks);
            _world.Set(entity, animal);
            Emit(new AnimalProduced(_tick, ++_seq, animal.AnimalHandle, productHandle, def.YieldUnits, 0));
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

            FactoryRecipeDef recipe = _content.FactoryRecipes[job.RecipeHandle];
            if (_content.Crops.TryGetHandle(recipe.OutputCrop, out int outputHandle))
            {
                AddToBarn(recipe.OutputCrop, recipe.OutputUnits);
                Emit(new FactoryJobCompleted(_tick, ++_seq, jobEntity, job.RecipeHandle, outputHandle, recipe.OutputUnits, job.Quality));
            }

            job.StartTick = _tick;
            job.EndTick = _tick + Math.Max(1, recipe.DurationTicks);
            job.Done = false;
            _world.Set(jobEntity, job);
            Emit(new FactoryJobStarted(_tick, ++_seq, jobEntity, job.RecipeHandle, job.EndTick));
        }
    }

    private void AddToBarn(string cropId, int units)
    {
        int current = StockOf(cropId);
        _barn[cropId] = current + units;
        if (_barnSlotIds.TryGetValue(cropId, out int slotId) && _content.Crops.TryGetHandle(cropId, out int cropHandle))
        {
            _world.Set(slotId, new BarnSlot
            {
                CropHandle = cropHandle,
                Units = current + units,
                Quality = 0,
                PriceBonus = 0,
            });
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
        AddToBarn(def.Id, units);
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
        AddToBarn(def.Id, -sell.Units);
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
