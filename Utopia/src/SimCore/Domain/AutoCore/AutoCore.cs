using System;
using System.Collections.Generic;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using SimCore.Save;
using System.Text.Json.Nodes;
using DomainEntity = SimCore.Domain.EntityCore;
using DomainFarm = SimCore.Domain.FarmCore;
using DomainItem = SimCore.Domain.ItemCore;
using DomainWorld = SimCore.Domain.WorldCore;
using DomainBreed = SimCore.Domain.BreedCore;

namespace SimCore.Domain.AutoCore
{
    /// <summary>
    /// 机器状态(P3 语义):不再有“缺能”;缺输入/工具/水/信号分别表达。
    /// </summary>
    public enum MachineState : byte
    {
        /// <summary>空闲(有料但未到节拍/无工作)。</summary>
        Idle = 0,
        /// <summary>工作中。</summary>
        Working = 1,
        /// <summary>输出堵塞。</summary>
        Blocked = 2,
        /// <summary>无效内容/被禁用。</summary>
        Disabled = 3,
        /// <summary>等待信号(输入为 0)。</summary>
        WaitingSignal = 4,
        /// <summary>缺输入物。</summary>
        MissingInput = 5,
        /// <summary>缺工具/工具等级不足。</summary>
        MissingTool = 6,
        /// <summary>缺水源。</summary>
        MissingWater = 7,
    }

    /// <summary>状态原因(0x1A8 reason;UI 提示用)。</summary>
    public enum MachineStateReason : byte
    {
        None = 0, NoSignal = 1, MissingInput = 2, MissingTool = 3,
        MissingWater = 4, OutputFull = 5, InvalidContent = 6, PistonBlocked = 7,
    }

    /// <summary>网络类型常量(0x1A1 kind;能源已删除)。</summary>
    public static class NetworkKinds
    {
        public const byte Pipe = 2;
        public const byte Logic = 3;
    }

    /// <summary>自动化查询接口:机器/信号/连通性只读视图。</summary>
    public interface IAutoQuery
    {
        /// <summary>机器状态(0xFF = 不存在)。</summary>
        MachineState Machine(uint machineId);

        /// <summary>两机器是否在同一信号/管道连通分量。</summary>
        bool Connected(uint nodeA, uint nodeB);

        /// <summary>机器数。</summary>
        int MachineCount { get; }

        /// <summary>按 machineId 升序取第 index 台机器。</summary>
        MachineView MachineAt(int index);

        /// <summary>格是否被机器占用。</summary>
        bool IsMachineCell(Cell cell);
    }

    /// <summary>
    /// AutoCore(P3):无能源布尔自动化、朝向/端口信号、活塞、采集/浇水、模拟距离与预算。
    ///
    /// <para><b>信号</b>:每 tick 对逻辑机/信号线做同步迭代(上限
    /// <see cref="AutomationRulesDto.SignalIterations"/>),Wire 四向转发,门按端口读邻居;
    /// 组合环允许振荡但每 tick 有界。机器按 <c>machineId</c> 升序 + round-robin 游标处理,
    /// 超出预算延后到下一 tick。</para>
    ///
    /// <para><b>模拟距离</b>:机器是否模拟统一查询 <c>WorldCore.IsCellSimulated</c>
    /// (玩家模拟半径 ∪ 常加载区块);离场暂停、不补算。</para>
    /// </summary>
    public sealed partial class AutoCore : IAutoQuery, ISaveSource
    {
        public const int DefaultMachineInterval = 10;
        public const int DefaultFarmInterval = 300;
        public const int MachineReach = 3;
        public const int MaxMachineBuffer = 999;
        public const int PipeMovesPerComponent = 64;
        public const int DefaultClockPeriod = 60;

        private readonly IWorld _world;
        private readonly IEventBus _bus;
        private readonly TickArena _arena;
        private readonly IContent _content;
        private readonly DomainEntity.IEntityQuery _entityQuery;
        private readonly DomainItem.IItemQuery _itemQuery;
        private readonly DomainWorld.IWorldQuery _worldQuery;
        private readonly DomainFarm.IFarmQuery _farm;
        private DomainBreed.IBreedQuery? _breed;

