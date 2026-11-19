using System;
using System.Collections.Generic;
using System.Linq;
using SimCore.Infra;
using SimCore.Mech;
using Xunit;

namespace SimCore.Tests.Mech
{
    /// <summary>GridMath 测试(03 §3.2 测试要点:固定序洪泛、负坐标区块、LOS 对角墙缝)。</summary>
    public class GridMathTests
    {
        private sealed class TestView : IGridBlockView
        {
            private readonly int _min, _max; // [min, max] 方界
            private readonly HashSet<Cell> _blocked;
            public TestView(int min, int max, params Cell[] blocked)
            {
                _min = min;
                _max = max;
                _blocked = new HashSet<Cell>(blocked);
            }
            public bool IsBlocked(Cell c) => _blocked.Contains(c);
            public bool InBounds(Cell c) => c.X >= _min && c.X <= _max && c.Y >= _min && c.Y <= _max;
        }

        [Fact]
        public void 邻域_固定方向序()
        {
            Span<Cell> n8 = stackalloc Cell[8];
            int count = GridMath.Neighbors8(new Cell(0, 0), n8);
            Assert.Equal(8, count);
            // 序 = N,NE,E,SE,S,SW,W,NW(与 CompPosition.Facing 0-7 对齐)
            Assert.Equal(new Cell(0, -1), n8[0]);
            Assert.Equal(new Cell(1, -1), n8[1]);
            Assert.Equal(new Cell(1, 0), n8[2]);
            Assert.Equal(new Cell(1, 1), n8[3]);
            Assert.Equal(new Cell(0, 1), n8[4]);
            Assert.Equal(new Cell(-1, 1), n8[5]);
            Assert.Equal(new Cell(-1, 0), n8[6]);
            Assert.Equal(new Cell(-1, -1), n8[7]);

            Span<Cell> n4 = stackalloc Cell[4];
            count = GridMath.Neighbors4(new Cell(0, 0), n4);
            Assert.Equal(4, count);
            Assert.Equal(new Cell(0, -1), n4[0]); // N
            Assert.Equal(new Cell(1, 0), n4[1]);  // E
            Assert.Equal(new Cell(0, 1), n4[2]);  // S
            Assert.Equal(new Cell(-1, 0), n4[3]); // W
        }

        [Fact]
        public void 距离函数()
        {
            Assert.Equal(3, GridMath.Chebyshev(new Cell(0, 0), new Cell(3, -3)));
            Assert.Equal(6, GridMath.Manhattan(new Cell(0, 0), new Cell(3, -3)));
            Assert.Equal(0, GridMath.Chebyshev(new Cell(5, 5), new Cell(5, 5)));
        }

        [Fact]
        public void 洪泛_5x5前9格与手算固定序一致()
        {
            // 03 §3.2:5×5 无障碍从 (2,2) 洪泛前 9 格与手算固定序一致
            var view = new TestView(0, 4);
            List<Cell> cells = GridMath.FloodFill(new Cell(2, 2), view, 9).ToList();
            Assert.Equal(9, cells.Count);
            Assert.Equal(new Cell(2, 2), cells[0]);
            Assert.Equal(new Cell(2, 1), cells[1]); // N
            Assert.Equal(new Cell(3, 2), cells[2]); // E
            Assert.Equal(new Cell(2, 3), cells[3]); // S
            Assert.Equal(new Cell(1, 2), cells[4]); // W
            Assert.Equal(new Cell(2, 0), cells[5]);
            Assert.Equal(new Cell(3, 1), cells[6]);
            Assert.Equal(new Cell(1, 1), cells[7]);
            Assert.Equal(new Cell(4, 2), cells[8]);
        }

        [Fact]
        public void 洪泛_阻挡不穿越()
        {
            // 横贯整宽的墙:y=1 全行阻挡,起点 (0,0) 只能到达 y=0 行
            var view = new TestView(0, 3, new Cell(0, 1), new Cell(1, 1), new Cell(2, 1), new Cell(3, 1));
            List<Cell> cells = GridMath.FloodFill(new Cell(0, 0), view, 100).ToList();
            Assert.Contains(new Cell(0, 0), cells);
            Assert.DoesNotContain(new Cell(0, 2), cells); // 墙下不可达
            Assert.Equal(4, cells.Count); // (0,0)(1,0)(2,0)(3,0)
        }

        [Fact]
        public void 洪泛_最大格数上界_不抛栈溢出()
        {
            // CA2014 回归:邻域缓冲已从循环内移到循环外,循环上界 = 调用方给定的 maxCells。
            // 这里让 64×64 无障碍地图跑满 1024 次迭代,验证上界处不抛 StackOverflowException 且不丢格。
            var view = new TestView(0, 63);
            List<Cell> cells = GridMath.FloodFill(new Cell(32, 32), view, 1024).ToList();
            Assert.Equal(1024, cells.Count);
            Assert.Equal(1024, cells.Distinct().Count());
        }

        [Fact]
        public void 区块换算_负坐标()
        {
            // 03 §3.2:(-1,-1) → ToChunk = (-1,-1)、ChunkOrigin = (-32,-32)
            Assert.Equal(new ChunkPos(-1, -1), GridMath.ToChunk(new Cell(-1, -1)));
            Assert.Equal(new Cell(-32, -32), GridMath.ChunkOrigin(new ChunkPos(-1, -1)));
            Assert.Equal(new ChunkPos(0, 0), GridMath.ToChunk(new Cell(31, 31)));
            Assert.Equal(new ChunkPos(1, 0), GridMath.ToChunk(new Cell(32, 0)));
            Assert.Equal(new ChunkPos(-1, 0), GridMath.ToChunk(new Cell(-32, 31)));
        }

        [Fact]
        public void 视线_对角线墙缝()
        {
            // 经典 Bresenham:斜线 (0,0)→(2,2) 一步走到对角格 (1,1)——只检查对角格本身
            var blocked = new TestView(-10, 10, new Cell(1, 1));
            Assert.False(GridMath.LineOfSight(new Cell(0, 0), new Cell(2, 2), blocked, 10));

            // 对角墙缝:两侧 (1,0)/(0,1) 被挡不拦斜线(对角步进不经过轴邻格)
            var gap = new TestView(-10, 10, new Cell(1, 0), new Cell(0, 1));
            Assert.True(GridMath.LineOfSight(new Cell(0, 0), new Cell(2, 2), gap, 10));
        }

        [Fact]
        public void 视线_终点不参与遮挡()
        {
            // 终点格被实体占据不影响视线(03 §3.2)
            var view = new TestView(-10, 10, new Cell(3, 0));
            Assert.True(GridMath.LineOfSight(new Cell(0, 0), new Cell(3, 0), view, 10));
        }

        [Fact]
        public void 直线路径_含两端()
        {
            Span<Cell> waypoints = stackalloc Cell[8];
            int n = GridMath.BresenhamLine(new Cell(0, 0), new Cell(3, 0), waypoints);
            Assert.Equal(4, n);
            Assert.Equal(new Cell(0, 0), waypoints[0]);
            Assert.Equal(new Cell(3, 0), waypoints[n - 1]);
        }
    }
}
