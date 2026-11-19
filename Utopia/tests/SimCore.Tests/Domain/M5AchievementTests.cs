using System;
using System.IO;
using SimCore.Domain.AchievementCore;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>M5-B/D:成就(60 条内容、事件推进、Build 目标、存档往返)。</summary>
    public class M5AchievementTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static SimEngine NewEngine(string? saveRoot = null)
        {
            SimEngine engine = SimEngine.Create(DataDir(), 20261023, saveRoot);
            engine.AchievementsEnabled = true;
            engine.StartNewGame(new Cell(0, 0), new Cell(8, 0));
            return engine;
        }

        private static void Gather(SimEngine engine, ushort gatherable, ushort item, int qty)
        {
            var payload = new AchievementGatherPayload(new Cell(0, 0), gatherable, item, qty, engine.Player);
            engine.Arena.Reset();
            uint h = engine.Arena.Alloc(payload);
            engine.Bus.Publish(SimEvent.Broadcast(EventIds.Gathered, engine.Player, engine.Player, Fp32.Zero, h));
        }

        [Fact]
        public void 成就_内容表加载60条且分类齐全()
        {
            SimEngine engine = NewEngine();
            Assert.Equal(60, engine.Content.AchievementCount);
            int main = 0, life = 0, explore = 0;
            for (ushort h = 1; h <= 60; h++)
            {
                Assert.True(engine.Content.TryGetAchievement(h, out var dto));
                Assert.False(string.IsNullOrEmpty(dto.Name));
                switch (dto.Category)
                {
                    case SimCore.Content.AchievementCategory.Main: main++; break;
                    case SimCore.Content.AchievementCategory.Life: life++; break;
                    default: explore++; break;
                }
            }
            Assert.Equal(5, main);
            Assert.Equal(40, life);
            Assert.Equal(15, explore);
        }

        [Fact]
        public void 成就_击杀哥布林按种族匹配()
        {
            SimEngine engine = NewEngine();
            EntityId victim = engine.SpawnMonster(new Cell(8, 0));
            Assert.True(victim.IsValid);
            var payload = new AchievementKillPayload(victim, engine.Player, 0);
            engine.Arena.Reset();
            uint h = engine.Arena.Alloc(payload);
            engine.Bus.Publish(SimEvent.Broadcast(EventIds.Kill, engine.Player, engine.Player,
                Fp32.Zero, h));
            Assert.True(engine.Achievements.IsUnlocked(2)); // ach:first_goblin
        }

        [Fact]
        public void 成就_建造篝火解锁Build目标()
        {
            SimEngine engine = NewEngine();
            var payload = new AchievementBlockPayload(new Cell(0, 0), 0, 6, engine.Player);
            engine.Arena.Reset();
            uint h = engine.Arena.Alloc(payload);
            engine.Bus.Publish(SimEvent.Broadcast(EventIds.BlockChanged, engine.Player, engine.Player,
                Fp32.Zero, h));
            Assert.True(engine.Achievements.IsUnlocked(24)); // ach:campfire_build
            Assert.True(engine.Achievements.IsUnlocked(23)); // ach:builder_first
        }

        [Fact]
        public void 任务板_每日3条且类型不重复()
        {
            SimEngine engine = NewEngine();
            Assert.Equal(3, engine.Quests.BoardCount);
            var types = new System.Collections.Generic.HashSet<SimCore.Content.QuestObjectiveType>();
            for (int i = 0; i < engine.Quests.BoardCount; i++)
                Assert.True(types.Add(engine.Quests.BoardAt(i).Type), "任务板类型重复");
        }

        [Fact]
        public void 成就_采集3浆果解锁并只发一次经验()
        {
            SimEngine engine = NewEngine();
            ushort gatherable = engine.Content.GatherableIdOf("gatherable:berry_bush");
            ushort berry = engine.Content.ItemIdOf("item:berry");
            Assert.False(engine.Achievements.IsUnlocked(1));
            Gather(engine, gatherable, berry, 3);
            engine.Tick(); // 解锁事实/经验在 AchievementCore tick 安全点冲刷
            Assert.True(engine.Achievements.IsUnlocked(1));
            Assert.True(engine.Achievements.UnlockedCount >= 1); // 同 tick 还可能解锁出生群系 reach

            long expBefore = engine.EntityCore.ExpOf(engine.Player);
            Gather(engine, gatherable, berry, 3); // 已解锁:不再重复发奖
            engine.Tick();
            Assert.Equal(expBefore, engine.EntityCore.ExpOf(engine.Player));
        }

        [Fact]
        public void 成就_解锁事件在tick安全点广播()
        {
            SimEngine engine = NewEngine();
            int unlockedEvents = 0;
            engine.Bus.Subscribe(EventIds.AchievementUnlocked, (in SimEvent ev) => unlockedEvents++);
            Gather(engine, engine.Content.GatherableIdOf("gatherable:berry_bush"),
                engine.Content.ItemIdOf("item:berry"), 3);
            Assert.Equal(0, unlockedEvents); // 深层事件链里先排队
            engine.Tick();
            Assert.True(unlockedEvents >= 1); // 可能同时解锁出生群系 reach
        }

        [Fact]
        public void 成就_存档往返保留解锁与进度()
        {
            string root = Path.Combine(Path.GetTempPath(), "utopia_m5_ach_" + Guid.NewGuid().ToString("N"));
            try
            {
                SimEngine engine = NewEngine(root);
                ushort gatherable = engine.Content.GatherableIdOf("gatherable:berry_bush");
                ushort berry = engine.Content.ItemIdOf("item:berry");
                Gather(engine, gatherable, berry, 2);
                Assert.False(engine.Achievements.IsUnlocked(1));
                Assert.Equal(2, engine.Achievements.ProgressOf(1, 0));

                Assert.True(engine.SaveGame(1));
                ushort sword = engine.Content.ItemIdOf("item:iron_sword");
                engine.Achievements.OnItemTransferred(MakeTransfer(engine, sword, 1));
                Assert.True(engine.Achievements.IsUnlocked(6));

                Assert.True(engine.LoadGame(1));
                Assert.False(engine.Achievements.IsUnlocked(1));
                Assert.Equal(2, engine.Achievements.ProgressOf(1, 0));
                Assert.False(engine.Achievements.IsUnlocked(6));
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        private static SimEvent MakeTransfer(SimEngine engine, ushort item, int qty)
        {
            var payload = new AchievementTransferPayload(default, engine.Player, item, qty, 1);
            engine.Arena.Reset();
            uint h = engine.Arena.Alloc(payload);
            return SimEvent.Broadcast(EventIds.ItemTransferred, engine.Player, engine.Player, Fp32.Zero, h);
        }
    }
}
