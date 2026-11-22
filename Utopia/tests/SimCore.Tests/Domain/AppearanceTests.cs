using System;
using System.IO;
using SimCore.Components;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// B6-a 外观 v0:预设轮换 / 版本号可观测 / 存档往返保留所选预设。
    /// 预设数量与顺序来自 data/appearance/presets.json,本测试不写死颜色。
    /// </summary>
    public class AppearanceTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static string TempRoot()
            => Path.Combine(Path.GetTempPath(), "utopia_b6a_" + Guid.NewGuid().ToString("N"));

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

        [Fact]
        public void 外观_轮换预设_顺序与循环()
        {
            SimEngine engine = TestSim.NewEngine();
            Assert.Equal(5, engine.Appearance.PresetCount);
            Assert.Equal(0, engine.Appearance.Preset);

            // 每次 Next 都必须推进到下一套,并让版本号 +1(表现层据此刷新)。
            int[] expected = { 1, 2, 3, 4, 0, 1 };
            for (int i = 0; i < expected.Length; i++)
            {
                int versionBefore = engine.Appearance.Version;
                int preset = engine.Appearance.Next();
                Assert.Equal(expected[i], preset);
                Assert.Equal(expected[i], engine.Appearance.Preset);
                Assert.Equal(versionBefore + 1, engine.Appearance.Version);
            }
        }

        [Fact]
        public void 外观_存档往返_保留所选预设()
        {
            string root = TempRoot();
            try
            {
                var a = SimEngine.Create(DataDir(), 20261122, root);
                a.StartNewGame(new Cell(0, 0), new Cell(8, 0));
                a.Appearance.Next();
                a.Appearance.Next();
                a.Appearance.Next();
                Assert.Equal(3, a.Appearance.Preset);
                int savedVersion = a.Appearance.Version;
                Assert.True(a.SaveGame(1));

                var b = SimEngine.Create(DataDir(), 20261122, root);
                Assert.True(b.LoadGame(1));
                Assert.Equal(5, b.Appearance.PresetCount);
                Assert.Equal(3, b.Appearance.Preset);
                Assert.Equal(savedVersion, b.Appearance.Version);
            }
            finally
            {
                TryDelete(root);
            }
        }
    }
}
