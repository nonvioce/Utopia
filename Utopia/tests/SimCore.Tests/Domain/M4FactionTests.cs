using System;
using System.IO;
using SimCore.Content;
using SimCore.Domain.MoralityCore;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>M4 派系代码层:可选 factions 表、行为声望、敌视阈值、存档往返(数据由测试临时注入)。</summary>
    public class M4FactionTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static string TempDir()
            => Path.Combine(Path.GetTempPath(), "utopia_m4_faction_" + Guid.NewGuid().ToString("N"));

        private static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string file in Directory.GetFiles(src))
                File.Copy(file, Path.Combine(dst, Path.GetFileName(file)), overwrite: true);
            foreach (string dir in Directory.GetDirectories(src))
                CopyDir(dir, Path.Combine(dst, Path.GetFileName(dir)));
        }

        [Fact]
        public void 派系_行为声望敌视与存档往返()
        {
            string root = TempDir();
            try
            {
                string data = Path.Combine(root, "data");
                CopyDir(DataDir(), data);
                string factionDir = Path.Combine(data, "factions");
                Directory.CreateDirectory(factionDir);
                File.WriteAllText(Path.Combine(factionDir, "townsfolk.json"),
                    "{\n" +
                    "  \"id\": \"faction:townsfolk\",\n" +
                    "  \"handle\": 1,\n" +
                    "  \"name_key\": \"faction.townsfolk\",\n" +
                    "  \"default_reputation\": 0,\n" +
                    "  \"hostile_threshold\": -50,\n" +
                    "  \"act_deltas\": [ { \"act_type\": 3, \"delta\": -60 } ]\n" +
                    "}\n");

                SimEngine engine = SimEngine.Create(data, 20261030, Path.Combine(root, "saves"));
                engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
                ushort faction = engine.Content.FactionIdOf("faction:townsfolk");
                Assert.NotEqual((ushort)0, faction);
                Assert.True(engine.Content.TryGetFaction(faction, out FactionDto dto));
                Assert.Equal(-60, dto.ActDeltas[0].Delta);

                EntityId player = engine.Player;
                Assert.Equal(0, engine.Morality.FactionReputation(player, faction));
                Assert.False(engine.Morality.IsFactionHostile(player, faction));

                int factionHostileEvents = 0;
                engine.Bus.Subscribe(EventIds.FactionHostilityChanged, (in SimEvent ev) =>
                {
                    var p = engine.Arena.GetRef<FactionPayload>(ev.Payload);
                    if (p.FactionA == faction && p.Hostile) factionHostileEvents++;
                });

                // act_type=3(kill_npc):全局道德 -80,派系声望 -60 → 跨 -50 阈值。
                engine.Arena.Reset();
                uint h = engine.Arena.Alloc(new ActReportPayload(3, player, 0));
                engine.Bus.Publish(SimEvent.Directed(EventIds.ActReportRequest, player, player, Fp32.Zero, h));

                Assert.Equal(-60, engine.Morality.FactionReputation(player, faction));
                Assert.True(engine.Morality.IsFactionHostile(player, faction));
                Assert.Equal(1, factionHostileEvents);

                Assert.True(engine.SaveGame(1));
                var loaded = SimEngine.Create(data, 20261030, Path.Combine(root, "saves"));
                Assert.True(loaded.LoadGame(1));
                Assert.Equal(-60, loaded.Morality.FactionReputation(loaded.Player, faction));
                Assert.True(loaded.Morality.IsFactionHostile(loaded.Player, faction));
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