        private readonly Dictionary<uint, MachineInstance> _machines = new Dictionary<uint, MachineInstance>();
        private readonly Dictionary<Cell, uint> _machineAtCell = new Dictionary<Cell, uint>();
        // L5:本 tick 的「格是否被模拟」缓存。同 tick 同格只查一次 WorldCore;
        // 玩家位置与常加载集合在 AutoCore.Tick 期间不变,故按 Cell 缓存结果等价。
        private readonly Dictionary<Cell, bool> _simCellCache = new Dictionary<Cell, bool>();
        private readonly List<NetEdge> _edges = new List<NetEdge>();
        private readonly Dictionary<uint, HashSet<EntityId>> _spawned = new Dictionary<uint, HashSet<EntityId>>();
        private uint _nextMachineId = 1;
        private ulong _tick;
        private EntityId _player;
        private uint _machineCursor;
        private int _opsThisTick;

        public string LastPlaceError { get; private set; } = string.Empty;
        private bool _dirty = true;
        private uint[] _sortedIds = Array.Empty<uint>();
        private bool _sortedDirty = true;
        private uint[] _signalIds = Array.Empty<uint>();
        private readonly GraphData _pipeGraph = new GraphData();

        private readonly struct NetEdge
        {
            public readonly uint From;
            public readonly uint To;
            public readonly byte Kind;
            /// <summary>玩家显式接线(活塞移动重建自动边时必须保留)。</summary>
            public readonly bool Explicit;

            public NetEdge(uint from, uint to, byte kind, bool @explicit = false)
            {
                From = from;
                To = to;
                Kind = kind;
                Explicit = @explicit;
            }
        }

        private sealed class MachineInstance
        {
            public uint Id;
            public ushort Ref;
            public Cell Cell;
            public EntityId Owner;
            public byte Rot;
            public MachineState State;
            public byte Reason;
            public bool Busy;
            public ulong CompleteTick;
            public ulong NextActionTick;
            public bool LogicOn;
            public bool Signal;
            public bool NextSignal;
            /// <summary>B4-c1 信号颜色(0 = 默认色;仅同色导通)。</summary>
            public byte WireColor;
            public int ClockPeriod = DefaultClockPeriod;
            public bool PistonExtended;
            public int SpawnedAlive;
            // B4-e 侦测器:四邻上一 tick 采样值(方向 0..3 = N/E/S/W;-1 = 尚未采样)+ 本 tick 脉冲。
            public int[] DetectorLastBlock = { -1, -1, -1, -1 };
            public int[] DetectorLastCount = { -1, -1, -1, -1 };
            public bool DetectorOut;
            // B4-e 计数器:累计上升沿、阈值、上一 tick 输入、锁存输出。
            public int CounterCount;
            public int CounterThreshold = 3;
            public bool CounterLastInput;
            public bool CounterOut;
            // 热路径缓存(避免每 tick 查表)
            public MachineCategory Category;
            public bool SignalNode;
            public int Interval;
            public Dictionary<ushort, int>? Inputs;
            public Dictionary<ushort, int>? Outputs;
        }

        private sealed class GraphData
        {
            public GraphSnapshot Snapshot;
            public readonly Dictionary<uint, int> NodeIndex = new Dictionary<uint, int>();
            public int[] ComponentOf = Array.Empty<int>();
            public int ComponentCount;
        }

        public AutoCore(IWorld world, IEventBus bus, TickArena arena, IContent content,
            DomainEntity.IEntityQuery entityQuery, DomainItem.IItemQuery itemQuery,
            DomainWorld.IWorldQuery worldQuery, DomainFarm.IFarmQuery farm)
        {
            _world = world;
            _bus = bus;
            _arena = arena;
            _content = content;
            _entityQuery = entityQuery;
            _itemQuery = itemQuery;
            _worldQuery = worldQuery;
            _farm = farm;
        }

        public void SetBreedQuery(DomainBreed.IBreedQuery breed) => _breed = breed;

        public void BeginTick(ulong tick)
        {
            _tick = tick;
            _opsThisTick = 0;
        }

        /// <summary>玩家实体(自动收获等玩家技能的中心;模拟距离由 WorldCore 统一判定)。</summary>
        public void SetPlayer(EntityId player) => _player = player;

        // ==================== 请求处理 ====================

