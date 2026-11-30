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
    ///
    /// <para>「放弃」语义(与冷却时长区分):短期冷却只挡下单、不挡选目标,让同一目标的
    /// 连续失败能累计到阈值;达到阈值后的长冷却期间该格视为**已放弃**,选目标时跳过,
    /// 队友改去区内其它目标(而不是每 600 tick 一次原地重试最近的永久失败格)。
    /// 长冷却到期后重试,再失败继续拉长冷却。</para>
    /// </summary>
    public sealed partial class AICore
    {
        /// <summary>格占用租约(tick;使用中每次选目标刷新)。</summary>
        public const int ReservationLeaseTicks = 120;

        /// <summary>单目标失败后的冷却(tick):只挡下单,不挡选目标(让连续失败可累计)。</summary>
        public const int TargetCooldownTicks = 60;

        /// <summary>连续失败达到阈值后的长冷却(tick):期间该格视为已放弃,选目标跳过。</summary>
        public const int TargetSkipTicks = 600;

        /// <summary>连续失败多少次后放弃该目标(<see cref="TargetSkipTicks"/> 长冷却内不再选它)。</summary>
        public const int TargetFailuresToSkip = 3;

        /// <summary>走向工作目标多久无进展、且已无路径在走时判定「走不到」(tick)。</summary>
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
            _noToolNotified.Remove(cell); // S3:目标做成后清除「缺工具」提示记录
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
            // 0x19A 是玩家可见的「队友…失败」提示:宠物/野生怪也走同一条失败路径,
            // 但它们不是队友。与 GatheringCore.PublishWorkFailed 的「有角色 NPC」口径一致。
            if (!IsWorkGated(worker)) return;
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
            _noToolNotified.Clear(); // S3:提示限频不跨档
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

        /// <summary>
        /// B2b 观测:该格是否「已放弃」——连续失败达 <see cref="TargetFailuresToSkip"/> 次
        /// 且长冷却未过。此时选目标会跳过它;长冷却到期后可再试。
        /// </summary>
        public bool IsTargetSkipped(Cell cell)
            => TargetFailureCount(cell) >= TargetFailuresToSkip && IsTargetCoolingDown(cell);

        // ==================== 工作区派活 ====================

        /// <summary>队友(有职业的 NPC)的生产目标必须过工作区门控;宠物/怪物不在此列。</summary>
        private bool IsWorkGated(EntityId id)
            => _world.Has<CompNpc>(id) && _world.Get<CompNpc>(id).Role != NpcRoles.None;

        /// <summary>
        /// 工作区内是否还有「可取用」的采集目标:忽略占用与短期冷却(等它们回来),
        /// 但排除已放弃的格(<see cref="IsTargetSkipped"/>)——否则一个永久失败的最近目标
        /// (如缺镐矿脉)会让任务永远「等待」,既不结束也不肯去别处。
        /// </summary>
        private bool HasUsableGatherableInWorkArea(EntityId worker)
        {
            if (!_worldCore.TryGetWorkAreaOf(worker, out DomainWorld.WorkAreaView area)) return false;
            for (int dy = -area.Radius; dy <= area.Radius; dy++)
            {
                for (int dx = -area.Radius; dx <= area.Radius; dx++)
                {
                    var cell = new Cell(area.Anchor.X + dx, area.Anchor.Y + dy);
                    if (_content.GatherableOfTerrain(_worldQuery.GetBlock(cell)) == 0) continue;
                    if (!IsTargetSkipped(cell)) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 工作区 + 感知半径内是否还有「可取用」的采集目标(忽略队友占用与短期冷却,
        /// 排除已放弃格)。B2b-1c:用来区分「有候选但被占」(TargetOccupied)与
        /// 「搜索半径内根本没有候选」(NoTarget,立即终止);目标在工作区但超出感知半径
        /// 属于后者,不能算「被占」。
        /// </summary>
        private bool HasUsableGatherableNear(EntityId worker, Cell center)
        {
            if (!_worldCore.TryGetWorkAreaOf(worker, out _)) return false;
            int limit = Math.Clamp(GatherSearchRadius, 1, 32);
            for (int dy = -limit; dy <= limit; dy++)
            {
                for (int dx = -limit; dx <= limit; dx++)
                {
                    var cell = new Cell(center.X + dx, center.Y + dy);
                    if (_content.GatherableOfTerrain(_worldQuery.GetBlock(cell)) == 0) continue;
                    if (!_worldCore.IsCellInWorkAreaOf(worker, cell)) continue;
                    if (IsTargetSkipped(cell)) continue;
                    return true;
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
            if (!HasUsableGatherableInWorkArea(worker)) return;
            if (!_world.Has<CompTaskQueue>(worker))
                _world.Add(worker, new CompTaskQueue());
            ref CompTaskQueue queue = ref _world.Get<CompTaskQueue>(worker);
            // 当前所有任务同为优先级 0:执行顺序由 TickNpc 的「农活 → 采集」固定,
            // 不靠优先级抢占。优先级字段保留给 B2b-1c 的显式派令。
            if (!TryEnqueueTask(ref queue, TaskTypes.Gather, default, 0))
                SimLog.Debug($"0x190 拒绝:{worker} 任务队列满");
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
            => MoveToWorkTarget(id, target, taskType, reach, out _);

        /// <summary>
        /// <paramref name="unreachable"/> = true 表示本次判定为「走不到」(已记目标失败并
        /// 发 0x19A),与「仍在行进」区分开,供显式预算记录 Unreachable 原因。
        /// </summary>
        private bool MoveToWorkTarget(EntityId id, Cell target, ushort taskType, int reach,
            out bool unreachable)
        {
            unreachable = false;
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
            else if (_worldCore.HasPath(id, out _))
            {
                // 有路径在走:绕障碍/湖泊时切比雪夫距离可能长期不降(甚至变大),
                // 以「路径仍在推进」为准,不用距离判死,否则正常绕路会被误判走不到。
                watch.SinceTick = _tick;
            }
            else if (_tick - watch.SinceTick >= (ulong)StuckTicks)
            {
                // 既没有路径在走、距离又连续 StuckTicks 没有缩短 → 确实走不到。
                _moveWatch.Remove(id);
                unreachable = true;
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
