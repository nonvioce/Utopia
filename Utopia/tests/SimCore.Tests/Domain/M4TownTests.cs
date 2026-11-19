using System;
using System.IO;
using SimCore.Content;
using SimCore.Domain.EconomyCore;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>M4 多城镇代码层:可选 towns 表、独立库存/价格、按城镇交易、存档往返(数据由测试临时注入)。</summary>
    public class M4TownTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static string TempDir()
            => Path.Combine(Path.GetTempPath(), "utopia_m4_town_" + Guid.NewGuid().ToString("N"));

        private static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string file in Directory.GetFiles(src))
                File.Copy(file, Path.Combine(dst, Path.GetFileName(file)), overwrite: true);
            foreach (string dir in Directory.GetDirectories(src))
                CopyDir(dir, Path.Combine(dst, Path.GetFileName(dir)));
        }

        [Fact]
        public void 多城镇_独立库存按城镇交易与存档()
        {
            string root = TempDir();
            try
            {
                string data = Path.Combine(root, "data");
                CopyDir(DataDir(), data);
                string townDir = Path.Combine(data, "towns");
                // 用本用例自己的两座城镇替换随仓库提供的默认城镇(M5 起 data/towns 非空)
                if (Directory.Exists(townDir)) Directory.Delete(townDir, true);
                Directory.CreateDirectory(townDir);
                File.WriteAllText(Path.Combine(townDir, "alpha.json"),
                    "{\n" +
                    "  \"id\": \"town:alpha\", \"handle\": 1, \"name_key\": \"town.alpha\",\n" +
                    "  \"x\": 0, \"y\": 0,\n" +
                    "  \"stock\": [ { \"item\": \"item:wheat\", \"count\": 5 } ],\n" +
                    "  \"produce\": [\"item:wheat\"], \"seeds\": [\"item:wheat_seed\"], \"supplies\": [\"item:wood\"]\n" +
                    "}\n");
                File.WriteAllText(Path.Combine(townDir, "beta.json"),
                    "{\n" +
                    "  \"id\": \"town:beta\", \"handle\": 2, \"name_key\": \"town.beta\",\n" +
                    "  \"x\": 100, \"y\": 0,\n" +
                    "  \"stock\": [ { \"item\": \"item:berry\", \"count\": 7 } ],\n" +
                    "  \"produce\": [\"item:berry\"], \"seeds\": [\"item:berry_seed\"], \"supplies\": [\"item:bandage\"]\n" +
                    "}\n");

                SimEngine engine = SimEngine.Create(data, 20261030, Path.Combine(root, "saves"));
                engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
                Assert.Equal(2, engine.Content.TownCount);
                ushort alpha = engine.Content.TownIdOf("town:alpha");
                ushort beta = engine.Content.TownIdOf("town:beta");
                Assert.Equal(1, alpha);
                Assert.Equal(2, beta);

                ushort wheat = engine.Content.ItemIdOf("item:wheat");
                ushort berry = engine.Content.ItemIdOf("item:berry");
                ushort gold = engine.Content.ItemIdOf("item:gold");
                Assert.Equal(5, engine.Economy.Stock(alpha, wheat));
                Assert.Equal(7, engine.Economy.Stock(beta, berry));
                Assert.Equal(0, engine.Economy.Stock(beta, wheat));

                Span<ShopEntry> shop = stackalloc ShopEntry[EconomyCore.MaxShopEntries];
                int n = engine.Economy.CopyShop(engine.Player, alpha, shop);
                Assert.True(n > 0);
                Assert.Equal(wheat, shop[0].ItemId);

                int goldBefore = engine.Items.Count(engine.Player, gold);
                engine.EnqueueCommand(new SimCommand(CommandIds.TradeAtTown, engine.Player,
                    alpha, wheat, 1)); // 数量 1、买
                engine.Tick();
                Assert.Equal(goldBefore - Math.Max(1, engine.Economy.Price(alpha, wheat, 0).ToIntFloor()),
                    engine.Items.Count(engine.Player, gold));
                Assert.Equal(1, engine.Items.Count(engine.Player, wheat));
                Assert.Equal(4, engine.Economy.Stock(alpha, wheat));

                // 城镇 B 的库存不受城镇 A 交易影响。
                engine.EnqueueCommand(new SimCommand(CommandIds.TradeAtTown, engine.Player,
                    beta, berry, 1));
                engine.Tick();
                Assert.Equal(1, engine.Items.Count(engine.Player, berry));
                Assert.Equal(6, engine.Economy.Stock(beta, berry));
                Assert.Equal(4, engine.Economy.Stock(alpha, wheat));

                Assert.True(engine.SaveGame(1));
                var loaded = SimEngine.Create(data, 20261030, Path.Combine(root, "saves"));
                Assert.True(loaded.LoadGame(1));
                Assert.Equal(4, loaded.Economy.Stock(alpha, wheat));
                Assert.Equal(6, loaded.Economy.Stock(beta, berry));
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
