using System;
using System.Collections.Generic;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.Save;
using System.Text.Json.Nodes;

namespace SimCore.Domain.AutoCore
{
    public sealed partial class AutoCore
    {
        private static bool ProcessNeeds(in MachineProcessSpec process, ushort item)
        {
            for (int i = 0; i < process.Inputs.Length; i++)
                if (process.Inputs[i] == item) return true;
            return false;
        }

        private static bool AcceptsInput(in MachineDto dto, ushort item)
            => dto.Process != null && ProcessNeeds(dto.Process.Value, item);

        // ==================== 图/管道 ====================

        private void RebuildGraphs()
        {
            uint[] ids = SortedIds();
            var nodes = new GraphNode[ids.Length];
            _pipeGraph.NodeIndex.Clear();
            for (int i = 0; i < ids.Length; i++)
            {
                _pipeGraph.NodeIndex[ids[i]] = i;
                nodes[i] = new GraphNode((int)ids[i], NetworkKinds.Pipe, Fp32.Zero, Fp32.Zero);
            }
            var edges = new List<GraphEdge>();
            for (int i = 0; i < _edges.Count; i++)
            {
                NetEdge e = _edges[i];
                if (e.Kind != NetworkKinds.Pipe) continue;
                if (!_pipeGraph.NodeIndex.TryGetValue(e.From, out int a)
                    || !_pipeGraph.NodeIndex.TryGetValue(e.To, out int b)) continue;
                edges.Add(new GraphEdge(a, b, 4));
            }
            var snapshot = new GraphSnapshot(nodes, edges.ToArray(), 0);
            int[] comp = new int[nodes.Length];
            int components = NetworkGraph.RebuildComponents(in snapshot, default, comp);
            _pipeGraph.Snapshot = snapshot;
            _pipeGraph.ComponentOf = comp;
            _pipeGraph.ComponentCount = components;
            var signal = new List<uint>();
            for (int i = 0; i < ids.Length; i++)
                if (_machines[ids[i]].SignalNode) signal.Add(ids[i]);
            _signalIds = signal.ToArray();
            _dirty = false;
        }

        private void TransferThroughPipes()
        {
            if (_pipeGraph.ComponentCount == 0 || _edges.Count == 0) return;
            uint[] ids = SortedIds();
            var producers = new Dictionary<int, List<uint>>();
            var consumers = new Dictionary<int, List<uint>>();
            for (int i = 0; i < ids.Length; i++)
            {
                if (!_machines.TryGetValue(ids[i], out MachineInstance? m)) continue;
                if (!InSimDistance(m.Cell)) continue;
                if (!_pipeGraph.NodeIndex.TryGetValue(ids[i], out int node)) continue;
                int comp = _pipeGraph.ComponentOf[node];
                if (m.Outputs != null && m.Outputs.Count > 0)
                {
                    if (!producers.TryGetValue(comp, out List<uint>? list)) producers[comp] = list = new List<uint>();
                    list.Add(ids[i]);
                }
                _content.TryGetMachine(m.Ref, out MachineDto dto);
                if (dto.Process != null && dto.Process.Value.Inputs.Length > 0)
                {
                    if (!consumers.TryGetValue(comp, out List<uint>? list)) consumers[comp] = list = new List<uint>();
                    list.Add(ids[i]);
                }
            }

            int globalBudget = Math.Max(1, _content.Automation.PipeBudgetPerTick);
            int movedTotal = 0;
            foreach (KeyValuePair<int, List<uint>> kv in producers)
            {
                if (!consumers.TryGetValue(kv.Key, out List<uint>? consumerList)) continue;
                int moves = 0;
                foreach (uint pid in kv.Value)
                {
                    if (movedTotal >= globalBudget) break; // 每生产者预算由下方 budget 控制,组件级不能先截断加成
                    MachineInstance producer = _machines[pid];
                    if (producer.Outputs == null || producer.Outputs.Count == 0) continue;
                    int budget = PipeMovesPerComponent;
                    if (producer.Owner.IsValid && _entityQuery.IsAlive(producer.Owner))
                    {
                        Fp32 bonus = _entityQuery.GetStat(producer.Owner, StatKey.PipeThroughputMult);
                        if (bonus.Raw > 0) budget = (Fp32.FromInt(budget) * (Fp32.One + bonus)).ToIntFloor();
                    }
                    budget = Math.Max(1, budget);

                    var items = new List<ushort>(producer.Outputs.Keys);
                    items.Sort();
                    foreach (ushort item in items)
                    {
                        if (moves >= budget || movedTotal >= globalBudget) break;
                        foreach (uint cid in consumerList)
                        {
                            if (moves >= budget || movedTotal >= globalBudget) break;
                            MachineInstance consumer = _machines[cid];
                            if (!_content.TryGetMachine(consumer.Ref, out MachineDto cdto) || cdto.Process == null)
                                continue;
                            if (!ProcessNeeds(cdto.Process.Value, item)) continue;
                            int current = consumer.Inputs != null && consumer.Inputs.TryGetValue(item, out int c) ? c : 0;
                            int cap = BufferCap(consumer);
                            if (current >= cap) continue;
                            int have = producer.Outputs.TryGetValue(item, out int q) ? q : 0;
                            int qty = Math.Min(Math.Min(have, cap - current), Math.Min(budget - moves, globalBudget - movedTotal));
                            if (qty <= 0) continue;
                            producer.Outputs[item] = have - qty;
                            if (have - qty <= 0) producer.Outputs.Remove(item);
                            consumer.Inputs ??= new Dictionary<ushort, int>();
                            consumer.Inputs[item] = current + qty;
                            moves++;
                            movedTotal++;
                            if (consumer.State == MachineState.MissingInput) SetState(consumer, MachineState.Idle);
                            var info = new PipeItemPayload(item, pid, cid, NetworkKinds.Pipe);
                            uint h = _arena.Alloc(info);
                            _bus.Publish(SimEvent.Broadcast(EventIds.ItemThroughPipe,
                                producer.Owner, consumer.Owner, Fp32.FromInt(qty), h));
                        }
                    }
                }
            }
        }

