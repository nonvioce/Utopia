using System;
using System.Collections.Generic;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using DomainEntity = SimCore.Domain.EntityCore;
using DomainWorld = SimCore.Domain.WorldCore;
using System.Text.Json.Nodes;
using SimCore.Save;

namespace SimCore.Domain.ItemCore
{
    /// <summary>
    /// 物品查询接口(04 §4.8):库存/装备/知识的只读视图,域模块经 SimContext 注入。
    /// 写操作一律走 0x160 事件(唯一写入口),本接口只读。
    /// </summary>
    public interface IItemQuery
    {
        /// <summary>持有数量。</summary>
        int Count(EntityId owner, ushort itemId);

        /// <summary>按品质统计数量(种田 v2 出售门控)。</summary>
        int CountQuality(EntityId owner, ushort itemId, byte quality);

        /// <summary>工具/水壶剩余耐久(多件取最大值;0 = 无/空)。</summary>
        int DurabilityOf(EntityId owner, ushort itemId);

        /// <summary>
        /// 拷贝库存栈条目(表现层背包/快捷栏只读视图;按 slot 升序)。
        /// 返回条目总数(可能大于 buffer 长度,超出部分未拷贝)。
        /// </summary>
        int CopyInventory(EntityId owner, Span<ItemStackView> buffer);

        /// <summary>是否持有 ≥1 件(0x130 消耗校验等)。</summary>
        bool HasItem(EntityId owner, ushort itemId);

        /// <summary>容量校验(第一版:不设槽上限,恒 true;堆叠上限在转移时校验)。</summary>
        bool HasCapacity(EntityId owner, ushort itemId, int qty);

        /// <summary>地面掉落物数量(M4;表现层/测试统计用)。</summary>
        int GroundItemCount { get; }

        /// <summary>取装备槽物品(0 = 空)。</summary>
        ushort GetEquipped(EntityId owner, byte slot);

        /// <summary>是否已解锁知识。</summary>
        bool HasKnowledge(EntityId owner, ushort knowledgeId);

        /// <summary>持有的最高工具等级(采集工具需求校验;0 = 徒手)。</summary>
        byte MaxToolTier(EntityId owner);

        /// <summary>持有的最高等级工具物品句柄(采集耐久消耗用;0 = 无)。</summary>
        ushort BestToolItem(EntityId owner);

        /// <summary>按工具类型/最低等级挑最优工具(0 = 无匹配;M5 斧/镐/铲)。</summary>
        ushort BestToolFor(EntityId owner, byte toolType, byte minTier);

        /// <summary>S3:背包里是否有满足类型/等级的工具(队友接采集目标前的检查)。</summary>
        bool HasMatchingTool(EntityId owner, byte toolType, byte minTier);

        /// <summary>S3:工作区投放点内是否有满足类型/等级的工具(只查不领)。</summary>
        bool DropoffHasMatchingTool(EntityId owner, byte toolType, byte minTier);

        /// <summary>
        /// S3:从所属工作区投放点领用一件满足类型/等级的工具(所有权转移到背包,可逆:
        /// 解绑/拆区时由 ItemCore 的借出校验统一归还)。
        /// 返回 false = 无投放点/无匹配工具/背包满,调用方不得接该采集目标。
        /// </summary>
        bool TryBorrowToolFromDropoff(EntityId owner, byte toolType, byte minTier, out ushort itemId);

        /// <summary>消耗 1 件物品(内部走 0x160;成功返回 true)。</summary>
        bool ConsumeOne(EntityId owner, ushort itemId, byte reason);

        /// <summary>查找持有者携带的可放置出指定方块 ID 的物品(建造材料校验;0 = 未携带)。</summary>
        ushort FindPlaceableForBlock(EntityId owner, ushort blockId);

        /// <summary>该实体装备提供的保暖值之和(℃;M1 生存温度)。</summary>
        int WarmthOf(EntityId owner);

        /// <summary>
        /// 查看下一个将被消耗的种子堆的基因组(M4 每粒种子基因;无 = null)。
        /// 消耗语义与 <see cref="ConsumeOne"/> 一致:从最高 slot 的同物品堆末件扣除。
        /// </summary>
        byte[]? PeekSeedGenome(EntityId owner, ushort seedItemId);

        /// <summary>按 slot 取该堆基因组(M4;无 = null)。</summary>
        byte[]? GetStackGenome(EntityId owner, int slot);

        /// <summary>按用途标签查找持有物品(返回最小句柄;0 = 无)。</summary>
        ushort FindItemWithTag(EntityId owner, ItemTags tag);

