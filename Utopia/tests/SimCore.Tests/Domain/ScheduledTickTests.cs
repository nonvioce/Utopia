using System;
using System.Collections.Generic;
using System.IO;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// B3a 延迟调度刻(scheduled tick)4 条验收用例。
    ///
    /// <para><b>语义</b>:登记时 tick 为 T、delay = d → 到期 tick = T + d;
    /// tick 计数器推进到 T + d 的那个边界执行一次。排序键固定为
    /// <c>(到期 tick, cell.X, cell.Y, kind)</c>,与登记顺序/字典遍历顺序无关。</para>
    ///
    /// <para><b>可观察口</b>:每次执行发布 <see cref="EventIds.ScheduledTickFired"/> 事实,
    /// 载荷 <see cref="ScheduledTickFiredPayload"/> 带格坐标与动作类型;用例只依赖这一条
    /// 公开契约,不读队列内部。</para>
    /// </summary>
    public sealed class ScheduledTickTests
    {
        private readonly record struct Fired(ulong Tick, int X, int Y, ushort Kind);

        /// <summary>订阅 0x11D 并按派发顺序记录(派发顺序 = 执行顺序)。</summary>
        private static List<Fired> Record(SimEngine engine)
        {
            var fired = new List<Fired>();
            engine.Bus.Subscribe(EventIds.ScheduledTickFired, (in SimEvent ev) =>
            {
                ScheduledTickFiredPayload p = engine.Arena.GetRef<ScheduledTickFiredPayload>(ev.Payload);
                fired.Add(new Fired(engine.TickCount, p.X, p.Y, p.Kind));
            });
            return fired;
        }

        /// <summary>临时存档根(用例结束清理;桥接测试同款做法)。</summary>
        private sealed class TempSaveRoot : IDisposable
        {
            public string Dir { get; } = Path.Combine(Path.GetTempPath(),
                "utopia_b3a_" + Guid.NewGuid().ToString("N"));

            public void Dispose()
            {
                try
                {
                    if (Directory.Exists(Dir)) Directory.Delete(Dir, true);
                }
                catch (IOException)
                {
                    // 临时目录清理失败不影响断言结论。
                }
            }
        }

        // ==================== 1. 到期 tick 精确 ====================

        /// <summary>
        /// 登记 delay=3 → 第 2 个 tick 不触发、第 3 个 tick 触发一次、第 4 个 tick 不再触发。
        /// <para>去掉哪段实现会红:把 <c>DrainDue</c> 的 <c>DueTick &lt;= nowTick</c> 改成
        /// <c>&lt;</c>(晚一 tick),或去掉执行后移除队列条目(第 4 tick 会再触发)。</para>
        /// </summary>
        [Fact]
        public void 调度刻_三tick后恰好触发一次()
        {
            SimEngine engine = TestSim.NewEngine();
            List<Fired> fired = Record(engine);

            Assert.True(engine.ScheduleTick(new Cell(6, 7), ScheduledTickKinds.BlockTick, 3));
            Assert.Equal(1, engine.PendingScheduledTickCount);

            engine.Tick();
            engine.Tick();
            Assert.Empty(fired);                       // 第 2 tick 不触发

            engine.Tick();
            Fired only = Assert.Single(fired);          // 第 3 tick 触发一次
            Assert.Equal(3UL, only.Tick);
            Assert.Equal(6, only.X);
            Assert.Equal(7, only.Y);
            Assert.Equal(ScheduledTickKinds.BlockTick, only.Kind);
            Assert.Equal(0, engine.PendingScheduledTickCount);

            engine.Tick();
            Assert.Single(fired);                       // 第 4 tick 不再触发(不重复)
        }

        // ==================== 2. 同 tick 顺序稳定 ====================

        /// <summary>
        /// 同 tick 到期 5 个不同格任务 → 按 (cell.X, cell.Y, kind) 升序执行;
        /// 两次运行(登记顺序相反)顺序完全一致。
        /// <para>去掉哪段实现会红:把排序键退回插入顺序/列表尾追加(第二次运行顺序会随登记顺序变);
        /// 或比较器漏掉 X/Y/kind 任一段(顺序与期望值不符)。</para>
        /// </summary>
        [Fact]
        public void 调度刻_同tick多任务顺序稳定()
        {
            (int X, int Y, ushort Kind)[] tasks =
            {
                (5, 5, ScheduledTickKinds.BlockTick),
                (3, 9, ScheduledTickKinds.BlockTick),
                (3, 4, ScheduledTickKinds.NeighborUpdate),
                (5, 1, ScheduledTickKinds.BlockTick),
                (3, 4, ScheduledTickKinds.BlockTick),
            };
            // 期望顺序 = (X, Y, kind) 升序;注意 (3,4) 两任务的 kind 决定先后。
            (int X, int Y, ushort Kind)[] expected =
            {
                (3, 4, ScheduledTickKinds.BlockTick),
                (3, 4, ScheduledTickKinds.NeighborUpdate),
                (3, 9, ScheduledTickKinds.BlockTick),
                (5, 1, ScheduledTickKinds.BlockTick),
                (5, 5, ScheduledTickKinds.BlockTick),
            };

            List<Fired> forward = RunOrder(tasks);
            List<Fired> reverse = RunOrder(Reverse(tasks));

            Assert.Equal(expected.Length, forward.Count);
            Assert.Equal(expected.Length, reverse.Count);
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.Equal(expected[i].X, forward[i].X);
                Assert.Equal(expected[i].Y, forward[i].Y);
                Assert.Equal(expected[i].Kind, forward[i].Kind);
                Assert.Equal(forward[i], reverse[i]); // 两次运行逐项一致
            }
        }

        private static List<Fired> RunOrder((int X, int Y, ushort Kind)[] tasks)
        {
            SimEngine engine = TestSim.NewEngine();
            List<Fired> fired = Record(engine);
            foreach ((int x, int y, ushort kind) in tasks)
                Assert.True(engine.ScheduleTick(new Cell(x, y), kind, 2));
            engine.Tick();
            engine.Tick();
            Assert.Equal(0, engine.PendingScheduledTickCount);
            return fired;
        }

        private static (int X, int Y, ushort Kind)[] Reverse((int X, int Y, ushort Kind)[] src)
        {
            var copy = ((int X, int Y, ushort Kind)[])src.Clone();
            Array.Reverse(copy);
            return copy;
        }

        // ==================== 3. 存档往返 ====================

        /// <summary>
        /// 登记 → 存盘 → 读档 → 剩余 tick 继续计时,最终恰好触发一次(不丢不重)。
        /// <para>去掉哪段实现会红:不写 scheduled_ticks 分节(读档后队列空,永不触发);
        /// 或读档后把 due 当成相对当前 tick 再加一次(晚 3 tick 才触发)。</para>
        /// </summary>
        [Fact]
        public void 调度刻_存档往返不丢不重()
        {
            using var temp = new TempSaveRoot();
            SimEngine a = SimEngine.Create(TestSim.DataDir(), 20261121, temp.Dir);
            a.StartNewGame(new Cell(0, 0), new Cell(40, 0));
            List<Fired> firedA = Record(a);

            Assert.True(a.ScheduleTick(new Cell(8, 2), ScheduledTickKinds.SignalPropagate, 3, 11));
            a.Tick();
            Assert.Empty(firedA);                       // tick 1:还未到期
            Assert.Equal(1, a.PendingScheduledTickCount);
            Assert.True(a.SaveGame(1));

            SimEngine b = SimEngine.Create(TestSim.DataDir(), 20261121, temp.Dir);
            List<Fired> firedB = Record(b);
            Assert.True(b.LoadGame(1), b.LastLoadError);
            Assert.Equal(1, b.PendingScheduledTickCount); // 队列随档恢复

            b.Tick();
            Assert.Empty(firedB);                       // tick 2:仍不触发
            b.Tick();
            Fired only = Assert.Single(firedB);          // tick 3:恰好一次
            Assert.Equal(3UL, only.Tick);
            Assert.Equal(8, only.X);
            Assert.Equal(2, only.Y);
            Assert.Equal(ScheduledTickKinds.SignalPropagate, only.Kind);
            Assert.Equal(0, b.PendingScheduledTickCount);

            b.Tick();
            b.Tick();
            Assert.Single(firedB);                      // 不重复触发
        }

        // ==================== 4. 单 tick 预算 ====================

        /// <summary>
        /// 一次登记 300 个任务(预算 256)→ 首个 tick 执行 256、顺延 44;
        /// 第二个 tick 执行剩余 44;最终 300 个各执行一次。
        /// <para>去掉哪段实现会红:去掉预算判断(首个 tick 就执行 300);
        /// 或超预算部分直接丢弃(总数 &lt; 300);或顺延后保留原条目导致重复执行(总数 &gt; 300)。</para>
        /// </summary>
        [Fact]
        public void 调度刻_超预算顺延且全部执行()
        {
            const int total = 300;
            SimEngine engine = TestSim.NewEngine();
            List<Fired> fired = Record(engine);

            for (int i = 0; i < total; i++)
                Assert.True(engine.ScheduleTick(new Cell(i % 30, i / 30), ScheduledTickKinds.BlockTick, 1));
            Assert.Equal(total, engine.PendingScheduledTickCount);

            engine.Tick();                              // 首个到期 tick:受预算约束
            Assert.Equal(SimEngine.ScheduledTickBudget, fired.Count);
            Assert.Equal(total - SimEngine.ScheduledTickBudget, engine.PendingScheduledTickCount);
            Assert.Equal(total - SimEngine.ScheduledTickBudget, engine.LastScheduledTickDeferred);

            engine.Tick();                              // 顺延部分下一 tick 全部执行
            Assert.Equal(total, fired.Count);
            Assert.Equal(0, engine.PendingScheduledTickCount);
            Assert.Equal(0, engine.LastScheduledTickDeferred);

            // 每个格恰好一次(不丢不重)。
            var cells = new HashSet<(int, int)>();
            foreach (Fired f in fired) Assert.True(cells.Add((f.X, f.Y)), $"重复执行 {f.X},{f.Y}");
            Assert.Equal(total, cells.Count);
        }
    }
}
