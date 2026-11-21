using System.Collections.Generic;
using SimCore.Infra;
using DomainFarm = SimCore.Domain.FarmCore;
using DomainWorld = SimCore.Domain.WorldCore;

namespace SimCore.Domain.AutoCore
{
    /// <summary>
    /// B4-a 方块活塞的可推规则(单一事实来源,文档见《游戏架构.md》「方块活塞」)。
    ///
    /// <para><b>规则</b>:只推「世界对象方块」——格上有覆盖/散布方块(不等于自然基底),
    /// 且不属于岩层、矿石/采集物、容器或功能件。因此自然草地/沙地(纯地形)不会被当成方块推走;
    /// 矿石脉、树木、花草、泉水等采集物地形由 <c>IContent.GatherableOfTerrain</c> 动态排除。</para>
    /// </summary>
    public static class PistonRules
    {
        /// <summary>固定不可推的方块(空/岩层/水/耕地/容器/功能件)。</summary>
        public static bool IsAlwaysUnpushable(ushort blockId) => blockId switch
        {
            DomainWorld.BlockIds.Air => true,
            DomainWorld.BlockIds.Stone => true,       // 自然岩层(基岩)
            DomainWorld.BlockIds.Water => true,
            DomainWorld.BlockIds.Farmland => true,
            DomainWorld.BlockIds.Storage => true,     // 容器
            DomainWorld.BlockIds.Workbench => true,
            DomainWorld.BlockIds.QuestBoard => true,
            DomainWorld.BlockIds.Door => true,
            DomainWorld.BlockIds.DoorOpen => true,
            DomainWorld.BlockIds.LoadMark => true,    // 常加载锚点
            DomainWorld.BlockIds.WorkArea => true,    // 工作区标记
            _ => false,
        };

        /// <summary>
        /// 目标格能否承载被推方块(单一事实来源):已加载、无机器、无作物,
        /// 且为空(Air 覆盖)或可通行自然地表。AutoCore 判可推与 SimEngine 到期执行
        /// 都用这一条,避免两处规则漂移。
        /// </summary>
        public static bool CanCarryInto(DomainWorld.IWorldQuery world, IAutoQuery auto,
            DomainFarm.IFarmQuery farm, Cell cell)
        {
            if (!world.IsCellLoaded(cell)) return false;
            if (auto.IsMachineCell(cell)) return false;
            if (farm.PlotIdAtCell(cell) != 0) return false;
            ushort block = world.GetBlock(cell);
            if (block == DomainWorld.BlockIds.Air) return true;
            return block == world.NaturalBase(cell)
                   && !DomainWorld.WorldCore.IsBlocked(block);
        }
    }

    /// <summary>
    /// 一条待执行方块移动(AutoCore → SimEngine):源格 → 目标格,移动指定方块。
    /// AutoCore 只判定并入队;真正的世界改块由 SimEngine 经调度刻延迟 1 tick 执行。
    /// </summary>
    public readonly struct PistonBlockMove
    {
        /// <summary>执行活塞的机器 ID(诊断用)。</summary>
        public readonly uint PistonId;
        /// <summary>方块当前所在格。</summary>
        public readonly Cell From;
        /// <summary>方块目标格(与 <see cref="From"/> 四邻相邻)。</summary>
        public readonly Cell To;
        /// <summary>被移动的方块 ID。</summary>
        public readonly ushort BlockId;

        public PistonBlockMove(uint pistonId, Cell from, Cell to, ushort blockId)
        {
            PistonId = pistonId;
            From = from;
            To = to;
            BlockId = blockId;
        }
    }

    /// <summary>
    /// B4-a 方块活塞分支:与既有机器链分支并存,只负责判定/入队,不改块、不碰事件总线。
    /// 跨「机器格 → 方块格」边界一律交给 SimEngine 的调度刻(延迟 1 tick)。
    /// </summary>
    public sealed partial class AutoCore
    {
        private readonly List<PistonBlockMove> _pendingPistonBlockMoves = new List<PistonBlockMove>();

        /// <summary>待 SimEngine 取走的方块移动条数(诊断/测试用)。</summary>
        public int PendingPistonBlockMoveCount => _pendingPistonBlockMoves.Count;

        /// <summary>取走一条待执行方块移动(先进先出;SimEngine 每 tick 排空)。</summary>
        public bool TryDequeuePistonBlockMove(out PistonBlockMove move)
        {
            if (_pendingPistonBlockMoves.Count == 0)
            {
                move = default;
                return false;
            }
            move = _pendingPistonBlockMoves[0];
            _pendingPistonBlockMoves.RemoveAt(0);
            return true;
        }

        /// <summary>读档/重开时丢弃未派发意图(调度刻本身随档恢复)。</summary>
        public void ClearPendingPistonBlockMoves() => _pendingPistonBlockMoves.Clear();

        /// <summary>
        /// 方块格判定:格上不是纯自然地形(自然基底)且不是 Air。
        /// 纯地形(草/沙/岩/水)不算可推对象,保持既有「伸入空位」语义。
        /// </summary>
        private bool IsObjectBlock(Cell cell, ushort blockId)
            => blockId != DomainWorld.BlockIds.Air
               && blockId != _worldQuery.NaturalBase(cell);

        /// <summary>可推判定:非岩层/容器/功能件,且不是采集物地形(矿石/树木/花草/泉)。</summary>
        private bool IsPushableBlock(ushort blockId)
            => !PistonRules.IsAlwaysUnpushable(blockId)
               && _content.GatherableOfTerrain(blockId) == 0;

        /// <summary>推入目标必须可承载方块(规则见 <see cref="PistonRules.CanCarryInto"/>)。</summary>
        private bool CanPushInto(Cell cell)
            => PistonRules.CanCarryInto(_worldQuery, this, _farm, cell);

        /// <summary>推方块:front → front + rot;成功仅表示已入队,改块在下一 tick 边界执行。</summary>
        private bool TryPushBlock(MachineInstance piston, Cell front, ushort blockId)
        {
            if (!IsPushableBlock(blockId)) return false;
            Cell target = Neighbor(front, piston.Rot);
            if (!CanPushInto(target)) return false;
            _pendingPistonBlockMoves.Add(new PistonBlockMove(piston.Id, front, target, blockId));
            return true;
        }

        /// <summary>
        /// 拉方块(推的反向):伸出位(front + rot)的方块回到 front。
        /// 仅活塞处于伸出态时由 <see cref="TryPull"/> 调用。
        /// </summary>
        private bool TryPullBlock(MachineInstance piston, Cell front, int dir)
        {
            Cell extended = Neighbor(front, dir);
            ushort blockId = _worldQuery.GetBlock(extended);
            if (!IsObjectBlock(extended, blockId)) return false;
            if (!IsPushableBlock(blockId)) return false;
            if (!CanPushInto(front)) return false;
            _pendingPistonBlockMoves.Add(new PistonBlockMove(piston.Id, extended, front, blockId));
            return true;
        }
    }
}
