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
    /// <para><b>侦测器(脉冲)</b>:四邻(N/E/S/W 固定方向序)任一格的容器物品数
    /// (或方块 ID)相对上一 tick 变化时,只在本 tick 输出 1,下一 tick 自动回落;
    /// 数量不变不输出。不要求变化发生在朝向格。</para>
    ///
    /// <para><b>计数器(阈值)</b>:输入每出现一次上升沿计 1;累计到阈值时
    /// <c>CounterOut</c> 置真并保持;下一个上升沿到来时计数清零、输出回到假。
    /// 阈值来自机器数据(缺省 3)。</para>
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
        /// 契约 2 逐句对应:
        /// <para>「累积脉冲到阈值才输出」→ 前 2 个脉冲为假,第 3 个为真;</para>
        /// <para>「达阈值后输出保持为真」→ 之后连续多个空 tick 仍为真;若实现退回
        /// 1 tick 脉冲,这几条断言必红;</para>
        /// <para>「直到下一个脉冲到来时清零并回到假」→ 第 4 个脉冲后计数 0、输出假,
        /// 后续脉冲从新一轮重新累计。</para>
        /// <para>去掉哪段实现会红:每来一个脉冲就输出(第 1 个就真);达阈值后立刻
        /// 清零(保持断言红);不识别下降沿(连续高电平被当成多次脉冲)。</para>
        /// </summary>
        [Fact]
        public void 计数器_累计脉冲到阈值才输出并保持()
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
            // 契约只要求「达阈值后输出保持为真」,不要求计数在阈值处饱和;
            // 这里只断言 ≥ 阈值,避免把 Equal(3) 这种实现细节写成契约。
            Assert.True(engine.Auto.CounterCountOf(counter) >= 3, "达阈值后计数应 ≥ 阈值");
            Assert.True(engine.Auto.SignalAt(counter), "第 3 个脉冲应输出");

            engine.Tick();
            Assert.True(engine.Auto.SignalAt(counter), "达阈值后输出应保持(空 tick 1)");
            engine.Tick();
            Assert.True(engine.Auto.SignalAt(counter), "达阈值后输出应保持(空 tick 2)");

            SendPulse(engine, sw); // 第 4 个脉冲:清零并回到假
            Assert.Equal(0, engine.Auto.CounterCountOf(counter));
            Assert.False(engine.Auto.SignalAt(counter), "下一个脉冲到来时应清零并回到假");

            SendPulse(engine, sw); // 新一轮第 1 个
            Assert.Equal(1, engine.Auto.CounterCountOf(counter));
            Assert.False(engine.Auto.SignalAt(counter), "清零后重新累计,未到阈值不输出");
        }

        /// <summary>
        /// 机括保持高电平 2 tick,计数器仍只 +1(只认上升沿)。
        /// <para>去掉 <c>input &amp;&amp; !CounterLastInput</c> 的防重复分支会红:
        /// 第二个高电平 tick 会被再计一次。</para>
        /// </summary>
        [Fact]
        public void 计数器_高电平持续两tick只计一次()
        {
            SimEngine engine = TestSim.NewEngine();
            Cell row = TestSim.FindGrassRun(engine, 2);
            uint sw = TestSim.PlaceMachine(engine, row, "machine:logic_switch");
            uint counter = TestSim.PlaceMachine(engine, row + East, "machine:counter");

            engine.Tick();
            TestSim.ToggleMachine(engine, sw);
            engine.Tick(); // 上升沿:计 1
            engine.Tick(); // 仍为高电平:不应再计
            Assert.Equal(1, engine.Auto.CounterCountOf(counter));

            TestSim.ToggleMachine(engine, sw);
            engine.Tick(); // 下降沿不计
            Assert.Equal(1, engine.Auto.CounterCountOf(counter));
            Assert.False(engine.Auto.SignalAt(counter));
        }

        // ==================== 3. 存档往返:计数保留 ====================

        /// <summary>
        /// 计数器记到 2 时存盘 → 读档后仍是 2;再给 1 个脉冲即达阈值并保持输出。
        /// <para>去掉哪段实现会红:计数不写存档(读档后为 0,一次脉冲到不了阈值);
        /// 达阈值后不保持(下一 tick 断言红)。</para>
        /// </summary>
        [Fact]
        public void 侦测器计数器_存档往返_计数保留()
        {
            string saveRoot = Path.Combine(Path.GetTempPath(),
                "simcore_b4e_save_" + Guid.NewGuid().ToString("N"));
            try
            {
                SimEngine engine = NewEngineWithSave(saveRoot);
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
                Assert.Equal(3, engine.Auto.CounterCountOf(counter2));
                Assert.True(engine.Auto.SignalAt(counter2), "读档后第 3 个脉冲应输出");
                engine.Tick();
                Assert.True(engine.Auto.SignalAt(counter2), "达阈值后输出应保持");
            }
            finally
            {
                if (Directory.Exists(saveRoot)) Directory.Delete(saveRoot, true);
            }
        }

        /// <summary>
        /// 输入为高时存盘:累计值、上一 tick 输入、锁存输出都必须随档恢复。
        /// 读档后机括仍为高,推进 1 tick 不得把它当成新的上升沿。
        /// <para>去掉哪段实现会红:<c>ctr_last_in</c> 不落盘 → 读档首 tick 计数被清零、
        /// 输出回落;<c>ctr_out</c> 不落盘 → 读档后输出为假。</para>
        /// </summary>
        [Fact]
        public void 计数器_高电平状态下存档往返_状态一致()
        {
            string saveRoot = Path.Combine(Path.GetTempPath(),
                "simcore_b4e_hi_" + Guid.NewGuid().ToString("N"));
            try
            {
                SimEngine engine = NewEngineWithSave(saveRoot);
                Cell row = TestSim.FindGrassRun(engine, 2);
                Cell switchCell = row;
                Cell counterCell = row + East;
                uint sw = TestSim.PlaceMachine(engine, switchCell, "machine:logic_switch");
                uint counter = TestSim.PlaceMachine(engine, counterCell, "machine:counter");

                engine.Tick();
                SendPulse(engine, sw);
                SendPulse(engine, sw); // 累计 2,输入已回落
                TestSim.ToggleMachine(engine, sw); // 抬到高电平
                engine.Tick(); // 上升沿 → 累计 3,锁存输出
                engine.Tick(); // 让锁存值传播到 Signal
                Assert.Equal(3, engine.Auto.CounterCountOf(counter));
                Assert.True(engine.Auto.SignalAt(counter));

                Assert.True(engine.SaveGame(1));
                Assert.True(engine.LoadGame(1));

                uint counter2 = engine.Auto.MachineIdAtCell(counterCell);
                Assert.NotEqual(0u, counter2);
                Assert.Equal(3, engine.Auto.CounterCountOf(counter2));
                Assert.True(engine.Auto.SignalAt(counter2), "锁存输出应随档恢复");

                engine.Tick(); // 输入仍高:不是新的上升沿
                // 高电平恢复后不得重复计数(失败时给出实际值)。
                Assert.Equal(3, engine.Auto.CounterCountOf(counter2));
                Assert.True(engine.Auto.SignalAt(counter2), "高电平期间输出保持");

                uint sw2 = engine.Auto.MachineIdAtCell(switchCell);
                SendPulse(engine, sw2); // 下一个上升沿:清零并回到假
                Assert.Equal(0, engine.Auto.CounterCountOf(counter2));
                engine.Tick(); // 让清零后的输出传播到 Signal
                Assert.False(engine.Auto.SignalAt(counter2));
            }
            finally
            {
                if (Directory.Exists(saveRoot)) Directory.Delete(saveRoot, true);
            }
        }

        // ==================== 4. 侦测器:四邻(含非正面) ====================

        /// <summary>
        /// 仓廪放在侦测器西侧,侦测器朝东(正面是另一格);西侧数量变化仍应输出。
        /// <para>去掉哪段实现会红:只采样 <c>FrontCell</c>(西侧变化永远看不到)。</para>
        /// </summary>
        [Fact]
        public void 侦测器_非正面相邻容器变化也触发()
        {
            SimEngine engine = TestSim.NewEngine();
            Cell row = TestSim.FindGrassRun(engine, 3);
            Cell storageCell = row;
            Cell detectorCell = row + East; // 正面(东)= row+2E,不是仓廪
            TestSim.PlaceBlock(engine, storageCell, BlockIds.Storage);
            uint detector = TestSim.PlaceMachine(engine, detectorCell, "machine:detector");
            Assert.True(engine.Auto.SetMachineRotation(detector, 1)); // 朝东

            ushort wood = Wood(engine);
            StoreFromPlayer(engine, storageCell, wood, 5);
            engine.Tick(); // 基线
            Assert.False(engine.Auto.SignalAt(detector));

            StoreFromPlayer(engine, storageCell, wood, 1);
            engine.Tick(); // 西侧(非正面)5 → 6
            Assert.True(engine.Auto.SignalAt(detector), "任一相邻容器变化都应触发");
        }

        /// <summary>
        /// 侦测器基线随存档:读档后先把仓廪 5 → 6,再推进 1 tick,必须输出
        /// (证明恢复的是旧基线 5,而不是把读档后的第一次采样当基线)。
        /// <para><b>可证伪性</b>:删掉 <c>AutoCore.Part2.cs:302-303</c> 的
        /// <c>det_blocks</c>/<c>det_counts</c> 落盘 → 读档后首个 tick 的采样即
        /// 「首次采样」(DetectorLastBlock = -1),此时仓廪已是 6,基线被重建为 6、
        /// 本 tick 不输出,下面的 <c>Assert.True</c> 必红。旧写法在读档后先推进
        /// 再 +1,丢失持久化时同样是「首次采样 5 → +1 变 6」,两条断言都绿,
        /// 无法证伪。</para>
        /// </summary>
        [Fact]
        public void 侦测器_基线状态存档往返()
        {
            string saveRoot = Path.Combine(Path.GetTempPath(),
                "simcore_b4e_det_" + Guid.NewGuid().ToString("N"));
            try
            {
                SimEngine engine = NewEngineWithSave(saveRoot);
                Cell row = TestSim.FindGrassRun(engine, 3);
                Cell storageCell = row;
                Cell detectorCell = row + East;
                TestSim.PlaceBlock(engine, storageCell, BlockIds.Storage);
                TestSim.PlaceMachine(engine, detectorCell, "machine:detector");

                ushort wood = Wood(engine);
                StoreFromPlayer(engine, storageCell, wood, 5);
                engine.Tick(); // 基线 5
                uint detector = engine.Auto.MachineIdAtCell(detectorCell);
                Assert.False(engine.Auto.SignalAt(detector));

                Assert.True(engine.SaveGame(1));
                Assert.True(engine.LoadGame(1));

                uint detector2 = engine.Auto.MachineIdAtCell(detectorCell);
                Assert.NotEqual(0u, detector2);

                // 先改数量、再推进:只有基线恢复成 5 才会输出。
                StoreFromPlayer(engine, storageCell, wood, 1);
                Assert.Equal(6, CountIn(engine, storageCell, wood));
                engine.Tick();
                Assert.True(engine.Auto.SignalAt(detector2),
                    "读档后基线应恢复为 5,仓廪变 6 的首次推进必须输出");
            }
            finally
            {
                if (Directory.Exists(saveRoot)) Directory.Delete(saveRoot, true);
            }
        }

        /// <summary>
        /// 基线往返契约的另一半:读档后数量未变,不得误发脉冲。
        /// 与 <see cref="侦测器_基线状态存档往返"/> 是<b>不同场景</b>(那条读档后先改
        /// 数量再推进);本条读档后不动仓廪、连续推进 2 tick,输出必须始终为假。
        /// <para>去掉哪段实现会红:把「首次采样」当成变化(去掉
        /// <c>AutoCore.DetectorCounter.cs:54</c> 的 <c>DetectorLastBlock[dir] &gt;= 0</c>
        /// 守卫,或未采样的方向以 0 而非 -1 初始化)→ 读档后首个 tick 恒发一次脉冲。</para>
        /// </summary>
        [Fact]
        public void 侦测器_读档后数量未变不误发脉冲()
        {
            string saveRoot = Path.Combine(Path.GetTempPath(),
                "simcore_b4e_det_quiet_" + Guid.NewGuid().ToString("N"));
            try
            {
                SimEngine engine = NewEngineWithSave(saveRoot);
                Cell row = TestSim.FindGrassRun(engine, 3);
                Cell storageCell = row;
                Cell detectorCell = row + East;
                TestSim.PlaceBlock(engine, storageCell, BlockIds.Storage);
                TestSim.PlaceMachine(engine, detectorCell, "machine:detector");

                ushort wood = Wood(engine);
                StoreFromPlayer(engine, storageCell, wood, 5);
                engine.Tick(); // 基线 5
                Assert.False(engine.Auto.SignalAt(engine.Auto.MachineIdAtCell(detectorCell)));

                Assert.True(engine.SaveGame(1));
                Assert.True(engine.LoadGame(1));

                uint detector2 = engine.Auto.MachineIdAtCell(detectorCell);
                Assert.NotEqual(0u, detector2);
                Assert.Equal(5, CountIn(engine, storageCell, wood)); // 读档后数量未变

                engine.Tick();
                Assert.False(engine.Auto.SignalAt(detector2), "读档后数量未变不应输出(第 1 tick)");
                engine.Tick();
                Assert.False(engine.Auto.SignalAt(detector2), "读档后数量未变不应输出(第 2 tick)");
            }
            finally
            {
                if (Directory.Exists(saveRoot)) Directory.Delete(saveRoot, true);
            }
        }

        private static SimEngine NewEngineWithSave(string saveRoot)
        {
            SimEngine engine = SimEngine.Create(TestSim.DataDir(), 20261122, saveRoot);
            engine.StartNewGame(new Cell(0, 0), new Cell(40, 0));
            return engine;
        }
    }
}
