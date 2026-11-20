using System;
using System.Collections.Generic;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using DomainFarm = SimCore.Domain.FarmCore;
using DomainItem = SimCore.Domain.ItemCore;
using DomainWorld = SimCore.Domain.WorldCore;

namespace SimCore.Domain.AICore
{
    /// <summary>
    /// B2b:队友生产(采集/农活)的目标占用、失败冷却与工作区派活。
    ///
    /// <para>占用 = 短租约「格 → 队友」:选目标即登记,同一格同一时刻只归一名队友;
    /// 目标完成/失败/队友离开或死亡时释放,租约到期自动回收(读档清空)。</para>
    ///
    /// <para>失败退避 = 每目标冷却 <see cref="TargetCooldownTicks"/>;连续
    /// <see cref="TargetFailuresToSkip"/> 次失败后拉长到 <see cref="TargetSkipTicks"/>,
    /// 并发布 0x19A WorkFailed 供表现层提示(缺工具/等级不足/走不到)。</para>
    /// </summary>
    public sealed partial class AICore
    {
        /// <summary>格占用租约(tick;使用中每次选目标刷新)。</summary>
        public const int ReservationLeaseTicks = 120;

        /// <summary>单目标失败后的冷却(tick)。</summary>
        public const int TargetCooldownTicks = 60;

        /// <summary>连续失败达到阈值后的换目标冷却(tick)。</summary>
        public const int TargetSkipTicks = 600;

        /// <summary>连续失败多少次后放弃该目标。</summary>
        public const int TargetFailuresToSkip = 3;

        /// <summary>走向工作目标多久无进展判定「走不到」(tick)。</summary>
        public const int StuckTicks = 60;

        private readonly Dictionary<EntityId, Cell> _reservedCell = new Dictionary<EntityId, Cell>();
        private readonly Dictionary<Cell, EntityId> _cellOwner = new Dictionary<Cell, EntityId>();
        private readonly Dictionary<Cell, ulong> _cellLeaseUntil = new Dictionary<Cell, ulong>();
        private readonly Dictionary<Cell, ulong> _targetCooldown = new Dictionary<Cell, ulong>();
        private readonly Dictionary<Cell, int> _targetFailures = new Dictionary<Cell, int>();
        private readonly Dictionary<EntityId, MoveWatch> _moveWatch = new Dictionary<EntityId, MoveWatch>();

        /// <summary>AICore 自发布 0x19A 时的重入标记:事件同步回环到 <see cref="OnWorkFailed"/> 时不再重复计数。</summary>
        private bool _publishingWorkFailure;

        private struct MoveWatch
        {
            public Cell Target;
            public int LastDist;
            public ulong SinceTick;
        }

        // ==================== 占用登记 ====================

        /// <summary>该格是否被其他队友占用(租约内)。</summary>
        private bool IsReservedByOther(EntityId worker, Cell cell)
            => _cellOwner.TryGetValue(cell, out EntityId holder) && holder != worker;

        /// <summary>登记/刷新格占用(同格已被他人占用返回 false)。</summary>
        private bool TryReserveCell(EntityId worker, Cell cell)
        {
            if (IsReservedByOther(worker, cell)) return false;
            if (_reservedCell.TryGetValue(worker, out Cell old) && old != cell) ReleaseCell(worker);
            _reservedCell[worker] = cell;
            _cellOwner[cell] = worker;
            _cellLeaseUntil[cell] = _tick + (ulong)ReservationLeaseTicks;
            return true;
        }

        /// <summary>释放该队友的占用(只清理仍指向自己的映射)。</summary>
        private void ReleaseCell(EntityId worker)
        {
            if (!_reservedCell.TryGetValue(worker, out Cell cell)) return;
            _reservedCell.Remove(worker);
            _cellLeaseUntil.Remove(cell);
            if (_cellOwner.TryGetValue(cell, out EntityId holder) && holder == worker)
                _cellOwner.Remove(cell);
        }

        /// <summary>目标成功:清除失败计数与冷却。</summary>
        private void NoteTargetSuccess(Cell cell)
        {
            _targetFailures.Remove(cell);
            _targetCooldown.Remove(cell);
        }

        /// <summary>
        /// 记录目标失败:计数 + 冷却(连续 K 次拉长);释放占用。
        /// <paramref name="publish"/> = true 时发布 0x19A(AICore 自己发现的失败,如走不到)。
        /// </summary>
        private void NoteTargetFailure(EntityId worker, Cell cell, ushort taskType, byte reason, bool publish)
        {
            _targetFailures.TryGetValue(cell, out int failures);
            failures++;
            _targetFailures[cell] = failures;
            ulong cooldown = failures >= TargetFailuresToSkip
                ? (ulong)TargetSkipTicks : (ulong)TargetCooldownTicks;
            _targetCooldown[cell] = _tick + cooldown;
            _moveWatch.Remove(worker);
            ReleaseCell(worker);
            if (!publish) return;
            // 0x19A 是广播、同步派发:自发布的事件会立刻回环到 OnWorkFailed,
            // 用标记避免同上一次失败被计两次(那会让「连续 3 次」提前触发)。
            _publishingWorkFailure = true;
            try { PublishWorkFailed(worker, cell, taskType, reason); }
            finally { _publishingWorkFailure = false; }
        }

