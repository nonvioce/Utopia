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
}
