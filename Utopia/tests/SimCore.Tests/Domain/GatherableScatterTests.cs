using System.Collections.Generic;
using SimCore.Content;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>采集物群系显式散布与退役全局权重的回归测试(Task 7)。</summary>
    public class GatherableScatterTests
    {
        private static string DataDir()
        {
            return System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "../../../../../data"));
        }

        [Fact]
        public void 群系散布_每群系显式且无全局回退()
        {
            ContentDB db = ContentDB.Load(DataDir());
            for (ushort h = 1; h <= db.BiomeCount; h++)
            {
                Assert.True(db.TryGetBiome(h, out BiomeDto b));
                Assert.True(b.HasScatter, $"{b.NameKey} 必须在 biome JSON 里写 gatherable_scatter");
            }
            for (ushort g = 1; db.TryGetGatherable(g, out GatherableDto d); g++)
                Assert.Equal(0, d.ScatterWeight); // 全局权重已退役
        }

        [Fact]
        public void 群系散布_无重复且权重合法()
        {
            ContentDB db = ContentDB.Load(DataDir());
            for (ushort h = 1; h <= db.BiomeCount; h++)
            {
                Assert.True(db.TryGetBiome(h, out BiomeDto b));
                var seen = new HashSet<ushort>();
                int grass = 0, stone = 0;
                foreach (BiomeScatterEntry e in b.Scatter)
                {
                    Assert.True(seen.Add(e.Gatherable), $"{b.NameKey} 重复采集物");
                    Assert.True(e.Weight > 0);
                    Assert.True(db.TryGetGatherable(e.Gatherable, out GatherableDto g));
                    if (g.ScatterBase == GatherableScatterBase.Stone) stone += e.Weight; else grass += e.Weight;
                }
                Assert.True(grass <= 10000 && stone <= 10000);
            }
        }

        [Fact]
        public void 退役采集物_旧地形仍可采集()
        {
            ContentDB db = ContentDB.Load(DataDir());
            // 句柄 1/2/3 仍存在，地形 ID 仍映射
            Assert.Equal((ushort)1, db.GatherableIdOf("gatherable:berry_bush"));
            Assert.True(db.TryGetGatherable(1, out GatherableDto berry));
            Assert.Equal((ushort)3, berry.TerrainId);
            Assert.NotEqual((ushort)0, db.GatherableOfTerrain(3));
        }

        private static SimEngine NewEngine(ulong seed, string? difficulty = null)
        {
            SimEngine e = SimEngine.Create(DataDir(), seed);
            ushort diff = difficulty == null ? (ushort)0 : e.Content.DifficultyIdOf(difficulty);
            e.StartNewGame(new Cell(0, 0), new Cell(1, 0), 0, 0, 0, diff);
            return e;
        }

        private static void LoadArea(SimEngine e)
        {
            for (int cy = -2; cy <= 2; cy++)
                for (int cx = -2; cx <= 2; cx++)
                    e.WorldCore.EnsureLoaded(new Cell(cx * 32, cy * 32));
        }

        private static int CountNodes(SimEngine e)
        {
            int total = 0;
            for (int y = -64; y < 64; y++)
                for (int x = -64; x < 64; x++)
                    if (e.Content.GatherableOfTerrain(e.WorldCore.GetBlock(new Cell(x, y))) != 0)
                        total++;
            return total;
        }

        [Fact]
        public void 散布_成簇且总体稀疏()
        {
            SimEngine e = NewEngine(777);
            LoadArea(e);
            var perPatch = new Dictionary<(int, int), int>();
            for (int py = -8; py < 8; py++)
                for (int px = -8; px < 8; px++)
                    perPatch[(px, py)] = 0;
            int total = 0;
            for (int y = -64; y < 64; y++)
                for (int x = -64; x < 64; x++)
                {
                    if (e.Content.GatherableOfTerrain(e.WorldCore.GetBlock(new Cell(x, y))) == 0) continue;
                    total++;
                    var key = (x >> 3, y >> 3);
                    perPatch[key] = perPatch.TryGetValue(key, out int n) ? n + 1 : 1;
                }
            Assert.InRange(total, 150, 1200);
            Assert.Contains(perPatch.Values, v => v == 0);
            Assert.Contains(perPatch.Values, v => v >= 4);
        }

        [Fact]
        public void 散布_分块加载一致()
        {
            SimEngine a = NewEngine(888);
            a.WorldCore.EnsureLoaded(new Cell(0, 0));
            a.WorldCore.EnsureLoaded(new Cell(32, 0));

            SimEngine b = NewEngine(888);
            b.WorldCore.EnsureLoaded(new Cell(32, 0)); // 反向加载顺序
            b.WorldCore.EnsureLoaded(new Cell(0, 0));

            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                    Assert.Equal(a.WorldCore.GetBlock(new Cell(x, y)), b.WorldCore.GetBlock(new Cell(x, y)));
        }

        [Fact]
        public void 难度_噩梦节点更稀()
        {
            SimEngine hard = NewEngine(999, "difficulty:hard");
            SimEngine nightmare = NewEngine(999, "difficulty:nightmare");
            LoadArea(hard);
            LoadArea(nightmare);
            Assert.True(CountNodes(hard) > CountNodes(nightmare));
        }
    }
}
