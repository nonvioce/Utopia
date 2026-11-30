using System;
using System.Collections.Generic;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// B5-g 变异物获取途径:配方可合成(含材料不足拒绝)、掉落表条目按权重生效、
    /// 掉落/合成拿到变异物后食用仍能触发变异(获取 → 触发全链路)。
    /// </summary>
    public class MutagenAccessTests
    {
        private const ushort MutationScanLimit = 256;

        private static ushort Mutagen(SimEngine engine)
        {
            ushort mutagen = engine.Content.ItemIdOf("item:mutagen");
            Assert.NotEqual((ushort)0, mutagen);
            return mutagen;
        }

        private static RecipeDto LoadRecipe(SimEngine engine)
        {
            ushort recipe = engine.Content.RecipeIdOf("recipe:mutagen");
            Assert.NotEqual((ushort)0, recipe);
            Assert.True(engine.Content.TryGetRecipe(recipe, out RecipeDto dto));
            return dto;
        }

        /// <summary>取采集物的掉落表 DTO(采集源 → loot:<source>)。</summary>
        private static LootTableDto LootOf(SimEngine engine, string gatherableId)
        {
            ushort gatherable = engine.Content.GatherableIdOf(gatherableId);
            Assert.NotEqual((ushort)0, gatherable);
            Assert.True(engine.Content.TryGetGatherable(gatherable, out GatherableDto dto));
            Assert.NotEqual(0u, dto.LootTableId);
            Assert.True(engine.Content.TryGetLootTable(dto.LootTableId, out LootTableDto table));
            return table;
        }

        private static int IndexOf(LootTableDto table, ushort itemId)
        {
            for (int i = 0; i < table.Entries.Length; i++)
                if (table.Entries[i].ItemId == itemId) return i;
            return -1;
        }

        // 红点:去掉 data/recipes/mutagen.json → RecipeIdOf("recipe:mutagen")==0;
        // 去掉 ItemCore 的 0x161 材料检查/拒绝分支 → 材料不足用例合成成功或日志不符。
        [Fact]
        public void 变异物_配方可合成()
        {
            SimEngine engine = TestSim.NewEngine();
            ushort mutagen = Mutagen(engine);
            RecipeDto recipe = LoadRecipe(engine);

            // 配方语义:3 种常见材料各 1 件 → 变异物 ×1,无工作站/知识门槛,有工时。
            Assert.Equal(mutagen, recipe.Output.ItemId);
            Assert.Equal(1, recipe.Output.Count);
            Assert.Equal((ushort)0, recipe.StationItemId);
            Assert.Equal((ushort)0, recipe.StationBlockId);
            Assert.Equal((ushort)0, recipe.KnowledgeReq);
            Assert.True(recipe.TimeTicks > 0);
            Assert.Equal(3, recipe.Inputs.Length);
            foreach (RecipeInputSpec input in recipe.Inputs)
                Assert.Equal(1, input.Count);

            // 材料各 1 件 → 合成成功
            foreach (RecipeInputSpec input in recipe.Inputs)
                Assert.True(engine.GrantItem(engine.Player, input.ItemId, 1));
            engine.EnqueueCommand(new SimCommand(CommandIds.Craft, engine.Player, recipe.Id, 1));
            for (int i = 0; i < recipe.TimeTicks + 2; i++) engine.Tick();

            Assert.Equal(1, engine.Items.Count(engine.Player, mutagen));
            foreach (RecipeInputSpec input in recipe.Inputs)
                Assert.Equal(0, engine.Items.Count(engine.Player, input.ItemId));

            // 材料不足 → 拒绝且不扣已有材料;日志文案指向缺失材料的需求量
            Action<SimLog.Level, string>? oldSink = SimLog.Sink;
            SimLog.Level oldLevel = SimLog.MinLevel;
            SimLog.Clear();
            SimLog.Sink = (_, _) => { };
            SimLog.MinLevel = SimLog.Level.Debug;
            try
            {
                SimEngine poor = TestSim.NewEngine();
                RecipeInputSpec given = recipe.Inputs[0];
                RecipeInputSpec missing = recipe.Inputs[1];
                Assert.True(poor.GrantItem(poor.Player, given.ItemId, 1));
                poor.EnqueueCommand(new SimCommand(CommandIds.Craft, poor.Player, recipe.Id, 1));
                poor.Tick();

                Assert.Equal(0, poor.Items.Count(poor.Player, mutagen));
                Assert.Equal(1, poor.Items.Count(poor.Player, given.ItemId)); // 先检查后扣,不消耗
                string expected = $"材料 {missing.ItemId} 不足(需 1)";
                Assert.Contains(SimLog.Recent(16), line => line.Contains("0x161 拒绝") && line.Contains(expected));
            }
            finally
            {
                SimLog.MinLevel = oldLevel;
                SimLog.Sink = oldSink;
                SimLog.Clear();
            }
        }

        // 红点:从 shroom_crystal_vein 掉落表删掉 item:mutagen 条目 → IndexOf==-1;
        // 把条目 weight 改为 0 → 抽取永不出货;把 weight 调离谱 → 频次/权重比断言超界。
        //
        // 种子与期望次数换算(luck=0、drop_rate=0,rare 不改有效权重):
        //   shroom_crystal_vein 权重 = 100(crystal) + 30(amethyst) + 20(emerald) + 5(mutagen) = 155;
        //   每次抽取命中变异物概率 = 5/155 ≈ 3.226%;
        //   固定种子 20261123 抽 5000 次,期望命中 = 5000 × 5 / 155 ≈ 161 次(sd≈12.5);
        //   断言区间取期望 ±30% = [112, 209],约 4σ,既排除 0 次也排除权重失效。
        [Fact]
        public void 变异物_掉落表可用且权重生效()
        {
            SimEngine engine = TestSim.NewEngine();
            ushort mutagen = Mutagen(engine);

            // 两处采集源都挂上变异物条目:稀有、单件。
            string[] sources = { "gatherable:shroom_crystal_vein", "gatherable:obsidian_vein" };
            var tables = new LootTableDto[sources.Length];
            for (int i = 0; i < sources.Length; i++)
            {
                tables[i] = LootOf(engine, sources[i]);
                int idx = IndexOf(tables[i], mutagen);
                Assert.True(idx >= 0, $"{sources[i]} 的掉落表缺少 item:mutagen 条目");
                Assert.True(tables[i].Entries[idx].Rare);
                Assert.True(tables[i].Entries[idx].Weight > 0);
                Assert.Equal(1, tables[i].Entries[idx].CountMin);
                Assert.Equal(1, tables[i].Entries[idx].CountMax);
            }

            // 固定种子抽 5000 次:出现频次与 weight 成比例(luck=0 → 有效权重即 weight)。
            LootTableDto table = tables[0];
            int mutagenIndex = IndexOf(table, mutagen);
            int mutagenWeight = table.Entries[mutagenIndex].Weight;
            // 钉死调参:权重改成别的值时,必须同批更新期望区间与数据手册,不允许静默漂移。
            Assert.Equal(5, mutagenWeight);
            int otherIndex = -1;
            long total = 0;
            for (int i = 0; i < table.Entries.Length; i++)
            {
                total += Math.Max(0, table.Entries[i].Weight);
                if (otherIndex < 0 && i != mutagenIndex) otherIndex = i;
            }
            Assert.True(otherIndex >= 0);

            const int draws = 5000;
            int mutagenHits = 0;
            var otherHits = new int[table.Entries.Length];
            var rng = RngStream.Create(20261123);
            Span<LootEntryResult> results = stackalloc LootEntryResult[LootTable.MaxOutput];
            for (int i = 0; i < draws; i++)
            {
                int n = LootTable.Roll(ref rng, Fp32.Zero, Fp32.Zero, in table, engine.Content, results);
                for (int k = 0; k < n; k++)
                {
                    if (results[k].ItemId == mutagen) mutagenHits++;
                    for (int e = 0; e < table.Entries.Length; e++)
                        if (table.Entries[e].ItemId == results[k].ItemId) otherHits[e]++;
                }
            }

            Assert.True(mutagenHits > 0, "5000 次抽取应至少出现一次 item:mutagen");
            int expected = (int)(draws * (long)mutagenWeight / total);
            Assert.InRange(mutagenHits, expected * 7 / 10, expected * 13 / 10);

            // 与同表另一条目的出现比应贴近权重比(排除 RNG 偏差导致的「恒真」)。
            int otherWeight = table.Entries[otherIndex].Weight;
            long lhs = (long)mutagenHits * otherWeight;
            long rhs = (long)otherHits[otherIndex] * mutagenWeight;
            Assert.True(otherHits[otherIndex] > 0);
            long tolerance = Math.Max(1, rhs / 4);
            Assert.InRange(lhs, rhs - tolerance, rhs + tolerance);
        }

        // 红点:掉落表删掉 mutagen 条目 → 5000 抽拿不到;去掉 SurvivalCore 的 mutagen 标签分支
        // (0x130 Consume 后 GrantRandomMutation)→ 食用不产生变异,newCount==0;
        // 去掉 EntityCore 的 0x106 Grant 落地 → 变异计数 +1 但属性修正未生效。
        [Fact]
        public void 变异物_全链路()
        {
            SimEngine engine = TestSim.NewEngine();
            ushort mutagen = Mutagen(engine);

            // 1) 掉落:按真实掉落表抽取,直到拿到变异物(固定种子,结果可复现)。
            LootTableDto table = LootOf(engine, "gatherable:shroom_crystal_vein");
            var rng = RngStream.Create(20261123);
            Span<LootEntryResult> results = stackalloc LootEntryResult[LootTable.MaxOutput];
            int dropCount = 0;
            for (int i = 0; i < 5000 && dropCount == 0; i++)
            {
                int n = LootTable.Roll(ref rng, Fp32.Zero, Fp32.Zero, in table, engine.Content, results);
                for (int k = 0; k < n; k++)
                    if (results[k].ItemId == mutagen) { dropCount = results[k].Count; break; }
            }
            Assert.Equal(1, dropCount);
            Assert.True(engine.GrantItem(engine.Player, mutagen, dropCount));
            Assert.Equal(1, engine.Items.Count(engine.Player, mutagen));

            // 2) 食用:饥饿满时拒绝,先清空饥饿再结算(B5-a 同款)。
            var owned = new HashSet<ushort>();
            for (ushort h = 1; h < MutationScanLimit; h++)
                if (engine.Entities.HasMutation(engine.Player, h)) owned.Add(h);
            int before = owned.Count;
            var statsBefore = new Dictionary<StatKey, int>();
            for (ushort k = 1; k < 64; k++)
                statsBefore[(StatKey)k] = engine.Entities.GetStat(engine.Player, (StatKey)k).Raw;

            engine.World.Get<CompNeeds>(engine.Player).Hunger = Fp32.Zero;
            engine.EnqueueCommand(new SimCommand(CommandIds.UseItem, engine.Player, mutagen, 0));
            engine.Tick();

            // 3) 变异数恰好 +1,且新增变异的属性修正已落地(B5-a 同款断言)。
            ushort gained = 0;
            int newCount = 0;
            for (ushort h = 1; h < MutationScanLimit; h++)
            {
                if (owned.Contains(h) || !engine.Entities.HasMutation(engine.Player, h)) continue;
                gained = gained == 0 ? h : gained;
                newCount++;
            }
            Assert.Equal(1, newCount);
            Assert.NotEqual((ushort)0, gained);
            Assert.Equal(0, engine.Items.Count(engine.Player, mutagen));

            Assert.True(engine.Content.TryGetMutation(gained, out MutationDto dto));
            Assert.NotEmpty(dto.StatEffects);
            foreach (StatModifier effect in dto.StatEffects)
            {
                Assert.Equal(StatMode.Add, effect.Mode);
                int after = engine.Entities.GetStat(engine.Player, (StatKey)effect.StatKey).Raw;
                Assert.Equal(statsBefore[(StatKey)effect.StatKey] + effect.Value.Raw, after);
            }
        }
    }
}