        public void OnMachinePlaceRequest(in SimEvent ev)
        {
            EntityId actor = ev.Target;
            if (!_entityQuery.IsAlive(actor)) return;
            var payload = _arena.GetRef<MachinePlacePayload>(ev.Payload);
            LastPlaceError = string.Empty;
            if (!_content.TryGetMachine(payload.MachineRef, out MachineDto dto))
            {
                LastPlaceError = $"机器 {payload.MachineRef} 不存在";
                return;
            }
            if (!InReach(actor, payload.Cell))
            {
                LastPlaceError = "距离过远";
                return;
            }
            if (!CanPlaceAt(payload.Cell, dto, out string reason))
            {
                LastPlaceError = reason;
                return;
            }
            if (dto.KnowledgeReq != 0 && !_itemQuery.HasKnowledge(actor, dto.KnowledgeReq))
            {
                LastPlaceError = "未解锁机器知识";
                return;
            }
            ushort kit = _content.ItemIdOf("item:machine_kit");
            if (kit == 0 || !_itemQuery.HasItem(actor, kit))
            {
                LastPlaceError = "缺少机械套件";
                return;
            }
            _itemQuery.ConsumeOne(actor, kit, DomainItem.TransferReasons.Consume);
            byte rot = payload.Rot <= 3 ? payload.Rot : dto.DefaultRot;
            AddMachine(payload.MachineRef, payload.Cell, actor, rot);
        }

        public void OnMachineRemoveRequest(in SimEvent ev)
        {
            EntityId actor = ev.Target;
            var payload = _arena.GetRef<MachineRemovePayload>(ev.Payload);
            if (!_machines.TryGetValue(payload.MachineId, out MachineInstance? machine)) return;
            if (!InReach(actor, machine.Cell)) return;
            if (machine.Owner.IsValid)
            {
                ushort kit = _content.ItemIdOf("item:machine_kit");
                if (kit != 0) QueueTransfer(default, machine.Owner, kit, 1);
            }
            RemoveMachine(payload.MachineId, machine);
        }

        public void OnMachineInsertRequest(in SimEvent ev)
        {
            EntityId actor = ev.Target;
            var payload = _arena.GetRef<MachineIoPayload>(ev.Payload);
            if (!_machines.TryGetValue(payload.MachineId, out MachineInstance? machine)) return;
            if (!InReach(actor, machine.Cell)) return;
            if (!_content.TryGetMachine(machine.Ref, out MachineDto dto)) return;
            if (!AcceptsInput(dto, payload.ItemId)) return;

            int qty = Math.Max(1, payload.Qty);
            int have = _itemQuery.Count(actor, payload.ItemId);
            if (have < qty) return;
            int cap = BufferCap(machine);
            int current = machine.Inputs != null && machine.Inputs.TryGetValue(payload.ItemId, out int c) ? c : 0;
            if (current + qty > cap) qty = cap - current;
            if (qty <= 0) return;

            QueueTransfer(actor, default, payload.ItemId, qty);
            machine.Inputs ??= new Dictionary<ushort, int>();
            machine.Inputs[payload.ItemId] = current + qty;
            if (machine.State == MachineState.MissingInput) SetState(machine, MachineState.Idle);
        }

        public void OnMachineExtractRequest(in SimEvent ev)
        {
            EntityId actor = ev.Target;
            var payload = _arena.GetRef<MachineIoPayload>(ev.Payload);
            if (!_machines.TryGetValue(payload.MachineId, out MachineInstance? machine)) return;
            if (!InReach(actor, machine.Cell)) return;
            if (machine.Outputs == null || !machine.Outputs.TryGetValue(payload.ItemId, out int have)) return;
            int qty = Math.Min(Math.Max(1, payload.Qty), have);
            machine.Outputs[payload.ItemId] = have - qty;
            if (machine.Outputs[payload.ItemId] <= 0) machine.Outputs.Remove(payload.ItemId);
            QueueTransfer(default, actor, payload.ItemId, qty);
            if (machine.State == MachineState.Blocked) SetState(machine, MachineState.Idle);
        }

