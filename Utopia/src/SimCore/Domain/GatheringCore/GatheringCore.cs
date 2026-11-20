using System;
using System.Collections.Generic;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using DomainEntity = SimCore.Domain.EntityCore;
using DomainItem = SimCore.Domain.ItemCore;
using DomainWorld = SimCore.Domain.WorldCore;
using System.Text.Json.Nodes;
using SimCore.Save;

namespace SimCore.Domain.GatheringCore
{
    /// <summary>
    /// 采集查询接口(04 §4.5,v0.3 新增域):采集物与再生状态的只读视图。
    /// </summary>
    public interface IGatherQuery
    {
        /// <summary>格是否为采集物(经地形 ID 反查采集物表)。</summary>
        bool IsGatherable(Cell c, out ushort gatherableId);

        /// <summary>再生到期 tick(0 = 未采或不可再生矿脉)。</summary>
        ulong RespawnTick(Cell c);

        /// <summary>多段收获剩余次数(非采集物 = 0;未开始采 = 数据表满次数)。</summary>
        int RemainingCharges(Cell c);
    }

    /// <summary>
    /// GatheringCore(04 §4.5,v0.3 新增,架构 ADR-0015 配套域):采集物再生计时与采集结算。
    ///
    /// <para><b>数据归属</b>(06 §6.2):采集物散布本身 = 区块地形(WorldCore 生成时按群系规则
    /// 写入地形 ID,Region 文件存差异);本域只持被采后的再生状态(gatherables 表内存镜像:
    /// 被采格 + respawn_tick + 采集物句柄)。</para>
    ///
    /// <para><b>双轨语义</b>(内容设计 7.1):可再生散布类定时再生(可种子化);
    /// 不可再生矿脉采完不复生(不入再生表),推动探索。</para>
    ///
    /// <para><b>顺位 3</b>(Survival 之后):再生计时到期扫描(respawn_tick 升序,每 tick 预算)→
    /// 校验格仍空且未被建造占用 → 0x110 恢复采集物地形 → 0x1C9。</para>
    /// </summary>
    public sealed class GatheringCore : IGatherQuery, ISaveSource
    {
        /// <summary>每 tick 再生扫描预算(条)。</summary>
        public const int RespawnBudgetPerTick = 16;

        /// <summary>采集动作距离上限(格,0x1C0 校验)。</summary>
        public const int GatherReach = 2;

        // ==================== 依赖 ====================

        private readonly IWorld _world;
        private readonly IEventBus _bus;
        private readonly TickArena _arena;
        private readonly IContent _content;
        private readonly DomainWorld.IWorldQuery _worldQuery;
        private readonly DomainEntity.IEntityQuery _entityQuery;
        private readonly DomainItem.IItemQuery _itemQuery;

        /// <summary>再生记录:格 → (采集物句柄, 到期 tick)。只查不迭代(按格索引)。</summary>
        private readonly Dictionary<Cell, (ushort GatherableId, ulong RespawnTick)> _respawns =
            new Dictionary<Cell, (ushort, ulong)>();

        /// <summary>多段收获剩余次数:格 → 剩余次数(只在节点未采完时存在)。</summary>
        private readonly Dictionary<Cell, byte> _charges = new Dictionary<Cell, byte>();

        /// <summary>再生时长倍率(难度;1 = 原时长)。</summary>
        private Fp32 _respawnMult = Fp32.One;

        /// <summary>设置再生时长倍率(难度注入;1 = 不缩放)。</summary>
        public void SetRespawnMultiplier(Fp32 mult) => _respawnMult = mult;

        /// <summary>再生到期扫描游标(轮转扫描,防每 tick 全表)。</summary>
        private int _scanOffset;

        private ulong _tick;

        public GatheringCore(IWorld world, IEventBus bus, TickArena arena, IContent content,
            DomainWorld.IWorldQuery worldQuery, DomainEntity.IEntityQuery entityQuery, DomainItem.IItemQuery itemQuery)
        {
            _world = world;
            _bus = bus;
            _arena = arena;
            _content = content;
            _worldQuery = worldQuery;
            _entityQuery = entityQuery;
            _itemQuery = itemQuery;
        }

        /// <summary>每 tick 起始由 SimEngine 调用(时钟口径)。</summary>
        public void BeginTick(ulong tick) => _tick = tick;

