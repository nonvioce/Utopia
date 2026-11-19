using System;
using System.IO;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>难度规则注入集成验收:刷怪/掉落/死亡/铁人/出身门槛/野怪被动。</summary>
    public class DifficultyIntegrationTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static SimEngine NewGameWithDifficulty(string id, ulong seed = 515151)
        {
            SimEngine e = SimEngine.Create(DataDir(), seed);
            e.StartNewGame(new Cell(0, 0), new Cell(24, 0), 0, 0, 0, e.Content.DifficultyIdOf(id));
            return e;
        }

        private static void KillPlayer(SimEngine e)
        {
            e.Arena.Reset();
            var p = new DamagePayload(DamageType.True, 0);
            uint h = e.Arena.Alloc(p);
            e.Bus.Publish(SimEvent.Directed(EventIds.DamageRequest, e.Player, default, Fp32.FromInt(9999), h));
        }

        [Fact]
        public void 难度_简单死亡不掉背包()
        {
            var e = NewGameWithDifficulty("difficulty:easy");
            ushort berry = e.Content.ItemIdOf("item:blueberry");
            e.GrantItem(e.Player, berry, 3);
            KillPlayer(e);
            e.Tick();
            Assert.Equal(3, e.Items.Count(e.Player, berry));
            Assert.Equal(0, e.Items.GroundItemCount);
        }

        [Fact]
        public void 难度_困难死亡仍掉背包()
        {
            var e = NewGameWithDifficulty("difficulty:hard");
            ushort berry = e.Content.ItemIdOf("item:blueberry");
            e.GrantItem(e.Player, berry, 3);
            KillPlayer(e);
            e.Tick();
            Assert.Equal(0, e.Items.Count(e.Player, berry));
            Assert.True(e.Items.GroundItemCount > 0);
        }

        [Fact]
        public void 难度_噩梦不可复活()
        {
            var e = NewGameWithDifficulty("difficulty:nightmare");
            KillPlayer(e);
            e.Tick();
            Assert.False(e.RespawnPlayer());
        }

        [Fact]
        public void 难度_噩梦刷怪更快更多()
        {
            var hard = NewGameWithDifficulty("difficulty:hard");
            var nightmare = NewGameWithDifficulty("difficulty:nightmare");
            hard.SetNaturalSpawnsEnabled(true);
            nightmare.SetNaturalSpawnsEnabled(true);
            for (int i = 0; i < 12000; i++) { hard.Tick(); nightmare.Tick(); }
            Assert.True(nightmare.WildMonsterCount >= hard.WildMonsterCount);
            Assert.Equal(8, nightmare.CurrentDifficulty.MonsterMaxCount);
        }

        [Fact]
        public void 噩梦_非法出身被拒绝()
        {
            ContentDB db = ContentDB.Load(DataDir());
            Assert.True(db.TryGetDifficulty(db.DifficultyIdOf("difficulty:nightmare"), out DifficultyDto n));
            Assert.True(db.TryGetRace(db.RaceIdOf("race:half_giant"), out RaceDto giant));
            Assert.True(db.TryGetClass(db.ClassIdOf("class:swordsman"), out ClassDto sword));
            Assert.False(DifficultyGate.AllowsRace(n, giant));
            Assert.False(DifficultyGate.AllowsClass(n, sword));
            Assert.True(db.TryGetRace(db.RaceIdOf("race:ratfolk"), out RaceDto rat));
            Assert.True(db.TryGetClass(db.ClassIdOf("class:vagrant"), out ClassDto vagrant));
            Assert.True(DifficultyGate.AllowsRace(n, rat));
            Assert.True(DifficultyGate.AllowsClass(n, vagrant));
        }

        [Fact]
        public void 难度_噩梦野怪带狂暴被动()
        {
            var e = NewGameWithDifficulty("difficulty:nightmare");
            var m = e.SpawnMonster(new Cell(20, 0));
            uint berserker = e.Content.PassiveIdOf("passive:combat_berserker");
            Assert.NotEqual(0u, berserker);
            uint[] passives = e.Entities.GetPassives(m).ToArray();
            Assert.Contains(berserker, passives);
        }

        [Fact]
        public void 难度_困难野怪不带难度被动()
        {
            // 困难档 MonsterPassives 为空,野怪被动集合应与当前基线一致(不额外多被动)。
            var e = NewGameWithDifficulty("difficulty:hard");
            var m = e.SpawnMonster(new Cell(20, 0));
            uint berserker = e.Content.PassiveIdOf("passive:combat_berserker");
            Assert.NotEqual(0u, berserker);
            uint[] passives = e.Entities.GetPassives(m).ToArray();
            Assert.DoesNotContain(berserker, passives);
        }
    }
}
