using System;
using System.IO;
using SimCore.Content;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>M7：三镇专精与每镇行情骨架。</summary>
    public sealed class M7EconomyTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        [Fact]
        public void 三镇_固定生成且功能专精()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);
            Assert.Equal(3, db.TownCount);

            Assert.True(db.TryGetTown(1, out TownDto village));
            Assert.True(db.TryGetTown(2, out TownDto main));
            Assert.True(db.TryGetTown(3, out TownDto border));

            Assert.Equal("town.village", village.NameKey);
            Assert.Equal("town.main_city", main.NameKey);
            Assert.Equal("town.border_town", border.NameKey);

            Assert.NotEqual((village.X, village.Y), (main.X, main.Y));
            Assert.NotEqual((main.X, main.Y), (border.X, border.Y));
            Assert.True(main.Stock.Length >= 4);
            Assert.True(village.Produce.Length >= 2);
            Assert.True(border.Supplies.Length >= 2);
        }

        [Fact]
        public void 成本账本_包含七项且运输按天计算()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);
            FarmCostQuote q = FarmCostModel.Quote(db.FarmCosts, travelDays: 2);
            Assert.Equal(SimCore.Infra.Fp32.FromRatio(2, 10).Raw, q.Seed.Raw);
            Assert.Equal(SimCore.Infra.Fp32.FromInt(10).Raw, q.Transport.Raw);
            Assert.True(Math.Abs(q.Total.Raw - SimCore.Infra.Fp32.FromRatio(1085, 100).Raw) <= 1);
        }

        [Fact]
        public void NPC情报_按身份与说谎率()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);
            Assert.True(db.TryGetNpcInfo(1, out NpcInfoDto farmer));
            Assert.True(farmer.Truths.Length > 0);
            Assert.True(farmer.Lies.Length > 0);
            Assert.True(db.TryGetNpcInfo(2, out NpcInfoDto merchant));
            Assert.NotEqual(farmer.Truths[0], merchant.Truths[0]);

            var truthOnly = new NpcInfoDto(1, new[] { "真" }, new[] { "假" }, Fp32.Zero);
            var rng = RngStream.Create(7);
            Assert.Equal("真", NpcInfoService.GetLine(truthOnly, ref rng));

            var lieOnly = new NpcInfoDto(1, new[] { "真" }, new[] { "假" }, Fp32.One);
            rng = RngStream.Create(7);
            Assert.Equal("假", NpcInfoService.GetLine(lieOnly, ref rng));
        }

        [Fact]
        public void 报纸_四版与节气发行()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);
            Assert.True(db.TryGetNewspaper(out NewspaperDto paper));
            Assert.Equal(4, paper.Sections.Length);

            string root = Path.Combine(Path.GetTempPath(), "utopia_m7_news_" + Guid.NewGuid().ToString("N"));
            try
            {
                SimEngine e = SimEngine.Create(DataDir(), 20261107, root);
                e.StartNewGame(new Cell(0, 0), new Cell(1, 0));
                e.Tick();
                string json = e.Economy.NewspaperJson;
                Assert.Contains("\"sections\"", json);
                Assert.Contains("\"market\"", json);
                Assert.Contains("\"weather\"", json);
                Assert.Contains("\"policy\"", json);
                Assert.Contains("\"social\"", json);
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        [Fact]
        public void 行情_节气需求倍率生效()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.Empty(db.Errors);
            Assert.True(db.TryGetMarketTerm(0, out MarketTermDto spring));
            Assert.True(db.TryGetMarketTerm(11, out MarketTermDto summer));
            Assert.True(summer.DemandMult.Raw > spring.DemandMult.Raw);
            Assert.Equal(90, MarketDemand.Demand(100, spring));
            Assert.Equal(120, MarketDemand.Demand(100, summer));
        }
    }
}
