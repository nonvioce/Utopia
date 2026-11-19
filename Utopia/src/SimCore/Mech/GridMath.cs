using System;
using System.Collections.Generic;
using SimCore.Infra;

namespace SimCore.Mech
{
    /// <summary>
    /// 网格阻挡只读视图(03 §3.2 补充定义):视线/洪泛/寻路共用的地形查询入口,
    /// 由 WorldCore 适配实现(读区块方块表),Mech 不依赖域模块。
    /// </summary>
    public interface IGridBlockView
    {
        /// <summary>格是否阻挡(实心方块/占用物)。</summary>
        bool IsBlocked(Cell c);

        /// <summary>格是否在已加载世界内(越界一律视为阻挡)。</summary>
        bool InBounds(Cell c);
    }

    /// <summary>
    /// GridMath:网格坐标纯函数(03 §3.2)——邻域、距离、视线、区块换算、固定序洪泛。
    ///
    /// <para><b>确定性</b>:方向展开序全部固定(N,NE,E,SE,S,SW,W,NW,与 CompPosition.Facing 0-7
    /// 对齐);除 FloodFill 迭代器外零分配;非法坐标返回 false/空,不抛异常。</para>
    ///
    /// <para><b>注意</b>:视线不保证对称(a→b 可 ≠ b→a,平局先走 x),需要对称的玩法自行双向判定(03 §3.2)。</para>
    /// </summary>
    public static class GridMath
    {
        // ==================== 方向常量 ====================

        /// <summary>8 方向位移(0-7 = N,NE,E,SE,S,SW,W,NW),与 CompPosition.Facing 对齐。</summary>
        private static readonly Cell[] Dir8 =
        {
            new Cell(0, -1), new Cell(1, -1), new Cell(1, 0), new Cell(1, 1),
            new Cell(0, 1), new Cell(-1, 1), new Cell(-1, 0), new Cell(-1, -1),
        };

        /// <summary>取 8 方向之一的单位向量(dir 0-7;越界返回 (0,0))。</summary>
        public static Cell DirVector8(int dir) => (uint)dir < 8 ? Dir8[dir] : default;

        /// <summary>8 方向中与 dir 相反的方向(0↔4, 1↔5, …)。</summary>
        public static int Opposite8(int dir) => (dir + 4) & 7;

        /// <summary>两格差的方向枚举(0-7);同格返回 0(N,约定)。</summary>
        public static int DirBetween8(Cell from, Cell to)
        {
            int dx = Math.Sign(to.X - from.X);
            int dy = Math.Sign(to.Y - from.Y);
            if (dx == 0 && dy == 0) return 0;
            // 按 8 方向表反查
            for (int i = 0; i < 8; i++)
                if (Dir8[i].X == dx && Dir8[i].Y == dy) return i;
            return 0; // 不可达(非轴/对角方向),约定 0
        }

        // ==================== 邻域 ====================

        /// <summary>
        /// 8 邻域,固定序 N,NE,E,SE,S,SW,W,NW 写入调用方 Span,返回写入数(越界项跳过)。
        /// </summary>
        public static int Neighbors8(Cell c, Span<Cell> outNeighbors)
        {
            int n = 0;
            for (int i = 0; i < 8; i++)
            {
                if (n >= outNeighbors.Length) break;
                outNeighbors[n++] = c + Dir8[i];
            }
            return n;
        }

        /// <summary>4 邻域,固定序 N,E,S,W,返回写入数(越界项跳过)。</summary>
        public static int Neighbors4(Cell c, Span<Cell> outNeighbors)
        {
            int n = 0;
            // 序 = 方向枚举 0,2,4,6(N,E,S,W)
            for (int i = 0; i < 8; i += 2)
            {
                if (n >= outNeighbors.Length) break;
                outNeighbors[n++] = c + Dir8[i];
            }
            return n;
        }

        // ==================== 距离 ====================

