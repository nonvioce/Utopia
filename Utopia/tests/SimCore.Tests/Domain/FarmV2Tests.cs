using System;
using SimCore.Infra;
using SimCore.World;
using Xunit;
using DomainFarm = SimCore.Domain.FarmCore;
using DomainWorld = SimCore.Domain.WorldCore;

namespace SimCore.Tests.Domain
{
    /// <summary>种田 v2:日浇水旗标、再生、品质区间。</summary>
    public sealed class FarmV2Tests
    {
        private static string DataDir()
            => System.IO.Path.GetFullPath(System.IO.Path.Combine(
                AppContext.BaseDirectory, "../../../../../data"));

        private static SimEngine NewEngine()
        {
            SimEngine engine = SimEngine.Create(DataDir(), 20261116);
            engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
            return engine;
        }

        private static Cell FindGrass(SimEngine engine)
        {
            Cell center = engine.World.Get<SimCore.Components.CompPosition>(engine.Player).Cell;
            for (int r = 0; r <= 12; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        var c = new Cell(center.X + dx, center.Y + dy);
                        if (engine.WorldCore.NaturalBase(c) != DomainWorld.BlockIds.Grass) continue;
                        if (engine.WorldCore.GetBlock(c) != DomainWorld.BlockIds.Grass) continue;
                        if (engine.FarmPlots.PlotIdAtCell(c) != 0) continue;
                        if (engine.WorldCore.NearWater(c, 3)) continue;
                        return c;
                    }
            return default;
        }

        private static void Directed<T>(SimEngine engine, ushort type, EntityId target, EntityId source,
            in T payload) where T : unmanaged
        {
            engine.Arena.Reset();
            uint h = engine.Arena.Alloc(payload);
            engine.Bus.Publish(SimEvent.Directed(type, target, source, Fp32.Zero, h));
        }

        [Fact]
        public void 日浇水旗标_未浇不长浇水才长()
        {
            SimEngine engine = NewEngine();
            Cell cell = FindGrass(engine);
            ushort seed = engine.Content.ItemIdOf("item:wheat_seed");
            engine.GrantItem(engine.Player, seed, 1);
            Directed(engine, EventIds.PlantRequest, engine.Player, engine.Player,
                new DomainFarm.PlantPayload(cell, seed));
            int plotId = engine.FarmPlots.PlotIdAtCell(cell);
            Assert.NotEqual(0, plotId);

            for (int i = 0; i < 100; i++) engine.Tick();
            Assert.Equal(Fp32.Zero.Raw, engine.FarmPlots.GetPlot(plotId).StageProgress.Raw);

            var water = new DomainFarm.WaterPayload(plotId, Fp32.One, 1, cell);
            Directed(engine, EventIds.WaterRequest, engine.Player, engine.Player, water);
            for (int i = 0; i < 100; i++) engine.Tick();
            Assert.True(engine.FarmPlots.GetPlot(plotId).StageProgress.Raw > 0);
        }

        [Fact]
        public void 品质堆栈_不同品质不合并()
        {
            SimEngine engine = NewEngine();
            ushort tomato = engine.Content.ItemIdOf("item:tomato");
            var t1 = new SimCore.Domain.ItemCore.TransferPayload(default, engine.Player, tomato, 2,
                SimCore.Domain.ItemCore.TransferReasons.Reward, 0, 1);
            Directed(engine, EventIds.TransferRequest, engine.Player, engine.Player, t1);
            var t2 = new SimCore.Domain.ItemCore.TransferPayload(default, engine.Player, tomato, 3,
                SimCore.Domain.ItemCore.TransferReasons.Reward, 0, 2);
            Directed(engine, EventIds.TransferRequest, engine.Player, engine.Player, t2);
            Assert.Equal(2, engine.Items.CountQuality(engine.Player, tomato, 1));
            Assert.Equal(3, engine.Items.CountQuality(engine.Player, tomato, 2));
            var stacks = new SimCore.Domain.ItemCore.ItemStackView[SimCore.Domain.ItemCore.ItemCore.MaxSlots];
            int n = engine.Items.CopyInventory(engine.Player, stacks);
            Assert.True(n >= 2);
        }

        [Fact]
        public void 品质出售_命令40只扣指定品质()
        {
            SimEngine engine = NewEngine();
            ushort town = engine.Content.TownIdOf("town:village");
            Assert.NotEqual(0, town);
            ushort tomato = engine.Content.ItemIdOf("item:tomato");
            ushort gold = engine.Content.ItemIdOf("item:gold");
            var grant = new SimCore.Domain.ItemCore.TransferPayload(default, engine.Player, tomato, 2,
                SimCore.Domain.ItemCore.TransferReasons.Reward, 0, 2);
            Directed(engine, EventIds.TransferRequest, engine.Player, engine.Player, grant);
            int goldBefore = engine.Items.Count(engine.Player, gold);

            int payload = 1 | (1 << 20) | (2 << 24); // 数量 1 / 卖 / 上品
            engine.EnqueueCommand(new SimCommand(CommandIds.TradeAtTownQuality, engine.Player,
                town, tomato, (uint)payload));
            engine.Tick();

            Assert.Equal(1, engine.Items.CountQuality(engine.Player, tomato, 2));
            Assert.True(engine.Items.Count(engine.Player, gold) > goldBefore);
        }

        [Fact]
        public void 再生作物_收获后保留地块并倒计时()
        {
            SimEngine engine = NewEngine();
            Cell cell = FindGrass(engine);
            ushort seed = engine.Content.ItemIdOf("item:strawberry_seed");
            engine.GrantItem(engine.Player, seed, 1);
            Directed(engine, EventIds.PlantRequest, engine.Player, engine.Player,
                new DomainFarm.PlantPayload(cell, seed));
            int plotId = engine.FarmPlots.PlotIdAtCell(cell);
            Assert.NotEqual(0, plotId);

            engine.DebugFarmAdvance(70000);
            Assert.True(engine.FarmPlots.IsMature(plotId), "草莓应成熟");

            byte quality = 255;
            engine.Bus.Subscribe(EventIds.CropHarvested, (in SimEvent ev) =>
            {
                var p = engine.Arena.GetRef<DomainFarm.HarvestedPayload>(ev.Payload);
                quality = p.Quality;
            });
            Directed(engine, EventIds.HarvestRequest, engine.Player, engine.Player,
                new DomainFarm.HarvestPayload(plotId));
            Assert.InRange(quality, 0, 3);
            Assert.NotEqual(0, engine.FarmPlots.PlotIdAtCell(cell));
            Assert.True(engine.FarmPlots.GetPlot(plotId).RegrowDaysLeft > 0);
        }
    }
}
