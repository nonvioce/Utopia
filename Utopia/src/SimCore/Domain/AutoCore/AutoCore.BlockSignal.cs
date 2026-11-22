using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;

namespace SimCore.Domain.AutoCore
{
    // 由 AutoCore.Logic.cs 分出:方块格被哪台相邻机器节点驱动(带方向)。
    public sealed partial class AutoCore
    {
        /// <summary>
        /// B4-c2 方块信号驱动查询:返回驱动方块格的相邻机器格与方向。
        /// <paramref name="dirToMachine"/> 是「方块 → 机器」方向(N=0/E=1/S=2/W=3);
        /// 多台机器同时驱动时按 N→E→S→W 固定方向序取第一台(确定性)。
        /// 机器输出口必须朝向方块且当前信号为真。
        /// </summary>
        public bool TryGetBlockSignalDriver(Cell blockCell, out Cell machineCell, out int dirToMachine)
        {
            machineCell = default;
            dirToMachine = -1;
            for (int dir = 0; dir < 4; dir++)
            {
                Cell n = Neighbor(blockCell, dir);
                if (!_machineAtCell.TryGetValue(n, out uint otherId)) continue;
                MachineInstance other = _machines[otherId];
                if (!TryGetDto(other, out MachineDto dto) || !IsSignalNode(dto)) continue;
                // dir 是「方块 → 机器」方向;机器输出口朝向方块 = 反方向。
                byte outPorts = dto.Ports == 0 ? MachinePorts.AllOut : dto.Ports;
                if ((outPorts & OutPort((dir + 2) & 3)) == 0) continue;
                if (!other.Signal) continue;
                machineCell = n;
                dirToMachine = dir;
                return true;
            }
            return false;
        }
    }
}
