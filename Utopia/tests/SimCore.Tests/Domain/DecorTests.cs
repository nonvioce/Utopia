using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;
using SimCore.Components;
using SimCore.Content;
using SimCore.Domain.WorldCore;
using SimCore.Infra;
using SimCore.Save;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// N-012a 装饰物:N-012a 注册表校验、放置/旋转/移除、存档往返。
    /// 装饰为纯表现层,不参与碰撞;每格同层只允许一件,1×2 旋转交换宽高。
    /// </summary>
    public class DecorTests
    {
        private static string DataDir() => TestSim.DataDir();

        // ==================== 注册表校验 ====================

        private static string CopyDataToTemp()
        {
            string src = DataDir();
            string dst = Path.Combine(Path.GetTempPath(), "utopia_decor_test_" + Guid.NewGuid().ToString("N"));
            CopyDir(src, dst);
            return dst;
        }

        private static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string file in Directory.GetFiles(src))
                File.Copy(file, Path.Combine(dst, Path.GetFileName(file)), overwrite: true);
            foreach (string dir in Directory.GetDirectories(src))
                CopyDir(dir, Path.Combine(dst, Path.GetFileName(dir)));
        }

        private static void TryDelete(string dir)
        {
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            }
            catch (IOException)
            {
                // 清理失败不影响断言
            }
        }

        /// <summary>改 decor.json 里指定 id 的一行(数组根)。</summary>
        private static void ModifyDecor(string dataDir, string id, Action<JsonObject> mutate)
        {
            string path = Path.Combine(dataDir, "decor", "decor.json");
            JsonArray rows = JsonNode.Parse(File.ReadAllText(path))!.AsArray();
            bool found = false;
            foreach (JsonNode? node in rows)
            {
                if (node is not JsonObject obj) continue;
                if (obj["id"]?.GetValue<string>() != id) continue;
                mutate(obj);
                found = true;
                break;
            }
            Assert.True(found, $"decor.json 中找不到 {id}");
            File.WriteAllText(path, rows.ToJsonString());
        }

        [Fact]
        public void 注册表_十件装饰_句柄连续且尺寸合法()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);
            Assert.Equal(10, db.DecorCount);
            for (ushort h = 1; h <= 10; h++)
                Assert.True(db.TryGetDecor(h, out _), $"句柄 {h} 应有装饰");
            Assert.False(db.TryGetDecor(11, out _));

            Assert.True(db.TryGetDecor(db.DecorIdOf("decor:wood_bench"), out DecorDto bench));
            Assert.Equal(1, bench.SizeW);
            Assert.Equal(2, bench.SizeH);
            Assert.True(bench.Rotatable);
            Assert.True(db.TryGetDecor(db.DecorIdOf("decor:flower_bed"), out DecorDto bed));
            Assert.False(bed.Rotatable);
            Assert.True(db.TryGetDecor(db.DecorIdOf("decor:torch"), out DecorDto torch));
            Assert.True(torch.HasLight);
        }

        [Fact]
        public void 注册表_缺id必须报错()
        {
            string data = CopyDataToTemp();
            try
            {
                ModifyDecor(data, "decor:torch", obj => obj.Remove("id"));
                ContentDB db = ContentDB.Load(data);
                Assert.Contains(db.Errors, e => e.Contains("字段 id 缺失"));
            }
            finally
            {
                TryDelete(data);
            }
        }

        [Fact]
        public void 注册表_尺寸非法必须报错()
        {
            string data = CopyDataToTemp();
            try
            {
                ModifyDecor(data, "decor:torch", obj => obj["size"] = "3x3");
                ContentDB db = ContentDB.Load(data);
                Assert.Contains(db.Errors, e => e.Contains("size 非法"));
            }
            finally
            {
                TryDelete(data);
            }
        }

        [Fact]
        public void 注册表_rotatable与art_directional冲突必须报错()
        {
            string data = CopyDataToTemp();
            try
            {
                // torch 的 art.directional = true,把 rotatable 改成 false 构成冲突
                ModifyDecor(data, "decor:torch", obj => obj["rotatable"] = false);
                ContentDB db = ContentDB.Load(data);
                Assert.Contains(db.Errors, e => e.Contains("不一致"));
            }
            finally
            {
                TryDelete(data);
            }
        }

        // ==================== 放置 / 旋转 / 移除 ====================

        private static Cell Near(SimEngine engine, int dx, int dy)
        {
            Cell p = TestSim.PlayerCell(engine);
            return new Cell(p.X + dx, p.Y + dy);
        }

        private static ushort DecorRef(SimEngine engine, string id)
        {
            ushort refId = engine.Content.DecorIdOf(id);
            Assert.NotEqual((ushort)0, refId);
            return refId;
        }

        private static void PlaceDecor(SimEngine engine, Cell cell, string id, byte rotation)
        {
            ushort refId = DecorRef(engine, id);
            engine.WorldCore.EnsureLoaded(cell);
            TestSim.Directed(engine, EventIds.DecorPlaceRequest, default, engine.Player,
                new DecorPlacePayload(cell, refId, rotation, engine.Player));
        }

        private static void RotateDecor(SimEngine engine, Cell cell, byte rotation)
            => TestSim.Directed(engine, EventIds.DecorRotateRequest, default, engine.Player,
                new DecorRotatePayload(cell, rotation, engine.Player));

        private static void RemoveDecor(SimEngine engine, Cell cell)
            => TestSim.Directed(engine, EventIds.DecorRemoveRequest, default, engine.Player,
                new DecorRemovePayload(cell, engine.Player));

        [Fact]
        public void 放置_成功且可查询到锚点与朝向()
        {
            SimEngine engine = TestSim.NewEngine();
            Cell cell = Near(engine, 1, 0);
            PlaceDecor(engine, cell, "decor:torch", 0);

            Assert.Equal(1, engine.WorldCore.DecorCount);
            Assert.True(engine.WorldCore.TryGetDecorAt(cell, out WorldCore.DecorPlacement placement));
            Assert.Equal(cell, placement.Anchor);
            Assert.Equal(DecorRef(engine, "decor:torch"), placement.DecorRef);
            Assert.Equal(0, placement.Rotation);
        }

        [Fact]
        public void 放置_同格重复放置被拒绝()
        {
            SimEngine engine = TestSim.NewEngine();
            Cell cell = Near(engine, 1, 0);
            PlaceDecor(engine, cell, "decor:torch", 0);
            PlaceDecor(engine, cell, "decor:torch", 0);

            // 第二件必须被丢弃:数量仍为 1,朝向未被覆盖
            Assert.Equal(1, engine.WorldCore.DecorCount);
            Assert.True(engine.WorldCore.TryGetDecorAt(cell, out WorldCore.DecorPlacement placement));
            Assert.Equal(0, placement.Rotation);
        }

        [Fact]
        public void 放置_与方块同格叠放允许()
        {
            SimEngine engine = TestSim.NewEngine();
            Cell cell = Near(engine, 1, 0);
            TestSim.PlaceBlock(engine, cell, BlockIds.PlacedStone);
            PlaceDecor(engine, cell, "decor:flower_bed", 0);

            Assert.Equal(BlockIds.PlacedStone, engine.WorldCore.GetBlock(cell));
            Assert.Equal(1, engine.WorldCore.DecorCount);
            Assert.True(engine.WorldCore.TryGetDecorAt(cell, out _));
        }

        [Fact]
        public void 旋转_1x2交换宽高()
        {
            SimEngine engine = TestSim.NewEngine();
            Cell anchor = Near(engine, 0, 1);
            PlaceDecor(engine, anchor, "decor:wood_bench", 0);
            Cell down = new Cell(anchor.X, anchor.Y + 1);
            Assert.True(engine.WorldCore.TryGetDecorAt(down, out _)); // 竖放占两格

            RotateDecor(engine, anchor, 1);

            Assert.True(engine.WorldCore.TryGetDecorAt(anchor, out WorldCore.DecorPlacement placement));
            Assert.Equal(1, placement.Rotation);
            Cell right = new Cell(anchor.X + 1, anchor.Y);
            Assert.True(engine.WorldCore.TryGetDecorAt(right, out _)); // 横放占右格
            Assert.False(engine.WorldCore.TryGetDecorAt(down, out _)); // 原下格已释放
        }

        [Fact]
        public void 旋转_1x1不改变footprint()
        {
            SimEngine engine = TestSim.NewEngine();
            Cell anchor = Near(engine, 1, 0);
            PlaceDecor(engine, anchor, "decor:torch", 0);
            RotateDecor(engine, anchor, 3);

            Assert.Equal(1, engine.WorldCore.DecorCount);
            Assert.True(engine.WorldCore.TryGetDecorAt(anchor, out WorldCore.DecorPlacement placement));
            Assert.Equal(3, placement.Rotation);
            Assert.False(engine.WorldCore.TryGetDecorAt(new Cell(anchor.X + 1, anchor.Y), out _));
            Assert.False(engine.WorldCore.TryGetDecorAt(new Cell(anchor.X, anchor.Y + 1), out _));
        }

        [Fact]
        public void 旋转_四次回到原朝向()
        {
            SimEngine engine = TestSim.NewEngine();
            Cell anchor = Near(engine, 0, 1);
            PlaceDecor(engine, anchor, "decor:wood_bench", 0);
            Cell down = new Cell(anchor.X, anchor.Y + 1);

            RotateDecor(engine, anchor, 1);
            RotateDecor(engine, anchor, 2);
            RotateDecor(engine, anchor, 3);
            RotateDecor(engine, anchor, 0);

            Assert.True(engine.WorldCore.TryGetDecorAt(anchor, out WorldCore.DecorPlacement placement));
            Assert.Equal(0, placement.Rotation);
            Assert.Equal(anchor, placement.Anchor);
            Assert.Equal(DecorRef(engine, "decor:wood_bench"), placement.DecorRef);
            Assert.True(engine.WorldCore.TryGetDecorAt(down, out _));
            Assert.False(engine.WorldCore.TryGetDecorAt(new Cell(anchor.X + 1, anchor.Y), out _));
        }

        [Fact]
        public void 移除_整件消失()
        {
            SimEngine engine = TestSim.NewEngine();
            Cell anchor = Near(engine, 0, 1);
            PlaceDecor(engine, anchor, "decor:wood_bench", 0);

            // 按 footprint 内非锚点格也能定位整件
            RemoveDecor(engine, new Cell(anchor.X, anchor.Y + 1));

            Assert.Equal(0, engine.WorldCore.DecorCount);
            Assert.False(engine.WorldCore.TryGetDecorAt(anchor, out _));
            Assert.False(engine.WorldCore.TryGetDecorAt(new Cell(anchor.X, anchor.Y + 1), out _));
        }

        // ==================== 存档 ====================

        [Fact]
        public void 存档往返_装饰id坐标朝向数量全等()
        {
            string root = Path.Combine(Path.GetTempPath(), "utopia_decor_save_" + Guid.NewGuid().ToString("N"));
            try
            {
                var a = SimEngine.Create(DataDir(), 515151, root);
                a.StartNewGame(new Cell(0, 0), new Cell(24, 0), 0, 0);
                Cell bench = Near(a, 0, 1);
                Cell torch = Near(a, 2, 2);
                PlaceDecor(a, bench, "decor:wood_bench", 1);
                PlaceDecor(a, torch, "decor:torch", 3);

                var before = new List<WorldCore.DecorPlacement>();
                a.WorldCore.CopyDecorPlacements(before);
                Assert.Equal(2, before.Count);
                Assert.True(a.SaveGame(1));

                var b = SimEngine.Create(DataDir(), 515151, root);
                Assert.True(b.LoadGame(1));
                var after = new List<WorldCore.DecorPlacement>();
                b.WorldCore.CopyDecorPlacements(after);

                Assert.Equal(before.Count, after.Count);
                for (int i = 0; i < before.Count; i++)
                {
                    Assert.Equal(before[i].Anchor, after[i].Anchor);
                    Assert.Equal(before[i].DecorRef, after[i].DecorRef);
                    Assert.Equal(before[i].Rotation, after[i].Rotation);
                }
            }
            finally
            {
                TryDelete(root);
            }
        }

        [Fact]
        public void 旧档_缺装饰层等于空集合且不报错()
        {
            var engine = SimEngine.Create(DataDir(), 515151);
            var meta = new JsonObject { ["tick"] = 0UL, ["world_seed"] = 515151UL, ["player"] = 0u };
            var root = new JsonObject { ["version"] = 2, ["meta"] = meta };

            engine.LoadSave(new SaveReader(root));

            Assert.Equal(0, engine.WorldCore.DecorCount);
        }
    }
}