        public void OnMachineToggleRequest(in SimEvent ev)
        {
            var payload = _arena.GetRef<MachineTogglePayload>(ev.Payload);
            if (!_machines.TryGetValue(payload.MachineId, out MachineInstance? machine)) return;
            if (!_content.TryGetMachine(machine.Ref, out MachineDto dto)) return;
            if (dto.LogicRole == LogicRole.Clock)
            {
                // UI 便捷:点击时钟循环常见周期(20/60/120/300/900 tick)。
                int[] periods = { 20, 60, 120, 300, 900 };
                int idx = Array.IndexOf(periods, machine.ClockPeriod);
                machine.ClockPeriod = periods[(idx + 1) % periods.Length];
                return;
            }
            if (dto.LogicRole != LogicRole.Switch) return;
            machine.LogicOn = !machine.LogicOn;
            SetState(machine, machine.LogicOn ? MachineState.Working : MachineState.Idle);
        }

        public void OnNetworkConnectRequest(in SimEvent ev)
        {
            var payload = _arena.GetRef<NetworkConnectPayload>(ev.Payload);
            if (payload.NodeA == payload.NodeB) return;
            if (!_machines.TryGetValue(payload.NodeA, out MachineInstance? a)
                || !_machines.TryGetValue(payload.NodeB, out MachineInstance? b))
                return;
            if (GridMath.Chebyshev(a.Cell, b.Cell) > 8) return;
            if (!CanConnect(a, b, payload.Kind)) return;
            AddEdge(payload.NodeA, payload.NodeB, payload.Kind, explicitEdge: true);
            var net = new NetworkChangedPayload(payload.Kind, 1, 0);
            uint h = _arena.Alloc(net);
            _bus.Publish(SimEvent.Broadcast(EventIds.NetworkChanged, default, ev.Source, Fp32.One, h));
        }

        // ==================== tick ====================

        public void Tick()
        {
            _simCellCache.Clear(); // L5:模拟判定缓存按 tick 失效
            if (_dirty) RebuildGraphs();
            // B4-e:有状态元件在固定点求值前锁存本 tick 输出,求值后采样输入边沿。
            UpdateStatefulSources();
            EvaluateSignals();
            CaptureCounterInputs();
            ProcessMachines();
            TransferThroughPipes();
            TickAutoHarvest();
        }

        /// <summary>
        /// 机器是否继续模拟:统一查询 WorldCore(玩家模拟半径 ∪ 常加载区块)。
        /// L5:结果按 tick 缓存,同 tick 内同格(信号迭代/机器处理/管道转运/侦测器/计数器)
        /// 只查一次,避免每 tick 对同一格重复 HashSet + Exists + Get。
        /// </summary>
        private bool InSimDistance(Cell cell)
        {
            if (_simCellCache.TryGetValue(cell, out bool simulated)) return simulated;
            simulated = _worldQuery.IsCellSimulated(cell);
            _simCellCache[cell] = simulated;
            return simulated;
        }

        private void ProcessMachines()
        {
            uint[] ids = SortedIds();
            if (ids.Length == 0) return;
            int budget = Math.Max(1, _content.Automation.MachineBudgetPerTick);
            int start = Array.BinarySearch(ids, _machineCursor);
            if (start < 0) start = ~start;
            if (start >= ids.Length) start = 0;

            for (int k = 0; k < ids.Length; k++)
            {
                uint id = ids[(start + k) % ids.Length];
                if (!_machines.TryGetValue(id, out MachineInstance? machine)) continue;
                if (!InSimDistance(machine.Cell)) continue;
                if (_tick < machine.NextActionTick) continue;
                if (_opsThisTick >= budget)
                {
                    _machineCursor = id;
                    return;
                }
                _opsThisTick++;
                ProcessOne(machine);
            }
            _machineCursor = ids[0];
        }

        private void ProcessOne(MachineInstance machine)
        {
            if (!_content.TryGetMachine(machine.Ref, out MachineDto dto))
            {
                SetState(machine, MachineState.Disabled, MachineStateReason.InvalidContent);
                return;
            }
            int interval = machine.Interval;
            if (dto.Category == MachineCategory.Spawner && dto.SpawnIntervalTicks > 0)
                interval = dto.SpawnIntervalTicks; // 刷怪塔按 spawn_interval_ticks,不是机器节拍
            machine.NextActionTick = _tick + (ulong)Math.Max(1, interval);

            if (machine.Busy)
            {
                if (_tick >= machine.CompleteTick) CompleteCraft(machine, dto);
                return;
            }

            switch (dto.Category)
            {
                case MachineCategory.Logic:
                case MachineCategory.Wire:
                    UpdateLogicState(machine, dto);
                    break;
                case MachineCategory.Crafter:
                    TryStartCraft(machine, dto);
                    break;
                case MachineCategory.Farm:
                    TickFarm(machine, dto);
                    break;
                case MachineCategory.Spawner:
                    TickSpawner(machine, dto);
                    break;
                case MachineCategory.Movement:
                    TickPiston(machine, dto);
                    break;
                case MachineCategory.Pipe:
                    SetState(machine, MachineState.Idle);
                    break;
            }
        }

