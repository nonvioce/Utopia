using System;
using System.Collections.Generic;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using DomainCombat = SimCore.Domain.CombatCore;
using DomainEntity = SimCore.Domain.EntityCore;
using DomainFarm = SimCore.Domain.FarmCore;
using DomainItem = SimCore.Domain.ItemCore;
using DomainMorality = SimCore.Domain.MoralityCore;
using DomainWorld = SimCore.Domain.WorldCore;


namespace SimCore.Domain.AICore
{
    public sealed partial class AICore : IAIQuery
    {
        /// <summary>向目标走一步(无寻路;ChaseCell 选目标邻域内最近可走格)。</summary>
        private void StepTowards(EntityId id, Cell target)
        {
            if (!_world.Has<CompPosition>(id)) return;
            Cell from = _world.Get<CompPosition>(id).Cell;
            if (from == target) return;
            if (_worldCore.HasPath(id, out Cell goal) && goal == target) return; // 已有路径,勿重算
            _worldCore.OnMoveTo(id, target);
        }

        /// <summary>单实体效用决策(第一版行为集:战斗 > 采集 > 闲逛)。</summary>
        private void TickEntity(EntityId id)
        {
            // M3:小队指令 > 任务队列 > 最大追击距离 > M4 大脑 > 默认行为
            if (TickSquad(id)) return;
            if (TickTask(id)) return;
            if (TryLeashWild(id)) return;
            if (TryGetBrain(id, out BrainDto brain) && TickBrainEntity(id, in brain)) return;

            // 0. 已驯服(M1):跟随主人(>2 格);不战斗/不采集,不攻击玩家
            if (_world.Has<CompTaming>(id))
            {
                EntityId tamer = _world.Get<CompTaming>(id).Tamer;
                if (tamer.IsValid && _entityQuery.IsAlive(tamer))
                {
                    Cell petCell = _world.Get<CompPosition>(id).Cell;
                    Cell tamerCell = _world.Get<CompPosition>(tamer).Cell;
                    if (GridMath.Chebyshev(petCell, tamerCell) > 2)
                        _worldCore.OnMoveTo(id, ChaseCell(petCell, tamerCell));
                    return;
                }
                // 无主(逃逸/主人死亡):按野生行为继续(M1)
            }

            // 1. 战斗效用:玩家在索敌半径内且可攻击(野生怪恒攻击;玩家死亡/移除后停止索敌)
            if (_player.IsValid && _entityQuery.IsAlive(_player))
            {
                Cell myCell = _world.Get<CompPosition>(id).Cell;
                Cell playerCell = _world.Get<CompPosition>(_player).Cell;
                if (GridMath.Chebyshev(myCell, playerCell) <= AggroRadius)
                {
                    _combatCore.OnBasicAttackCommand(id, _player);
                    // M0 修正:追到相邻格而非叠到玩家格(无实体碰撞;相邻格保持战斗距离,
                    // 同时避免表现层两个精灵完全重叠)。固定邻域序,确定性不变。
                    _worldCore.OnMoveTo(id, ChaseCell(myCell, playerCell));
                    return;
                }
            }

            // 2. 采集效用:半径内最近采集物 → 统一走 PublishGather。
            // S3:这里是第二条采集发布路径(自主/兜底行为)。必须与任务路径共用同一入口,
            // 否则工作区门控、目标冷却、工具门控会被绕过(无镐也能采矿石)。
            Cell home = _world.Get<CompPosition>(id).Cell;
            if (FindNearestGatherable(home, out Cell gatherCell))
            {
                PublishGather(id, gatherCell);
                return;
            }

            // 3. 闲逛:原地(第一版:无随机游走,防噪声)
        }

