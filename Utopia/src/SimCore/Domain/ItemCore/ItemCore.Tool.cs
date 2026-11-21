using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.World;
using DomainWorld = SimCore.Domain.WorldCore;

namespace SimCore.Domain.ItemCore
{
    /// <summary>
    /// S3 工具供给:队友接采集目标前从工作区投放点领用工具(所有权可逆)。
    ///
    /// <para><b>领用</b>:只在背包没有满足目标 <c>ToolType/ToolTier</c> 的工具时发生;
    /// 从投放点仓廪取一件并入背包,记录「借出者 + 借出格」,耐久/品质/基因组原样搬运。</para>
    ///
    /// <para><b>归还</b>:每 tick 末尾校验借出记录——队友死亡或不再绑定工作区时,
    /// 把工具放回借出时的投放点;投放点已拆/仓廪满则落到队友脚下(绝不凭空消失)。
    /// 工具已磨损/被消耗时记录自然作废,不复制物品。</para>
    ///
    /// <para><b>存档</b>:借出记录随 items 分节保存为 <c>borrowed_tools</c>;v0 即使记录
    /// 丢失,工具本身仍在 inventories 里,至少不会凭空消失。</para>
    /// </summary>
    public sealed partial class ItemCore
    {
        /// <summary>一件由投放点借出的工具(仅元数据;物品实例在背包栈里)。</summary>
        private sealed class BorrowedTool
        {
            public EntityId Owner;
            public ushort ItemId;
            public Cell Dropoff;
        }

        /// <summary>借出记录(插入序;确定性遍历,数量极小)。</summary>
        private readonly List<BorrowedTool> _borrowedTools = new List<BorrowedTool>();

        /// <summary>背包内是否有满足类型/等级的工具。</summary>
        public bool HasMatchingTool(EntityId owner, byte toolType, byte minTier)
            => BestToolFor(owner, toolType, minTier) != 0;

        /// <summary>所属工作区投放点内是否有满足类型/等级的工具(只查不领)。</summary>
        public bool DropoffHasMatchingTool(EntityId owner, byte toolType, byte minTier)
        {
            if (!TryGetDropoffContainer(owner, out List<StackEntry>? container) || container == null)
                return false;
            return IndexOfBestTool(container, toolType, minTier) >= 0;
        }

        /// <summary>
        /// 从投放点领用一件工具:先确认目标背包能放下,再扣仓廪、入背包、记借出。
        /// 原子性 —— 任一步失败都不改变仓廪内容。
        /// </summary>
        public bool TryBorrowToolFromDropoff(EntityId owner, byte toolType, byte minTier,
            out ushort itemId)
        {
            itemId = 0;
            if (!TryGetDropoffContainer(owner, out List<StackEntry>? container) || container == null)
                return false;
            if (!TryGetDropoffCell(owner, out Cell dropoff)) return false;
            int index = IndexOfBestTool(container, toolType, minTier);
            if (index < 0) return false;

            StackEntry source = container[index];
            if (!_content.TryGetItem(source.ItemId, out ItemDto def)) return false;
            _inventories.TryGetValue(owner, out List<StackEntry>? inventory);
            List<StackEntry>? next = AddToStacks(inventory, source.ItemId, 1, def.StackSize,
                source.Durability, source.Genome, source.Quality, MaxSlots);
            if (next == null) return false; // 背包满:仓廪不动

            // 提交:仓廪扣一件 → 背包入账 → 记借出。
            if (source.Count > 1)
            {
                source.Count--;
                container[index] = source;
            }
            else
            {
                container.RemoveAt(index);
            }
            _inventories[owner] = next;
            _borrowedTools.Add(new BorrowedTool { Owner = owner, ItemId = source.ItemId, Dropoff = dropoff });
            itemId = source.ItemId;
            return true;
        }

        private bool TryGetDropoffContainer(EntityId owner, out List<StackEntry>? container)
        {
            container = null;
            if (_workAreaQuery == null) return false;
            if (!TryGetDropoffCell(owner, out Cell cell)) return false;
            return TryGetOrCreateStorage(cell, out container) && container != null;
        }

        private bool TryGetDropoffCell(EntityId owner, out Cell cell)
        {
            cell = default;
            return _workAreaQuery != null && _workAreaQuery.TryGetDropoffCell(owner, out cell);
        }

