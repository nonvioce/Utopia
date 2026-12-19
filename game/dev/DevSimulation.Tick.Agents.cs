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
}