        /// <summary>
        /// 野生怪最大追击距离(data/races/*.json 的 max_chase_distance,距 CompAI 巢穴格)。
        /// 返回 true = 已超出,本 tick 改为返回巢穴(不再攻击/追击)。
        /// 驯服宠物、NPC、有队长的单位不受此限制。
        /// </summary>
        private bool TryLeashWild(EntityId id)
        {
            if (_world.Has<CompTaming>(id)) return false;
            if (_world.Has<CompNpc>(id) && _world.Get<CompNpc>(id).Role != NpcRoles.None) return false;
            if (!_world.Has<CompAI>(id) || !_world.Has<CompPosition>(id)) return false;
            int maxDistance = MaxChaseDistanceOf(id);
            if (maxDistance <= 0) return false;
            ref CompAI ai = ref _world.Get<CompAI>(id);
            Cell pos = _world.Get<CompPosition>(id).Cell;
            var home = new Cell(ai.HomeX, ai.HomeY);
            if (GridMath.Chebyshev(pos, home) <= maxDistance) return false;
            StepTowards(id, home);
            return true;
        }

        private int MaxChaseDistanceOf(EntityId id)
        {
            ushort race = _entityQuery.RaceOf(id);
            if (race == 0 || !_content.TryGetRace(race, out RaceDto dto)) return 0;
            return dto.MaxChaseDistance;
        }

