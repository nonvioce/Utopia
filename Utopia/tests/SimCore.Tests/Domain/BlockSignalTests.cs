using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SimCore.Domain.AutoCore;
using SimCore.Domain.WorldCore;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// B3c-min 薄方块适配层 3 条验收用例:方块作为信号节点 + 方块执行件(门)。
    ///
    /// <para><b>边界规则(写死)</b>:机器↔机器仍是 AutoCore 同 tick 固定点求值;
    /// 任何跨「机器格 / 方块格」边界的传播一律经 B3a 调度刻
    /// <see cref="ScheduledTickKinds.SignalPropagate"/> 延迟 1 tick 执行。
    /// B3b 邻居更新只负责方块变化的四邻通知,不参与机器图求值。</para>
    ///
    /// <para><b>可观察口</b>:门是方块(<see cref="BlockIds.Door"/> 关闭阻挡 /
    /// <see cref="BlockIds.DoorOpen"/> 开启可通行),由 <see cref="WorldCore.GetBlock(Cell)"/>
    /// 读取;门动作走 0x110 → 0x119 <see cref="EventIds.BlockChanged"/>,用例按格过滤后断言。</para>
    /// </summary>
    public sealed class BlockSignalTests
    {
        private static readonly Cell East = new Cell(1, 0);
        private static readonly Cell West = new Cell(-1, 0);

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

        /// <summary>直接注册机器(绕过套件/知识;与 AutoLogicTests 同款)。</summary>
        private static uint PlaceMachine(SimEngine engine, Cell cell, string id)
        {
            ushort refId = engine.Content.MachineIdOf(id);
            Assert.NotEqual((ushort)0, refId);
            uint machine = engine.Auto.DebugAddMachine(refId, cell, engine.Player);
            Assert.NotEqual(0u, machine);
            return machine;
        }

        /// <summary>系统行为放置方块(actor=0:跳过材料/可达校验)。</summary>
        private static void PlaceBlock(SimEngine engine, Cell cell, ushort block)
        {
            engine.WorldCore.EnsureLoaded(cell);
            TestSim.Directed(engine, EventIds.BlockChangeRequest, default, default,
                new BlockChangePayload(cell, block, BlockActions.Place, default));
            Assert.Equal(block, engine.WorldCore.GetBlock(cell));
        }

        private static void Toggle(SimEngine engine, uint machine)
            => TestSim.Directed(engine, EventIds.MachineToggleRequest, engine.Player, engine.Player,
                new MachineTogglePayload(machine));

        private static void RemoveMachine(SimEngine engine, uint machine)
            => TestSim.Directed(engine, EventIds.MachineRemoveRequest, engine.Player, engine.Player,
                new MachineRemovePayload(machine));

        /// <summary>在玩家附近找一段连续可放置的草地(测试地图确定性生成,扫描结果稳定)。</summary>
        private static Cell FindGrassRow(SimEngine engine, int length)
        {
            for (int y = -8; y <= 8; y++)
            {
                for (int x = -20; x <= 20 - length; x++)
                {
                    bool ok = true;
                    for (int i = 0; i < length; i++)
                    {
                        Cell c = new Cell(x + i, y);
                        engine.WorldCore.EnsureLoaded(c);
                        if (engine.WorldCore.GetBlock(c) != BlockIds.Grass)
                        {
                            ok = false;
                            break;
                        }
                    }
                    if (ok) return new Cell(x, y);
                }
            }
            throw new InvalidOperationException("测试地图附近找不到连续草地(测试前提不成立)");
        }

        /// <summary>机括 → 灵脉 → 门(门与灵脉相邻,与机括隔一格)。</summary>
        private static (Cell Switch, Cell Wire, Cell Door, uint SwitchId, uint WireId) BuildRow(
            SimEngine engine)
        {
            Cell row = FindGrassRow(engine, 3);
            engine.DebugTeleportPlayer(row); // 拆除机器需要玩家在 3 格内
            Cell swCell = row;
            Cell wireCell = row + East;
            Cell doorCell = row + East + East;
            uint sw = PlaceMachine(engine, swCell, "machine:logic_switch");
            uint wire = PlaceMachine(engine, wireCell, "machine:wire");
            PlaceBlock(engine, doorCell, BlockIds.Door);
            return (swCell, wireCell, doorCell, sw, wire);
        }

        // ==================== 1. 一格延迟开门 ====================

        /// <summary>
        /// 机括翻转 → 同 tick 机器图内灵脉变高 → 跨到方块门的信号经调度刻延迟 1 tick 开门;
        /// 翻转当场门不动作。
        /// <para>去掉哪段实现会红:去掉方块端点扫描(门永不变化);跨边界不走调度刻而在
        /// DoesSignal 里直接改块(翻转当场就开,<c>Assert.Equal(Door, ...)</c> 先红);
        /// 延迟写成 0 或 2(变化事件 tick 不等于 before+1)。</para>
        /// </summary>
        [Fact]
        public void 方块信号_机括到门_一格延迟后开门()
        {
            SimEngine engine = TestSim.NewEngine();
            (_, Cell wireCell, Cell doorCell, uint sw, _) = BuildRow(engine);
            List<Changed> changes = RecordChanges(engine);

            engine.Tick(); // 预热:信号全低,门保持关闭
            Assert.Equal(BlockIds.Door, engine.WorldCore.GetBlock(doorCell));
            Assert.Empty(changes.Where(c => c.Cell == doorCell));

            Toggle(engine, sw); // 机括翻转(命令当场生效,信号在下一 tick 求值)
            Assert.Equal(BlockIds.Door, engine.WorldCore.GetBlock(doorCell)); // 当场不开
            ulong before = engine.TickCount;

            engine.Tick(); // 恰好 1 tick 后

            uint wireId = engine.Auto.MachineIdAtCell(wireCell);
            Assert.True(engine.Auto.SignalAt(wireId), "机器图内灵脉应在同一 tick 变高");
            Assert.Equal(BlockIds.DoorOpen, engine.WorldCore.GetBlock(doorCell));

            Changed only = Assert.Single(changes.Where(c => c.Cell == doorCell));
            Assert.Equal(before + 1, only.Tick);           // 延迟恰好 1 tick
            Assert.Equal(BlockIds.Door, only.OldId);
            Assert.Equal(BlockIds.DoorOpen, only.NewId);

            engine.Tick();
            Assert.Single(changes.Where(c => c.Cell == doorCell)); // 不重复动作
        }

        // ==================== 2. 断开路径不动作 ====================

        /// <summary>
        /// 移除中间的灵脉后拉机括:信号到不了门,门保持关闭,且没有额外 BlockChanged。
        /// <para>去掉哪段实现会红:端点扫描只看机括而不看实际相邻的灵脉(移除后仍把门打开),
        /// 或门在无驱动时自行翻转。</para>
        /// </summary>
        [Fact]
        public void 方块信号_断开路径_门不动作()
        {
            SimEngine engine = TestSim.NewEngine();
            (_, _, Cell doorCell, uint sw, uint wire) = BuildRow(engine);

            engine.Tick(); // 预热
            RemoveMachine(engine, wire); // 断开机括与门之间的灵脉
            Assert.Equal(0u, engine.Auto.MachineIdAtCell(doorCell + West));

            List<Changed> changes = RecordChanges(engine);
            Toggle(engine, sw);
            for (int i = 0; i < 5; i++) engine.Tick();

            Assert.Equal(BlockIds.Door, engine.WorldCore.GetBlock(doorCell)); // 门保持关闭
            Assert.Empty(changes.Where(c => c.Cell == doorCell));             // 没有额外 BlockChanged
        }

        // ==================== 3. 存档往返 ====================

        /// <summary>
        /// 门开着存盘 → 读档 → 门仍开、机器信号一致;随后反向拉机括仍能在一格延迟后关门。
        /// <para>去掉哪段实现会红:门状态不落在世界覆盖层(读档回草地);跨边界调度状态
        /// 不随档恢复导致读档后无法再关门;读档后端点"上次期望值"未清空(反向拉机括不触发)。</para>
        /// </summary>
        [Fact]
        public void 方块信号_存档往返_门与信号一致()
        {
            string saveRoot = Path.Combine(Path.GetTempPath(), "utopia_b3c_" + Guid.NewGuid().ToString("N"));
            try
            {
                SimEngine engine = SimEngine.Create(TestSim.DataDir(), 20261121, saveRoot);
                engine.StartNewGame(new Cell(0, 0), new Cell(40, 0));
                (Cell swCell, Cell wireCell, Cell doorCell, uint sw, _) = BuildRow(engine);

                engine.Tick();
                Toggle(engine, sw);
                engine.Tick();
                Assert.Equal(BlockIds.DoorOpen, engine.WorldCore.GetBlock(doorCell));
                Assert.True(engine.Auto.SignalAt(engine.Auto.MachineIdAtCell(wireCell)));

                Assert.True(engine.SaveGame(1));
                Assert.True(engine.LoadGame(1), engine.LastLoadError);

                // 门与信号随档恢复
                Assert.Equal(BlockIds.DoorOpen, engine.WorldCore.GetBlock(doorCell));
                uint swReloaded = engine.Auto.MachineIdAtCell(swCell);
                uint wireReloaded = engine.Auto.MachineIdAtCell(wireCell);
                Assert.True(engine.Auto.SignalAt(swReloaded));
                Assert.True(engine.Auto.SignalAt(wireReloaded));

                // 反向拉机括:信号变低 → 门在一格延迟后关闭
                List<Changed> changes = RecordChanges(engine);
                Toggle(engine, swReloaded);
                ulong before = engine.TickCount;
                engine.Tick();

                Assert.False(engine.Auto.SignalAt(wireReloaded));
                Assert.Equal(BlockIds.Door, engine.WorldCore.GetBlock(doorCell));
                Changed only = Assert.Single(changes.Where(c => c.Cell == doorCell));
                Assert.Equal(before + 1, only.Tick);
                Assert.Equal(BlockIds.DoorOpen, only.OldId);
                Assert.Equal(BlockIds.Door, only.NewId);
            }
            finally
            {
                if (Directory.Exists(saveRoot)) Directory.Delete(saveRoot, true);
            }
        }
    }
}
