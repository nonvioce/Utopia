using System;
using System.IO;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>M4 孵化器:机器在半径内自动孵化到期蛋。</summary>
    public class M4IncubatorTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        [Fact]
        public void 孵化器_自动孵化半径内到期蛋()
        {
            SimEngine engine = SimEngine.Create(DataDir(), 20261030);
            engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
            EntityId player = engine.Player;
            Cell baseCell = engine.World.Get<CompPosition>(player).Cell;

            ushort incubator = engine.Content.MachineIdOf("machine:incubator");
            Assert.NotEqual(0, incubator);
            uint incubatorId = engine.Auto.DebugAddMachine(incubator,
                new Cell(baseCell.X + 2, baseCell.Y), player);
            Assert.NotEqual(0u, incubatorId);

            ushort goblin = engine.Content.RaceIdOf("race:goblin");
            engine.DebugLayEgg(goblin, new Cell(baseCell.X + 2, baseCell.Y + 1), player);
            Assert.Equal(1, engine.Breeds.EggCount);

            for (int i = 0; i < 360 && engine.Breeds.EggCount > 0; i++)
                engine.Tick();

            Assert.Equal(0, engine.Breeds.EggCount);
        }
    }
}