        /// <summary>交换/移动两个库存槽位(表现层整理快捷栏;不改变物品数量)。</summary>
        bool SwapSlots(EntityId owner, int slotA, int slotB);

        /// <summary>
        /// 表现层拿起槽位物品(拖拽):qty &lt;= 0 取整堆,否则取 min(qty,count)。
        /// 返回 JSON({item,count,dur?,genome?});空对象 = 该槽无物品。
        /// </summary>
        string TakeSlotJson(EntityId owner, int slot, int qty);

        /// <summary>
        /// 表现层放下手中物品:空槽放入;同物品合并到堆叠上限;不同物品整堆交换。
        /// qty &lt;= 0 放整堆,否则只放 qty 件(部分放置遇到不同物品时不交换)。
        /// 返回剩余手中 JSON(空对象 = 已全部放下)。
        /// </summary>
        string PlaceSlotJson(EntityId owner, int slot, string stackJson, int qty);

        /// <summary>Shift+点击快捷移动:快捷栏↔背包,先并入同物品堆再找空槽。</summary>
        bool QuickMoveSlot(EntityId owner, int slot);

        /// <summary>把手中物品放回任意可合并堆/空槽(绝不交换);返回剩余 JSON。</summary>
        string ReturnStackJson(EntityId owner, string stackJson);

        /// <summary>丢弃手中物品到脚下(Minecraft 点击背包外);返回是否成功。</summary>
        bool DropStackJson(EntityId owner, string stackJson);

        /// <summary>B4-e:该格仓廪内的物品总件数(未登记/空仓 = 0;只读,不改容器)。</summary>
        int StorageItemCount(Cell cell);
    }

    /// <summary>库存栈条目只读视图(C2 表现层查询;不入模拟状态)。</summary>
    public readonly struct ItemStackView
    {
        /// <summary>物品句柄。</summary>
        public readonly ushort ItemId;
        /// <summary>堆叠数量。</summary>
        public readonly int Count;
        /// <summary>背包槽位(0 起,首配空槽)。</summary>
        public readonly int Slot;
        /// <summary>剩余耐久(0 = 无耐久)。</summary>
        public readonly int Durability;
        /// <summary>种子基因组哈希(M4;0 = 无/非种子)。实际字节用 <see cref="IItemQuery.GetStackGenome"/>。</summary>
        public readonly ulong GenomeHash;
        /// <summary>品质(0 凡 / 1 良 / 2 上 / 3 极;种田 v2)。</summary>
        public readonly byte Quality;

        public ItemStackView(ushort itemId, int count, int slot, int durability = 0, ulong genomeHash = 0,
            byte quality = 0)
        {
            ItemId = itemId;
            Count = count;
            Slot = slot;
            Durability = durability;
            GenomeHash = genomeHash;
            Quality = quality;
        }
    }

    /// <summary>
    /// ItemCore(04 §4.8):物品四分类(互斥主类+用途标签,v0.3)/库存/装备/合成/知识解锁;
    /// 一切物品移动的唯一入口。
    ///
    /// <para><b>存储型所有者</b>(02 §2.8):无独立 6.1 槽位——0x160/0x161/0x162/0x163 在发布点
    /// 同步结算;合成工时由 TimerSystem 语义的到期扫描在 0x001 TickEnd 完成
    /// (taskId 升序 → 内部 0x160 产出 → 0x169)。</para>
    ///
    /// <para><b>库存模型</b>(第一版):每持有者一组栈条目 {itemId, count, slot},slot 按
    /// 首配空槽分配(确定性);堆叠按 stack_size 拆分;槽数上限 = 96(第一版常量)。</para>
    ///
    /// <para><b>知识</b>(03 §3.11):KnowledgeBitset 按持有者存储;0x163 是授予唯一入口
    /// (四途径 + v0.3 fusion 第五途径);0x16A 是解锁事实。</para>
    /// </summary>
    public sealed partial class ItemCore : IItemQuery, ISaveSource
    {
        /// <summary>第一版背包槽数上限。</summary>
        public const int MaxSlots = 96;
        /// <summary>快捷栏槽位数(0..8;与 GDScript HOTBAR_SLOTS 一致)。</summary>
        public const int HotbarSlots = 9;

        // ==================== 依赖 ====================

        private readonly IWorld _world;
        private readonly IEventBus _bus;
        private readonly TickArena _arena;
        private readonly IContent _content;
        private readonly DomainEntity.IEntityQuery _entityQuery;
        private readonly DomainWorld.IWorldQuery _worldQuery;
        /// <summary>S2 投放点只读查询(由组合根注入;null = 未接入,投递一律退回背包)。</summary>
        private readonly DomainWorld.IWorkAreaQuery? _workAreaQuery;