        // ==================== IAutoQuery ====================

        public MachineState Machine(uint machineId)
            => _machines.TryGetValue(machineId, out MachineInstance? m) ? m.State : (MachineState)0xFF;

        public bool Connected(uint nodeA, uint nodeB)
            => SameComponent(_pipeGraph, nodeA, nodeB);

        private static bool SameComponent(GraphData g, uint a, uint b)
        {
            if (!g.NodeIndex.TryGetValue(a, out int ia) || !g.NodeIndex.TryGetValue(b, out int ib))
                return false;
            return g.ComponentOf[ia] == g.ComponentOf[ib];
        }

        public int MachineCount => _machines.Count;

        public MachineView MachineAt(int index)
        {
            uint[] ids = SortedIds();
            if (index < 0 || index >= ids.Length) return default;
            return ToView(_machines[ids[index]]);
        }

        public bool IsMachineCell(Cell cell) => _machineAtCell.ContainsKey(cell);

        public uint MachineIdAtCell(Cell cell) => _machineAtCell.TryGetValue(cell, out uint id) ? id : 0;

        public int EdgeCount => _edges.Count;

        public bool TryGetEdge(int index, out uint from, out uint to, out byte kind)
        {
            from = 0; to = 0; kind = 0;
            if (index < 0 || index >= _edges.Count) return false;
            NetEdge e = _edges[index];
            from = e.From; to = e.To; kind = e.Kind;
            return true;
        }

        public bool TryGetMachine(uint machineId, out MachineView view)
        {
            view = default;
            if (!_machines.TryGetValue(machineId, out MachineInstance? m)) return false;
            view = ToView(m);
            return true;
        }

        private static MachineView ToView(MachineInstance m)
        {
            int inputs = 0, outputs = 0;
            if (m.Inputs != null) foreach (int q in m.Inputs.Values) inputs += q;
            if (m.Outputs != null) foreach (int q in m.Outputs.Values) outputs += q;
            return new MachineView(m.Id, m.Ref, m.Cell, m.State, m.Rot, m.Reason,
                m.Signal, m.ClockPeriod, m.PistonExtended, m.Busy, inputs, outputs, m.LogicOn,
                m.WireColor);
        }

        public int InputCount(uint id)
        {
            if (!_machines.TryGetValue(id, out MachineInstance? m) || m.Inputs == null) return 0;
            return m.Inputs.Count;
        }

        public bool TryGetInput(uint id, int index, out ushort item, out int qty)
        {
            item = 0; qty = 0;
            if (!_machines.TryGetValue(id, out MachineInstance? m) || m.Inputs == null) return false;
            if (index < 0 || index >= m.Inputs.Count) return false;
            var keys = new List<ushort>(m.Inputs.Keys);
            keys.Sort();
            item = keys[index];
            qty = m.Inputs[item];
            return true;
        }

        public int OutputCount(uint id)
        {
            if (!_machines.TryGetValue(id, out MachineInstance? m) || m.Outputs == null) return 0;
            return m.Outputs.Count;
        }

