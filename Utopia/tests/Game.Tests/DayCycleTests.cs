using GameCore;
using Xunit;

namespace Game.Tests
{
    /// <summary>昼夜曲线(技术设计 12 §8)。</summary>
    public class DayCycleTests
    {
        const int Day = DayCycle.TicksPerDay;

        [Fact]
        public void At_Dawn_SunIsInTheEast()
        {
            var s = DayCycle.At(0, Day, 70f);
            Assert.True(System.Math.Abs(s.Altitude) < 1f);
            Assert.Equal(0f, s.Azimuth, 0);
            Assert.False(s.IsMoon);
            Assert.True(s.Energy < 0.01f);      // 地平线处渐隐
        }

        [Fact]
        public void At_Noon_SunIsHighest()
        {
            var noon = DayCycle.At(DayCycle.DuskTick / 2, Day, 70f);
            var morning = DayCycle.At(DayCycle.DuskTick / 4, Day, 70f);
            Assert.True(noon.Altitude > morning.Altitude);
            Assert.Equal(70f, noon.Altitude, 1);
        }

        [Fact]
        public void At_Dusk_SunIsInTheWest()
        {
            var s = DayCycle.At(DayCycle.DuskTick, Day, 70f);
            Assert.Equal(180f, s.Azimuth, 1);
        }

        [Fact]
        public void At_Midnight_IsMoon()
        {
            var s = DayCycle.At((DayCycle.DuskTick + Day) / 2, Day, 70f);
            Assert.True(s.IsMoon);
            Assert.True(s.B > s.R);             // 冷蓝
            Assert.True(s.Energy < 0.4f);
        }

        [Fact]
        public void At_WrapsWithoutJump()
        {
            var last = DayCycle.At(Day - 1, Day, 70f);
            var first = DayCycle.At(0, Day, 70f);
            Assert.True(System.Math.Abs(last.Altitude - first.Altitude) < 1f);
        }

        [Fact]
        public void At_Horizon_EnergyFadesToZero()
        {
            // 日/月切换点两侧能量都必须接近 0,否则一个 tick 内会亮 4 倍并变色。
            var before = DayCycle.At(DayCycle.DuskTick - 1, Day, 70f);
            var after = DayCycle.At(DayCycle.DuskTick + 1, Day, 70f);
            Assert.True(before.Energy < 0.02f);
            Assert.True(after.Energy < 0.02f);
        }
    }
}
