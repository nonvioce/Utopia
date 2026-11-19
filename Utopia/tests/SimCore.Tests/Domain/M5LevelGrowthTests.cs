using System;
using System.IO;
using SimCore.Domain.EntityCore;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>M5-E:职业每级成长(stat_growth.per_level)。</summary>
    public class M5LevelGrowthTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static SimEngine NewEngine(string? saveRoot = null)
        {
            SimEngine engine = SimEngine.Create(DataDir(), 20261023, saveRoot);
            engine.StartNewGame(new Cell(0, 0), new Cell(8, 0));
            return engine;
        }

        private static void GrantExp(SimEngine engine, int exp)
        {
            var payload = new ExpGrantPayload(exp, 0);
            engine.Arena.Reset();
            uint h = engine.Arena.Alloc(payload);
            engine.Bus.Publish(SimEvent.Directed(EventIds.ExpGrantRequest, engine.Player, default,
                Fp32.FromInt(exp), h));
        }

        [Fact]
        public void 等级成长_升级提升最大生命与攻击()
        {
            SimEngine engine = NewEngine();
            Fp32 hp0 = engine.Entities.GetMaxHp(engine.Player);
            Fp32 atk0 = engine.Entities.GetStat(engine.Player, SimCore.Components.StatKey.Attack);
            Assert.Equal(1, engine.Entities.LevelOf(engine.Player));

            GrantExp(engine, 6000);
            Assert.True(engine.Entities.LevelOf(engine.Player) >= 5);
            Assert.True(engine.Entities.GetMaxHp(engine.Player) > hp0);
            Assert.True(engine.Entities.GetStat(engine.Player, SimCore.Components.StatKey.Attack) > atk0);
        }

        [Fact]
        public void 等级成长_存档往返保留等级属性()
        {
            string root = Path.Combine(Path.GetTempPath(), "utopia_m5_level_" + Guid.NewGuid().ToString("N"));
            try
            {
                SimEngine engine = NewEngine(root);
                GrantExp(engine, 6000);
                int level = engine.Entities.LevelOf(engine.Player);
                Fp32 hp = engine.Entities.GetMaxHp(engine.Player);
                Assert.True(engine.SaveGame(1));

                SimEngine loaded = NewEngine(root);
                Assert.True(loaded.LoadGame(1));
                Assert.Equal(level, loaded.Entities.LevelOf(loaded.Player));
                Assert.Equal(hp, loaded.Entities.GetMaxHp(loaded.Player));
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