        private void UpdateLogicState(MachineInstance machine, in MachineDto dto)
        {
            if (dto.LogicRole == LogicRole.Switch || dto.LogicRole == LogicRole.Mos)
                SetState(machine, machine.Signal ? MachineState.Working : MachineState.Idle);
            else if (dto.LogicRole == LogicRole.Lamp)
                SetState(machine, machine.Signal ? MachineState.Working : MachineState.Idle);
            else if (dto.LogicRole == LogicRole.None && dto.Category == MachineCategory.Wire)
                SetState(machine, machine.Signal ? MachineState.Working : MachineState.Idle);
            else
                SetState(machine, machine.Signal ? MachineState.Working : MachineState.Idle);
        }

        private void TryStartCraft(MachineInstance machine, in MachineDto dto)
        {
            if (dto.Process == null) return;
            MachineProcessSpec process = dto.Process.Value;
            int cap = BufferCap(machine);
            for (int o = 0; o < process.Outputs.Length; o++)
            {
                int outHave = machine.Outputs != null && machine.Outputs.TryGetValue(process.Outputs[o], out int c) ? c : 0;
                if (outHave + 1 > cap)
                {
                    SetState(machine, MachineState.Blocked, MachineStateReason.OutputFull);
                    return;
                }
            }
            // 同一物品可能在配方中出现多次:先按合计需求校验,再按合计一次性扣减。
            for (int i = 0; i < process.Inputs.Length; i++)
            {
                ushort item = process.Inputs[i];
                int need = 0;
                for (int k = 0; k < process.Inputs.Length; k++)
                    if (process.Inputs[k] == item) need++;
                int have = machine.Inputs != null && machine.Inputs.TryGetValue(item, out int c) ? c : 0;
                if (have < need)
                {
                    SetState(machine, MachineState.MissingInput, MachineStateReason.MissingInput);
                    return;
                }
            }
            for (int i = 0; i < process.Inputs.Length; i++)
            {
                ushort item = process.Inputs[i];
                bool seen = false;
                for (int k = 0; k < i; k++)
                    if (process.Inputs[k] == item) { seen = true; break; }
                if (seen) continue;
                int need = 0;
                for (int k = 0; k < process.Inputs.Length; k++)
                    if (process.Inputs[k] == item) need++;
                int left = machine.Inputs![item] - need;
                if (left <= 0) machine.Inputs.Remove(item);
                else machine.Inputs[item] = left;
            }
            machine.Busy = true;
            machine.CompleteTick = _tick + (ulong)Math.Max(1, process.DurationTicks);
            SetState(machine, MachineState.Working);
        }

        private void CompleteCraft(MachineInstance machine, in MachineDto dto)
        {
            if (dto.Process != null)
            {
                MachineProcessSpec process = dto.Process.Value;
                machine.Outputs ??= new Dictionary<ushort, int>();
                int cap = BufferCap(machine);
                for (int i = 0; i < process.Outputs.Length; i++)
                {
                    int have = machine.Outputs.TryGetValue(process.Outputs[i], out int c) ? c : 0;
                    machine.Outputs[process.Outputs[i]] = Math.Min(cap, have + 1);
                }
            }
            machine.Busy = false;
            SetState(machine, MachineState.Idle);
        }

        // ==================== 机器/边维护 ====================

        private bool CanPlaceAt(Cell cell, in MachineDto dto, out string reason)
        {
            reason = string.Empty;
            if (!_worldQuery.IsCellLoaded(cell)) { reason = "区块未加载"; return false; }
            if (_machineAtCell.ContainsKey(cell)) { reason = "格已有机器"; return false; }
            if (_farm.PlotIdAtCell(cell) != 0) { reason = "格已有作物"; return false; }
            if (DomainWorld.WorldCore.IsBlocked(_worldQuery.GetBlock(cell))) { reason = "格被方块阻挡"; return false; }
            return true;
        }