        public bool TryGetOutput(uint id, int index, out ushort item, out int qty)
        {
            item = 0; qty = 0;
            if (!_machines.TryGetValue(id, out MachineInstance? m) || m.Outputs == null) return false;
            if (index < 0 || index >= m.Outputs.Count) return false;
            var keys = new List<ushort>(m.Outputs.Keys);
            keys.Sort();
            item = keys[index];
            qty = m.Outputs[item];
            return true;
        }

        /// <summary>自检/压测:绕过套件/知识/事件直接注册机器。</summary>
        public uint DebugAddMachine(ushort machineRef, Cell cell, EntityId owner = default)
        {
            if (_machineAtCell.ContainsKey(cell)) return 0;
            _content.TryGetMachine(machineRef, out MachineDto dto);
            return AddMachine(machineRef, cell, owner, dto.DefaultRot);
        }

        public bool DebugInsert(uint machineId, ushort itemId, int qty)
        {
            if (!_machines.TryGetValue(machineId, out MachineInstance? m)) return false;
            m.Inputs ??= new Dictionary<ushort, int>();
            int have = m.Inputs.TryGetValue(itemId, out int c) ? c : 0;
            m.Inputs[itemId] = Math.Min(BufferCap(m), have + Math.Max(1, qty));
            return true;
        }

        // ==================== 存档 ====================

        public void ResetForLoad()
        {
            _machines.Clear();
            _machineAtCell.Clear();
            _edges.Clear();
            _spawned.Clear();
            ClearPendingPistonBlockMoves();
            _nextMachineId = 1;
            _machineCursor = 0;
            _dirty = true;
            InvalidateSorted();
            _pipeGraph.NodeIndex.Clear();
        }

        /// <summary>
        /// B4a:遍历全部机器格(不分配中间集合)。读档后由 SimEngine 用来确保这些格
        /// 所在区块已加载——跨边界执行件(活塞推方块/门)要读 <c>WorldCore.GetBlock</c>,
        /// 未加载区块返回 Air 会让方块状态在下一 tick 前看似丢失。
        /// </summary>
        public void ForEachMachineCell(Action<Cell> visit)
        {
            foreach (MachineInstance m in _machines.Values) visit(m.Cell);
        }

        public void WriteSave(SaveWriter w)
        {
            JsonObject s = w.Section("auto");
            var arr = new JsonArray();
            foreach (uint id in SortedIds())
            {
                MachineInstance m = _machines[id];
                var inputs = new JsonObject();
                if (m.Inputs != null) foreach (KeyValuePair<ushort, int> kv in m.Inputs) inputs[kv.Key.ToString()] = kv.Value;
                var outputs = new JsonObject();
                if (m.Outputs != null) foreach (KeyValuePair<ushort, int> kv in m.Outputs) outputs[kv.Key.ToString()] = kv.Value;
                var spawnedIds = new JsonArray();
                if (_spawned.TryGetValue(id, out HashSet<EntityId>? spawnedSet))
                {
                    var spawnedList = new List<EntityId>(spawnedSet);
                    spawnedList.Sort((a, b) => a.Value.CompareTo(b.Value)); // 存档确定性
                    foreach (EntityId eid in spawnedList) spawnedIds.Add(eid.Value);
                }
                arr.Add(new JsonObject
                {
                    ["id"] = id, ["ref"] = (int)m.Ref, ["x"] = m.Cell.X, ["y"] = m.Cell.Y,
                    ["owner"] = m.Owner.Value, ["rot"] = (int)m.Rot,
                    ["state"] = (int)m.State, ["reason"] = (int)m.Reason, ["busy"] = m.Busy,
                    ["complete"] = m.CompleteTick, ["next"] = m.NextActionTick,
                    ["logic"] = m.LogicOn, ["signal"] = m.Signal,
                    ["clock_period"] = m.ClockPeriod, ["piston"] = m.PistonExtended,
                    ["wire_color"] = (int)m.WireColor,
                    ["spawned"] = m.SpawnedAlive, ["spawned_ids"] = spawnedIds,
                    // B4-e:侦测器四邻基线/脉冲与计数器累计值随存档(旧档缺字段 = 未采样/0)。
                    ["det_blocks"] = IntArrayOf(m.DetectorLastBlock),
                    ["det_counts"] = IntArrayOf(m.DetectorLastCount),
                    ["det_out"] = m.DetectorOut,
                    ["ctr_count"] = m.CounterCount, ["ctr_last_in"] = m.CounterLastInput,
                    ["ctr_out"] = m.CounterOut,
                    ["inputs"] = inputs, ["outputs"] = outputs,
                });
            }
            s["machines"] = arr;
            var edges = new JsonArray();
            foreach (NetEdge e in _edges)
                edges.Add(new JsonObject
                {
                    ["from"] = e.From, ["to"] = e.To, ["kind"] = (int)e.Kind,
                    ["explicit"] = e.Explicit,
                });
            s["edges"] = edges;
            s["next_id"] = _nextMachineId;
            s["cursor"] = _machineCursor;
        }

