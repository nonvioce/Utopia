using System;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using SimCore.Components;
using SimCore.Infra;
using SimCore.Save;
using SimCore.World;
using Xunit;
using DomainWorld = SimCore.Domain.WorldCore;

namespace SimCore.Tests.Domain
{
    /// <summary>B1 常加载区块:真实模拟接入、失败可证伪、配额/存档边界。</summary>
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

        private static string TempRoot()
            => Path.Combine(Path.GetTempPath(), "utopia_b1_loadmark_" + Guid.NewGuid().ToString("N"));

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

        private static bool TryFindGrassInChunk(SimEngine engine, ChunkPos cp, out Cell found)
        {
            engine.WorldCore.EnsureLoaded(cp.Origin());
            for (int y = cp.Y * ChunkPos.Size; y < (cp.Y + 1) * ChunkPos.Size; y++)
                for (int x = cp.X * ChunkPos.Size; x < (cp.X + 1) * ChunkPos.Size; x++)
                {
                    var c = new Cell(x, y);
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

        private static void RewriteSave(string root, Action<JsonObject> mutate)
        {
            string metaPath = Path.Combine(root, "slot1", "meta.json");
            JsonObject doc = JsonNode.Parse(File.ReadAllText(metaPath))!.AsObject();
            doc.Remove("checksum");
            mutate(((JsonObject)doc["world"]!)!);
            var backend = new JsonFileBackend(root);
            backend.Write(1, Encoding.UTF8.GetBytes(doc.ToJsonString()), Array.Empty<byte>(),
                SaveSystem.SchemaVersion);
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
        public void 加载标记_走远后玩家区块与标记区块不同_常加载仍被tick()
        {
            SimEngine engine = NewEngine();
            Cell cell = engine.World.Get<CompPosition>(engine.Player).Cell;
            Assert.True(TryFindGrassCell(engine, cell, 3, out cell));
            engine.GrantItem(engine.Player, engine.Content.ItemIdOf("item:loadmark"), 1);

            Place(engine, cell);
            engine.Tick();
            ulong before = engine.WorldCore.PinnedChunkLastTick(cell.ToChunk());
            Assert.True(before > 0);

            Cell spawn = engine.World.Get<CompPosition>(engine.Player).Cell;
            Assert.True(engine.DebugTeleportPlayer(new Cell(cell.X + 200, cell.Y)));
            Cell now = engine.World.Get<CompPosition>(engine.Player).Cell;
            Assert.NotEqual(cell.ToChunk(), now.ToChunk()); // 确有离开
            Assert.NotEqual(spawn.ToChunk(), now.ToChunk());

            for (int i = 0; i < 3; i++) engine.Tick();
            Assert.True(engine.WorldCore.IsChunkPinned(cell.ToChunk()));
            Assert.True(engine.WorldCore.PinnedChunkLastTick(cell.ToChunk()) > before);
            Assert.True(engine.WorldCore.IsCellSimulated(cell));
        }

        [Fact]
        public void 加载标记_常加载机器继续模拟_未常加载对照机器暂停()
        {
            SimEngine engine = NewEngine();
            Cell playerCell = engine.World.Get<CompPosition>(engine.Player).Cell;
            ChunkPos markedChunk = new ChunkPos(playerCell.ToChunk().X + 10, playerCell.ToChunk().Y);
            Assert.True(TryFindGrassInChunk(engine, markedChunk, out Cell markCell));

            var machineCell = new Cell(markedChunk.X * ChunkPos.Size + 16,
                markedChunk.Y * ChunkPos.Size + 16);
            if (machineCell == markCell) machineCell = new Cell(machineCell.X + 1, machineCell.Y);
            ChunkPos controlChunk = new ChunkPos(markedChunk.X, markedChunk.Y + 10);
            var controlCell = new Cell(controlChunk.X * ChunkPos.Size + 16,
                controlChunk.Y * ChunkPos.Size + 16);
            engine.WorldCore.EnsureLoaded(controlCell);

            ushort smelter = engine.Content.MachineIdOf("machine:smelter");
            ushort ore = engine.Content.ItemIdOf("item:stone_ore");
            uint markedMachine = engine.Auto.DebugAddMachine(smelter, machineCell, engine.Player);
            uint controlMachine = engine.Auto.DebugAddMachine(smelter, controlCell, engine.Player);
            Assert.NotEqual(0u, markedMachine);
            Assert.NotEqual(0u, controlMachine);
            Assert.True(engine.Auto.DebugInsert(markedMachine, ore, 2));
            Assert.True(engine.Auto.DebugInsert(controlMachine, ore, 2));

            // 对照前提:两台机器都在模拟距离外,均不产出。
            for (int i = 0; i < 120; i++) engine.Tick();
            Assert.Equal(0, engine.Auto.OutputCount(markedMachine));
            Assert.Equal(0, engine.Auto.OutputCount(controlMachine));

            // 把标记放进机器所在区块,再回到出生点(必须真的走远)。
            Assert.True(engine.DebugTeleportPlayer(markCell));
            engine.GrantItem(engine.Player, engine.Content.ItemIdOf("item:loadmark"), 1);
            Place(engine, markCell);
            Assert.True(engine.WorldCore.IsChunkPinned(markedChunk));
            int baseline = engine.Auto.OutputCount(markedMachine);

            Assert.True(engine.DebugTeleportPlayer(playerCell));
            Assert.NotEqual(markedChunk, engine.World.Get<CompPosition>(engine.Player).Cell.ToChunk());

            for (int i = 0; i < 120; i++) engine.Tick();
            Assert.True(engine.Auto.OutputCount(markedMachine) > baseline,
                "常加载区块内的机器应继续模拟");
            Assert.Equal(0, engine.Auto.OutputCount(controlMachine)); // 同样条件、未常加载 = 暂停
        }

        [Fact]
        public void 加载标记_每玩家上限四_超限拒绝且给出理由()
        {
            SimEngine engine = NewEngine();
            ushort item = engine.Content.ItemIdOf("item:loadmark");
            Assert.NotEqual(0, item);
            engine.GrantItem(engine.Player, item, 8);

            int max = DomainWorld.WorldCore.LoadMarkMax;
            Assert.Equal(4, max); // 单机单存档单人:单一上限 4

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
            Assert.Contains("加载标记已达上限 4", engine.WorldCore.LastLoadMarkError);
        }

        [Fact]
        public void 加载标记_单存档总数上限四_跨玩家共享()
        {
            SimEngine engine = NewEngine();
            int max = DomainWorld.WorldCore.LoadMarkMax;
            // 两名玩家各占 2 个,合计达到单存档上限 4。
            for (int owner = 0; owner < 2; owner++)
            {
                var id = EntityId.FromParts(1000 + owner, 1);
                for (int i = 0; i < 2; i++)
                {
                    var cp = new ChunkPos(10 + owner * 5 + i, 40);
                    Assert.True(engine.WorldCore.DebugPinChunk(cp.Origin(), id));
                }
            }
            Assert.Equal(max, engine.WorldCore.PinnedChunkCount);

            var extraOwner = EntityId.FromParts(2000, 1);
            Assert.False(engine.WorldCore.DebugPinChunk(new ChunkPos(40, 40).Origin(), extraOwner));
            Assert.Contains("加载标记已达上限 4", engine.WorldCore.LastLoadMarkError);
            Assert.Equal(max, engine.WorldCore.PinnedChunkCount);
        }

        [Fact]
        public void 常加载_无有效玩家_只模拟常加载集合()
        {
            // L2 回归:无有效玩家时不得退化为全图模拟,否则「队友只在工作区内干活」会失效。
            SimEngine engine = SimEngine.Create(DataDir(), 20261120);
            Assert.False(engine.Player.IsValid);
            var pinned = new ChunkPos(20, 20);
            var owner = EntityId.FromParts(1000, 1);
            Assert.True(engine.WorldCore.DebugPinChunk(pinned.Origin(), owner));

            Assert.True(engine.WorldCore.IsCellSimulated(pinned.Origin()), "常加载集合应继续模拟");
            Assert.False(engine.WorldCore.IsCellSimulated(new Cell(0, 0)), "无玩家时普通格不应模拟");
            Assert.False(engine.WorldCore.IsCellSimulated(new Cell(400, 400)));
        }

        [Fact]
        public void 加载标记_同区块重复放置拒绝()
        {
            SimEngine engine = NewEngine();
            var cp = new ChunkPos(20, 20);
            Assert.True(engine.WorldCore.DebugPinChunk(cp.Origin(), engine.Player));
            Assert.False(engine.WorldCore.DebugPinChunk(new Cell(cp.X * 32 + 1, cp.Y * 32 + 1),
                engine.Player));
            Assert.Contains("已是常加载", engine.WorldCore.LastLoadMarkError);
            Assert.Equal(1, engine.WorldCore.PinnedChunkCount);
        }

        [Fact]
        public void 加载标记_常加载集合随存档往返_含高位owner()
        {
            string root = TempRoot();
            try
            {
                SimEngine a = NewEngine(root);
                Cell cell = a.World.Get<CompPosition>(a.Player).Cell;
                Assert.True(TryFindGrassCell(a, cell, 3, out cell));
                a.GrantItem(a.Player, a.Content.ItemIdOf("item:loadmark"), 1);
                Place(a, cell);
                var highOwner = EntityId.FromParts(7, 200); // generation 高位置位:值 > int.MaxValue
                Assert.True(a.WorldCore.DebugPinChunk(new ChunkPos(30, 30).Origin(), highOwner));
                Assert.True(a.SaveGame(1));

                var b = SimEngine.Create(DataDir(), 20261120, root);
                Assert.True(b.LoadGame(1));
                Assert.True(b.WorldCore.IsChunkPinned(cell.ToChunk()));
                Assert.True(b.WorldCore.IsChunkPinned(new ChunkPos(30, 30)));
                Assert.Equal(2, b.WorldCore.PinnedChunkCount);
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        [Fact]
        public void 加载标记_旧档缺pinned_chunks按空集合()
        {
            string root = TempRoot();
            try
            {
                SimEngine a = NewEngine(root);
                Assert.True(a.WorldCore.DebugPinChunk(new ChunkPos(30, 30).Origin(), a.Player));
                Assert.True(a.SaveGame(1));
                RewriteSave(root, world => world.Remove("pinned_chunks"));

                var b = SimEngine.Create(DataDir(), 20261120, root);
                Assert.True(b.LoadGame(1), b.LastLoadError + " | " + string.Join(" | ", SimLog.Recent(8)));
                Assert.Equal(0, b.WorldCore.PinnedChunkCount);
                Assert.False(b.WorldCore.IsChunkPinned(new ChunkPos(30, 30)));
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        [Fact]
        public void 加载标记_读档跳过无效owner_不进集合不占配额()
        {
            // L3 回归:owner=0 / generation=0(未使用槽位)的坏条目不得占常加载配额。
            string root = TempRoot();
            try
            {
                SimEngine a = NewEngine(root);
                Assert.True(a.SaveGame(1));
                uint valid = EntityId.FromParts(1000, 1).Value; // 合法 owner:index=1000, generation=1
                RewriteSave(root, world =>
                {
                    world["pinned_chunks"] = new JsonArray
                    {
                        new JsonObject { ["x"] = 11, ["y"] = 11, ["owner"] = 0u }, // 无效:owner=0
                        new JsonObject { ["x"] = 12, ["y"] = 12, ["owner"] = 7u }, // 无效:generation=0
                        new JsonObject { ["x"] = 21, ["y"] = 21, ["owner"] = valid },
                        new JsonObject { ["x"] = 22, ["y"] = 22, ["owner"] = valid },
                        new JsonObject { ["x"] = 23, ["y"] = 23, ["owner"] = valid },
                    };
                });

                var b = SimEngine.Create(DataDir(), 20261120, root);
                Assert.True(b.LoadGame(1), b.LastLoadError + " | " + string.Join(" | ", SimLog.Recent(8)));
                Assert.Equal(3, b.WorldCore.PinnedChunkCount);
                Assert.False(b.WorldCore.IsChunkPinned(new ChunkPos(11, 11)), "owner=0 的条目不应进入常加载集合");
                Assert.False(b.WorldCore.IsChunkPinned(new ChunkPos(12, 12)), "generation=0 的条目不应进入常加载集合");
                Assert.True(b.WorldCore.IsChunkPinned(new ChunkPos(21, 21)));
                Assert.True(b.WorldCore.IsChunkPinned(new ChunkPos(22, 22)));
                Assert.True(b.WorldCore.IsChunkPinned(new ChunkPos(23, 23)));

                // 不占配额:只剩 1 个空位,第 4 个仍能放下(def pin 与放置走同一配额校验)。
                Assert.True(b.WorldCore.DebugPinChunk(new ChunkPos(30, 30).Origin(), new EntityId(valid)));
                Assert.Equal(DomainWorld.WorldCore.LoadMarkMax, b.WorldCore.PinnedChunkCount);
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        [Fact]
        public void 加载标记_畸形pinned_chunks条目跳过_合法条目保留()
        {
            string root = TempRoot();
            try
            {
                SimEngine a = NewEngine(root);
                Assert.True(a.SaveGame(1));
                RewriteSave(root, world =>
                {
                    world["pinned_chunks"] = new JsonArray
                    {
                        new JsonObject { ["x"] = "bad", ["y"] = 0, ["owner"] = 1 },
                        new JsonObject { ["y"] = 0, ["owner"] = 1 },
                        new JsonObject { ["x"] = 5, ["y"] = 5, ["owner"] = "bad" },
                        new JsonObject { ["x"] = 6, ["y"] = 6 },
                        new JsonObject { ["x"] = 7, ["y"] = 7, ["owner"] = 3355443203u },
                        new JsonObject { ["x"] = 7, ["y"] = 7, ["owner"] = 1 },
                    };
                });

                var b = SimEngine.Create(DataDir(), 20261120, root);
                Assert.True(b.LoadGame(1), b.LastLoadError + " | " + string.Join(" | ", SimLog.Recent(8)));
                Assert.Equal(1, b.WorldCore.PinnedChunkCount);
                Assert.True(b.WorldCore.IsChunkPinned(new ChunkPos(7, 7)));
                Assert.False(b.WorldCore.IsChunkPinned(new ChunkPos(0, 0)));
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
