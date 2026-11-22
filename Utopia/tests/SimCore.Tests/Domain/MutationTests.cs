using System;
using System.Collections.Generic;
using System.IO;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// B5-a 食用变异物:0x130 Food → 权重随机选变异 → 0x106 Grant(EntityCore 落地)。
    /// 覆盖属性修正、同种子确定性、存档往返。
    /// </summary>
    public class MutationTests
    {
        private const ushort MutationScanLimit = 256;

        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static string TempRoot()
            => Path.Combine(Path.GetTempPath(), "utopia_b5a_" + Guid.NewGuid().ToString("N"));

        private static HashSet<ushort> OwnedMutations(SimEngine engine)
        {
            var owned = new HashSet<ushort>();
            for (ushort h = 1; h < MutationScanLimit; h++)
                if (engine.Entities.HasMutation(engine.Player, h)) owned.Add(h);
            return owned;
        }

        /// <summary>吃一颗变异物;返回本次新获得的变异句柄(0 = 没有新增)。</summary>
        private static ushort EatMutagen(SimEngine engine, ushort mutagen, HashSet<ushort> owned)
        {
            // 食物分支在饥饿满时拒绝,先清空饥饿保证每次都进入结算。
            engine.World.Get<CompNeeds>(engine.Player).Hunger = Fp32.Zero;
            Assert.True(engine.GrantItem(engine.Player, mutagen, 1));
            engine.EnqueueCommand(new SimCommand(CommandIds.UseItem, engine.Player, mutagen, 0));
            engine.Tick();

            for (ushort h = 1; h < MutationScanLimit; h++)
            {
                if (!owned.Contains(h) && engine.Entities.HasMutation(engine.Player, h))
                {
                    owned.Add(h);
                    return h;
                }
            }
            return 0;
        }

        [Fact]
        public void 变异_食用变异物_数量加一并改变属性()
        {
            SimEngine engine = TestSim.NewEngine();
            ushort mutagen = engine.Content.ItemIdOf("item:mutagen");
            Assert.NotEqual((ushort)0, mutagen);

            HashSet<ushort> owned = OwnedMutations(engine);
            int beforeCount = owned.Count;
            var beforeStats = new Dictionary<StatKey, int>();
            for (ushort k = 1; k < 64; k++)
                beforeStats[(StatKey)k] = engine.Entities.GetStat(engine.Player, (StatKey)k).Raw;

            ushort gained = EatMutagen(engine, mutagen, owned);
            Assert.NotEqual((ushort)0, gained);
            Assert.Equal(beforeCount + 1, owned.Count);

            // 属性变化量必须等于 data/mutations 中该变异的修正项(数据驱动,不写死数值)。
            Assert.True(engine.Content.TryGetMutation(gained, out MutationDto dto));
            Assert.NotEmpty(dto.StatEffects);
            foreach (StatModifier effect in dto.StatEffects)
            {
                Assert.Equal(StatMode.Add, effect.Mode);
                int after = engine.Entities.GetStat(engine.Player, (StatKey)effect.StatKey).Raw;
                Assert.Equal(beforeStats[(StatKey)effect.StatKey] + effect.Value.Raw, after);
            }
        }

        [Fact]
        public void 变异_同种子结果一致_换种子不同()
        {
            ushort mutagenProbe = TestSim.NewEngine().Content.ItemIdOf("item:mutagen");
            Assert.NotEqual((ushort)0, mutagenProbe);

            List<ushort> first = RunSequence(20261122);
            List<ushort> second = RunSequence(20261122);
            List<ushort> other = RunSequence(20261123);

            Assert.Equal(first, second);
            Assert.NotEqual(first, other);
            Assert.Equal(5, first.Count); // 5 条变异全部按加权序被抽到
        }

        private static List<ushort> RunSequence(ulong seed)
        {
            SimEngine engine = TestSim.NewEngine(seed);
            ushort mutagen = engine.Content.ItemIdOf("item:mutagen");
            Assert.NotEqual((ushort)0, mutagen);

            var sequence = new List<ushort>();
            var owned = new HashSet<ushort>();
            for (int i = 0; i < 5; i++)
            {
                ushort gained = EatMutagen(engine, mutagen, owned);
                Assert.NotEqual((ushort)0, gained);
                sequence.Add(gained);
            }
            return sequence;
        }

        [Fact]
        public void 变异_存档往返_保留变异与属性()
        {
            string root = TempRoot();
            try
            {
                SimEngine a = SimEngine.Create(DataDir(), 20261122, root);
                a.StartNewGame(new Cell(0, 0), new Cell(1, 0));
                ushort mutagen = a.Content.ItemIdOf("item:mutagen");
                Assert.NotEqual((ushort)0, mutagen);

                var owned = new HashSet<ushort>();
                ushort gained = EatMutagen(a, mutagen, owned);
                Assert.NotEqual((ushort)0, gained);
                Assert.True(a.Content.TryGetMutation(gained, out MutationDto dto));

                var statsBefore = new Dictionary<StatKey, int>();
                foreach (StatModifier effect in dto.StatEffects)
                {
                    StatKey key = (StatKey)effect.StatKey;
                    statsBefore[key] = a.Entities.GetStat(a.Player, key).Raw;
                }
                Assert.True(a.SaveGame(1));

                SimEngine b = SimEngine.Create(DataDir(), 20261122, root);
                Assert.True(b.LoadGame(1));

                Assert.Equal(owned, OwnedMutations(b));
                foreach (StatModifier effect in dto.StatEffects)
                {
                    StatKey key = (StatKey)effect.StatKey;
                    Assert.Equal(statsBefore[key], b.Entities.GetStat(b.Player, key).Raw);
                }
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
