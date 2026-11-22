using SimCore.Domain.ItemCore;
using SimCore.Domain.WorldCore;
using SimCore.Infra;

namespace SimCore.World
{
    /// <summary>
    /// B4-c2 容器互联搬运的跨边界执行层:AutoCore 只给出「方块被哪台机器驱动」的布尔+方向,
    /// SimEngine 每 tick 扫描被驱动且有内容的源仓廪,把「搬一件」登记为 B3a 调度刻
    /// <see cref="ScheduledTickKinds.ContainerHaul"/>(延迟 1 tick),到期再由 ItemCore 原子搬运。
    ///
    /// <para><b>方向规则(写死)</b>:流量背离驱动源——源仓廪被相邻机器输出口驱动,
    /// 目标 = 源仓廪在驱动源反方向上的相邻仓廪。目标若同样被信号驱动则不搬,
    /// 避免两容器互相来回搬运。</para>
    ///
    /// <para><b>边界规则</b>:信号求值当 tick 只登记调度刻,不在 EvaluateSignals 里当场搬;
    /// 速率由「每源每 tick 至多一条调度条目 + <see cref="ItemCore.ContainerHaulPerTick"/>」共同封顶。</para>
    /// </summary>
    public sealed partial class SimEngine
    {
        /// <summary>
        /// AutoCore 完成同 tick 机器图求值后调用:扫描被信号驱动且非空的源仓廪,
        /// 目标为驱动源反方向的相邻仓廪时登记一条延迟 1 tick 的搬运条目。
        /// 遍历顺序不参与确定性:调度刻按 <c>(DueTick, Cell.X, Cell.Y, Kind)</c> 排序。
        /// </summary>
        private void TickContainerHaul()
        {
            foreach (Cell source in _itemCore.StorageCells)
            {
                if (_itemCore.StorageSlotUsed(source) == 0) continue;
                if (!_worldCore.IsCellSimulated(source)) continue;
                if (!_autoCore.TryGetBlockSignalDriver(source, out _, out int dirToDriver)) continue;
                int dir = (dirToDriver + 2) & 3; // 背离驱动源
                Cell target = Step(source, dir);
                if (_worldCore.GetBlock(target) != BlockIds.Storage) continue;
                if (_autoCore.BlockSignalAt(target)) continue; // 双向驱动不搬,避免来回
                ScheduleTick(source, ScheduledTickKinds.ContainerHaul, 1, dir);
            }
        }

        /// <summary>
        /// 到期执行一条容器搬运:源/目标仍是仓廪、源仍被同方向信号驱动时才搬一件。
        /// 目标满时 ItemCore 拒绝并保留源物品(不吞不重)。
        /// </summary>
        private void ApplyContainerHaul(int x, int y, int data)
        {
            var source = new Cell(x, y);
            int dir = data & 3;
            Cell target = Step(source, dir);
            if (_worldCore.GetBlock(source) != BlockIds.Storage) return;
            if (_worldCore.GetBlock(target) != BlockIds.Storage) return;
            if (!_autoCore.TryGetBlockSignalDriver(source, out _, out int dirToDriver)) return;
            if (((dirToDriver + 2) & 3) != dir) return; // 驱动方向已变:意图作废
            _itemCore.TryHaulOne(source, target, out _, out _);
        }
    }
}
