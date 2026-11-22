using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Save;
using DomainWorld = SimCore.Domain.WorldCore;

namespace SimCore.Domain.ItemCore
{
    /// <summary>
    /// 仓廪(S1):挂在方块上的固定槽位存储容器。
    ///
    /// <para><b>模型</b>:容器数据以格为键挂在 ItemCore 内(不新建实体),每个容器一组
    /// <c>StackEntry</c>,与背包共用入账/扣减规则,因此耐久、品质、种子基因组等栈属性
    /// 原样保留。容量 v0 固定 <see cref="StorageSlotCapacity"/> 格,不做升级。</para>
    ///
    /// <para><b>生命周期</b>:方块 0x119 放置为仓廪时建表;拆除时内容物逐堆落地
    /// (保留耐久/品质/基因),落地失败不吞物品——转入待落地队列逐 tick 重试并发
    /// 0x1F0 可见提示。</para>
    ///
    /// <para><b>交互</b>:右键仓廪把当前选中背包格整堆存入;Shift+右键取回容器内
    /// 最小槽位的一堆。失败理由写入 <see cref="LastStorageError"/>(别名
    /// <see cref="LastError"/>),不静默丢物品。</para>
    ///
    /// <para><b>持久化</b>:随 items 分节保存为 <c>storages</c>(格 + 栈列表);
    /// 旧档缺该字段按空处理。</para>
    /// </summary>
    public sealed partial class ItemCore
    {
        /// <summary>仓廪槽位上限(v0 固定常量,不随内容升级)。</summary>
        public const int StorageSlotCapacity = 12;

        /// <summary>待落地队列中的一堆(容器已拆,物品暂存待重试)。</summary>
        private sealed class PendingStorageDump
        {
            public Cell Cell;
            public bool Reported;
            public readonly List<StackEntry> Stacks = new List<StackEntry>(8);
        }

        /// <summary>仓廪:格 → 栈列表(slot 升序)。</summary>
        private readonly Dictionary<Cell, List<StackEntry>> _storages = new Dictionary<Cell, List<StackEntry>>();

        /// <summary>拆除后尚未落地的物品(逐 tick 重试,不吞物品)。</summary>
        private readonly List<PendingStorageDump> _pendingStorageDumps = new List<PendingStorageDump>();

        /// <summary>读档恢复、待区块加载后校验锚点的仓廪格(按存档顺序,确定性)。</summary>
        private readonly List<Cell> _unvalidatedStorageAnchors = new List<Cell>();

        /// <summary>最近一次仓廪交互的可读失败理由(成功时为空)。</summary>
        public string LastStorageError { get; private set; } = string.Empty;

        /// <summary>仓廪交互失败理由别名(验收口径要求的 <c>LastError</c>)。</summary>
        public string LastError => LastStorageError;

        /// <summary>当前有内容的仓廪数(测试/统计用)。</summary>
        public int StorageCount => _storages.Count;

        /// <summary>v0 每座仓廪的槽位上限。</summary>
        public int StorageCapacity => StorageSlotCapacity;

        /// <summary>该格是否登记为仓廪容器。</summary>
        public bool HasStorageAt(Cell cell) => _storages.ContainsKey(cell);

        /// <summary>仓廪已用槽位数(未登记返回 0)。</summary>
        public int StorageSlotUsed(Cell cell)
            => _storages.TryGetValue(cell, out List<StackEntry>? stacks) ? stacks.Count : 0;

        /// <summary>
        /// B4-e 侦测器只读查询:仓廪内物品总件数(所有堆的数量之和;未登记 = 0)。
        /// 不触碰容器内容,也不触发任何事件。
        /// </summary>
        public int StorageItemCount(Cell cell)
        {
            if (!_storages.TryGetValue(cell, out List<StackEntry>? stacks)) return 0;
            int total = 0;
            for (int i = 0; i < stacks.Count; i++) total += stacks[i].Count;
            return total;
        }