        /// <summary>地面掉落实体 archetype / 玩家实体 / 扫描缓冲(M4)。</summary>
        private ArchetypeId _groundArchetype;
        private bool _groundReady;
        private EntityId _player;
        private EntityId[] _groundScan = Array.Empty<EntityId>();

        /// <summary>丢弃/掉落保护期:1 秒(30 tick)内不可被原地拾取。</summary>
        private const int GroundPickupDelayTicks = 30;

        /// <summary>库存:持有者 → 栈条目列表(按 slot 升序维持)。</summary>
        private readonly Dictionary<EntityId, List<StackEntry>> _inventories = new Dictionary<EntityId, List<StackEntry>>();

        /// <summary>装备槽:持有者 → (槽位 → 物品句柄)。</summary>
        private readonly Dictionary<EntityId, Dictionary<byte, ushort>> _equipped =
            new Dictionary<EntityId, Dictionary<byte, ushort>>();

        /// <summary>知识位集:持有者 → KnowledgeBitset。</summary>
        private readonly Dictionary<EntityId, KnowledgeBitset> _knowledge = new Dictionary<EntityId, KnowledgeBitset>();

        /// <summary>合成任务(到期 tick 升序扫描)。</summary>
        private readonly List<CraftJob> _craftJobs = new List<CraftJob>();

        /// <summary>
        /// 待广播的转移事实(M1):0x168 在深链(如 0x109→0x12A→0x160)中发布会被
        /// EventBus 深度守卫丢弃,因此统一排队到 tick 安全点(深度 0)冲刷。
        /// </summary>
        private readonly List<PendingTransfer> _pendingTransfers = new List<PendingTransfer>(8);

        private readonly struct PendingTransfer
        {
            public readonly TransferInfoPayload Info;
            public readonly EntityId Source;
            public PendingTransfer(in TransferInfoPayload info, EntityId source)
            {
                Info = info;
                Source = source;
            }
        }

        private ulong _tick;

        private struct StackEntry
        {
            public ushort ItemId;
            public int Count;
            public int Slot;
            /// <summary>剩余耐久(0 = 该物品无耐久;M4 装备/工具实例)。</summary>
            public int Durability;
            /// <summary>种子基因组(M4 每粒种子基因;null = 无/非种子)。</summary>
            public byte[]? Genome;
            /// <summary>品质(0 凡 / 1 良 / 2 上 / 3 极;种田 v2)。</summary>
            public byte Quality;
        }

        private sealed class CraftJob
        {
            public EntityId Owner;
            public ushort RecipeRef;
            public int Count;
            public ulong DueTick;
        }

        public ItemCore(IWorld world, IEventBus bus, TickArena arena, IContent content,
            DomainEntity.IEntityQuery entityQuery, DomainWorld.IWorldQuery worldQuery,
            DomainWorld.IWorkAreaQuery? workAreaQuery = null)
        {
            _world = world;
            _bus = bus;
            _arena = arena;
            _content = content;
            _entityQuery = entityQuery;
            _worldQuery = worldQuery;
            _workAreaQuery = workAreaQuery;
        }

        /// <summary>执行者周围 radius 格内是否存在指定工作站方块(确定性扫描,无随机)。</summary>
        private bool NearStationBlock(EntityId actor, ushort block, int radius)
        {
            if (block == 0) return true;
            if (!_world.Has<CompPosition>(actor)) return false;
            ref CompPosition pos = ref _world.Get<CompPosition>(actor);
            for (int dy = -radius; dy <= radius; dy++)
                for (int dx = -radius; dx <= radius; dx++)
                    if (_worldQuery.GetBlock(new Cell(pos.Cell.X + dx, pos.Cell.Y + dy)) == block)
                        return true;
            return false;
        }

        /// <summary>每 tick 起始由 SimEngine 调用(时钟口径;同时清空 S2 投递提示限频表)。</summary>
        public void BeginTick(ulong tick)
        {
            if (tick != _tick) _storageFullTick.Clear();
            _tick = tick;
        }

        /// <summary>注入地面掉落实体 archetype(SimEngine 装配后调用)。</summary>
        public void SetGroundItemArchetype(ArchetypeId archetype)
        {
            _groundArchetype = archetype;
            _groundReady = true;
        }

        /// <summary>设置玩家实体(地面物品自动拾取归属)。</summary>
        public void SetPlayer(EntityId player) => _player = player;

