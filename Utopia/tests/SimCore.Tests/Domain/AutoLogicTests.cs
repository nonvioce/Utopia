using System;
using System.IO;
using SimCore.Components;
using SimCore.Content;
using SimCore.Domain.AutoCore;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>P3 自动化:与/或/非/MOS/时钟/信号线/活塞/模拟距离/存档。</summary>
    public sealed class AutoLogicTests
    {

        private static uint Place(SimEngine engine, Cell cell, string id)
        {
            ushort refId = engine.Content.MachineIdOf(id);
            Assert.NotEqual((ushort)0, refId);
            uint machine = engine.Auto.DebugAddMachine(refId, cell, engine.Player);
            Assert.NotEqual(0u, machine);
            return machine;
        }

        private static void Toggle(SimEngine engine, uint machine)
        {
            TestSim.Directed(engine, EventIds.MachineToggleRequest, engine.Player, engine.Player,
                new MachineTogglePayload(machine));
            engine.Tick();
        }

        private static Cell PlayerCell(SimEngine engine)
            => engine.World.Get<CompPosition>(engine.Player).Cell;

        [Fact]
        public void 与门_两输入都为一时输出()
        {
            SimEngine engine = TestSim.NewEngine();
            Cell c = PlayerCell(engine);
            uint a = Place(engine, new Cell(c.X, c.Y + 2), "machine:logic_switch");
            uint b = Place(engine, new Cell(c.X + 1, c.Y + 2), "machine:logic_switch");
            uint gate = Place(engine, new Cell(c.X + 2, c.Y + 2), "machine:logic_and");
            TestSim.Directed(engine, EventIds.NetworkConnectRequest, engine.Player, engine.Player,
                new NetworkConnectPayload(a, gate, NetworkKinds.Logic));
            TestSim.Directed(engine, EventIds.NetworkConnectRequest, engine.Player, engine.Player,
                new NetworkConnectPayload(b, gate, NetworkKinds.Logic));

            engine.Tick();
            Assert.False(engine.Auto.SignalAt(gate));
            Toggle(engine, a);
            Assert.False(engine.Auto.SignalAt(gate));
            Toggle(engine, b);
            Assert.True(engine.Auto.SignalAt(gate));
        }

        [Fact]
        public void 或门与非门_真值()
        {
            SimEngine engine = TestSim.NewEngine();
            Cell c = PlayerCell(engine);
            uint a = Place(engine, new Cell(c.X, c.Y + 2), "machine:logic_switch");
            uint orGate = Place(engine, new Cell(c.X + 1, c.Y + 2), "machine:logic_or");
            uint notGate = Place(engine, new Cell(c.X + 3, c.Y + 2), "machine:logic_not");
            TestSim.Directed(engine, EventIds.NetworkConnectRequest, engine.Player, engine.Player,
                new NetworkConnectPayload(a, orGate, NetworkKinds.Logic));
            TestSim.Directed(engine, EventIds.NetworkConnectRequest, engine.Player, engine.Player,
                new NetworkConnectPayload(a, notGate, NetworkKinds.Logic));

            engine.Tick();
            Assert.False(engine.Auto.SignalAt(orGate));
            Assert.True(engine.Auto.SignalAt(notGate)); // 无输入 = 非门输出 1
            Toggle(engine, a);
            Assert.True(engine.Auto.SignalAt(orGate));
            Assert.False(engine.Auto.SignalAt(notGate));
        }

        [Fact]
        public void MOS_数据与控制同时为一方导通()
        {
            SimEngine engine = TestSim.NewEngine();
            Cell c = PlayerCell(engine);
            Cell mosCell = new Cell(c.X, c.Y + 4);
            Cell dataCell = new Cell(mosCell.X, mosCell.Y + 1); // 背面(南)
            Cell controlCell = new Cell(mosCell.X + 1, mosCell.Y); // 右侧(东)
            uint data = Place(engine, dataCell, "machine:logic_switch");
            uint control = Place(engine, controlCell, "machine:logic_switch");
            uint mos = Place(engine, mosCell, "machine:logic_mos");
            Assert.Equal(0, engine.Auto.RotationOf(mos)); // 前=北,后=南,右=东

            engine.Tick();
            Assert.False(engine.Auto.SignalAt(mos));
            Toggle(engine, data);
            Assert.False(engine.Auto.SignalAt(mos)); // 只有数据
            Toggle(engine, control);
            Assert.True(engine.Auto.SignalAt(mos)); // 数据 + 控制
            Toggle(engine, control);
            Assert.False(engine.Auto.SignalAt(mos)); // 控制断开
        }

        [Fact]
        public void 时钟_周期可调且按tick翻转()
        {
            SimEngine engine = TestSim.NewEngine();
            Cell c = PlayerCell(engine);
            uint clock = Place(engine, new Cell(c.X, c.Y + 2), "machine:logic_clock");
            Assert.True(engine.Auto.SetClockPeriod(clock, 4));
            bool seenLow = false, seenHigh = false;
            for (int i = 0; i < 16; i++)
            {
                engine.Tick();
                if (engine.Auto.SignalAt(clock)) seenHigh = true;
                else seenLow = true;
            }
            Assert.True(seenLow && seenHigh, "时钟应在两个相位间翻转");
        }

        [Fact]
        public void 信号线_四邻域转发到灯()
        {
            SimEngine engine = TestSim.NewEngine();
            Cell c = PlayerCell(engine);
            uint sw = Place(engine, new Cell(c.X, c.Y + 2), "machine:logic_switch");
            uint wire = Place(engine, new Cell(c.X + 1, c.Y + 2), "machine:wire");
            uint lamp = Place(engine, new Cell(c.X + 2, c.Y + 2), "machine:logic_lamp");
            engine.Tick();
            Assert.Equal(MachineState.Idle, engine.Auto.Machine(lamp));
            Toggle(engine, sw);
            for (int i = 0; i < 3; i++) engine.Tick();
            Assert.Equal(MachineState.Working, engine.Auto.Machine(lamp));
        }

        [Fact]
        public void 活塞_信号上升沿推动相邻机器一格()
        {
            SimEngine engine = TestSim.NewEngine();
            Cell c = PlayerCell(engine);
            uint sw = Place(engine, new Cell(c.X, c.Y + 2), "machine:logic_switch");
            uint piston = Place(engine, new Cell(c.X + 1, c.Y + 2), "machine:piston");
            uint pipe = Place(engine, new Cell(c.X + 2, c.Y + 2), "machine:pipe");
            Assert.True(engine.Auto.SetMachineRotation(piston, 1)); // 朝东
            engine.Tick();
            Assert.Equal(pipe, engine.Auto.MachineIdAtCell(new Cell(c.X + 2, c.Y + 2)));

            Toggle(engine, sw);
            for (int i = 0; i < 3; i++) engine.Tick();
            Assert.Equal(pipe, engine.Auto.MachineIdAtCell(new Cell(c.X + 3, c.Y + 2)));
            Assert.Equal(0u, engine.Auto.MachineIdAtCell(new Cell(c.X + 2, c.Y + 2)));
        }

        [Fact]
        public void 模拟距离_离场机器暂停_回来继续()
        {
            SimEngine engine = TestSim.NewEngine();
            Cell c = PlayerCell(engine);
            Cell far = new Cell(c.X + 300, c.Y);
            ushort smelterRef = engine.Content.MachineIdOf("machine:smelter");
            uint smelter = engine.Auto.DebugAddMachine(smelterRef, far, engine.Player);
            ushort ore = engine.Content.ItemIdOf("item:stone_ore");
            Assert.True(engine.Auto.DebugInsert(smelter, ore, 2));

            for (int i = 0; i < 120; i++) engine.Tick();
            Assert.Equal(0, engine.Auto.OutputCount(smelter)); // 离场暂停

            Assert.True(engine.DebugTeleportPlayer(new Cell(far.X - 1, far.Y)));
            for (int i = 0; i < 120; i++) engine.Tick();
            Assert.True(engine.Auto.OutputCount(smelter) > 0); // 回到范围继续
        }

        [Fact]
        public void 模拟距离_边界内一格继续_边界外一格暂停()
        {
            // L5 行为护栏:模拟判定缓存不得改变边界语义(玩家格 ±sim_distance_chunks×32 含边界)。
            SimEngine engine = TestSim.NewEngine();
            Cell c = PlayerCell(engine);
            int max = Math.Max(1, engine.Content.Automation.SimDistanceChunks) * ChunkPos.Size;
            Cell inside = new Cell(c.X + max, c.Y);        // 恰在边界上 = 模拟
            Cell outside = new Cell(c.X + max + 1, c.Y);   // 边界外一格 = 暂停

            ushort smelterRef = engine.Content.MachineIdOf("machine:smelter");
            uint insideMachine = engine.Auto.DebugAddMachine(smelterRef, inside, engine.Player);
            uint outsideMachine = engine.Auto.DebugAddMachine(smelterRef, outside, engine.Player);
            Assert.NotEqual(0u, insideMachine);
            Assert.NotEqual(0u, outsideMachine);
            ushort ore = engine.Content.ItemIdOf("item:stone_ore");
            Assert.True(engine.Auto.DebugInsert(insideMachine, ore, 2));
            Assert.True(engine.Auto.DebugInsert(outsideMachine, ore, 2));

            for (int i = 0; i < 120; i++) engine.Tick();
            Assert.True(engine.Auto.OutputCount(insideMachine) > 0, "边界内机器应继续模拟");
            Assert.Equal(0, engine.Auto.OutputCount(outsideMachine)); // 边界外一格应暂停
        }

        [Fact]
        public void 存档_朝向信号时钟活塞往返()
        {
            string saveRoot = Path.Combine(Path.GetTempPath(), "simcore_p3_save_" + Guid.NewGuid().ToString("N"));
            try
            {
                SimEngine engine = SimEngine.Create(TestSim.DataDir(), 20261114, saveRoot);
                engine.StartNewGame(new Cell(0, 0), new Cell(40, 0));
                Cell c = PlayerCell(engine);
                uint clock = Place(engine, new Cell(c.X, c.Y + 2), "machine:logic_clock");
                uint piston = Place(engine, new Cell(c.X + 1, c.Y + 2), "machine:piston");
                Assert.True(engine.Auto.SetClockPeriod(clock, 9));
                Assert.True(engine.Auto.SetMachineRotation(piston, 2));
                for (int i = 0; i < 5; i++) engine.Tick();
                bool signal = engine.Auto.SignalAt(clock);

                Assert.True(engine.SaveGame(1));
                Assert.True(engine.LoadGame(1));
                Assert.Equal(9, engine.Auto.ClockPeriodOf(engine.Auto.MachineIdAtCell(new Cell(c.X, c.Y + 2))));
                Assert.Equal(2, engine.Auto.RotationOf(engine.Auto.MachineIdAtCell(new Cell(c.X + 1, c.Y + 2))));
                Assert.Equal(signal, engine.Auto.SignalAt(engine.Auto.MachineIdAtCell(new Cell(c.X, c.Y + 2))));
            }
            finally
            {
                if (Directory.Exists(saveRoot)) Directory.Delete(saveRoot, true);
            }
        }
    }
}
