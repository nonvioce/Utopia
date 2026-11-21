using System;
using System.Collections.Generic;
using System.Linq;
using SimCore.Domain.WorldCore;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// B3b 邻居更新传播 3 条验收用例。
    ///
    /// <para><b>约定</b>:方块变化(0x110 落地成功 → 0x119)后不立即递归通知,而是经 B3a
    /// 调度刻登记一条 <see cref="ScheduledTickKinds.NeighborUpdate"/>(延迟 1 tick);
    /// 到期时按固定方向序 <b>W→E→S→N</b>(<see cref="NeighborUpdateRules.DirectionOrder"/>,
    /// 即 (-1,0)、(1,0)、(0,+1)、(0,-1);+y 向下 = 南)通知四邻,每条通知广播
    /// <see cref="EventIds.NeighborNotified"/>(0x11E)。</para>
    ///
    /// <para><b>可观察口</b>:0x11E 载荷 <see cref="NeighborUpdatePayload"/> 带邻居格/源格/
    /// 方向序索引/链式深度;用例只依赖该公开契约与 <see cref="SimEngine.NeighborUpdatesDiscarded"/>。</para>
    /// </summary>
    public sealed class NeighborUpdateTests
    {
        private static readonly Cell West = new Cell(-1, 0);
        private static readonly Cell East = new Cell(1, 0);
        private static readonly Cell South = new Cell(0, 1);
        private static readonly Cell North = new Cell(0, -1);

        private readonly record struct Notified(ulong Tick, Cell Cell, byte Direction, int Depth);
        private readonly record struct Changed(ulong Tick, Cell Cell, ushort NewId);

        /// <summary>订阅 0x11E:按派发顺序记录(派发顺序 = 约定方向序)。</summary>
        private static List<Notified> RecordNotifications(SimEngine engine)
        {
            var list = new List<Notified>();
            engine.Bus.Subscribe(EventIds.NeighborNotified, (in SimEvent ev) =>
            {
                NeighborUpdatePayload p = engine.Arena.GetRef<NeighborUpdatePayload>(ev.Payload);
                list.Add(new Notified(engine.TickCount, p.Cell, p.Direction, p.Depth));
            });
            return list;
        }

        /// <summary>订阅 0x119:记录每次真正落地的方块变化及其 tick。</summary>
        private static List<Changed> RecordChanges(SimEngine engine)
        {
            var list = new List<Changed>();
            engine.Bus.Subscribe(EventIds.BlockChanged, (in SimEvent ev) =>
            {
                BlockDiffPayload p = engine.Arena.GetRef<BlockDiffPayload>(ev.Payload);
                list.Add(new Changed(engine.TickCount, p.Cell, p.NewId));
            });
            return list;
        }

        /// <summary>tick 之外发 0x110(TestSim.Directed 会重置 arena,只能在派发外调用)。</summary>
        private static void Place(SimEngine engine, Cell cell)
        {
            TestSim.Directed(engine, EventIds.BlockChangeRequest, default, default,
                new BlockChangePayload(cell, BlockIds.WoodFloor, BlockActions.Place, default));
            Assert.Equal(BlockIds.WoodFloor, engine.WorldCore.GetBlock(cell));
        }

        /// <summary>事件派发中发 0x110:不能 Reset arena(会打断正在派发的载荷),只追加分配。</summary>
        private static void PlaceDuringDispatch(SimEngine engine, Cell cell)
        {
            uint h = engine.Arena.Alloc(new BlockChangePayload(
                cell, BlockIds.WoodFloor, BlockActions.Place, default));
            engine.Bus.Publish(SimEvent.Directed(EventIds.BlockChangeRequest, default, default,
                Fp32.Zero, h));
        }

        /// <summary>事件派发中切换方块(木地板 ↔ 自然地形),用于互相触发的循环防护用例。</summary>
        private static void ToggleDuringDispatch(SimEngine engine, Cell cell)
        {
            bool placed = engine.WorldCore.GetBlock(cell) == BlockIds.WoodFloor;
            ushort block = placed ? BlockIds.Air : BlockIds.WoodFloor;
            byte action = placed ? BlockActions.Remove : BlockActions.Place;
            uint h = engine.Arena.Alloc(new BlockChangePayload(cell, block, action, default));
            engine.Bus.Publish(SimEvent.Directed(EventIds.BlockChangeRequest, default, default,
                Fp32.Zero, h));
        }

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

        /// <summary>是否落在用例邻域(切比雪夫 ≤2):链式通知只可能落在 A/B 的相邻格。</summary>
        private static bool Near(Cell cell, Cell center)
            => Math.Abs(cell.X - center.X) <= 2 && Math.Abs(cell.Y - center.Y) <= 2;

        // ==================== 1. 四邻固定顺序 ====================

        /// <summary>
        /// 改一格 → 下一 tick 四邻按 W→E→S→N 各收到一次通知,且不是当场递归。
        /// <para>去掉哪段实现会红:去掉 0x119 → 调度刻登记(改格后立即通知,<c>Assert.Empty</c> 先红);
        /// 方向数组顺序改成 E→W→N→S(第二项顺序断言先红);漏掉任一方向(数量 ≠ 4 先红)。</para>
        /// </summary>
        [Fact]
        public void 邻居更新_改一格_四邻按固定顺序各收到一次()
        {
            SimEngine engine = TestSim.NewEngine();
            List<Notified> notified = RecordNotifications(engine);
            Cell center = FindGrassRow(engine, 1);

            Place(engine, center);
            Assert.Empty(notified);                    // 当场不递归,必须走延迟调度刻

            engine.Tick();
            Assert.Equal(4, notified.Count);
            Cell[] expected = { center + West, center + East, center + South, center + North };
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.Equal(expected[i], notified[i].Cell);
                Assert.Equal((byte)i, notified[i].Direction);
                Assert.Equal(1UL, notified[i].Tick);
                Assert.Equal(1, notified[i].Depth);
            }
        }

        // ==================== 2. 三层链式传播 ====================

        /// <summary>
        /// A 变 → tick+1 B 收到并变 → tick+2 C 收到并变;两次运行顺序完全一致。
        /// <para>去掉哪段实现会红:通知不走调度刻而在 0x119 里当场递归(三次变化挤在同一 tick,
        /// 递增断言先红);通知不携带深度(第二层深度恒为 1,<c>p.Depth == 2</c> 分支不触发,C 不变);
        /// 链式调度沿用当前 tick 而非 +1(两次变化同 tick)。</para>
        /// </summary>
        [Fact]
        public void 邻居更新_三层链式传播_每层延后一个tick()
        {
            ChainRun first = RunChain();
            ChainRun second = RunChain();

            Changed bChange = first.Changed.Single(c => c.Cell == first.B);
            Changed cChange = first.Changed.Single(c => c.Cell == first.C);
            Assert.Equal(1UL, bChange.Tick);            // A 在 tick0 变,B 在 tick1 变
            Assert.Equal(2UL, cChange.Tick);            // C 在 tick2 变
            Assert.True(bChange.Tick < cChange.Tick);

            Notified bGot = first.Notified.Single(n => n.Cell == first.B && n.Depth == 1);
            Notified cGot = first.Notified.Single(n => n.Cell == first.C && n.Depth == 2);
            Assert.Equal(1UL, bGot.Tick);
            Assert.Equal(2UL, cGot.Tick);

            // 两次运行通知序列逐项一致(确定性)。
            Assert.Equal(first.Notified.Count, second.Notified.Count);
            for (int i = 0; i < first.Notified.Count; i++)
                Assert.Equal(first.Notified[i], second.Notified[i]);
        }

        private readonly record struct ChainRun(
            Cell A, Cell B, Cell C, List<Notified> Notified, List<Changed> Changed);

        private static ChainRun RunChain()
        {
            SimEngine engine = TestSim.NewEngine();
            List<Notified> notified = RecordNotifications(engine);
            List<Changed> changed = RecordChanges(engine);
            Cell a = FindGrassRow(engine, 3);
            Cell b = a + East;
            Cell c = b + East;

            engine.Bus.Subscribe(EventIds.NeighborNotified, (in SimEvent ev) =>
            {
                NeighborUpdatePayload p = engine.Arena.GetRef<NeighborUpdatePayload>(ev.Payload);
                if (p.Cell == b && p.Depth == 1) PlaceDuringDispatch(engine, b);
                else if (p.Cell == c && p.Depth == 2) PlaceDuringDispatch(engine, c);
            });

            Place(engine, a);
            for (int i = 0; i < 6; i++) engine.Tick();

            Assert.Equal(BlockIds.WoodFloor, engine.WorldCore.GetBlock(b));
            Assert.Equal(BlockIds.WoodFloor, engine.WorldCore.GetBlock(c));
            return new ChainRun(a, b, c, notified, changed);
        }

        // ==================== 3. 循环防护 ====================

        /// <summary>
        /// A↔B 互触发时:同 tick 同格只通知一次,链式在深度上限处停止,总通知数有界。
        /// <para>去掉哪段实现会红:去掉同 tick 去重集(阶段一 B 在同一 tick 被 A、C 各通知一次,
        /// 断言 = 1 先红);去掉深度上限(阶段二永不停止,40 tick 后通知数远超上限);
        /// 去掉超限计数(<see cref="SimEngine.NeighborUpdatesDiscarded"/> = 0 先红)。</para>
        /// </summary>
        [Fact]
        public void 邻居更新_互相触发不无限循环_同tick同格只通知一次()
        {
            // 阶段一:同一 tick 两个源格(A、C)都与 B 相邻 → B 只应收到一次。
            SimEngine dedup = TestSim.NewEngine();
            List<Notified> dedupGot = RecordNotifications(dedup);
            Cell a1 = FindGrassRow(dedup, 3);
            Cell b1 = a1 + East;
            Cell c1 = a1 + East + East;
            Place(dedup, a1);
            Place(dedup, c1);                          // C,同 tick 也变
            dedup.Tick();
            List<Notified> firstTick = dedupGot
                .Where(n => n.Tick == 1 && (Near(n.Cell, a1) || Near(n.Cell, c1))).ToList(); // 只看本用例邻域(AI 采集等无关变化排除)
            Assert.Equal(1, firstTick.Count(n => n.Cell == b1));      // 同 tick 同格去重
            Assert.Equal(7, firstTick.Count);                         // 4 + 3(重复的 B 被丢弃)

            // 阶段二:A↔B 互相触发,深度上限内必然收敛。
            SimEngine loop = TestSim.NewEngine();
            List<Notified> loopGot = RecordNotifications(loop);
            Cell a2 = FindGrassRow(loop, 2);
            Cell b2 = a2 + East;
            loop.Bus.Subscribe(EventIds.NeighborNotified, (in SimEvent ev) =>
            {
                NeighborUpdatePayload p = loop.Arena.GetRef<NeighborUpdatePayload>(ev.Payload);
                if (p.Cell == a2 || p.Cell == b2) ToggleDuringDispatch(loop, p.Cell);
            });

            Place(loop, a2);
            for (int i = 0; i < 40; i++) loop.Tick();

            // 只统计本用例邻域:同期 AI 采集/再生也会改块并触发无关通知,不属于互触发链。
            List<Notified> chain = loopGot.Where(n => Near(n.Cell, a2)).ToList();
            Assert.InRange(chain.Count, 1, NeighborUpdateRules.MaxDepth * 4);
            Assert.Equal((ulong)NeighborUpdateRules.MaxDepth, chain[chain.Count - 1].Tick);
            Assert.True(loop.NeighborUpdatesDiscarded > 0, "超过深度上限的通知应计数");

            var seen = new HashSet<(ulong, Cell)>();
            foreach (Notified n in chain)
                Assert.True(seen.Add((n.Tick, n.Cell)), $"同 tick 同格重复通知: tick {n.Tick} {n.Cell}");
        }
    }
}