        /// <summary>当前地面掉落物实体数(测试/表现层统计用)。</summary>
        public int GroundItemCount => _groundReady ? _world.Count<CompPosition, CompGroundItem>() : 0;

        // ==================== 请求处理(装配期注册) ====================

        /// <summary>
        /// 0x160 TransferRequest:唯一写入口(掉落/交易/机器吞吐/拾取/奖励/消耗)。
        /// 源不足/目标堆叠超限 = 拒绝(丢弃 + 开发日志);提交后发 0x168。
        /// </summary>
        public void OnTransferRequest(in SimEvent ev)
        {
            var payload = _arena.GetRef<TransferPayload>(ev.Payload);
            if (payload.Qty <= 0 || !_content.TryGetItem(payload.ItemId, out ItemDto item))
            {
                SimLog.Warn($"0x160 拒绝:数量 {payload.Qty} 非法或物品 {payload.ItemId} 不存在");
                return;
            }

            // M4 每粒种子基因:显式载荷优先(收获产种);否则从被移除的种子堆继承。
            byte[]? genome = null;
            if (payload.GenomeHandle != 0)
            {
                ReadOnlySpan<byte> g = _arena.GetBytes(payload.GenomeHandle);
                if (g.Length > 0) genome = g.ToArray();
            }

            byte quality = payload.Quality;

            // 1. 源扣减(源 Invalid = 世界掉落源,凭空产出——调用方负责事实语义)
            var removedEntries = new List<StackEntry>();
            if (payload.FromInv.IsValid)
            {
                // 先确认扣减成功再卸装:扣减失败时不能留下"装备已卸、物品还在包里"的半状态。
                // 品质未显式指定(0)时从任意品质扣;扣到的堆品质决定实际转移品质。
                byte qualityFilter = payload.StrictQuality
                    ? payload.Quality
                    : (payload.Quality == 0 ? (byte)0xFF : payload.Quality);
                if (!TryRemove(payload.FromInv, payload.ItemId, payload.Qty, out byte[]? removedGenome,
                        removedEntries, qualityFilter))
                {
                    SimLog.Debug($"0x160 拒绝:{payload.FromInv} 物品 {payload.ItemId} 不足 {payload.Qty}");
                    return;
                }
                if (removedEntries.Count > 0) quality = removedEntries[0].Quality;
                // 装备中的物品被移动(丢弃/交易/消耗)→ 卸下并回滚属性修正(M1)
                UnequipIfEquipped(payload.FromInv, payload.ItemId);
                genome ??= removedGenome;
            }

            // 2. 目标入账(目标 Invalid = 消耗/丢弃)
            if (DeliverToTarget(payload, item, genome, quality, removedEntries, in ev)) return;

            var info = new TransferInfoPayload(payload.FromInv, payload.ToInv, payload.ItemId, payload.Qty,
                payload.Reason, quality);
            _pendingTransfers.Add(new PendingTransfer(in info, ev.Source));
        }

        /// <summary>
        /// 0x160 目标入账:采集投投放点 → 背包 → (满)落地或回滚源扣减;目标 Invalid 时处理玩家丢弃。
        /// 返回 true 表示请求已在此终结(调用方不再发 0x168)。
        /// </summary>
        private bool DeliverToTarget(in TransferPayload payload, ItemDto item, byte[]? genome, byte quality,
            List<StackEntry> removedEntries, in SimEvent ev)
        {
            if (payload.ToInv.IsValid)
            {
                // S2:采集产出先投工作区投放点(仓廪);投放点满/不存在时退回队友背包。
                if (payload.Reason == TransferReasons.Gather
                    && TryDepositToDropoff(payload.ToInv, payload.ItemId, payload.Qty, item.StackSize,
                        item.Durability, genome, quality))
                {
                    // 进仓廪不是实体库存转移,不发 0x168(与 S1 存取口径一致)。
                    return true;
                }
                if (!TryAdd(payload.ToInv, payload.ItemId, payload.Qty, item.StackSize, item.Durability,
                        genome, quality))
                {
                    SimLog.Debug($"0x160 拒绝:{payload.ToInv} 容量不足(物品 {payload.ItemId} ×{payload.Qty})");
                    if (payload.Reason == TransferReasons.Gather || payload.Reason == TransferReasons.Machine)
                    {
                        // 采集/机器取货背包满:产出落到目标格地面(04 §4.5),不销毁。
                        SpawnGroundItem(EntityCell(payload.ToInv), payload.ItemId, payload.Qty, genome,
                            quality: quality);
                        // S2:采集产出落地是玩家可见事实(同目标同 tick 限频;落地失败也发)。
                        if (payload.Reason == TransferReasons.Gather)
                            PublishStorageFull(payload.ToInv, EntityCell(payload.ToInv),
                                payload.ItemId, payload.Qty);
                        return true;
                    }
                    // 回滚源扣减(原子性):按被扣条目恢复耐久/基因组,而不是用模板值重建。
                    if (payload.FromInv.IsValid)
                        for (int i = 0; i < removedEntries.Count; i++)
                        {
                            StackEntry entry = removedEntries[i];
                            TryAdd(payload.FromInv, entry.ItemId, entry.Count, item.StackSize,
                                entry.Durability, entry.Genome, entry.Quality);
                        }
                    return true;
                }
                return false;
            }
            if (payload.Reason == TransferReasons.Drop)
            {
                // 玩家丢弃:生成地面掉落物(0x12B 链路的玩家侧入口),保留原耐久/品质。
                SpawnGroundItem(EntityCell(ev.Target), payload.ItemId, payload.Qty, genome,
                    durability: removedEntries.Count > 0 ? removedEntries[0].Durability : -1,
                    quality: quality);
            }
            return false;
        }