        public void LoadSave(SaveReader r)
        {
            ResetForLoad();
            JsonObject? s = r.Section("auto");
            if (s == null) return;
            if (s["machines"] is JsonArray arr)
            {
                foreach (JsonNode? node in arr)
                {
                    if (node is not JsonObject o) continue;
                    uint id = o["id"]!.GetValue<uint>();
                    var m = new MachineInstance
                    {
                        Id = id,
                        Ref = (ushort)o["ref"]!.GetValue<int>(),
                        Cell = new Cell(o["x"]!.GetValue<int>(), o["y"]!.GetValue<int>()),
                        Owner = new EntityId(o["owner"]?.GetValue<uint>() ?? 0),
                        Rot = (byte)Math.Clamp(o["rot"]?.GetValue<int>() ?? 0, 0, 3),
                        State = (MachineState)(byte)o["state"]!.GetValue<int>(),
                        Reason = (byte)(o["reason"]?.GetValue<int>() ?? 0),
                        Busy = o["busy"]?.GetValue<bool>() ?? false,
                        CompleteTick = o["complete"]?.GetValue<ulong>() ?? 0,
                        NextActionTick = o["next"]?.GetValue<ulong>() ?? 0,
                        LogicOn = o["logic"]?.GetValue<bool>() ?? false,
                        Signal = o["signal"]?.GetValue<bool>() ?? false,
                        ClockPeriod = Math.Clamp(o["clock_period"]?.GetValue<int>() ?? DefaultClockPeriod, 2, 9000),
                        PistonExtended = o["piston"]?.GetValue<bool>() ?? false,
                        // B4-c1:旧档没有 wire_color,按默认色 0 读取(不抛异常)。
                        WireColor = (byte)Math.Clamp(o["wire_color"]?.GetValue<int>() ?? 0, 0, 255),
                        SpawnedAlive = o["spawned"]?.GetValue<int>() ?? 0,
                    };
                    ApplyStatefulSave(o, m);
                    _content.TryGetMachine(m.Ref, out MachineDto dto);
                    m.CounterThreshold = dto.Threshold > 0 ? dto.Threshold : 3;
                    m.Category = dto.Category;
                    m.SignalNode = dto.Category == MachineCategory.Wire || dto.Category == MachineCategory.Logic
                                   || dto.Category == MachineCategory.Movement;
                    m.Interval = dto.Interval > 0 ? dto.Interval
                        : (dto.Category == MachineCategory.Farm ? DefaultFarmInterval : DefaultMachineInterval);
                    if (o["inputs"] is JsonObject inputs)
                    {
                        m.Inputs = new Dictionary<ushort, int>();
                        foreach (KeyValuePair<string, JsonNode?> kv in inputs)
                            m.Inputs[ushort.Parse(kv.Key)] = kv.Value!.GetValue<int>();
                    }
                    if (o["outputs"] is JsonObject outputs)
                    {
                        m.Outputs = new Dictionary<ushort, int>();
                        foreach (KeyValuePair<string, JsonNode?> kv in outputs)
                            m.Outputs[ushort.Parse(kv.Key)] = kv.Value!.GetValue<int>();
                    }
                    if (o["spawned_ids"] is JsonArray spawnedIds)
                    {
                        var set = new HashSet<EntityId>();
                        foreach (JsonNode? n in spawnedIds)
                            if (n != null) set.Add(new EntityId(n.GetValue<uint>()));
                        _spawned[id] = set;
                        m.SpawnedAlive = set.Count;
                    }
                    _machines[id] = m;
                    _machineAtCell[m.Cell] = id;
                    InvalidateSorted();
                    if (id >= _nextMachineId) _nextMachineId = id + 1;
                }
            }
            if (s["edges"] is JsonArray edges)
            {
                foreach (JsonNode? node in edges)
                {
                    if (node is not JsonObject e) continue;
                    _edges.Add(new NetEdge(e["from"]!.GetValue<uint>(), e["to"]!.GetValue<uint>(),
                        (byte)e["kind"]!.GetValue<int>(), e["explicit"]?.GetValue<bool>() ?? false));
                }
            }
            _machineCursor = s["cursor"]?.GetValue<uint>() ?? 0;
            _nextMachineId = Math.Max(_nextMachineId, s["next_id"]?.GetValue<uint>() ?? 1);
            _dirty = true;
        }
    }
}