        /// <summary>0x19A 订阅:GatheringCore 判定失败 → 记冷却,避免每 10 tick 重试同一目标。</summary>
        public void OnWorkFailed(in SimEvent ev)
        {
            if (_publishingWorkFailure) return; // AICore 自己发布的事件已记账
            var payload = _arena.GetRef<WorkFailedPayload>(ev.Payload);
            if (!payload.Worker.IsValid) return;
            ushort taskType = payload.TaskKind == WorkTaskKinds.Farm
                ? TaskTypes.Farm : TaskTypes.Gather;
            NoteTargetFailure(payload.Worker, payload.Cell, taskType, payload.Reason, publish: false);
        }

        private void PublishWorkFailed(EntityId worker, Cell cell, ushort taskType, byte reason)
        {
            byte kind = taskType == TaskTypes.Farm ? WorkTaskKinds.Farm : WorkTaskKinds.Gather;
            var payload = new WorkFailedPayload(worker, cell, kind, reason);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Broadcast(EventIds.WorkFailed, worker, worker,
                Fp32.FromInt(reason), h));
        }

        /// <summary>每 tick 清过期租约、死亡/解绑队友的占用(读档由 ResetWorkState 清空)。</summary>
        private void PruneWorkState()
        {
            if (_reservedCell.Count > 0)
            {
                List<EntityId>? stale = null;
                foreach (KeyValuePair<EntityId, Cell> kv in _reservedCell)
                {
                    bool expired = _cellLeaseUntil.TryGetValue(kv.Value, out ulong until) && until < _tick;
                    bool gone = !_entityQuery.IsAlive(kv.Key) || IsWorkGated(kv.Key) && !_worldCore.HasWorkArea(kv.Key);
                    if (expired || gone) (stale ??= new List<EntityId>(4)).Add(kv.Key);
                }
                for (int i = 0; i < (stale?.Count ?? 0); i++) ReleaseCell(stale![i]);
            }
        }

        /// <summary>读档重建前清空占用/冷却(瞬态状态不跨档)。</summary>
        private void ResetWorkState()
        {
            _reservedCell.Clear();
            _cellOwner.Clear();
            _cellLeaseUntil.Clear();
            _targetCooldown.Clear();
            _targetFailures.Clear();
            _moveWatch.Clear();
        }

        /// <summary>B2b 观测:队友当前登记的作业格(无 = default)。</summary>
        public Cell ReservedCellOf(EntityId id)
            => _reservedCell.TryGetValue(id, out Cell cell) ? cell : default;

        /// <summary>B2b 观测:该格是否在失败冷却中。</summary>
        public bool IsTargetCoolingDown(Cell cell)
            => _targetCooldown.TryGetValue(cell, out ulong until) && until > _tick;

        /// <summary>B2b 观测:该格累计失败次数。</summary>
        public int TargetFailureCount(Cell cell)
            => _targetFailures.TryGetValue(cell, out int n) ? n : 0;

        // ==================== 工作区派活 ====================

        /// <summary>队友(有职业的 NPC)的生产目标必须过工作区门控;宠物/怪物不在此列。</summary>
        private bool IsWorkGated(EntityId id)
            => _world.Has<CompNpc>(id) && _world.Get<CompNpc>(id).Role != NpcRoles.None;

