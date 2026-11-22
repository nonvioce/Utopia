using System;
using System.Collections.Generic;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using DomainWorld = SimCore.Domain.WorldCore;

namespace SimCore.Domain.AutoCore
{
    public sealed partial class AutoCore
    {
        /// <summary>
        /// 信号同步求值:每 tick 对逻辑机/信号线/活塞迭代至稳定或上限。
        /// 每轮读取上一轮稳定值,Wire 四向转发,门按端口读邻居;允许振荡但有界。
        /// </summary>
        private void EvaluateSignals()
        {
            uint[] ids = _signalIds;
            if (ids.Length == 0) return;
            int cap = Math.Min(ids.Length, Math.Max(1, _content.Automation.SignalIterations));
            for (int iter = 0; iter < cap; iter++)
            {
                bool changed = false;
                for (int i = 0; i < ids.Length; i++)
                {
                    MachineInstance m = _machines[ids[i]];
                    if (!TryGetDto(m, out MachineDto dto) || !IsSignalNode(dto)) continue;
                    if (!InSimDistance(m.Cell)) { m.NextSignal = m.Signal; continue; }
                    bool next = ComputeSignal(m, dto);
                    m.NextSignal = next;
                    if (next != m.Signal) changed = true;
                }
                for (int i = 0; i < ids.Length; i++)
                {
                    MachineInstance m = _machines[ids[i]];
                    m.Signal = m.NextSignal;
                }
                if (!changed) break;
            }
            UpdateLogicStateForAll();
        }

        private void UpdateLogicStateForAll()
        {
            uint[] ids = _signalIds;
            for (int i = 0; i < ids.Length; i++)
                SetState(_machines[ids[i]], _machines[ids[i]].Signal ? MachineState.Working : MachineState.Idle);
        }

        private bool ComputeSignal(MachineInstance machine, in MachineDto dto)
        {
            if (dto.Category == MachineCategory.Wire) return AnyInput(machine);
            switch (dto.LogicRole)
            {
                case LogicRole.Switch:
                    return machine.LogicOn;
                case LogicRole.Clock:
                {
                    int period = Math.Max(2, machine.ClockPeriod);
                    return (_tick / (ulong)period) % 2 == 1;
                }
                case LogicRole.Lamp:
                    return AnyInput(machine);
                case LogicRole.And:
                {
                    int inputs = 0;
                    bool all = true;
                    ForEachInput(machine, (bool s) => { inputs++; if (!s) all = false; });
                    return inputs > 0 && all;
                }
                case LogicRole.Or:
                {
                    bool any = false;
                    ForEachInput(machine, (bool s) => { if (s) any = true; });
                    return any;
                }
                case LogicRole.Not:
                {
                    bool any = false;
                    ForEachInput(machine, (bool s) => { if (s) any = true; });
                    return !any;
                }
                case LogicRole.Mos:
                {
                    // 端口:前=输出,后=数据,左/右=控制(相对 rot)。
                    bool data = SignalFrom(machine, (machine.Rot + 2) & 3);
                    bool control = SignalFrom(machine, (machine.Rot + 3) & 3)
                                   || SignalFrom(machine, (machine.Rot + 1) & 3);
                    return data && control;
                }
                default:
                    // 活塞等非逻辑节点:自身信号 = 输入(用于上升/下降沿)。
                    return AnyInput(machine);
            }
        }

        /// <summary>任一输入为 1(含显式连接边)。</summary>
        private bool AnyInput(MachineInstance machine)
        {
            bool any = false;
            ForEachInput(machine, (bool s) => { if (s) any = true; });
            return any;
        }

