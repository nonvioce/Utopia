using System;
using System.IO;
using SimCore.Components;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>M4 小队指令:任意目标格(C1 SquadOrderCell),不再只支持目标实体所在格。</summary>
    public class M4SquadCellTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        [Fact]
        public void 小队指令_移动到任意目标格()
        {
            SimEngine engine = SimEngine.Create(DataDir(), 20261030);
            engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
            EntityId player = engine.Player;
            Assert.True(engine.World.Has<CompSquad>(player));

            engine.EnqueueCommand(new SimCommand(CommandIds.SquadOrderCell, player, 7, 9, player.Value));
            engine.Tick();

            ref CompSquad squad = ref engine.World.Get<CompSquad>(player);
            Assert.Equal(3, squad.Order);
            Assert.Equal(7, squad.TargetX);
            Assert.Equal(9, squad.TargetY);
            Assert.Equal(player, squad.Leader);
        }
    }
}