        /// <summary>
        /// 冲刷 0x168 转移事实(SimEngine 每 tick 在 TickEnd 之后、快照之前调用,深度 0)。
        /// 顺序 = 转移应用顺序(确定性);载荷为值结构,不依赖 TickArena。
        /// </summary>
        public void FlushPendingTransfers()
        {
            int processed = 0;
            while (_pendingTransfers.Count > 0)
            {
                PendingTransfer pending = _pendingTransfers[0];
                _pendingTransfers.RemoveAt(0);
                uint h = _arena.Alloc(pending.Info);
                _bus.Publish(SimEvent.Broadcast(EventIds.ItemTransferred, pending.Info.To, pending.Source,
                    Fp32.FromInt(pending.Info.Qty), h));
                if (++processed > 1024)
                {
                    SimLog.Warn("0x168 冲刷超过 1024 条,丢弃剩余(疑似转移-事件循环)");
                    _pendingTransfers.Clear();
                    break;
                }
            }
        }

        /// <summary>0x161 CraftRequest:知识检查 → 材料(内部 0x160)→ 工时任务 → 到期 0x169。</summary>
        public void OnCraftRequest(in SimEvent ev)
        {
            EntityId actor = ev.Target;
            if (!_entityQuery.IsAlive(actor)) return;

            var payload = _arena.GetRef<CraftPayload>(ev.Payload);
            if (!_content.TryGetRecipe(payload.RecipeRef, out RecipeDto recipe))
            {
                SimLog.Warn($"0x161 拒绝:配方句柄 {payload.RecipeRef} 不存在");
                return;
            }
            if (payload.Count <= 0) return;

            // 知识门槛(KnowledgeGate 四途径;融合途径已在 0x163 落地,这里只查位集)
            if (recipe.KnowledgeReq != 0)
            {
                if (!HasKnowledge(actor, recipe.KnowledgeReq))
                {
                    SimLog.Debug($"0x161 拒绝:{actor} 未解锁配方 {payload.RecipeRef} 所需知识 {recipe.KnowledgeReq}");
                    return;
                }
            }

            // 工作站(M1 锻造):携带工作站物品(锻造工具/工作台)才可合成
            if (recipe.StationItemId != 0 && Count(actor, recipe.StationItemId) == 0)
            {
                SimLog.Debug($"0x161 拒绝:{actor} 未携带工作站 {recipe.StationItemId}");
                return;
            }

            // 工作站方块(M8):必须站在工作台 2 格内才能合成进阶配方。
            if (recipe.StationBlockId != 0 && !NearStationBlock(actor, recipe.StationBlockId, 3))
            {
                SimLog.Debug($"0x161 拒绝:{actor} 附近没有工作站方块 {recipe.StationBlockId}");
                return;
            }

            // 材料齐备(内部 0x160 扣减;任一不足则整体拒绝——先检查后扣)
            // 技能:craft_cost_mult 为加法修正(1 = 正常),材料按倍率向上取整。
            Fp32 costMult = Fp32.Clamp(Fp32.One
                + _entityQuery.GetStat(actor, Components.StatKey.CraftCostMult),
                Fp32.FromRatio(1, 10), Fp32.FromInt(3));
            Span<int> need = stackalloc int[recipe.Inputs.Length];
            for (int i = 0; i < recipe.Inputs.Length; i++)
                need[i] = Math.Max(1, (Fp32.FromInt(recipe.Inputs[i].Count * payload.Count) * costMult).ToIntCeil());
            if (!MaterialsAvailable(actor, in recipe, need)) return;

            for (int i = 0; i < recipe.Inputs.Length; i++)
            {
                var transfer = new TransferPayload(actor, default, recipe.Inputs[i].ItemId,
                    need[i], TransferReasons.Craft);
                uint th = _arena.Alloc(transfer);
                _bus.Publish(SimEvent.Directed(EventIds.TransferRequest, actor, actor, Fp32.Zero, th));
            }

            // 工时任务(TickEnd 到期扫描产出;瞬发配方直接产出)
            if (recipe.TimeTicks <= 0)
            {
                ProduceCraft(actor, recipe, payload.Count);
            }
            else
            {
                _craftJobs.Add(new CraftJob
                {
                    Owner = actor,
                    RecipeRef = payload.RecipeRef,
                    Count = payload.Count,
                    DueTick = _tick + (ulong)recipe.TimeTicks,
                });
            }
        }

