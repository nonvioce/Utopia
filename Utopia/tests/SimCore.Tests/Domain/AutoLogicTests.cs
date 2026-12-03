using System;
using System.IO;
using SimCore.Components;
using SimCore.Content;
using SimCore.Domain.AutoCore;
using SimCore.Infra;
using SimCore.World;
using Xunit;
using DomainWorld = SimCore.Domain.WorldCore;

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
        public void 模拟判定缓存_跨tick失效_回场后立即恢复()
        {
            // N8 之一:同一格在两个 tick 之间从「不模拟」变为「模拟」,缓存必须按 tick 失效。
            // 先让开关/信号线/灯在离场 tick 首次被判定(缓存 false),再回场 tick 重新判定。
            // 删掉 AutoCore.Tick 开头的 `_simCellCache.Clear()`(永不失效)→ 回场 tick 仍读
            // 到 false,信号不传播、灯不亮,本用例红;恢复后绿。
            SimEngine engine = TestSim.NewEngine();
            Cell c = PlayerCell(engine);
            uint sw = Place(engine, new Cell(c.X, c.Y + 2), "machine:logic_switch");
            uint wire = Place(engine, new Cell(c.X + 1, c.Y + 2), "machine:wire");
            uint lamp = Place(engine, new Cell(c.X + 2, c.Y + 2), "machine:logic_lamp");
            // 直接改状态、不推进 tick:保证首次判定发生在离场 tick,把缓存写成 false。
            TestSim.ToggleMachine(engine, sw);

            engine.DebugTeleportPlayer(new Cell(c.X + 300, c.Y)); // 4×32 格模拟半径之外
            engine.Tick();
            Assert.False(engine.Auto.SignalAt(lamp), "离场 tick 不应传播信号(场景前提)");
            Assert.Equal(MachineState.Idle, engine.Auto.Machine(lamp));

            engine.DebugTeleportPlayer(c);
            engine.Tick(); // 回场后的第一个 tick 必须重新判定这三格
            Assert.True(engine.Auto.SignalAt(sw), "回场 tick 开关应被求值");
            Assert.True(engine.Auto.SignalAt(wire), "回场 tick 信号线应转发");
            Assert.True(engine.Auto.SignalAt(lamp), "回场 tick 信号应传播到灯");
            Assert.Equal(MachineState.Working, engine.Auto.Machine(lamp));
        }

        [Fact]
        public void 模拟判定缓存_同tick多阶段结论一致_离场全部暂停()
        {
            // N8 之二:同一 tick 内,侦测器(UpdateStatefulSources)、信号迭代(EvaluateSignals)、
            // 机器处理(ProcessMachines)、管道转运(TransferThroughPipes)对同一批机器格的
            // 模拟判定必须一致。这里把四类路径都摆在玩家附近,先跑出真实产出/基线,
            // 再把玩家移到模拟半径外。
            // 正确实现:四条路径同时判定「不模拟」→ 侦测器不采样、信号不传播、机器不处理、
            // 管道不转运。若缓存永不失效(仍读到前几 tick 的 true)→ 四条路径全部继续执行。
            SimEngine engine = TestSim.NewEngine();
            Cell c = PlayerCell(engine);
            uint detector = Place(engine, new Cell(c.X, c.Y + 4), "machine:detector");
            uint wire = Place(engine, new Cell(c.X + 1, c.Y + 4), "machine:wire");
            uint lamp = Place(engine, new Cell(c.X + 2, c.Y + 4), "machine:logic_lamp");
            uint producer = Place(engine, new Cell(c.X, c.Y + 6), "machine:smelter");
            uint pipe = Place(engine, new Cell(c.X + 3, c.Y + 6), "machine:pipe");
            uint consumer = Place(engine, new Cell(c.X + 6, c.Y + 6), "machine:assembler");
            ushort ore = engine.Content.ItemIdOf("item:stone_ore");
            Assert.True(engine.Auto.DebugInsert(producer, ore, 1));

            // 机器处理路径的见证物:先在玩家可达范围内占一格(保证这一格在近场 tick 被
            // 判为「模拟中」并写入缓存),传送前再移除并在同一格放一台全新冶炼机。
            // AddMachine 把 NextActionTick 设为当前 tick,于是下一个 tick 必是它的处理拍,
            // 与 content 里 interval 的相位无关——无需用 Tick 次数对齐任何周期。
            Cell witnessCell = new Cell(c.X + 2, c.Y + 2);
            uint placeholder = Place(engine, witnessCell, "machine:pipe");

            // 近场跑出一份真实产出(侦测器基线也在这几拍建立)。管道此时未接,产出留在机器上。
            int guard = 0;
            while (engine.Auto.OutputCount(producer) == 0 && guard++ < 300) engine.Tick();
            Assert.True(engine.Auto.OutputCount(producer) > 0, "场景前提:冶炼机应已产出");

            TestSim.Directed(engine, EventIds.NetworkConnectRequest, engine.Player, engine.Player,
                new NetworkConnectPayload(producer, pipe, NetworkKinds.Pipe));
            TestSim.Directed(engine, EventIds.NetworkConnectRequest, engine.Player, engine.Player,
                new NetworkConnectPayload(pipe, consumer, NetworkKinds.Pipe));
            Assert.Equal(1, engine.Auto.OutputCount(producer)); // 接线本身不搬运

            // 见证机换成「下一 tick 就绪」的新机器,再投 1 颗矿:处理拍会消耗并转 Working,
            // 跳过拍原样保留。离场若错误地仍在模拟,这一拍就会把它吃掉。
            TestSim.Directed(engine, EventIds.MachineRemoveRequest, engine.Player, engine.Player,
                new MachineRemovePayload(placeholder));
            uint witness = Place(engine, witnessCell, "machine:smelter");
            Assert.True(engine.Auto.DebugInsert(witness, ore, 1));
            Assert.True(engine.Auto.TryGetInput(witness, 0, out _, out int witnessInputBefore),
                "场景前提:见证机应持有输入矿");
            Assert.Equal(1, witnessInputBefore);

            // 侦测器北邻改成石砖:相对当前基线的一次真实变化。若离场 tick 仍在模拟,
            // 侦测器会出脉冲并经信号线点亮灯。
            Cell detectorNorth = new Cell(c.X, c.Y + 3);
            Assert.False(engine.WorldCore.GetBlock(detectorNorth) == DomainWorld.BlockIds.PlacedStone,
                "场景前提:侦测器北邻原本不是石砖,改块才算一次变化");
            TestSim.PlaceBlock(engine, detectorNorth, DomainWorld.BlockIds.PlacedStone);

            engine.DebugTeleportPlayer(new Cell(c.X + 300, c.Y));
            engine.Tick(); // 这一拍同时覆盖四条路径

            // N8-b:先显式断言场景成立(管道确实连通),否则「未转运」在断网时退化恒真。
            Assert.True(engine.Auto.Connected(producer, consumer), "场景前提:管道网络应连通");

            // N8-a:见证机在这一拍本应处理(输入被消耗、状态转 Working);离场必须整拍暂停。
            Assert.Equal(MachineState.Idle, engine.Auto.Machine(witness));
            Assert.True(engine.Auto.TryGetInput(witness, 0, out _, out int witnessInputAfter),
                "机器处理路径:离场处理拍不应消耗见证机输入矿");
            Assert.Equal(witnessInputBefore, witnessInputAfter);

            Assert.False(engine.Auto.SignalAt(detector), "侦测器路径:离场 tick 不应采样出脉冲");
            Assert.False(engine.Auto.SignalAt(lamp), "信号迭代路径:离场 tick 不应传播");
            Assert.Equal(1, engine.Auto.OutputCount(producer)); // 管道路径:离场 tick 不应转运产出

            // 正向对照:把玩家移回后同一拍,上述「本应发生」的事情必须补上,
            // 证明缺失型断言的场景前提成立(改块仍在、脉冲能传到灯、见证机确实就绪、管道能转运)。
            engine.DebugTeleportPlayer(c);
            engine.Tick();
            Assert.True(engine.Auto.SignalAt(detector), "场景前提:回场后待处理的改块必须触发侦测器");
            Assert.True(engine.Auto.SignalAt(lamp), "场景前提:回场后侦测器脉冲必须传到灯");
            Assert.True(engine.Auto.Machine(witness) == MachineState.Working,
                "场景前提:回场后见证机应立刻进入处理");
            Assert.Equal(0, engine.Auto.OutputCount(producer)); // 场景前提:回场后管道确实转运产出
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