        private uint AddMachine(ushort machineRef, Cell cell, EntityId owner, byte rot)
        {
            _content.TryGetMachine(machineRef, out MachineDto dto);
            uint id = _nextMachineId++;
            var machine = new MachineInstance
            {
                Id = id, Ref = machineRef, Cell = cell, Owner = owner, Rot = (byte)(rot & 3),
                State = MachineState.Idle, NextActionTick = _tick,
                ClockPeriod = DefaultClockPeriod,
                CounterThreshold = dto.Threshold > 0 ? dto.Threshold : 3,
                Category = dto.Category, SignalNode = IsSignalNode(dto),
                Interval = dto.Interval > 0 ? dto.Interval
                    : (dto.Category == MachineCategory.Farm ? DefaultFarmInterval : DefaultMachineInterval),
            };
            _machines[id] = machine;
            _machineAtCell[cell] = id;
            _dirty = true;
            InvalidateSorted();
            AutoConnect(machine);
            SetState(machine, MachineState.Idle, MachineStateReason.None, force: true);
            return id;
        }

        private void RemoveMachine(uint id, MachineInstance machine)
        {
            _machines.Remove(id);
            _machineAtCell.Remove(machine.Cell);
            _edges.RemoveAll(e => e.From == id || e.To == id);
            InvalidateSorted();
            _spawned.Remove(id);
            _dirty = true;
            var payload = new MachineRemovedPayload(id, machine.Cell);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Broadcast(EventIds.MachineRemoved, machine.Owner, machine.Owner, Fp32.Zero, h));
        }

        /// <summary>4 邻域自动连接:管道连管道/机器;逻辑/信号线按端口匹配连边。</summary>
        private void AutoConnect(MachineInstance machine)
        {
            _content.TryGetMachine(machine.Ref, out MachineDto self);
            for (byte dir = 0; dir < 4; dir++)
            {
                Cell n = Neighbor(machine.Cell, dir);
                if (!_machineAtCell.TryGetValue(n, out uint otherId)) continue;
                MachineInstance other = _machines[otherId];
                _content.TryGetMachine(other.Ref, out MachineDto odto);
                bool pipe = self.Category == MachineCategory.Pipe || odto.Category == MachineCategory.Pipe;
                if (pipe && (self.Category == MachineCategory.Pipe || odto.Category == MachineCategory.Pipe))
                    AddEdge(machine.Id, otherId, NetworkKinds.Pipe);
                if (IsSignalNode(self) && IsSignalNode(odto) && SameSignalColor(machine, other)
                    && PortConnected(self, machine.Rot, odto, other.Rot, dir))
                    AddEdge(machine.Id, otherId, NetworkKinds.Logic);
            }
        }

        private static bool IsSignalNode(in MachineDto dto)
            => dto.Category == MachineCategory.Wire || dto.Category == MachineCategory.Logic
               || dto.Category == MachineCategory.Movement;

        private bool CanConnect(MachineInstance a, MachineInstance b, byte kind)
        {
            _content.TryGetMachine(a.Ref, out MachineDto ad);
            _content.TryGetMachine(b.Ref, out MachineDto bd);
            return kind switch
            {
                NetworkKinds.Pipe => ad.Category == MachineCategory.Pipe || bd.Category == MachineCategory.Pipe,
                NetworkKinds.Logic => IsSignalNode(ad) && IsSignalNode(bd) && SameSignalColor(a, b),
                _ => false,
            };
        }

        private void AddEdge(uint from, uint to, byte kind, bool explicitEdge = false)
        {
            for (int i = 0; i < _edges.Count; i++)
            {
                NetEdge e = _edges[i];
                if (e.Kind == kind && ((e.From == from && e.To == to) || (e.From == to && e.To == from)))
                {
                    // 自动边升级为显式边,重建自动边时保留
                    if (explicitEdge && !e.Explicit) _edges[i] = new NetEdge(e.From, e.To, e.Kind, true);
                    return;
                }
            }
            _edges.Add(new NetEdge(from, to, kind, explicitEdge));
            _dirty = true;
        }

