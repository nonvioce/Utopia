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
    /// B4-d 容器搬运筛选:给 B4-c2 的「信号驱动仓廪互联搬运」加白/黑名单,
    /// 让同一条流水线上的仓廪只转输指定物品。
    ///
    /// <para><b>筛选口径(写死)</b>:按<b>物品句柄</b>(内容表 <c>item:...</c> 的稳定 handle)
    /// 匹配,不新造平行枚举。<see cref="ContainerHaulFilterMode.Whitelist"/> 只搬列出的句柄;
    /// <see cref="ContainerHaulFilterMode.Blacklist"/> 排除列出的句柄;空名单黑名单等价于不过滤。
    /// 筛选只作用于搬运,不影响手动存/取。</para>
    ///
    /// <para><b>摆放方式</b>:一行连续 3 格草地,自西向东依次为目标仓廪 B、源仓廪 A、
    /// 机括(开关)。机括紧邻 A 并朝它输出,搬运方向固定为「背离驱动源」:A → B。</para>
    /// </summary>
    public sealed class ContainerFilterTests
    {
        private const string Wood = "item:wood";
        private const string Stone = "item:stone_block";

        private readonly record struct Row(Cell Target, Cell Source, uint Switch);

        private static Row BuildRow(SimEngine engine)
        {
            Cell west = TestSim.FindGrassRun(engine, 3);
            Cell source = west + new Cell(1, 0);
            Cell switchCell = source + new Cell(1, 0);
            TestSim.PlaceBlock(engine, west, BlockIds.Storage);
            TestSim.PlaceBlock(engine, source, BlockIds.Storage);
            uint sw = TestSim.PlaceMachine(engine, switchCell, "machine:logic_switch");
            return new Row(west, source, sw);
        }

        private static ushort Item(SimEngine engine, string id)
        {
            ushort handle = engine.Content.ItemIdOf(id);
            Assert.NotEqual((ushort)0, handle);
            return handle;
        }

        private static void Store(SimEngine engine, Cell cell, string id, int count)
        {
            ushort item = Item(engine, id);
            engine.GrantItem(engine.Player, item, count);
            Span<ItemStackView> bag = stackalloc ItemStackView[ItemCore.MaxSlots];
            int n = engine.Items.CopyInventory(engine.Player, bag);
            int slot = -1;
            for (int i = 0; i < n; i++)
                if (bag[i].ItemId == item) { slot = bag[i].Slot; break; }
            Assert.InRange(slot, 0, ItemCore.MaxSlots - 1);
            Assert.True(engine.ItemCore.TryStoreFromSlot(engine.Player, cell, slot),
                engine.ItemCore.LastStorageError);
        }

        private static int Count(SimEngine engine, Cell cell, string id)
        {
            ushort item = Item(engine, id);
            Span<ItemStackView> buf = stackalloc ItemStackView[ItemCore.StorageSlotCapacity];
            int n = engine.ItemCore.CopyStorageInventory(cell, buf);
            int total = 0;
            for (int i = 0; i < n; i++)
                if (buf[i].ItemId == item) total += buf[i].Count;
            return total;
        }

        // ==================== 1. 白名单 ====================

        /// <summary>
        /// 源容器木头 5 + 石头 5,白名单只允许木头:木头全搬到目标,石头原样留在源里。
        /// <para>去掉哪段实现会红:不看筛选(石头也被搬走);把筛选当黑名单(木头不搬);
        /// 只看源容器第一堆(石头先入槽时木头永远搬不走)。</para>
        /// </summary>
        [Fact]
        public void 搬运筛选_白名单只搬指定物品()
        {
            SimEngine engine = TestSim.NewEngine();
            Row row = BuildRow(engine);
            Store(engine, row.Source, Wood, 5);
            Store(engine, row.Source, Stone, 5);
            engine.ItemCore.SetContainerHaulFilter(row.Source, ContainerHaulFilterMode.Whitelist,
                Item(engine, Wood));

            TestSim.ToggleMachine(engine, row.Switch);
            for (int i = 0; i < 8; i++) engine.Tick();

            Assert.Equal(5, Count(engine, row.Target, Wood));
            Assert.Equal(0, Count(engine, row.Source, Wood));
            Assert.Equal(5, Count(engine, row.Source, Stone));
            Assert.Equal(0, Count(engine, row.Target, Stone));
            // 木头搬完后源里只剩不匹配的石头:可观测状态与「目标满」区分。
            Assert.True(engine.ItemCore.LastContainerHaulNoMatched);
            Assert.False(engine.ItemCore.LastContainerHaulBlocked);
        }

        // ==================== 2. 黑名单 ====================

        /// <summary>
        /// 黑名单屏蔽石头:木头照搬、石头不搬。空黑名单 = 不过滤(与 B4-c2 行为一致)。
        /// <para>去掉哪段实现会红:黑名单当白名单(只搬石头);不排除(石头也被搬);
        /// 空黑名单把全部物品挡掉(旧档兼容行为被破坏)。</para>
        /// </summary>
        [Fact]
        public void 搬运筛选_黑名单排除指定物品()
        {
            SimEngine engine = TestSim.NewEngine();
            Row row = BuildRow(engine);
            Store(engine, row.Source, Wood, 5);
            Store(engine, row.Source, Stone, 5);
            engine.ItemCore.SetContainerHaulFilter(row.Source, ContainerHaulFilterMode.Blacklist,
                Item(engine, Stone));
            Assert.True(engine.ItemCore.GetContainerHaulFilter(row.Source)
                .Allows(Item(engine, Wood)), "黑名单未列出的物品应放行");
            Assert.False(engine.ItemCore.GetContainerHaulFilter(row.Source)
                .Allows(Item(engine, Stone)), "黑名单列出的物品应拦截");

            TestSim.ToggleMachine(engine, row.Switch);
            for (int i = 0; i < 8; i++) engine.Tick();

            Assert.Equal(5, Count(engine, row.Target, Wood));
            Assert.Equal(0, Count(engine, row.Source, Wood));
            Assert.Equal(5, Count(engine, row.Source, Stone));
            Assert.Equal(0, Count(engine, row.Target, Stone));

            // 空黑名单 = 不过滤:新建一个源容器验证石头仍可搬。
            SimEngine plain = TestSim.NewEngine();
            Row second = BuildRow(plain);
            Store(plain, second.Source, Stone, 2);
            plain.ItemCore.SetContainerHaulFilter(second.Source, ContainerHaulFilterMode.Blacklist);
            TestSim.ToggleMachine(plain, second.Switch);
            for (int i = 0; i < 3; i++) plain.Tick();
            Assert.Equal(2, Count(plain, second.Target, Stone));
        }

        // ==================== 3. 存档往返 ====================

        /// <summary>
        /// 白名单只允许木头 → 搬 1 件 → 存盘 → 读档:筛选字段仍在,且继续搬时
        /// 仍只搬木头、石头不动(用行为验证,不只看字段)。
        /// <para>去掉哪段实现会红:筛选不随档(读档后石头也被搬);读档后筛选被重置成
        /// 不过滤(石头搬走);筛选字段在但搬运不查(石头搬走)。</para>
        /// </summary>
        [Fact]
        public void 搬运筛选_存档往返保留筛选()
        {
            string saveRoot = Path.Combine(Path.GetTempPath(),
                "utopia_b4d_" + Guid.NewGuid().ToString("N"));
            try
            {
                SimEngine engine = SimEngine.Create(TestSim.DataDir(), 20261122, saveRoot);
                engine.StartNewGame(new Cell(0, 0), new Cell(40, 0));
                Row row = BuildRow(engine);
                ushort wood = Item(engine, Wood);
                Store(engine, row.Source, Wood, 3);
                Store(engine, row.Source, Stone, 3);
                engine.ItemCore.SetContainerHaulFilter(row.Source,
                    ContainerHaulFilterMode.Whitelist, wood);

                TestSim.ToggleMachine(engine, row.Switch);
                engine.Tick();
                Assert.Equal(1, Count(engine, row.Target, Wood));
                Assert.True(engine.SaveGame(1));

                Assert.True(engine.LoadGame(1), engine.LastLoadError);
                engine.WorldCore.EnsureLoaded(row.Source);
                engine.WorldCore.EnsureLoaded(row.Target);

                ContainerHaulFilter restored = engine.ItemCore.GetContainerHaulFilter(row.Source);
                Assert.Equal(ContainerHaulFilterMode.Whitelist, restored.Mode);
                Assert.Contains(wood, restored.ItemIds);
                Assert.DoesNotContain(Item(engine, Stone), restored.ItemIds);

                for (int i = 0; i < 4; i++) engine.Tick();
                Assert.Equal(3, Count(engine, row.Target, Wood));
                Assert.Equal(0, Count(engine, row.Source, Wood));
                Assert.Equal(3, Count(engine, row.Source, Stone));
                Assert.Equal(0, Count(engine, row.Target, Stone));
            }
            finally
            {
                if (Directory.Exists(saveRoot)) Directory.Delete(saveRoot, true);
            }
        }
    }
}
