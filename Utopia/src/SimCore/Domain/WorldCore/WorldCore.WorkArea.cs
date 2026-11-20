using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using SimCore.Components;
using SimCore.Infra;
using SimCore.Save;
using SimCore.World;

namespace SimCore.Domain.WorldCore
{
    /// <summary>
    /// 工作区只读视图(B2a):锚点格 + 半径 + 所属玩家 + 绑定队友数。
    /// 判定口径与 <see cref="WorldCore.IsCellInWorkAreaOf"/> 一致(切比雪夫距离)。
    /// </summary>
    public readonly struct WorkAreaView
    {
        /// <summary>工作区句柄(单存档内 1 起递增)。</summary>
        public readonly uint Id;
        /// <summary>锚点格(放置标记的格)。</summary>
        public readonly Cell Anchor;
        /// <summary>半径(格,切比雪夫)。</summary>
        public readonly int Radius;
        /// <summary>所属玩家(放置者)。</summary>
        public readonly EntityId Owner;
        /// <summary>已绑定队友数。</summary>
        public readonly int TeammateCount;

        public WorkAreaView(uint id, Cell anchor, int radius, EntityId owner, int teammateCount)
        {
            Id = id;
            Anchor = anchor;
            Radius = radius;
            Owner = owner;
            TeammateCount = teammateCount;
        }

        /// <summary>格是否在工作区内(含边界)。</summary>
        public bool Contains(Cell c)
            => WorldCore.ContainsCell(Anchor, Radius, c);
    }

    /// <summary>
    /// B2a 工作区 v0:工作区对象、队友绑定与解绑。
    ///
    /// <para>工作区 = {锚点格, 半径, 所属玩家, 绑定队友列表};放置「役作碑」创建,
    /// 拆除标记销毁并解绑该区域所有队友。一个队友同一时间只绑定一个区域。</para>
    ///
    /// <para><b>绑定只由玩家动作触发</b>(<see cref="TryBindTeammate"/>):工作区不约束
    /// 队友的人身移动,只约束其生产目标的选择。路过不会自动绑定。</para>
    ///
    /// <para>上限(常量,超限拒绝并写 <see cref="LastWorkAreaError"/>):
    /// 单存档 <see cref="WorkAreaPerSaveMax"/> 个、每工作区 <see cref="WorkAreaTeammateMax"/> 名队友。</para>
    ///
    /// <para>持久化:随世界分节保存为 <c>work_areas</c>;旧档缺字段按空处理。
    /// 读档后由 <see cref="ValidateWorkAreasAfterLoad"/> 丢弃悬空绑定与幽灵工作区。</para>
    /// </summary>
    public sealed partial class WorldCore
    {
        // ==================== 常量 ====================

        /// <summary>单存档最多工作区数。</summary>
        public const int WorkAreaPerSaveMax = 4;

        /// <summary>每个工作区最多绑定队友数。</summary>
        public const int WorkAreaTeammateMax = 4;

        /// <summary>工作区默认半径(格,切比雪夫;v0 固定,预留数据化)。</summary>
        public const int WorkAreaDefaultRadius = 8;

        /// <summary>工作区半径合法上限(读档/外部输入钳制用)。</summary>
        public const int WorkAreaRadiusMax = 32;

        // ==================== 状态 ====================

        /// <summary>工作区内部记录(仅放置/拆除/绑定/读档时变更)。</summary>
        private sealed class WorkArea
        {
            public uint Id;
            public Cell Anchor;
            public int Radius;
            public EntityId Owner;
            public readonly List<EntityId> Teammates = new List<EntityId>();
        }

        /// <summary>工作区表:句柄 → 工作区(遍历一律先按句柄排序,确定性)。</summary>
        private readonly Dictionary<uint, WorkArea> _workAreas = new Dictionary<uint, WorkArea>();

        /// <summary>队友 → 工作区句柄(一个队友只绑定一个区域)。</summary>
        private readonly Dictionary<EntityId, uint> _npcWorkArea = new Dictionary<EntityId, uint>();

        /// <summary>下一个工作区句柄(读档取已用最大值 + 1)。</summary>
        private uint _nextWorkAreaId = 1;

        /// <summary>最近一次工作区操作的可读失败理由(成功时为空)。</summary>
        public string LastWorkAreaError { get; private set; } = string.Empty;

        // ==================== 查询 ====================

        /// <summary>当前工作区数量。</summary>
        public int WorkAreaCount => _workAreas.Count;

