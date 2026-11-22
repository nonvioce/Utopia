using System;
using System.Collections.Generic;

namespace SimCore.Infra
{
    /// <summary>
    /// 调度刻动作类型(B3a):数值即排序键第三段,越小越先执行。
    ///
    /// <para>B3b/B3c 复用同一张表:<see cref="NeighborUpdate"/> 给邻居更新传播,
    /// <see cref="SignalPropagate"/> 给信号传播;新增类型只能追加在末尾,不得重排既有数值
    /// (旧存档按数值保存调度条目)。</para>
    /// </summary>
    public static class ScheduledTickKinds
    {
        /// <summary>方块延迟刻(随机刻/生长等方块自身的到期动作)。</summary>
        public const ushort BlockTick = 1;

        /// <summary>邻居更新传播(B3b 预留)。</summary>
        public const ushort NeighborUpdate = 2;

        /// <summary>信号传播(B3c 预留)。</summary>
        public const ushort SignalPropagate = 3;

        /// <summary>方块活塞移动(B4-a;Data = 方块 ID &lt;&lt; 2 | 移动方向)。</summary>
        public const ushort PistonBlockMove = 4;

        /// <summary>容器互联搬运(B4-c2;键 = 源仓廪格,Data = 目标方向 N/E/S/W)。</summary>
        public const ushort ContainerHaul = 5;
    }

    /// <summary>
    /// 一条延迟调度条目(B3a):某格在某 tick 到期执行某类动作。
    /// 排序键固定为 <c>(DueTick, X, Y, Kind)</c>,见 <see cref="ScheduledTickQueue.SortKey"/>。
    /// </summary>
    public readonly struct ScheduledTick
    {
        /// <summary>到期 tick(绝对 tick,随存档原样保存)。</summary>
        public readonly ulong DueTick;

        /// <summary>目标格 X。</summary>
        public readonly int X;

        /// <summary>目标格 Y。</summary>
        public readonly int Y;

        /// <summary>动作类型(<see cref="ScheduledTickKinds"/>)。</summary>
        public readonly ushort Kind;

        /// <summary>动作附加数据(信号强度/阶段等;不参与排序与去重)。</summary>
        public readonly int Data;

        public ScheduledTick(ulong dueTick, int x, int y, ushort kind, int data)
        {
            DueTick = dueTick;
            X = x;
            Y = y;
            Kind = kind;
            Data = data;
        }
    }

    /// <summary>
    /// 调度刻执行事实载荷(0x11D):到期条目执行时广播,供世界/机器域与表现层消费。
    /// </summary>
    public readonly struct ScheduledTickFiredPayload
    {
        /// <summary>目标格 X。</summary>
        public readonly int X;

        /// <summary>目标格 Y。</summary>
        public readonly int Y;

        /// <summary>动作类型(<see cref="ScheduledTickKinds"/>)。</summary>
        public readonly ushort Kind;

        /// <summary>登记时附带的动作数据。</summary>
        public readonly int Data;

        public ScheduledTickFiredPayload(int x, int y, ushort kind, int data)
        {
            X = x;
            Y = y;
            Kind = kind;
            Data = data;
        }
    }

    /// <summary>
    /// 延迟调度刻队列(B3a,红石类玩法地基):按绝对 tick 登记「某格在某 tick 执行某类动作」。
    ///
    /// <para><b>确定性</b>:条目始终按固定排序键 <c>(DueTick, Cell.X, Cell.Y, Kind)</c> 升序存放
    /// (见 <see cref="SortKey"/>),取用只看队列头,不依赖登记顺序、哈希或字典遍历顺序。
    /// 同格同类型重复登记 = 覆盖到期 tick 与数据(不产生两条),因此键严格唯一。</para>
    ///
    /// <para><b>预算</b>:单 tick 最多执行 <see cref="DefaultTickBudget"/> 条,超出部分保留原到期 tick
    /// 顺延到下一 tick(先到期先执行),顺延次数记在 <see cref="LastDeferredCount"/> /
    /// <see cref="TotalDeferredCount"/>;条目不会丢,也不会重复执行。</para>
    ///
    /// <para><b>纯数据</b>:本类不碰存档 IO 与事件总线(存档由 SimEngine 写入
    /// <c>scheduled_ticks</c> 分节,执行由 SimEngine 在 tick 边界广播 0x11D)。</para>
    /// </summary>
    public sealed class ScheduledTickQueue
    {
        /// <summary>单 tick 执行预算(保守值;防读档后一次爆量,超出顺延)。</summary>
        public const int DefaultTickBudget = 256;

