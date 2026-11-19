using System;
using System.IO;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.World;
using Xunit;
using DomainWorld = SimCore.Domain.WorldCore;

namespace SimCore.Tests.Domain
{
    /// <summary>火把/床/栅栏/弓:方块放置、栅栏阻挡、弓的射程与弹药配置。</summary>
    public class M5BorrowedItemsTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static SimEngine NewEngine(ulong seed = 20261101)
        {
            SimEngine engine = SimEngine.Create(DataDir(), seed);
            engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
            return engine;
        }

        /// <summary>玩家周围找一块可放置的空草地(距离 ≤ 3)。</summary>
        private static Cell FindFreeCell(SimEngine engine, Cell center, int maxDistance = 3)
        {
            for (int dy = -maxDistance; dy <= maxDistance; dy++)
                for (int dx = -maxDistance; dx <= maxDistance; dx++)
                {
                    var c = new Cell(center.X + dx, center.Y + dy);
                    if (c.X == center.X && c.Y == center.Y) continue;
                    if (!engine.WorldCore.IsCellLoaded(c)) continue;
                    if (engine.WorldCore.TryGetOverride(c, out _)) continue;
                    ushort block = engine.WorldCore.GetBlock(c);
                    if (block != DomainWorld.BlockIds.Grass) continue;
                    return c;
                }
            return default;
        }

        [Fact]
        public void 火把床栅栏_可放置_仅栅栏阻挡移动()
        {
            SimEngine engine = NewEngine();
            EntityId player = engine.Player;
            Cell center = engine.World.Get<CompPosition>(player).Cell;

            Assert.False(DomainWorld.WorldCore.IsBlocked(DomainWorld.BlockIds.Torch));
            Assert.False(DomainWorld.WorldCore.IsBlocked(DomainWorld.BlockIds.Bed));
            Assert.True(DomainWorld.WorldCore.IsBlocked(DomainWorld.BlockIds.Fence));

            AssertPlaced(engine, player, center, "item:torch", DomainWorld.BlockIds.Torch);
            AssertPlaced(engine, player, center, "item:bed", DomainWorld.BlockIds.Bed);
            AssertPlaced(engine, player, center, "item:fence", DomainWorld.BlockIds.Fence);
        }

        private static void AssertPlaced(SimEngine engine, EntityId player, Cell center, string item,
            ushort expectedBlock)
        {
            Cell cell = FindFreeCell(engine, center);
            Assert.NotEqual(int.MinValue, cell.X);
            ushort itemId = engine.Content.ItemIdOf(item);
            Assert.NotEqual(0, itemId);

            engine.GrantItem(player, itemId, 1);
            engine.EnqueueCommand(new SimCommand(CommandIds.PlaceBlock, player, cell.X, cell.Y, expectedBlock));
            engine.Tick();

            Assert.Equal(expectedBlock, engine.WorldCore.GetBlock(cell));
        }

        [Fact]
        public void 弓_远程射程与箭消耗配置()
        {
            SimEngine engine = NewEngine();
            ContentDB content = engine.Content;

            ushort bowId = content.ItemIdOf("item:bow");
            Assert.NotEqual(0, bowId);
            Assert.True(content.TryGetItem(bowId, out ItemDto bow));
            Assert.Equal(8, bow.AttackRange);
            Assert.Equal(content.ItemIdOf("item:arrow"), bow.AmmoItem);

            // 近战武器不受影响:射程 1、无弹药。
            Assert.True(content.TryGetItem(content.ItemIdOf("item:iron_sword"), out ItemDto sword));
            Assert.Equal(1, sword.AttackRange);
            Assert.Equal(0, sword.AmmoItem);
        }
    }
}
