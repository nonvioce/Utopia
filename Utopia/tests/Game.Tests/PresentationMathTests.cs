using GameCore;
using Xunit;

namespace Game.Tests
{
    /// <summary>帧率解耦、插值、输入方向映射(07 §7.2/§7.3)纯函数测试。</summary>
    public class PresentationMathTests
    {
        [Fact]
        public void ConsumeSimTicks_60Fps_ProducesTwoTicksPerFrame()
        {
            float acc = 0f;
            int total = 0;
            for (int i = 0; i < 60; i++)
                total += PresentationMath.ConsumeSimTicks(ref acc, 1f / 60f, 1f / 30f, 5, out _);
            Assert.Equal(30, total);
        }

        [Fact]
        public void ConsumeSimTicks_CatchUpCapped_AndOverflowClearsAccumulator()
        {
            float acc = 0f;
            int ticks = PresentationMath.ConsumeSimTicks(ref acc, 1.0f, 1f / 30f, 5, out bool overflow);
            Assert.Equal(5, ticks);
            Assert.True(overflow);
            Assert.Equal(0f, acc);
        }

        [Fact]
        public void ConsumeSimTicks_OneSecondWithoutOverflow_RunsThirtyTicks()
        {
            float acc = 0f;
            int total = 0;
            for (int i = 0; i < 30; i++)
                total += PresentationMath.ConsumeSimTicks(ref acc, 1f / 30f, 1f / 30f, 5, out _);
            Assert.Equal(30, total);
        }

        [Theory]
        [InlineData(0, -1, 0)]
        [InlineData(1, -1, 1)]
        [InlineData(1, 0, 2)]
        [InlineData(1, 1, 3)]
        [InlineData(0, 1, 4)]
        [InlineData(-1, 1, 5)]
        [InlineData(-1, 0, 6)]
        [InlineData(-1, -1, 7)]
        [InlineData(0, 0, -1)]
        public void Dir8FromVector_CoversAllDirections(int dx, int dy, int expected)
        {
            Assert.Equal(expected, PresentationMath.Dir8FromVector(dx, dy));
        }

        [Theory]
        [InlineData(0, Facing4.Up)]
        [InlineData(2, Facing4.Right)]
        [InlineData(4, Facing4.Down)]
        [InlineData(6, Facing4.Left)]
        public void FacingFromDir8_MapsCardinalDirections(int dir8, Facing4 expected)
        {
            Assert.Equal(expected, PresentationMath.FacingFromDir8(dir8).Facing);
        }

        [Fact]
        public void Facing_LeftMirrorsSideSprite()
        {
            Assert.True(PresentationMath.FacingFlipH(Facing4.Left));
            Assert.False(PresentationMath.FacingFlipH(Facing4.Right));
            Assert.Equal(2, PresentationMath.FacingRowGroup(Facing4.Left));
            Assert.Equal(2, PresentationMath.FacingRowGroup(Facing4.Right));
        }

        [Theory]
        [InlineData(-17.0f, -2)]
        [InlineData(-1.0f, -1)]
        [InlineData(0.0f, 0)]
        [InlineData(15.9f, 0)]
        [InlineData(16.0f, 1)]
        [InlineData(31.99f, 1)]
        public void PixelToCell_HandlesNegativeAndBoundaries(float px, int expected)
        {
            Assert.Equal(expected, PresentationMath.PixelToCell(px));
        }

        [Fact]
        public void InterpolateEntity_LerpsCellCenters()
        {
            var (x0, y0) = PresentationMath.InterpolateEntity(0, 0, 1, 1, 0f);
            Assert.Equal(8f, x0);
            Assert.Equal(8f, y0);
            var (x1, y1) = PresentationMath.InterpolateEntity(0, 0, 1, 1, 1f);
            Assert.Equal(24f, x1);
            Assert.Equal(24f, y1);
            var (xm, ym) = PresentationMath.InterpolateEntity(0, 0, 1, 1, 0.5f);
            Assert.Equal(16f, xm);
            Assert.Equal(16f, ym);
        }

        [Fact]
        public void InterpolationAlpha_Clamps()
        {
            Assert.Equal(0f, PresentationMath.InterpolationAlpha(-1f, 1f / 30f));
            Assert.Equal(1f, PresentationMath.InterpolationAlpha(1f, 1f / 30f));
            Assert.Equal(0.5f, PresentationMath.InterpolationAlpha(1f / 60f, 1f / 30f), 5);
        }
    }
}
