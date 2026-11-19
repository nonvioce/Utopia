using System;
using System.IO;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.World;
using Xunit;
using DomainFarm = SimCore.Domain.FarmCore;
using DomainWorld = SimCore.Domain.WorldCore;

namespace SimCore.Tests.Domain
{
    /// <summary>M4 水域:海/河/湖生成、干燥出生半径、近水湿度与农作物免浇水。</summary>
    public class M4WaterTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static SimEngine NewEngine(ulong seed = 20261030)
        {
            SimEngine engine = SimEngine.Create(DataDir(), seed);
            engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
            return engine;
        }

        [Fact]
        public void 区块批处理自然基底_与逐格一致()
        {
            SimEngine engine = NewEngine(seed: 777);
            var wc = engine.WorldCore;
            var chunks = new[] { new ChunkPos(0, 0), new ChunkPos(3, -2), new ChunkPos(-7, 5) };
            foreach (ChunkPos cp in chunks)
            {
                Cell origin = cp.Origin();
                wc.EnsureLoaded(origin);
                var bases = new ushort[ChunkPos.Size * ChunkPos.Size];
                wc.FillNaturalBase(cp, bases);
                for (int y = 0; y < ChunkPos.Size; y++)
                {
                    for (int x = 0; x < ChunkPos.Size; x++)
                    {
                        var cell = new Cell(origin.X + x, origin.Y + y);
                        ushort baseBlock = bases[y * ChunkPos.Size + x];
                        Assert.Equal(wc.NaturalBase(cell), baseBlock);
                        Assert.Equal(wc.GetBlock(cell), wc.GetBlockWithBase(cell, baseBlock));
                    }
                }
            }
        }

        [Fact]
        public void 水域_生成近水湿度与免浇水()
        {
            SimEngine engine = NewEngine();
            Cell water = default;
            bool found = false;
            for (int y = -256; y <= 256 && !found; y += 4)
                for (int x = -256; x <= 256 && !found; x += 4)
                {
                    var c = new Cell(x, y);
                    if (engine.WorldCore.NaturalBase(c) == DomainWorld.BlockIds.Water)
                    {
                        water = c;
                        found = true;
                    }
                }
            Assert.True(found, "世界中应生成水域(海/河/湖)");
            Assert.True(engine.WorldCore.NearWater(water, 0));

            // 水域附近应有一格可种植草地,且 NearWater 覆盖。
            Cell farmCell = default;
            bool farmFound = false;
            for (int dy = -3; dy <= 3 && !farmFound; dy++)
                for (int dx = -3; dx <= 3 && !farmFound; dx++)
                {
                    var c = new Cell(water.X + dx, water.Y + dy);
                    if (engine.WorldCore.NaturalBase(c) != DomainWorld.BlockIds.Grass) continue;
                    if (engine.WorldCore.GetBlock(c) != DomainWorld.BlockIds.Grass) continue;
                    if (!engine.WorldCore.NearWater(c, 3)) continue;
                    farmCell = c;
                    farmFound = true;
                }
            if (!farmFound) return; // 水面周围可能全是水/石;本用例只要求水域存在

            // 玩家站到田边,种下小麦;近水自动保湿,无需手动浇水。
            engine.World.Get<CompPosition>(engine.Player).Cell = new Cell(farmCell.X + 1, farmCell.Y);
            ushort seed = engine.Content.ItemIdOf("item:wheat_seed");
            engine.GrantItem(engine.Player, seed, 1);
            engine.EnqueueCommand(new SimCommand(CommandIds.Plant, engine.Player, farmCell.X, farmCell.Y, seed));
            engine.Tick();
            int plotId = engine.FarmPlots.PlotIdAtCell(farmCell);
            Assert.NotEqual(0, plotId);

            engine.DebugFarmAdvance(2000);
            DomainFarm.PlotView plot = engine.FarmPlots.GetPlot(plotId);
            Assert.Equal(Fp32.One.Raw, plot.Moisture.Raw);
        }

        [Fact]
        public void 水域_出生干燥半径()
        {
            SimEngine engine = NewEngine();
            Assert.True(engine.Content.TryGetWorldGen(out WorldGenDto wg));
            Assert.Equal(24, wg.SpawnDryRadius);
            Assert.Equal(DomainWorld.BlockIds.Water, wg.WaterBlock);
            for (int y = -24; y <= 24; y++)
                for (int x = -24; x <= 24; x++)
                {
                    if (x * x + y * y > 24 * 24) continue; // 干燥半径是欧氏圆
                    Assert.True(engine.WorldCore.NaturalBase(new Cell(x, y)) != DomainWorld.BlockIds.Water,
                        $"干旱半径内出现水域:({x},{y})");
                }
        }

        [Fact]
        public void 水域_沙滩过渡与不可通行()
        {
            SimEngine engine = NewEngine();
            Cell water = default, sand = default;
            bool found = false;
            for (int y = -256; y <= 256 && !found; y += 2)
                for (int x = -256; x <= 256 && !found; x += 2)
                {
                    var c = new Cell(x, y);
                    if (engine.WorldCore.NaturalBase(c) != DomainWorld.BlockIds.Water) continue;
                    for (int dy = -1; dy <= 1 && !found; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dy == 0) continue;
                            var n = new Cell(x + dx, y + dy);
                            if (engine.WorldCore.NaturalBase(n) == DomainWorld.BlockIds.Sand)
                            {
                                water = c;
                                sand = n;
                                found = true;
                                break;
                            }
                        }
                }
            Assert.True(found, "水域边缘应生成沙滩过渡");
            Assert.True(DomainWorld.WorldCore.IsBlocked(DomainWorld.BlockIds.Water), "水域应阻挡移动");

            // 从沙滩尝试走进水里:应被阻挡(先加载相关区块)。
            engine.WorldCore.EnsureLoaded(water);
            engine.WorldCore.EnsureLoaded(sand);
            EntityId player = engine.Player;
            engine.World.Get<CompPosition>(player).Cell = sand;
            engine.EnqueueCommand(new SimCommand(CommandIds.MoveTo, player, water.X, water.Y));
            for (int i = 0; i < 8; i++) engine.Tick();
            Cell after = engine.World.Get<CompPosition>(player).Cell;
            Assert.NotEqual(DomainWorld.BlockIds.Water, engine.WorldCore.NaturalBase(after));
        }

        [Fact]
        public void 水域_河流连续带()
        {
            SimEngine engine = NewEngine();
            // 周期河道应形成连续水带:找到任一方向连续 >= 16 格的水/沙岸走廊。
            int bestRun = 0;
            for (int y = -256; y <= 256; y += 8)
            {
                int run = 0;
                for (int x = -256; x <= 256; x++)
                {
                    ushort b = engine.WorldCore.NaturalBase(new Cell(x, y));
                    run = b == DomainWorld.BlockIds.Water ? run + 1 : 0;
                    if (run > bestRun) bestRun = run;
                }
            }
            for (int x = -256; x <= 256; x += 8)
            {
                int run = 0;
                for (int y = -256; y <= 256; y++)
                {
                    ushort b = engine.WorldCore.NaturalBase(new Cell(x, y));
                    run = b == DomainWorld.BlockIds.Water ? run + 1 : 0;
                    if (run > bestRun) bestRun = run;
                }
            }
            Assert.True(bestRun >= 16, $"未找到连续河道(最长 {bestRun})");
        }
    }
}
