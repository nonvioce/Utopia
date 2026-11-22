using SimCore.Infra;

namespace SimCore.Domain.AutoCore
{
    /// <summary>0x1A0 MachinePlaceRequest 载荷(04 §4.12)。</summary>
    public readonly struct MachinePlacePayload
    {
        public readonly ushort MachineRef;
        public readonly Cell Cell;
        public readonly byte Rot;

        public MachinePlacePayload(ushort machineRef, Cell cell, byte rot)
        {
            MachineRef = machineRef;
            Cell = cell;
            Rot = rot;
        }
    }

    /// <summary>0x1A1 NetworkConnectRequest 载荷(04 §4.12)。</summary>
    public readonly struct NetworkConnectPayload
    {
        public readonly uint NodeA;
        public readonly uint NodeB;
        public readonly byte Kind;

        public NetworkConnectPayload(uint nodeA, uint nodeB, byte kind)
        {
            NodeA = nodeA;
            NodeB = nodeB;
            Kind = kind;
        }
    }

    /// <summary>0x1A8 MachineStateChanged 载荷(04 §4.12)。</summary>
    public readonly struct MachineStatePayload
    {
        public readonly uint MachineId;
        public readonly MachineState State;
        public readonly byte Reason;

        public MachineStatePayload(uint machineId, MachineState state, byte reason)
        {
            MachineId = machineId;
            State = state;
            Reason = reason;
        }
    }

    /// <summary>0x1A9 NetworkChanged 载荷(04 §4.12)。</summary>
    public readonly struct NetworkChangedPayload
    {
        public readonly byte Kind;
        public readonly int Added;
        public readonly int Removed;

        public NetworkChangedPayload(byte kind, int added, int removed)
        {
            Kind = kind;
            Added = added;
            Removed = removed;
        }
    }

    /// <summary>0x1A2 MachineInsertRequest 载荷(M3):玩家向机器投料。</summary>
    public readonly struct MachineIoPayload
    {
        /// <summary>机器 ID。</summary>
        public readonly uint MachineId;
        /// <summary>物品句柄。</summary>
        public readonly ushort ItemId;
        /// <summary>数量。</summary>
        public readonly int Qty;

        public MachineIoPayload(uint machineId, ushort itemId, int qty)
        {
            MachineId = machineId;
            ItemId = itemId;
            Qty = qty;
        }
    }

    /// <summary>0x1A4 MachineRemoveRequest 载荷(M3)。</summary>
    public readonly struct MachineRemovePayload
    {
        public readonly uint MachineId;

        public MachineRemovePayload(uint machineId) { MachineId = machineId; }
    }

    /// <summary>0x1A5 MachineToggleRequest 载荷(M3 逻辑开关)。</summary>
    public readonly struct MachineTogglePayload
    {
        public readonly uint MachineId;

        public MachineTogglePayload(uint machineId) { MachineId = machineId; }
    }

    /// <summary>0x1A7 MachineRemoved 载荷(M3)。</summary>
    public readonly struct MachineRemovedPayload
    {
        public readonly uint MachineId;
        public readonly Cell Cell;

        public MachineRemovedPayload(uint machineId, Cell cell)
        {
            MachineId = machineId;
            Cell = cell;
        }
    }

    /// <summary>0x1AA ItemThroughPipe 载荷(04 §4.12)。</summary>
    public readonly struct PipeItemPayload
    {
        public readonly ushort ItemId;
        public readonly uint FromMachine;
        public readonly uint ToMachine;
        public readonly int Kind;

        public PipeItemPayload(ushort itemId, uint fromMachine, uint toMachine, int kind)
        {
            ItemId = itemId;
            FromMachine = fromMachine;
            ToMachine = toMachine;
            Kind = kind;
        }
    }

    /// <summary>机器只读视图(P3:朝向/信号/时钟/活塞状态;不再有供电)。</summary>
    public readonly struct MachineView
    {
        public readonly uint MachineId;
        public readonly ushort MachineRef;
        public readonly Cell Cell;
        public readonly MachineState State;
        public readonly byte Rot;
        public readonly byte Reason;
        public readonly bool Signal;
        public readonly int ClockPeriod;
        public readonly bool PistonExtended;
        public readonly bool Busy;
        public readonly int InputCount;
        public readonly int OutputCount;
        public readonly bool LogicOn;
        /// <summary>B4-c1 信号颜色(0 = 默认色)。</summary>
        public readonly byte WireColor;

        public MachineView(uint machineId, ushort machineRef, Cell cell, MachineState state,
            byte rot, byte reason, bool signal, int clockPeriod, bool pistonExtended,
            bool busy, int inputCount, int outputCount, bool logicOn, byte wireColor = 0)
        {
            MachineId = machineId;
            MachineRef = machineRef;
            Cell = cell;
            State = state;
            Rot = rot;
            Reason = reason;
            Signal = signal;
            ClockPeriod = clockPeriod;
            PistonExtended = pistonExtended;
            Busy = busy;
            InputCount = inputCount;
            OutputCount = outputCount;
            LogicOn = logicOn;
            WireColor = wireColor;
        }
    }
}