        /// <summary>队友是否已绑定工作区。</summary>
        public bool HasWorkArea(EntityId npc)
            => _npcWorkArea.TryGetValue(npc, out uint id) && _workAreas.ContainsKey(id);

        /// <summary>队友绑定的工作区句柄(未绑定返回 0)。</summary>
        public uint WorkAreaIdOf(EntityId npc)
            => _npcWorkArea.TryGetValue(npc, out uint id) && _workAreas.ContainsKey(id) ? id : 0;

        /// <summary>取队友绑定的工作区视图(未绑定返回 false)。</summary>
        public bool TryGetWorkAreaOf(EntityId npc, out WorkAreaView view)
        {
            view = default;
            if (!_npcWorkArea.TryGetValue(npc, out uint id)) return false;
            if (!_workAreas.TryGetValue(id, out WorkArea? area)) return false;
            view = ToView(area);
            return true;
        }

        /// <summary>目标格是否属于该队友绑定的工作区(无工作区一律 false)。</summary>
        public bool IsCellInWorkAreaOf(EntityId npc, Cell cell)
        {
            if (!_npcWorkArea.TryGetValue(npc, out uint id)) return false;
            return _workAreas.TryGetValue(id, out WorkArea? area) && area.Radius >= 0 && Contains(area, cell);
        }

        /// <summary>工作区快照(按句柄升序,确定性;供只读查询与存档)。</summary>
        public List<WorkAreaView> WorkAreasSorted()
        {
            var ids = new List<uint>(_workAreas.Keys);
            ids.Sort();
            var list = new List<WorkAreaView>(ids.Count);
            for (int i = 0; i < ids.Count; i++) list.Add(ToView(_workAreas[ids[i]]));
            return list;
        }

        /// <summary>工作区锚点格(未找到返回 false)。</summary>
        public bool TryGetWorkAreaAt(Cell anchor, out WorkAreaView view)
        {
            if (TryFindWorkAreaIdAt(anchor, out uint id))
            {
                view = ToView(_workAreas[id]);
                return true;
            }
            view = default;
            return false;
        }

        /// <summary>按锚点格线性查找工作区句柄(唯一查找入口)。</summary>
        private bool TryFindWorkAreaIdAt(Cell anchor, out uint id)
        {
            foreach (KeyValuePair<uint, WorkArea> kv in _workAreas)
            {
                if (kv.Value.Anchor != anchor) continue;
                id = kv.Key;
                return true;
            }
            id = 0;
            return false;
        }

        private static WorkAreaView ToView(WorkArea area)
            => new WorkAreaView(area.Id, area.Anchor, area.Radius, area.Owner, area.Teammates.Count);

        internal static bool ContainsCell(Cell anchor, int radius, Cell cell)
            => Math.Max(Math.Abs(cell.X - anchor.X), Math.Abs(cell.Y - anchor.Y)) <= radius;

        private static bool Contains(WorkArea area, Cell cell)
            => ContainsCell(area.Anchor, area.Radius, cell);

        // ==================== 创建/销毁 ====================

        /// <summary>
        /// 放置工作区标记时创建工作区;重复锚点或超上限时返回 false 并记录理由。
        /// </summary>
        public bool TryCreateWorkArea(Cell anchor, EntityId owner, out uint areaId)
        {
            LastWorkAreaError = string.Empty;
            areaId = 0;
            if (TryGetWorkAreaAt(anchor, out _))
            {
                LastWorkAreaError = "该位置已有工作区";
                return false;
            }
            if (_workAreas.Count >= WorkAreaPerSaveMax)
            {
                LastWorkAreaError = $"单存档工作区已达上限 {WorkAreaPerSaveMax}";
                return false;
            }
            areaId = _nextWorkAreaId++;
            _workAreas.Add(areaId, new WorkArea
            {
                Id = areaId,
                Anchor = anchor,
                Radius = WorkAreaDefaultRadius,
                Owner = owner,
            });
            return true;
        }

        /// <summary>
        /// 拆除工作区标记:销毁工作区并解绑其所有队友,队友回到「无工作区」状态。
        /// 返回被解绑的队友数(无工作区返回 0)。
        /// </summary>
        public int RemoveWorkAreaAt(Cell anchor)
        {
            LastWorkAreaError = string.Empty;
            if (!TryFindWorkAreaIdAt(anchor, out uint foundId)) return 0;
            int unbound = _workAreas[foundId].Teammates.Count;
            for (int i = 0; i < _workAreas[foundId].Teammates.Count; i++)
                _npcWorkArea.Remove(_workAreas[foundId].Teammates[i]);
            _workAreas.Remove(foundId);
            return unbound;
        }