        /// <summary>切比雪夫距离 max(|dx|, |dy|)(8 向移动的步数)。</summary>
        public static int Chebyshev(Cell a, Cell b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

        /// <summary>曼哈顿距离 |dx| + |dy|。</summary>
        public static int Manhattan(Cell a, Cell b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);

        // ==================== 视线(Bresenham) ====================

        /// <summary>
        /// 视线判定(03 §3.2):经典 Bresenham 整数误差项逐格采样——每步走主辅两轴判定,
        /// 对角线步进时两轴同进(步数 = max(|dx|,|dy|),末点精确到达);起点/终点不参与遮挡
        /// (终点格有实体不影响视线);步数超 maxSteps 视为不通。
        /// 平局时先取 x 条件(e2 &gt; -ady 的边界含平局)。
        /// </summary>
        public static bool LineOfSight(Cell a, Cell b, in IGridBlockView view, int maxSteps)
        {
            int dx = b.X - a.X;
            int dy = b.Y - a.Y;
            int adx = Math.Abs(dx);
            int ady = Math.Abs(dy);
            int steps = Math.Max(adx, ady);
            if (steps > maxSteps) return false;
            if (steps <= 1) return true; // 同格/相邻:无中间格

            int x = a.X, y = a.Y;
            int sx = Math.Sign(dx), sy = Math.Sign(dy);
            int err = adx - ady; // 经典 Bresenham 误差项

            // 逐格采样:前 steps-1 步为中间格(不检查终点 b)
            for (int i = 0; i < steps - 1; i++)
            {
                int e2 = 2 * err;
                if (e2 > -ady) { err -= ady; x += sx; }
                if (e2 < adx) { err += adx; y += sy; }
                var cell = new Cell(x, y);
                if (!view.InBounds(cell) || view.IsBlocked(cell)) return false;
            }
            return true;
        }

        /// <summary>
        /// 直线路径点(M0 补充,WorldCore 移动/投射物用):同视线算法的步进,
        /// 输出 [a, 步进格…, b] 全路径(含两端,末点必为 b),返回写入数(缓冲不足截断)。
        /// </summary>
        public static int BresenhamLine(Cell a, Cell b, Span<Cell> outWaypoints)
        {
            int dx = b.X - a.X;
            int dy = b.Y - a.Y;
            int adx = Math.Abs(dx);
            int ady = Math.Abs(dy);
            int steps = Math.Max(adx, ady);

            int n = 0;
            int x = a.X, y = a.Y;
            if (n >= outWaypoints.Length) return n;
            outWaypoints[n++] = new Cell(x, y); // 起点
            if (steps == 0) return n;

            int sx = Math.Sign(dx), sy = Math.Sign(dy);
            int err = adx - ady;
            for (int i = 0; i < steps; i++)
            {
                int e2 = 2 * err;
                if (e2 > -ady) { err -= ady; x += sx; }
                if (e2 < adx) { err += adx; y += sy; }
                if (n >= outWaypoints.Length) return n; // 截断
                outWaypoints[n++] = new Cell(x, y);
            }
            return n; // 末点必为 b(经典 Bresenham 收敛)
        }

        // ==================== 区块换算 ====================

        /// <summary>格 → 区块坐标(floorDiv,负坐标正确;01 §1.3 / 03 §3.2)。</summary>
        public static ChunkPos ToChunk(Cell c) => c.ToChunk();

        /// <summary>区块 → 原点格坐标(chunk × 32)。</summary>
        public static Cell ChunkOrigin(ChunkPos cp) => cp.Origin();

        // ==================== 固定序洪泛 ====================

        /// <summary>
        /// 从 start 出发的 BFS 洪泛(03 §3.2):出队序 = 入队序 = Neighbors4 固定序;
        /// visited 只做成员判定(从不迭代);maxCells 截断;yield 含起点。
        /// (M0 校准:迭代器不能用 in 参数,接口按引用传递——接口变量本身就是引用,无复制成本。)
        /// </summary>
        public static IEnumerable<Cell> FloodFill(Cell start, IGridBlockView view, int maxCells)
        {
            if (maxCells <= 0) yield break;
            if (!view.InBounds(start) || view.IsBlocked(start)) yield break;

            var visited = new HashSet<Cell> { start };
            var queue = new List<Cell>(Math.Min(maxCells, 256)) { start };
            int head = 0; // 队列头指针(List 头部移除是 O(n),用指针保持 O(1) 出队)

            // CA2014:循环上界 = maxCells(调用方给定,无固定上限),故邻域缓冲移到循环外只分配一次。
            // 这里用 4 元素数组而不是 stackalloc:Span 的生存期不能跨迭代器的 yield,数组可安全复用。
            Cell[] neighbors = new Cell[4];

            while (head < queue.Count && head < maxCells)
            {
                Cell current = queue[head++];
                yield return current;

                int count = Neighbors4(current, neighbors);
                for (int i = 0; i < count; i++)
                {
                    Cell next = neighbors[i];
                    if (visited.Contains(next)) continue;
                    if (!view.InBounds(next) || view.IsBlocked(next)) continue;
                    visited.Add(next);
                    if (queue.Count < maxCells) queue.Add(next); // 有界入队
                }
            }
        }
    }
}
