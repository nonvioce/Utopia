using System;
using System.IO;
using System.Text.Json.Nodes;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Save;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Save
{
    /// <summary>难度存档往返:难度元数据、旧档回退、生存衰减残差、野生怪缩放持久化。</summary>
    public class DifficultySaveTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static string TempRoot()
            => Path.Combine(Path.GetTempPath(), "utopia_diff_save_" + Guid.NewGuid().ToString("N"));

        private static void TryDelete(string dir)
        {
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            }
            catch (IOException)
            {
                // 测试清理失败不影响断言
            }
        }

        [Fact]
        public void 存档往返_难度保留()
        {
            string root = TempRoot();
            try
            {
                var a = SimEngine.Create(DataDir(), 515151, root);
                a.StartNewGame(new Cell(0, 0), new Cell(24, 0), 0, 0, 0, a.Content.DifficultyIdOf("difficulty:nightmare"));
                Assert.Equal("difficulty:nightmare", a.CurrentDifficulty.StringId);
                Assert.True(a.SaveGame(1));

                var b = SimEngine.Create(DataDir(), 515151, root);
                Assert.True(b.LoadGame(1));
                Assert.Equal("difficulty:nightmare", b.CurrentDifficulty.StringId);
                Assert.True(b.CurrentDifficulty.Ironman);
                Assert.Equal(8, b.CurrentDifficulty.MonsterMaxCount);
            }
            finally
            {
                TryDelete(root);
            }
        }

        [Fact]
        public void 旧档_缺难度字段回退困难()
        {
            var e = SimEngine.Create(DataDir(), 515151);
            var meta = new JsonObject { ["tick"] = 0UL, ["world_seed"] = 515151UL, ["player"] = 0u };
            var root = new JsonObject { ["version"] = 2, ["meta"] = meta };
            e.LoadSave(new SaveReader(root));
            Assert.Equal("difficulty:hard", e.CurrentDifficulty.StringId);
        }

        [Fact]
        public void 旧档_未知难度回退默认()
        {
            var e = SimEngine.Create(DataDir(), 515151);
            var meta = new JsonObject
            {
                ["tick"] = 0UL, ["world_seed"] = 515151UL, ["player"] = 0u,
                ["difficulty"] = "difficulty:does_not_exist",
            };
            var root = new JsonObject { ["version"] = 2, ["meta"] = meta };
            e.LoadSave(new SaveReader(root));
            Assert.Equal("difficulty:normal", e.CurrentDifficulty.StringId);
        }

        [Fact]
        public void 存档往返_生存衰减残差保留()
        {
            string root = TempRoot();
            try
            {
                var a = SimEngine.Create(DataDir(), 515151, root);
                a.StartNewGame(new Cell(0, 0), new Cell(24, 0), 0, 0, 0, a.Content.DifficultyIdOf("difficulty:easy"));
                for (int i = 0; i < 100; i++) a.Tick();
                long hungerCarry = a.SurvivalCore.HungerCarry;
                long thirstCarry = a.SurvivalCore.ThirstCarry;
                Assert.NotEqual(0L, hungerCarry); // 0.70 倍率下 100 tick 应已累积非零残差
                Assert.True(a.SaveGame(1));

                var b = SimEngine.Create(DataDir(), 515151, root);
                Assert.True(b.LoadGame(1));
                Assert.Equal(hungerCarry, b.SurvivalCore.HungerCarry);
                Assert.Equal(thirstCarry, b.SurvivalCore.ThirstCarry);
            }
            finally
            {
                TryDelete(root);
            }
        }

        [Fact]
        public void 存档往返_野生怪属性缩放保留()
        {
            string root = TempRoot();
            try
            {
                var a = SimEngine.Create(DataDir(), 515151, root);
                a.StartNewGame(new Cell(0, 0), new Cell(24, 0), 0, 0, 0, a.Content.DifficultyIdOf("difficulty:nightmare"));
                var m = a.SpawnMonster(new Cell(20, 0));
                int hpBefore = a.Entities.GetMaxHp(m).Raw;
                // 移除野生回收规则,使其成为持久实体入档。
                if (a.World.Has<CompDespawnRule>(m)) a.World.Remove<CompDespawnRule>(m);
                Assert.True(a.SaveGame(1));

                var b = SimEngine.Create(DataDir(), 515151, root);
                Assert.True(b.LoadGame(1));
                Assert.True(b.World.Exists(m));
                Assert.Equal(hpBefore, b.Entities.GetMaxHp(m).Raw);
            }
            finally
            {
                TryDelete(root);
            }
        }
    }
}
