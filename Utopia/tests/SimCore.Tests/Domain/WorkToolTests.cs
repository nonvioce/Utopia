using System;
using System.Collections.Generic;
using SimCore.Components;
using SimCore.Content;
using SimCore.Domain.ItemCore;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using Xunit;
using DomainWorld = SimCore.Domain.WorldCore;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// S3 工具供给:队友接采集目标前检查工具,缺则从工作区投放点领用(所有权可逆);
    /// 领不到不接活并发「缺工具」可见事件(同目标一次);耐久耗尽自动补领;
    /// 解绑/拆区时领用工具归还投放点或落地,不凭空消失。
    /// 每条用例注释写明「去掉哪段实现会红」。
    /// </summary>
    public class WorkToolTests
    {
        private static string DataDir()
            => System.IO.Path.GetFullPath(System.IO.Path.Combine(
                AppContext.BaseDirectory, "../../../../../data"));

        private static SimEngine NewEngine()
        {
            SimEngine engine = SimEngine.Create(DataDir(), 20261120);
            engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
            return engine;
        }

        private static Cell CellOf(SimEngine engine, EntityId id)
            => engine.World.Get<CompPosition>(id).Cell;

        private static bool TryFindGatherable(SimEngine engine, Cell center, int radius, out Cell found)
        {
            for (int r = 1; r <= radius; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        var c = new Cell(center.X + dx, center.Y + dy);
                        if (engine.Content.GatherableOfTerrain(engine.WorldCore.GetBlock(c)) == 0) continue;
                        found = c;
                        return true;
                    }
            found = default;
            return false;
        }

        /// <summary>找一块 12 格内没有采集物、且附近有草地的锚点(排除自然目标干扰)。</summary>
        private static Cell FindBareCell(SimEngine engine, Cell from)
        {
            for (int step = 40; step <= 800; step += 40)
            {
                var c = new Cell(from.X + step, from.Y);
                engine.WorldCore.EnsureLoaded(c);
                if (!TryFindGatherable(engine, c, 12, out _)
                    && TryFindGrassCell(engine, c, 2, out _)) return c;
            }
            return new Cell(from.X + 800, from.Y);
        }

        private static bool TryFindGrassCell(SimEngine engine, Cell center, int radius, out Cell found)
        {
            for (int r = 0; r <= radius; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        var c = new Cell(center.X + dx, center.Y + dy);
                        engine.WorldCore.EnsureLoaded(c);
                        if (engine.WorldCore.NaturalBase(c) != DomainWorld.BlockIds.Grass) continue;
                        if (engine.WorldCore.GetBlock(c) != DomainWorld.BlockIds.Grass) continue;
                        found = c;
                        return true;
                    }
            found = default;
            return false;
        }

        private static bool TryFindGrassNear(SimEngine engine, Cell center, int minR, int maxR,
            params Cell[] avoid)
        {
            for (int r = minR; r <= maxR; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        var c = new Cell(center.X + dx, center.Y + dy);
                        engine.WorldCore.EnsureLoaded(c);
                        bool skip = false;
                        for (int i = 0; i < avoid.Length; i++)
                            if (GridMath.Chebyshev(c, avoid[i]) <= 1) skip = true;
                        if (skip) continue;
                        if (engine.WorldCore.NaturalBase(c) != DomainWorld.BlockIds.Grass) continue;
                        if (engine.WorldCore.GetBlock(c) != DomainWorld.BlockIds.Grass) continue;
                        return true;
                    }
            return false;
        }

        /// <summary>在草地格上摆指定采集物(actor=0 跳过材料/距离校验)。</summary>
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

        private static int StorageCount(SimEngine engine, Cell cell, ushort itemId)
        {
            Span<ItemStackView> buf = stackalloc ItemStackView[ItemCore.StorageSlotCapacity];
            int n = engine.ItemCore.CopyStorageInventory(cell, buf);
            int total = 0;
            for (int i = 0; i < n && i < buf.Length; i++)
                if (buf[i].ItemId == itemId) total += buf[i].Count;
            return total;
        }

        private static int SlotOf(SimEngine engine, EntityId owner, ushort itemId)
        {
            Span<ItemStackView> buf = stackalloc ItemStackView[ItemCore.MaxSlots];
            int n = engine.Items.CopyInventory(owner, buf);
            for (int i = 0; i < n; i++)
                if (buf[i].ItemId == itemId) return buf[i].Slot;
            return -1;
        }

        /// <summary>玩家把 count 把镐存进仓廪(逐把 stack_size=1)。</summary>
        private static void StorePicks(SimEngine engine, Cell storageCell, ushort pick, int count)
        {
            for (int i = 0; i < count; i++)
            {
                engine.GrantItem(engine.Player, pick, 1);
                int slot = SlotOf(engine, engine.Player, pick);
                Assert.True(slot >= 0, "玩家背包里应有一把镐");
                Assert.True(engine.ItemCore.TryStoreFromSlot(engine.Player, storageCell, slot),
                    engine.ItemCore.LastStorageError);
            }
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

        /// <summary>把指定物品的耐久磨到只剩 target(模拟工具快坏)。</summary>
        private static void WearTo(SimEngine engine, EntityId owner, ushort itemId, int target)
        {
            int current = engine.Items.DurabilityOf(owner, itemId);
            Assert.True(current > target, $"当前耐久 {current} 应大于目标 {target}");
            engine.Arena.Reset();
            var wear = new DurabilityWearPayload(itemId, current - target);
            engine.Bus.Publish(SimEvent.Directed(EventIds.DurabilityWearRequest, owner, owner,
                Fp32.Zero, engine.Arena.Alloc(wear)));
            Assert.Equal(target, engine.Items.DurabilityOf(owner, itemId));
        }

        private static bool TickUntil(SimEngine engine, Func<bool> condition, int maxTicks)
        {
            for (int i = 0; i < maxTicks; i++)
            {
                engine.Tick();
                if (condition()) return true;
            }
            return false;
        }

        /// <summary>搭一块干净工作区:锚点 + 农民 + 可选仓廪投放点。返回队友。</summary>
        private static EntityId PrepareWorker(SimEngine engine, out Cell anchor, out uint areaId,
            out Cell npcCell, out Cell storageCell)
        {
            anchor = FindBareCell(engine, CellOf(engine, engine.Player));
            Assert.True(engine.WorldCore.TryCreateWorkArea(anchor, engine.Player, out areaId),
                engine.WorldCore.LastWorkAreaError);
            Assert.True(TryFindGrassCell(engine, anchor, 2, out npcCell),
                $"锚点附近应有草地 anchor={anchor} block={engine.WorldCore.GetBlock(anchor)} " +
                $"nat={engine.WorldCore.NaturalBase(anchor)}");
            EntityId npc = engine.SpawnNpc(npcCell, NpcRoles.Farmer, 0);
            Assert.True(npc.IsValid);
            Assert.True(engine.WorldCore.TryBindTeammate(areaId, npc));

            Assert.True(TryFindGrassNear(engine, anchor, 2, 8, npcCell), "工作区附近应有放仓廪的草地");
            storageCell = default;
            for (int dx = -8; dx <= 8 && storageCell == default; dx++)
                for (int dy = -8; dy <= 8 && storageCell == default; dy++)
                {
                    var c = new Cell(anchor.X + dx, anchor.Y + dy);
                    if (GridMath.Chebyshev(c, npcCell) <= 1) continue;
                    engine.WorldCore.EnsureLoaded(c);
                    if (engine.WorldCore.NaturalBase(c) != DomainWorld.BlockIds.Grass) continue;
                    if (engine.WorldCore.GetBlock(c) != DomainWorld.BlockIds.Grass) continue;
                    if (engine.WorldCore.IsCellInWorkAreaOf(npc, c) && PlaceStorageAt(engine, c))
                        storageCell = c;
                }
            Assert.NotEqual(default, storageCell);
            Assert.True(engine.SetWorkAreaDropoff(anchor, storageCell),
                engine.WorldCore.LastWorkAreaError);
            return npc;
        }

        /// <summary>在队友周围找一块草地放矿石(保证在采集距离/工作区内)。</summary>
        private static Cell PlaceOreNear(SimEngine engine, EntityId npc, params Cell[] avoid)
        {
            Cell npcCell = CellOf(engine, npc);
            for (int r = 1; r <= 3; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        var c = new Cell(npcCell.X + dx, npcCell.Y + dy);
                        bool skip = false;
                        for (int i = 0; i < avoid.Length; i++)
                            if (GridMath.Chebyshev(c, avoid[i]) <= 1) skip = true;
                        if (skip) continue;
                        if (PlaceGatherable(engine, c, "gatherable:ore_vein")) return c;
                    }
            Assert.Fail("队友附近找不到可放矿石的草地");
            return default;
        }

        [Fact]
        public void 工具_投放点有镐_队友能接矿石目标并消耗耐久()
        {
            SimEngine engine = NewEngine();
            EntityId npc = PrepareWorker(engine, out _, out _, out _, out Cell storage);
            ushort pick = engine.Content.ItemIdOf("item:stone_pickaxe");
            Assert.NotEqual((ushort)0, pick);
            StorePicks(engine, storage, pick, 1);
            Assert.Equal(1, StorageCount(engine, storage, pick));

            Cell ore = PlaceOreNear(engine, npc, storage);
            int gathered = 0;
            engine.Bus.Subscribe(EventIds.Gathered, (in SimEvent ev) =>
            {
                var p = engine.Arena.GetRef<GatherResultPayload>(ev.Payload);
                if (p.Actor == npc) gathered++;
            });

            // 去掉「接目标前从投放点领用工具」(AICore.Tool.TryAcquireToolForGather)时,
            // GatheringCore 会因无镐拒绝 → gathered=0、镐仍在仓廪 → 三条断言同时红。
            Assert.True(TickUntil(engine, () => gathered > 0, 600), "队友应接矿石目标并采出产物");
            Assert.Equal(0, StorageCount(engine, storage, pick)); // 所有权已转移给队友
            Assert.Equal(1, engine.Items.Count(npc, pick));
            // 每采一次磨 1 点(模板 120);耐久没掉说明领用/消耗链路没接上。
            Assert.Equal(119, engine.Items.DurabilityOf(npc, pick));
            Assert.NotEqual(ore, default);
        }

        [Fact]
        public void 工具_无镐_不接矿石目标并发缺工具提示()
        {
            SimEngine engine = NewEngine();
            EntityId npc = PrepareWorker(engine, out _, out _, out _, out Cell storage);
            ushort pick = engine.Content.ItemIdOf("item:stone_pickaxe");
            Cell ore = PlaceOreNear(engine, npc, storage);

            int notices = 0;
            int gathered = 0;
            engine.Bus.Subscribe(EventIds.WorkFailed, (in SimEvent ev) =>
            {
                var p = engine.Arena.GetRef<WorkFailedPayload>(ev.Payload);
                if (p.Worker != npc || p.Cell != ore) return;
                if (p.Reason == WorkFailureReasons.NoTool) notices++;
            });
            engine.Bus.Subscribe(EventIds.Gathered, (in SimEvent ev) =>
            {
                var p = engine.Arena.GetRef<GatherResultPayload>(ev.Payload);
                // 只统计目标格,避免把工作区内的天然灌木算进来(灌木无需工具,与本用例无关)。
                if (p.Actor == npc && p.Cell == ore) gathered++;
            });

            // 去掉「缺工具不接活」或「同目标只提示一次」任一段(AICore.Tool.NotifyMissingTool)
            // 时:要么 gathered>0(空手也接了活),要么 notices 被 60 tick 冷却反复放大 → 红。
            for (int i = 0; i < 400; i++) engine.Tick();
            Assert.Equal(0, gathered);
            Assert.Equal(1, notices);
            Assert.Equal(0, engine.Items.Count(npc, pick));
            Assert.Equal(0, StorageCount(engine, storage, pick));
        }

        [Fact]
        public void 工具_耐久耗尽后自动补领_无备用则不接活()
        {
            // A:手里镐只剩 1 点耐久,投放点有备用镐 → 打坏后自动补领继续干。
            SimEngine a = NewEngine();
            EntityId npcA = PrepareWorker(a, out _, out _, out _, out Cell storageA);
            ushort pick = a.Content.ItemIdOf("item:stone_pickaxe");
            StorePicks(a, storageA, pick, 1);
            a.GrantItem(npcA, pick, 1);
            WearTo(a, npcA, pick, 1);
            Cell ore1 = PlaceOreNear(a, npcA, storageA);
            Cell ore2 = PlaceOreNear(a, npcA, storageA, ore1);
            int gatheredA = 0;
            a.Bus.Subscribe(EventIds.Gathered, (in SimEvent ev) =>
            {
                var p = a.Arena.GetRef<GatherResultPayload>(ev.Payload);
                // 只统计目标矿格,避免把工作区内的天然灌木算进来。
                if (p.Actor == npcA && (p.Cell == ore1 || p.Cell == ore2)) gatheredA++;
            });

            // 去掉「耐久归零后再次领用」时,第二块矿没有工具 → gatheredA 停在 1 → 红;
            // 去掉领用时透传真实耐久,补领的镐会回到 120 而不是 119 → 耐久断言红。
            Assert.True(TickUntil(a, () => gatheredA >= 2, 900), "打坏后应从投放点补领并继续采集");
            Assert.Equal(0, StorageCount(a, storageA, pick));
            Assert.Equal(1, a.Items.Count(npcA, pick));
            Assert.Equal(119, a.Items.DurabilityOf(npcA, pick));

            // B:没有备用 → 第一把打坏后不接第二块矿,且只提示一次缺工具。
            SimEngine b = NewEngine();
            EntityId npcB = PrepareWorker(b, out _, out _, out _, out Cell storageB);
            b.GrantItem(npcB, pick, 1);
            WearTo(b, npcB, pick, 1);
            Cell oreB1 = PlaceOreNear(b, npcB, storageB);
            Cell oreB2 = PlaceOreNear(b, npcB, storageB, oreB1);
            int gatheredB = 0;
            int noticesB = 0;
            b.Bus.Subscribe(EventIds.Gathered, (in SimEvent ev) =>
            {
                var p = b.Arena.GetRef<GatherResultPayload>(ev.Payload);
                // 只统计目标矿格,避免把工作区内的天然灌木算进来。
                if (p.Actor == npcB && (p.Cell == oreB1 || p.Cell == oreB2)) gatheredB++;
            });
            b.Bus.Subscribe(EventIds.WorkFailed, (in SimEvent ev) =>
            {
                var p = b.Arena.GetRef<WorkFailedPayload>(ev.Payload);
                if (p.Worker != npcB || p.Reason != WorkFailureReasons.NoTool) return;
                if (p.Cell == oreB2) noticesB++;
            });
            for (int i = 0; i < 500; i++) b.Tick();
            Assert.Equal(1, gatheredB);
            Assert.Equal(0, b.Items.Count(npcB, pick));
            Assert.Equal(1, noticesB);
            Assert.NotEqual(oreB1, default);
            Assert.NotEqual(oreB2, default);
        }

        [Fact]
        public void 工具_解绑或拆区后领用工具归还或落地()
        {
            SimEngine engine = NewEngine();
            EntityId npc = PrepareWorker(engine, out Cell anchor, out uint areaId, out _, out Cell storage);
            ushort pick = engine.Content.ItemIdOf("item:stone_pickaxe");
            StorePicks(engine, storage, pick, 1);
            PlaceOreNear(engine, npc, storage);
            int gathered = 0;
            engine.Bus.Subscribe(EventIds.Gathered, (in SimEvent ev) =>
            {
                var p = engine.Arena.GetRef<GatherResultPayload>(ev.Payload);
                if (p.Actor == npc) gathered++;
            });
            Assert.True(TickUntil(engine, () => gathered > 0, 600), "先领用工具并采集");
            Assert.Equal(1, engine.Items.Count(npc, pick));
            Assert.Equal(0, StorageCount(engine, storage, pick));

            // 解绑:领走的工具必须回到投放点,不能留在队友身上、更不能消失。
            // 去掉 ItemCore.Tool.ValidateBorrowedTools 的归还分支时,仓廪为 0 且队友仍持有 → 红。
            Assert.True(engine.UnbindNpcFromWorkArea(npc));
            for (int i = 0; i < 3; i++) engine.Tick();
            Assert.Equal(0, engine.Items.Count(npc, pick));
            Assert.Equal(1, StorageCount(engine, storage, pick));

            // 重新绑定、再领用一次,然后拆区:工具同样归还投放点(装不下才落地)。
            Assert.True(engine.WorldCore.TryBindTeammate(areaId, npc));
            Cell ore2 = PlaceOreNear(engine, npc, storage);
            Assert.NotEqual(ore2, default);
            gathered = 0;
            Assert.True(TickUntil(engine, () => gathered > 0, 600), "重新绑定后应再次领用");
            Assert.Equal(1, engine.Items.Count(npc, pick));
            Assert.Equal(0, StorageCount(engine, storage, pick));

            Assert.Equal(1, engine.WorldCore.RemoveWorkAreaAt(anchor));
            for (int i = 0; i < 3; i++) engine.Tick();
            Assert.Equal(0, engine.Items.Count(npc, pick));
            int returned = StorageCount(engine, storage, pick)
                            + (GroundAt(engine, CellOf(engine, npc)).TryGetValue(pick, out int g) ? g : 0);
            Assert.Equal(1, returned);
        }
    }
}
