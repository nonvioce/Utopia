using System;
using System.IO;
using System.Text.Json.Nodes;
using SimCore.Components;
using SimCore.Content;
using SimCore.Domain.ItemCore;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// 背包拖拽/快速移动(M5 表现层交互):取放整堆、拆分合并、Shift 快速移动、不同物品交换。
    /// </summary>
    public class ItemDragTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static SimEngine NewEngine(ulong seed = 20261101)
        {
            SimEngine engine = SimEngine.Create(DataDir(), seed);
            // 固定困难档:本类测物品拖拽,不依赖 P0.5 的默认难度;默认难度由 DifficultyContentTests/--difficulty-demo 覆盖。
            engine.StartNewGame(new Cell(0, 0), new Cell(1, 0), 0, 0, 0,
                engine.Content.DifficultyIdOf("difficulty:hard"));
            // 开局 100 金币占 slot 0;挪到 90,保证测试从空槽开始分配。
            ushort gold = engine.Content.ItemIdOf("item:gold");
            if (gold != 0) engine.Items.SwapSlots(engine.Player, 0, 90);
            return engine;
        }

        private static (ushort Item, int Count) StackAt(SimEngine engine, int slot)
        {
            Span<ItemStackView> stacks = stackalloc ItemStackView[ItemCore.MaxSlots];
            int n = engine.Items.CopyInventory(engine.Player, stacks);
            for (int i = 0; i < n; i++)
                if (stacks[i].Slot == slot) return (stacks[i].ItemId, stacks[i].Count);
            return (0, 0);
        }

        private static void AssertStack(SimEngine engine, int slot, ushort item, int count)
        {
            (ushort Item, int Count) s = StackAt(engine, slot);
            Assert.Equal(item, s.Item);
            Assert.Equal(count, s.Count);
        }

        private static JsonObject Parse(string json) => JsonNode.Parse(json) as JsonObject ?? new JsonObject();

        [Fact]
        public void 拖拽_取整堆放入空槽()
        {
            SimEngine engine = NewEngine();
            ushort berry = engine.Content.ItemIdOf("item:berry");
            engine.GrantItem(engine.Player, berry, 10);

            string first = engine.Items.TakeSlotJson(engine.Player, 0, 0);
            JsonObject carried = Parse(first);
            Assert.Equal((int)berry, carried["item"]!.GetValue<int>());
            Assert.Equal(10, carried["count"]!.GetValue<int>());
            Assert.Equal((ushort)0, StackAt(engine, 0).Item);

            string left = engine.Items.PlaceSlotJson(engine.Player, 10, first, 0);
            Assert.Equal("{}", left);
            AssertStack(engine, 10, berry, 10);
        }

        [Fact]
        public void 拖拽_右键拆分后合并()
        {
            SimEngine engine = NewEngine();
            ushort berry = engine.Content.ItemIdOf("item:berry");
            engine.GrantItem(engine.Player, berry, 10);

            // 拿起 4 件 → 原槽剩 6。
            string four = engine.Items.TakeSlotJson(engine.Player, 0, 4);
            Assert.Equal(4, Parse(four)["count"]!.GetValue<int>());
            AssertStack(engine, 0, berry, 6);

            // 放到空槽 10，再拿 2 件并与原槽合并。
            Assert.Equal("{}", engine.Items.PlaceSlotJson(engine.Player, 10, four, 0));
            string two = engine.Items.TakeSlotJson(engine.Player, 10, 2);
            Assert.Equal("{}", engine.Items.PlaceSlotJson(engine.Player, 0, two, 0));
            AssertStack(engine, 0, berry, 8);
            AssertStack(engine, 10, berry, 2);
        }

        [Fact]
        public void 拖拽_兼容表现层浮点JSON()
        {
            SimEngine engine = NewEngine();
            ushort berry = engine.Content.ItemIdOf("item:berry");
            engine.GrantItem(engine.Player, berry, 5);
            engine.Items.TakeSlotJson(engine.Player, 0, 0); // 清空 slot 0，模拟已拿在手中

            string floated = $"{{\"item\":{(int)berry}.0,\"count\":5.0}}";
            Assert.Equal("{}", engine.Items.PlaceSlotJson(engine.Player, 10, floated, 0));
            AssertStack(engine, 10, berry, 5);
        }

        [Fact]
        public void 拖拽_不同物品整堆交换()
        {
            SimEngine engine = NewEngine();
            ushort berry = engine.Content.ItemIdOf("item:berry");
            ushort wood = engine.Content.ItemIdOf("item:wood");
            engine.GrantItem(engine.Player, berry, 1);
            engine.GrantItem(engine.Player, wood, 1);

            string held = engine.Items.TakeSlotJson(engine.Player, 0, 0);
            string left = engine.Items.PlaceSlotJson(engine.Player, 1, held, 0);
            Assert.Equal((int)wood, Parse(left)["item"]!.GetValue<int>());
            AssertStack(engine, 1, berry, 1);
            Assert.Equal((ushort)0, StackAt(engine, 0).Item);
        }

        [Fact]
        public void 快速移动_快捷栏与背包互转()
        {
            SimEngine engine = NewEngine();
            ushort berry = engine.Content.ItemIdOf("item:berry");
            engine.GrantItem(engine.Player, berry, 5);

            Assert.True(engine.Items.QuickMoveSlot(engine.Player, 0));
            AssertStack(engine, 9, berry, 5);
            Assert.Equal((ushort)0, StackAt(engine, 0).Item);

            Assert.True(engine.Items.QuickMoveSlot(engine.Player, 9));
            AssertStack(engine, 0, berry, 5);
            Assert.Equal((ushort)0, StackAt(engine, 9).Item);
        }

        [Fact]
        public void 工具类型_硬度表与最优工具选择()
        {
            SimEngine engine = NewEngine();
            Assert.True(engine.Content.TryGetBlock(5, out BlockDto woodFloor));
            Assert.Equal(20, woodFloor.Hardness);
            Assert.Equal(ToolKind.Axe, woodFloor.ToolType);

            ushort gid = engine.Content.GatherableOfTerrain(22);
            Assert.NotEqual(0, gid);
            Assert.True(engine.Content.TryGetGatherable(gid, out GatherableDto tree));
            Assert.Equal(ToolKind.Axe, tree.ToolType);
            Assert.Equal(36, tree.Hardness);

            ushort axe = engine.Content.ItemIdOf("item:stone_axe");
            ushort pick = engine.Content.ItemIdOf("item:stone_pickaxe");
            engine.GrantItem(engine.Player, axe, 1);
            engine.GrantItem(engine.Player, pick, 1);
            Assert.Equal(axe, engine.Items.BestToolFor(engine.Player, ToolKind.Axe, 1));
            Assert.Equal(pick, engine.Items.BestToolFor(engine.Player, ToolKind.Pickaxe, 1));
        }

        [Fact]
        public void 收手_只放空槽或合并绝不交换()
        {
            SimEngine engine = NewEngine();
            ushort berry = engine.Content.ItemIdOf("item:berry");
            ushort wood = engine.Content.ItemIdOf("item:wood");
            engine.GrantItem(engine.Player, berry, 10);
            string held = engine.Items.TakeSlotJson(engine.Player, 0, 0);
            engine.GrantItem(engine.Player, wood, 5); // 占住 slot 0

            Assert.Equal("{}", engine.Items.ReturnStackJson(engine.Player, held));
            AssertStack(engine, 0, wood, 5);
            AssertStack(engine, 1, berry, 10);
        }

        [Fact]
        public void 丢弃_手中堆落到地面()
        {
            SimEngine engine = NewEngine();
            ushort berry = engine.Content.ItemIdOf("item:berry");
            engine.GrantItem(engine.Player, berry, 3);

            string held = engine.Items.TakeSlotJson(engine.Player, 0, 0);
            Assert.Equal((ushort)0, StackAt(engine, 0).Item);
            Assert.True(engine.Items.DropStackJson(engine.Player, held));
            Assert.Equal(0, engine.Items.Count(engine.Player, berry));
            Assert.Equal(1, engine.Items.GroundItemCount);
        }

        [Fact]
        public void 取放_保留耐久与种子基因()
        {
            SimEngine engine = NewEngine();
            ushort seed = engine.Content.ItemIdOf("item:wheat_seed");
            ushort pick = engine.Content.ItemIdOf("item:stone_pickaxe");
            byte[] genome = { 0, 1, 0, 1 };

            engine.GrantItemWithGenome(engine.Player, seed, 3, genome);
            engine.GrantItem(engine.Player, pick, 1);

            string seedHeld = engine.Items.TakeSlotJson(engine.Player, 0, 0);
            Assert.Equal("{}", engine.Items.PlaceSlotJson(engine.Player, 10, seedHeld, 0));
            Assert.Equal(genome, engine.Items.GetStackGenome(engine.Player, 10));

            string pickHeld = engine.Items.TakeSlotJson(engine.Player, 1, 0);
            Assert.Equal("{}", engine.Items.PlaceSlotJson(engine.Player, 11, pickHeld, 0));
            Span<ItemStackView> stacks = stackalloc ItemStackView[ItemCore.MaxSlots];
            int n = engine.Items.CopyInventory(engine.Player, stacks);
            int durability = 0;
            for (int i = 0; i < n; i++)
                if (stacks[i].Slot == 11) durability = stacks[i].Durability;
            Assert.True(durability > 0, "工具耐久应随槽位移动保留");
        }
    }
}