        // ==================== 请求处理(0x1C0,装配期注册) ====================

        /// <summary>
        /// 0x1C0 GatherRequest:校验(存活/加载/可达/工具等级/熟练度)→ LootTable 抽取
        /// (luck=StatKey.Luck)→ 0x160 入包(容量满由 ItemCore 落到地面,M4)→ 0x110 地形置空 →
        /// 可再生类写再生计时 → 0x1C8;矿脉不复生。
        /// </summary>
        public void OnGatherRequest(in SimEvent ev)
        {
            EntityId actor = ev.Target;
            if (!_entityQuery.IsAlive(actor)) return;

            var payload = _arena.GetRef<GatherPayload>(ev.Payload);

            // 1-2. 校验:格已加载且为采集物 + 可达
            if (!ValidateGatherTarget(actor, in payload, out ushort gatherableId, out GatherableDto gatherable,
                    out byte reason))
            {
                PublishWorkFailed(actor, payload.Cell, reason);
                return;
            }

            // 3. 工具等级/类型
            if (!TryResolveTool(actor, in payload, in gatherable, out ushort toolRef, out reason))
            {
                SimLog.Debug($"0x1C0 拒绝:{actor} 工具不满足采集物 {gatherableId}(原因 {reason})");
                PublishWorkFailed(actor, payload.Cell, reason);
                return;
            }

            // 4. 采集熟练度门槛(熟练度视图经 IEntityQuery;第一版 EntityCore 0x105 后提供)
            int proficiency = _entityQuery.Proficiency(actor, ProficiencyKey);
            if (proficiency < gatherable.ProficiencyReq)
            {
                SimLog.Debug($"0x1C0 拒绝:{actor} 采集熟练度不足({proficiency} < {gatherable.ProficiencyReq})");
                PublishWorkFailed(actor, payload.Cell, WorkFailureReasons.Proficiency);
                return;
            }

            // 5. 产出抽取(LootTable;luck = 采集者幸运属性,v0.3)
            if (!_content.TryGetLootTable(gatherable.LootTableId, out LootTableDto table))
            {
                SimLog.Warn($"0x1C0 拒绝:采集物 {gatherableId} 掉落表不存在");
                return;
            }
            ref RngStream gatherRng = ref _entityQuery.RngOf(actor, RngSalts.GatherLoot);
            Fp32 luck = _entityQuery.GetStat(actor, Components.StatKey.Luck);
            Fp32 dropRate = _entityQuery.GetStat(actor, Components.StatKey.DropRate)
                + Fp32.Max(_entityQuery.GetStat(actor, Components.StatKey.GatherDropMult), Fp32.Zero);
            Span<LootEntryResult> results = stackalloc LootEntryResult[8];
            int n = LootTable.Roll(ref gatherRng, luck, dropRate, in table, _content, results);

            // 6. 产出入包(0x160 唯一写入口;容量满由 ItemCore 落到地面)
            for (int i = 0; i < n; i++)
            {
                var transfer = new DomainItem.TransferPayload(default, actor, results[i].ItemId,
                    results[i].Count, DomainItem.TransferReasons.Gather);
                uint th = _arena.Alloc(transfer);
                _bus.Publish(SimEvent.Directed(EventIds.TransferRequest, actor, actor, Fp32.Zero, th));
            }

            // 6b. 工具耐久:每次成功采集消耗最高等级工具 1 点(M4)
            ushort tool = toolRef;
            if (tool != 0 && _content.TryGetItem(tool, out ItemDto wearDto) && wearDto.Durability > 0)
            {
                var wear = new DurabilityWearPayload(tool, 1);
                uint wh = _arena.Alloc(wear);
                _bus.Publish(SimEvent.Directed(EventIds.DurabilityWearRequest, actor, actor, Fp32.Zero, wh));
            }

            // 7. 多段收获:未耗尽时保留节点,耗尽才置空并进入再生计时。
            ConsumeHarvestCharge(payload.Cell, gatherableId, in gatherable, actor);

            // 8. 采集熟练度(0x105;proficiencyStatKey = 采集技能句柄,EntityCore 聚合方向进度)
            int totalQty = 0;
            for (int i = 0; i < n; i++) totalQty += results[i].Count;
            var exp = new DomainEntity.ExpGrantPayload(0, ProficiencyKey);
            uint eh = _arena.Alloc(exp);
            _bus.Publish(SimEvent.Directed(EventIds.ExpGrantRequest, actor, actor, Fp32.FromInt(Math.Max(1, totalQty)), eh));

            // 9. 0x1C8 事实(Quest 采集目标订阅;载荷在 Infra,跨域可用)
            ushort firstItem = n > 0 ? results[0].ItemId : (ushort)0;
            var result = new GatherResultPayload(payload.Cell, gatherableId, firstItem, totalQty, actor);
            uint rh = _arena.Alloc(result);
            _bus.Publish(SimEvent.Broadcast(EventIds.Gathered, actor, actor, Fp32.FromInt(totalQty), rh));
        }

