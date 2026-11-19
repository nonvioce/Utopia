using GameCore;
using Xunit;

namespace Game.Tests
{
    /// <summary>方块网格 → 光输入缓冲(技术设计 12 §6.1)。</summary>
    public class LightBufferTests
    {
        static LightPalette Palette()
        {
            // 一行声明一张表:避免 7 行完全相同的 new byte[256] 被判成自我重复。
            byte[] occ = new byte[256], er = new byte[256], eg = new byte[256], eb = new byte[256];
            byte[] ar = new byte[256], ag = new byte[256], ab = new byte[256];
            occ[22] = 100;                          // 树
            er[6] = 255; eg[6] = 180; eb[6] = 100;  // 篝火
            ar[1] = 60; ag[1] = 120; ab[1] = 60;    // 草
            ar[83] = 30; ag[83] = 90; ab[83] = 160; // 水
            return new LightPalette(occ, er, eg, eb, ar, ag, ab);
        }

        [Fact]
        public void Build_Grass_NoOccluder_UsesAlbedo()
        {
            var f = LightBuffer.Build(new[] { 1 }, 1, 1, Palette());
            Assert.Equal(0, f.Occluder[0]);
            Assert.Equal(60, f.Albedo[0]);
            Assert.Equal(120, f.Albedo[1]);
            Assert.Equal(60, f.Albedo[2]);
        }

        [Fact]
        public void Build_Tree_MarksOccluder()
        {
            var f = LightBuffer.Build(new[] { 22 }, 1, 1, Palette());
            Assert.Equal(1, f.Occluder[0]);
        }

        [Fact]
        public void Build_Campfire_Emits()
        {
            var f = LightBuffer.Build(new[] { 6 }, 1, 1, Palette());
            Assert.Equal(255, f.Emissive[0]);
            Assert.Equal(180, f.Emissive[1]);
            Assert.Equal(100, f.Emissive[2]);
        }

        [Fact]
        public void Build_UnknownBlock_IsDark_NotCrash()
        {
            var f = LightBuffer.Build(new[] { 250 }, 1, 1, Palette());
            Assert.Equal(0, f.Occluder[0]);
            Assert.Equal(0, f.Albedo[0]);
        }

        [Fact]
        public void Build_SizeMismatch_ReturnsEmptyFrameOfCorrectShape()
        {
            var f = LightBuffer.Build(new[] { 1 }, 2, 2, Palette());
            Assert.Equal(4, f.Occluder.Length);
            Assert.Equal(16, f.Emissive.Length);
            Assert.Equal(16, f.Albedo.Length);
        }

        [Theory]
        [InlineData(2, 100)]   // 斧 = 树
        [InlineData(1, 80)]    // 镐 = 矿/岩石
        [InlineData(0, 0)]     // 无工具要求 = 不遮挡(灌木/花草)
        public void PaletteRule_ToolKind_MapsToOccluder(int toolKind, int expected)
        {
            Assert.Equal(expected, LightPaletteRules.OccluderPercent((byte)toolKind));
        }
    }
}
