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
    public sealed partial class ItemCore : IItemQuery, ISaveSource
    {
        /// <summary>库存只读拷贝(表现层):列表本身按 slot 升序维持,遍历顺序即确定性顺序。</summary>
        public int CopyInventory(EntityId owner, Span<ItemStackView> buffer)
        {
            if (!_inventories.TryGetValue(owner, out List<StackEntry>? stacks)) return 0;
            int n = Math.Min(stacks.Count, buffer.Length);
            for (int i = 0; i < n; i++)
                buffer[i] = new ItemStackView(stacks[i].ItemId, stacks[i].Count, stacks[i].Slot,
                    stacks[i].Durability, GenomeHashOf(stacks[i].Genome), stacks[i].Quality);
            return stacks.Count;
        }

        /// <summary>
        /// 交换/移动两个库存槽位(表现层整理快捷栏用;直接写,不走 C1)。
        /// 目标槽为空 = 移动;两槽都有物品 = 互换。槽位按升序重建。
        /// </summary>
        public bool SwapSlots(EntityId owner, int slotA, int slotB)
        {
            if (slotA < 0 || slotB < 0 || slotA >= MaxSlots || slotB >= MaxSlots || slotA == slotB)
                return false;
            if (!_inventories.TryGetValue(owner, out List<StackEntry>? stacks)) return false;
            int ia = -1, ib = -1;
            for (int i = 0; i < stacks.Count; i++)
            {
                if (stacks[i].Slot == slotA) ia = i;
                else if (stacks[i].Slot == slotB) ib = i;
            }
            if (ia < 0 && ib < 0) return false;
            if (ia >= 0 && ib >= 0)
            {
                StackEntry a = stacks[ia];
                StackEntry b = stacks[ib];
                a.Slot = slotB;
                b.Slot = slotA;
                stacks[ia] = a;
                stacks[ib] = b;
            }
            else
            {
                int i = ia >= 0 ? ia : ib;
                StackEntry entry = stacks[i];
                entry.Slot = ia >= 0 ? slotB : slotA;
                stacks[i] = entry;
            }
            stacks.Sort((x, y) => x.Slot.CompareTo(y.Slot));
            return true;
        }

        /// <summary>取槽位下标(无 = -1)。</summary>
        private static int IndexOfSlot(List<StackEntry> stacks, int slot)
        {
            for (int i = 0; i < stacks.Count; i++)
                if (stacks[i].Slot == slot) return i;
            return -1;
        }

        private int StackSizeOf(ushort itemId)
            => _content.TryGetItem(itemId, out ItemDto dto) && dto.StackSize > 0 ? dto.StackSize : 1;

        private static string StackJson(ushort itemId, int count, int durability, byte[]? genome,
            byte quality = 0)
        {
            var obj = new JsonObject { ["item"] = (int)itemId, ["count"] = count };
            if (durability > 0) obj["dur"] = durability;
            if (quality > 0) obj["q"] = (int)quality;
            if (genome is { Length: > 0 }) obj["genome"] = Convert.ToBase64String(genome);
            return obj.ToJsonString();
        }

        private static string RemainderJson(ushort itemId, int remaining, int durability, byte[]? genome,
            byte quality = 0)
            => remaining > 0 ? StackJson(itemId, remaining, durability, genome, quality) : "{}";

        private static int JsonInt(JsonNode? node, int fallback)
        {
            if (node is not JsonValue value) return fallback;
            if (value.TryGetValue<int>(out int i)) return i;
            if (value.TryGetValue<long>(out long l)) return (int)l;
            if (value.TryGetValue<decimal>(out decimal m)) return (int)decimal.Round(m);
            return fallback;
        }

        private static bool TryParseStack(string json, out ushort itemId, out int count,
            out int durability, out byte[]? genome, out byte quality)
        {
            itemId = 0; count = 0; durability = 0; genome = null; quality = 0;
            if (string.IsNullOrWhiteSpace(json)) return false;
            try
            {
                if (JsonNode.Parse(json) is not JsonObject obj) return false;
                itemId = (ushort)JsonInt(obj["item"], 0);
                count = JsonInt(obj["count"], 0);
                durability = JsonInt(obj["dur"], 0);
                quality = (byte)Math.Clamp(JsonInt(obj["q"], 0), 0, 3);
                string? g = obj["genome"]?.GetValue<string>();
                if (!string.IsNullOrEmpty(g)) genome = Convert.FromBase64String(g);
            }
            catch { return false; }
            return itemId != 0 && count > 0;
        }

        /// <summary>表现层拿起槽位物品(拖拽)。</summary>
        public string TakeSlotJson(EntityId owner, int slot, int qty)
        {
            if (!_inventories.TryGetValue(owner, out List<StackEntry>? stacks)) return "{}";
            int idx = IndexOfSlot(stacks, slot);
            if (idx < 0) return "{}";
            StackEntry e = stacks[idx];
            int take = qty <= 0 ? e.Count : Math.Min(qty, e.Count);
            if (take <= 0) return "{}";
            if (take >= e.Count) stacks.RemoveAt(idx);
            else { e.Count -= take; stacks[idx] = e; }
            return StackJson(e.ItemId, take, e.Durability, e.Genome, e.Quality);
        }

        /// <summary>表现层放下/合并/交换手中物品。</summary>
        public string PlaceSlotJson(EntityId owner, int slot, string stackJson, int qty)
        {
            if (!TryParseStack(stackJson, out ushort itemId, out int count, out int durability,
                    out byte[]? genome, out byte quality))
                return "{}";
            if (slot < 0 || slot >= MaxSlots) return StackJson(itemId, count, durability, genome, quality);
            int place = qty <= 0 ? count : Math.Min(qty, count);
            if (place <= 0) return StackJson(itemId, count, durability, genome, quality);
            if (!_inventories.TryGetValue(owner, out List<StackEntry>? stacks))
            {
                stacks = new List<StackEntry>(8);
                _inventories.Add(owner, stacks);
            }
            int idx = IndexOfSlot(stacks, slot);
            if (idx < 0)
            {
                stacks.Add(new StackEntry
                {
                    ItemId = itemId, Count = place, Slot = slot,
                    Durability = durability, Genome = CloneGenome(genome), Quality = quality,
                });
                SortBySlot(stacks);
                return RemainderJson(itemId, count - place, durability, genome, quality);
            }
            StackEntry target = stacks[idx];
            bool mergeable = target.ItemId == itemId && target.Durability == 0 && durability == 0
                && target.Quality == quality && SameGenome(target.Genome, genome);

            if (mergeable)
            {
                int room = StackSizeOf(itemId) - target.Count;
                int add = Math.Min(Math.Max(0, room), place);
                if (add > 0)
                {
                    target.Count += add;
                    stacks[idx] = target;
                }
                return RemainderJson(itemId, count - add, durability, genome, quality);
            }
            // 部分放置到不同物品上:不交换(右键放 1 时保持手中)。
            if (place < count) return StackJson(itemId, count, durability, genome, quality);
            // 整堆放置:槽位原物品回到手中(交换)。
            stacks[idx] = new StackEntry
            {
                ItemId = itemId, Count = count, Slot = slot,
                Durability = durability, Genome = CloneGenome(genome), Quality = quality,
            };
            return StackJson(target.ItemId, target.Count, target.Durability, target.Genome, target.Quality);
        }

        /// <summary>Shift+点击快速移动(快捷栏 0..8 ↔ 背包 9..MaxSlots-1)。</summary>
        public bool QuickMoveSlot(EntityId owner, int slot)
        {
            if (!_inventories.TryGetValue(owner, out List<StackEntry>? stacks)) return false;
            int idx = IndexOfSlot(stacks, slot);
            if (idx < 0) return false;
            StackEntry src = stacks[idx];
            int lo = slot < HotbarSlots ? HotbarSlots : 0;
            int hi = slot < HotbarSlots ? MaxSlots : HotbarSlots;
            int stackSize = StackSizeOf(src.ItemId);
            int remaining = src.Count;

            for (int i = 0; i < stacks.Count && remaining > 0; i++)
            {
                if (stacks[i].Slot < lo || stacks[i].Slot >= hi || stacks[i].Slot == slot) continue;
                if (stacks[i].ItemId != src.ItemId || stacks[i].Durability != 0 || src.Durability != 0) continue;
                if (stacks[i].Quality != src.Quality || !SameGenome(stacks[i].Genome, src.Genome)) continue;
                int room = stackSize - stacks[i].Count;
                if (room <= 0) continue;
                int add = Math.Min(room, remaining);
                StackEntry e = stacks[i];
                e.Count += add;
                stacks[i] = e;
                remaining -= add;
            }
            for (int s = lo; s < hi && remaining > 0; s++)
            {
                if (IndexOfSlot(stacks, s) >= 0) continue;
                int add = Math.Min(stackSize, remaining);
                stacks.Add(new StackEntry
                {
                    ItemId = src.ItemId, Count = add, Slot = s,
                    Durability = src.Durability, Genome = CloneGenome(src.Genome), Quality = src.Quality,
                });
                remaining -= add;
            }
            if (remaining == src.Count) return false;
            if (remaining == 0) stacks.RemoveAt(idx);
            else { src.Count = remaining; stacks[idx] = src; }
            SortBySlot(stacks);
            return true;
        }

        /// <summary>把手中物品放回可合并堆/空槽(绝不交换)。</summary>
        public string ReturnStackJson(EntityId owner, string stackJson)
        {
            if (!TryParseStack(stackJson, out ushort itemId, out int count, out int durability,
                    out byte[]? genome, out byte quality))
                return "{}";
            if (!_inventories.TryGetValue(owner, out List<StackEntry>? stacks))
            {
                stacks = new List<StackEntry>(8);
                _inventories.Add(owner, stacks);
            }
            int stackSize = StackSizeOf(itemId);
            int remaining = count;
            for (int i = 0; i < stacks.Count && remaining > 0; i++)
            {
                if (stacks[i].ItemId != itemId || stacks[i].Durability != 0 || durability != 0) continue;
                if (stacks[i].Quality != quality || !SameGenome(stacks[i].Genome, genome)) continue;
                int room = stackSize - stacks[i].Count;
                if (room <= 0) continue;
                int add = Math.Min(room, remaining);
                StackEntry e = stacks[i];
                e.Count += add;
                stacks[i] = e;
                remaining -= add;
            }
            for (int s = 0; s < MaxSlots && remaining > 0; s++)
            {
                if (IndexOfSlot(stacks, s) >= 0) continue;
                int add = Math.Min(stackSize, remaining);
                stacks.Add(new StackEntry
                {
                    ItemId = itemId, Count = add, Slot = s,
                    Durability = durability, Genome = CloneGenome(genome), Quality = quality,
                });
                remaining -= add;
            }
            SortBySlot(stacks);
            return RemainderJson(itemId, remaining, durability, genome, quality);
        }

        /// <summary>丢弃手中物品到脚下。</summary>
        public bool DropStackJson(EntityId owner, string stackJson)
        {
            if (!TryParseStack(stackJson, out ushort itemId, out int count, out int durability,
                    out byte[]? genome, out byte quality))
                return false;
            if (!_world.Has<CompPosition>(owner)) return false;
            SpawnGroundItem(_world.Get<CompPosition>(owner).Cell, itemId, count, genome,
                durability: durability, quality: quality);
            UpdateGroundItems();
            return true;
        }

        /// <summary>按 slot 取基因组副本(无 = null)。</summary>
        public byte[]? GetStackGenome(EntityId owner, int slot)
        {
            if (!_inventories.TryGetValue(owner, out List<StackEntry>? stacks)) return null;
            for (int i = 0; i < stacks.Count; i++)
                if (stacks[i].Slot == slot) return CloneGenome(stacks[i].Genome);
            return null;
        }

        public bool HasItem(EntityId owner, ushort itemId) => Count(owner, itemId) > 0;

        /// <summary>
        /// 查看下一个将被 ConsumeOne 消耗的种子堆基因组:ConsumeOne 走 0x160,
        /// 源扣减从最高 slot 的同物品堆末件开始;因此这里返回最高 slot 的堆。
        /// </summary>
        public byte[]? PeekSeedGenome(EntityId owner, ushort seedItemId)
        {
            if (!_inventories.TryGetValue(owner, out List<StackEntry>? stacks)) return null;
            for (int i = stacks.Count - 1; i >= 0; i--)
                if (stacks[i].ItemId == seedItemId)
                    return CloneGenome(stacks[i].Genome);
            return null;
        }

        /// <summary>按用途标签查找持有物品(最小句柄;0 = 无)。</summary>
        public ushort FindItemWithTag(EntityId owner, ItemTags tag)
        {
            if (!_inventories.TryGetValue(owner, out List<StackEntry>? stacks)) return 0;
            ushort best = 0;
            for (int i = 0; i < stacks.Count; i++)
            {
                if (!_content.TryGetItem(stacks[i].ItemId, out ItemDto item)) continue;
                if ((item.Tags & tag) == 0) continue;
                if (best == 0 || item.Id < best) best = item.Id;
            }
            return best;
        }

        public bool HasCapacity(EntityId owner, ushort itemId, int qty) => true; // 第一版:槽上限 96,堆叠在转移时校验

        public ushort GetEquipped(EntityId owner, byte slot)
        {
            return _equipped.TryGetValue(owner, out Dictionary<byte, ushort>? slots) && slots.TryGetValue(slot, out ushort item)
                ? item : (ushort)0;
        }

        public bool HasKnowledge(EntityId owner, ushort knowledgeId)
        {
            if (!_content.TryGetKnowledge(knowledgeId, out KnowledgeDto dto)) return false;
            return _knowledge.TryGetValue(owner, out KnowledgeBitset bits) && bits.IsSet(dto.Id - 1);
        }

        public byte MaxToolTier(EntityId owner)
        {
            if (!_inventories.TryGetValue(owner, out List<StackEntry>? stacks)) return 0;
            byte max = 0;
            for (int i = 0; i < stacks.Count; i++)
            {
                if (_content.TryGetItem(stacks[i].ItemId, out ItemDto item) && item.ToolTier > max)
                    max = item.ToolTier;
            }
            return max;
        }

        public ushort BestToolItem(EntityId owner)
        {
            if (!_inventories.TryGetValue(owner, out List<StackEntry>? stacks)) return 0;
            ushort best = 0;
            int bestTier = -1;
            for (int i = 0; i < stacks.Count; i++)
            {
                if (!_content.TryGetItem(stacks[i].ItemId, out ItemDto item)) continue;
                if (item.MainCategory != ItemCategory.Tool) continue;
                if (item.ToolTier > bestTier
                    || (item.ToolTier == bestTier && best != 0 && item.Id < best))
                {
                    best = item.Id;
                    bestTier = item.ToolTier;
                }
            }
            return best;
        }

        public ushort BestToolFor(EntityId owner, byte toolType, byte minTier)
        {
            if (!_inventories.TryGetValue(owner, out List<StackEntry>? stacks)) return 0;
            ushort best = 0;
            int bestTier = -1;
            for (int i = 0; i < stacks.Count; i++)
            {
                if (!_content.TryGetItem(stacks[i].ItemId, out ItemDto item)) continue;
                if (item.MainCategory != ItemCategory.Tool) continue;
                if (item.ToolTier < minTier) continue;
                if (toolType != ToolKind.None && item.ToolType != toolType) continue;
                if (item.ToolTier > bestTier
                    || (item.ToolTier == bestTier && best != 0 && item.Id < best))
                {
                    best = item.Id;
                    bestTier = item.ToolTier;
                }
            }
            return best;
        }

        public ushort FindPlaceableForBlock(EntityId owner, ushort blockId)
        {
            if (blockId == 0 || !owner.IsValid) return 0;
            ushort itemId = PlaceableItemForBlock(blockId);
            return itemId != 0 && Count(owner, itemId) > 0 ? itemId : (ushort)0;
        }

        /// <summary>方块 ID → 可放置物品句柄(物品表行序首个匹配;0 = 无)。</summary>
        private ushort PlaceableItemForBlock(ushort blockId)
        {
            if (blockId == 0) return 0;
            for (ushort itemId = 1; _content.TryGetItem(itemId, out ItemDto dto); itemId++)
            {
                if (dto.MainCategory == ItemCategory.Placeable && dto.BlockId == blockId)
                    return itemId;
            }
            return 0;
        }

        public int WarmthOf(EntityId owner)
        {
            if (!_equipped.TryGetValue(owner, out Dictionary<byte, ushort>? slots)) return 0;
            int warmth = 0;
            foreach (KeyValuePair<byte, ushort> kv in slots)
            {
                if (kv.Value != 0 && _content.TryGetItem(kv.Value, out ItemDto dto)) warmth += dto.Warmth;
            }
            return warmth;
        }

        /// <summary>消耗 1 件(0x160 唯一写入口的便捷封装;0x130 等调用)。</summary>
        public bool ConsumeOne(EntityId owner, ushort itemId, byte reason)
        {
            if (!HasItem(owner, itemId)) return false;
            var transfer = new TransferPayload(owner, default, itemId, 1, reason);
            uint h = _arena.Alloc(transfer);
            _bus.Publish(SimEvent.Directed(EventIds.TransferRequest, owner, owner, Fp32.Zero, h));
            return true;
        }

        /// <summary>0x12B LootDropped:在死者格生成地面掉落物(M4;拾取由 TickEnd 扫描)。</summary>
        public void OnLootDropped(in SimEvent ev)
        {
            if (!_groundReady || !ev.Target.IsValid) return;
            var payload = _arena.GetRef<DropListPayload>(ev.Payload);
            // 死者已不在 IsAlive 口径内,但仍应落在其死亡格;没有位置时宁可跳过也不要堆到 (0,0)。
            if (!_world.Has<CompPosition>(ev.Target)) return;
            Cell cell = _world.Get<CompPosition>(ev.Target).Cell;
            for (int i = 0; i < payload.Count; i++)
            {
                DropItem drop = payload.Items[i];
                if (drop.ItemId == 0 || drop.Qty <= 0) continue;
                SpawnGroundItem(cell, drop.ItemId, drop.Qty);
            }
        }

        /// <summary>
        /// 0x109 订阅:玩家死亡 → 背包全部物品落到死亡格(永久留存,可回头捡回),
        /// 装备保留(避免死亡丢失耐久信息)。复活后进度/知识/装备不变。
        /// </summary>
        public void OnEntityDied(in SimEvent ev)
        {
            if (!ev.Target.IsValid || ev.Target != _player) return;
            if (_deathKeepsItems) return; // 简单/普通难度:死亡不掉背包(不落物,也不取消合成)。
            if (!_world.Has<CompPosition>(_player)) return;
            Cell cell = _world.Get<CompPosition>(_player).Cell;

            if (_inventories.TryGetValue(_player, out List<StackEntry>? stacks))
            {
                // 装备保留(按其物品 id 留 1 件在背包),只掉其余物品,避免复活后出现"有加成无物品"。
                var keepQuota = new Dictionary<ushort, int>();
                if (_equipped.TryGetValue(_player, out Dictionary<byte, ushort>? equipped))
                    foreach (KeyValuePair<byte, ushort> slot in equipped)
                        if (slot.Value != 0)
                            keepQuota[slot.Value] = (keepQuota.TryGetValue(slot.Value, out int q) ? q : 0) + 1;

                var remaining = new List<StackEntry>(stacks.Count);
                ushort gold = _content.ItemIdOf("item:gold");
                for (int i = 0; i < stacks.Count; i++)
                {
                    StackEntry stack = stacks[i];
                    int keep = keepQuota.TryGetValue(stack.ItemId, out int quota) ? Math.Min(quota, stack.Count) : 0;
                    if (keep > 0) keepQuota[stack.ItemId] = quota - keep;
                    int drop = stack.Count - keep;
                    if (gold != 0 && stack.ItemId == gold && _goldLossPct > 0)
                    {
                        // 噩梦:金币按比例永久丢失(不掉地),其余背包照常掉落。
                        drop = stack.Count - (stack.Count * _goldLossPct / 100);
                    }
                    if (drop > 0)
                        SpawnGroundItem(cell, stack.ItemId, drop, stack.Genome, permanent: true,
                            durability: stack.Durability, quality: stack.Quality);
                    if (keep > 0)
                        remaining.Add(new StackEntry
                        {
                            ItemId = stack.ItemId, Count = keep, Slot = stack.Slot,
                            Durability = stack.Durability, Genome = stack.Genome, Quality = stack.Quality,
                        });
                }
                if (remaining.Count > 0) _inventories[_player] = remaining;
                else _inventories.Remove(_player);
            }

            // 材料已掉地:取消玩家未完成的合成,避免复活后凭空产出。
            _craftJobs.RemoveAll(j => j.Owner == _player);
            UpdateGroundItems();
        }

        private Cell EntityCell(EntityId id)
            => id.IsValid && _entityQuery.IsAlive(id) ? _entityQuery.Position(id) : default;

        private EntityId SpawnGroundItem(Cell cell, ushort itemId, int count, byte[]? genome = null,
            bool permanent = false, int durability = -1, byte quality = 0)
        {
            if (!_groundReady || itemId == 0 || count <= 0) return default;
            EntityId id = _world.Spawn(_groundArchetype);
            _world.Set(id, new CompPosition { Cell = cell, Facing = 0 });
            int storedDurability = durability >= 0
                ? durability
                : (_content.TryGetItem(itemId, out ItemDto def) ? def.Durability : 0);
            var ground = new CompGroundItem
            {
                ItemId = itemId,
                Count = count,
                Durability = storedDurability,
                Quality = quality,
                PickupTick = _tick + GroundPickupDelayTicks,
                DespawnTick = permanent ? 0 : _tick + (ulong)SimClock.TicksPerDay,
            };
            if (genome != null && genome.Length > 0)
            {
                int n = Math.Min(genome.Length, Buf32<byte>.Capacity);
                genome.AsSpan(0, n).CopyTo(ground.Genome.AsSpan());
                ground.GenomeLength = (byte)n;
            }
            _world.Set(id, ground);
            return id;
        }

        /// <summary>地面物品:到期消失 + 玩家同格自动拾取(容量不足则留在地上)。</summary>
        private void UpdateGroundItems()
        {
            if (!_groundReady) return;
            int n = _world.Count<CompPosition, CompGroundItem>();
            if (n == 0) return;
            if (_groundScan.Length < n) _groundScan = new EntityId[n];
            int count = _world.QueryInto<CompPosition, CompGroundItem>(_groundScan);
            bool canPickup = _player.IsValid && _entityQuery.IsAlive(_player);
            Cell playerCell = canPickup ? _entityQuery.Position(_player) : default;
            for (int i = 0; i < count; i++)
            {
                EntityId id = _groundScan[i];
                if (!_world.Exists(id)) continue;
                ref CompGroundItem ground = ref _world.Get<CompGroundItem>(id);
                if (ground.DespawnTick != 0 && _tick >= ground.DespawnTick)
                {
                    _world.Despawn(id);
                    continue;
                }
                if (!canPickup || _tick < ground.PickupTick) continue;
                ref CompPosition pos = ref _world.Get<CompPosition>(id);
                if (pos.Cell.X != playerCell.X || pos.Cell.Y != playerCell.Y) continue;
                if (!_content.TryGetItem(ground.ItemId, out ItemDto itemDef)) continue;
                byte[]? groundGenome = ground.GenomeLength > 0
                    ? ground.Genome.AsReadOnlySpan().Slice(0, ground.GenomeLength).ToArray()
                    : null;
                int durability = ground.Durability > 0 ? ground.Durability : itemDef.Durability;
                if (!TryAdd(_player, ground.ItemId, ground.Count, itemDef.StackSize, durability,
                        groundGenome, ground.Quality)) continue;
                var info = new TransferInfoPayload(default, _player, ground.ItemId, ground.Count,
                    TransferReasons.Pickup);
                _pendingTransfers.Add(new PendingTransfer(in info, _player));
                _world.Despawn(id);
            }
        }

        /// <summary>
        /// 0x16D DurabilityWearRequest(M4):装备/工具耐久消耗;归零 → 移除该件并卸下装备,
        /// 广播 0x16B(ItemRef=0) 让 EntityCore 回收武器技能。
        /// </summary>
        public void OnDurabilityWearRequest(in SimEvent ev)
        {
            EntityId owner = ev.Target;
            if (!_inventories.TryGetValue(owner, out List<StackEntry>? stacks)) return;
            var payload = _arena.GetRef<DurabilityWearPayload>(ev.Payload);
            if (payload.ItemRef == 0 || payload.Amount <= 0) return;
            for (int i = 0; i < stacks.Count; i++)
            {
                if (stacks[i].ItemId != payload.ItemRef || stacks[i].Durability <= 0) continue;
                int remaining = stacks[i].Durability - payload.Amount;
                if (remaining > 0)
                {
                    stacks[i] = new StackEntry
                    {
                        ItemId = stacks[i].ItemId,
                        Count = stacks[i].Count,
                        Slot = stacks[i].Slot,
                        Durability = remaining,
                        Genome = stacks[i].Genome,
                        Quality = stacks[i].Quality,
                    };
                    return;
                }
                // 水壶:0 = 空,不是坏;不移除、不卸下,等待补水。
                if (_content.TryGetItem(payload.ItemRef, out ItemDto waterItem)
                    && (waterItem.Tags & ItemTags.WateringCan) != 0)
                {
                    stacks[i] = new StackEntry
                    {
                        ItemId = stacks[i].ItemId,
                        Count = stacks[i].Count,
                        Slot = stacks[i].Slot,
                        Durability = 0,
                        Genome = stacks[i].Genome,
                        Quality = stacks[i].Quality,
                    };
                    return;
                }
                // 破损:移除一件;若仍有同物堆叠,重置为满耐久。
                int maxDurability = _content.TryGetItem(payload.ItemRef, out ItemDto dto) ? dto.Durability : 0;
                if (stacks[i].Count > 1)
                {
                    stacks[i] = new StackEntry
                    {
                        ItemId = stacks[i].ItemId,
                        Count = stacks[i].Count - 1,
                        Slot = stacks[i].Slot,
                        Durability = maxDurability,
                        Genome = stacks[i].Genome,
                        Quality = stacks[i].Quality,
                    };
                }
                else
                {
                    stacks.RemoveAt(i);
                    if (stacks.Count == 0) _inventories.Remove(owner);
                }
                UnequipIfEquipped(owner, payload.ItemRef);
                return;
            }
        }

        /// <summary>0x16C 工具补水:水壶耐久补满(或 +Amount);0x16E 回执。</summary>
        public void OnToolRefillRequest(in SimEvent ev)
        {
            EntityId owner = ev.Target;
            if (!_inventories.TryGetValue(owner, out List<StackEntry>? stacks)) return;
            var payload = _arena.GetRef<ToolRefillPayload>(ev.Payload);
            if (payload.ItemRef == 0) return;
            if (!_content.TryGetItem(payload.ItemRef, out ItemDto dto)) return;
            int max = dto.Durability;
            for (int i = 0; i < stacks.Count; i++)
            {
                if (stacks[i].ItemId != payload.ItemRef) continue;
                int value = payload.Amount <= 0 ? max : Math.Min(max, stacks[i].Durability + payload.Amount);
                stacks[i] = new StackEntry
                {
                    ItemId = stacks[i].ItemId,
                    Count = stacks[i].Count,
                    Slot = stacks[i].Slot,
                    Durability = value,
                    Genome = stacks[i].Genome,
                    Quality = stacks[i].Quality,
                };
                var info = new ToolRefilledPayload(payload.ItemRef, value);
                uint h = _arena.Alloc(info);
                _bus.Publish(SimEvent.Broadcast(EventIds.ToolRefilled, owner, owner, Fp32.Zero, h));
                return;
            }
        }

        // ==================== ISaveSource(06 §6.9:库存/装备/知识) ====================

        /// <summary>写出:库存(owner → 栈条目)、装备槽、知识位集。</summary>
        public void WriteSave(SaveWriter w)
        {
            JsonObject s = w.Section("items");

            var inv = new JsonObject();
            foreach (KeyValuePair<EntityId, List<StackEntry>> kv in _inventories)
            {
                var arr = new System.Text.Json.Nodes.JsonArray();
                for (int i = 0; i < kv.Value.Count; i++)
                {
                    var stack = kv.Value[i];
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
                    arr.Add(entry);
                }
                inv[kv.Key.Value.ToString()] = arr;
            }
            s["inventories"] = inv;

            var equip = new JsonObject();
            foreach (KeyValuePair<EntityId, Dictionary<byte, ushort>> kv in _equipped)
            {
                var slots = new JsonObject();
                foreach (KeyValuePair<byte, ushort> e in kv.Value)
                    slots[e.Key.ToString()] = (int)e.Value;
                equip[kv.Key.Value.ToString()] = slots;
            }
            s["equipped"] = equip;

            var knowledge = new JsonObject();
            foreach (KeyValuePair<EntityId, KnowledgeBitset> kv in _knowledge)
            {
                var blocks = new System.Text.Json.Nodes.JsonArray();
                if (kv.Value.Blocks != null)
                    for (int i = 0; i < kv.Value.Blocks.Length; i++)
                        blocks.Add(kv.Value.Blocks[i].ToString());
                knowledge[kv.Key.Value.ToString()] = blocks;
            }
            s["knowledge"] = knowledge;

            WriteCraftJobs(s);
            WriteGround(s);
            WriteStorages(s);
            WriteBorrowedTools(s);
        }

        private void WriteCraftJobs(JsonObject s)
        {
            // M1:合成工时任务(读档后继续)
            var jobs = new System.Text.Json.Nodes.JsonArray();
            for (int i = 0; i < _craftJobs.Count; i++)
            {
                CraftJob job = _craftJobs[i];
                jobs.Add(new JsonObject
                {
                    ["owner"] = job.Owner.Value, ["recipe"] = (int)job.RecipeRef,
                    ["count"] = job.Count, ["due"] = job.DueTick,
                });
            }
            s["craft_jobs"] = jobs;
        }

        private void WriteGround(JsonObject s)
        {
            // M4+:地面掉落随存档（死亡/丢弃/怪物掉落都能在存档后捡回）。
            var ground = new System.Text.Json.Nodes.JsonArray();
            if (_groundReady)
            {
                int gn = _world.Count<CompPosition, CompGroundItem>();
                var ids = new EntityId[gn];
                int n = _world.QueryInto<CompPosition, CompGroundItem>(ids);
                for (int i = 0; i < n; i++)
                {
                    EntityId gid = ids[i];
                    if (!_world.Exists(gid)) continue;
                    ref CompPosition pos = ref _world.Get<CompPosition>(gid);
                    ref CompGroundItem g = ref _world.Get<CompGroundItem>(gid);
                    var entry = new JsonObject
                    {
                        ["x"] = pos.Cell.X, ["y"] = pos.Cell.Y,
                        ["item"] = (int)g.ItemId, ["count"] = g.Count, ["durability"] = g.Durability,
                        ["q"] = (int)g.Quality,
                        ["pickup"] = g.PickupTick, ["despawn"] = g.DespawnTick,
                    };
                    if (g.GenomeLength > 0)
                        entry["genome"] = Convert.ToBase64String(
                            g.Genome.AsReadOnlySpan().Slice(0, g.GenomeLength).ToArray());
                    ground.Add(entry);
                }
            }
            s["ground"] = ground;
        }

    }
}
