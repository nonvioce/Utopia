using System;
using System.Collections.Generic;
using SimCore.Components;
using SimCore.Content;
using SimCore.Domain.ItemCore;
using SimCore.Infra;
using SimCore.World;
using Xunit;
using DomainWorld = SimCore.Domain.WorldCore;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// S2 投放点 + 采集投递:投放点优先 → 队友背包 → 落地 + StorageFull(限频);
    /// 拆投放点/拆工作区后引用失效且不崩。每条用例注释写明「去掉哪段实现会红」。
    /// </summary>
    public class WorkDeliveryTests
    {
        private static string DataDir()
            => System.IO.Path.GetFullPath(System.IO.Path.Combine(
                AppContext.BaseDirectory, "../../../../../data"));

        private static SimEngine NewEngine()
        {
            SimEngine engine = SimEngine.Create(DataDir(), 20261121);
            engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
            return engine;
        }

        private static Cell CellOf(SimEngine engine, EntityId id)
            => engine.World.Get<CompPosition>(id).Cell;

        /// <summary>找一棵旁边有草地的采集物(保证队友能站在邻格采集)。</summary>
        private static bool TryFindGatherable(SimEngine engine, Cell center, int radius, out Cell found)
        {
            for (int r = 1; r <= radius; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        var c = new Cell(center.X + dx, center.Y + dy);
                        engine.WorldCore.EnsureLoaded(c);
                        if (engine.Content.GatherableOfTerrain(engine.WorldCore.GetBlock(c)) == 0) continue;
                        if (!HasGrassNeighbor(engine, c)) continue;
                        found = c;
                        return true;
                    }
            found = default;
            return false;
        }

        private static bool HasGrassNeighbor(SimEngine engine, Cell cell)
        {
            var offsets = new[] { new Cell(1, 0), new Cell(-1, 0), new Cell(0, 1), new Cell(0, -1) };
            for (int i = 0; i < offsets.Length; i++)
            {
                Cell n = cell + offsets[i];
                engine.WorldCore.EnsureLoaded(n);
                if (engine.WorldCore.GetBlock(n) == DomainWorld.BlockIds.Grass) return true;
            }
            return false;
        }

        private static bool TryFindGrassNear(SimEngine engine, Cell center, int minR, int maxR,
            Cell avoid, out Cell found)
        {
            for (int r = minR; r <= maxR; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        var c = new Cell(center.X + dx, center.Y + dy);
                        engine.WorldCore.EnsureLoaded(c);
                        if (c == avoid) continue;
                        if (engine.WorldCore.GetBlock(c) != DomainWorld.BlockIds.Grass) continue;
                        found = c;
                        return true;
                    }
            found = default;
            return false;
        }

        /// <summary>系统行为在草地上摆一棵采集物(actor=0 跳过材料/距离校验)。</summary>
        private static bool PlaceGatherable(SimEngine engine, Cell cell, string id)
        {
            ushort gid = engine.Content.GatherableIdOf(id);
            if (gid == 0 || !engine.Content.TryGetGatherable(gid, out GatherableDto dto)) return false;
            engine.WorldCore.EnsureLoaded(cell);
            if (engine.WorldCore.GetBlock(cell) != DomainWorld.BlockIds.Grass) return false;
            TestSim.Directed(engine, EventIds.BlockChangeRequest, default, default,
                new DomainWorld.BlockChangePayload(cell, dto.TerrainId,
                    DomainWorld.BlockActions.Place, default));
            return engine.WorldCore.GetBlock(cell) == dto.TerrainId;
        }

        /// <summary>系统行为放置仓廪(不依赖玩家距离/材料)。</summary>
        private static bool PlaceStorageAt(SimEngine engine, Cell cell)
        {
            engine.WorldCore.EnsureLoaded(cell);
            TestSim.Directed(engine, EventIds.BlockChangeRequest, default, default,
                new DomainWorld.BlockChangePayload(cell, DomainWorld.BlockIds.Storage,
                    DomainWorld.BlockActions.Place, default));
            return engine.WorldCore.GetBlock(cell) == DomainWorld.BlockIds.Storage
                   && engine.ItemCore.HasStorageAt(cell);
        }

        private static void RemoveBlockAt(SimEngine engine, Cell cell)
        {
            TestSim.Directed(engine, EventIds.BlockChangeRequest, default, default,
                new DomainWorld.BlockChangePayload(cell, DomainWorld.BlockIds.Air,
                    DomainWorld.BlockActions.Remove, default));
        }

        /// <summary>直接对指定格发一次采集请求,返回产出物品与数量(0 = 未产出)。</summary>
        private static (ushort ItemId, int Qty) GatherOnce(SimEngine engine, EntityId npc, Cell cell)
        {
            ushort item = 0;
            int qty = 0;
            engine.Bus.Subscribe(EventIds.Gathered, (in SimEvent ev) =>
            {
                var p = engine.Arena.GetRef<GatherResultPayload>(ev.Payload);
                if (p.Actor != npc) return;
                item = p.ItemId;
                qty = p.Qty;
            });
            TestSim.Directed(engine, EventIds.GatherRequest, npc, npc,
                new GatherPayload(cell, GatherPayload.AutoTool));
            return (item, qty);
        }

        private static int StorageCount(SimEngine engine, Cell cell, ushort itemId)
        {
            Span<ItemStackView> buf = stackalloc ItemStackView[ItemCore.StorageSlotCapacity];
            int n = engine.ItemCore.CopyStorageInventory(cell, buf);
            int total = 0;
            for (int i = 0; i < n && i < buf.Length; i++)
                if (buf[i].ItemId == itemId) total += buf[i].Count;
            return total;
        }

        private static Dictionary<ushort, int> GroundAt(SimEngine engine, Cell cell)
        {
            var result = new Dictionary<ushort, int>();
            var ids = new EntityId[128];
            int n = engine.World.QueryInto<CompPosition, CompGroundItem>(ids);
            for (int i = 0; i < n; i++)
            {
                EntityId id = ids[i];
                if (engine.World.Get<CompPosition>(id).Cell != cell) continue;
                ref CompGroundItem ground = ref engine.World.Get<CompGroundItem>(id);
                result[ground.ItemId] = (result.TryGetValue(ground.ItemId, out int c) ? c : 0)
                                        + ground.Count;
            }
            return result;
        }

        [Fact]
        public void 投递_产出进工作区投放点_不进队友背包()
        {
            SimEngine engine = NewEngine();
            Assert.True(TryFindGatherable(engine, CellOf(engine, engine.Player), 8, out Cell tree),
                "出生点附近应有可采集物");
            Assert.True(HasGrassNeighbor(engine, tree));
            Cell npcCell = tree + new Cell(1, 0);
            EntityId npc = engine.SpawnNpc(npcCell, NpcRoles.Farmer, 0);
            Assert.True(npc.IsValid);
            Assert.True(engine.WorldCore.TryCreateWorkArea(tree, engine.Player, out uint areaId));
            Assert.True(engine.WorldCore.TryBindTeammate(areaId, npc));

            Assert.True(TryFindGrassNear(engine, tree, 2, 8, tree, out Cell storageCell),
                "工作区附近应有可放仓廪的草地");
            Assert.True(PlaceStorageAt(engine, storageCell), "仓廪应放置成功");
            Assert.True(engine.SetWorkAreaDropoff(tree, storageCell), engine.WorldCore.LastWorkAreaError);
            Assert.True(engine.WorldCore.TryGetDropoffCell(npc, out Cell resolved));
            Assert.Equal(storageCell, resolved);

            // 去掉 0x160 目标入账前的投放点分支(ItemCore.Delivery.cs)时,产出会进队友背包、
            // 仓廪为 0 → 下方「背包 0 / 仓廪 qty」两条断言同时红。
            (ushort item, int qty) = GatherOnce(engine, npc, tree);
            Assert.True(qty > 0, "采集应产出物品");
            Assert.Equal(0, engine.Items.Count(npc, item));
            Assert.Equal(qty, StorageCount(engine, storageCell, item));
        }

        [Fact]
        public void 投递_无投放点退回背包()
        {
            SimEngine engine = NewEngine();
            Assert.True(TryFindGatherable(engine, CellOf(engine, engine.Player), 8, out Cell tree));
            Assert.True(HasGrassNeighbor(engine, tree));
            EntityId npc = engine.SpawnNpc(tree + new Cell(1, 0), NpcRoles.Farmer, 0);
            Assert.True(npc.IsValid);
            Assert.True(engine.WorldCore.TryCreateWorkArea(tree, engine.Player, out uint areaId));
            Assert.True(engine.WorldCore.TryBindTeammate(areaId, npc));

            // 去掉「投放点缺失 → 回退背包」分支(把无投放点也当成功吞掉)时 qty 会丢 → 红。
            (ushort item, int qty) = GatherOnce(engine, npc, tree);
            Assert.True(qty > 0, "采集应产出物品");
            Assert.Equal(qty, engine.Items.Count(npc, item));
        }

        [Fact]
        public void 投递_无投放点且背包满_落地并发可见事件()
        {
            SimEngine engine = NewEngine();
            Assert.True(TryFindGatherable(engine, CellOf(engine, engine.Player), 8, out Cell tree));
            Assert.True(HasGrassNeighbor(engine, tree));
            Cell npcCell = tree + new Cell(1, 0);
            EntityId npc = engine.SpawnNpc(npcCell, NpcRoles.Farmer, 0);
            Assert.True(npc.IsValid);
            Assert.True(TryFindGrassNear(engine, npcCell, 1, 2, tree, out Cell tree2),
                "队友 2 格内应有草地放第二棵树");
            Assert.True(PlaceGatherable(engine, tree2, "gatherable:apple_tree"));

            // 填满背包(农民自带 3 堆种子):工具 stack_size=1,正好补满剩余槽位。
            Span<ItemStackView> buf = stackalloc ItemStackView[ItemCore.MaxSlots];
            int used = engine.Items.CopyInventory(npc, buf);
            ushort pick = engine.Content.ItemIdOf("item:stone_pickaxe");
            Assert.NotEqual((ushort)0, pick);
            Assert.True(engine.GrantItem(npc, pick, ItemCore.MaxSlots - used));
            Assert.Equal(ItemCore.MaxSlots, engine.Items.CopyInventory(npc, buf));

            int notices = 0;
            engine.Bus.Subscribe(EventIds.StorageFull, (in SimEvent _) => notices++);

            // 去掉「背包满 → 地面掉落 + 0x1F1」时 ground 为空且 notices=0 → 红;
            // 去掉限频(同目标同 tick 只提示一次)时第二次采集会让 notices=2 → 红。
            (ushort item, int qty) = GatherOnce(engine, npc, tree);
            Assert.True(qty > 0, "采集应产出物品");
            Assert.Equal(0, engine.Items.Count(npc, item));
            Assert.True(GroundAt(engine, npcCell).TryGetValue(item, out int groundQty));
            Assert.True(groundQty >= qty, "背包满时产出应落在地面");
            Assert.Equal(1, notices);

            (ushort item2, int qty2) = GatherOnce(engine, npc, tree2);
            Assert.True(qty2 > 0);
            Assert.Equal(1, notices); // 同一目标限频:不刷屏
        }

        [Fact]
        public void 投递_拆投放点或拆工作区后引用失效且不崩()
        {
            SimEngine engine = NewEngine();
            Assert.True(TryFindGatherable(engine, CellOf(engine, engine.Player), 8, out Cell anchor));
            Assert.True(HasGrassNeighbor(engine, anchor));
            Cell npcCell = anchor + new Cell(1, 0);
            EntityId npc = engine.SpawnNpc(npcCell, NpcRoles.Farmer, 0);
            Assert.True(npc.IsValid);
            Assert.True(engine.WorldCore.TryCreateWorkArea(anchor, engine.Player, out uint areaId));
            Assert.True(engine.WorldCore.TryBindTeammate(areaId, npc));
            Assert.True(TryFindGrassNear(engine, anchor, 2, 8, anchor, out Cell storageCell));
            Assert.True(PlaceStorageAt(engine, storageCell));
            Assert.True(engine.SetWorkAreaDropoff(anchor, storageCell));

            (ushort item, int qty) = GatherOnce(engine, npc, anchor);
            Assert.True(qty > 0);
            Assert.Equal(qty, StorageCount(engine, storageCell, item));

            // 拆投放点:引用必须失效,下一次采集退回背包(不指向已拆仓廪、不崩)。
            RemoveBlockAt(engine, storageCell);
            Assert.False(engine.ItemCore.HasStorageAt(storageCell));
            Assert.False(engine.TryGetWorkAreaDropoff(anchor, out _));
            Assert.True(TryFindGrassNear(engine, npcCell, 1, 2, anchor, out Cell tree2));
            Assert.True(PlaceGatherable(engine, tree2, "gatherable:apple_tree"));
            (ushort item2, int qty2) = GatherOnce(engine, npc, tree2);
            Assert.True(qty2 > 0);
            Assert.Equal(qty2, engine.Items.Count(npc, item2));

            // 先证明绑定期间队友确实会接活(否则下面的 0 是空过)。
            Assert.True(TryFindGrassNear(engine, anchor, 3, 6, anchor, out Cell tree3));
            Assert.True(PlaceGatherable(engine, tree3, "gatherable:apple_tree"));
            int requests = 0;
            engine.Bus.SubscribeDirected(EventIds.GatherRequest, npc, (in SimEvent _) => requests++);
            for (int i = 0; i < 300 && requests == 0; i++) engine.Tick();
            Assert.True(requests > 0, "绑定工作区时队友应接采集活");

            // 拆工作区:绑定清空,后续不再接活,也不崩。
            Assert.Equal(1, engine.WorldCore.RemoveWorkAreaAt(anchor));
            Assert.False(engine.WorldCore.HasWorkArea(npc));
            requests = 0;
            Assert.True(TryFindGrassNear(engine, anchor, 3, 6, anchor, out Cell tree4));
            Assert.True(PlaceGatherable(engine, tree4, "gatherable:apple_tree"));
            for (int i = 0; i < 150; i++) engine.Tick();
            Assert.Equal(0, requests);
        }
    }
}