        /// <summary>复制仓廪内容到缓冲区(slot 升序;返回总栈数)。</summary>
        public int CopyStorageInventory(Cell cell, Span<ItemStackView> buffer)
        {
            if (!_storages.TryGetValue(cell, out List<StackEntry>? stacks)) return 0;
            int n = Math.Min(stacks.Count, buffer.Length);
            for (int i = 0; i < n; i++)
                buffer[i] = new ItemStackView(stacks[i].ItemId, stacks[i].Count, stacks[i].Slot,
                    stacks[i].Durability, GenomeHashOf(stacks[i].Genome), stacks[i].Quality);
            return stacks.Count;
        }

        // ==================== 交互:存入 / 取出 ====================

        /// <summary>
        /// 把背包 <paramref name="slot"/> 的整堆物品存入 <paramref name="cell"/> 的仓廪。
        /// 仓廪满/格为空/不是仓廪 = 拒绝并写 <see cref="LastStorageError"/>;物品不动。
        /// </summary>
        public bool TryStoreFromSlot(EntityId player, Cell cell, int slot)
        {
            LastStorageError = string.Empty;
            if (!TryGetOrCreateStorage(cell, out List<StackEntry>? container) || container == null)
            {
                LastStorageError = "这里没有仓廪";
                return false;
            }
            if (!_inventories.TryGetValue(player, out List<StackEntry>? stacks))
            {
                LastStorageError = "背包是空的";
                return false;
            }
            int index = IndexOfSlot(stacks, slot);
            if (index < 0)
            {
                LastStorageError = "选中的背包格没有物品";
                return false;
            }
            StackEntry stack = stacks[index];
            if (!_content.TryGetItem(stack.ItemId, out ItemDto def))
            {
                LastStorageError = $"物品 {stack.ItemId} 定义缺失";
                return false;
            }
            List<StackEntry>? merged = AddToStacks(container, stack.ItemId, stack.Count, def.StackSize,
                stack.Durability, stack.Genome, stack.Quality, StorageSlotCapacity);
            if (merged == null)
            {
                LastStorageError = $"仓廪已满(上限 {StorageSlotCapacity} 格),物品未存入";
                return false;
            }
            stacks.RemoveAt(index);
            if (stacks.Count == 0) _inventories.Remove(player);
            _storages[cell] = merged;
            return true;
        }

        /// <summary>
        /// 从 <paramref name="cell"/> 的仓廪取回最小槽位的一堆到玩家背包。
        /// 背包满/仓廪空 = 拒绝并写 <see cref="LastStorageError"/>。
        /// </summary>
        public bool TryTakeToPlayer(EntityId player, Cell cell, out ushort itemId, out int count)
        {
            itemId = 0;
            count = 0;
            LastStorageError = string.Empty;
            if (!_storages.TryGetValue(cell, out List<StackEntry>? container) || container.Count == 0)
            {
                LastStorageError = "仓廪是空的";
                return false;
            }
            StackEntry stack = container[0];
            if (!_content.TryGetItem(stack.ItemId, out ItemDto def))
            {
                LastStorageError = $"物品 {stack.ItemId} 定义缺失";
                return false;
            }
            _inventories.TryGetValue(player, out List<StackEntry>? inventory);
            List<StackEntry>? added = AddToStacks(inventory, stack.ItemId, stack.Count, def.StackSize,
                stack.Durability, stack.Genome, stack.Quality, MaxSlots);
            if (added == null)
            {
                LastStorageError = "背包已满,取不回来";
                return false;
            }
            container.RemoveAt(0);
            _inventories[player] = added;
            itemId = stack.ItemId;
            count = stack.Count;
            return true;
        }

        private bool TryGetOrCreateStorage(Cell cell, out List<StackEntry>? container)
        {
            if (_storages.TryGetValue(cell, out List<StackEntry>? existing))
            {
                container = existing;
                return true;
            }
            if (_worldQuery == null || _worldQuery.GetBlock(cell) != DomainWorld.BlockIds.Storage)
            {
                container = null;
                return false;
            }
            container = new List<StackEntry>(8);
            _storages[cell] = container;
            return true;
        }

        // ==================== 方块生命周期 ====================

