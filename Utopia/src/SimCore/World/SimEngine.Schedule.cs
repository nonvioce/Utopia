using System.Text.Json.Nodes;
using SimCore.Infra;
using SimCore.Save;

namespace SimCore.World
{
    /// <summary>
    /// B3a 延迟调度刻(B3b/B3c 的登记入口):纯搬迁自分部主文件,行为不变。
    /// 排序键与预算定义见 <see cref="ScheduledTickQueue"/>。
    /// </summary>
    public sealed partial class SimEngine : ISaveSource
    {
        // ---- B3a 延迟调度刻(红石类玩法地基;排序键与预算见 ScheduledTickQueue) ----
        /// <summary>调度刻单 tick 执行预算(超出顺延到下一 tick 并计数)。</summary>
        public const int ScheduledTickBudget = ScheduledTickQueue.DefaultTickBudget;

        private readonly ScheduledTickQueue _scheduledTicks = new ScheduledTickQueue();

        /// <summary>执行缓冲(装配期分配一次,避免 tick 内分配)。</summary>
        private readonly ScheduledTick[] _scheduledBuffer = new ScheduledTick[ScheduledTickBudget];

        // ==================== B3a 延迟调度刻 ====================

        /// <summary>调度刻队列(只读查询;B3b/B3c 登记走 <see cref="ScheduleTick"/>)。</summary>
        public ScheduledTickQueue ScheduledTicks => _scheduledTicks;

        /// <summary>待执行的调度刻条目数。</summary>
        public int PendingScheduledTickCount => _scheduledTicks.Count;

        /// <summary>最近一次 tick 因预算顺延的调度刻条目数。</summary>
        public int LastScheduledTickDeferred => _scheduledTicks.LastDeferredCount;

        /// <summary>
        /// 登记调度刻(B3a 唯一登记入口):在「当前 tick + <paramref name="delayTicks"/>」的
        /// tick 边界,对 <paramref name="cell"/> 执行 <paramref name="kind"/> 类动作。
        /// 到期时广播 0x11D(<see cref="ScheduledTickFiredPayload"/> 带格坐标/类型/数据)。
        /// kind = 0 非法返回 false;同格同类型重复登记覆盖前一条,不会重复执行。
        /// 执行顺序由固定排序键 <see cref="ScheduledTickQueue.SortKey"/> 决定。
        /// </summary>
        public bool ScheduleTick(Cell cell, ushort kind, int delayTicks, int data = 0)
            => _scheduledTicks.Schedule(_tick, delayTicks, cell.X, cell.Y, kind, data);

        /// <summary>
        /// 执行到期调度刻:tick 边界调用(本 tick 域系统已结算、计数器已推进),
        /// 动作效果对下一 tick 的域系统可见。超出预算的条目保留原到期 tick 顺延。
        /// </summary>
        private void DrainScheduledTicks()
        {
            BeginNeighborUpdateDrain(); // B3b:本 tick 邻居通知去重集合与计数清零
            int n = _scheduledTicks.DrainDue(_tick, ScheduledTickBudget, _scheduledBuffer);
            for (int i = 0; i < n; i++)
            {
                ScheduledTick t = _scheduledBuffer[i];
                uint payload = _arena.Alloc(new ScheduledTickFiredPayload(t.X, t.Y, t.Kind, t.Data));
                _bus.Publish(SimEvent.Broadcast(EventIds.ScheduledTickFired, default, default,
                    Fp32.Zero, payload));
                // B3b:邻居更新类条目到期 → 按固定方向序通知四邻(handler 改块会自动登记下一层)
                if (t.Kind == ScheduledTickKinds.NeighborUpdate)
                    DispatchNeighborUpdate(t.X, t.Y, t.Data);
                // B3c:方块信号类条目到期 → 门执行件切换方块状态(Data = 期望方块 ID)
                else if (t.Kind == ScheduledTickKinds.SignalPropagate)
                    ApplyBlockSignal(t.X, t.Y, t.Data);
                // B4a:方块活塞条目到期 → 移动方块(Data = 方块 ID << 2 | 方向)
                else if (t.Kind == ScheduledTickKinds.PistonBlockMove)
                    ApplyPistonBlockMove(t.X, t.Y, t.Data);
                // B4c2:容器搬运条目到期 → 源仓廪搬 1 件到目标仓廪(Data = 目标方向)
                else if (t.Kind == ScheduledTickKinds.ContainerHaul)
                    ApplyContainerHaul(t.X, t.Y, t.Data);
            }
        }

        /// <summary>
        /// B4a:读档后把待执行调度刻的目标格所在区块标记为已加载。
        /// 否则延迟中的方块活塞移动会在到期时读到 Air 而静默作废。
        /// </summary>
        private void EnsureScheduledTickCellsLoaded()
        {
            for (int i = 0; i < _scheduledTicks.Count; i++)
            {
                ScheduledTick t = _scheduledTicks[i];
                var source = new Cell(t.X, t.Y);
                _worldCore.EnsureLoaded(source);
                // B4c2:搬运条目还要读目标仓廪格。
                if (t.Kind == ScheduledTickKinds.ContainerHaul)
                    _worldCore.EnsureLoaded(Step(source, t.Data & 3));
            }
        }

        /// <summary>写出调度刻分节(按排序键顺序,旧档缺字段 = 空队列)。</summary>
        private void WriteScheduledTicks(SaveWriter w)
        {
            JsonArray entries = new JsonArray();
            for (int i = 0; i < _scheduledTicks.Count; i++)
            {
                ScheduledTick t = _scheduledTicks[i];
                entries.Add(new JsonObject
                {
                    ["due"] = t.DueTick,
                    ["x"] = t.X,
                    ["y"] = t.Y,
                    ["kind"] = t.Kind,
                    ["data"] = t.Data,
                });
            }
            w.Section("scheduled_ticks")["entries"] = entries;
        }

        /// <summary>读回调度刻分节(绝对到期 tick 原样恢复;缺分节/缺字段 = 空)。</summary>
        private void LoadScheduledTicks(SaveReader r)
        {
            _scheduledTicks.Clear();
            if (r.Section("scheduled_ticks")?["entries"] is not JsonArray entries) return;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i] is not JsonObject e) continue;
                _scheduledTicks.Restore(
                    e["due"]?.GetValue<ulong>() ?? 0,
                    e["x"]?.GetValue<int>() ?? 0,
                    e["y"]?.GetValue<int>() ?? 0,
                    (ushort)(e["kind"]?.GetValue<int>() ?? 0),
                    e["data"]?.GetValue<int>() ?? 0);
            }
        }
    }
}