        private void SetState(MachineInstance machine, MachineState state,
            MachineStateReason reason = MachineStateReason.None, bool force = false)
        {
            if (machine.State == state && machine.Reason == (byte)reason && !force) return;
            machine.State = state;
            machine.Reason = (byte)reason;
            var payload = new MachineStatePayload(machine.Id, state, (byte)reason);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Broadcast(EventIds.MachineStateChanged, machine.Owner, default,
                Fp32.FromInt((byte)state), h));
        }

        private void QueueTransfer(EntityId from, EntityId to, ushort itemId, int qty)
        {
            if (qty <= 0) return;
            var transfer = new DomainItem.TransferPayload(from, to, itemId, qty,
                DomainItem.TransferReasons.Machine);
            uint h = _arena.Alloc(transfer);
            _bus.Publish(SimEvent.Directed(EventIds.TransferRequest, to, from, Fp32.Zero, h));
        }

        private bool InReach(EntityId actor, Cell cell)
        {
            Cell pos = _entityQuery.Position(actor);
            return Math.Max(Math.Abs(pos.X - cell.X), Math.Abs(pos.Y - cell.Y)) <= MachineReach;
        }

        private uint[] SortedIds()
        {
            if (!_sortedDirty) return _sortedIds;
            _sortedIds = new uint[_machines.Count];
            _machines.Keys.CopyTo(_sortedIds, 0);
            Array.Sort(_sortedIds);
            _sortedDirty = false;
            return _sortedIds;
        }

        private void InvalidateSorted() => _sortedDirty = true;

        private int BufferCap(MachineInstance machine)
        {
            int cap = MaxMachineBuffer;
            if (machine.Owner.IsValid && _entityQuery.IsAlive(machine.Owner))
            {
                Fp32 bonus = _entityQuery.GetStat(machine.Owner, StatKey.StorageCapacityMult);
                if (bonus.Raw > 0) cap = (Fp32.FromInt(cap) * (Fp32.One + bonus)).ToIntFloor();
            }
            return Math.Max(1, cap);
        }

        // ==================== 坐标/端口 ====================

        /// <summary>方向 0=N/1=E/2=S/3=W。</summary>
        private static Cell Neighbor(Cell cell, int dir) => dir switch
        {
            0 => new Cell(cell.X, cell.Y - 1),
            1 => new Cell(cell.X + 1, cell.Y),
            2 => new Cell(cell.X, cell.Y + 1),
            _ => new Cell(cell.X - 1, cell.Y),
        };

        private static byte OutPort(int dir) => (byte)(2 << (dir * 2));
        private static byte InPort(int dir) => (byte)(1 << (dir * 2));

        /// <summary>两格之间的端口是否导通(dir = A→B 的方向)。</summary>
        private static bool PortConnected(in MachineDto a, byte rotA, in MachineDto b, byte rotB, int dir)
        {
            _ = rotA; _ = rotB;
            byte aOut = a.Ports == 0 ? MachinePorts.AllOut : a.Ports;
            byte bIn = b.Ports == 0 ? MachinePorts.AllIn : b.Ports;
            if ((aOut & OutPort(dir)) == 0) return false;
            if ((bIn & InPort((dir + 2) & 3)) == 0) return false;
            return true;
        }

        /// <summary>机器面前格(朝向 rot)。</summary>
        private static Cell FrontCell(MachineInstance machine) => Neighbor(machine.Cell, machine.Rot);

        private bool TryGetDto(MachineInstance machine, out MachineDto dto)
            => _content.TryGetMachine(machine.Ref, out dto);

        private int InputSignal(MachineInstance machine)
        {
            if (!TryGetDto(machine, out MachineDto self)) return 0;
            int any = 0;
            for (int dir = 0; dir < 4; dir++)
            {
                Cell n = Neighbor(machine.Cell, dir);
                if (!_machineAtCell.TryGetValue(n, out uint otherId)) continue;
                MachineInstance other = _machines[otherId];
                if (!TryGetDto(other, out MachineDto odto)) continue;
                if (!PortConnected(odto, other.Rot, self, machine.Rot, (dir + 2) & 3)) continue;
                if (other.Signal) any = 1;
            }
            return any;
        }

        private bool NeighborSignal(Cell from, int dir, out bool signal)
        {
            signal = false;
            if (!_machineAtCell.TryGetValue(Neighbor(from, dir), out uint id)) return false;
            MachineInstance other = _machines[id];
            if (!TryGetDto(other, out MachineDto self)) return false;
            _ = self;
            signal = other.Signal;
            return true;
        }
    }
}