        /// <summary>合成材料齐备:同一 ItemId 出现在多条输入时按合计需求校验,避免逐条通过而合计不足。</summary>
        private bool MaterialsAvailable(EntityId actor, in RecipeDto recipe, ReadOnlySpan<int> need)
        {
            for (int i = 0; i < recipe.Inputs.Length; i++)
            {
                int aggregate = 0;
                for (int k = 0; k < recipe.Inputs.Length; k++)
                    if (recipe.Inputs[k].ItemId == recipe.Inputs[i].ItemId) aggregate += need[k];
                if (Count(actor, recipe.Inputs[i].ItemId) < aggregate)
                {
                    SimLog.Debug($"0x161 拒绝:{actor} 材料 {recipe.Inputs[i].ItemId} 不足(需 {aggregate})");
                    return false;
                }
            }
            return true;
        }

        /// <summary>0x162 EquipRequest:装备槽匹配 → 旧装备修正回滚(0x101)→ 新装备修正(0x101)→ 0x16B。</summary>
        public void OnEquipRequest(in SimEvent ev)
        {
            EntityId actor = ev.Target;
            if (!_entityQuery.IsAlive(actor)) return;

            var payload = _arena.GetRef<EquipPayload>(ev.Payload);
            if (payload.Slot is < 1 or > 3)
            {
                SimLog.Warn($"0x162 拒绝:槽位 {payload.Slot} 非法");
                return;
            }

            if (!_equipped.TryGetValue(actor, out Dictionary<byte, ushort>? slots))
            {
                slots = new Dictionary<byte, ushort>();
                _equipped.Add(actor, slots);
            }
            ushort old = slots.TryGetValue(payload.Slot, out ushort o) ? o : (ushort)0;

            if (payload.ItemRef == 0)
            {
                // 卸下
                if (old == 0) return;
                slots.Remove(payload.Slot);
                RemoveEquipMods(actor, old);
            }
            else
            {
                if (!_content.TryGetItem(payload.ItemRef, out ItemDto item) || item.EquipSlot != payload.Slot)
                {
                    SimLog.Debug($"0x162 拒绝:物品 {payload.ItemRef} 与槽位 {payload.Slot} 不匹配");
                    return;
                }
                if (item.MainCategory != ItemCategory.Equipment)
                {
                    SimLog.Debug($"0x162 拒绝:物品 {payload.ItemRef} 非装备类");
                    return;
                }
                if (item.KnowledgeReq != 0 && !HasKnowledge(actor, item.KnowledgeReq))
                {
                    SimLog.Debug($"0x162 拒绝:{actor} 未解锁装备所需知识");
                    return;
                }
                if (Count(actor, payload.ItemRef) < 1)
                {
                    SimLog.Debug($"0x162 拒绝:{actor} 无物品 {payload.ItemRef}");
                    return;
                }
                if (old != 0) RemoveEquipMods(actor, old);
                slots[payload.Slot] = payload.ItemRef;
                ApplyEquipMods(actor, payload.ItemRef);
            }

            var info = new EquipInfoPayload(payload.Slot, payload.ItemRef, old);
            uint h = _arena.Alloc(info);
            _bus.Publish(SimEvent.Broadcast(EventIds.Equipped, actor, ev.Source, Fp32.FromInt(payload.ItemRef), h));
        }

