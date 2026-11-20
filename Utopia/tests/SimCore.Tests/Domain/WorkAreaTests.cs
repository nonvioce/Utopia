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
    /// <summary>B2a 工作区:创建/绑定/解绑、区域门控、上限、旧档缺字段、拆卸解绑、存档往返。</summary>
    public class WorkAreaTests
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
            => Path.Combine(Path.GetTempPath(), "utopia_b2a_workarea_" + Guid.NewGuid().ToString("N"));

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
                cell.X, cell.Y, DomainWorld.BlockIds.WorkArea));
            engine.Tick();
        }

        private static void Remove(SimEngine engine, Cell cell)
        {
            engine.EnqueueCommand(new SimCommand(CommandIds.RemoveBlock, engine.Player,
                cell.X, cell.Y, 0));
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
        public void 工作区_放置创建_绑定与解绑()
        {
            SimEngine engine = NewEngine();
            Cell cell = engine.World.Get<CompPosition>(engine.Player).Cell;
            Assert.True(TryFindGrassCell(engine, cell, 3, out cell));
            engine.GrantItem(engine.Player, engine.Content.ItemIdOf("item:workarea"), 1);
            Place(engine, cell);

            Assert.Equal(DomainWorld.BlockIds.WorkArea, engine.WorldCore.GetBlock(cell));
            Assert.Equal(1, engine.WorldCore.WorkAreaCount);
            Assert.True(engine.WorldCore.TryGetWorkAreaAt(cell, out DomainWorld.WorkAreaView area));
            Assert.Equal(engine.Player, area.Owner);
            Assert.Equal(DomainWorld.WorldCore.WorkAreaDefaultRadius, area.Radius);

            EntityId npc = engine.SpawnNpc(new Cell(cell.X + 1, cell.Y), NpcRoles.Farmer, 0);
            Assert.True(npc.IsValid);
            Assert.True(engine.WorldCore.TryBindTeammate(area.Id, npc));
            Assert.True(engine.WorldCore.HasWorkArea(npc));
            Assert.True(engine.WorldCore.IsCellInWorkAreaOf(npc, cell));

            Assert.True(engine.WorldCore.UnbindTeammate(npc));
            Assert.False(engine.WorldCore.HasWorkArea(npc));
            Assert.False(engine.WorldCore.IsCellInWorkAreaOf(npc, cell));
        }

        [Fact]
        public void 工作区_区域外目标被拒_跨区寻路不接()
        {
            SimEngine engine = NewEngine();
            Cell anchor = engine.World.Get<CompPosition>(engine.Player).Cell;
            Assert.True(engine.WorldCore.TryCreateWorkArea(anchor, engine.Player, out uint areaId));
            EntityId npc = engine.SpawnNpc(new Cell(anchor.X + 1, anchor.Y), NpcRoles.Farmer, 0);
            Assert.True(engine.WorldCore.TryBindTeammate(areaId, npc));

            Cell inside = new Cell(anchor.X + 2, anchor.Y);
            Cell outside = new Cell(anchor.X + DomainWorld.WorldCore.WorkAreaDefaultRadius + 5, anchor.Y);
            Assert.True(engine.WorldCore.IsCellInWorkAreaOf(npc, inside));
            Assert.False(engine.WorldCore.IsCellInWorkAreaOf(npc, outside));

            if (engine.World.Has<CompMovement>(npc))
            {
                engine.WorldCore.OnMoveTo(npc, outside);
                Assert.False(engine.WorldCore.HasPath(npc, out _), "跨工作区目标不应生成路径");
                engine.WorldCore.OnMoveTo(npc, inside);
                Assert.True(engine.WorldCore.HasPath(npc, out Cell goal));
                Assert.Equal(inside, goal);
            }
        }

        [Fact]
        public void 工作区_无工作区队友不自动生产()
        {
            SimEngine engine = NewEngine();
            Cell playerCell = engine.World.Get<CompPosition>(engine.Player).Cell;
            Assert.True(TryFindGrassCell(engine, playerCell, 6, out Cell cell));
            EntityId npc = engine.SpawnNpc(cell, NpcRoles.Farmer, 0);
            Assert.True(npc.IsValid);
            Assert.False(engine.WorldCore.HasWorkArea(npc));

            for (int i = 0; i < 200; i++) engine.Tick();
            Assert.Equal(0, engine.WorkAcceptedCount(npc));
        }

        [Fact]
        public void 工作区_区内目标被接受_与区域外对照()
        {
            SimEngine engine = NewEngine();
            Cell playerCell = engine.World.Get<CompPosition>(engine.Player).Cell;
            Assert.True(TryFindGrassCell(engine, playerCell, 4, out Cell cell));

            Assert.True(engine.WorldCore.TryCreateWorkArea(cell, engine.Player, out uint areaId));
            EntityId worker = engine.SpawnNpc(cell, NpcRoles.Farmer, 0);
            Assert.True(worker.IsValid);
            Assert.True(engine.WorldCore.TryBindTeammate(areaId, worker));

            // 对照:另一名农民不在任何工作区内。
            Assert.True(TryFindGrassCell(engine, new Cell(playerCell.X + 20, playerCell.Y), 6,
                out Cell controlCell));
            EntityId control = engine.SpawnNpc(controlCell, NpcRoles.Farmer, 1);
            Assert.True(control.IsValid);
            Assert.False(engine.WorldCore.HasWorkArea(control));

            for (int i = 0; i < 300; i++) engine.Tick();
            Assert.True(engine.WorkAcceptedCount(worker) > 0, "工作区内的农民应接活");
            Assert.Equal(0, engine.WorkAcceptedCount(control));
        }

        [Fact]
        public void 工作区_单存档上限与每区队友上限_拒绝且给出理由()
        {
            SimEngine engine = NewEngine();
            int max = DomainWorld.WorldCore.WorkAreaPerSaveMax;
            for (int i = 0; i < max; i++)
                Assert.True(engine.WorldCore.TryCreateWorkArea(new Cell(i * 40, 0), engine.Player,
                    out _));
            Assert.Equal(max, engine.WorldCore.WorkAreaCount);

            Assert.False(engine.WorldCore.TryCreateWorkArea(new Cell(999, 999), engine.Player, out _));
            Assert.Contains("单存档", engine.WorldCore.LastWorkAreaError);
            Assert.Equal(max, engine.WorldCore.WorkAreaCount);

            // 每区队友上限:4 名成功,第 5 名拒绝。
            Assert.True(engine.WorldCore.TryGetWorkAreaAt(new Cell(0, 0), out DomainWorld.WorkAreaView area));
            int mateMax = DomainWorld.WorldCore.WorkAreaTeammateMax;
            for (int i = 0; i < mateMax; i++)
            {
                EntityId npc = engine.SpawnNpc(new Cell(2 + i, 1), NpcRoles.Farmer, (byte)i);
                Assert.True(engine.WorldCore.TryBindTeammate(area.Id, npc), $"第 {i + 1} 名队友应绑定成功");
            }
            EntityId extra = engine.SpawnNpc(new Cell(10, 1), NpcRoles.Farmer, 9);
            Assert.False(engine.WorldCore.TryBindTeammate(area.Id, extra));
            Assert.Contains("上限", engine.WorldCore.LastWorkAreaError);
        }

        [Fact]
        public void 工作区_拆卸标记解绑全部队友()
        {
            SimEngine engine = NewEngine();
            Cell cell = engine.World.Get<CompPosition>(engine.Player).Cell;
            Assert.True(TryFindGrassCell(engine, cell, 3, out cell));
            engine.GrantItem(engine.Player, engine.Content.ItemIdOf("item:workarea"), 1);
            Place(engine, cell);
            Assert.True(engine.WorldCore.TryGetWorkAreaAt(cell, out DomainWorld.WorkAreaView area));

            EntityId a = engine.SpawnNpc(new Cell(cell.X + 1, cell.Y), NpcRoles.Farmer, 0);
            EntityId b = engine.SpawnNpc(new Cell(cell.X, cell.Y + 1), NpcRoles.Farmer, 1);
            Assert.True(engine.WorldCore.TryBindTeammate(area.Id, a));
            Assert.True(engine.WorldCore.TryBindTeammate(area.Id, b));

            Remove(engine, cell);
            Assert.Equal(0, engine.WorldCore.WorkAreaCount);
            Assert.False(engine.WorldCore.HasWorkArea(a));
            Assert.False(engine.WorldCore.HasWorkArea(b));
            Assert.False(engine.WorldCore.IsCellInWorkAreaOf(a, cell));
        }

        [Fact]
        public void 工作区_随存档往返()
        {
            string root = TempRoot();
            try
            {
                SimEngine a = NewEngine(root);
                Cell cell = a.World.Get<CompPosition>(a.Player).Cell;
                Assert.True(TryFindGrassCell(a, cell, 3, out cell));
                Assert.True(a.WorldCore.TryCreateWorkArea(cell, a.Player, out uint areaId));
                EntityId npc = a.SpawnNpc(new Cell(cell.X + 1, cell.Y), NpcRoles.Farmer, 0);
                Assert.True(a.WorldCore.TryBindTeammate(areaId, npc));
                Assert.True(a.SaveGame(1));

                var b = SimEngine.Create(DataDir(), 20261120, root);
                Assert.True(b.LoadGame(1), b.LastLoadError + " | " + string.Join(" | ", SimLog.Recent(8)));
                Assert.Equal(1, b.WorldCore.WorkAreaCount);
                Assert.True(b.WorldCore.TryGetWorkAreaOf(npc, out DomainWorld.WorkAreaView view));
                Assert.Equal(cell, view.Anchor);
                Assert.Equal(1, view.TeammateCount);
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        [Fact]
        public void 工作区_旧档缺work_areas按空()
        {
            string root = TempRoot();
            try
            {
                SimEngine a = NewEngine(root);
                Assert.True(a.WorldCore.TryCreateWorkArea(new Cell(5, 5), a.Player, out _));
                Assert.True(a.SaveGame(1));
                RewriteSave(root, world => world.Remove("work_areas"));

                var b = SimEngine.Create(DataDir(), 20261120, root);
                Assert.True(b.LoadGame(1), b.LastLoadError + " | " + string.Join(" | ", SimLog.Recent(8)));
                Assert.Equal(0, b.WorldCore.WorkAreaCount);
                Assert.False(b.WorldCore.TryGetWorkAreaAt(new Cell(5, 5), out _));
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
