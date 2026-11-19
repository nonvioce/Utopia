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
    /// <summary>M4 耕地/水具/肥料/农药:放置、种植、浇水门槛、施肥、除虫。</summary>
    public class M4FarmlandTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static SimEngine NewEngine(ulong seed = 20261030)
        {
            SimEngine engine = SimEngine.Create(DataDir(), seed);
            engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
            return engine;
        }

        private static void Directed<T>(SimEngine engine, ushort type, EntityId target, EntityId source,
            Fp32 value, in T payload) where T : unmanaged
        {
            engine.Arena.Reset();
            uint h = engine.Arena.Alloc(payload);
            engine.Bus.Publish(SimEvent.Directed(type, target, source, value, h));
        }

        private static Cell FindGrassCell(SimEngine engine, Cell center, int radius = 12)
        {
            for (int r = 0; r <= radius; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        var c = new Cell(center.X + dx, center.Y + dy);
                        if (engine.WorldCore.NaturalBase(c) != DomainWorld.BlockIds.Grass) continue;
                        if (engine.WorldCore.GetBlock(c) != DomainWorld.BlockIds.Grass) continue;
                        if (engine.FarmPlots.PlotIdAtCell(c) != 0) continue;
                        if (engine.WorldCore.NearWater(c, 3)) continue; // 近水会自动保湿,另测
                        return c;
                    }
            return default;
        }

        [Fact]
        public void 耕地_放置种植与浇水施肥除虫()
        {
            SimEngine engine = NewEngine();
            EntityId player = engine.Player;
            Cell cell = FindGrassCell(engine, engine.World.Get<CompPosition>(player).Cell);

            ushort farmlandItem = engine.Content.ItemIdOf("item:farmland");
            Assert.NotEqual(0, farmlandItem);
            engine.GrantItem(player, farmlandItem, 1);
            engine.EnqueueCommand(new SimCommand(CommandIds.PlaceBlock, player, cell.X, cell.Y,
                DomainWorld.BlockIds.Farmland));
            engine.Tick();
            Assert.Equal(DomainWorld.BlockIds.Farmland, engine.WorldCore.GetBlock(cell));

            ushort seed = engine.Content.ItemIdOf("item:wheat_seed");
            engine.GrantItem(player, seed, 1);
            engine.EnqueueCommand(new SimCommand(CommandIds.Plant, player, cell.X, cell.Y, seed));
            engine.Tick();
            int plotId = engine.FarmPlots.PlotIdAtCell(cell);
            Assert.NotEqual(0, plotId);
            DomainFarm.PlotView plot = engine.FarmPlots.GetPlot(plotId);
            Assert.True(plot.IsFarmland);
            Assert.Equal(Fp32.One.Raw, plot.Fertility.Raw);

            // 蒸发一段时间,确保湿度未满。
            for (int i = 0; i < 120; i++) engine.Tick();
            Fp32 beforeWater = engine.FarmPlots.GetMoisture(plotId);

            // 无浇水工具:手动浇水被拒。
            Directed(engine, EventIds.WaterRequest, player, player, Fp32.Zero,
                new DomainFarm.WaterPayload(plotId, Fp32.FromRatio(1, 2), 0));
            Assert.Equal(beforeWater.Raw, engine.FarmPlots.GetMoisture(plotId).Raw);

            // 携带浇水工具后可浇水。
            engine.GrantItem(player, engine.Content.ItemIdOf("item:watering_can"), 1);
            Directed(engine, EventIds.WaterRequest, player, player, Fp32.Zero,
                new DomainFarm.WaterPayload(plotId, Fp32.FromRatio(1, 2), 0));
            Assert.True(engine.FarmPlots.GetMoisture(plotId).Raw > beforeWater.Raw);

            // 施肥:消耗 1 肥料,肥力 +0.25。
            ushort fertilizer = engine.Content.ItemIdOf("item:fertilizer");
            engine.GrantItem(player, fertilizer, 2);
            int fertilized = 0;
            engine.Bus.Subscribe(EventIds.Fertilized, (in SimEvent _) => fertilized++);
            Directed(engine, EventIds.FertilizeRequest, player, player, Fp32.Zero,
                new DomainFarm.FertilizePayload(plotId));
            Assert.Equal(1, fertilized);
            Assert.Equal(1, engine.Items.Count(player, fertilizer));
            Assert.True(engine.FarmPlots.GetPlot(plotId).Fertility.Raw > Fp32.One.Raw);

            // 除虫:消耗 1 农药,虫害清零并广播。
            ushort pesticide = engine.Content.ItemIdOf("item:pesticide");
            engine.GrantItem(player, pesticide, 1);
            int applied = 0;
            engine.Bus.Subscribe(EventIds.PesticideApplied, (in SimEvent _) => applied++);
            Directed(engine, EventIds.PesticideRequest, player, player, Fp32.Zero,
                new DomainFarm.PesticidePayload(plotId));
            Assert.Equal(1, applied);
            Assert.Equal(0, engine.Items.Count(player, pesticide));
            Assert.Equal(0, engine.FarmPlots.GetPlot(plotId).Pest.Raw);
        }

        [Fact]
        public void 耕地_肥力与耕地状态存档往返()
        {
            string root = Path.Combine(Path.GetTempPath(), "utopia_m4_farm_" + Guid.NewGuid().ToString("N"));
            try
            {
                SimEngine a = SimEngine.Create(DataDir(), 20261030, root);
                a.StartNewGame(new Cell(0, 0), new Cell(1, 0));
                Cell cell = FindGrassCell(a, a.World.Get<CompPosition>(a.Player).Cell);
                ushort farmland = a.Content.ItemIdOf("item:farmland");
                a.GrantItem(a.Player, farmland, 1);
                a.EnqueueCommand(new SimCommand(CommandIds.PlaceBlock, a.Player, cell.X, cell.Y,
                    DomainWorld.BlockIds.Farmland));
                a.Tick();
                ushort seed = a.Content.ItemIdOf("item:wheat_seed");
                a.GrantItem(a.Player, seed, 1);
                a.EnqueueCommand(new SimCommand(CommandIds.Plant, a.Player, cell.X, cell.Y, seed));
                a.Tick();
                int plotId = a.FarmPlots.PlotIdAtCell(cell);
                ushort fertilizer = a.Content.ItemIdOf("item:fertilizer");
                a.GrantItem(a.Player, fertilizer, 1);
                Directed(a, EventIds.FertilizeRequest, a.Player, a.Player, Fp32.Zero,
                    new DomainFarm.FertilizePayload(plotId));
                int fertility = a.FarmPlots.GetPlot(plotId).Fertility.Raw;
                Assert.True(a.SaveGame(1));

                var b = SimEngine.Create(DataDir(), 20261030, root);
                Assert.True(b.LoadGame(1));
                int loadedPlot = b.FarmPlots.PlotIdAtCell(cell);
                Assert.NotEqual(0, loadedPlot);
                DomainFarm.PlotView p = b.FarmPlots.GetPlot(loadedPlot);
                Assert.True(p.IsFarmland);
                Assert.Equal(fertility, p.Fertility.Raw);
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
