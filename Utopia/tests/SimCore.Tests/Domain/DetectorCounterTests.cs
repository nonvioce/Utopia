using System;
using System.IO;
using SimCore.Domain.ItemCore;
using SimCore.Domain.WorldCore;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// B4-e 侦测器与计数器:让机器网络第一次拥有「有状态、能计数」的元件。
    ///
    /// <para><b>侦测器(脉冲)</b>:贴着一个仓廪,比较「本 tick」与「上一 tick」的
    /// 容器物品数(或相邻方块 ID);变化时只在本 tick 输出 1,下一 tick 自动回落。
    /// 数量不变不输出。</para>
    ///
    /// <para><b>计数器(阈值)</b>:输入每出现一次上升沿计 1;累计到阈值时输出
    /// 1 tick 脉冲,并把本轮计数清零重新开始。阈值来自机器数据(缺省 3)。</para>
    ///
    /// <para><b>可观察口</b>:输出用 <see cref="AutoCore.SignalAt"/>;计数用
    /// <see cref="AutoCore.CounterCountOf"/>;读取仓廪内容用
    /// <see cref="ItemCore.CopyStorageInventory"/>。</para>
    /// </summary>
    public sealed class DetectorCounterTests
    {
        private static readonly Cell East = new Cell(1, 0);

        private static int CountIn(SimEngine engine, Cell cell, ushort itemId)
        {
            Span<ItemStackView> buffer = stackalloc ItemStackView[ItemCore.StorageSlotCapacity];
            int n = engine.ItemCore.CopyStorageInventory(cell, buffer);
            int total = 0;
            for (int i = 0; i < n; i++)
                if (buffer[i].ItemId == itemId) total += buffer[i].Count;
            return total;
        }

        /// <summary>把玩家背包里该物品的整堆存入仓廪(测试用最短路径)。</summary>
        private static void StoreFromPlayer(SimEngine engine, Cell cell, ushort item, int count)
        {
            engine.GrantItem(engine.Player, item, count);
            Span<ItemStackView> buf = stackalloc ItemStackView[ItemCore.MaxSlots];
            int n = engine.Items.CopyInventory(engine.Player, buf);
            int slot = -1;
            for (int i = 0; i < n; i++)
                if (buf[i].ItemId == item) { slot = buf[i].Slot; break; }
            Assert.InRange(slot, 0, ItemCore.MaxSlots - 1);
            Assert.True(engine.ItemCore.TryStoreFromSlot(engine.Player, cell, slot),
                engine.ItemCore.LastStorageError);
        }

        private static ushort Wood(SimEngine engine) => engine.Content.ItemIdOf("item:wood");

        /// <summary>
        /// 一个完整脉冲:机括抬起 → 推进 1 tick(计数器在 tick 末采样到高电平)
        /// → 机括落下 → 再推进 1 tick(此时计数器的阈值脉冲可见)。
        /// </summary>
        private static void SendPulse(SimEngine engine, uint switchId)
        {
            TestSim.ToggleMachine(engine, switchId);
            engine.Tick();
            TestSim.ToggleMachine(engine, switchId);
            engine.Tick();
        }

        // ==================== 1. 侦测器:变化 → 单 tick 脉冲 ====================

        /// <summary>
        /// 仓廪 5 件木头时侦测器不输出;变成 6 件的下一个 tick 输出真,
        /// 再下一个 tick 恢复假;之后数量不变继续为假。
        /// <para>去掉哪段实现会红:不做前后比较(恒假);变化后持续输出(第二个 tick
        /// 仍为真);每次 tick 都输出(数量不变时也为真)。</para>
        /// </summary>
        [Fact]
        public void 侦测器_容器数量变化时输出单tick脉冲()
        {
            SimEngine engine = TestSim.NewEngine();
            Cell row = TestSim.FindGrassRun(engine, 2);
            Cell storageCell = row;
            Cell detectorCell = row + East;
            TestSim.PlaceBlock(engine, storageCell, BlockIds.Storage);
            uint detector = TestSim.PlaceMachine(engine, detectorCell, "machine:detector");
            Assert.True(engine.Auto.SetMachineRotation(detector, 3)); // 朝西,盯着仓廪

            ushort wood = Wood(engine);
            StoreFromPlayer(engine, storageCell, wood, 5);
            Assert.Equal(5, CountIn(engine, storageCell, wood));

            engine.Tick(); // 基线:首次采样 5,不输出
            Assert.False(engine.Auto.SignalAt(detector));

            StoreFromPlayer(engine, storageCell, wood, 1);
            Assert.Equal(6, CountIn(engine, storageCell, wood));
            engine.Tick(); // 5 → 6:本 tick 输出
            Assert.True(engine.Auto.SignalAt(detector), "容器数量变化后应输出脉冲");

            engine.Tick(); // 脉冲只持续 1 tick
            Assert.False(engine.Auto.SignalAt(detector), "脉冲应在下一 tick 回落");

            engine.Tick(); // 数量不变
            Assert.False(engine.Auto.SignalAt(detector), "数量不变时不应输出");
        }

        // ==================== 2. 计数器:累计到阈值才输出 ====================

        /// <summary>
        /// 阈值 3:前 2 个脉冲输出仍假;第 3 个脉冲输出真;再给 1 个脉冲回到假。
        /// 语义写死:达到阈值的那一 tick 产生 1 tick 输出,同时本轮计数清零,
        /// 后续脉冲从 0 重新累计(因此第 4 个脉冲只是新一轮的第 1 个)。
        /// <para>去掉哪段实现会红:每来一个脉冲就输出(第 1 个就真);达到阈值后
        /// 不清零(之后一直真);不识别下降沿(连续高电平被当成多次脉冲)。</para>
        /// </summary>
        [Fact]
        public void 计数器_累计脉冲到阈值才输出()
        {
            SimEngine engine = TestSim.NewEngine();
            Cell row = TestSim.FindGrassRun(engine, 2);
            uint sw = TestSim.PlaceMachine(engine, row, "machine:logic_switch");
            uint counter = TestSim.PlaceMachine(engine, row + East, "machine:counter");

            engine.Tick();
            Assert.False(engine.Auto.SignalAt(counter));
            Assert.Equal(0, engine.Auto.CounterCountOf(counter));

            SendPulse(engine, sw);
            Assert.Equal(1, engine.Auto.CounterCountOf(counter));
            Assert.False(engine.Auto.SignalAt(counter), "1 个脉冲未到阈值");

            SendPulse(engine, sw);
            Assert.Equal(2, engine.Auto.CounterCountOf(counter));
            Assert.False(engine.Auto.SignalAt(counter), "2 个脉冲仍未到阈值");

            SendPulse(engine, sw);
            Assert.Equal(0, engine.Auto.CounterCountOf(counter)); // 达到阈值后本轮清零
            Assert.True(engine.Auto.SignalAt(counter), "第 3 个脉冲应输出");

            engine.Tick();
            Assert.False(engine.Auto.SignalAt(counter), "阈值脉冲只持续 1 tick");

            SendPulse(engine, sw); // 第 4 个脉冲 = 新一轮第 1 个
            Assert.Equal(1, engine.Auto.CounterCountOf(counter));
            Assert.False(engine.Auto.SignalAt(counter), "清零后重新累计,未到阈值不输出");
        }

        // ==================== 3. 存档往返:计数保留 ====================

        /// <summary>
        /// 计数器记到 2 时存盘 → 读档后仍是 2;再给 1 个脉冲即达阈值并输出。
        /// <para>去掉哪段实现会红:计数不写存档(读档后为 0,一次脉冲到不了阈值);
        /// 读档后 last_input 未恢复(高电平被误判成新上升沿)。</para>
        /// </summary>
        [Fact]
        public void 侦测器计数器_存档往返_计数保留()
        {
            string saveRoot = Path.Combine(Path.GetTempPath(),
                "simcore_b4e_save_" + Guid.NewGuid().ToString("N"));
            try
            {
                SimEngine engine = SimEngine.Create(TestSim.DataDir(), 20261122, saveRoot);
                engine.StartNewGame(new Cell(0, 0), new Cell(40, 0));
                Cell row = TestSim.FindGrassRun(engine, 2);
                Cell switchCell = row;
                Cell counterCell = row + East;
                uint sw = TestSim.PlaceMachine(engine, switchCell, "machine:logic_switch");
                uint counter = TestSim.PlaceMachine(engine, counterCell, "machine:counter");

                engine.Tick();
                SendPulse(engine, sw);
                SendPulse(engine, sw);
                Assert.Equal(2, engine.Auto.CounterCountOf(counter));

                Assert.True(engine.SaveGame(1));
                Assert.True(engine.LoadGame(1));

                uint counter2 = engine.Auto.MachineIdAtCell(counterCell);
                uint sw2 = engine.Auto.MachineIdAtCell(switchCell);
                Assert.NotEqual(0u, counter2);
                Assert.NotEqual(0u, sw2);
                Assert.Equal(2, engine.Auto.CounterCountOf(counter2));

                SendPulse(engine, sw2); // 2 → 3,达阈值
                Assert.True(engine.Auto.SignalAt(counter2), "读档后第 3 个脉冲应输出");
                engine.Tick();
                Assert.False(engine.Auto.SignalAt(counter2));
            }
            finally
            {
                if (Directory.Exists(saveRoot)) Directory.Delete(saveRoot, true);
            }
        }
    }
}