        /// <summary>原 OnGatherRequest 第 1-2 步:格已加载且为采集物 + 可达(距离/直线视线)校验。</summary>
        private bool ValidateGatherTarget(EntityId actor, in GatherPayload payload,
            out ushort gatherableId, out GatherableDto gatherable, out byte reason)
        {
            reason = 0;
            // 1. 校验:格已加载且为采集物(地图/竞态原因,非玩家可操作失败,不发 0x19A)
            if (!_worldQuery.IsCellLoaded(payload.Cell))
            {
                SimLog.Debug($"0x1C0 拒绝:格 {payload.Cell} 区块未加载");
                gatherableId = 0;
                gatherable = default;
                return false;
            }
            gatherableId = _content.GatherableOfTerrain(_worldQuery.GetBlock(payload.Cell));
            if (gatherableId == 0 || !_content.TryGetGatherable(gatherableId, out gatherable))
            {
                SimLog.Debug($"0x1C0 拒绝:格 {payload.Cell} 非采集物");
                gatherable = default;
                return false;
            }

            // 2. 可达(距离 + 直线视线)
            Cell actorCell = _world.Get<Components.CompPosition>(actor).Cell;
            if (GridMath.Chebyshev(actorCell, payload.Cell) > GatherReach)
            {
                SimLog.Debug($"0x1C0 拒绝:格 {payload.Cell} 超出采集距离 {GatherReach}");
                reason = WorkFailureReasons.OutOfReach;
                return false;
            }
            return true;
        }

        /// <summary>队友采集失败发 0x19A(玩家可见);玩家自身操作不提示(UI 已有回执)。</summary>
        private void PublishWorkFailed(EntityId actor, Cell cell, byte reason)
        {
            if (reason == 0) return;
            if (!_world.Has<Components.CompNpc>(actor)) return;
            if (_world.Get<Components.CompNpc>(actor).Role == Components.NpcRoles.None) return;
            var payload = new WorkFailedPayload(actor, cell, WorkTaskKinds.Gather, reason);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Broadcast(EventIds.WorkFailed, actor, actor, Fp32.FromInt(reason), h));
        }

        /// <summary>
        /// 原 OnGatherRequest 第 3 步:工具等级/类型校验,返回最终生效的工具句柄。
        /// 玩家命令使用所选工具(0 = 徒手),AI/旧命令用 AutoTool 哨兵自动选最优。
        /// </summary>
        private bool TryResolveTool(EntityId actor, in GatherPayload payload, in GatherableDto gatherable,
            out ushort toolRef, out byte reason)
        {
            reason = 0;
            toolRef = payload.ToolRef;
            byte heldTier;
            byte heldType = ToolKind.None;
            if (toolRef == GatherPayload.AutoTool)
            {
                if (gatherable.ToolType != ToolKind.None)
                {
                    toolRef = _itemQuery.BestToolFor(actor, gatherable.ToolType, gatherable.ToolTier);
                    if (toolRef != 0 && _content.TryGetItem(toolRef, out ItemDto autoDto))
                    {
                        heldTier = autoDto.ToolTier;
                        heldType = autoDto.ToolType;
                    }
                    else
                    {
                        heldTier = 0;
                    }
                }
                else
                {
                    heldTier = _itemQuery.MaxToolTier(actor);
                    toolRef = _itemQuery.BestToolItem(actor);
                    if (toolRef != 0 && _content.TryGetItem(toolRef, out ItemDto autoDto))
                        heldType = autoDto.ToolType;
                }
            }
            else if (toolRef != 0)
            {
                if (!_content.TryGetItem(toolRef, out ItemDto toolDto)
                    || toolDto.MainCategory != ItemCategory.Tool
                    || !_itemQuery.HasItem(actor, toolRef))
                {
                    SimLog.Debug($"0x1C0 拒绝:{actor} 所选工具 {toolRef} 不在背包/不是工具");
                    reason = WorkFailureReasons.NoTool;
                    return false;
                }
                heldTier = toolDto.ToolTier;
                heldType = toolDto.ToolType;
            }
            else
            {
                heldTier = 0; // 徒手仅可采 ToolTier=0
            }
            if (heldTier < gatherable.ToolTier)
            {
                SimLog.Debug($"0x1C0 拒绝:{actor} 工具等级不足({heldTier} < {gatherable.ToolTier})");
                reason = toolRef == 0 ? WorkFailureReasons.NoTool : WorkFailureReasons.ToolTier;
                return false;
            }
            // 矿脉/石类(T1+)要求正确工具类型;树/草类类型只影响挖掘速度。
            if (gatherable.ToolTier > 0 && gatherable.ToolType != ToolKind.None
                && heldType != gatherable.ToolType)
            {
                SimLog.Debug($"0x1C0 拒绝:{actor} 工具类型不符(需要 {gatherable.ToolType})");
                reason = WorkFailureReasons.ToolType;
                return false;
            }
            return true;
        }

