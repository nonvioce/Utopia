using System;
using System.Collections.Generic;
using System.IO;
using SimCore.Domain.AutoCore;
using SimCore.Domain.WorldCore;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// B4-a 方块活塞 3 条验收用例:机器活塞推/拉世界方块。
    ///
    /// <para><b>方向语义(写死)</b>:推 = 前方方块 → 再前方(<c>front + rot</c>),
    /// 原格写 Air 覆盖;拉 = 伸出位的方块 → 前方(推的反向)。跨机器格/方块格边界
    /// 一律经 B3a 调度刻(<see cref="ScheduledTickKinds.PistonBlockMove"/>)延迟 1 tick 执行。</para>
    ///
    /// <para><b>可观察口</b>:方块由 <see cref="WorldCore.GetBlock(Cell)"/> 读取,改块事实走
    /// 0x119 <see cref="EventIds.BlockChanged"/>;活塞状态走 <see cref="AutoCore.Machine(uint)"/>。</para>
    /// </summary>
    public sealed class PistonBlockTests
    {
        private static readonly Cell East = new Cell(1, 0);

        private readonly record struct Changed(ulong Tick, Cell Cell, ushort OldId, ushort NewId);

        /// <summary>订阅 0x119:记录每次真正落地的方块变化及其 tick。</summary>
        private static List<Changed> RecordChanges(SimEngine engine)
        {
            var list = new List<Changed>();
            engine.Bus.Subscribe(EventIds.BlockChanged, (in SimEvent ev) =>
            {
                BlockDiffPayload p = engine.Arena.GetRef<BlockDiffPayload>(ev.Payload);
                list.Add(new Changed(engine.TickCount, p.Cell, p.OldId, p.NewId));
            });
            return list;
        }

        /// <summary>按 id 查机器视图(PistonExtended 断言用)。</summary>
        private static MachineView ViewOf(SimEngine engine, uint id)
        {
            for (int i = 0; i < engine.Auto.MachineCount; i++)
            {
                MachineView v = engine.Auto.MachineAt(i);
                if (v.MachineId == id) return v;
            }
            Assert.Fail($"机器 {id} 不存在");
            return default;
        }

        /// <summary>机括(西) → 活塞(东向);返回两格与 id。</summary>
        private static (Cell Switch, Cell Piston, uint SwitchId, uint PistonId) BuildRow(SimEngine engine)
        {
            Cell row = TestSim.FindGrassRun(engine, 4);
            Cell swCell = row;
            Cell pistonCell = row + East;
            uint sw = TestSim.PlaceMachine(engine, swCell, "machine:logic_switch");
            uint piston = TestSim.PlaceMachine(engine, pistonCell, "machine:piston");
            Assert.True(engine.Auto.SetMachineRotation(piston, 1)); // 朝东
            return (swCell, pistonCell, sw, piston);
        }

        // ==================== 1. 推方块:一格延迟后源空、目标有方块 ====================

        /// <summary>
        /// 活塞前方有可推方块、再前方为空 → 收到信号后恰好 1 tick,源格变 Air、目标格变为该方块,
        /// 两格各发一次 BlockChanged。
        /// <para>去掉哪段实现会红:活塞只认机器格(方块不动);方块分支绕过调度刻当场改块
        /// (变化事件 tick 不等于 before+1);清源不写 Air 覆盖(源格仍是草地/旧方块)。</para>
        /// </summary>
        [Fact]
        public void 活塞_推方块_信号触发后目标格变化()
        {
            SimEngine engine = TestSim.NewEngine();
            (_, Cell pistonCell, uint sw, uint piston) = BuildRow(engine);
            Cell blockCell = pistonCell + East;
            Cell targetCell = blockCell + East;
            TestSim.PlaceBlock(engine, blockCell, BlockIds.WoodFloor);

            engine.Tick(); // 预热:信号低,活塞不动
            Assert.Equal(BlockIds.WoodFloor, engine.WorldCore.GetBlock(blockCell));
            List<Changed> changes = RecordChanges(engine);

            TestSim.ToggleMachine(engine, sw);
            ulong before = engine.TickCount;
            engine.Tick(); // 信号在 tick 内变高;方块移动经调度刻在本 tick 边界执行

            Assert.Equal(BlockIds.Air, engine.WorldCore.GetBlock(blockCell));
            Assert.Equal(BlockIds.WoodFloor, engine.WorldCore.GetBlock(targetCell));
            Assert.True(ViewOf(engine, piston).PistonExtended, "推方块成功后活塞应处于伸出态");
            Assert.Equal(MachineState.Working, engine.Auto.Machine(piston));

            Changed removed = Assert.Single(changes, c => c.Cell == blockCell);
            Assert.Equal(before + 1, removed.Tick); // 延迟恰好 1 tick
            Assert.Equal(BlockIds.WoodFloor, removed.OldId);
            Assert.Equal(BlockIds.Air, removed.NewId);

            Changed placed = Assert.Single(changes, c => c.Cell == targetCell);
            Assert.Equal(before + 1, placed.Tick);
            Assert.Equal(BlockIds.WoodFloor, placed.NewId);

            engine.Tick();
            Assert.Equal(BlockIds.WoodFloor, engine.WorldCore.GetBlock(targetCell)); // 不重复推动
        }

        // ==================== 2. 不可推方块阻挡 ====================

        /// <summary>
        /// 前方两格都是不可推方块(岩层)→ 方块与活塞都不动,活塞进入 Blocked 状态。
        /// <para>去掉哪段实现会红:不校验可推性(岩层被推走);不区分方块格与机器链
        /// (活塞进入 Working/Idle 而不是 Blocked);被阻挡后仍发 BlockChanged。</para>
        /// </summary>
        [Fact]
        public void 活塞_被阻挡_不动作且给理由()
        {
            SimEngine engine = TestSim.NewEngine();
            (_, Cell pistonCell, uint sw, uint piston) = BuildRow(engine);
            Cell first = pistonCell + East;
            Cell second = first + East;
            TestSim.PlaceBlock(engine, first, BlockIds.Stone);   // 岩层
            TestSim.PlaceBlock(engine, second, BlockIds.Stone);  // 再前方仍是岩层

            engine.Tick(); // 预热
            List<Changed> changes = RecordChanges(engine);

            TestSim.ToggleMachine(engine, sw);
            engine.Tick();
            engine.Tick();

            Assert.Equal(BlockIds.Stone, engine.WorldCore.GetBlock(first));
            Assert.Equal(BlockIds.Stone, engine.WorldCore.GetBlock(second));
            Assert.Equal(pistonCell, ViewOf(engine, piston).Cell); // 活塞自身不动
            Assert.Equal(MachineState.Blocked, engine.Auto.Machine(piston));
            Assert.DoesNotContain(changes, c => c.Cell == first || c.Cell == second);
        }

        // ==================== 3. 存档往返 ====================

        /// <summary>
        /// 推出方块后存盘 → 读档 → 源格 Air、目标格方块、活塞伸出态均一致;
        /// 随后反向拉机括,方块经一格延迟回到源格(推的反向可逆)。
        /// <para>去掉哪段实现会红:方块位置不落在世界覆盖层(读档回草地);
        /// 活塞伸出态不随档恢复(读档后不触发拉回);拉回不写 BlockChanged。</para>
        /// </summary>
        [Fact]
        public void 活塞_存档往返_状态一致()
        {
            string saveRoot = Path.Combine(Path.GetTempPath(), "utopia_b4a_" + Guid.NewGuid().ToString("N"));
            try
            {
                SimEngine engine = SimEngine.Create(TestSim.DataDir(), 20261121, saveRoot);
                engine.StartNewGame(new Cell(0, 0), new Cell(40, 0));
                (Cell swCell, Cell pistonCell, uint sw, uint piston) = BuildRow(engine);
                Cell blockCell = pistonCell + East;
                Cell targetCell = blockCell + East;
                TestSim.PlaceBlock(engine, blockCell, BlockIds.WoodFloor);

                engine.Tick();
                TestSim.ToggleMachine(engine, sw);
                engine.Tick();
                Assert.Equal(BlockIds.Air, engine.WorldCore.GetBlock(blockCell));
                Assert.Equal(BlockIds.WoodFloor, engine.WorldCore.GetBlock(targetCell));
                Assert.True(ViewOf(engine, piston).PistonExtended);

                Assert.True(engine.SaveGame(1));
                Assert.True(engine.LoadGame(1), engine.LastLoadError);

                // 方块位置与活塞伸出态随档恢复
                Assert.Equal(BlockIds.Air, engine.WorldCore.GetBlock(blockCell));
                Assert.Equal(BlockIds.WoodFloor, engine.WorldCore.GetBlock(targetCell));
                uint swReloaded = engine.Auto.MachineIdAtCell(swCell);
                uint pistonReloaded = engine.Auto.MachineIdAtCell(swCell + East);
                Assert.True(ViewOf(engine, pistonReloaded).PistonExtended);
                Assert.True(engine.Auto.SignalAt(swReloaded));

                // 反向拉机括:方块经一格延迟回到源格(推的反向)
                List<Changed> changes = RecordChanges(engine);
                TestSim.ToggleMachine(engine, swReloaded);
                ulong before = engine.TickCount;
                engine.Tick();

                Assert.Equal(BlockIds.WoodFloor, engine.WorldCore.GetBlock(blockCell));
                Assert.Equal(BlockIds.Air, engine.WorldCore.GetBlock(targetCell));
                Assert.False(ViewOf(engine, pistonReloaded).PistonExtended);
                Assert.False(engine.Auto.SignalAt(swReloaded));

                Changed back = Assert.Single(changes, c => c.Cell == blockCell);
                Assert.Equal(before + 1, back.Tick);
                Assert.Equal(BlockIds.WoodFloor, back.NewId);
                Assert.Contains(changes, c => c.Cell == targetCell && c.NewId == BlockIds.Air);
            }
            finally
            {
                if (Directory.Exists(saveRoot)) Directory.Delete(saveRoot, true);
            }
        }
    }
}
