using System;
using System.Collections.Generic;
using SimCore.Domain.WorldCore;
using SimCore.Infra;

namespace SimCore.World
{
    /// <summary>
    /// B3b 邻居更新传播:方块变化(0x119)后不当场递归通知,而是经 B3a 调度刻登记一条
    /// <see cref="ScheduledTickKinds.NeighborUpdate"/>(延迟 1 tick);到期时按固定方向序
    /// <see cref="NeighborUpdateRules.DirectionOrder"/>(W→E→S→N)通知四邻,广播 0x11E。
    ///
    /// <para><b>确定性</b>:通知顺序只由方向序常量与调度刻排序键
    /// <c>(DueTick, Cell.X, Cell.Y, Kind)</c> 决定,与订阅顺序/字典遍历顺序无关。</para>
    ///
    /// <para><b>去重与上限</b>:同一 tick 内同格只通知一次(集合按 tick 清空);
    /// 深度 ≥ <see cref="NeighborUpdateRules.MaxDepth"/> 与单 tick 超过
    /// <see cref="NeighborUpdateRules.MaxNotificationsPerTick"/> 的通知丢弃,计入
    /// <see cref="NeighborUpdatesDiscarded"/>。</para>
    ///
    /// <para><b>存档</b>:待执行的邻居更新本身就是 <c>scheduled_ticks</c> 里的 kind=2 条目
    /// (Data=链式深度),随 B3a 存档往返自动保存;只有「本 tick 已通知格集合」是纯运行时状态,
    /// 每 tick 重建,不写存档。</para>
    /// </summary>
    public sealed partial class SimEngine
    {
        /// <summary>本 tick 已通知过的格(键 = Cell 紧凑编码;只做 membership,不遍历)。</summary>
        private readonly HashSet<long> _neighborNotifiedThisTick = new HashSet<long>();

        /// <summary>当前正在派发的通知深度(通知 handler 同步改块时,新调度条目继承 +1 深度)。</summary>
        private int _neighborPropagationDepth;

        /// <summary>最近一次 tick 边界派发的邻居通知条数(诊断/测试用)。</summary>
        private int _neighborNotificationsLastTick;

        /// <summary>累计因深度/单 tick 总量超限而丢弃的邻居通知条数(可观测)。</summary>
        private int _neighborUpdatesDiscarded;

        /// <summary>最近一次 tick 边界派发的邻居通知条数。</summary>
        public int NeighborNotificationsLastTick => _neighborNotificationsLastTick;

        /// <summary>累计因上限丢弃的邻居通知条数(深度超限 + 单 tick 超量)。</summary>
        public int NeighborUpdatesDiscarded => _neighborUpdatesDiscarded;

        /// <summary>
        /// 0x119 事实订阅入口:任一格方块真正变化后,登记「下一 tick 通知它的四邻」。
        /// 链式深度取当前派发深度:外部变化为 0,通知 handler 引发的变化为上一层深度。
        /// </summary>
        private void OnBlockChangedForNeighborUpdate(in SimEvent ev)
        {
            BlockDiffPayload diff = _arena.GetRef<BlockDiffPayload>(ev.Payload);
            ScheduleTick(diff.Cell, ScheduledTickKinds.NeighborUpdate, 1, _neighborPropagationDepth);
        }

        /// <summary>tick 边界 drain 前重置本 tick 去重集合与计数。</summary>
        private void BeginNeighborUpdateDrain()
        {
            _neighborNotifiedThisTick.Clear();
            _neighborNotificationsLastTick = 0;
        }

        /// <summary>
        /// 执行一条到期的邻居更新:按 W→E→S→N 依次通知 <paramref name="x"/>,<paramref name="y"/>
        /// 的四邻。深度超限 / 单 tick 超量 / 同 tick 同格重复 → 跳过。
        /// handler 同步引发的 0x110 变化会因 <see cref="_neighborPropagationDepth"/> 继承
        /// 深度 +1,并在下一 tick 边界形成下一层传播。
        /// </summary>
        private void DispatchNeighborUpdate(int x, int y, int depth)
        {
            if (depth >= NeighborUpdateRules.MaxDepth)
            {
                _neighborUpdatesDiscarded++;
                return;
            }

            var source = new Cell(x, y);
            ReadOnlySpan<Cell> dirs = NeighborUpdateRules.DirectionOrder;
            int nextDepth = depth + 1;
            for (int i = 0; i < dirs.Length; i++)
            {
                if (_neighborNotificationsLastTick >= NeighborUpdateRules.MaxNotificationsPerTick)
                {
                    _neighborUpdatesDiscarded++;
                    continue;
                }

                Cell neighbor = source + dirs[i];
                if (!_neighborNotifiedThisTick.Add(NeighborCellKey(neighbor))) continue;

                _neighborNotificationsLastTick++;
                uint payload = _arena.Alloc(
                    new NeighborUpdatePayload(neighbor, source, (byte)i, nextDepth));
                int savedDepth = _neighborPropagationDepth;
                _neighborPropagationDepth = nextDepth;
                _bus.Publish(SimEvent.Broadcast(EventIds.NeighborNotified, default, default,
                    Fp32.Zero, payload));
                _neighborPropagationDepth = savedDepth;
            }
        }

        /// <summary>Cell → 紧凑 long 键(x 高位、y 低位;仅用于去重集合成员判断)。</summary>
        private static long NeighborCellKey(Cell cell) => ((long)cell.X << 32) | (uint)cell.Y;
    }
}