        // ==================== 绑定/解绑 ====================

        /// <summary>
        /// 把队友绑定到工作区(<b>仅由玩家动作调用</b>)。已绑定其他区域时换绑
        /// (一个队友只绑定一个区域);已绑定此区域为幂等成功。
        /// 目标区域满员/不存在/不是 NPC 时返回 false 并记录理由。
        /// </summary>
        public bool TryBindTeammate(uint areaId, EntityId npc)
        {
            LastWorkAreaError = string.Empty;
            if (!_workAreas.TryGetValue(areaId, out WorkArea? area))
            {
                LastWorkAreaError = "工作区不存在";
                return false;
            }
            if (!IsTeammate(npc))
            {
                LastWorkAreaError = "目标不是队友(NPC)";
                return false;
            }
            if (_npcWorkArea.TryGetValue(npc, out uint current) && current == areaId) return true;
            if (area.Teammates.Count >= WorkAreaTeammateMax)
            {
                LastWorkAreaError = $"该工作区队友已达上限 {WorkAreaTeammateMax}";
                return false;
            }
            if (_npcWorkArea.TryGetValue(npc, out uint oldArea)) RemoveFromArea(oldArea, npc); // 换绑
            area.Teammates.Add(npc);
            _npcWorkArea[npc] = areaId;
            return true;
        }

        /// <summary>解绑单个队友(幂等:未绑定也返回 true,并清空上次错误理由)。</summary>
        public bool UnbindTeammate(EntityId npc)
        {
            LastWorkAreaError = string.Empty;
            if (!_npcWorkArea.TryGetValue(npc, out uint areaId)) return true;
            _npcWorkArea.Remove(npc);
            if (_workAreas.TryGetValue(areaId, out WorkArea? area)) area.Teammates.Remove(npc);
            return true;
        }

        private void RemoveFromArea(uint areaId, EntityId npc)
        {
            _npcWorkArea.Remove(npc);
            if (_workAreas.TryGetValue(areaId, out WorkArea? old)) old.Teammates.Remove(npc);
        }

        /// <summary>
        /// 清理已离开世界/已死亡的队友绑定(每 tick 开始调用),释放工作区名额。
        /// 只清理实体不存在的绑定;存活判定由 EntityCore 的回收流程负责。
        /// </summary>
        public int PruneInvalidWorkAreaBindings()
        {
            if (_npcWorkArea.Count == 0) return 0;
            List<EntityId>? stale = null;
            foreach (KeyValuePair<EntityId, uint> kv in _npcWorkArea)
                if (!_world.Exists(kv.Key) || !_world.Has<CompNpc>(kv.Key))
                    (stale ??= new List<EntityId>(4)).Add(kv.Key);
            for (int i = 0; i < (stale?.Count ?? 0); i++)
            {
                EntityId npc = stale![i];
                if (!_npcWorkArea.TryGetValue(npc, out uint areaId)) continue;
                _npcWorkArea.Remove(npc);
                if (_workAreas.TryGetValue(areaId, out WorkArea? area)) area.Teammates.Remove(npc);
            }
            return stale?.Count ?? 0;
        }

        private bool IsTeammate(EntityId npc)
            => npc.IsValid && _world.Exists(npc) && _world.Has<CompNpc>(npc)
               && _world.Get<CompNpc>(npc).Role != NpcRoles.None;

        // ==================== 读档清理与持久化 ====================

        /// <summary>读档重建前清空工作区与绑定。</summary>
        private void ClearWorkAreasForLoad()
        {
            _workAreas.Clear();
            _npcWorkArea.Clear();
            _nextWorkAreaId = 1;
            LastWorkAreaError = string.Empty;
        }

        /// <summary>写出工作区(按句柄升序;队友按绑定顺序,确定性)。</summary>
        private void WriteWorkAreaSave(JsonObject section)
        {
            var arr = new JsonArray();
            List<WorkAreaView> views = WorkAreasSorted();
            for (int i = 0; i < views.Count; i++)
            {
                WorkAreaView view = views[i];
                WorkArea area = _workAreas[view.Id];
                var mates = new JsonArray();
                for (int j = 0; j < area.Teammates.Count; j++) mates.Add(area.Teammates[j].Value);
                arr.Add(new JsonObject
                {
                    ["id"] = view.Id,
                    ["x"] = view.Anchor.X,
                    ["y"] = view.Anchor.Y,
                    ["radius"] = view.Radius,
                    ["owner"] = view.Owner.Value,
                    ["teammates"] = mates,
                });
            }
            section["work_areas"] = arr;
        }