        /// <summary>固定排序键(B3b/B3c 复用,不得改动)。</summary>
        public const string SortKey = "DueTick,Cell.X,Cell.Y,Kind";

        private readonly List<ScheduledTick> _entries = new List<ScheduledTick>();

        /// <summary>当前待执行条目数。</summary>
        public int Count => _entries.Count;

        /// <summary>最近一次 <see cref="DrainDue"/> 因预算顺延的条目数。</summary>
        public int LastDeferredCount { get; private set; }

        /// <summary>累计因预算顺延的条目数(诊断用)。</summary>
        public int TotalDeferredCount { get; private set; }

        /// <summary>按排序键取第 index 条(存档写出用;0 ≤ index &lt; <see cref="Count"/>)。</summary>
        public ScheduledTick this[int index] => _entries[index];

        /// <summary>
        /// 登记:在 <paramref name="nowTick"/> + <paramref name="delayTicks"/> 的 tick 边界执行。
        /// delay ≤ 0 = 下一个 tick 边界立即到期。kind = 0 非法(丢弃返回 false)。
        /// 同 (x, y, kind) 已有待执行条目时覆盖其到期 tick 与数据(不重复排队)。
        /// </summary>
        public bool Schedule(ulong nowTick, int delayTicks, int x, int y, ushort kind, int data = 0)
        {
            if (kind == 0) return false;
            ulong dueTick = delayTicks <= 0 ? nowTick : nowTick + (ulong)delayTicks;
            return Enqueue(dueTick, x, y, kind, data);
        }

        /// <summary>按绝对到期 tick 恢复条目(读档专用;不做 nowTick 换算)。</summary>
        public void Restore(ulong dueTick, int x, int y, ushort kind, int data = 0)
        {
            if (kind == 0) return;
            Enqueue(dueTick, x, y, kind, data);
        }

        /// <summary>清空队列(读档重建/开新档)。</summary>
        public void Clear()
        {
            _entries.Clear();
            LastDeferredCount = 0;
            TotalDeferredCount = 0;
        }

        /// <summary>已到期但尚未执行的条目数(诊断/测试用)。</summary>
        public int PendingDueCount(ulong nowTick)
        {
            int count = 0;
            while (count < _entries.Count && _entries[count].DueTick <= nowTick) count++;
            return count;
        }

        /// <summary>
        /// 取出到期条目并移除:按排序键升序写入 <paramref name="output"/>,最多
        /// <paramref name="budget"/> 条(同时不超过 output 长度)。返回写入条数;
        /// 超出预算的到期条目保留原到期 tick,下一 tick 继续(计入顺延计数)。
        /// </summary>
        public int DrainDue(ulong nowTick, int budget, Span<ScheduledTick> output)
        {
            int limit = Math.Min(budget, output.Length);
            if (limit < 0) limit = 0;
            int due = PendingDueCount(nowTick);
            int take = Math.Min(due, limit);
            for (int i = 0; i < take; i++) output[i] = _entries[i];
            if (take > 0) _entries.RemoveRange(0, take);

            LastDeferredCount = due - take;
            TotalDeferredCount += LastDeferredCount;
            return take;
        }

        // ==================== 内部 ====================

        /// <summary>去重 + 按排序键二分插入(同 (x,y,kind) 覆盖:先删旧条目再插新到期 tick)。</summary>
        private bool Enqueue(ulong dueTick, int x, int y, ushort kind, int data)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                ScheduledTick e = _entries[i];
                if (e.X == x && e.Y == y && e.Kind == kind)
                {
                    _entries.RemoveAt(i);
                    break;
                }
            }
            int at = LowerBound(dueTick, x, y, kind);
            _entries.Insert(at, new ScheduledTick(dueTick, x, y, kind, data));
            return true;
        }

        /// <summary>第一个排序键 ≥ 给定键的位置(升序插入位,保持确定性顺序)。</summary>
        private int LowerBound(ulong dueTick, int x, int y, ushort kind)
        {
            int lo = 0;
            int hi = _entries.Count;
            while (lo < hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (Compare(_entries[mid], dueTick, x, y, kind) < 0) lo = mid + 1;
                else hi = mid;
            }
            return lo;
        }

        /// <summary>排序键比较(DueTick → X → Y → Kind)。</summary>
        private static int Compare(in ScheduledTick e, ulong dueTick, int x, int y, ushort kind)
        {
            if (e.DueTick != dueTick) return e.DueTick < dueTick ? -1 : 1;
            if (e.X != x) return e.X < x ? -1 : 1;
            if (e.Y != y) return e.Y < y ? -1 : 1;
            if (e.Kind != kind) return e.Kind < kind ? -1 : 1;
            return 0;
        }
    }
}
