using System;
using System.Collections.Generic;
using System.IO;
using SimCore.Components;
using SimCore.Domain.ItemCore;
using SimCore.Infra;
using SimCore.World;
using Xunit;
using DomainWorld = SimCore.Domain.WorldCore;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// S1 仓廪容器:存取保留栈属性、满时拒绝并给可读理由、拆除内容物落地、存档往返一致。
    /// 每条用例注释写明「去掉哪段实现会让本条变红」。
    /// </summary>
    public class StorageTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static SimEngine NewEngine(string? root = null)
        {
            SimEngine engine = root == null
                ? SimEngine.Create(DataDir(), 20261120)
                : SimEngine.Create(DataDir(), 20261120, root);
            engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
            return engine;
        }

        private static string TempRoot()
            => Path.Combine(Path.GetTempPath(), "utopia_s1_storage_" + Guid.NewGuid().ToString("N"));

        /// <summary>在 center 的环 minR..maxR 上找一块可放置的草地(避开玩家脚下)。</summary>
        private static bool TryFindGrassNear(SimEngine engine, Cell center, int minR, int maxR, out Cell found)
        {
            for (int r = minR; r <= maxR; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        var c = new Cell(center.X + dx, center.Y + dy);
                        engine.WorldCore.EnsureLoaded(c);
                        if (engine.WorldCore.GetBlock(c) != DomainWorld.BlockIds.Grass) continue;
                        found = c;
                        return true;
                    }
            found = default;
            return false;
        }

        /// <summary>在玩家 1..3 格内放一座仓廪,返回其格(玩家保持在原地,便于拆除/不被拾取)。</summary>
        private static Cell PlaceStorage(SimEngine engine)
        {
            Cell player = engine.World.Get<CompPosition>(engine.Player).Cell;
            Assert.True(TryFindGrassNear(engine, player, 1, DomainWorld.WorldCore.BuildReach, out Cell cell),
                "玩家附近应有可放置的草地");
            ushort item = engine.Content.ItemIdOf("item:storage");
            Assert.NotEqual((ushort)0, item);
            engine.GrantItem(engine.Player, item, 1);
            engine.EnqueueCommand(new SimCommand(CommandIds.PlaceBlock, engine.Player,
                cell.X, cell.Y, DomainWorld.BlockIds.Storage));
            engine.Tick();
            Assert.Equal(DomainWorld.BlockIds.Storage, engine.WorldCore.GetBlock(cell));
            Assert.True(engine.ItemCore.HasStorageAt(cell), "放置仓廪方块应建表");
            return cell;
        }

        /// <summary>背包里该物品所在槽位(找不到返回 -1)。</summary>
        private static int SlotOf(SimEngine engine, ushort itemId)
        {
            Span<ItemStackView> buf = stackalloc ItemStackView[ItemCore.MaxSlots];
            int n = engine.Items.CopyInventory(engine.Player, buf);
            for (int i = 0; i < n; i++)
                if (buf[i].ItemId == itemId) return buf[i].Slot;
            return -1;
        }

        /// <summary>背包指定槽位的耐久(无物品返回 -1)。</summary>
        private static int DurabilityAtSlot(SimEngine engine, int slot)
        {
            Span<ItemStackView> buf = stackalloc ItemStackView[ItemCore.MaxSlots];
            int n = engine.Items.CopyInventory(engine.Player, buf);
            for (int i = 0; i < n; i++)
                if (buf[i].Slot == slot) return buf[i].Durability;
            return -1;
        }

        /// <summary>统计指定格上的地面掉落物(物品 → 数量)。</summary>
        private static Dictionary<ushort, int> GroundAt(SimEngine engine, Cell cell)
        {
            var result = new Dictionary<ushort, int>();
            var ids = new EntityId[64];
            int n = engine.World.QueryInto<CompPosition, CompGroundItem>(ids);
            for (int i = 0; i < n; i++)
            {
                EntityId id = ids[i];
                if (engine.World.Get<CompPosition>(id).Cell != cell) continue;
                ref CompGroundItem ground = ref engine.World.Get<CompGroundItem>(id);
                result[ground.ItemId] = (result.TryGetValue(ground.ItemId, out int c) ? c : 0) + ground.Count;
            }
            return result;
        }

        [Fact]
        public void 仓廪_存入取出保留栈属性()
        {
            SimEngine engine = NewEngine();
            Cell cell = PlaceStorage(engine);
            ushort pick = engine.Content.ItemIdOf("item:stone_pickaxe");
            Assert.NotEqual((ushort)0, pick);
            engine.GrantItem(engine.Player, pick, 1);

            // 把耐久从模板 120 磨到 117,区分「原样搬运」与「按模板重建」。
            engine.Arena.Reset();
            var wear = new DurabilityWearPayload(pick, 3);
            engine.Bus.Publish(SimEvent.Directed(EventIds.DurabilityWearRequest, engine.Player,
                engine.Player, Fp32.Zero, engine.Arena.Alloc(wear)));
            int slot = SlotOf(engine, pick);
            Assert.InRange(slot, 0, ItemCore.MaxSlots - 1);
            Assert.Equal(117, DurabilityAtSlot(engine, slot));

            // 去掉存入时透传 stack.Durability(ItemCore.Storage.cs:109)或取回时透传
            // (ItemCore.Storage.cs:143),取回的耐久会变 0 → 下方 117 断言红。
            Assert.True(engine.ItemCore.TryStoreFromSlot(engine.Player, cell, slot));
            Assert.Equal(1, engine.ItemCore.StorageSlotUsed(cell));
            Assert.Equal(string.Empty, engine.ItemCore.LastStorageError);

            Assert.True(engine.ItemCore.TryTakeToPlayer(engine.Player, cell, out ushort got, out int count));
            Assert.Equal(pick, got);
            Assert.Equal(1, count);
            Assert.Equal(0, engine.ItemCore.StorageSlotUsed(cell));
            int back = SlotOf(engine, pick);
            Assert.True(back >= 0, "取回后背包里应有该工具");
            Assert.Equal(117, DurabilityAtSlot(engine, back));
        }

        private static readonly string[] FillItems =
        {
            "item:wood", "item:fiber", "item:clay", "item:coal", "item:flint", "item:feather",
            "item:egg", "item:apple", "item:berry", "item:carrot", "item:bread", "item:herb",
        };

        [Fact]
        public void 仓廪_满时拒绝并给理由()
        {
            SimEngine engine = NewEngine();
            Cell cell = PlaceStorage(engine);
            for (int i = 0; i < ItemCore.StorageSlotCapacity; i++)
            {
                ushort item = engine.Content.ItemIdOf(FillItems[i]);
                Assert.NotEqual((ushort)0, item);
                engine.GrantItem(engine.Player, item, 1);
                int slot = SlotOf(engine, item);
                Assert.True(engine.ItemCore.TryStoreFromSlot(engine.Player, cell, slot),
                    $"第 {i + 1} 组应存入成功");
            }
            Assert.Equal(ItemCore.StorageSlotCapacity, engine.ItemCore.StorageSlotUsed(cell));

            ushort extra = engine.Content.ItemIdOf("item:mushroom");
            Assert.NotEqual((ushort)0, extra);
            engine.GrantItem(engine.Player, extra, 1);
            int extraSlot = SlotOf(engine, extra);

            // 去掉 AddToStacks 的 maxSlots 上限(ItemCore.Inventory.cs:55)时第 13 组会
            // 返回 true → 本断言红;去掉 LastStorageError 赋值(ItemCore.Storage.cs:113)
            // 时错误为空 → 可读理由断言红。
            Assert.False(engine.ItemCore.TryStoreFromSlot(engine.Player, cell, extraSlot));
            Assert.Contains("满", engine.ItemCore.LastStorageError);
            Assert.Equal(ItemCore.StorageSlotCapacity, engine.ItemCore.StorageSlotUsed(cell));
            Assert.Equal(1, engine.Items.Count(engine.Player, extra)); // 拒绝时物品不丢
        }

        [Fact]
        public void 仓廪_拆除内容物落地()
        {
            SimEngine engine = NewEngine();
            Cell cell = PlaceStorage(engine);
            ushort wood = engine.Content.ItemIdOf("item:wood");
            ushort fiber = engine.Content.ItemIdOf("item:fiber");
            Assert.NotEqual((ushort)0, wood);
            Assert.NotEqual((ushort)0, fiber);

            engine.GrantItem(engine.Player, wood, 3);
            Assert.True(engine.ItemCore.TryStoreFromSlot(engine.Player, cell, SlotOf(engine, wood)));
            engine.GrantItem(engine.Player, fiber, 2);
            Assert.True(engine.ItemCore.TryStoreFromSlot(engine.Player, cell, SlotOf(engine, fiber)));
            Assert.Equal(2, engine.ItemCore.StorageSlotUsed(cell));

            engine.EnqueueCommand(new SimCommand(CommandIds.RemoveBlock, engine.Player, cell.X, cell.Y, 0));
            engine.Tick();

            // 去掉 OnStorageBlockChanged 的拆除分支(ItemCore.Storage.cs:188 BeginStorageDump)
            // 时仓廪表与内容物一起消失、地面无掉落 → 下方两条数量断言红。
            Assert.False(engine.ItemCore.HasStorageAt(cell));
            Dictionary<ushort, int> ground = GroundAt(engine, cell);
            Assert.Equal(3, ground.TryGetValue(wood, out int woodCount) ? woodCount : 0);
            Assert.Equal(2, ground.TryGetValue(fiber, out int fiberCount) ? fiberCount : 0);
        }

        [Fact]
        public void 仓廪_存档往返内容一致()
        {
            string root = TempRoot();
            try
            {
                SimEngine a = NewEngine(root);
                Cell cell = PlaceStorage(a);
                ushort wood = a.Content.ItemIdOf("item:wood");
                ushort clay = a.Content.ItemIdOf("item:clay");
                ushort coal = a.Content.ItemIdOf("item:coal");
                a.GrantItem(a.Player, wood, 4);
                Assert.True(a.ItemCore.TryStoreFromSlot(a.Player, cell, SlotOf(a, wood)));
                a.GrantItem(a.Player, clay, 2);
                Assert.True(a.ItemCore.TryStoreFromSlot(a.Player, cell, SlotOf(a, clay)));
                a.GrantItem(a.Player, coal, 7);
                Assert.True(a.ItemCore.TryStoreFromSlot(a.Player, cell, SlotOf(a, coal)));
                Assert.Equal(3, a.ItemCore.StorageSlotUsed(cell));
                Assert.True(a.SaveGame(1));

                var b = SimEngine.Create(DataDir(), 20261120, root);
                Assert.True(b.LoadGame(1), b.LastLoadError);
                b.WorldCore.EnsureLoaded(cell);

                // 去掉 WriteStorages/ReadStorages(ItemCore.Storage.cs:247/279)任一端,
                // 读档后 HasStorageAt=false 且槽位/数量归零 → 下方断言红。
                Assert.Equal(DomainWorld.BlockIds.Storage, b.WorldCore.GetBlock(cell));
                Assert.True(b.ItemCore.HasStorageAt(cell));
                Assert.Equal(3, b.ItemCore.StorageSlotUsed(cell));

                Span<ItemStackView> buf = stackalloc ItemStackView[ItemCore.StorageSlotCapacity];
                int n = b.ItemCore.CopyStorageInventory(cell, buf);
                var counts = new Dictionary<ushort, int>();
                for (int i = 0; i < n; i++)
                    counts[buf[i].ItemId] = (counts.TryGetValue(buf[i].ItemId, out int c) ? c : 0) + buf[i].Count;
                Assert.Equal(4, counts.TryGetValue(wood, out int w) ? w : 0);
                Assert.Equal(2, counts.TryGetValue(clay, out int cl) ? cl : 0);
                Assert.Equal(7, counts.TryGetValue(coal, out int co) ? co : 0);
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
