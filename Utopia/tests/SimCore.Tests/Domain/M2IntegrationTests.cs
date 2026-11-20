using System;
using System.IO;
using SimCore.Components;
using SimCore.Content;
using SimCore.Domain.BreedCore;
using SimCore.Domain.EconomyCore;
using SimCore.Domain.FarmCore;
using SimCore.Domain.EntityCore;
using SimCore.Domain.ItemCore;
using SimCore.Domain.MoralityCore;
using SimCore.Domain.QuestCore;
using SimCore.Domain.WorldCore;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>M2 中期种田验收:作物映射/生长/选种/卵生/经济/NPC/任务板/融合/被动。</summary>
    public class M2IntegrationTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static SimEngine NewEngine(ulong seed = 20261023)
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

        /// <summary>在 center 周围找 n 个可种植草地格(自然基底草 + 无采集物/无方块/无地块)。</summary>
        private static Cell[] FindGrassCells(SimEngine engine, Cell center, int n, int radius = 6)
        {
            var found = new Cell[n];
            int count = 0;
            for (int r = 1; r <= radius && count < n; r++)
            {
                for (int dy = -r; dy <= r && count < n; dy++)
                {
                    for (int dx = -r; dx <= r && count < n; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        var c = new Cell(center.X + dx, center.Y + dy);
                        if (!engine.WorldCore.IsCellLoaded(c)) continue;
                        if (engine.WorldCore.NaturalBase(c) != BlockIds.Grass) continue;
                        if (engine.WorldCore.GetBlock(c) != BlockIds.Grass) continue;
                        if (engine.FarmPlots.PlotIdAtCell(c) != 0) continue;
                        found[count++] = c;
                    }
                }
            }
            Assert.Equal(n, count);
            return found;
        }

        private static int Plant(SimEngine engine, EntityId actor, Cell cell, ushort seed)
        {
            int planted = 0;
            engine.Bus.Subscribe(EventIds.CropPlanted, (in SimEvent _) => planted++);
            Directed(engine, EventIds.PlantRequest, actor, actor, Fp32.Zero, new PlantPayload(cell, seed));
            return planted;
        }

        [Fact]
        public void 作物内容_全部种子映射到作物且基因表有效()
        {
            SimEngine engine = NewEngine();
            int seeds = 0;
            for (ushort h = 1; engine.Content.TryGetItem(h, out ItemDto item); h++)
            {
                if ((item.Tags & ItemTags.Seed) == 0) continue;
                // 橡实/松果(M1.5 树木副产物)暂无 crop 定义,不参与 28 种作物映射
                if (h == engine.Content.ItemIdOf("item:acorn")
                    || h == engine.Content.ItemIdOf("item:pinecone")) continue;
                seeds++;
                ushort cropId = engine.Content.CropOfSeed(h);
                Assert.True(cropId != 0, $"种子 {h} 未映射到作物");
                Assert.True(engine.Content.TryGetCrop(cropId, out CropDto crop));
                Assert.True(crop.Stages.Length >= 1);
                Assert.True(crop.Yields.Length >= 1);
                Assert.Equal(h, crop.SeedItemId);
                Assert.True(engine.Content.TryGetGene(crop.GeneTableId, out GeneDto gene));
                Assert.True(gene.Loci.Length >= 3);
            }
            Assert.Equal(28, seeds);
        }

        [Fact]
        public void 种田闭环_播种生长收获留种与熟练度()
        {
            SimEngine engine = NewEngine();
            KillMonster(engine);
            Cell center = engine.World.Get<CompPosition>(engine.Player).Cell;
            Cell cell = FindGrassCells(engine, center, 1, 3)[0];
            engine.World.Get<CompPosition>(engine.Player).Cell = cell;
            ushort seed = engine.Content.ItemIdOf("item:wheat_seed");
            ushort wheat = engine.Content.ItemIdOf("item:wheat");
            engine.GrantItem(engine.Player, seed, 2);
            Assert.Equal(1, Plant(engine, engine.Player, cell, seed));
            Assert.Equal(1, engine.Items.Count(engine.Player, seed));

            engine.DebugFarmAdvance(60000);
            int plotId = engine.FarmPlots.PlotIdAtCell(cell);
            Assert.NotEqual(0, plotId);
            Assert.True(engine.FarmPlots.IsMature(plotId), "小麦应成熟");

            int harvested = 0;
            engine.Bus.Subscribe(EventIds.CropHarvested, (in SimEvent _) => harvested++);
            Directed(engine, EventIds.HarvestRequest, engine.Player, engine.Player, Fp32.Zero,
                new HarvestPayload(plotId));
            Assert.Equal(1, harvested);
            Assert.True(engine.Items.Count(engine.Player, wheat) > 0, "应收获小麦");
            Assert.True(engine.Items.Count(engine.Player, seed) > 0, "应留种");
            Assert.True(engine.Entities.Proficiency(engine.Player,
                engine.Content.SkillIdOf("skill:farming")) > 0, "收获应计入耕作熟练度");
        }

        [Fact]
        public void 选种_杂交写入品种库且后续播种继承()
        {
            SimEngine engine = NewEngine();
            KillMonster(engine);
            Cell center = engine.World.Get<CompPosition>(engine.Player).Cell;
            Cell[] cells = FindGrassCells(engine, center, 3, 3);
            engine.World.Get<CompPosition>(engine.Player).Cell = cells[0];
            ushort seed = engine.Content.ItemIdOf("item:wheat_seed");
            engine.GrantItem(engine.Player, seed, 4);
            Assert.Equal(1, Plant(engine, engine.Player, cells[0], seed));
            Assert.Equal(1, Plant(engine, engine.Player, cells[1], seed));
            engine.DebugFarmAdvance(60000);

            int plotA = engine.FarmPlots.PlotIdAtCell(cells[0]);
            int plotB = engine.FarmPlots.PlotIdAtCell(cells[1]);
            Assert.True(engine.FarmPlots.IsMature(plotA));
            Assert.True(engine.FarmPlots.IsMature(plotB));

            int crossed = 0;
            engine.Bus.Subscribe(EventIds.CropCrossed, (in SimEvent _) => crossed++);
            Directed(engine, EventIds.CropCrossRequest, engine.Player, engine.Player, Fp32.Zero,
                new CropCrossPayload(plotA, plotB));
            Assert.Equal(1, crossed);

            ushort cropId = engine.FarmPlots.GetPlot(plotA).CropId;
            ReadOnlySpan<byte> cultivar = engine.FarmPlots.GetCultivar(cropId);
            Assert.True(cultivar.Length > 0);
            Assert.True(engine.Content.TryGetCrop(cropId, out CropDto crop));
            Assert.True(engine.Content.TryGetGene(crop.GeneTableId, out GeneDto gene));
            Assert.True(GeneticsEngine.Validate(cultivar, gene));

            // 后续播种使用品种库(同一基因组)
            Assert.Equal(1, Plant(engine, engine.Player, cells[2], seed));
            int plotC = engine.FarmPlots.PlotIdAtCell(cells[2]);
            Assert.NotEqual(0, plotC);
            Assert.Equal(cultivar.Length, engine.FarmPlots.GetCultivar(cropId).Length);
        }

        [Fact]
        public void 卵生_产蛋孵化与存档往返()
        {
            string saveRoot = Path.Combine(Path.GetTempPath(), "simcore_m2_save_" + Guid.NewGuid().ToString("N"));
            try
            {
                SimEngine engine = SimEngine.Create(DataDir(), 20261023, saveRoot);
                engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
                EntityId second = engine.SpawnMonster(new Cell(2, 0));
                int laid = 0, born = 0;
                engine.Bus.Subscribe(EventIds.EggLaid, (in SimEvent _) => laid++);
                engine.Bus.Subscribe(EventIds.OffspringBorn, (in SimEvent _) => born++);

                Directed(engine, EventIds.BreedRequest, engine.Player, engine.Player, Fp32.Zero,
                    new BreedPayload(engine.Monster, second, engine.Player));
                Assert.Equal(1, laid);
                Assert.Equal(1, engine.Breeds.EggCount);
                Assert.Equal(0, born);

                Assert.True(engine.SaveGame(1));
                Assert.True(engine.LoadGame(1));
                Assert.Equal(1, engine.Breeds.EggCount);

                engine.DebugFarmAdvance(BreedCore.HatchTicks + 20);
                Assert.Equal(1, born);
                Assert.Equal(0, engine.Breeds.EggCount);
            }
            finally
            {
                if (Directory.Exists(saveRoot)) Directory.Delete(saveRoot, true);
            }
        }

        [Fact]
        public void 经济_商店库存买卖价差与道德封锁()
        {
            SimEngine engine = NewEngine();
            ushort seed = engine.Content.ItemIdOf("item:wheat_seed");
            Assert.True(engine.Economy.Stock(1, seed) > 0);
            Fp32 buy = engine.Economy.PriceFor(engine.Player, 1, seed, PricingModel.OrderSide.Buy);
            Fp32 sell = engine.Economy.PriceFor(engine.Player, 1, seed, PricingModel.OrderSide.Sell);
            Assert.True(buy.Raw > sell.Raw, "买价应高于卖价");

            int before = engine.Items.Count(engine.Player, seed);
            int stockBefore = engine.Economy.Stock(1, seed);
            Directed(engine, EventIds.TradeRequest, engine.Player, engine.Player, Fp32.Zero,
                new TradePayload(1, seed, 2, PricingModel.OrderSide.Buy));
            Assert.Equal(before + 2, engine.Items.Count(engine.Player, seed));
            Assert.Equal(stockBefore - 2, engine.Economy.Stock(1, seed));

            // 警惕:价格翻倍仍可交易
            engine.World.Get<CompMorality>(engine.Player).Morality = -1;
            Fp32 wary = engine.Economy.PriceFor(engine.Player, 1, seed, PricingModel.OrderSide.Buy);
            Assert.Equal(buy.Raw * 2, wary.Raw);
            Assert.True(engine.Economy.CanTrade(engine.Player, 1));

            // 敌视:封锁交易
            engine.World.Get<CompMorality>(engine.Player).Morality = -300;
            Assert.False(engine.Economy.CanTrade(engine.Player, 1));
            int guarded = engine.Items.Count(engine.Player, seed);
            Directed(engine, EventIds.TradeRequest, engine.Player, engine.Player, Fp32.Zero,
                new TradePayload(1, seed, 1, PricingModel.OrderSide.Buy));
            Assert.Equal(guarded, engine.Items.Count(engine.Player, seed));
        }

        [Fact]
        public void NPC_农民自主播种与守卫追击通缉玩家()
        {
            SimEngine engine = NewEngine();
            KillMonster(engine);
            Cell center = engine.World.Get<CompPosition>(engine.Player).Cell;
            Cell farmCell = FindGrassCells(engine, center, 1, 3)[0];
            EntityId farmer = engine.SpawnNpc(farmCell, NpcRoles.Farmer, 0);
            Assert.True(farmer.IsValid);

            // B2a:队友只在工作区内干活;农民必须先有工作区。
            Cell farmerCell = engine.World.Get<CompPosition>(farmer).Cell;
            Assert.True(engine.WorldCore.TryCreateWorkArea(farmerCell, engine.Player, out uint areaId));
            Assert.True(engine.WorldCore.TryBindTeammate(areaId, farmer));

            engine.DebugFarmAdvance(3000);
            int owned = 0;
            for (int i = 0; i < engine.FarmPlots.PlotCount; i++)
                if (engine.FarmPlots.GetPlotAt(i).Owner == farmer) owned++;
            Assert.True(owned > 0, "农民应自主播种至少一块地");

            // 通缉玩家:守卫应主动攻击(以距离/伤害事件观测)
            Cell guardCell = FindGrassCells(engine, center, 1, 4)[0];
            EntityId guard = engine.SpawnNpc(guardCell, NpcRoles.Guard, 0);
            Assert.True(guard.IsValid);
            engine.World.Get<CompMorality>(engine.Player).Morality = -600;
            int hitByGuard = 0;
            engine.Bus.Subscribe(EventIds.EntityDamaged, (in SimEvent ev) =>
            {
                if (ev.Source == guard) hitByGuard++;
            });
            engine.DebugFarmAdvance(500);
            Assert.True(hitByGuard > 0, "守卫应攻击通缉玩家");
        }

        [Fact]
        public void 任务_动态任务板刷新接取与保存()
        {
            SimEngine engine = NewEngine();
            Assert.True(engine.Quests.BoardCount > 0, "开档应生成动态任务板");
            QuestBoardView offer = engine.Quests.BoardAt(0);
            Assert.NotEqual((ushort)0, offer.QuestRef);
            Assert.NotEqual((ushort)0, offer.TargetRef);

            int accepted = 0;
            engine.Bus.Subscribe(EventIds.QuestAccepted, (in SimEvent _) => accepted++);
            Directed(engine, EventIds.QuestAcceptRequest, engine.Player, engine.Player, Fp32.Zero,
                new QuestAcceptPayload(0, default, 0));
            Assert.Equal(1, accepted);
            Assert.Equal(1, engine.Quests.InstanceCount(engine.Player));
            ushort questRef = engine.Quests.InstanceQuestAt(engine.Player, 0);
            Assert.True(engine.Quests.TryGetInstance(engine.Player, questRef, out QuestInstanceView view));
            Assert.Equal(offer.TargetRef, view.TargetRef);
            Assert.Equal(offer.Count, view.Target);
        }

        [Fact]
        public void 融合知识_新增规则零代码触发()
        {
            SimEngine engine = NewEngine();
            int unlocked = 0;
            ushort knowledge = 0;
            engine.Bus.Subscribe(EventIds.KnowledgeUnlocked, (in SimEvent ev) =>
            {
                var info = engine.Arena.GetRef<KnowledgeInfoPayload>(ev.Payload);
                if (info.KnowledgeId == engine.Content.KnowledgeIdOf("knowledge:beast_fodder"))
                {
                    unlocked++;
                    knowledge = info.KnowledgeId;
                }
            });

            Directed(engine, EventIds.ExpGrantRequest, engine.Player, default, Fp32.FromInt(30),
                new ExpGrantPayload(30, engine.Content.SkillIdOf("skill:farming")));
            Assert.Equal(0, unlocked);
            Directed(engine, EventIds.ExpGrantRequest, engine.Player, default, Fp32.FromInt(30),
                new ExpGrantPayload(30, engine.Content.SkillIdOf("skill:herding")));
            Assert.Equal(1, unlocked);
            Assert.Equal(engine.Content.KnowledgeIdOf("knowledge:beast_fodder"), knowledge);
        }

        [Fact]
        public void 被动内容_任务奖励挂接新被动()
        {
            SimEngine engine = NewEngine();
            uint passive = engine.Content.PassiveIdOf("passive:farm_green_thumb");
            Assert.NotEqual(0u, passive);

            ushort questRef = 0;
            for (ushort h = 1; engine.Content.TryGetQuest(h, out QuestDto q); h++)
            {
                if (q.Stages.Length == 0 || q.Stages[0].Objectives.Length == 0) continue;
                if (q.Stages[0].Reward.PassiveId == passive) { questRef = h; break; }
            }
            Assert.NotEqual((ushort)0, questRef);

            Directed(engine, EventIds.QuestAcceptRequest, engine.Player, engine.Player, Fp32.Zero,
                new QuestAcceptPayload(questRef, default));
            ushort carrot = engine.Content.ItemIdOf("item:carrot");
            engine.GrantItem(engine.Player, carrot, 3);
            engine.Tick(); // 0x168 在 tick 安全点冲刷 → 任务完成 → 被动奖励

            ReadOnlySpan<uint> passives = engine.Entities.GetPassives(engine.Player);
            bool has = false;
            for (int i = 0; i < passives.Length; i++) if (passives[i] == passive) has = true;
            Assert.True(has, "完成任务应挂接 passive:farm_green_thumb");
        }

        [Fact]
        public void 道德_杀死NPC扣分并进入警惕()
        {
            SimEngine engine = NewEngine();
            KillMonster(engine);
            Cell center = engine.World.Get<CompPosition>(engine.Player).Cell;
            Cell npcCell = FindGrassCells(engine, center, 1, 5)[0];
            EntityId npc = engine.SpawnNpc(npcCell, NpcRoles.Farmer, 0);
            Assert.True(npc.IsValid);

            // 0x109 → 0x180 → 0x188 位于事件深度 4,事实事件会被 3 层守卫丢弃;
            // 但道德状态在计入点已落账(表现层经轮询显示),这里直接断言状态。
            Directed(engine, EventIds.DamageRequest, npc, engine.Player, Fp32.FromInt(9999),
                new DamagePayload(DamageType.True, 0));
            int morality = engine.Morality.Morality(engine.Player);
            Assert.Equal(-80, morality);
            Assert.Equal(MoralityState.Wary, engine.Morality.State(engine.Player));
        }

        [Fact]
        public void 道德_偷摘NPC作物扣分()
        {
            SimEngine engine = NewEngine();
            KillMonster(engine);
            Cell center = engine.World.Get<CompPosition>(engine.Player).Cell;
            Cell farmCell = FindGrassCells(engine, center, 1, 3)[0];
            EntityId farmer = engine.SpawnNpc(farmCell, NpcRoles.Farmer, 0);
            Assert.True(farmer.IsValid);
            engine.World.Remove<CompAI>(farmer); // 停用 AI,保证作物留在地里

            ushort seed = engine.Content.ItemIdOf("item:wheat_seed");
            Assert.True(engine.Items.Count(farmer, seed) > 0);
            Directed(engine, EventIds.PlantRequest, farmer, farmer, Fp32.Zero,
                new PlantPayload(farmCell, seed));
            int plotId = engine.FarmPlots.PlotIdAtCell(farmCell);
            Assert.NotEqual(0, plotId);
            Assert.Equal(farmer, engine.FarmPlots.GetPlot(plotId).Owner);

            engine.DebugFarmAdvance(60000);
            Assert.True(engine.FarmPlots.IsMature(plotId));

            engine.World.Get<CompPosition>(engine.Player).Cell = farmCell;
            int before = engine.Morality.Morality(engine.Player);
            Directed(engine, EventIds.HarvestRequest, engine.Player, engine.Player, Fp32.Zero,
                new HarvestPayload(plotId));
            Assert.Equal(before - 50, engine.Morality.Morality(engine.Player));
        }

        [Fact]
        public void NPC_夜宿保暖_快进一天仍存活()
        {
            SimEngine engine = NewEngine();
            KillMonster(engine);
            Cell center = engine.World.Get<CompPosition>(engine.Player).Cell;
            Cell[] cells = FindGrassCells(engine, center, 2, 5);
            EntityId a = engine.SpawnNpc(cells[0], NpcRoles.Farmer, 0);
            EntityId b = engine.SpawnNpc(cells[1], NpcRoles.Merchant, 0);
            Assert.True(a.IsValid && b.IsValid);
            engine.DebugFarmAdvance(40000);
            Assert.Equal(2, engine.NpcCount);
            Assert.True(engine.Entities.IsAlive(a) && engine.Entities.IsAlive(b));
        }

        [Fact]
        public void 存档_M2农场品种与任务板往返()
        {
            string saveRoot = Path.Combine(Path.GetTempPath(), "simcore_m2_state_" + Guid.NewGuid().ToString("N"));
            try
            {
                SimEngine engine = SimEngine.Create(DataDir(), 20261023, saveRoot);
                engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
                KillMonster(engine);
                Cell center = engine.World.Get<CompPosition>(engine.Player).Cell;
                Assert.Equal(4, engine.SpawnTownNpcs(center));
                Assert.Equal(4, engine.NpcCount);
                Cell[] cells = FindGrassCells(engine, center, 2, 3);
                ushort seed = engine.Content.ItemIdOf("item:wheat_seed");
                engine.GrantItem(engine.Player, seed, 4);
                Assert.Equal(1, Plant(engine, engine.Player, cells[0], seed));
                Assert.Equal(1, Plant(engine, engine.Player, cells[1], seed));
                engine.DebugFarmAdvance(60000);
                int plotA = engine.FarmPlots.PlotIdAtCell(cells[0]);
                int plotB = engine.FarmPlots.PlotIdAtCell(cells[1]);
                ushort cropId = engine.FarmPlots.GetPlot(plotA).CropId;
                Directed(engine, EventIds.CropCrossRequest, engine.Player, engine.Player, Fp32.Zero,
                    new CropCrossPayload(plotA, plotB));
                Assert.True(engine.FarmPlots.GetCultivar(cropId).Length > 0);

                Directed(engine, EventIds.QuestAcceptRequest, engine.Player, engine.Player, Fp32.Zero,
                    new QuestAcceptPayload(0, default, 0));
                Assert.Equal(1, engine.Quests.InstanceCount(engine.Player));
                Assert.True(engine.Quests.BoardCount > 0);

                Assert.True(engine.SaveGame(1));
                Assert.True(engine.LoadGame(1));
                Assert.True(engine.FarmPlots.GetCultivar(cropId).Length > 0, "品种库应入档");
                Assert.Equal(1, engine.Quests.InstanceCount(engine.Player));
                Assert.True(engine.Quests.BoardCount > 0);
                Assert.Equal(cropId, engine.FarmPlots.GetPlot(plotA).CropId);
                Assert.Equal(4, engine.NpcCount);
            }
            finally
            {
                if (Directory.Exists(saveRoot)) Directory.Delete(saveRoot, true);
            }
        }

        private static void KillMonster(SimEngine engine)
        {
            Directed(engine, EventIds.DamageRequest, engine.Monster, default, Fp32.FromInt(9999),
                new DamagePayload(DamageType.True, 0));
            engine.Tick();
        }
    }
}
