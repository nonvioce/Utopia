using System;
using System.IO;
using SimCore.Components;
using SimCore.Infra;
using SimCore.World;
using Xunit;
using DomainWorld = SimCore.Domain.WorldCore;

namespace SimCore.Tests.Domain
{
    /// <summary>B1 常加载区块 v0:放置/拆除维护集合、走远仍 tick、存档往返、每玩家上限。</summary>
    public class LoadMarkTests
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

        private static bool TryFindGrassCell(SimEngine engine, Cell center, int radius, out Cell found)
        {
            for (int r = 0; r <= radius; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        var c = new Cell(center.X + dx, center.Y + dy);
                        if (engine.WorldCore.NaturalBase(c) != DomainWorld.BlockIds.Grass) continue;
                        if (engine.WorldCore.GetBlock(c) != DomainWorld.BlockIds.Grass) continue;
                        found = c;
                        return true;
                    }
            found = default;
            return false;
        }

        private static void Place(SimEngine engine, Cell cell)
        {
            engine.EnqueueCommand(new SimCommand(CommandIds.PlaceBlock, engine.Player,
                cell.X, cell.Y, DomainWorld.BlockIds.LoadMark));
            engine.Tick();
        }

        [Fact]
        public void 加载标记_放置加入集合_拆除移出集合()
        {
            SimEngine engine = NewEngine();
            Cell cell = engine.World.Get<CompPosition>(engine.Player).Cell;
            Assert.True(TryFindGrassCell(engine, cell, 3, out cell));

            ushort item = engine.Content.ItemIdOf("item:loadmark");
            Assert.NotEqual(0, item);
            engine.GrantItem(engine.Player, item, 1);

            Place(engine, cell);
            Assert.Equal(DomainWorld.BlockIds.LoadMark, engine.WorldCore.GetBlock(cell));
            Assert.True(engine.WorldCore.IsChunkPinned(cell.ToChunk()));
            Assert.Equal(1, engine.WorldCore.PinnedChunkCount);

            engine.EnqueueCommand(new SimCommand(CommandIds.RemoveBlock, engine.Player,
                cell.X, cell.Y, 0));
            engine.Tick();
            Assert.False(engine.WorldCore.IsChunkPinned(cell.ToChunk()));
            Assert.Equal(0, engine.WorldCore.PinnedChunkCount);
        }

        [Fact]
        public void 加载标记_玩家走远后区块仍被tick()
        {
            SimEngine engine = NewEngine();
            Cell cell = engine.World.Get<CompPosition>(engine.Player).Cell;
            Assert.True(TryFindGrassCell(engine, cell, 3, out cell));
            engine.GrantItem(engine.Player, engine.Content.ItemIdOf("item:loadmark"), 1);

            Place(engine, cell);
            engine.Tick(); // 放置后先让模拟循环访问一次,再记录基准
            ulong before = engine.WorldCore.PinnedChunkLastTick(cell.ToChunk());
            Assert.True(before > 0);

            Assert.True(engine.DebugTeleportPlayer(new Cell(cell.X + 200, cell.Y)));
            for (int i = 0; i < 3; i++) engine.Tick();

            Assert.True(engine.WorldCore.IsChunkPinned(cell.ToChunk()));
            Assert.True(engine.WorldCore.PinnedChunkLastTick(cell.ToChunk()) > before);
        }

        [Fact]
        public void 加载标记_每玩家上限四_超限拒绝且给出理由()
        {
            SimEngine engine = NewEngine();
            ushort item = engine.Content.ItemIdOf("item:loadmark");
            Assert.NotEqual(0, item);
            engine.GrantItem(engine.Player, item, 8);

            int max = DomainWorld.WorldCore.LoadMarkPerPlayerMax;
            Assert.Equal(4, max);
            Assert.Equal(16, DomainWorld.WorldCore.LoadMarkPerSaveMax);

            for (int i = 0; i < max; i++)
            {
                var center = new Cell(i * 32 + 16, 16);
                engine.WorldCore.EnsureLoaded(center);
                Assert.True(TryFindGrassCell(engine, center, 6, out Cell c));
                Assert.True(engine.DebugTeleportPlayer(c));
                Place(engine, c);
                Assert.Equal(DomainWorld.BlockIds.LoadMark, engine.WorldCore.GetBlock(c));
            }
            Assert.Equal(max, engine.WorldCore.PinnedChunkCount);

            var extraCenter = new Cell(max * 32 + 16, 16);
            engine.WorldCore.EnsureLoaded(extraCenter);
            Assert.True(TryFindGrassCell(engine, extraCenter, 6, out Cell extra));
            Assert.True(engine.DebugTeleportPlayer(extra));
            Place(engine, extra);

            Assert.Equal(max, engine.WorldCore.PinnedChunkCount);
            Assert.NotEqual(DomainWorld.BlockIds.LoadMark, engine.WorldCore.GetBlock(extra));
            Assert.Contains("每玩家", engine.WorldCore.LastLoadMarkError);
        }

        [Fact]
        public void 加载标记_常加载集合随存档往返()
        {
            string root = Path.Combine(Path.GetTempPath(), "utopia_b1_loadmark_" + Guid.NewGuid().ToString("N"));
            try
            {
                SimEngine a = NewEngine(root);
                Cell cell = a.World.Get<CompPosition>(a.Player).Cell;
                Assert.True(TryFindGrassCell(a, cell, 3, out cell));
                a.GrantItem(a.Player, a.Content.ItemIdOf("item:loadmark"), 1);
                Place(a, cell);
                Assert.True(a.WorldCore.IsChunkPinned(cell.ToChunk()));
                Assert.True(a.SaveGame(1));

                var b = SimEngine.Create(DataDir(), 20261120, root);
                Assert.True(b.LoadGame(1));
                Assert.True(b.WorldCore.IsChunkPinned(cell.ToChunk()));
                Assert.Equal(1, b.WorldCore.PinnedChunkCount);
                Assert.Equal(DomainWorld.BlockIds.LoadMark, b.WorldCore.GetBlock(cell));
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