        /// <summary>仓廪内最优匹配工具的下标(等级高优先,同级句柄小优先;无 = -1)。</summary>
        private int IndexOfBestTool(List<StackEntry> stacks, byte toolType, byte minTier)
        {
            int best = -1;
            int bestTier = -1;
            ushort bestId = 0;
            for (int i = 0; i < stacks.Count; i++)
            {
                if (!_content.TryGetItem(stacks[i].ItemId, out ItemDto item)) continue;
                if (item.MainCategory != ItemCategory.Tool) continue;
                if (item.ToolTier < minTier) continue;
                if (toolType != ToolKind.None && item.ToolType != toolType) continue;
                bool better = item.ToolTier > bestTier
                    || (item.ToolTier == bestTier && (best < 0 || item.Id < bestId));
                if (!better) continue;
                best = i;
                bestTier = item.ToolTier;
                bestId = item.Id;
            }
            return best;
        }

        // ==================== 归还(每 tick 末尾校验) ====================

        /// <summary>
        /// 借出工具的生命周期校验:队友死亡或解绑/拆区后,工具归还借出时的投放点,
        /// 投放点不可用/仓廪满则落到队友脚下;工具已被消耗则记录自然作废。
        /// </summary>
        private void ValidateBorrowedTools()
        {
            if (_borrowedTools.Count == 0) return;
            for (int i = 0; i < _borrowedTools.Count;)
            {
                BorrowedTool borrowed = _borrowedTools[i];
                if (!ShouldReturnBorrowed(borrowed)) { i++; continue; }
                ReturnBorrowedTool(borrowed);
                _borrowedTools.RemoveAt(i);
            }
        }

        private bool ShouldReturnBorrowed(BorrowedTool borrowed)
        {
            if (!_entityQuery.IsAlive(borrowed.Owner)) return true;
            if (_workAreaQuery == null) return false;
            return !_workAreaQuery.HasWorkArea(borrowed.Owner);
        }

        private void ReturnBorrowedTool(BorrowedTool borrowed)
        {
            var removed = new List<StackEntry>(1);
            if (!TryRemove(borrowed.Owner, borrowed.ItemId, 1, out _, removed) || removed.Count == 0)
                return; // 已被磨损/消耗/转手:不复制物品
            StackEntry stack = removed[0];
            if (!_content.TryGetItem(stack.ItemId, out ItemDto def)) return;
            if (TryReturnToStorage(borrowed.Dropoff, stack, def.StackSize)) return;
            DropReturnedTool(borrowed, stack);
        }

        private bool TryReturnToStorage(Cell cell, StackEntry stack, int stackSize)
        {
            if (!TryGetOrCreateStorage(cell, out List<StackEntry>? container) || container == null)
                return false;
            List<StackEntry>? merged = AddToStacks(container, stack.ItemId, stack.Count, stackSize,
                stack.Durability, stack.Genome, stack.Quality, StorageSlotCapacity);
            if (merged == null) return false; // 仓廪满:调用方落地
            _storages[cell] = merged;
            return true;
        }

        private void DropReturnedTool(BorrowedTool borrowed, StackEntry stack)
        {
            Cell cell = borrowed.Dropoff;
            if (_entityQuery.IsAlive(borrowed.Owner) && _world.Has<CompPosition>(borrowed.Owner))
                cell = _world.Get<CompPosition>(borrowed.Owner).Cell;
            SpawnGroundItem(cell, stack.ItemId, stack.Count, stack.Genome,
                durability: stack.Durability, quality: stack.Quality);
        }

        // ==================== 持久化 ====================

        private void WriteBorrowedTools(JsonObject section)
        {
            var arr = new JsonArray();
            for (int i = 0; i < _borrowedTools.Count; i++)
            {
                BorrowedTool b = _borrowedTools[i];
                arr.Add(new JsonObject
                {
                    ["owner"] = b.Owner.Value,
                    ["item"] = (int)b.ItemId,
                    ["x"] = b.Dropoff.X,
                    ["y"] = b.Dropoff.Y,
                });
            }
            section["borrowed_tools"] = arr;
        }

        private void ReadBorrowedTools(JsonObject section)
        {
            _borrowedTools.Clear();
            if (section["borrowed_tools"] is not JsonArray arr) return;
            foreach (JsonNode? node in arr)
            {
                if (node is not JsonObject e) continue;
                if (e["owner"] is not JsonValue ov || !ov.TryGetValue(out uint owner)) continue;
                if (e["item"] is not JsonValue iv || !iv.TryGetValue(out int item)) continue;
                if (e["x"] is not JsonValue xv || !xv.TryGetValue(out int x)) continue;
                if (e["y"] is not JsonValue yv || !yv.TryGetValue(out int y)) continue;
                _borrowedTools.Add(new BorrowedTool
                {
                    Owner = new EntityId(owner),
                    ItemId = (ushort)item,
                    Dropoff = new Cell(x, y),
                });
            }
        }
    }
}
