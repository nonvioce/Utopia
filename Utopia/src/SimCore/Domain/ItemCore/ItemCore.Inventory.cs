using System;
using System.Collections.Generic;
using SimCore.Infra;

namespace SimCore.Domain.ItemCore
{
    // 由 ItemCore.cs 拆出:库存栈的原子增删与确定性槽位整理。
    public sealed partial class ItemCore
    {
        private bool TryAdd(EntityId owner, ushort itemId, int qty, int stackSize, int maxDurability = 0,
            byte[]? genome = null, byte quality = 0)
        {
            if (qty <= 0) return false;
            _inventories.TryGetValue(owner, out List<StackEntry>? existing);
            List<StackEntry>? stacks = AddToStacks(existing, itemId, qty, stackSize, maxDurability,
                genome, quality, MaxSlots);
            if (stacks == null) return false; // 副本丢弃:目标库存未被修改
            _inventories[owner] = stacks;
            return true;
        }

        /// <summary>
        /// 在副本上完成合并/开栈,返回新列表;槽位超过 <paramref name="maxSlots"/> 返回 null
        /// (调用方不提交)。背包与仓廪共用同一套入账规则。
        /// </summary>
        private static List<StackEntry>? AddToStacks(List<StackEntry>? existing, ushort itemId, int qty,
            int stackSize, int maxDurability, byte[]? genome, byte quality, int maxSlots)
        {
            // 原子性:先在副本上完成合并/开栈,全部成功才提交(防部分入账后回滚重复)
            var stacks = existing != null ? new List<StackEntry>(existing) : new List<StackEntry>(8);

            int remaining = qty;
            // 先并入已有栈(slot 升序行序);不同基因组的种子不合并(每粒种子基因)
            for (int i = 0; i < stacks.Count && remaining > 0; i++)
            {
                if (stacks[i].ItemId != itemId || !SameGenome(stacks[i].Genome, genome)
                    || stacks[i].Quality != quality) continue;
                int room = stackSize - stacks[i].Count;
                if (room <= 0) continue;
                int add = Math.Min(room, remaining);
                stacks[i] = new StackEntry
                {
                    ItemId = itemId,
                    Count = stacks[i].Count + add,
                    Slot = stacks[i].Slot,
                    Durability = stacks[i].Durability,
                    Genome = stacks[i].Genome,
                    Quality = stacks[i].Quality,
                };
                remaining -= add;
            }
            // 再开新栈(首配空槽)
            while (remaining > 0)
            {
                int slot = AllocateSlot(stacks);
                if (slot >= maxSlots) return null; // 副本丢弃:目标库存未被修改
                int add = Math.Min(stackSize, remaining);
                stacks.Add(new StackEntry
                {
                    ItemId = itemId,
                    Count = add,
                    Slot = slot,
                    Durability = maxDurability,
                    Genome = CloneGenome(genome),
                    Quality = quality,
                });
                remaining -= add;
                SortBySlot(stacks);
            }

            return stacks;
        }

        private bool TryRemove(EntityId owner, ushort itemId, int qty, out byte[]? removedGenome,
            List<StackEntry>? removedOut = null, byte quality = 0xFF)
        {
            removedGenome = null;
            if (!_inventories.TryGetValue(owner, out List<StackEntry>? stacks)) return false;
            int total = 0;
            for (int i = 0; i < stacks.Count; i++)
                if (stacks[i].ItemId == itemId && (quality == 0xFF || stacks[i].Quality == quality))
                    total += stacks[i].Count;
            if (total < qty) return false;

            int remaining = qty;
            for (int i = stacks.Count - 1; i >= 0 && remaining > 0; i--)
            {
                if (stacks[i].ItemId != itemId
                    || (quality != 0xFF && stacks[i].Quality != quality)) continue;
                int take = Math.Min(stacks[i].Count, remaining);
                remaining -= take;
                // 批量转移跨多个种子堆时,以最后被扣的堆的基因组为准(调用方通常单堆转移)
                removedGenome = stacks[i].Genome;
                removedOut?.Add(new StackEntry
                {
                    ItemId = itemId, Count = take, Slot = stacks[i].Slot,
                    Durability = stacks[i].Durability, Genome = stacks[i].Genome,
                    Quality = stacks[i].Quality,
                });
                if (take == stacks[i].Count) stacks.RemoveAt(i);
                else stacks[i] = new StackEntry
                {
                    ItemId = itemId,
                    Count = stacks[i].Count - take,
                    Slot = stacks[i].Slot,
                    Durability = stacks[i].Durability,
                    Genome = stacks[i].Genome,
                    Quality = stacks[i].Quality,
                };
            }
            if (stacks.Count == 0) _inventories.Remove(owner);
            return true;
        }

        /// <summary>基因组比较(null/空视为无基因)。</summary>
        private static bool SameGenome(byte[]? a, byte[]? b)
        {
            int an = a?.Length ?? 0;
            int bn = b?.Length ?? 0;
            if (an != bn) return false;
            if (an == 0) return true;
            return a.AsSpan().SequenceEqual(b);
        }

        /// <summary>基因组拷贝(null/空 = null,避免空数组分配)。</summary>
        private static byte[]? CloneGenome(byte[]? genome)
            => genome == null || genome.Length == 0 ? null : (byte[])genome.Clone();

        /// <summary>基因组 FNV-1a64 哈希(空 = 0;只用于表现层判断"是否携带基因")。</summary>
        private static ulong GenomeHashOf(byte[]? genome)
        {
            if (genome == null || genome.Length == 0) return 0;
            ulong hash = 14695981039346656037UL;
            for (int i = 0; i < genome.Length; i++)
            {
                hash ^= genome[i];
                hash *= 1099511628211UL;
            }
            return hash == 0 ? 1 : hash;
        }

        /// <summary>首配空槽(按 slot 升序扫描;确定性)。</summary>
        private static int AllocateSlot(List<StackEntry> stacks)
        {
            int slot = 0;
            for (int i = 0; i < stacks.Count; i++)
            {
                if (stacks[i].Slot > slot) break;
                slot = stacks[i].Slot + 1;
            }
            return slot;
        }

        /// <summary>按 slot 升序整理(插入排序,栈数少;确定性)。</summary>
        private static void SortBySlot(List<StackEntry> stacks)
        {
            for (int i = 1; i < stacks.Count; i++)
            {
                StackEntry key = stacks[i];
                int j = i - 1;
                while (j >= 0 && stacks[j].Slot > key.Slot)
                {
                    stacks[j + 1] = stacks[j];
                    j--;
                }
                stacks[j + 1] = key;
            }
        }
    }
}