        /// <summary>
        /// 0x163 KnowledgeGrantRequest:知识存在且未解锁 → ApplyUnlock → 0x16A。
        /// source=book 时消耗携带该知识的书本(物品 knowledge_req == knowledgeId)。
        /// </summary>
        public void OnKnowledgeGrantRequest(in SimEvent ev)
        {
            EntityId actor = ev.Target;
            if (!_entityQuery.IsAlive(actor)) return;

            var payload = _arena.GetRef<KnowledgePayload>(ev.Payload);
            if (!_content.TryGetKnowledge(payload.KnowledgeId, out KnowledgeDto dto))
            {
                SimLog.Warn($"0x163 拒绝:知识句柄 {payload.KnowledgeId} 不存在");
                return;
            }

            if (!_knowledge.TryGetValue(actor, out KnowledgeBitset bits))
                bits = default;

            // 已解锁:直接忽略(不消耗书本;M1 修复)
            if (bits.IsSet(dto.Id - 1)) return;

            if (payload.Source == KnowledgeSources.Book)
            {
                // 书本来源:背包须有"解锁该知识"的书,消耗之(第一版:书的 knowledge_req == 该知识)
                if (!ConsumeBook(actor, payload.KnowledgeId))
                {
                    SimLog.Debug($"0x163 拒绝:{actor} 无对应书本");
                    return;
                }
            }

            if (!KnowledgeGate.ApplyUnlock(payload.KnowledgeId, ref bits, _content)) return; // 已解锁
            _knowledge[actor] = bits;

            var info = new KnowledgeInfoPayload(payload.KnowledgeId, payload.Source);
            uint h = _arena.Alloc(info);
            _bus.Publish(SimEvent.Broadcast(EventIds.KnowledgeUnlocked, actor, ev.Source, Fp32.FromInt(payload.KnowledgeId), h));
        }

        // ==================== TickEnd(0x001 订阅):合成工时到期 ====================

        /// <summary>合成任务到期扫描(taskId 升序 = 列表行序):产出 → 0x169。</summary>
        public void OnTickEnd(in SimEvent ev)
        {
            ValidateLoadedStorageAnchors(); // S1 读档仓廪:区块加载后校验锚点
            if (_pendingStorageDumps.Count > 0) FlushPendingStorageDumps(); // S1 拆除落地重试
            ValidateBorrowedTools(); // S3:解绑/拆区/死亡后归还领用工具

            for (int i = _craftJobs.Count - 1; i >= 0; i--)
            {
                CraftJob job = _craftJobs[i];
                if (job.DueTick > _tick) continue;
                _craftJobs.RemoveAt(i);
                if (!_entityQuery.IsAlive(job.Owner)) continue; // 死亡作废
                if (!_content.TryGetRecipe(job.RecipeRef, out RecipeDto recipe)) continue;
                ProduceCraft(job.Owner, recipe, job.Count);
            }
            UpdateGroundItems();
        }

        /// <summary>合成产出(0x160 入包 + 0x169)。</summary>
        private void ProduceCraft(EntityId actor, in RecipeDto recipe, int count)
        {
            int qty = recipe.Output.Count * count;
            var transfer = new TransferPayload(default, actor, recipe.Output.ItemId, qty, TransferReasons.Craft);
            uint th = _arena.Alloc(transfer);
            _bus.Publish(SimEvent.Directed(EventIds.TransferRequest, actor, actor, Fp32.Zero, th));

            var info = new CraftInfoPayload(recipe.Id, recipe.Output.ItemId, qty);
            uint h = _arena.Alloc(info);
            _bus.Publish(SimEvent.Broadcast(EventIds.Crafted, actor, actor, Fp32.FromInt(qty), h));
        }

        /// <summary>移动前卸下同物品的装备槽(M1;保持装备修正与库存一致)。</summary>
        private void UnequipIfEquipped(EntityId owner, ushort itemId)
        {
            if (!_equipped.TryGetValue(owner, out Dictionary<byte, ushort>? slots)) return;
            byte slot = 0;
            foreach (KeyValuePair<byte, ushort> kv in slots)
            {
                if (kv.Value != itemId) continue;
                slot = kv.Key;
                break;
            }
            if (slot == 0) return;
            slots.Remove(slot);
            RemoveEquipMods(owner, itemId);
            var info = new EquipInfoPayload(slot, 0, itemId);
            uint h = _arena.Alloc(info);
            _bus.Publish(SimEvent.Broadcast(EventIds.Equipped, owner, owner, Fp32.Zero, h));
        }

