using SimCore.Domain.AutoCore;
using SimCore.Domain.WorldCore;
using SimCore.Infra;

namespace SimCore.World
{
    /// <summary>
    /// B4-a 方块活塞的跨边界执行层:AutoCore 只判定并入队,SimEngine 把意图登记为
    /// <see cref="ScheduledTickKinds.PistonBlockMove"/>(延迟 1 tick),到期再走 0x110 改块。
    ///
    /// <para><b>边界规则</b>:机器↔机器仍在 AutoCore 同 tick 固定点求值;机器格 → 方块格
    /// 的推动/拉回一律延迟 1 tick,不允许在 AutoCore 当场改块。</para>
    ///
    /// <para><b>改块顺序</b>:先放置目标格 → 确认落地 → 再系统清空格源格(旧格 Air)。
    /// 两步都经 WorldCore 广播 0x119,B3b 自动登记四邻通知。</para>
    /// </summary>
    public sealed partial class SimEngine
    {
        /// <summary>
        /// AutoCore 完成同 tick 机器图求值后调用:排空方块移动意图并登记调度刻。
        /// key = 源格,Data = 方块 ID &lt;&lt; 2 | 移动方向(0=N/1=E/2=S/3=W)。
        /// </summary>
        private void TickPistonBlockActuators()
        {
            while (_autoCore.TryDequeuePistonBlockMove(out PistonBlockMove move))
            {
                int dir = MoveDirection(move.From, move.To);
                if (dir < 0) continue;
                int data = (move.BlockId << 2) | dir;
                ScheduleTick(move.From, ScheduledTickKinds.PistonBlockMove, 1, data);
            }
        }

        /// <summary>四邻方向编码(AutoCore.Neighbor 同序):0=N、1=E、2=S、3=W。</summary>
        private static int MoveDirection(Cell from, Cell to)
        {
            if (to.X == from.X && to.Y == from.Y - 1) return 0;
            if (to.X == from.X + 1 && to.Y == from.Y) return 1;
            if (to.X == from.X && to.Y == from.Y + 1) return 2;
            if (to.X == from.X - 1 && to.Y == from.Y) return 3;
            return -1;
        }

        /// <summary>按方向编码取四邻格。</summary>
        private static Cell Step(Cell cell, int dir) => dir switch
        {
            0 => new Cell(cell.X, cell.Y - 1),
            1 => new Cell(cell.X + 1, cell.Y),
            2 => new Cell(cell.X, cell.Y + 1),
            _ => new Cell(cell.X - 1, cell.Y),
        };

        /// <summary>
        /// 执行一条到期的方块活塞移动:源格仍是该方块、目标仍可承载时才动作。
        /// 先放目标再清源,防止中途失败导致方块凭空消失。
        /// </summary>
        private void ApplyPistonBlockMove(int x, int y, int data)
        {
            var from = new Cell(x, y);
            int dir = data & 3;
            ushort blockId = (ushort)(data >> 2);
            if (blockId == BlockIds.Air) return;
            Cell to = Step(from, dir);
            if (_worldCore.GetBlock(from) != blockId) return; // 源已变:意图作废
            if (!CanMoveBlockInto(to)) return;                // 目标已占:不吞方块

            uint placeHandle = _arena.Alloc(new BlockChangePayload(
                to, blockId, BlockActions.Place, default));
            _bus.Publish(SimEvent.Directed(EventIds.BlockChangeRequest, default, default,
                Fp32.Zero, placeHandle));
            if (_worldCore.GetBlock(to) != blockId) return;   // 放置被拒:保留源格

            uint clearHandle = _arena.Alloc(new BlockChangePayload(
                from, BlockIds.Air, BlockActions.ClearToAir, default));
            _bus.Publish(SimEvent.Directed(EventIds.BlockChangeRequest, default, default,
                Fp32.Zero, clearHandle));
        }

        /// <summary>方块移动目标:与 AutoCore 共用 <see cref="PistonRules.CanCarryInto"/> 单一规则。</summary>
        private bool CanMoveBlockInto(Cell cell)
            => PistonRules.CanCarryInto(_worldCore, _autoCore, _farmCore, cell);
    }
}