        /// <summary>工作区内是否还有可采目标(忽略占用/冷却,用于「全部被占时等待」判定)。</summary>
        private bool HasGatherableInWorkArea(EntityId worker)
        {
            if (!_worldCore.TryGetWorkAreaOf(worker, out DomainWorld.WorkAreaView area)) return false;
            for (int dy = -area.Radius; dy <= area.Radius; dy++)
            {
                for (int dx = -area.Radius; dx <= area.Radius; dx++)
                {
                    var cell = new Cell(area.Anchor.X + dx, area.Anchor.Y + dy);
                    if (_content.GatherableOfTerrain(_worldQuery.GetBlock(cell)) != 0) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 按工作区自动持有采集任务(B2b:玩家指派即为队长,无需额外小队指令)。
        /// 已有 Gather 任务或区内无可采目标时不重复派发;任务完成后可再次续派。
        /// </summary>
        private void EnsureGatherTask(EntityId worker, EntityId assigner)
        {
            if (!_worldCore.HasWorkArea(worker)) return;
            if (HasTask(worker, TaskTypes.Gather)) return;
            if (!HasGatherableInWorkArea(worker)) return;
            if (!_world.Has<CompTaskQueue>(worker))
                _world.Add(worker, new CompTaskQueue());
            ref CompTaskQueue queue = ref _world.Get<CompTaskQueue>(worker);
            // 自动采集用最低优先级 0:TickNpc 只让「优先级 > 0」的显式任务抢在自主农活之前,
            // 自动采集仍等农活干完再执行,避免常驻任务把农夫锁在树上。
            if (!TryEnqueueTask(ref queue, TaskTypes.Gather, default, 0))
                SimLog.Debug($"0x190 拒绝:{worker} 任务队列满");
        }

        /// <summary>队首任务优先级(无任务返回 0);0 = 自动任务/空队列。</summary>
        private byte HeadTaskPriority(EntityId id)
        {
            if (!_world.Has<CompTaskQueue>(id)) return 0;
            ref CompTaskQueue queue = ref _world.Get<CompTaskQueue>(id);
            return queue.Count == 0 ? (byte)0 : queue.Priorities[0];
        }

        /// <summary>按优先级降序插入任务(同优先级保持插入顺序,确定性 M4)。</summary>
        private static bool TryEnqueueTask(ref CompTaskQueue queue, ushort taskType,
            EntityId target, byte priority)
        {
            if (queue.Count >= Buf8<uint>.Capacity) return false;
            uint packed = (uint)(taskType << 24) | (target.Value & 0x00FFFFFF);
            int pos = queue.Count;
            for (int i = 0; i < queue.Count; i++)
            {
                if (queue.Priorities[i] < priority) { pos = i; break; }
            }
            for (int j = queue.Count; j > pos; j--)
            {
                queue.TaskRefs[j] = queue.TaskRefs[j - 1];
                queue.Priorities[j] = queue.Priorities[j - 1];
            }
            queue.TaskRefs[pos] = packed;
            queue.Priorities[pos] = priority;
            queue.Count++;
            return true;
        }

        // ==================== 走向工作目标(含走不到判定) ====================

        /// <summary>
        /// 向工作目标移动;已在 <paramref name="reach"/> 内返回 true。
        /// 长时间距离无缩短判定「走不到」:记失败 + 发 0x19A 并返回 false。
        /// </summary>
        private bool MoveToWorkTarget(EntityId id, Cell target, ushort taskType, int reach)
        {
            Cell pos = _world.Get<CompPosition>(id).Cell;
            int dist = GridMath.Chebyshev(pos, target);
            if (dist <= reach)
            {
                _moveWatch.Remove(id);
                return true;
            }
            if (!_moveWatch.TryGetValue(id, out MoveWatch watch) || watch.Target != target)
            {
                watch = new MoveWatch { Target = target, LastDist = dist, SinceTick = _tick };
            }
            else if (dist < watch.LastDist)
            {
                watch.LastDist = dist;
                watch.SinceTick = _tick;
            }
            else if (_tick - watch.SinceTick >= (ulong)StuckTicks)
            {
                _moveWatch.Remove(id);
                NoteTargetFailure(id, target, taskType, WorkFailureReasons.Unreachable, publish: true);
                return false;
            }
            _moveWatch[id] = watch;
            StepTowards(id, target);
            return false;
        }

        // ==================== 作业面归属 ====================

        /// <summary>
        /// 工作区内的地块归属本人或工作区主人(玩家)都算作业面;
        /// B2b:玩家种的地队友会来收,不再只认自己名下的地块。
        /// </summary>
        private bool IsWorkPlotOwner(EntityId plotOwner, EntityId worker, EntityId areaOwner)
            => plotOwner == worker || (areaOwner.IsValid && plotOwner == areaOwner);

        /// <summary>距实体 vision 内最近的可作业地块(优先成熟;用于 NPC 农活评分)。</summary>
        private bool FindOwnedPlot(EntityId id, int vision, out int plotId, out Cell cell, out bool mature)
        {
            plotId = 0;
            cell = default;
            mature = false;
            if (!_worldCore.TryGetWorkAreaOf(id, out DomainWorld.WorkAreaView area)) return false;
            Cell pos = _world.Get<CompPosition>(id).Cell;
            for (int i = 0; i < _farm.PlotCount; i++)
            {
                DomainFarm.PlotView plot = _farm.GetPlotAt(i);
                if (!IsWorkPlotOwner(plot.Owner, id, area.Owner) || plot.CropId == 0) continue;
                // B2a:区域外的地块不进入评分(无工作区 = 无目标)。
                if (!_worldCore.IsCellInWorkAreaOf(id, plot.Cell)) continue;
                if (GridMath.Chebyshev(pos, plot.Cell) > vision) continue;
                if (IsReservedByOther(id, plot.Cell)) continue;
                if (plot.Mature) { plotId = plot.PlotId; cell = plot.Cell; mature = true; return true; }
                if (plotId == 0) { plotId = plot.PlotId; cell = plot.Cell; mature = false; }
            }
            return plotId != 0;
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
    }
}
