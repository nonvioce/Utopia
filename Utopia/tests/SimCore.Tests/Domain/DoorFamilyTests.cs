using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SimCore.Components;
using SimCore.Domain.WorldCore;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// B4-b 门族扩展 3 条验收用例:栅栏门 / 吊桥与既有枢门共用同一套数据驱动门族逻辑。
    ///
    /// <para><b>边界规则(写死)</b>:机器↔机器同 tick;任何跨「机器格 / 方块格」边界的传播
    /// 一律经 B3a 调度刻 <see cref="ScheduledTickKinds.SignalPropagate"/> 延迟 1 tick。</para>
    ///
    /// <para><b>可观察口</b>:方块态走 <see cref="WorldCore.GetBlock(Cell)"/>,
    /// 通行判定复用 <see cref="WorldCore.IsBlocked(ushort)"/>,变化事实走 0x119
    /// <see cref="EventIds.BlockChanged"/>。</para>
    /// </summary>
    public sealed class DoorFamilyTests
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

        /// <summary>机括(西) → 灵脉 → 栅栏门(关闭态),返回门格与机括 id。</summary>
        private static (Cell SwitchCell, Cell GateCell, uint Switch) BuildGateRow(SimEngine engine)
        {
            Cell row = TestSim.FindGrassRun(engine, 3);
            engine.DebugTeleportPlayer(row);
            uint sw = TestSim.PlaceMachine(engine, row, "machine:logic_switch");
            TestSim.PlaceMachine(engine, row + East, "machine:wire");
            Cell gateCell = row + East + East;
            TestSim.PlaceBlock(engine, gateCell, BlockIds.FenceGate);
            return (row, gateCell, sw);
        }

        /// <summary>机括(西) → 灵脉 → 吊桥(收起态,架在自然水格上)。</summary>
        private static (Cell SwitchCell, Cell BridgeCell, uint Switch) BuildBridgeRow(SimEngine engine)
        {
            Cell water = FindWater(engine, 128);
            Assert.True(water.X != int.MinValue, "世界固定种子下应能生成水域(测试前提不成立)");
            Cell wireCell = water + West;
            Cell switchCell = wireCell + West;
            uint sw = TestSim.PlaceMachine(engine, switchCell, "machine:logic_switch");
            TestSim.PlaceMachine(engine, wireCell, "machine:wire");
            TestSim.PlaceBlock(engine, water, BlockIds.DrawbridgeUp);
            Assert.Equal(BlockIds.Water, engine.WorldCore.NaturalBase(water));
            return (switchCell, water, sw);
        }

        /// <summary>玩家附近找一格自然水域(按自然基底扫描,再确保目标格已加载)。</summary>
        private static Cell FindWater(SimEngine engine, int radius)
        {
            Cell center = TestSim.PlayerCell(engine);
            for (int dy = -radius; dy <= radius; dy += 2)
                for (int dx = -radius; dx <= radius; dx += 2)
                {
                    var c = new Cell(center.X + dx, center.Y + dy);
                    if (engine.WorldCore.NaturalBase(c) != BlockIds.Water) continue;
                    engine.WorldCore.EnsureLoaded(c);
                    if (engine.WorldCore.GetBlock(c) == BlockIds.Water) return c;
                }
            return new Cell(int.MinValue, int.MinValue);
        }

        // ==================== 1. 栅栏门:开合与阻挡 ====================

        /// <summary>
        /// 关闭态栅栏门按阻挡判定;机括翻转后恰好 1 tick 开启且变为可通行;
        /// 再翻一次恰好 1 tick 关闭并恢复阻挡。
        /// <para>去掉哪段实现会红:门族只认枢门 ID(栅栏门不动作);跨边界绕过调度刻
        /// (变化 tick 不是 before+1);通行判定只加开启态或漏掉关闭态(IsBlocked 断言红)。</para>
        /// </summary>
        [Fact]
        public void 门族_栅栏门_信号开合与阻挡()
        {
            SimEngine engine = TestSim.NewEngine();
            (_, Cell gateCell, uint sw) = BuildGateRow(engine);

            engine.Tick(); // 预热:信号低,门保持关闭
            Assert.Equal(BlockIds.FenceGate, engine.WorldCore.GetBlock(gateCell));
            Assert.True(WorldCore.IsBlocked(BlockIds.FenceGate), "关闭态栅栏门应阻挡通行");

            List<Changed> changes = RecordChanges(engine);
            TestSim.ToggleMachine(engine, sw);
            ulong beforeOpen = engine.TickCount;
            engine.Tick();

            Assert.Equal(BlockIds.FenceGateOpen, engine.WorldCore.GetBlock(gateCell));
            Assert.False(WorldCore.IsBlocked(BlockIds.FenceGateOpen), "开启态栅栏门应可通行");
            Changed opened = Assert.Single(changes, c => c.Cell == gateCell);
            Assert.Equal(beforeOpen + 1, opened.Tick); // 恰好 1 tick
            Assert.Equal(BlockIds.FenceGate, opened.OldId);
            Assert.Equal(BlockIds.FenceGateOpen, opened.NewId);

            TestSim.ToggleMachine(engine, sw);
            ulong beforeClose = engine.TickCount;
            engine.Tick();

            Assert.Equal(BlockIds.FenceGate, engine.WorldCore.GetBlock(gateCell));
            Changed[] gateChanges = changes.Where(c => c.Cell == gateCell).ToArray();
            Assert.Equal(2, gateChanges.Length);
            Assert.Equal(beforeClose + 1, gateChanges[1].Tick);
            Assert.Equal(BlockIds.FenceGateOpen, gateChanges[1].OldId);
            Assert.Equal(BlockIds.FenceGate, gateChanges[1].NewId);
        }

        // ==================== 2. 吊桥:跨水放下与收起 ====================

        /// <summary>
        /// 收起态吊桥架在水格上不可通行;信号到达后恰好 1 tick 放下、可通行;
        /// 再翻一次恰好 1 tick 收起、恢复不可通行。
        /// <para>去掉哪段实现会红:吊桥不按门族配置登记(信号不触发);水面放置规则
        /// 只认木桥/石桥(PlaceBlock 断言先把红);通行判定漏掉收起态。</para>
        /// </summary>
        [Fact]
        public void 门族_吊桥_跨水放下与收起()
        {
            SimEngine engine = TestSim.NewEngine();
            (_, Cell bridgeCell, uint sw) = BuildBridgeRow(engine);

            engine.Tick(); // 预热:信号低,吊桥保持收起
            Assert.Equal(BlockIds.DrawbridgeUp, engine.WorldCore.GetBlock(bridgeCell));
            Assert.True(WorldCore.IsBlocked(BlockIds.DrawbridgeUp), "收起态吊桥应阻挡通行");

            List<Changed> changes = RecordChanges(engine);
            TestSim.ToggleMachine(engine, sw);
            ulong beforeDown = engine.TickCount;
            engine.Tick();

            Assert.Equal(BlockIds.DrawbridgeDown, engine.WorldCore.GetBlock(bridgeCell));
            Assert.False(WorldCore.IsBlocked(BlockIds.DrawbridgeDown), "放下态吊桥应可通行");
            Changed lowered = Assert.Single(changes, c => c.Cell == bridgeCell);
            Assert.Equal(beforeDown + 1, lowered.Tick);
            Assert.Equal(BlockIds.DrawbridgeUp, lowered.OldId);
            Assert.Equal(BlockIds.DrawbridgeDown, lowered.NewId);

            TestSim.ToggleMachine(engine, sw);
            ulong beforeUp = engine.TickCount;
            engine.Tick();

            Assert.Equal(BlockIds.DrawbridgeUp, engine.WorldCore.GetBlock(bridgeCell));
            Changed[] bridgeChanges = changes.Where(c => c.Cell == bridgeCell).ToArray();
            Assert.Equal(2, bridgeChanges.Length);
            Assert.Equal(beforeUp + 1, bridgeChanges[1].Tick);
            Assert.Equal(BlockIds.DrawbridgeDown, bridgeChanges[1].OldId);
            Assert.Equal(BlockIds.DrawbridgeUp, bridgeChanges[1].NewId);
        }

        // ==================== 3. 存档往返:两型状态与通行判定一致 ====================

        /// <summary>
        /// 栅栏门开启、吊桥放下时存盘 → 读档 → 两型方块态与通行判定一致;
        /// 读档后门族索引仍包含两型,反向拉机括仍各延迟 1 tick 关闭/收起。
        /// <para>去掉哪段实现会红:读档重建索引只收集枢门 ID(新两型读档后不再响应信号);
        /// 状态只存在运行时而不落世界覆盖层(读档回草地/水);吊桥在水面的覆盖未随档恢复。</para>
        /// </summary>
        [Fact]
        public void 门族_存档往返_两型状态一致()
        {
            string saveRoot = Path.Combine(Path.GetTempPath(), "utopia_b4b_" + Guid.NewGuid().ToString("N"));
            try
            {
                SimEngine engine = SimEngine.Create(TestSim.DataDir(), 20261121, saveRoot);
                engine.StartNewGame(new Cell(0, 0), new Cell(40, 0));
                (Cell gateSwitchCell, Cell gateCell, uint gateSw) = BuildGateRow(engine);
                (Cell bridgeSwitchCell, Cell bridgeCell, uint bridgeSw) = BuildBridgeRow(engine);

                engine.Tick();
                TestSim.ToggleMachine(engine, gateSw);
                TestSim.ToggleMachine(engine, bridgeSw);
                engine.Tick();
                Assert.Equal(BlockIds.FenceGateOpen, engine.WorldCore.GetBlock(gateCell));
                Assert.Equal(BlockIds.DrawbridgeDown, engine.WorldCore.GetBlock(bridgeCell));

                Assert.True(engine.SaveGame(1));
                Assert.True(engine.LoadGame(1), engine.LastLoadError);

                Assert.Equal(BlockIds.FenceGateOpen, engine.WorldCore.GetBlock(gateCell));
                Assert.Equal(BlockIds.DrawbridgeDown, engine.WorldCore.GetBlock(bridgeCell));
                Assert.False(WorldCore.IsBlocked(engine.WorldCore.GetBlock(gateCell)));
                Assert.False(WorldCore.IsBlocked(engine.WorldCore.GetBlock(bridgeCell)));

                uint gateSwReloaded = engine.Auto.MachineIdAtCell(gateSwitchCell);
                uint bridgeSwReloaded = engine.Auto.MachineIdAtCell(bridgeSwitchCell);
                Assert.NotEqual(0u, gateSwReloaded);
                Assert.NotEqual(0u, bridgeSwReloaded);
                Assert.True(engine.Auto.SignalAt(gateSwReloaded));
                Assert.True(engine.Auto.SignalAt(bridgeSwReloaded));

                // 读档后索引重建:反向拉机括,两型各在一格延迟后关闭/收起
                TestSim.ToggleMachine(engine, gateSwReloaded);
                TestSim.ToggleMachine(engine, bridgeSwReloaded);
                engine.Tick();

                Assert.Equal(BlockIds.FenceGate, engine.WorldCore.GetBlock(gateCell));
                Assert.Equal(BlockIds.DrawbridgeUp, engine.WorldCore.GetBlock(bridgeCell));
                Assert.True(WorldCore.IsBlocked(engine.WorldCore.GetBlock(gateCell)));
                Assert.True(WorldCore.IsBlocked(engine.WorldCore.GetBlock(bridgeCell)));
            }
            finally
            {
                if (Directory.Exists(saveRoot)) Directory.Delete(saveRoot, true);
            }
        }
    }
}