        /// <summary>
        /// 0x119 方块变更时维护仓廪表:放置建表,拆除内容物落地。
        /// 系统行为(actor=0)同样处理,保证世界生成/读档自愈不留下无主容器。
        /// </summary>
        private void OnStorageBlockChanged(Cell cell, ushort oldId, ushort newId)
        {
            if (newId == oldId) return;
            if (newId == DomainWorld.BlockIds.Storage)
            {
                if (!_storages.ContainsKey(cell)) _storages[cell] = new List<StackEntry>(8);
                return;
            }
            if (oldId == DomainWorld.BlockIds.Storage) BeginStorageDump(cell);
        }

        /// <summary>拆除:把内容物移入待落地队列并立即尝试落地。</summary>
        private void BeginStorageDump(Cell cell)
        {
            ClearContainerHaulFilter(cell); // B4-d:容器拆除时筛选一起失效
            if (!_storages.TryGetValue(cell, out List<StackEntry>? stacks)) return;
            _storages.Remove(cell);
            if (stacks.Count == 0) return;
            var pending = new PendingStorageDump { Cell = cell };
            pending.Stacks.AddRange(stacks);
            _pendingStorageDumps.Add(pending);
            FlushPendingStorageDumps();
        }

        /// <summary>逐 tick 重试未落地的内容物(由 OnTickEnd 调用)。</summary>
        private void FlushPendingStorageDumps()
        {
            for (int i = 0; i < _pendingStorageDumps.Count;)
            {
                if (TryDropPending(_pendingStorageDumps[i])) _pendingStorageDumps.RemoveAt(i);
                else i++;
            }
        }

        /// <summary>尝试把待落地队列中的每一堆生成地面掉落物;返回是否已全部落地。</summary>
        private bool TryDropPending(PendingStorageDump pending)
        {
            for (int i = 0; i < pending.Stacks.Count;)
            {
                StackEntry stack = pending.Stacks[i];
                EntityId ground = SpawnGroundItem(pending.Cell, stack.ItemId, stack.Count,
                    stack.Genome, durability: stack.Durability, quality: stack.Quality);
                if (ground.IsValid)
                {
                    pending.Stacks.RemoveAt(i);
                    continue;
                }
                LastStorageError = $"仓廪拆除:物品 {stack.ItemId} 暂无法落地(位置被占),已暂存待重试";
                if (!pending.Reported)
                {
                    pending.Reported = true;
                    PublishStorageDropFailed(pending.Cell, stack.ItemId, stack.Count);
                }
                i++;
            }
            return pending.Stacks.Count == 0;
        }

        private void PublishStorageDropFailed(Cell cell, ushort itemId, int count)
        {
            var payload = new StorageDropFailedPayload(cell, itemId, count);
            uint handle = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Broadcast(EventIds.StorageDropFailed, _player, _player, Fp32.Zero, handle));
        }

        // ==================== 持久化 ====================

        /// <summary>写出仓廪(按格 y/x 升序,栈按 slot 升序;确定性)。</summary>
        private void WriteStorages(JsonObject section)
        {
            var arr = new JsonArray();
            var cells = new List<Cell>(_storages.Keys);
            cells.Sort((a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));
            for (int i = 0; i < cells.Count; i++)
            {
                Cell cell = cells[i];
                List<StackEntry> stacks = _storages[cell];
                if (stacks.Count == 0) continue;
                var stackArr = new JsonArray();
                for (int j = 0; j < stacks.Count; j++)
                {
                    StackEntry stack = stacks[j];
                    var entry = new JsonObject
                    {
                        ["item"] = (int)stack.ItemId,
                        ["count"] = stack.Count,
                        ["slot"] = stack.Slot,
                        ["q"] = (int)stack.Quality,
                    };
                    if (stack.Durability > 0) entry["dur"] = stack.Durability;
                    if (stack.Genome != null && stack.Genome.Length > 0)
                        entry["genome"] = Convert.ToBase64String(stack.Genome);
                    stackArr.Add(entry);
                }
                arr.Add(new JsonObject { ["x"] = cell.X, ["y"] = cell.Y, ["stacks"] = stackArr });
            }
            section["storages"] = arr;
            WriteContainerHaulFilters(section); // B4-d:搬运筛选随仓廪分节保存
        }