        /// <summary>遍历所有端口有效且输出为 1 的邻居。</summary>
        private void ForEachInput(MachineInstance machine, Action<bool> visit)
        {
            if (!TryGetDto(machine, out MachineDto self)) return;
            for (int dir = 0; dir < 4; dir++)
            {
                if (!TryGetSignalNeighbor(machine.Cell, self, machine.Rot, machine.WireColor,
                        dir, out MachineInstance other)) continue;
                visit(other.Signal);
            }
            // 显式连接 0x1A1(同类型网络):不要求相邻,按边表读取(确定性按边序)。
            for (int i = 0; i < _edges.Count; i++)
            {
                NetEdge e = _edges[i];
                if (e.Kind != NetworkKinds.Logic) continue;
                if (e.To != machine.Id) continue; // 边有方向:只有指向本机的才是输入
                if (!_machines.TryGetValue(e.From, out MachineInstance? other)) continue;
                // 相邻邻居已由上面的位置扫描计入,避免显式边重复计数。
                if (GridMath.Chebyshev(machine.Cell, other.Cell) <= 1) continue;
                if (!TryGetDto(other, out MachineDto odto) || !IsSignalNode(odto)) continue;
                if (!SameSignalColor(machine, other)) continue; // B4-c1:异色不导通
                visit(other.Signal);
            }
        }

        private bool SignalFrom(MachineInstance machine, int dir)
        {
            if (!TryGetDto(machine, out MachineDto self)) return false;
            return TryGetSignalNeighbor(machine.Cell, self, machine.Rot, machine.WireColor,
                       dir, out MachineInstance other)
                   && other.Signal;
        }

        private bool TryGetSignalNeighbor(Cell cell, in MachineDto self, byte selfRot,
            byte selfColor, int dir, out MachineInstance other)
        {
            other = null!;
            Cell n = Neighbor(cell, dir);
            if (!_machineAtCell.TryGetValue(n, out uint otherId)) return false;
            MachineInstance candidate = _machines[otherId];
            if (!TryGetDto(candidate, out MachineDto odto)) return false;
            if (!IsSignalNode(odto)) return false;
            if (candidate.WireColor != selfColor) return false; // B4-c1:异色不导通
            if (!PortConnected(odto, candidate.Rot, self, selfRot, (dir + 2) & 3)) return false;
            other = candidate;
            return true;
        }

        /// <summary>活塞:信号上升沿推、下降沿拉;每台每 tick 最多动一次。</summary>
        private void TickPiston(MachineInstance machine, in MachineDto dto)
        {
            bool want = machine.Signal;
            if (want && !machine.PistonExtended)
            {
                if (!TryPush(machine))
                {
                    SetState(machine, MachineState.Blocked, MachineStateReason.PistonBlocked);
                    return; // 堵塞状态不能被后面的 Working/Idle 覆盖
                }
                machine.PistonExtended = true;
            }
            else if (!want && machine.PistonExtended)
            {
                if (!TryPull(machine))
                {
                    SetState(machine, MachineState.Blocked, MachineStateReason.PistonBlocked);
                    return; // 拉回失败保留 extended,下次下降沿继续尝试
                }
                machine.PistonExtended = false;
            }
            SetState(machine, want ? MachineState.Working : MachineState.Idle);
        }

        private bool TryPush(MachineInstance piston)
        {
            int dir = piston.Rot;
            Cell front = Neighbor(piston.Cell, dir);
            // B4-a:前方不是机器格时先判方块格;空/纯自然地形仍走既有伸入语义。
            if (!_machineAtCell.ContainsKey(front))
            {
                ushort frontBlock = _worldQuery.GetBlock(front);
                if (IsObjectBlock(front, frontBlock)) return TryPushBlock(piston, front, frontBlock);
                return CanOccupy(front);
            }
            int maxChain = Math.Max(1, _content.Automation.PistonChain);
            var chain = new List<MachineInstance>(maxChain);
            Cell cursor = front;
            Cell empty = default;
            bool found = false;
            for (int i = 0; i < maxChain; i++)
            {
                if (!_machineAtCell.TryGetValue(cursor, out uint id))
                {
                    empty = cursor;
                    found = true;
                    break;
                }
                chain.Add(_machines[id]);
                cursor = Neighbor(cursor, dir);
            }
            if (!found || !CanOccupy(empty)) return false;
            if (chain.Count == 0) return true; // 面前就是空地:伸入成功,无需移动任何机器
            for (int i = chain.Count - 1; i >= 0; i--)
            {
                MachineInstance m = chain[i];
                _machineAtCell.Remove(m.Cell);
                m.Cell = Neighbor(m.Cell, dir);
                _machineAtCell[m.Cell] = m.Id;
            }
            RebuildAllEdges();
            return true;
        }

