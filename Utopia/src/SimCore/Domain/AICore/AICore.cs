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
    /// <summary>AI 查询接口(04 §4.11):任务/作息/小队只读视图。</summary>
    public interface IAIQuery
    {
        /// <summary>是否持有某类型任务。</summary>
        bool HasTask(EntityId id, ushort taskType);

        /// <summary>作息状态(0 劳作 / 1 归家 / 2 守卫)。</summary>
        byte ScheduleState(EntityId id);

        /// <summary>小队队长(0 = 无)。</summary>
        EntityId SquadLeader(EntityId id);

        /// <summary>任务队列首个任务类型(无 = Idle;M3 表现层)。</summary>
        ushort FirstTask(EntityId id);

        /// <summary>小队指令(无小队 = 0xFF;M3 表现层)。</summary>
        byte SquadOrder(EntityId id);
    }

    /// <summary>任务类型常量(04 §4.11 任务表;第一版内置)。</summary>
    public static class TaskTypes
    {
        public const ushort Idle = 0;
        public const ushort Combat = 1;
        public const ushort Gather = 2;
        public const ushort Farm = 3;
        public const ushort Guard = 4;
    }

    /// <summary>效用动作(M4;CompUtility.Weights 的固定下标)。</summary>
    public enum UtilityAction : byte
    {
        Combat = 0,
        Guard = 1,
        Farm = 2,
        Gather = 3,
        Flee = 4,
        Wander = 5,
        Count = 6,
    }

    /// <summary>
    /// AICore(04 §4.11):效用决策、任务队列、作息、寻路任务、小队指令。
    ///
    /// <para><b>顺位 4</b>(Gathering 之后):分桶节流 index%10,每实体每 K=10 tick 评估一次
    /// 效用(CompUtility 固定权重序),选择任务 → 生成 C1 命令等价动作
    /// (MoveTo/CastSkill/BasicAttack/TradeAction/Eat…;域间协作一律走事件请求)。</para>
    ///
    /// <para><b>第一版行为集</b>:野生怪物 = 追击攻击 6 格内玩家;驯服宠物 = 跟随主人 +
    /// 采集最近采集物(0x1C0);NPC 作息 = 夜晚归家(第一版:无城镇,原地守卫)。</para>
    ///
    /// <para><b>M0 替代</b>:本模块替代 SimEngine.TickM0MonsterScript(04 §4.10 M0 子集
    /// "测试怪物由固定脚本命令驱动"——AICore 以效用决策取代)。</para>
    /// </summary>
    public sealed partial class AICore : IAIQuery
    {
        /// <summary>效用评估周期(tick)。</summary>
        public const int UtilityInterval = 10;

        /// <summary>攻击索敌半径(格,第一版)。</summary>
        public const int AggroRadius = 6;

        /// <summary>采集搜索半径(格,第一版)。</summary>
        public const int GatherSearchRadius = 8;

        /// <summary>单个农民同时拥有/照料的地块上限(避免开局在出生点附近自动种一大片)。</summary>
        public const int MaxNpcFarmPlots = 4;

        // ==================== 依赖 ====================

        private readonly IWorld _world;
        private readonly IEventBus _bus;
        private readonly TickArena _arena;
        private readonly IContent _content;
        private readonly DomainEntity.IEntityQuery _entityQuery;
        private readonly DomainWorld.IWorldQuery _worldQuery;
        private readonly DomainWorld.WorldCore _worldCore;
        private readonly DomainCombat.CombatCore _combatCore;
        private readonly DomainFarm.IFarmQuery _farm;
        private readonly DomainItem.IItemQuery _items;
        private readonly DomainMorality.IMoralityQuery _morality;

        /// <summary>玩家实体(索敌基准;SimEngine 开档后设置)。</summary>
        private EntityId _player;

        /// <summary>小队表:队长 → 队员列表(玩家/ NPC 队长共用)。</summary>
        private readonly Dictionary<EntityId, List<EntityId>> _squads = new Dictionary<EntityId, List<EntityId>>();

        /// <summary>NPC 队长下次下达指令 tick(节流;M4 劳动/小队)。</summary>
        private readonly Dictionary<EntityId, ulong> _leaderNextOrderTick = new Dictionary<EntityId, ulong>();

        /// <summary>B2a 观测:队友实际接活(已发出生产动作)次数。</summary>
        private readonly Dictionary<EntityId, int> _workAccepted = new Dictionary<EntityId, int>();

        /// <summary>B2a 观测:队友因工作区门控被拒的取活次数。</summary>
        private readonly Dictionary<EntityId, int> _workRejected = new Dictionary<EntityId, int>();

        private ulong _tick;

        public AICore(IWorld world, IEventBus bus, TickArena arena, IContent content,
            DomainEntity.IEntityQuery entityQuery, DomainWorld.IWorldQuery worldQuery,
            DomainWorld.WorldCore worldCore, DomainCombat.CombatCore combatCore,
            DomainFarm.IFarmQuery farm, DomainItem.IItemQuery items, DomainMorality.IMoralityQuery morality)
        {
            _world = world;
            _bus = bus;
            _arena = arena;
            _content = content;
            _entityQuery = entityQuery;
            _worldQuery = worldQuery;
            _worldCore = worldCore;
            _combatCore = combatCore;
            _farm = farm;
            _items = items;
            _morality = morality;
        }

        /// <summary>每 tick 起始由 SimEngine 调用(时钟口径)。</summary>
        public void BeginTick(ulong tick) => _tick = tick;

        /// <summary>设置玩家实体(索敌/跟随基准)。</summary>
        public void SetPlayer(EntityId player) => _player = player;

        /// <summary>清空瞬态状态(读档重建前;M1)。</summary>
        public void ResetForLoad()
        {
            _squads.Clear();
            _leaderNextOrderTick.Clear();
            _workAccepted.Clear();
            _workRejected.Clear();
            _player = default;
        }

        /// <summary>B2a 观测:队友实际接活次数(生产动作已发出)。</summary>
        public int WorkAcceptedCount(EntityId id)
            => _workAccepted.TryGetValue(id, out int n) ? n : 0;

        /// <summary>B2a 观测:队友因工作区门控被拒的取活次数。</summary>
        public int WorkRejectedCount(EntityId id)
            => _workRejected.TryGetValue(id, out int n) ? n : 0;

        /// <summary>记录一次工作区门控结果(只统计有角色 NPC,玩家/宠物/怪物不计)。</summary>
        private void NoteWork(EntityId id, bool accepted)
        {
            if (!_world.Has<CompNpc>(id)) return;
            if (_world.Get<CompNpc>(id).Role == NpcRoles.None) return;
            Dictionary<EntityId, int> map = accepted ? _workAccepted : _workRejected;
            map.TryGetValue(id, out int n);
            map[id] = n + 1;
        }

        // ==================== 请求处理(装配期注册) ====================

        /// <summary>0x190 TaskAssignRequest:任务受 brain/驯服度允许(任务队列容量 8)。</summary>
        public void OnTaskAssignRequest(in SimEvent ev)
        {
            EntityId target = ev.Target;
            if (!_entityQuery.IsAlive(target)) return;
            if (!_world.Has<CompTaskQueue>(target))
            {
                _world.Add(target, new CompTaskQueue());
            }
            var payload = _arena.GetRef<TaskAssignPayload>(ev.Payload);
            ref CompTaskQueue queue = ref _world.Get<CompTaskQueue>(target);
            if (queue.Count >= Buf8<uint>.Capacity)
            {
                SimLog.Debug($"0x190 拒绝:{target} 任务队列满");
                return;
            }
            // M4:按优先级降序插入(同优先级保持插入顺序,确定性)。
            uint packed = (uint)(payload.TaskType << 24) | (payload.Target.Value & 0x00FFFFFF);
            int pos = queue.Count;
            for (int i = 0; i < queue.Count; i++)
            {
                if (queue.Priorities[i] < payload.Priority) { pos = i; break; }
            }
            for (int j = queue.Count; j > pos; j--)
            {
                queue.TaskRefs[j] = queue.TaskRefs[j - 1];
                queue.Priorities[j] = queue.Priorities[j - 1];
            }
            queue.TaskRefs[pos] = packed;
            queue.Priorities[pos] = payload.Priority;
            queue.Count++;
        }

        /// <summary>任务失败回滚:移除队首任务并广播 0x198(success=false)。</summary>
        private void DropTask(EntityId worker, ref CompTaskQueue queue, ushort type, bool success)
        {
            if (queue.Count == 0) return;
            for (int i = 0; i < queue.Count - 1; i++)
            {
                queue.TaskRefs[i] = queue.TaskRefs[i + 1];
                queue.Priorities[i] = queue.Priorities[i + 1];
            }
            queue.Count--;
            var done = new TaskResultPayload(type, worker, success);
            uint h = _arena.Alloc(done);
            _bus.Publish(SimEvent.Broadcast(EventIds.TaskCompleted, worker, worker,
                success ? Fp32.One : Fp32.Zero, h));
        }

        /// <summary>0x191 SquadOrderRequest:队长(Source)向成员(Target)下达跟随/停留/攻击指令。</summary>
        public void OnSquadOrderRequest(in SimEvent ev)
        {
            EntityId member = ev.Target;
            EntityId leader = ev.Source;
            if (!_entityQuery.IsAlive(member) || !_entityQuery.IsAlive(leader)) return;
            var payload = _arena.GetRef<SquadOrderPayload>(ev.Payload);
            if (!_world.Has<CompSquad>(member)) return;

            ref CompSquad squad = ref _world.Get<CompSquad>(member);
            squad.Leader = leader;
            squad.Order = payload.Order;
            squad.Target = payload.Target;
            if (payload.Order == 3 && _world.Has<CompPosition>(member))
            {
                // 显式目标格优先(M4);否则取 Target 实体所在格。
                if (payload.HasTargetCell)
                {
                    squad.TargetX = (short)payload.TargetCell.X;
                    squad.TargetY = (short)payload.TargetCell.Y;
                }
                else if (payload.Target.IsValid && _world.Has<CompPosition>(payload.Target))
                {
                    Cell c = _world.Get<CompPosition>(payload.Target).Cell;
                    squad.TargetX = (short)c.X;
                    squad.TargetY = (short)c.Y;
                }
            }
            if (!_squads.TryGetValue(leader, out List<EntityId>? members))
                _squads[leader] = members = new List<EntityId>();
            if (!members.Contains(member)) members.Add(member);

            var done = new TaskResultPayload((ushort)TaskTypes.Guard, member, true);
            uint h = _arena.Alloc(done);
            _bus.Publish(SimEvent.Broadcast(EventIds.TaskCompleted, leader, member, Fp32.One, h));
        }

        // ==================== tick 逻辑(顺位 4,02 §2.8) ====================

        /// <summary>分桶节流效用评估:每实体每 K tick 一次,任务选择 → 动作生成。</summary>
        public void Tick()
        {
            int count = _world.Count<CompAI, CompPosition>();
            if (count == 0) return;
            EntityId[] entities = new EntityId[count];
            int q = _world.QueryInto<CompAI, CompPosition>(entities);

            for (int i = 0; i < q; i++)
            {
                EntityId id = entities[i];
                if (id == _player) continue; // 玩家不归 AI
                if (!_entityQuery.IsAlive(id)) continue;
                if (id.Value % UtilityInterval != _tick % UtilityInterval) continue; // 分桶节流

                if (_world.Has<CompNpc>(id) && _world.Get<CompNpc>(id).Role != NpcRoles.None)
                {
                    // 离场 NPC 暂停(玩家模拟半径 ∪ 常加载区块);常加载让远方的农户/守卫继续工作。
                    if (!_worldQuery.IsCellSimulated(_world.Get<CompPosition>(id).Cell)) continue;
                    TickNpc(id);
                    continue;
                }
                TickEntity(id);
            }
        }

        // ==================== M4 效用 AI / 脑表 / vision ====================

        private bool TryGetBrain(EntityId id, out BrainDto brain)
        {
            brain = default;
            if (!_world.Has<CompAI>(id)) return false;
            ushort brainRef = _world.Get<CompAI>(id).BrainRef;
            return brainRef != 0 && _content.TryGetBrain(brainRef, out brain);
        }

        private void EnsureUtility(EntityId id, in BrainDto brain)
        {
            if (!_world.Has<CompUtility>(id)) return;
            ref CompUtility utility = ref _world.Get<CompUtility>(id);
            for (int i = 0; i < (int)UtilityAction.Count; i++)
                utility.Weights[i] = i < brain.Weights.Length ? brain.Weights[i] : 0;
            utility.Count = (byte)UtilityAction.Count;
        }

        private static int WeightOf(in BrainDto brain, UtilityAction action)
        {
            int i = (int)action;
            return i >= 0 && i < brain.Weights.Length ? brain.Weights[i] : 0;
        }

        private static int VisionOf(in BrainDto brain, int fallback)
            => brain.VisionRadius > 0 ? brain.VisionRadius : fallback;

        /// <summary>NPC 大脑:按权重在 守卫/战斗/农活/采集/逃跑/驻守 间选择。</summary>
        private bool TickNpcBrain(EntityId id, in BrainDto brain, in CompNpc npc, Cell home)
        {
            EnsureUtility(id, in brain);
            Cell pos = _world.Get<CompPosition>(id).Cell;
            int vision = VisionOf(in brain, AggroRadius);
            // 敌视只影响视野内的目标:否则 NPC 会选守卫/战斗却因超出 AggroRadius 原地发呆。
            bool hostile = IsPlayerHostileTo(id) && _player.IsValid && _entityQuery.IsAlive(_player)
                && GridMath.Chebyshev(pos, _world.Get<CompPosition>(_player).Cell) <= vision;

            int farmScore = 0, plotId = 0;
            Cell plotCell = default;
            bool mature = false;
            if (WeightOf(in brain, UtilityAction.Farm) > 0
                && FindOwnedPlot(id, vision, out plotId, out plotCell, out mature))
                farmScore = WeightOf(in brain, UtilityAction.Farm);

            int gatherScore = 0;
            Cell gatherCell = default;
            if (WeightOf(in brain, UtilityAction.Gather) > 0
                && FindNearestGatherable(pos, out gatherCell, vision, id))
                gatherScore = WeightOf(in brain, UtilityAction.Gather);

            int guardScore = hostile && WeightOf(in brain, UtilityAction.Guard) > 0
                ? WeightOf(in brain, UtilityAction.Guard) : 0;
            int combatScore = hostile && WeightOf(in brain, UtilityAction.Combat) > 0
                ? WeightOf(in brain, UtilityAction.Combat) : 0;
            int fleeScore = hostile && WeightOf(in brain, UtilityAction.Flee) > 0
                && _entityQuery.HpPct(id).Raw < Fp32.FromRatio(3, 10).Raw
                    ? WeightOf(in brain, UtilityAction.Flee) : 0;
            int wanderScore = WeightOf(in brain, UtilityAction.Wander);

            int best = 0;
            UtilityAction action = UtilityAction.Wander;
            Consider(UtilityAction.Combat, combatScore, ref best, ref action);
            Consider(UtilityAction.Guard, guardScore, ref best, ref action);
            Consider(UtilityAction.Farm, farmScore, ref best, ref action);
            Consider(UtilityAction.Gather, gatherScore, ref best, ref action);
            Consider(UtilityAction.Flee, fleeScore, ref best, ref action);
            Consider(UtilityAction.Wander, wanderScore, ref best, ref action);
            if (best <= 0) return false; // 全 0 = 回退旧角色行为

            switch (action)
            {
                case UtilityAction.Combat:
                case UtilityAction.Guard:
                    TickGuard(id, pos);
                    return true;
                case UtilityAction.Farm:
                    TickFarmer(id);
                    return true;
                case UtilityAction.Gather:
                    PublishGather(id, gatherCell);
                    return true;
                case UtilityAction.Flee:
                    MoveAwayFrom(id, _world.Get<CompPosition>(_player).Cell);
                    return true;
                default:
                    if (GridMath.Chebyshev(pos, home) > 1) StepTowards(id, home);
                    return true;
            }
        }

        /// <summary>非 NPC 大脑:战斗/采集/逃跑/驻守(全 0 = 回退旧行为)。</summary>
        private bool TickBrainEntity(EntityId id, in BrainDto brain)
        {
            EnsureUtility(id, in brain);
            Cell pos = _world.Get<CompPosition>(id).Cell;
            int vision = VisionOf(in brain, AggroRadius);

            EntityId hostile = default;
            Cell hostileCell = default;
            if (_world.Has<CompTaming>(id))
            {
                hostile = FindNearestHostile(id, vision);
                if (hostile.IsValid) hostileCell = _world.Get<CompPosition>(hostile).Cell;
            }
            else if (_player.IsValid && _entityQuery.IsAlive(_player))
            {
                Cell playerCell = _world.Get<CompPosition>(_player).Cell;
                if (GridMath.Chebyshev(pos, playerCell) <= vision)
                {
                    hostile = _player;
                    hostileCell = playerCell;
                }
            }

            int combatScore = hostile.IsValid && WeightOf(in brain, UtilityAction.Combat) > 0
                ? WeightOf(in brain, UtilityAction.Combat) : 0;
            int gatherScore = 0;
            Cell gatherCell = default;
            if (WeightOf(in brain, UtilityAction.Gather) > 0
                && FindNearestGatherable(pos, out gatherCell, vision))
                gatherScore = WeightOf(in brain, UtilityAction.Gather);
            int fleeScore = hostile.IsValid && WeightOf(in brain, UtilityAction.Flee) > 0
                && _entityQuery.HpPct(id).Raw < Fp32.FromRatio(3, 10).Raw
                    ? WeightOf(in brain, UtilityAction.Flee) : 0;
            int wanderScore = WeightOf(in brain, UtilityAction.Wander);

            int best = 0;
            UtilityAction action = UtilityAction.Wander;
            Consider(UtilityAction.Combat, combatScore, ref best, ref action);
            Consider(UtilityAction.Gather, gatherScore, ref best, ref action);
            Consider(UtilityAction.Flee, fleeScore, ref best, ref action);
            Consider(UtilityAction.Wander, wanderScore, ref best, ref action);
            if (best <= 0) return false;

            switch (action)
            {
                case UtilityAction.Combat:
                    if (GridMath.Chebyshev(pos, hostileCell) <= 1)
                        _combatCore.OnBasicAttackCommand(id, hostile);
                    else StepTowards(id, hostileCell);
                    return true;
                case UtilityAction.Gather:
                    PublishGather(id, gatherCell);
                    return true;
                case UtilityAction.Flee:
                    MoveAwayFrom(id, hostileCell);
                    return true;
                default:
                    return true; // 驻守/原地
            }
        }

        private static void Consider(UtilityAction candidate, int score, ref int best, ref UtilityAction chosen)
        {
            if (score > best)
            {
                best = score;
                chosen = candidate;
            }
        }

        /// <summary>守卫/敌对 NPC:玩家道德或派系声望是否敌视。</summary>
        private bool IsPlayerHostileTo(EntityId npcId)
        {
            if (!_player.IsValid || !_entityQuery.IsAlive(_player)) return false;
            if (_morality.State(_player) >= DomainMorality.MoralityState.Hostile) return true;
            if (_world.Has<CompNpc>(npcId))
            {
                ushort factionRef = _world.Get<CompNpc>(npcId).FactionRef;
                if (factionRef != 0 && _morality.IsFactionHostile(_player, factionRef)) return true;
            }
            return false;
        }

        private void PublishGather(EntityId id, Cell cell)
        {
            Cell pos = _world.Get<CompPosition>(id).Cell;
            if (GridMath.Chebyshev(pos, cell) <= 2)
            {
                NoteWork(id, accepted: true);
                var payload = new GatherPayload(cell, GatherPayload.AutoTool);
                uint h = _arena.Alloc(payload);
                _bus.Publish(SimEvent.Directed(EventIds.GatherRequest, id, default, Fp32.Zero, h));
            }
            else StepTowards(id, cell);
        }

        private void MoveAwayFrom(EntityId id, Cell threat)
        {
            Cell pos = _world.Get<CompPosition>(id).Cell;
            int dx = Math.Sign(pos.X - threat.X);
            int dy = Math.Sign(pos.Y - threat.Y);
            if (dx == 0 && dy == 0) dx = 1;
            StepTowards(id, new Cell(pos.X + dx * 2, pos.Y + dy * 2));
        }

        /// <summary>距实体 vision 内最近的自有地块(优先成熟);用于 NPC 农活评分。</summary>
        private bool FindOwnedPlot(EntityId id, int vision, out int plotId, out Cell cell, out bool mature)
        {
            EntityId owner = _world.Has<CompTaming>(id) ? _world.Get<CompTaming>(id).Tamer : id;
            plotId = 0;
            cell = default;
            mature = false;
            Cell pos = _world.Get<CompPosition>(id).Cell;
            for (int i = 0; i < _farm.PlotCount; i++)
            {
                DomainFarm.PlotView plot = _farm.GetPlotAt(i);
                if (plot.Owner != owner || plot.CropId == 0) continue;
                // B2a:区域外的地块不进入评分(无工作区 = 无目标)。
                if (!_worldCore.IsCellInWorkAreaOf(id, plot.Cell)) continue;
                if (GridMath.Chebyshev(pos, plot.Cell) > vision) continue;
                if (plot.Mature) { plotId = plot.PlotId; cell = plot.Cell; mature = true; return true; }
                if (plotId == 0) { plotId = plot.PlotId; cell = plot.Cell; mature = false; }
            }
            return plotId != 0;
        }

        /// <summary>M4 作息:有 schedules 数据按工作时段;无数据沿用昼夜。</summary>
        private bool IsWorkTime(byte npcRole)
        {
            ushort scheduleRef = _content.ScheduleForRole(npcRole);
            if (scheduleRef != 0 && _content.TryGetSchedule(scheduleRef, out ScheduleDto schedule))
            {
                int tod = Calendar.TickOfDay(_tick);
                if (schedule.WorkStartTick <= schedule.WorkEndTick)
                    return tod >= schedule.WorkStartTick && tod < schedule.WorkEndTick;
                return tod >= schedule.WorkStartTick || tod < schedule.WorkEndTick; // 跨夜班
            }
            return !Calendar.IsNight(_tick);
        }

        private bool ShouldGoHomeOffDuty(byte npcRole)
        {
            ushort scheduleRef = _content.ScheduleForRole(npcRole);
            if (scheduleRef != 0 && _content.TryGetSchedule(scheduleRef, out ScheduleDto schedule))
                return schedule.HomeWhenOffDuty;
            return true;
        }

        /// <summary>NPC 队长:守卫队长令队员攻击敌视玩家;农民队长派农活;其他跟随。</summary>
        private void TickNpcLeader(EntityId id, in CompNpc npc)
        {
            if (!_squads.TryGetValue(id, out List<EntityId>? members) || members.Count == 0) return;
            if (_leaderNextOrderTick.TryGetValue(id, out ulong next) && _tick < next) return;
            _leaderNextOrderTick[id] = _tick + 60;

            bool hostile = IsPlayerHostileTo(id);
            Cell playerCell = _player.IsValid && _entityQuery.IsAlive(_player)
                ? _world.Get<CompPosition>(_player).Cell : default;
            Cell leaderCell = _world.Get<CompPosition>(id).Cell;

            for (int i = 0; i < members.Count; i++)
            {
                EntityId member = members[i];
                if (!_entityQuery.IsAlive(member)) continue;

                if (npc.Role == NpcRoles.Farmer)
                {
                    // B2a:无工作区的队员不派农活(避免派发即被门控丢弃的周期噪声)。
                    if (_worldCore.HasWorkArea(member) && !HasTask(member, TaskTypes.Farm))
                    {
                        var task = new TaskAssignPayload((ushort)TaskTypes.Farm, default, id, 50);
                        uint th = _arena.Alloc(task);
                        _bus.Publish(SimEvent.Directed(EventIds.TaskAssignRequest, member, id, Fp32.Zero, th));
                    }
                    continue; // 农户走任务队列,不再被跟随令覆盖
                }

                byte order = 0; // 跟随
                EntityId target = default;
                if (npc.Role == NpcRoles.Guard && hostile
                    && GridMath.Chebyshev(leaderCell, playerCell) <= 12)
                {
                    order = 2; // 攻击
                    target = _player;
                }
                var payload = new SquadOrderPayload(order, target);
                uint h = _arena.Alloc(payload);
                _bus.Publish(SimEvent.Directed(EventIds.SquadOrderRequest, member, id, Fp32.Zero, h));
            }
        }

        // ==================== NPC 行为(M2:作息/种田/守卫) ====================

        /// <summary>NPC 作息与角色行为:夜晚归家;白天农民种田、商人守店、守卫追击通缉玩家。</summary>
        private void TickNpc(EntityId id)
        {
            ref CompNpc npc = ref _world.Get<CompNpc>(id);
            Cell pos = _world.Get<CompPosition>(id).Cell;
            // B2a:绑定只由玩家指派(<see cref="SimEngine.BindNpcToWorkArea"/>),路过不自动绑定。
            var home = new Cell(npc.HomeX, npc.HomeY);
            bool working = IsWorkTime(npc.Role);
            ref CompAI ai = ref _world.Get<CompAI>(id);
            ai.ScheduleState = (byte)(working ? (npc.Role == NpcRoles.Guard ? 2 : 0) : 1);

            if (!working)
            {
                if (ShouldGoHomeOffDuty(npc.Role) && GridMath.Chebyshev(pos, home) > 1)
                    StepTowards(id, home);
                return;
            }

            // NPC 自身也受小队指令/任务队列驱动(队长派发的农活最终由这里执行)。
            if (TickSquad(id)) return;
            if (TickTask(id)) return;

            // M4 NPC 队长:按角色向队员下达小队指令/劳动任务(节流 60 tick)。
            TickNpcLeader(id, in npc);

            // M4 数据驱动大脑:有 brains 数据时按权重决策;无数据/全 0 权重回退旧角色分支。
            if (TryGetBrain(id, out BrainDto brain)
                && TickNpcBrain(id, in brain, in npc, home))
                return;

            switch (npc.Role)
            {
                case NpcRoles.Farmer:
                    TickFarmer(id);
                    break;
                case NpcRoles.Merchant:
                    if (GridMath.Chebyshev(pos, home) > 1) StepTowards(id, home);
                    break;
                case NpcRoles.Guard:
                    TickGuard(id, pos);
                    break;
            }
        }

        /// <summary>农民:收获成熟地块 &gt; 浇水 &gt; 播种(以工作区锚点为中心的 4 格内空草地)。</summary>
        private void TickFarmer(EntityId id)
        {
            // B2a:没有任何工作区的队友不自动生产(跟随/闲逛不受影响)。
            if (!_worldCore.TryGetWorkAreaOf(id, out DomainWorld.WorkAreaView area)) return;
            int maturePlot = 0;
            Cell matureCell = default;
            int dryPlot = 0;
            Cell dryCell = default;
            int ownedPlots = 0;
            for (int i = 0; i < _farm.PlotCount; i++)
            {
                DomainFarm.PlotView plot = _farm.GetPlotAt(i);
                if (plot.Owner != id || plot.CropId == 0) continue;
                // B2a:区域外的地块不接活。
                if (!_worldCore.IsCellInWorkAreaOf(id, plot.Cell)) continue;
                ownedPlots++;
                if (plot.Mature && maturePlot == 0)
                {
                    maturePlot = plot.PlotId;
                    matureCell = plot.Cell;
                }
                else if (!plot.Mature && dryPlot == 0
                         && plot.Moisture.Raw < Fp32.FromRatio(1, 4).Raw)
                {
                    dryPlot = plot.PlotId;
                    dryCell = plot.Cell;
                }
            }

            if (maturePlot != 0)
            {
                if (GridMath.Chebyshev(_world.Get<CompPosition>(id).Cell, matureCell) > 3)
                    StepTowards(id, matureCell);
                else
                {
                    NoteWork(id, accepted: true);
                    var payload = new DomainFarm.HarvestPayload(maturePlot);
                    uint h = _arena.Alloc(payload);
                    _bus.Publish(SimEvent.Directed(EventIds.HarvestRequest, id, id, Fp32.Zero, h));
                }
                return;
            }
            if (dryPlot != 0)
            {
                if (GridMath.Chebyshev(_world.Get<CompPosition>(id).Cell, dryCell) > 3)
                    StepTowards(id, dryCell);
                else
                {
                    NoteWork(id, accepted: true);
                    var payload = new DomainFarm.WaterPayload(dryPlot, Fp32.FromRatio(2, 5), 1);
                    uint h = _arena.Alloc(payload);
                    _bus.Publish(SimEvent.Directed(EventIds.WaterRequest, id, id, Fp32.Zero, h));
                }
                return;
            }

            // 播种:先找随身种子,再找工作区锚点附近空草地;每名农民最多照料 4 块地。
            if (ownedPlots >= MaxNpcFarmPlots) return;
            ushort seed = FindSeedItem(id);
            if (seed == 0) return;
            if (!FindFarmCell(area.Anchor, id, out Cell cell)) return;
            if (GridMath.Chebyshev(_world.Get<CompPosition>(id).Cell, cell) > 3)
            {
                StepTowards(id, cell);
                return;
            }
            NoteWork(id, accepted: true);
            var plant = new DomainFarm.PlantPayload(cell, seed);
            uint ph = _arena.Alloc(plant);
            _bus.Publish(SimEvent.Directed(EventIds.PlantRequest, id, id, Fp32.Zero, ph));
        }

        /// <summary>守卫:玩家道德进入敌视/通缉后追击攻击;否则在岗位待命。</summary>
        private void TickGuard(EntityId id, Cell pos)
        {
            if (!_player.IsValid || !_entityQuery.IsAlive(_player)) return;
            if (!IsPlayerHostileTo(id)) return;

            Cell playerCell = _world.Get<CompPosition>(_player).Cell;
            int dist = GridMath.Chebyshev(pos, playerCell);
            if (dist > AggroRadius * 2) return;
            if (dist <= 1) _combatCore.OnBasicAttackCommand(id, _player); // 近身才锁定攻击
            StepTowards(id, playerCell);
        }

        /// <summary>随身第一件可种植种子(0 = 无)。</summary>
        private ushort FindSeedItem(EntityId id)
        {
            Span<DomainItem.ItemStackView> stacks = stackalloc DomainItem.ItemStackView[DomainItem.ItemCore.MaxSlots];
            int n = _items.CopyInventory(id, stacks);
            for (int i = 0; i < n; i++)
            {
                if (!_content.TryGetItem(stacks[i].ItemId, out ItemDto item)) continue;
                if ((item.Tags & ItemTags.Seed) == 0) continue;
                if (_content.CropOfSeed(stacks[i].ItemId) != 0) return stacks[i].ItemId;
            }
            return 0;
        }

        /// <summary>工作区锚点附近空草地(螺旋环序,确定性;不含已有地块/采集物/石地)。</summary>
        private bool FindFarmCell(Cell center, EntityId worker, out Cell found)
        {
            found = default;
            for (int r = 1; r <= 4; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        var c = new Cell(center.X + dx, center.Y + dy);
                        if (!_worldCore.IsCellInWorkAreaOf(worker, c)) continue;
                        if (!_worldQuery.IsCellLoaded(c)) continue;
                        if (_worldQuery.NaturalBase(c) != DomainWorld.BlockIds.Grass) continue;
                        if (_worldQuery.GetBlock(c) != DomainWorld.BlockIds.Grass) continue;
                        if (_farm.PlotIdAtCell(c) != 0) continue;
                        found = c;
                        return true;
                    }
                }
            }
            return false;
        }

    }

    /// <summary>0x190 TaskAssignRequest 载荷(04 §4.11)。</summary>
    public readonly struct TaskAssignPayload
    {
        /// <summary>任务类型(<see cref="TaskTypes"/>)。</summary>
        public readonly ushort TaskType;
        /// <summary>任务目标(实体/格打包;第一版:目标实体)。</summary>
        public readonly EntityId Target;
        /// <summary>分配者。</summary>
        public readonly EntityId Assigner;
        /// <summary>优先级(M4;数值越大越先执行,默认 0)。</summary>
        public readonly byte Priority;

        public TaskAssignPayload(ushort taskType, EntityId target, EntityId assigner, byte priority = 0)
        {
            TaskType = taskType;
            Target = target;
            Assigner = assigner;
            Priority = priority;
        }
    }

    /// <summary>0x191 SquadOrderRequest 载荷(M3)。</summary>
    public readonly struct SquadOrderPayload
    {
        /// <summary>0 跟随 / 1 停留 / 2 攻击 / 3 移动到目标格。</summary>
        public readonly byte Order;
        /// <summary>目标实体(攻击/移动目的地)。</summary>
        public readonly EntityId Target;
        /// <summary>显式目标格(M4;HasTargetCell = true 时优先于 Target 实体所在格)。</summary>
        public readonly Cell TargetCell;
        /// <summary>是否携带显式目标格。</summary>
        public readonly bool HasTargetCell;

        public SquadOrderPayload(byte order, EntityId target, Cell targetCell = default,
            bool hasTargetCell = false)
        {
            Order = order;
            Target = target;
            TargetCell = targetCell;
            HasTargetCell = hasTargetCell;
        }
    }

    /// <summary>0x198 TaskCompleted 载荷(M3)。</summary>
    public readonly struct TaskResultPayload
    {
        public readonly ushort TaskType;
        public readonly EntityId Worker;
        public readonly bool Success;

        public TaskResultPayload(ushort taskType, EntityId worker, bool success)
        {
            TaskType = taskType;
            Worker = worker;
            Success = success;
        }
    }
}
