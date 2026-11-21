using System.Collections.Generic;
using SimCore.Domain.WorldCore;
using SimCore.Infra;

namespace SimCore.World
{
    /// <summary>
    /// B3c-min 薄方块适配层:方块作为信号端点、门族(枢门/栅栏门/吊桥)作为方块执行件。
    ///
    /// <para><b>边界规则(写死)</b>:机器↔机器仍是 AutoCore 同 tick 固定点求值;
    /// 门格与相邻机器格之间的传播一律经 B3a 调度刻
    /// <see cref="ScheduledTickKinds.SignalPropagate"/>(延迟 1 tick)执行,到期后以
    /// 系统行为(actor=0)发 0x110,由 WorldCore 统一校验并广播 0x119。</para>
    ///
    /// <para><b>不新建方块级信号层</b>:门只读相邻机器节点的输出口布尔信号,不进入
    /// AutoCore 的机器图迭代;方块之间也不互相传播信号。B3b 邻居更新只负责方块变化
    /// 的四邻通知,不参与机器图求值。</para>
    /// </summary>
    public sealed partial class SimEngine
    {
        /// <summary>已放置的门格索引(关闭态/开启态;按 0x119 维护,读档后由覆盖层重建)。</summary>
        private readonly HashSet<Cell> _doorCells = new HashSet<Cell>();

        /// <summary>0x119 订阅:维护门格索引(被非门方块覆盖/移除时退出索引)。</summary>
        private void OnBlockChangedForDoorIndex(in SimEvent ev)
        {
            BlockDiffPayload diff = _arena.GetRef<BlockDiffPayload>(ev.Payload);
            if (WorldCore.IsDoor(diff.NewId)) _doorCells.Add(diff.Cell);
            else _doorCells.Remove(diff.Cell);
        }

        /// <summary>
        /// 读档收尾重建门格索引:门是普通覆盖方块,不单独写存档;
        /// 待执行的跨边界动作本身已随 B3a <c>scheduled_ticks</c> 恢复。
        /// </summary>
        private void RebuildDoorIndex()
        {
            _doorCells.Clear();
            DoorFamily[] families = DoorFamilies.All;
            for (int i = 0; i < families.Length; i++)
            {
                _worldCore.CollectOverrideCells(families[i].ClosedBlockId, _doorCells);
                _worldCore.CollectOverrideCells(families[i].OpenBlockId, _doorCells);
            }
        }

        /// <summary>
        /// AutoCore 完成同 tick 机器图求值后调用:门格期望态(相邻机器输出口有信号 = 开)
        /// 与当前态不一致 → 登记 <see cref="ScheduledTickKinds.SignalPropagate"/>
        /// (延迟 1 tick,Data = 期望方块 ID)。
        /// 遍历顺序不影响结果:调度刻按 <c>(DueTick, Cell.X, Cell.Y, Kind)</c> 排序。
        /// </summary>
        private void TickBlockActuators()
        {
            if (_doorCells.Count == 0) return;
            foreach (Cell cell in _doorCells)
            {
                ushort actual = _worldCore.GetBlock(cell);
                if (!DoorFamilies.TryGet(actual, out DoorFamily family)) continue;
                ushort desired = family.BlockFor(_autoCore.BlockSignalAt(cell));
                if (desired == actual) continue;
                ScheduleTick(cell, ScheduledTickKinds.SignalPropagate, 1, desired);
            }
        }

        /// <summary>
        /// 到期执行一条方块信号动作:目标仍是门且期望态确实变化时才发 0x110
        /// (系统行为 actor=0 跳过材料/可达校验,但仍走 WorldCore 统一变更与 0x119 广播)。
        /// </summary>
        private void ApplyBlockSignal(int x, int y, int desiredBlockId)
        {
            var cell = new Cell(x, y);
            ushort actual = _worldCore.GetBlock(cell);
            if (!DoorFamilies.TryGet(actual, out _)) return;
            ushort desired = (ushort)desiredBlockId;
            if (!DoorFamilies.SameFamily(actual, desired) || actual == desired) return;
            uint payload = _arena.Alloc(new BlockChangePayload(
                cell, desired, BlockActions.Place, default));
            _bus.Publish(SimEvent.Directed(EventIds.BlockChangeRequest, default, default,
                Fp32.Zero, payload));
        }
    }
}
