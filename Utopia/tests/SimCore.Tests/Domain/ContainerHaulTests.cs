using System;
using System.Collections.Generic;
using System.IO;
using SimCore.Domain.AutoCore;
using SimCore.Domain.ItemCore;
using SimCore.Domain.WorldCore;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// B4-c2 容器互联搬运:信号驱动的仓廪 → 仓廪搬运。
    ///
    /// <para><b>摆放方式(写死)</b>:一行连续 3 格草地,自西向东依次为
    /// 目标仓廪 B、源仓廪 A、机括(开关)。机括紧邻源仓廪 A 并朝它输出信号,
    /// 因此 A 是「被信号驱动的容器」;搬运方向固定为「背离驱动源」——
    /// 从 A 搬到 A 另一侧的相邻容器 B。B 不被信号驱动,避免两容器互相来回搬。</para>
    ///
    /// <para><b>速率与边界(写死)</b>:每源容器每 tick 最多 1 件;机器/方块交界
    /// 的经营动作不在信号求值里当场执行,而是登记 B3a 调度刻
    /// (<see cref="ScheduledTickKinds.ContainerHaul"/>)延迟 1 tick 到期执行。</para>
    ///
    /// <para><b>可观察口</b>:两仓廪内容经 <see cref="ItemCore.CopyStorageInventory"/>
    /// 读取;容量拒绝经 <see cref="ItemCore.LastContainerHaulBlocked"/> /
    /// <see cref="ItemCore.ContainerHaulBlockedTotal"/> 观察。</para>
    /// </summary>
    public sealed class ContainerHaulTests
    {
        private static readonly Cell East = new Cell(1, 0);

        private readonly record struct Row(Cell Target, Cell Source, Cell SwitchCell, uint SwitchId);

        /// <summary>B(西) ← A(中) ← 机括(东);A 被信号驱动,流量背离驱动源流向 B。</summary>
        private static Row BuildHaulRow(SimEngine engine)
        {
            Cell row = TestSim.FindGrassRun(engine, 3);
            Cell target = row;
            Cell source = row + East;
            Cell switchCell = source + East;
            TestSim.PlaceBlock(engine, target, BlockIds.Storage);
            TestSim.PlaceBlock(engine, source, BlockIds.Storage);
            uint sw = TestSim.PlaceMachine(engine, switchCell, "machine:logic_switch");
            return new Row(target, source, switchCell, sw);
        }

        private static void StoreFromPlayer(SimEngine engine, Cell cell, ushort item, int count)
        {
            engine.GrantItem(engine.Player, item, count);
            int slot = SlotOf(engine, item);
            Assert.InRange(slot, 0, ItemCore.MaxSlots - 1);
            Assert.True(engine.ItemCore.TryStoreFromSlot(engine.Player, cell, slot),
                engine.ItemCore.LastStorageError);
        }

        private static int SlotOf(SimEngine engine, ushort itemId)
        {
            Span<ItemStackView> buf = stackalloc ItemStackView[ItemCore.MaxSlots];
            int n = engine.Items.CopyInventory(engine.Player, buf);
            for (int i = 0; i < n; i++)
                if (buf[i].ItemId == itemId) return buf[i].Slot;
            return -1;
        }

        private static int CountIn(SimEngine engine, Cell cell, ushort itemId)
        {
            Span<ItemStackView> buf = stackalloc ItemStackView[ItemCore.StorageSlotCapacity];
            int n = engine.ItemCore.CopyStorageInventory(cell, buf);
            int total = 0;
            for (int i = 0; i < n; i++)
                if (buf[i].ItemId == itemId) total += buf[i].Count;
            return total;
        }

        private static ushort Wood(SimEngine engine) => engine.Content.ItemIdOf("item:wood");

        // ==================== 1. 每 tick 最多搬 1 件 ====================

        /// <summary>
        /// A=10 木头、B 空;信号开启后每 tick 恰好搬 1 件,10 tick 搬空。
        /// <para>去掉哪段实现会红:一次性全搬(第一个 tick 后 B 就是 10);不做速率
        /// 上限(每 tick 增加多于 1);不搬(A 恒为 10)。</para>
        /// </summary>
        [Fact]
        public void 容器搬运_信号开启_每tick搬一件直到搬空()
        {
            SimEngine engine = TestSim.NewEngine();
            Row row = BuildHaulRow(engine);
            ushort wood = Wood(engine);
            StoreFromPlayer(engine, row.Source, wood, 10);
            Assert.Equal(10, CountIn(engine, row.Source, wood));
            Assert.Equal(0, CountIn(engine, row.Target, wood));
            Assert.Equal(0, engine.ItemCore.ContainerHauledTotal);

            TestSim.ToggleMachine(engine, row.SwitchId);
            int previous = 0;
            for (int tick = 1; tick <= 10; tick++)
            {
                engine.Tick();
                int moved = CountIn(engine, row.Target, wood);
                // 中间每个 tick 都只搬 1 件,且总量守恒(不丢不重)。
                Assert.Equal(tick, moved);
                Assert.Equal(1, moved - previous);
                Assert.Equal(10, CountIn(engine, row.Source, wood) + moved);
                previous = moved;
            }
            Assert.Equal(0, CountIn(engine, row.Source, wood));
            Assert.Equal(10, engine.ItemCore.ContainerHauledTotal);
        }

        // ==================== 2. 信号关闭 = 停 ====================

        /// <summary>
        /// 搬 3 件后关信号:后续 tick 计数不再变化;再开信号能继续搬。
        /// <para>去掉哪段实现会红:搬运不看信号(关掉仍继续);关闭后已登记的调度刻
        /// 不重校验信号(多搬 1 件);重新开启后不再扫描(无法继续)。</para>
        /// </summary>
        [Fact]
        public void 容器搬运_信号关闭_停止搬运()
        {
            SimEngine engine = TestSim.NewEngine();
            Row row = BuildHaulRow(engine);
            ushort wood = Wood(engine);
            StoreFromPlayer(engine, row.Source, wood, 10);

            TestSim.ToggleMachine(engine, row.SwitchId);
            for (int i = 0; i < 3; i++) engine.Tick();
            Assert.Equal(3, CountIn(engine, row.Target, wood));

            TestSim.ToggleMachine(engine, row.SwitchId); // 关闭
            int sourceBefore = CountIn(engine, row.Source, wood);
            int targetBefore = CountIn(engine, row.Target, wood);
            for (int i = 0; i < 5; i++) engine.Tick();
            Assert.Equal(sourceBefore, CountIn(engine, row.Source, wood));
            Assert.Equal(targetBefore, CountIn(engine, row.Target, wood));
            Assert.Equal(3, engine.ItemCore.ContainerHauledTotal);

            TestSim.ToggleMachine(engine, row.SwitchId); // 重新开启
            for (int i = 0; i < 2; i++) engine.Tick();
            Assert.Equal(targetBefore + 2, CountIn(engine, row.Target, wood));
            Assert.Equal(5, engine.ItemCore.ContainerHauledTotal);
        }

        // ==================== 3. 存档往返 ====================

        /// <summary>
        /// 搬到一半存盘 → 读档 → 两仓数量与搬运进度一致;继续搬能搬完、不丢不重。
        /// <para>去掉哪段实现会红:仓廪内容不随档(读档后数量归零);信号状态不随档
        /// (读档后不再搬);读档后调度刻/信号未接回(继续搬不动)。</para>
        /// </summary>
        [Fact]
        public void 容器搬运_存档往返_状态一致()
        {
            string saveRoot = Path.Combine(Path.GetTempPath(), "utopia_b4c2_" + Guid.NewGuid().ToString("N"));
            try
            {
                SimEngine engine = SimEngine.Create(TestSim.DataDir(), 20261122, saveRoot);
                engine.StartNewGame(new Cell(0, 0), new Cell(40, 0));
                Row row = BuildHaulRow(engine);
                ushort wood = Wood(engine);
                StoreFromPlayer(engine, row.Source, wood, 10);

                TestSim.ToggleMachine(engine, row.SwitchId);
                for (int i = 0; i < 4; i++) engine.Tick();
                Assert.Equal(4, CountIn(engine, row.Target, wood));
                Assert.Equal(6, CountIn(engine, row.Source, wood));
                Assert.True(engine.SaveGame(1));

                Assert.True(engine.LoadGame(1), engine.LastLoadError);
                engine.WorldCore.EnsureLoaded(row.Source);
                engine.WorldCore.EnsureLoaded(row.Target);

                // 搬运进度 = 两仓数量,随档一致。
                Assert.Equal(6, CountIn(engine, row.Source, wood));
                Assert.Equal(4, CountIn(engine, row.Target, wood));
                uint swReloaded = engine.Auto.MachineIdAtCell(row.SwitchCell);
                Assert.NotEqual(0u, swReloaded);
                Assert.True(engine.Auto.SignalAt(swReloaded), "读档后信号应保持为真");

                for (int i = 0; i < 6; i++)
                {
                    engine.Tick();
                    Assert.Equal(10, CountIn(engine, row.Source, wood) + CountIn(engine, row.Target, wood));
                }
                Assert.Equal(0, CountIn(engine, row.Source, wood));
                Assert.Equal(10, CountIn(engine, row.Target, wood));
            }
            finally
            {
                if (Directory.Exists(saveRoot)) Directory.Delete(saveRoot, true);
            }
        }

        // ==================== 4. 目标容量上限 ====================

        /// <summary>
        /// 目标仓廪 12 格全满 → 不再搬运,源容器数量不变,并给出可观察标志/计数。
        /// <para>去掉哪段实现会红:不判目标容量(物品被吞或源被扣);满了不置
        /// <see cref="ItemCore.LastContainerHaulBlocked"/>(无可观察状态)。</para>
        /// </summary>
        [Fact]
        public void 容器搬运_目标满_停止并给可观测标志()
        {
            SimEngine engine = TestSim.NewEngine();
            Row row = BuildHaulRow(engine);
            string[] fill =
            {
                "item:wood", "item:fiber", "item:clay", "item:coal", "item:flint", "item:feather",
                "item:egg", "item:apple", "item:berry", "item:carrot", "item:bread", "item:herb",
            };
            for (int i = 0; i < fill.Length; i++)
            {
                ushort item = engine.Content.ItemIdOf(fill[i]);
                Assert.NotEqual((ushort)0, item);
                StoreFromPlayer(engine, row.Target, item, 1);
            }
            Assert.Equal(ItemCore.StorageSlotCapacity, engine.ItemCore.StorageSlotUsed(row.Target));

            ushort mushroom = engine.Content.ItemIdOf("item:mushroom");
            Assert.NotEqual((ushort)0, mushroom);
            StoreFromPlayer(engine, row.Source, mushroom, 1);

            TestSim.ToggleMachine(engine, row.SwitchId);
            engine.Tick();
            engine.Tick();

            Assert.Equal(1, CountIn(engine, row.Source, mushroom)); // 源不丢
            Assert.Equal(ItemCore.StorageSlotCapacity, engine.ItemCore.StorageSlotUsed(row.Target));
            Assert.Equal(0, CountIn(engine, row.Target, mushroom));
            Assert.True(engine.ItemCore.LastContainerHaulBlocked, "目标满时应给出可观察标志");
            Assert.True(engine.ItemCore.ContainerHaulBlockedTotal >= 1);
            Assert.Equal(0, engine.ItemCore.ContainerHauledTotal);
        }
    }
}
