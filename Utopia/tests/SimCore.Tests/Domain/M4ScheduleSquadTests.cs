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
    /// <summary>M4 NPC 作息表与 NPC 小队队长代码层(数据由测试临时注入)。</summary>
    public class M4ScheduleSquadTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static string TempDir()
            => Path.Combine(Path.GetTempPath(), "utopia_m4_sched_" + Guid.NewGuid().ToString("N"));

        private static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string file in Directory.GetFiles(src))
                File.Copy(file, Path.Combine(dst, Path.GetFileName(file)), overwrite: true);
            foreach (string dir in Directory.GetDirectories(src))
                CopyDir(dir, Path.Combine(dst, Path.GetFileName(dir)));
        }

        private static EntityId FindNpc(SimEngine engine, byte role)
        {
            int count = engine.World.Count<CompNpc, CompPosition>();
            var ids = new EntityId[count];
            int n = engine.World.QueryInto<CompNpc, CompPosition>(ids);
            for (int i = 0; i < n; i++)
                if (engine.World.Get<CompNpc>(ids[i]).Role == role) return ids[i];
            return default;
        }

        [Fact]
        public void 作息表_工作时段与NPC队长下令()
        {
            string root = TempDir();
            try
            {
                string data = Path.Combine(root, "data");
                CopyDir(DataDir(), data);
                string scheduleDir = Path.Combine(data, "schedules");
                Directory.CreateDirectory(scheduleDir);
                File.WriteAllText(Path.Combine(scheduleDir, "farmer.json"),
                    "{\n" +
                    "  \"id\": \"schedule:farmer\", \"handle\": 1, \"name_key\": \"schedule.farmer\",\n" +
                    "  \"npc_role\": \"farmer\", \"work_start\": 0, \"work_end\": 6000,\n" +
                    "  \"home_when_off_duty\": true\n" +
                    "}\n");

                SimEngine engine = SimEngine.Create(data, 20261030);
                engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
                engine.SpawnTownNpcs(new Cell(0, 0));

                ushort schedule = engine.Content.ScheduleForRole(1);
                Assert.NotEqual((ushort)0, schedule);
                Assert.True(engine.Content.TryGetSchedule(schedule, out ScheduleDto dto));
                Assert.Equal(0, dto.WorkStartTick);
                Assert.Equal(6000, dto.WorkEndTick);

                EntityId farmer = FindNpc(engine, NpcRoles.Farmer);
                EntityId guard = FindNpc(engine, NpcRoles.Guard);
                Assert.True(farmer.IsValid);
                Assert.True(guard.IsValid);

                for (int i = 0; i < 20; i++) engine.Tick();
                Assert.Equal(0, engine.AI.ScheduleState(farmer)); // 0-6000 工作

                for (int i = 0; i < 7000; i++) engine.Tick();
                Assert.Equal(1, engine.AI.ScheduleState(farmer)); // 非工作时段归家

                // 守卫为队长、农民为队员:队长应周期性下发跟随指令。
                engine.Arena.Reset();
                uint ph = engine.Arena.Alloc(new SquadOrderPayload(0, default));
                engine.Bus.Publish(SimEvent.Directed(EventIds.SquadOrderRequest, farmer, guard, Fp32.Zero, ph));
                for (int i = 0; i < 70; i++) engine.Tick();
                Assert.Equal(guard, engine.World.Get<CompSquad>(farmer).Leader);
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
