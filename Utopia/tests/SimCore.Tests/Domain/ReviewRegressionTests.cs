using System;
using System.Linq;
using SimCore.Components;
using SimCore.Content;
using SimCore.Domain.EntityCore;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>2026-11-15 全仓 review 的回归用例：难度加成持久化、种族/职业被动去重。</summary>
    public sealed class ReviewRegressionTests
    {
        [Fact]
        public void 难度经验加成_升级后不丢失()
        {
            ContentDB db = ContentDB.Load(TestSim.DataDir());
            ushort normal = db.DifficultyIdOf("difficulty:normal");
            SimEngine engine = SimEngine.Create(TestSim.DataDir(), 20261115);
            engine.StartNewGame(new Cell(0, 0), new Cell(40, 0), 0, 0, 0, normal);
            Fp32 before = engine.Entities.GetStat(engine.Player, StatKey.ExpRate);
            Assert.True(before.Raw > Fp32.OneRaw);

            engine.Arena.Reset();
            var exp = new ExpGrantPayload(6000, 0);
            uint h = engine.Arena.Alloc(exp);
            engine.Bus.Publish(SimEvent.Directed(EventIds.ExpGrantRequest, engine.Player, default,
                Fp32.FromInt(6000), h));
            Assert.True(engine.Entities.LevelOf(engine.Player) >= 2);
            Assert.Equal(before.Raw, engine.Entities.GetStat(engine.Player, StatKey.ExpRate).Raw);
        }

        [Fact]
        public void 种族职业同名被动_只保留一份()
        {
            ContentDB db = ContentDB.Load(TestSim.DataDir());
            ushort elf = db.RaceIdOf("race:elf");
            ushort ranger = db.ClassIdOf("class:ranger");
            SimEngine engine = SimEngine.Create(TestSim.DataDir(), 20261115);
            engine.StartNewGame(new Cell(0, 0), new Cell(40, 0), elf, ranger);
            ReadOnlySpan<uint> passives = engine.Entities.GetPassives(engine.Player);
            Assert.Equal(passives.Length, passives.ToArray().Distinct().Count());
        }
    }
}