        private bool TryPull(MachineInstance piston)
        {
            int dir = piston.Rot;
            Cell front = Neighbor(piston.Cell, dir);
            // B4-a:前方不是机器格 → 方块分支(拉回伸出位的方块);否则走既有机器链。
            if (!_machineAtCell.TryGetValue(front, out uint id)) return TryPullBlock(piston, front, dir);
            Cell back = Neighbor(piston.Cell, (dir + 2) & 3);
            if (!CanOccupy(back)) return false;
            MachineInstance m = _machines[id];
            _machineAtCell.Remove(m.Cell);
            m.Cell = back;
            _machineAtCell[m.Cell] = m.Id;
            RebuildAllEdges();
            return true;
        }

        private bool CanOccupy(Cell cell)
        {
            if (!_worldQuery.IsCellLoaded(cell)) return false;
            if (_machineAtCell.ContainsKey(cell)) return false;
            if (_farm.PlotIdAtCell(cell) != 0) return false;
            return !DomainWorld.WorldCore.IsBlocked(_worldQuery.GetBlock(cell));
        }

        /// <summary>活塞移动后重算自动连接(显式边被重建为按位置自动边)。</summary>
        private void RebuildAllEdges()
        {
            // 玩家显式接线不随活塞移动/旋转丢失;只重建按位置自动生成的边。
            var explicitEdges = new List<NetEdge>();
            for (int i = 0; i < _edges.Count; i++)
                if (_edges[i].Explicit) explicitEdges.Add(_edges[i]);
            _edges.Clear();
            _edges.AddRange(explicitEdges);
            _dirty = true;
            InvalidateSorted();
            uint[] ids = SortedIds();
            for (int i = 0; i < ids.Length; i++) AutoConnect(_machines[ids[i]]);
        }

        /// <summary>信号值查询(表现层覆盖层/测试)。</summary>
        public bool SignalAt(uint machineId)
            => _machines.TryGetValue(machineId, out MachineInstance? m) && m.Signal;

        /// <summary>
        /// B3c 方块端点查询:方块格是否被相邻信号节点驱动(机器输出口朝向该格且有信号)。
        /// 门等方块执行件只经此读取机器图,不进入 <c>_machines</c>;
        /// 跨边界动作由调用方(SimEngine)经 B3a 调度刻延迟 1 tick 执行。
        /// </summary>
        public bool BlockSignalAt(Cell blockCell)
        {
            for (int dir = 0; dir < 4; dir++)
            {
                Cell n = Neighbor(blockCell, dir);
                if (!_machineAtCell.TryGetValue(n, out uint otherId)) continue;
                MachineInstance other = _machines[otherId];
                if (!TryGetDto(other, out MachineDto dto) || !IsSignalNode(dto)) continue;
                // dir 是「方块 → 机器」方向;机器输出口朝向方块 = 反方向。
                byte outPorts = dto.Ports == 0 ? MachinePorts.AllOut : dto.Ports;
                if ((outPorts & OutPort((dir + 2) & 3)) == 0) continue;
                if (other.Signal) return true;
            }
            return false;
        }

        /// <summary>旋转机器(0..3);改变端口方向并重算边。</summary>
        public bool SetMachineRotation(uint machineId, byte rot)
        {
            if (rot > 3 || !_machines.TryGetValue(machineId, out MachineInstance? m)) return false;
            m.Rot = rot;
            RebuildAllEdges();
            return true;
        }

        /// <summary>设置时钟周期(tick;2..9000)。</summary>
        public bool SetClockPeriod(uint machineId, int ticks)
        {
            if (!_machines.TryGetValue(machineId, out MachineInstance? m)) return false;
            if (!TryGetDto(m, out MachineDto dto) || dto.LogicRole != LogicRole.Clock) return false;
            m.ClockPeriod = Math.Clamp(ticks, 2, 9000);
            return true;
        }

        public int ClockPeriodOf(uint machineId)
            => _machines.TryGetValue(machineId, out MachineInstance? m) ? m.ClockPeriod : 0;

        public byte RotationOf(uint machineId)
            => _machines.TryGetValue(machineId, out MachineInstance? m) ? m.Rot : (byte)0;
    }
}