        /// <summary>小队指令执行(跟随/停留/攻击/移动)。返回 true = 本 tick 已接管。</summary>
        private bool TickSquad(EntityId id)
        {
            if (!_world.Has<CompSquad>(id)) return false;
            ref CompSquad squad = ref _world.Get<CompSquad>(id);
            if (!squad.Leader.IsValid || !_entityQuery.IsAlive(squad.Leader)) return false;
            Cell pos = _world.Get<CompPosition>(id).Cell;
            switch (squad.Order)
            {
                case 0: // 跟随
                    Cell leaderCell = _world.Get<CompPosition>(squad.Leader).Cell;
                    if (GridMath.Chebyshev(pos, leaderCell) > 2) StepTowards(id, leaderCell);
                    return true;
                case 1: // 停留
                    return true;
                case 2: // 攻击
                    if (squad.Target.IsValid && _entityQuery.IsAlive(squad.Target))
                    {
                        Cell targetCell = _world.Get<CompPosition>(squad.Target).Cell;
                        if (GridMath.Chebyshev(pos, targetCell) <= 1)
                            _combatCore.OnBasicAttackCommand(id, squad.Target);
                        else StepTowards(id, targetCell);
                    }
                    else
                    {
                        EntityId hostile = FindNearestHostile(id, 8);
                        if (hostile.IsValid)
                        {
                            squad.Target = hostile;
                            Cell tc = _world.Get<CompPosition>(hostile).Cell;
                            if (GridMath.Chebyshev(pos, tc) <= 1) _combatCore.OnBasicAttackCommand(id, hostile);
                            else StepTowards(id, tc);
                        }
                    }
                    return true;
                case 3: // 移动到格
                    var goal = new Cell(squad.TargetX, squad.TargetY);
                    if (GridMath.Chebyshev(pos, goal) > 0) StepTowards(id, goal);
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>任务队列执行(采集/农活/战斗/守卫)。返回 true = 已接管。</summary>
        private bool TickTask(EntityId id)
        {
            if (!_world.Has<CompTaskQueue>(id)) return false;
            ref CompTaskQueue queue = ref _world.Get<CompTaskQueue>(id);
            if (queue.Count == 0) return false;
            ushort type = (ushort)(queue.TaskRefs[0] >> 24);

            switch (type)
            {
                case TaskTypes.Gather: return TickGatherTask(id, ref queue, type);
                case TaskTypes.Farm: return TickFarmTask(id, ref queue, type);
                case TaskTypes.Combat:
                case TaskTypes.Guard: return TickCombatTask(id, type);
                default: return false;
            }
        }

        /// <summary>采集任务:B2a 只接工作区内的目标;无区/区外丢弃并计数。</summary>
        private bool TickGatherTask(EntityId id, ref CompTaskQueue queue, ushort type)
        {
            Cell pos = _world.Get<CompPosition>(id).Cell;
            bool explicitTask = queue.Count > 0 && queue.Priorities[0] > 0;
            bool found = FindNearestGatherable(pos, out Cell gatherCell, GatherSearchRadius, id);
            if (!found)
            {
                // 「有无候选」按搜索半径判定(§3.2):工作区内、感知半径外 = 世界状态
                // 「找不到」,不是「被占」。显式任务立即以 NoTarget 终止;自动任务保留
                // 原有「工作区内有目标就等」口径(不改 B2b-1 基线)。
                bool hasCandidate = explicitTask
                    ? HasUsableGatherableNear(id, pos)
                    : HasUsableGatherableInWorkArea(id);
                if (hasCandidate)
                {
                    // 半径内有候选但全被队友预留 → 每次决策计一次尝试,达上限后由入口
                    // 预算判定带 TargetOccupied 终止。
                    NoteExplicitAttempt(id, ExplicitDropReasons.TargetOccupied);
                    return true;
                }
                // 搜索半径内已无可取用目标(含被放弃的永久失败格):显式任务立即终止,
                // 自动任务也先放弃,让 TickFarmer 接着干农活(长冷却到期后会重新派发)。
                // 失败必须带非 0 原因(0 = 未分类/成功;Success=false + Reason=0 自相矛盾)。
                ReleaseCell(id);
                NoteWork(id, accepted: false);
                DropTask(id, ref queue, type, success: false, ExplicitDropReasons.NoTarget);
                return false;
            }
            // §4.3 ③:记下显式任务的当前目标格(安全点判定移动目标归属)。
            NoteExplicitTarget(id, gatherCell, explicitTask);
            // 选目标即登记占用(走到再采,防 4 名队友同 tick 抢同一格)。
            switch (PublishGather(id, gatherCell, explicitTask))
            {
                case GatherPublishResult.Occupied:
                    NoteExplicitAttempt(id, ExplicitDropReasons.TargetOccupied);
                    break;
                case GatherPublishResult.Unreachable:
                    NoteExplicitAttempt(id, ExplicitDropReasons.Unreachable);
                    break;
                case GatherPublishResult.Cooling:
                    // 冷却等待是上一次失败的延续:消耗尝试次数,但不覆盖失败原因。
                    NoteExplicitAttempt(id, ExplicitDropReasons.None);
                    break;
                case GatherPublishResult.NoTool:
                    NoteExplicitAttempt(id, ExplicitDropReasons.NoTool);
                    break;
                case GatherPublishResult.ToolTier:
                    NoteExplicitAttempt(id, ExplicitDropReasons.ToolTier);
                    break;
            }
            return true;
        }

        /// <summary>农活任务:B2a 只接工作区内的地块;无区/区外丢弃并计数。</summary>
        private bool TickFarmTask(EntityId id, ref CompTaskQueue queue, ushort type)
        {
            Cell pos = _world.Get<CompPosition>(id).Cell;
            bool explicitTask = queue.Count > 0 && queue.Priorities[0] > 0;
            EntityId owner = id;
            if (_world.Has<CompTaming>(id)) owner = _world.Get<CompTaming>(id).Tamer;
            EntityId areaOwner = _worldCore.TryGetWorkAreaOf(id, out DomainWorld.WorkAreaView area)
                ? area.Owner : default;
            int plotId = 0;
            Cell plotCell = default;
            EntityId plotOwner = default;
            bool mature = false;
            for (int p = 0; p < _farm.PlotCount; p++)
            {
                DomainFarm.PlotView plot = _farm.GetPlotAt(p);
                // B2b:区内地块归属本人/主人或工作区主人(玩家)都算作业面。
                if (!IsWorkPlotOwner(plot.Owner, owner, areaOwner)) continue;
                // B2a:区域外的地块不接活。
                if (!_worldCore.IsCellInWorkAreaOf(id, plot.Cell)) continue;
                if (IsReservedByOther(id, plot.Cell)) continue;
                if (plot.Mature)
                {
                    plotId = plot.PlotId; plotCell = plot.Cell; plotOwner = plot.Owner;
                    mature = true; break;
                }
                if (plotId == 0 && plot.Moisture.Raw < Fp32.FromRatio(1, 4).Raw)
                { plotId = plot.PlotId; plotCell = plot.Cell; plotOwner = plot.Owner; }
            }
            if (plotId == 0)
            {
                // 失败必须带非 0 原因(0 = 未分类/成功;Success=false + Reason=0 自相矛盾)。
                NoteWork(id, accepted: false);
                DropTask(id, ref queue, type, success: false, ExplicitDropReasons.NoTarget);
                return false;
            }
            // §4.3 ③:显式农活任务的目标格(安全点判定移动目标归属)。
            NoteExplicitTarget(id, plotCell, explicitTask);
            if (!TryReserveCell(id, plotCell)) return true;
            if (!MoveToWorkTarget(id, plotCell, type, 3)) return true;
            NoteWork(id, accepted: true);
            if (mature)
            {
                // 玩家名下的地:主人为执行者(产出归主人、不触发偷窃上报),模式 1 免距离校验。
                EntityId actor = plotOwner == owner ? owner : plotOwner;
                var harvest = new DomainFarm.HarvestPayload(plotId,
                    actor == owner ? (byte)0 : (byte)1);
                uint hh = _arena.Alloc(harvest);
                _bus.Publish(SimEvent.Directed(EventIds.HarvestRequest, actor, actor, Fp32.Zero, hh));
                ClearExplicitAttempts(id, explicitTask); // 生产动作 = 有进展(§3.3,仅显式农活任务)
            }
            else
            {
                var water = new DomainFarm.WaterPayload(plotId, Fp32.FromRatio(2, 5), 1);
                uint wh = _arena.Alloc(water);
                _bus.Publish(SimEvent.Directed(EventIds.WaterRequest, owner, owner, Fp32.Zero, wh));
                ClearExplicitAttempts(id, explicitTask); // 生产动作 = 有进展(§3.3,仅显式农活任务)
            }
            NoteTargetSuccess(plotCell);
            ReleaseCell(id);
            return true;
        }

        /// <summary>战斗/守卫任务。</summary>
        private bool TickCombatTask(EntityId id, ushort type)
        {
            Cell pos = _world.Get<CompPosition>(id).Cell;
            EntityId hostile = FindNearestHostile(id, type == TaskTypes.Guard ? 4 : 8);
            if (hostile.IsValid)
            {
                Cell tc = _world.Get<CompPosition>(hostile).Cell;
                if (GridMath.Chebyshev(pos, tc) <= 1) _combatCore.OnBasicAttackCommand(id, hostile);
                else StepTowards(id, tc);
            }
            return true;
        }

        /// <summary>最近敌对实体(排除自己/主人/驯服宠物/玩家)。</summary>
        private EntityId FindNearestHostile(EntityId self, int range)
        {
            EntityId owner = _world.Has<CompTaming>(self) ? _world.Get<CompTaming>(self).Tamer : default;
            int count = _world.Count<CompPosition, CompStats>();
            if (count == 0) return default;
            EntityId[] ids = new EntityId[count];
            int n = _world.QueryInto<CompPosition, CompStats>(ids);
            Cell pos = _world.Get<CompPosition>(self).Cell;
            EntityId best = default;
            int bestDist = range + 1;
            for (int i = 0; i < n; i++)
            {
                EntityId other = ids[i];
                if (other == self || other == _player || other == owner) continue;
                if (_world.Has<CompTaming>(other)) continue;
                if (_world.Has<CompNpc>(other) && _world.Get<CompNpc>(other).Role != NpcRoles.None) continue;
                if (!_entityQuery.IsAlive(other)) continue;
                int d = GridMath.Chebyshev(pos, _world.Get<CompPosition>(other).Cell);
                if (d < bestDist) { bestDist = d; best = other; }
            }
            return best;
        }

        /// <summary>
        /// 追击落点(03 §3.10 移动;M0 无实体碰撞):选目标 8 邻域内离自己最近的
        /// 已加载且不阻挡的格;全被挡时回落到目标格(极端地形)。固定邻域序,确定性。
        /// </summary>
        private Cell ChaseCell(Cell from, Cell to)
        {
            if (from == to) return to;
            Span<Cell> neighbors = stackalloc Cell[8];
            int n = GridMath.Neighbors8(to, neighbors);
            Cell best = from; // 全被挡:原地停留,避免叠进目标格
            int bestDist = int.MaxValue;
            for (int i = 0; i < n; i++)
            {
                Cell c = neighbors[i];
                if (!_worldQuery.IsCellLoaded(c)) continue;
                if (DomainWorld.WorldCore.IsBlocked(_worldQuery.GetBlock(c))) continue;
                int d = GridMath.Chebyshev(from, c);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = c;
                }
            }
            return best;
        }

        /// <summary>半径内最近采集物(螺旋序扫描,确定性;经 IGatherQuery 语义——地形 ID 反查)。</summary>
        private bool FindNearestGatherable(Cell home, out Cell found)
            => FindNearestGatherable(home, out found, GatherSearchRadius);

        private bool FindNearestGatherable(Cell home, out Cell found, int radius, EntityId worker = default)
        {
            found = default;
            int limit = Math.Clamp(radius, 1, 32);
            // r=0:允许把脚下这一格也当作目标——走向目标时可能正好停在采集物格上,
            // 旧实现从 r=1 起扫,队友会站在树上/矿脉上却「看不见」它(冷却期满后也不重试)。
            for (int r = 0; r <= limit; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        var c = new Cell(home.X + dx, home.Y + dy);
                        // B2a:队友只接受工作区内的采集目标(宠物/怪物不受门控,B2b 仍走占用/冷却)。
                        if (worker.IsValid && IsWorkGated(worker)
                            && !_worldCore.IsCellInWorkAreaOf(worker, c)) continue;
                        // B2b:跳过他人已占用的目标。
                        if (worker.IsValid && IsReservedByOther(worker, c)) continue;
                        // B2b:跳过「已放弃」的格(连续失败达阈值且长冷却未过)。短期冷却
                        // 仍允许选中——那 60 tick 的等待正是连续失败累计的机会;但放弃之后
                        // 必须改去区内其它目标,否则永久失败的最近格会把队友钉在原地。
                        if (IsTargetSkipped(c)) continue;
                        if (_content.GatherableOfTerrain(_worldQuery.GetBlock(c)) != 0)
                        {
                            found = c;
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        // ==================== IAIQuery 实现 ====================

        public bool HasTask(EntityId id, ushort taskType)
        {
            if (!_world.Has<CompTaskQueue>(id)) return false;
            ref CompTaskQueue queue = ref _world.Get<CompTaskQueue>(id);
            for (int i = 0; i < queue.Count; i++)
                if ((queue.TaskRefs[i] >> 24) == taskType) return true;
            return false;
        }

        public byte ScheduleState(EntityId id)
        {
            return _world.Has<CompAI>(id) ? _world.Get<CompAI>(id).ScheduleState : (byte)0;
        }

        public ushort FirstTask(EntityId id)
        {
            if (!_world.Has<CompTaskQueue>(id)) return TaskTypes.Idle;
            ref CompTaskQueue queue = ref _world.Get<CompTaskQueue>(id);
            return queue.Count == 0 ? TaskTypes.Idle : (ushort)(queue.TaskRefs[0] >> 24);
        }

        public byte SquadOrder(EntityId id)
        {
            if (!_world.Has<CompSquad>(id)) return 0xFF;
            return _world.Get<CompSquad>(id).Leader.IsValid ? _world.Get<CompSquad>(id).Order : (byte)0xFF;
        }

        public EntityId SquadLeader(EntityId id)
        {
            if (_world.Has<CompSquad>(id))
            {
                EntityId leader = _world.Get<CompSquad>(id).Leader;
                if (leader.IsValid) return leader;
            }
            foreach (KeyValuePair<EntityId, List<EntityId>> kv in _squads)
                for (int i = 0; i < kv.Value.Count; i++)
                    if (kv.Value[i] == id) return kv.Key;
            return default;
        }
    }
}
