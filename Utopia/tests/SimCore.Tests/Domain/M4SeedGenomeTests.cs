using System;
using System.IO;
using SimCore.Components;
using SimCore.Content;
using SimCore.Domain.ItemCore;
using SimCore.Infra;
using SimCore.Save;
using SimCore.World;
using Xunit;
using DomainFarm = SimCore.Domain.FarmCore;
using DomainItem = SimCore.Domain.ItemCore;
using DomainWorld = SimCore.Domain.WorldCore;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// M4 每粒种子基因:库存实例基因组、播种继承、收获携带、存档往返。
    /// </summary>
    public class M4SeedGenomeTests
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

        /// <summary>构造一位点两等位基因均合法的基因组(4 字节/位点,locus+allele ×2)。</summary>
        private static byte[] GenomeFor(in GeneDto table, int preferredAllele)
        {
            var genome = new byte[table.Loci.Length * 4];
            for (int i = 0; i < table.Loci.Length; i++)
            {
                int off = i * 4;
                int allele = Math.Clamp(preferredAllele, 0, Math.Max(0, table.Loci[i].Alleles.Length - 1));
                genome[off] = (byte)i;
                genome[off + 1] = (byte)allele;
                genome[off + 2] = (byte)i;
                genome[off + 3] = (byte)allele;
            }
            return genome;
        }

        private static Cell FindGrassCell(SimEngine engine, Cell center,
            int radius = DomainWorld.WorldCore.BuildReach)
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
                        return c;
                    }
            return default;
        }

        [Fact]
        public void 种子基因_授予后按堆保留且不同基因不合并()
        {
            SimEngine engine = NewEngine();
            ushort seed = engine.Content.ItemIdOf("item:wheat_seed");
            ushort cropId = engine.Content.CropOfSeed(seed);
            Assert.NotEqual(0, cropId);
            Assert.True(engine.Content.TryGetCrop(cropId, out CropDto crop));
            Assert.True(engine.Content.TryGetGene(crop.GeneTableId, out GeneDto genes));

            byte[] a = GenomeFor(genes, 0);
            byte[] b = GenomeFor(genes, 1);
            Assert.False(a.AsSpan().SequenceEqual(b), "测试数据需至少两个等位基因");

            engine.GrantItemWithGenome(engine.Player, seed, 1, a);
            engine.GrantItemWithGenome(engine.Player, seed, 1, b);

            Span<ItemStackView> stacks = stackalloc ItemStackView[ItemCore.MaxSlots];
            int n = engine.Items.CopyInventory(engine.Player, stacks);
            int seedStacks = 0;
            bool sawA = false, sawB = false;
            for (int i = 0; i < n; i++)
            {
                if (stacks[i].ItemId != seed) continue;
                seedStacks++;
                byte[]? g = engine.Items.GetStackGenome(engine.Player, stacks[i].Slot);
                Assert.NotNull(g);
                if (g!.AsSpan().SequenceEqual(a)) sawA = true;
                if (g.AsSpan().SequenceEqual(b)) sawB = true;
                Assert.NotEqual(0UL, stacks[i].GenomeHash);
            }
            Assert.Equal(2, seedStacks);
            Assert.True(sawA && sawB);

            // 消耗语义:ConsumeOne 从最高 slot 扣,Peek 也取最高 slot。
            byte[]? peek = engine.Items.PeekSeedGenome(engine.Player, seed);
            Assert.NotNull(peek);
            Assert.True(peek!.AsSpan().SequenceEqual(b));
        }

        [Fact]
        public void 种子基因_播种继承并在收获种子中保留()
        {
            SimEngine engine = NewEngine();
            ushort seed = engine.Content.ItemIdOf("item:wheat_seed");
            ushort cropId = engine.Content.CropOfSeed(seed);
            Assert.True(engine.Content.TryGetCrop(cropId, out CropDto crop));
            Assert.True(engine.Content.TryGetGene(crop.GeneTableId, out GeneDto genes));
            byte[] genome = GenomeFor(genes, 1);

            Cell cell = FindGrassCell(engine, engine.World.Get<CompPosition>(engine.Player).Cell);
            Assert.True(engine.WorldCore.GetBlock(cell) == DomainWorld.BlockIds.Grass);

            engine.GrantItemWithGenome(engine.Player, seed, 1, genome);
            Directed(engine, EventIds.PlantRequest, engine.Player, engine.Player, Fp32.Zero,
                new DomainFarm.PlantPayload(cell, seed));

            int plotId = engine.FarmPlots.PlotIdAtCell(cell);
            Assert.NotEqual(0, plotId);
            Assert.True(engine.FarmPlots.GetPlotGenome(plotId).SequenceEqual(genome));

            engine.DebugFarmAdvance(160000);
            Assert.True(engine.FarmPlots.IsMature(plotId), "作物应在快进后成熟");

            int harvested = 0;
            engine.Bus.Subscribe(EventIds.CropHarvested, (in SimEvent _) => harvested++);
            Directed(engine, EventIds.HarvestRequest, engine.Player, engine.Player, Fp32.Zero,
                new DomainFarm.HarvestPayload(plotId));
            Assert.Equal(1, harvested);

            Span<ItemStackView> stacks = stackalloc ItemStackView[ItemCore.MaxSlots];
            int n = engine.Items.CopyInventory(engine.Player, stacks);
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                if (stacks[i].ItemId != seed) continue;
                byte[]? g = engine.Items.GetStackGenome(engine.Player, stacks[i].Slot);
                if (g != null && g.AsSpan().SequenceEqual(genome)) { found = true; break; }
            }
            Assert.True(found, "收获种子应携带地块基因组");
        }

        [Fact]
        public void 种子基因_存档往返()
        {
            string root = Path.Combine(Path.GetTempPath(), "utopia_m4_seed_" + Guid.NewGuid().ToString("N"));
            try
            {
                SimEngine a = SimEngine.Create(DataDir(), 20261030, root);
                a.StartNewGame(new Cell(0, 0), new Cell(1, 0));
                ushort seed = a.Content.ItemIdOf("item:wheat_seed");
                ushort cropId = a.Content.CropOfSeed(seed);
                Assert.True(a.Content.TryGetCrop(cropId, out CropDto crop));
                Assert.True(a.Content.TryGetGene(crop.GeneTableId, out GeneDto genes));
                byte[] genome = GenomeFor(genes, 1);
                a.GrantItemWithGenome(a.Player, seed, 3, genome);
                Assert.True(a.SaveGame(1));

                var b = SimEngine.Create(DataDir(), 20261030, root);
                Assert.True(b.LoadGame(1));

                Span<ItemStackView> stacks = stackalloc ItemStackView[ItemCore.MaxSlots];
                int n = b.Items.CopyInventory(b.Player, stacks);
                bool found = false;
                for (int i = 0; i < n; i++)
                {
                    if (stacks[i].ItemId != seed) continue;
                    byte[]? g = b.Items.GetStackGenome(b.Player, stacks[i].Slot);
                    if (g != null && g.AsSpan().SequenceEqual(genome)) { found = true; break; }
                }
                Assert.True(found, "读档后种子基因组应保留");
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
