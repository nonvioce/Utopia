using System;
using System.IO;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.World;
using SimCore.Domain.SurvivalCore;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>难度规则注入:生存衰减、战斗受伤、野生怪属性;困难档逐位无操作。</summary>
    public class DifficultyRulesTests
    {
        private static string DataDir()
        {
            return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));
        }

        private static SimEngine NewGame(string difficultyId, ulong seed = 424242)
        {
            var e = SimEngine.Create(DataDir(), seed);
            ushort diff = e.Content.DifficultyIdOf(difficultyId);
            e.StartNewGame(new Cell(0, 0), new Cell(24, 0), 0, 0, 0, diff);
            return e;
        }

        [Fact]
        public void 难度_困难档是当前行为的无操作()
        {
            var hard = NewGame("difficulty:hard");
            var dflt = SimEngine.Create(DataDir(), 424242);
            dflt.StartNewGame(new Cell(0, 0), new Cell(24, 0));
            Assert.Equal(dflt.Entities.GetMaxHp(dflt.Player).Raw, hard.Entities.GetMaxHp(hard.Player).Raw);
            Assert.Equal(dflt.Entities.GetStat(dflt.Player, StatKey.Attack).Raw,
                hard.Entities.GetStat(hard.Player, StatKey.Attack).Raw);
        }

        [Fact]
        public void 难度_简单生存衰减更慢()
        {
            var easy = NewGame("difficulty:easy");
            var hard = NewGame("difficulty:hard");
            for (int i = 0; i < 600; i++) { easy.Tick(); hard.Tick(); }
            Assert.True(easy.Survival.GetNeeds(easy.Player).Hunger.Raw >
                hard.Survival.GetNeeds(hard.Player).Hunger.Raw);
        }

        [Fact]
        public void 难度_简单怪物血量更低()
        {
            var easy = NewGame("difficulty:easy");
            var hard = NewGame("difficulty:hard");
            var easyMonster = easy.SpawnMonster(new Cell(20, 0));
            var hardMonster = hard.SpawnMonster(new Cell(20, 0));
            Assert.True(easy.Entities.GetMaxHp(easyMonster).Raw < hard.Entities.GetMaxHp(hardMonster).Raw);
        }

        [Fact]
        public void 难度_倍率函数在困难档原样返回()
        {
            Assert.Equal(Fp32.FromInt(100).Raw, DifficultyRules.Hard.ScaleDecay(Fp32.FromInt(100)).Raw);
            Assert.Equal(Fp32.FromInt(100).Raw, DifficultyRules.Hard.ScaleIncomingDamage(Fp32.FromInt(100)).Raw);
            Assert.Equal(Fp32.FromInt(100).Raw, DifficultyRules.Hard.ScaleMonsterStat(Fp32.FromInt(100)).Raw);

            ContentDB db = ContentDB.Load(DataDir());
            Assert.True(db.TryGetDifficulty(db.DifficultyIdOf("difficulty:easy"), out DifficultyDto dto));
            DifficultyRules easy = DifficultyRules.From(dto);
            Assert.Equal((Fp32.FromInt(100) * easy.PlayerDamageTakenMult).Raw,
                easy.ScaleIncomingDamage(Fp32.FromInt(100)).Raw);
        }

        [Fact]
        public void 难度_生存衰减残差累加_大倍率不溢出()
        {
            // 用 Fp32 最大倍率反复累加:若 carry 退化为 int,第 2 次累加即溢出变负,
            // mask 后得到错误余数;long 累加则逐次取整之和 = 64 位精确和的 floor。
            long carry = 0;
            long total = 0;
            int mult = Fp32.MaxValue.Raw;
            for (int i = 0; i < 8; i++)
            {
                int whole = SurvivalCore.AccumulateDecay(ref carry, 1, mult);
                total += whole;
                Assert.InRange(carry, 0L, Fp32.OneRaw - 1L);
            }
            long expected = (8L * Fp32.MaxValue.Raw) >> Fp32.FractionBits;
            Assert.Equal(expected, total);
        }
    }
}
