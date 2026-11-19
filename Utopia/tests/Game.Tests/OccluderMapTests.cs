using GameCore;
using Xunit;

namespace Game.Tests
{
    /// <summary>遮挡体矩形合并(技术设计 12 §5.1)。</summary>
    public class OccluderMapTests
    {
        static int[] Grid(int size, params (int x, int y, int id)[] cells)
        {
            var b = new int[size * size];
            foreach (var c in cells) b[c.y * size + c.x] = c.id;
            return b;
        }

        static int[] Heights(params (int id, int pct)[] entries)
        {
            var h = new int[256];
            foreach (var e in entries) h[e.id] = e.pct;
            return h;
        }

        [Fact]
        public void Build_Empty_ReturnsNothing()
        {
            var blocks = new int[16];
            Assert.Empty(OccluderMap.Build(blocks, 4, Heights((1, 100)), 8));
        }

        [Fact]
        public void Build_SingleBlock_ReturnsOneRect()
        {
            var blocks = Grid(4, (1, 2, 10));
            var r = OccluderMap.Build(blocks, 4, Heights((10, 100)), 8);
            Assert.Single(r);
            Assert.Equal((1, 2, 1, 1), r[0]);
        }

        [Fact]
        public void Build_TwoAdjacentBlocks_MergeIntoOneRect()
        {
            var blocks = Grid(4, (1, 2, 10), (2, 2, 10));
            var r = OccluderMap.Build(blocks, 4, Heights((10, 100)), 8);
            Assert.Single(r);
            Assert.Equal((1, 2, 2, 1), r[0]);
        }

        [Fact]
        public void Build_BlocksWithoutHeight_NeverOcclude()
        {
            // 草(1)与水(83)在高度表里是 0
            var blocks = Grid(4, (1, 2, 1), (2, 2, 83));
            Assert.Empty(OccluderMap.Build(blocks, 4, Heights((10, 100)), 8));
        }

        [Fact]
        public void Build_ManyBlocks_RespectsMaxRects()
        {
            var cells = new (int, int, int)[16];
            for (int i = 0; i < 16; i++) cells[i] = (i % 4, i / 4, 10);
            var blocks = Grid(4, cells);
            var r = OccluderMap.Build(blocks, 4, Heights((10, 100)), 2);
            Assert.True(r.Length <= 2);
            Assert.All(r, rect => Assert.Equal(4, rect.w)); // 整行合并
        }
    }
}
