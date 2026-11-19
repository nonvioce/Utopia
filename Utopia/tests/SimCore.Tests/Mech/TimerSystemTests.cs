using System;
using SimCore.Components;
using SimCore.Infra;
using SimCore.Mech;
using Xunit;

namespace SimCore.Tests.Mech
{
    /// <summary>TimerSystem 测试(03 §3.3 测试要点:就绪语义、Consume、批量到期升序)。</summary>
    public class TimerSystemTests
    {
        [Fact]
        public void 就绪语义_边界()
        {
            // Set(1, 100, 300) → due=400:399 不就绪、400 就绪
            var timers = new CompTimers();
            TimerSystem.Set(ref timers, 1, 100, 300);
            Assert.True(TimerSystem.Has(in timers, 1));
            Assert.False(TimerSystem.IsReady(in timers, 1, 399));
            Assert.True(TimerSystem.IsReady(in timers, 1, 400));
            Assert.False(TimerSystem.Has(in timers, 2)); // 未设置的 ID
        }

        [Fact]
        public void Consume_就绪移除未到期保留()
        {
            var timers = new CompTimers();
            TimerSystem.Set(ref timers, 1, 100, 300);
            Assert.False(TimerSystem.Consume(ref timers, 1, 399)); // 未到期:不动
            Assert.True(TimerSystem.Has(in timers, 1));
            Assert.True(TimerSystem.Consume(ref timers, 1, 400));  // 到期:移除
            Assert.False(TimerSystem.Has(in timers, 1));
        }

        [Fact]
        public void 同ID覆盖_调用序最后写入生效()
        {
            var timers = new CompTimers();
            TimerSystem.Set(ref timers, 3, 100, 100); // due 200
            TimerSystem.Set(ref timers, 3, 100, 900); // 覆盖 due 1000
            Assert.False(TimerSystem.IsReady(in timers, 3, 500));
            Assert.True(TimerSystem.IsReady(in timers, 3, 1000));
            Assert.Equal(1, timers.Count); // 不重复成条
        }

        [Fact]
        public void TickExpire_行序收集压缩保序()
        {
            // 03 §3.3:ID 5/2/7 同 tick 到期 → 按数组升序返回 [2,5,7],压缩后其余保序
            var timers = new CompTimers();
            TimerSystem.Set(ref timers, 5, 0, 10);  // due 10
            TimerSystem.Set(ref timers, 2, 0, 10);  // due 10
            TimerSystem.Set(ref timers, 7, 0, 10);  // due 10
            TimerSystem.Set(ref timers, 9, 0, 999); // due 999 保留

            Span<ushort> expired = stackalloc ushort[16];
            int n = TimerSystem.TickExpire(ref timers, 10, expired);
            Assert.Equal(3, n);
            Assert.Equal((ushort)2, expired[0]);
            Assert.Equal((ushort)5, expired[1]);
            Assert.Equal((ushort)7, expired[2]);
            Assert.Equal(1, timers.Count); // 仅剩 9
            Assert.True(TimerSystem.Has(in timers, 9));
        }

        [Fact]
        public void TickExpire_输出缓冲不足留到下tick()
        {
            var timers = new CompTimers();
            TimerSystem.Set(ref timers, 1, 0, 5);
            TimerSystem.Set(ref timers, 2, 0, 5);

            Span<ushort> expired = stackalloc ushort[1];
            int n = TimerSystem.TickExpire(ref timers, 5, expired);
            Assert.Equal(1, n);
            Assert.Equal(1, timers.Count); // 缓冲不足的留到下 tick

            n = TimerSystem.TickExpire(ref timers, 5, expired);
            Assert.Equal(1, n);
            Assert.Equal(0, timers.Count);
        }

        [Fact]
        public void 零时长立即到期()
        {
            var timers = new CompTimers();
            TimerSystem.Set(ref timers, 4, 100, 0);
            Assert.True(TimerSystem.IsReady(in timers, 4, 100));
        }

        [Fact]
        public void 容量超限抛异常()
        {
            var timers = new CompTimers();
            for (ushort i = 0; i < Buf16<TimerEntry>.Capacity; i++)
                TimerSystem.Set(ref timers, i, 0, 100 + i);
            Assert.Throws<SimException>(() => TimerSystem.Set(ref timers, 99, 0, 100));
        }
    }
}
