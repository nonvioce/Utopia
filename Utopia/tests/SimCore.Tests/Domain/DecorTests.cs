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
        public void 注册表_二十二件装饰_句柄连续且尺寸合法()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);
            Assert.Equal(22, db.DecorCount);
            for (ushort h = 1; h <= 22; h++)
                Assert.True(db.TryGetDecor(h, out _), $"句柄 {h} 应有装饰");
            Assert.False(db.TryGetDecor(23, out _));

            Assert.True(db.TryGetDecor(db.DecorIdOf("decor:wood_bench"), out DecorDto bench));
            Assert.Equal(1, bench.SizeW);
            Assert.Equal(2, bench.SizeH);
            Assert.True(bench.Rotatable);
            Assert.True(db.TryGetDecor(db.DecorIdOf("decor:flower_bed"), out DecorDto bed));
            Assert.False(bed.Rotatable);
            Assert.True(db.TryGetDecor(db.DecorIdOf("decor:torch"), out DecorDto torch));
            Assert.True(torch.HasLight);
            // 第二批:分类 theme_town + 两种 light 件
            Assert.True(db.TryGetDecor(db.DecorIdOf("decor:market_stall"), out DecorDto stall));
            Assert.Equal(DecorCategories.ThemeTown, stall.Category);
            Assert.Equal("town_market", stall.Theme);
            Assert.Equal(2, stall.SizeH);
            Assert.True(db.TryGetDecor(db.DecorIdOf("decor:candlestick"), out DecorDto candle));
            Assert.True(candle.HasLight);
            Assert.True(db.TryGetDecor(db.DecorIdOf("decor:hanging_lamp"), out DecorDto lamp));
            Assert.True(lamp.HasLight);
        }

        [Fact]
        public void 注册表_二十二件装饰_theme合法且sort唯一()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);
            var allowedThemes = new HashSet<string>
            {
                "none", "town_market", "town_temple", "town_farm",
            };
            var sorts = new HashSet<int>();
            int themed = 0;
            for (ushort h = 1; h <= db.DecorCount; h++)
            {
                Assert.True(db.TryGetDecor(h, out DecorDto dto), $"句柄 {h} 应有装饰");
                Assert.Contains(dto.Theme, allowedThemes);
                Assert.True(sorts.Add(dto.Sort), $"sort 重复:{dto.Sort}({dto.StringId})");
                if (dto.Theme != "none") themed++;
            }
            Assert.Equal(5, themed);
        }

        [Fact]
        public void 主题筛选_按theme返回正确子集()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);
            var rows = new List<DecorDto>();

            Assert.Equal(2, db.CopyDecorByTheme("town_market", rows));
            Assert.All(rows, d => Assert.Equal("town_market", d.Theme));
            Assert.Contains(rows, d => d.StringId == "decor:market_stall");
            Assert.Contains(rows, d => d.StringId == "decor:wine_flag");

            Assert.Equal(2, db.CopyDecorByTheme("town_temple", rows));
            Assert.All(rows, d => Assert.Equal("town_temple", d.Theme));
            Assert.Contains(rows, d => d.StringId == "decor:notice_post");
            Assert.Contains(rows, d => d.StringId == "decor:stone_lion");

            Assert.Equal(1, db.CopyDecorByTheme("town_farm", rows));
            Assert.Equal("decor:bridge_rail", rows[0].StringId);

            // 精确匹配:none 是剩余 17 件;未知主题返回空集合。
            Assert.Equal(17, db.CopyDecorByTheme("none", rows));
            Assert.Equal(0, db.CopyDecorByTheme("town_unknown", rows));
            Assert.Empty(rows);
        }

        [Fact]
        public void 分类_按category统计与名称映射()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);
            var counts = new Dictionary<byte, int>();
            for (ushort h = 1; h <= db.DecorCount; h++)
            {
                Assert.True(db.TryGetDecor(h, out DecorDto dto), $"句柄 {h} 应有装饰");
                counts.TryGetValue(dto.Category, out int n);
                counts[dto.Category] = n + 1;
            }

            // 数据层固定分布:功能 7 / 观赏 8 / 通用主题 2 / 镇子主题 5。
            // 删掉 ParseDecorRow 的 category 解析(全部落 0)或改错枚举,这里立刻红。
            Assert.Equal(7, counts[DecorCategories.Functional]);
            Assert.Equal(8, counts[DecorCategories.Decorative]);
            Assert.Equal(2, counts[DecorCategories.Theme]);
            Assert.Equal(5, counts[DecorCategories.ThemeTown]);

            // Name ↔ TryParse 必须往返一致,否则 GDScript 栏位按字符串筛不到。
            foreach (byte category in new[]
            {
                DecorCategories.Functional, DecorCategories.Decorative,
                DecorCategories.Theme, DecorCategories.ThemeTown,
            })
            {
                string name = DecorCategories.Name(category);
                Assert.True(DecorCategories.TryParse(name, out byte back), name);
                Assert.Equal(category, back);
            }
        }

        [Fact]
        public void 发光件_至少三件且光参数在合法范围()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);
            var lightIds = new HashSet<string>();
            var lightPerCategory = new Dictionary<byte, int>();
            for (ushort h = 1; h <= db.DecorCount; h++)
            {
                Assert.True(db.TryGetDecor(h, out DecorDto dto), $"句柄 {h} 应有装饰");
                if (!dto.HasLight) continue;
                lightIds.Add(dto.StringId);
                lightPerCategory.TryGetValue(dto.Category, out int n);
                lightPerCategory[dto.Category] = n + 1;
                // light 存在时三个字段必须齐全且在解析器声明的范围内。
                Assert.InRange(dto.LightRadius, 1, 8);
                Assert.InRange(dto.LightEnergy, 1, 100);
            }

            // 火把/烛台/挂灯必须发光(任务书点名);石灯笼也带光,故实际 ≥3。
            // 删掉 ParseDecorLight 后 HasLight 全为 false,这里立即红。
            Assert.Contains("decor:torch", lightIds);
            Assert.Contains("decor:candlestick", lightIds);
            Assert.Contains("decor:hanging_lamp", lightIds);
            Assert.True(lightIds.Count >= 3, $"发光件只有 {lightIds.Count} 件");
            Assert.Equal(4, lightIds.Count);

            // 每个分类的发光件数落在 0..3:功能 3(火把/烛台/挂灯)、
            // 观赏 1(石灯笼)、主题两分类各 0。
            foreach (int n in lightPerCategory.Values)
                Assert.InRange(n, 0, 3);
            Assert.Equal(3, lightPerCategory[DecorCategories.Functional]);
            Assert.Equal(1, lightPerCategory[DecorCategories.Decorative]);
            Assert.False(lightPerCategory.ContainsKey(DecorCategories.ThemeTown));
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

        [Fact]
        public void 注册表_handle缺失必须报错()
        {
            string data = CopyDataToTemp();
            try
            {
                ModifyDecor(data, "decor:torch", obj => obj.Remove("handle"));
                ContentDB db = ContentDB.Load(data);
                Assert.Contains(db.Errors, e => e.Contains("handle 缺失或越界"));
            }
            finally
            {
                TryDelete(data);
            }
        }

        [Fact]
        public void 注册表_句柄不连续必须报错()
        {
            string data = CopyDataToTemp();
            try
            {
                // torch 原为 1,改成 50 → 1..49 出现空洞。
                ModifyDecor(data, "decor:torch", obj => obj["handle"] = 50);
                ContentDB db = ContentDB.Load(data);
                Assert.Contains(db.Errors, e => e.Contains("句柄不连续"));
            }
            finally
            {
                TryDelete(data);
            }
        }

        [Fact]
        public void 注册表_数组混入非对象行必须报错而不抛异常()
        {
            string data = CopyDataToTemp();
            try
            {
                string path = Path.Combine(data, "decor", "decor.json");
                JsonArray rows = JsonNode.Parse(File.ReadAllText(path))!.AsArray();
                rows.Add("not-an-object");
                File.WriteAllText(path, rows.ToJsonString());
                ContentDB db = ContentDB.Load(data);
                Assert.Contains(db.Errors, e => e.Contains("装饰行必须为对象"));
            }
            finally
            {
                TryDelete(data);
            }
        }

        [Fact]
        public void 注册表_根既非对象也非数组必须报错()
        {
            string data = CopyDataToTemp();
            try
            {
                File.WriteAllText(Path.Combine(data, "decor", "decor.json"), "\"oops\"");
                ContentDB db = ContentDB.Load(data);
                Assert.Contains(db.Errors, e => e.Contains("装饰根必须为对象或对象数组"));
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
            ushort torch = DecorRef(engine, "decor:torch");
            PlaceDecor(engine, cell, "decor:torch", 0);
            // 第二件换 id(花坛也是合法朝向 0):若被接受会覆盖锚点 → DecorRef 变化。
            PlaceDecor(engine, cell, "decor:flower_bed", 0);

            // 第二件必须被丢弃:数量仍为 1,原火把未被覆盖
            Assert.Equal(1, engine.WorldCore.DecorCount);
            Assert.True(engine.WorldCore.TryGetDecorAt(cell, out WorldCore.DecorPlacement placement));
            Assert.Equal(torch, placement.DecorRef);
            Assert.Equal(0, placement.Rotation);
        }

        private static void PlaceUnknown(SimEngine engine, Cell cell, ushort decorRef)
            => TestSim.Directed(engine, EventIds.DecorPlaceRequest, default, engine.Player,
                new DecorPlacePayload(cell, decorRef, 0, engine.Player));

        [Fact]
        public void 放置_未知句柄被拒绝()
        {
            SimEngine engine = TestSim.NewEngine();
            Cell cell = Near(engine, 1, 0);
            engine.WorldCore.EnsureLoaded(cell);

            PlaceUnknown(engine, cell, 0);
            PlaceUnknown(engine, cell, (ushort)(engine.Content.DecorCount + 1));

            Assert.Equal(0, engine.WorldCore.DecorCount);
            Assert.False(engine.WorldCore.TryGetDecorAt(cell, out _));
        }

        [Fact]
        public void 放置_footprint与其它锚点重叠被拒绝()
        {
            SimEngine engine = TestSim.NewEngine();
            Cell anchor = Near(engine, 0, 1);
            Cell under = new Cell(anchor.X, anchor.Y + 1);
            PlaceDecor(engine, under, "decor:torch", 0);
            // 1×2 木凳的第二格落在火把上:锚点不同,但 footprint 冲突。
            PlaceDecor(engine, anchor, "decor:wood_bench", 0);

            Assert.Equal(1, engine.WorldCore.DecorCount);
            Assert.True(engine.WorldCore.TryGetDecorAt(under, out WorldCore.DecorPlacement kept));
            Assert.Equal(DecorRef(engine, "decor:torch"), kept.DecorRef);
            Assert.False(engine.WorldCore.TryGetDecorAt(anchor, out _));
        }

        [Fact]
        public void 放置_超出建造距离被拒绝()
        {
            SimEngine engine = TestSim.NewEngine();
            Cell tooFar = Near(engine, WorldCore.BuildReach + 1, 0);
            PlaceDecor(engine, tooFar, "decor:torch", 0);

            Assert.Equal(0, engine.WorldCore.DecorCount);
            Assert.False(engine.WorldCore.TryGetDecorAt(tooFar, out _));
        }

        [Fact]
        public void 放置_不可旋转装饰带朝向被拒绝()
        {
            SimEngine engine = TestSim.NewEngine();
            Cell cell = Near(engine, 1, 0);
            PlaceDecor(engine, cell, "decor:flower_bed", 1);

            Assert.Equal(0, engine.WorldCore.DecorCount);
            Assert.False(engine.WorldCore.TryGetDecorAt(cell, out _));
        }

        [Fact]
        public void 旋转_新footprint被相邻装饰阻挡时保持原朝向()
        {
            SimEngine engine = TestSim.NewEngine();
            Cell anchor = Near(engine, 0, 1);
            Cell right = new Cell(anchor.X + 1, anchor.Y);
            PlaceDecor(engine, anchor, "decor:wood_bench", 0); // 竖放:anchor + 下方
            PlaceDecor(engine, right, "decor:torch", 0);

            RotateDecor(engine, anchor, 1); // 横放要占 right,冲突 → 保持 0

            Assert.True(engine.WorldCore.TryGetDecorAt(anchor, out WorldCore.DecorPlacement bench));
            Assert.Equal(0, bench.Rotation);
            Assert.Equal(DecorRef(engine, "decor:wood_bench"), bench.DecorRef);
            Assert.True(engine.WorldCore.TryGetDecorAt(new Cell(anchor.X, anchor.Y + 1), out _));
            Assert.True(engine.WorldCore.TryGetDecorAt(right, out WorldCore.DecorPlacement torch));
            Assert.Equal(DecorRef(engine, "decor:torch"), torch.DecorRef);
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
            SimEngine engine = TestSim.NewEngine();
            Cell cell = Near(engine, 1, 0);
            PlaceDecor(engine, cell, "decor:torch", 0);
            Assert.Equal(1, engine.WorldCore.DecorCount);

            // 真正走 WorldCore.LoadSave:旧档没有 world/decor 分节 → 清空装饰层。
            var root = new JsonObject { ["version"] = 2 };
            engine.WorldCore.LoadSave(new SaveReader(root));

            Assert.Equal(0, engine.WorldCore.DecorCount);
            Assert.False(engine.WorldCore.TryGetDecorAt(cell, out _));
        }

        [Fact]
        public void 读档_越界句柄与极端坐标条目被跳过()
        {
            SimEngine engine = TestSim.NewEngine();
            var decor = new JsonArray
            {
                new JsonObject { ["x"] = 0, ["y"] = 0, ["id"] = 65537, ["rot"] = 0 },
                new JsonObject { ["x"] = int.MaxValue, ["y"] = 0, ["id"] = 1, ["rot"] = 0 },
                new JsonObject { ["x"] = 1, ["y"] = 0, ["id"] = 1, ["rot"] = 0 },
            };
            var root = new JsonObject
            {
                ["version"] = 2,
                ["world"] = new JsonObject { ["decor"] = decor },
            };

            engine.WorldCore.LoadSave(new SaveReader(root));

            Assert.Equal(1, engine.WorldCore.DecorCount);
            Assert.True(engine.WorldCore.TryGetDecorAt(new Cell(1, 0), out _));
            Assert.False(engine.WorldCore.TryGetDecorAt(new Cell(0, 0), out _));
        }

        [Fact]
        public void 开新档_清空上一局装饰()
        {
            SimEngine engine = TestSim.NewEngine();
            Cell cell = Near(engine, 1, 0);
            PlaceDecor(engine, cell, "decor:torch", 0);
            Assert.Equal(1, engine.WorldCore.DecorCount);

            engine.StartNewGame(new Cell(0, 0), new Cell(40, 0));

            Assert.Equal(0, engine.WorldCore.DecorCount);
            Assert.False(engine.WorldCore.TryGetDecorAt(cell, out _));
        }
    }
}