        /// <summary>扣除一次多段收获;耗尽时置空地形并按难度倍率登记再生。</summary>
        private void ConsumeHarvestCharge(Cell cell, ushort gatherableId, in GatherableDto gatherable,
            EntityId actor)
        {
            int remaining = _charges.TryGetValue(cell, out byte left) ? left : gatherable.HarvestCharges;
            if (remaining > 1)
            {
                _charges[cell] = (byte)(remaining - 1);
                return;
            }

            _charges.Remove(cell);
            var blockChange = new DomainWorld.BlockChangePayload(cell, DomainWorld.BlockIds.Air,
                DomainWorld.BlockActions.Remove, actor);
            uint bh = _arena.Alloc(blockChange);
            _bus.Publish(SimEvent.Directed(EventIds.BlockChangeRequest, default, actor, Fp32.Zero, bh));

            if (gatherable.Category != GatherableCategory.Renewable || gatherable.RespawnTicks <= 0) return;
            int ticks = gatherable.RespawnTicks;
            if (_respawnMult.Raw != Fp32.OneRaw)
            {
                long scaled = ((long)ticks * _respawnMult.Raw) >> Fp32.FractionBits;
                ticks = (int)Math.Clamp(scaled, 1, int.MaxValue);
            }
            _respawns[cell] = (gatherableId, _tick + (ulong)ticks);
        }

        // ==================== tick 逻辑(顺位 3,02 §2.8) ====================

        /// <summary>再生计时到期扫描:轮转游标,每 tick 预算 N 条;恢复地形 → 0x1C9。</summary>
        public void Tick()
        {
            int budget = RespawnBudgetPerTick;
            int checkedCount = 0;
            // 轮转扫描:从游标起遍历(字典遍历顺序不稳定——改用快照数组,确定性)
            if (_respawns.Count == 0) return;
            Cell[] cells = new Cell[_respawns.Count];
            _respawns.Keys.CopyTo(cells, 0); // 复制键(顺序 = 插入序,确定性由插入序列保证)
            int start = _scanOffset % cells.Length;

            for (int i = 0; i < cells.Length && budget > 0; i++)
            {
                checkedCount++; // 游标推进按"已扫描条数",而不是仅再生成功条数
                int idx = (start + i) % cells.Length;
                Cell cell = cells[idx];
                (ushort GatherableId, ulong RespawnTick) record = _respawns[cell];
                if (record.RespawnTick > _tick) continue;

                // 校验:格仍为空且未被建造占用(0x110 会拒绝在覆盖格放置,这里校验地形为空)
                if (_worldQuery.GetBlock(cell) != DomainWorld.BlockIds.Air)
                {
                    _respawns.Remove(cell); // 被占用:再生作废(04 §4.5 订阅 0x119 语义)
                    continue;
                }

                // 恢复采集物地形(0x110 Place;action=Place,actor=default 世界行为)
                var blockChange = new DomainWorld.BlockChangePayload(cell, _content.TryGetGatherable(record.GatherableId, out GatherableDto dto)
                    ? dto.TerrainId : (ushort)0, DomainWorld.BlockActions.Place, default);
                uint bh = _arena.Alloc(blockChange);
                _bus.Publish(SimEvent.Directed(EventIds.BlockChangeRequest, default, default, Fp32.Zero, bh));

                _respawns.Remove(cell);
                _charges.Remove(cell);

                var payload = new GatherableRespawnPayload(cell, record.GatherableId);
                uint h = _arena.Alloc(payload);
                _bus.Publish(SimEvent.Broadcast(EventIds.GatherableRespawned, default, default, Fp32.FromInt(record.GatherableId), h));
                budget--;
            }
            _scanOffset = (start + checkedCount) % Math.Max(1, cells.Length);
        }