        /// <summary>
        /// 读回仓廪:无条件重建容器注册表(读档时区块尚未加载,GetBlock 对未加载格
        /// 返回 Air,不能据此判锚点无效);区块加载后再由
        /// <see cref="ValidateLoadedStorageAnchors"/> 校验并清理无效格(不吞物品)。
        /// </summary>
        private void ReadStorages(JsonObject section)
        {
            _storages.Clear();
            _pendingStorageDumps.Clear();
            _unvalidatedStorageAnchors.Clear();
            _containerHaulFilters.Clear(); // B4-d:筛选以存档为准(新格式)
            ResetContainerHaulDiagnostics(); // B4-c2:搬运计数不跨档
            ReadContainerHaulFilters(section);
            if (section["storages"] is not JsonArray arr) return;
            foreach (JsonNode? node in arr)
            {
                if (node is not JsonObject e) continue;
                if (e["x"] is not JsonValue xv || !xv.TryGetValue(out int x)) continue;
                if (e["y"] is not JsonValue yv || !yv.TryGetValue(out int y)) continue;
                var cell = new Cell(x, y);
                var stacks = new List<StackEntry>(8);
                if (e["stacks"] is JsonArray stackArr)
                {
                    foreach (JsonNode? stackNode in stackArr)
                    {
                        if (stackNode is not JsonObject se) continue;
                        StackEntry stack = ReadStack(se, stacks.Count);
                        if (stack.ItemId == 0 || stack.Count <= 0) continue;
                        stacks.Add(stack);
                        SortBySlot(stacks);
                    }
                }
                if (stacks.Count == 0) continue;
                _storages[cell] = stacks;
                if (!_unvalidatedStorageAnchors.Contains(cell))
                    _unvalidatedStorageAnchors.Add(cell);
            }
            FlushPendingStorageDumps();
        }

        /// <summary>
        /// 区块加载后校验读档恢复的仓廪锚点:方块已不是仓廪的格子转入落地队列
        /// (保留耐久/品质/基因,不吞物品);合法锚点移出待校验列表。
        /// 未加载的格子跳过,等后续 tick 再校验。
        /// </summary>
        private void ValidateLoadedStorageAnchors()
        {
            for (int i = 0; i < _unvalidatedStorageAnchors.Count;)
            {
                Cell cell = _unvalidatedStorageAnchors[i];
                if (_worldQuery == null || !_worldQuery.IsCellLoaded(cell))
                {
                    i++;
                    continue;
                }
                _unvalidatedStorageAnchors.RemoveAt(i);
                if (_worldQuery.GetBlock(cell) != DomainWorld.BlockIds.Storage)
                    BeginStorageDump(cell);
            }
        }

        private StackEntry ReadStack(JsonObject e, int fallbackSlot)
        {
            if (e["item"] is not JsonValue iv || !iv.TryGetValue(out int itemValue)) return default;
            ushort itemId = (ushort)itemValue;
            int count = e["count"] is JsonValue cv && cv.TryGetValue(out int c) ? c : 0;
            int slot = e["slot"] is JsonValue sv && sv.TryGetValue(out int s) ? s : fallbackSlot;
            if (slot < 0 || slot >= StorageSlotCapacity) slot = fallbackSlot;
            int durability = e["dur"] is JsonValue dv && dv.TryGetValue(out int d)
                ? d
                : (_content.TryGetItem(itemId, out ItemDto def) ? def.Durability : 0);
            byte[]? genome = null;
            if (e["genome"] is JsonValue gv && gv.TryGetValue(out string? text) && !string.IsNullOrEmpty(text))
            {
                try { genome = Convert.FromBase64String(text); }
                catch (FormatException) { genome = null; }
            }
            byte quality = (byte)Math.Clamp(
                e["q"] is JsonValue qv && qv.TryGetValue(out int q) ? q : 0, 0, 3);
            return new StackEntry
            {
                ItemId = itemId,
                Count = count,
                Slot = slot,
                Durability = durability,
                Genome = genome,
                Quality = quality,
            };
        }
    }
}