        /// <summary>
        /// 读档应用完成后自愈(B2a):丢弃锚点标记已不存在的工作区(幽灵区)与
        /// 悬空/非 NPC/重复的队友绑定,并按清理结果重建索引以释放过期名额。
        /// 全部域读档完成后由 <see cref="SimEngine"/> 调用(此时实体已重建、区块覆盖已读回)。
        /// </summary>
        public int ValidateWorkAreasAfterLoad()
        {
            LastWorkAreaError = string.Empty;
            var ids = new List<uint>(_workAreas.Keys);
            ids.Sort();
            int droppedAreas = 0;
            _npcWorkArea.Clear();
            for (int i = 0; i < ids.Count; i++)
            {
                WorkArea area = _workAreas[ids[i]];
                if (!HasWorkAreaMarkerAt(area.Anchor))
                {
                    _workAreas.Remove(ids[i]);
                    droppedAreas++;
                    continue;
                }
                int write = 0;
                for (int r = 0; r < area.Teammates.Count; r++)
                {
                    EntityId npc = area.Teammates[r];
                    if (write >= WorkAreaTeammateMax) break;
                    if (_npcWorkArea.ContainsKey(npc) || !IsTeammate(npc)) continue;
                    area.Teammates[write++] = npc;
                    _npcWorkArea[npc] = area.Id;
                }
                if (write < area.Teammates.Count)
                    area.Teammates.RemoveRange(write, area.Teammates.Count - write);
            }
            return droppedAreas;
        }

        /// <summary>锚点格是否仍放着工作区标记方块(读档自愈用,不要求区块已加载)。</summary>
        private bool HasWorkAreaMarkerAt(Cell c) => GetOverride(c) == BlockIds.WorkArea;

        /// <summary>
        /// 读回工作区;字段缺失按空。坏条目(坐标/句柄非法、重复、超上限)整条跳过,
        /// 队友句柄只保留合法数值,且一个队友只保留首次出现的工作区。
        /// 实体存在性与锚点方块由 <see cref="ValidateWorkAreasAfterLoad"/> 在读档完成后校验。
        /// </summary>
        private void LoadWorkAreaSave(JsonObject? section)
        {
            ClearWorkAreasForLoad();
            if (section?["work_areas"] is not JsonArray arr) return;
            foreach (JsonNode? node in arr)
            {
                if (node is not JsonObject o) continue;
                if (_workAreas.Count >= WorkAreaPerSaveMax) break;
                if (o["id"] is not JsonValue iv || !iv.TryGetValue(out uint id) || id == 0) continue;
                if (_workAreas.ContainsKey(id)) continue;
                if (o["x"] is not JsonValue xv || !xv.TryGetValue(out int x)) continue;
                if (o["y"] is not JsonValue yv || !yv.TryGetValue(out int y)) continue;
                int radius = WorkAreaDefaultRadius;
                if (o["radius"] is JsonValue rv && rv.TryGetValue(out int savedRadius))
                    radius = Math.Clamp(savedRadius, 0, WorkAreaRadiusMax);
                EntityId owner = default;
                if (o["owner"] is JsonValue ov && ov.TryGetValue(out uint ownerValue))
                    owner = new EntityId(ownerValue);
                var area = new WorkArea
                {
                    Id = id,
                    Anchor = new Cell(x, y),
                    Radius = radius,
                    Owner = owner,
                };
                if (o["teammates"] is JsonArray mates)
                {
                    foreach (JsonNode? mateNode in mates)
                    {
                        if (area.Teammates.Count >= WorkAreaTeammateMax) break;
                        if (mateNode is not JsonValue mv || !mv.TryGetValue(out uint mate)) continue;
                        var npc = new EntityId(mate);
                        if (!npc.IsValid || _npcWorkArea.ContainsKey(npc)) continue;
                        area.Teammates.Add(npc);
                        _npcWorkArea[npc] = id;
                    }
                }
                _workAreas.Add(id, area);
                if (id >= _nextWorkAreaId) _nextWorkAreaId = id + 1;
            }
        }
    }
}