        /// <summary>0x119 订阅:建造占格使该格再生作废(04 §4.5)。</summary>
        public void OnBlockChanged(in SimEvent ev)
        {
            var diff = _arena.GetRef<DomainWorld.BlockDiffPayload>(ev.Payload);
            _respawns.Remove(diff.Cell);
            _charges.Remove(diff.Cell);
        }

        // ==================== IGatherQuery 实现 ====================

        public bool IsGatherable(Cell c, out ushort gatherableId)
        {
            gatherableId = _content.GatherableOfTerrain(_worldQuery.GetBlock(c));
            return gatherableId != 0;
        }

        public ulong RespawnTick(Cell c)
        {
            return _respawns.TryGetValue(c, out (ushort, ulong) record) ? record.Item2 : 0;
        }

        public int RemainingCharges(Cell c)
        {
            ushort gid = _content.GatherableOfTerrain(_worldQuery.GetBlock(c));
            if (gid == 0 || !_content.TryGetGatherable(gid, out GatherableDto dto)) return 0;
            return _charges.TryGetValue(c, out byte left) ? left : dto.HarvestCharges;
        }

        /// <summary>采集熟练度键(第一版:skills 表 skill:gathering 句柄;0 = 未配置则熟练度恒 0)。</summary>
        private ushort ProficiencyKey => _content.SkillIdOf("skill:gathering");

        // ==================== ISaveSource(06 §6.9:再生计时表) ====================

        /// <summary>写出:再生记录 {格 → (采集物句柄, 到期 tick)}(散布本身在 Region 差异,由 WorldCore 存档)。</summary>
        public void WriteSave(SaveWriter w)
        {
            JsonObject s = w.Section("gather");
            var arr = new JsonArray();
            foreach (KeyValuePair<Cell, (ushort GatherableId, ulong RespawnTick)> kv in _respawns)
            {
                arr.Add(new JsonObject
                {
                    ["x"] = kv.Key.X, ["y"] = kv.Key.Y,
                    ["gid"] = (int)kv.Value.GatherableId, ["tick"] = kv.Value.RespawnTick,
                });
            }
            s["respawns"] = arr;

            var charges = new JsonArray();
            foreach (KeyValuePair<Cell, byte> kv in _charges)
            {
                charges.Add(new JsonObject
                {
                    ["x"] = kv.Key.X, ["y"] = kv.Key.Y, ["left"] = (int)kv.Value,
                });
            }
            s["charges"] = charges;
        }

        /// <summary>读回:重建再生计时表(绝对 tick 语义,06 §6.3 设计要点)。</summary>
        public void LoadSave(SaveReader r)
        {
            _respawns.Clear();
            _charges.Clear();
            JsonObject? s = r.Section("gather");
            if (s?["respawns"] is JsonArray arr)
            {
                foreach (JsonNode? node in arr)
                {
                    if (node is not JsonObject e) continue;
                    _respawns[new Cell(e["x"]!.GetValue<int>(), e["y"]!.GetValue<int>())]
                        = ((ushort)e["gid"]!.GetValue<int>(), e["tick"]!.GetValue<ulong>());
                }
            }
            if (s?["charges"] is JsonArray charges)
            {
                foreach (JsonNode? node in charges)
                {
                    if (node is not JsonObject e) continue;
                    _charges[new Cell(e["x"]!.GetValue<int>(), e["y"]!.GetValue<int>())]
                        = (byte)Math.Clamp(e["left"]!.GetValue<int>(), 1, 9);
                }
            }
        }
    }
}
