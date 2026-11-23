using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;
using SimCore.Components;
using SimCore.Content;
using SimCore.Domain.BreedCore;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// B5-h 变异遗传:亲代已持有变异按自身 heredity_prob 独立掷骰,判定在繁殖(Cross)时定下,
    /// 结果随蛋记录/存档往返;孵化落成后经 0x106 Grant 走既有 ApplyMutation。
    /// </summary>
    public class MutationHeredityTests
    {
        /// <summary>测试用可继承变异(内容里均带 heredity_prob)。</summary>
        private static readonly string[] InheritableMutations =
        {
            "mutation:iron_blood", "mutation:thick_hide",
            "mutation:night_eyes", "mutation:beast_blood",
        };

        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static string TempRoot(string tag)
            => Path.Combine(Path.GetTempPath(), "utopia_b5h_" + tag + "_" + Guid.NewGuid().ToString("N"));

        /// <summary>复制 data/ 到临时目录,并把全部变异的 heredity_prob 改成指定值。</summary>
        private static string TempData(string heredityProb)
        {
            string dst = TempRoot("data");
            CopyDir(DataDir(), dst);
            string mutations = Path.Combine(dst, "mutations");
            foreach (string file in Directory.GetFiles(mutations))
            {
                JsonObject obj = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
                obj["heredity_prob"] = heredityProb;
                File.WriteAllText(file, obj.ToJsonString());
            }
            return dst;
        }

        private static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string file in Directory.GetFiles(src))
                File.Copy(file, Path.Combine(dst, Path.GetFileName(file)), overwrite: true);
            foreach (string dir in Directory.GetDirectories(src))
                CopyDir(dir, Path.Combine(dst, Path.GetFileName(dir)));
        }

        private static SimEngine NewEngine(string dataDir, ulong seed, string? saveRoot = null)
        {
            SimEngine engine = SimEngine.Create(dataDir, seed, saveRoot);
            engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
            return engine;
        }

        private static ushort MutationOf(SimEngine engine, string id)
        {
            ushort h = engine.Content.MutationIdOf(id);
            Assert.NotEqual((ushort)0, h);
            return h;
        }

        private static void Grant(SimEngine engine, EntityId target, ushort mutation)
        {
            TestSim.Directed(engine, EventIds.MutationChangeRequest, target, engine.Player,
                new MutationChangePayload(mutation, MutationModes.Grant, 0, 3));
        }

        /// <summary>每组亲代繁殖一次,孵化后按出生顺序返回每只子代继承到的变异签名。</summary>
        private static List<string> BreedAndHatch(SimEngine engine,
            List<(EntityId A, EntityId B)> pairs, ushort[] granted, bool saveBeforeHatch)
        {
            foreach ((EntityId a, EntityId b) in pairs)
            {
                foreach (ushort mutation in granted) Grant(engine, a, mutation);
                TestSim.Directed(engine, EventIds.BreedRequest, engine.Player, engine.Player,
                    new BreedPayload(a, b, engine.Player));
            }
            Assert.Equal(pairs.Count, engine.Breeds.EggCount);

            if (saveBeforeHatch)
            {
                Assert.True(engine.SaveGame(1));
                Assert.True(engine.LoadGame(1));
                Assert.Equal(pairs.Count, engine.Breeds.EggCount);
            }

            var born = new List<EntityId>();
            engine.Bus.Subscribe(EventIds.EntitySpawned, (in SimEvent ev) => born.Add(ev.Target));
            AdvanceUntilHatched(engine);
            Assert.Equal(pairs.Count, born.Count);

            var result = new List<string>(born.Count);
            foreach (EntityId id in born) result.Add(InheritedSignature(engine, id, granted));
            return result;
        }

        private static void AdvanceUntilHatched(SimEngine engine)
        {
            for (int i = 0; i <= BreedCore.HatchTicks && engine.Breeds.EggCount > 0; i++)
            {
                // 亲代会攻击玩家;保活避免测试受战斗结算干扰。
                if (engine.Entities.IsAlive(engine.Player))
                    engine.World.Get<CompStats>(engine.Player).Hp = Fp32.FromInt(9999);
                engine.Tick();
            }
            Assert.Equal(0, engine.Breeds.EggCount);
        }

        /// <summary>子代实际持有的、本次可继承集合内的变异(内容 ID,按字典序,便于跨种子比较)。</summary>
        private static string InheritedSignature(SimEngine engine, EntityId offspring, ushort[] granted)
        {
            var views = engine.Entities.MutationViewsOf(offspring);
            var kept = new List<string>();
            foreach (var view in views)
            {
                foreach (ushort mutation in granted)
                {
                    if (view.Id != mutation) continue;
                    kept.Add(view.StringId);
                    break;
                }
            }
            kept.Sort(StringComparer.Ordinal);
            return string.Join(",", kept);
        }

        private static string Signature(List<string> rows) => string.Join("/", rows);

        /// <summary>单对亲代、指定变异集合的继承结果签名。</summary>
        private static string RunOnePair(string dataDir, ulong seed, string[] mutationIds)
        {
            SimEngine engine = NewEngine(dataDir, seed);
            EntityId second = engine.SpawnMonster(new Cell(2, 0));
            Assert.True(second.IsValid);
            var granted = new ushort[mutationIds.Length];
            for (int i = 0; i < mutationIds.Length; i++) granted[i] = MutationOf(engine, mutationIds[i]);
            var pairs = new List<(EntityId, EntityId)> { (engine.Monster, second) };
            return Signature(BreedAndHatch(engine, pairs, granted, saveBeforeHatch: false));
        }

        /// <summary>两对亲代(共用 4 条可继承变异)的继承结果签名,用于存档往返对比。</summary>
        private static string RunTwoPairs(string dataDir, ulong seed, string? saveRoot)
        {
            SimEngine engine = NewEngine(dataDir, seed, saveRoot);
            EntityId b = engine.SpawnMonster(new Cell(2, 0));
            EntityId c = engine.SpawnMonster(new Cell(3, 0));
            EntityId d = engine.SpawnMonster(new Cell(4, 0));
            Assert.True(b.IsValid && c.IsValid && d.IsValid);
            var granted = new ushort[InheritableMutations.Length];
            for (int i = 0; i < granted.Length; i++) granted[i] = MutationOf(engine, InheritableMutations[i]);
            var pairs = new List<(EntityId, EntityId)> { (engine.Monster, b), (c, d) };
            return Signature(BreedAndHatch(engine, pairs, granted, saveBeforeHatch: saveRoot != null));
        }

        [Fact]
        public void 遗传_边界概率_必得与必不得()
        {
            string[] single = { "mutation:iron_blood" };
            string always = TempData("1.0");
            string never = TempData("0.0");
            try
            {
                Assert.Equal("mutation:iron_blood", RunOnePair(always, 20261123, single));
                Assert.Equal("", RunOnePair(never, 20261123, single));
            }
            finally
            {
                Directory.Delete(always, true);
                Directory.Delete(never, true);
            }
        }

        [Fact]
        public void 遗传_中间概率_确定性()
        {
            string[] pair = { "mutation:iron_blood", "mutation:night_eyes" };
            string data = TempData("0.5");
            try
            {
                string first = RunOnePair(data, 20261123, pair);
                Assert.Equal(first, RunOnePair(data, 20261123, pair));

                bool differs = false;
                for (ulong seed = 1; seed <= 8 && !differs; seed++)
                    differs = RunOnePair(data, seed, pair) != first;
                Assert.True(differs, "不同世界种子应可能产生不同的继承结果");
            }
            finally
            {
                Directory.Delete(data, true);
            }
        }

        [Fact]
        public void 遗传_非heredity类别_概率大于零即参与()
        {
            // 语义(PM 2026-11-23):trigger_category 只表示获取途径,与能否遗传无关;
            // 任何类别只要 heredity_prob > 0 都参与遗传判定。night_eyes 的 trigger_category 为 random。
            const string mutationId = "mutation:night_eyes";
            SimEngine probe = SimEngine.Create(DataDir(), 1);
            Assert.True(probe.Content.TryGetMutation(probe.Content.MutationIdOf(mutationId), out MutationDto dto));
            Assert.Equal(MutationCategory.Random, dto.Category);

            string[] single = { mutationId };
            string always = TempData("1.0");
            string never = TempData("0.0");
            try
            {
                Assert.Equal(mutationId, RunOnePair(always, 20261123, single));
                Assert.Equal("", RunOnePair(never, 20261123, single));
            }
            finally
            {
                Directory.Delete(always, true);
                Directory.Delete(never, true);
            }
        }

        [Fact]
        public void 遗传_存档往返_蛋内已定结果不重掷()
        {
            string data = TempData("0.5");
            string saveRoot = TempRoot("save");
            try
            {
                // 4 条变异 × 2 对亲代 = 8 位结果;若读档后重掷,两次签名逐位相同的概率仅 1/256。
                string baseline = RunTwoPairs(data, 20261123, null);
                string roundTrip = RunTwoPairs(data, 20261123, saveRoot);
                Assert.Equal(baseline, roundTrip);
            }
            finally
            {
                Directory.Delete(data, true);
                if (Directory.Exists(saveRoot)) Directory.Delete(saveRoot, true);
            }
        }
    }
}