        /// <summary>消耗一本书(书的 knowledge_req == 目标知识;返回是否成功)。</summary>
        private bool ConsumeBook(EntityId actor, ushort knowledgeId)
        {
            if (!_inventories.TryGetValue(actor, out List<StackEntry>? stacks)) return false;
            for (int i = 0; i < stacks.Count; i++)
            {
                ushort itemId = stacks[i].ItemId;
                if (_content.TryGetItem(itemId, out ItemDto item) && item.KnowledgeReq == knowledgeId)
                {
                    var transfer = new TransferPayload(actor, default, itemId, 1, TransferReasons.Consume);
                    uint h = _arena.Alloc(transfer);
                    _bus.Publish(SimEvent.Directed(EventIds.TransferRequest, actor, actor, Fp32.Zero, h));
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 装备属性修正落地(stat_contrib → 0x101,SourceRef = 物品句柄,M1):
        /// EntityCore 按来源记账,卸下时可精确回滚(乘法不会因倒数舍入漂移)。
        /// </summary>
        private void ApplyEquipMods(EntityId actor, ushort itemId)
        {
            if (!_content.TryGetItem(itemId, out ItemDto item) || item.StatContrib.Length == 0) return;
            for (int i = 0; i < item.StatContrib.Length; i++)
            {
                StatModifier mod = item.StatContrib[i];
                var attr = new AttrChangePayload(mod.StatKey,
                    mod.Mode == StatMode.Add ? StatModes.Add : StatModes.Mult,
                    mod.Value, 0, itemId);
                uint h = _arena.Alloc(attr);
                _bus.Publish(SimEvent.Directed(EventIds.AttributeChangeRequest, actor, actor, Fp32.Zero, h));
            }
        }

        /// <summary>卸下装备属性修正回滚(0x101 mode=RemoveSource,M1)。</summary>
        private void RemoveEquipMods(EntityId actor, ushort itemId)
        {
            var attr = new AttrChangePayload(0, StatModes.RemoveSource, Fp32.Zero, 0, itemId);
            uint h = _arena.Alloc(attr);
            _bus.Publish(SimEvent.Directed(EventIds.AttributeChangeRequest, actor, actor, Fp32.Zero, h));
        }

        /// <summary>
        /// 0x119 订阅(M1 建造材料闭环):放置 = 消耗对应可放置物品;拆除玩家方块 = 返还物品。
        /// 自然地形/采集物(无对应物品)不处理;系统行为(actor=0)不消耗/不返还。
        /// </summary>
        public void OnBlockChanged(in SimEvent ev)
        {
            var diff = _arena.GetRef<DomainWorld.BlockDiffPayload>(ev.Payload);
            if (diff.OldId == diff.NewId) return;
            // S1 仓廪:放置建表 / 拆除内容物落地(系统行为同样处理)。
            OnStorageBlockChanged(diff.Cell, diff.OldId, diff.NewId);
            if (!diff.Actor.IsValid) return;

            // 放置消耗已由 WorldCore 在 0x110 校验后原子执行(M1);此处只处理拆除返还。
            // 返还按方块映射查物品表(不看当前持有)
            ushort removedItem = diff.OldId != 0 ? PlaceableItemForBlock(diff.OldId) : (ushort)0;
            if (removedItem != 0)
            {
                var grant = new TransferPayload(default, diff.Actor, removedItem, 1, TransferReasons.Reward);
                uint h = _arena.Alloc(grant);
                _bus.Publish(SimEvent.Directed(EventIds.TransferRequest, diff.Actor, diff.Actor, Fp32.Zero, h));
            }
        }

        // ==================== IItemQuery 实现 ====================

        public int Count(EntityId owner, ushort itemId)
        {
            if (!_inventories.TryGetValue(owner, out List<StackEntry>? stacks)) return 0;
            int total = 0;
            for (int i = 0; i < stacks.Count; i++)
                if (stacks[i].ItemId == itemId) total += stacks[i].Count;
            return total;
        }

        public int CountQuality(EntityId owner, ushort itemId, byte quality)
        {
            if (!_inventories.TryGetValue(owner, out List<StackEntry>? stacks)) return 0;
            int total = 0;
            for (int i = 0; i < stacks.Count; i++)
                if (stacks[i].ItemId == itemId && stacks[i].Quality == quality)
                    total += stacks[i].Count;
            return total;
        }

        public int DurabilityOf(EntityId owner, ushort itemId)
        {
            if (!_inventories.TryGetValue(owner, out List<StackEntry>? stacks)) return 0;
            int best = 0;
            for (int i = 0; i < stacks.Count; i++)
                if (stacks[i].ItemId == itemId && stacks[i].Durability > best)
                    best = stacks[i].Durability;
            return best;
        }

    }
}
