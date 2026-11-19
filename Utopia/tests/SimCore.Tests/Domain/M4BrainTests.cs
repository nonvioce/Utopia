using System;
using System.IO;
using SimCore.Components;
using SimCore.Content;
using SimCore.Domain.AICore;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>M4 效用 AI:可选 brains 表、角色/种族绑定、CompUtility 权重、vision 字段。</summary>
    public class M4BrainTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static string TempDir()
            => Path.Combine(Path.GetTempPath(), "utopia_m4_brain_" + Guid.NewGuid().ToString("N"));

        private static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string file in Directory.GetFiles(src))
                File.Copy(file, Path.Combine(dst, Path.GetFileName(file)), overwrite: true);
            foreach (string dir in Directory.GetDirectories(src))
                CopyDir(dir, Path.Combine(dst, Path.GetFileName(dir)));
        }

        [Fact]
        public void 脑表_角色种族绑定与CompUtility权重()
        {
            string root = TempDir();
            try
            {
                string data = Path.Combine(root, "data");
                CopyDir(DataDir(), data);
                string brainDir = Path.Combine(data, "brains");
                Directory.CreateDirectory(brainDir);
                File.WriteAllText(Path.Combine(brainDir, "farmer.json"),
                    "{\n" +
                    "  \"id\": \"brain:farmer\", \"handle\": 1, \"name_key\": \"brain.farmer\",\n" +
                    "  \"npc_role\": \"farmer\", \"vision\": 7,\n" +
                    "  \"weights\": { \"farm\": 100, \"wander\": 10 }\n" +
                    "}\n");
                File.WriteAllText(Path.Combine(brainDir, "goblin.json"),
                    "{\n" +
                    "  \"id\": \"brain:goblin\", \"handle\": 2, \"name_key\": \"brain.goblin\",\n" +
                    "  \"race\": \"race:goblin\", \"vision\": 9,\n" +
                    "  \"weights\": { \"combat\": 100, \"wander\": 5 }\n" +
                    "}\n");

                SimEngine engine = SimEngine.Create(data, 20261030);
                engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
                engine.SpawnTownNpcs(new Cell(0, 0));

                Assert.Equal(2, engine.Content.BrainCount);
                ushort farmerBrain = engine.Content.BrainForRole(1);
                ushort goblinBrain = engine.Content.BrainForRace(engine.Content.RaceIdOf("race:goblin"));
                Assert.NotEqual((ushort)0, farmerBrain);
                Assert.NotEqual((ushort)0, goblinBrain);
                Assert.True(engine.Content.TryGetBrain(farmerBrain, out BrainDto farmerDto));
                Assert.Equal(1, farmerDto.NpcRole);
                Assert.Equal(7, farmerDto.VisionRadius);
                Assert.Equal(100, farmerDto.Weights[(int)UtilityAction.Farm]);

                // 找到农民并验证 CompAI.BrainRef。
                int count = engine.World.Count<CompNpc, CompAI>();
                var farmers = new EntityId[count];
                int n = engine.World.QueryInto<CompNpc, CompAI>(farmers);
                EntityId farmer = default;
                for (int i = 0; i < n; i++)
                {
                    if (engine.World.Get<CompNpc>(farmers[i]).Role == NpcRoles.Farmer)
                    {
                        farmer = farmers[i];
                        break;
                    }
                }
                Assert.True(farmer.IsValid);
                Assert.Equal(farmerBrain, engine.World.Get<CompAI>(farmer).BrainRef);

                // 怪物按种族绑定 + 一 tick 后 CompUtility 填入权重。
                Assert.Equal(goblinBrain, engine.World.Get<CompAI>(engine.Monster).BrainRef);
                for (int i = 0; i < 12; i++) engine.Tick();
                ref CompUtility util = ref engine.World.Get<CompUtility>(engine.Monster);
                Assert.Equal((byte)UtilityAction.Count, util.Count);
                Assert.Equal(100, util.Weights[(int)UtilityAction.Combat]);
                Assert.Equal(5, util.Weights[(int)UtilityAction.Wander]);
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
