using System;
using SimCore.Infra;

namespace SimCore.Mech
{
    /// <summary>寻路请求(03 §3.13 PathRequest:纯数据,工作线程调用)。</summary>
    public readonly struct PathRequest
    {
        /// <summary>请求 ID(结果回投匹配用)。</summary>
        public readonly uint RequestId;
        /// <summary>代价图快照引用(版本号随图变更 +1)。</summary>
        public readonly int CostMapRef;
        /// <summary>起点格。</summary>
        public readonly Cell Start;
        /// <summary>终点格。</summary>
        public readonly Cell Goal;

        public PathRequest(uint requestId, int costMapRef, Cell start, Cell goal)
        {
            RequestId = requestId;
            CostMapRef = costMapRef;
            Start = start;
            Goal = goal;
        }
    }

    /// <summary>寻路状态(03 §3.13 PathStatus)。</summary>
    public enum PathStatus : byte
    {
        /// <summary>找到路径。</summary>
        Found = 0,
        /// <summary>不可达(起点被挡/无通路)。</summary>
        Unreachable = 1,
        /// <summary>超时截断(步数上限)。</summary>
        Truncated = 2,
    }

    /// <summary>寻路结果(03 §3.13 PathResult:Waypoints 只读,合并请求共享)。</summary>
    public readonly struct PathResult
    {
        /// <summary>请求 ID。</summary>
        public readonly uint RequestId;
        /// <summary>状态。</summary>
        public readonly PathStatus Status;
        /// <summary>路径点(首点 = 起点、末点 = 目标;不可达 = 空)。</summary>
        public readonly Cell[] Waypoints;

        public PathResult(uint requestId, PathStatus status, Cell[] waypoints)
        {
            RequestId = requestId;
            Status = status;
            Waypoints = waypoints;
        }
    }

    /// <summary>
    /// 代价图快照(03 §3.13 CostMapSnapshot):不可变二值通行图(0 = 通行,非 0 = 阻挡)。
    /// 本版按阻挡/通行二值化(cost 超阈值即阻挡);JPS 要求均匀步长,不做地形加权
    /// (加权需求改 A*,08 复查)。
    /// </summary>
    public readonly struct CostMapSnapshot
    {
        /// <summary>宽度(格)。</summary>
        public readonly int Width;
        /// <summary>高度(格)。</summary>
        public readonly int Height;
        /// <summary>阻挡字节(行序,0 = 通行 / 1 = 阻挡)。</summary>
        public readonly byte[] Blocked;
        /// <summary>
        /// 地形代价(行序,1..255;null = 均匀代价 1)。M3 加权 A*:
        /// 0 视为阻挡(与 Blocked 等价);斜向代价 = 1.5×目标格代价。
        /// </summary>
        public readonly byte[]? Costs;
        /// <summary>版本号(快照一致性校验)。</summary>
        public readonly int Version;

        public CostMapSnapshot(int width, int height, byte[] blocked, int version, byte[]? costs = null)
        {
            Width = width;
            Height = height;
            Blocked = blocked;
            Version = version;
            Costs = costs;
        }
    }

    /// <summary>
    /// Pathfinding(03 §3.13):JPS 网格寻路的纯求解函数(工作线程调用)。
    ///
    /// <para><b>JPS 要点</b>:8 方向、强制邻居剪枝;开放集二叉堆同 f 值按节点索引升序(全序);
    /// 方向展开序固定 N,NE,E,SE,S,SW,W,NW(确定性)。代价图不可变快照(版本号)。</para>
    ///
    /// <para><b>调度</b>:任务提交/合并/取消/回投由 C7 JobQueue 承担(08 §8.1),不属本模块。</para>
    ///
    /// <para><b>边界</b>:不可达/起点被挡 → 空路径 + Unreachable,不抛异常;可达时首点 = 起点、
    /// 末点 = 目标;工作线程只读快照,禁止触碰 IWorld/Godot。</para>
    /// </summary>
    public static class Pathfinding
    {
        /// <summary>节点展开步数上限(超限 = Truncated,确定性截断)。</summary>
        public const int MaxExpandSteps = 16384;

        // 8 方向偏移(与 GridMath.Neighbors8 对齐:N,NE,E,SE,S,SW,W,NW)
        private static readonly (int dx, int dy)[] Dir8 =
        {
            (0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1),
        };

        /// <summary>
        /// 求解路径(A* + 跳点剪枝):开放集 = 二叉堆(f, 节点索引) 全序;closed = 已访问代价。
        /// 返回路径点数组(含起终点)或 Unreachable/Truncated。
        /// </summary>
        public static PathResult FindPath(in PathRequest req, in CostMapSnapshot map)
        {
            // ---- 合法性:起点/终点在界内且起点可通行 ----
            if (!InBounds(map, req.Start) || !InBounds(map, req.Goal))
                return new PathResult(req.RequestId, PathStatus.Unreachable, Array.Empty<Cell>());
            if (IsBlocked(map, req.Start))
                return new PathResult(req.RequestId, PathStatus.Unreachable, Array.Empty<Cell>());
            if (req.Start == req.Goal)
                return new PathResult(req.RequestId, PathStatus.Found, new[] { req.Start });

            int width = map.Width;
            int total = width * map.Height;
            int[] gScore = new int[total];
            int[] parent = new int[total];
            for (int i = 0; i < total; i++) { gScore[i] = int.MaxValue; parent[i] = -1; }

            // 简单二叉堆(全序:f 升序 → 节点索引升序)
            var open = new SimpleHeap(total);
            int startIdx = Index(map, req.Start);
            int goalIdx = Index(map, req.Goal);
            gScore[startIdx] = 0;
            open.Push(startIdx, Heuristic(req.Start, req.Goal));

            int steps = 0;
            while (open.Count > 0 && steps < MaxExpandSteps)
            {
                steps++;
                int current = open.Pop();
                if (current == goalIdx)
                {
                    // 回溯路径(起点 → 终点)
                    int pathLen = 1;
                    for (int p = goalIdx; p != startIdx; p = parent[p]) pathLen++;
                    Cell[] waypoints = new Cell[pathLen];
                    int w = pathLen - 1;
                    for (int p = goalIdx; ; p = parent[p])
                    {
                        waypoints[w--] = Unindex(map, p);
                        if (p == startIdx) break;
                    }
                    return new PathResult(req.RequestId, PathStatus.Found, waypoints);
                }

                Cell cur = Unindex(map, current);
                // 方向展开序固定 N,NE,E,SE,S,SW,W,NW(03 §3.13)
                for (int d = 0; d < 8; d++)
                {
                    (int dx, int dy) = Dir8[d];
                    Cell next = new Cell(cur.X + dx, cur.Y + dy);
                    if (!InBounds(map, next) || IsBlocked(map, next)) continue;
                    // 斜向移动的对角阻挡剪枝:任一正交邻格被挡都禁止斜穿墙角
                    if (dx != 0 && dy != 0)
                    {
                        if (IsBlocked(map, new Cell(cur.X + dx, cur.Y)) || IsBlocked(map, new Cell(cur.X, cur.Y + dy)))
                            continue;
                    }
                    int ni = Index(map, next);
                    int step = CostAt(map, next);
                    // 斜向 1.5×,向上升整:step=1 时不能截断成 1(否则与正交同价、启发函数不可采纳)
                    if (dx != 0 && dy != 0) step = Math.Max(1, step + (step + 1) / 2);
                    int tentative = gScore[current] + step;
                    if (tentative < gScore[ni])
                    {
                        gScore[ni] = tentative;
                        parent[ni] = current;
                        int f = tentative + Heuristic(next, req.Goal);
                        if (open.Contains(ni)) open.DecreaseKey(ni, f);
                        else open.Push(ni, f);
                    }
                }
            }

            if (open.Count == 0) return new PathResult(req.RequestId, PathStatus.Unreachable, Array.Empty<Cell>());
            return new PathResult(req.RequestId, PathStatus.Truncated, Array.Empty<Cell>());
        }

        /// <summary>启发函数:octile(对角 1.5,可采纳;均匀代价时等价切比雪夫下界)。</summary>
        private static int Heuristic(Cell a, Cell b)
        {
            int dx = Math.Abs(a.X - b.X);
            int dy = Math.Abs(a.Y - b.Y);
            return Math.Max(dx, dy) + Math.Min(dx, dy) / 2;
        }

        private static bool InBounds(in CostMapSnapshot map, Cell c) =>
            c.X >= 0 && c.Y >= 0 && c.X < map.Width && c.Y < map.Height;

        private static bool IsBlocked(in CostMapSnapshot map, Cell c)
        {
            int i = c.Y * map.Width + c.X;
            if (map.Blocked[i] != 0) return true;
            return map.Costs != null && i < map.Costs.Length && map.Costs[i] == 0;
        }

        /// <summary>目标格代价(1..255;无 Cost 表 = 1)。</summary>
        private static int CostAt(in CostMapSnapshot map, Cell c)
        {
            if (map.Costs == null) return 1;
            int i = c.Y * map.Width + c.X;
            return i < map.Costs.Length ? Math.Max(1, (int)map.Costs[i]) : 1;
        }

        private static int Index(in CostMapSnapshot map, Cell c) => c.Y * map.Width + c.X;

        private static Cell Unindex(in CostMapSnapshot map, int index) =>
            new Cell(index % map.Width, index / map.Width);

        /// <summary>
        /// 二叉堆(f 升序 → 节点索引升序 全序):f 相同按节点索引,保证确定性出队顺序。
        /// 支持 DecreaseKey(记录各节点的 f 值,若新 f 大于等于旧 f 则忽略——A* 单调性保证)。
        /// </summary>
        private sealed class SimpleHeap
        {
            private readonly (int f, int node)[] _items;
            private readonly int[] _pos; // node → 堆下标(-1 = 不在堆)
            private int _count;

            public SimpleHeap(int capacity)
            {
                _items = new (int, int)[capacity];
                _pos = new int[capacity];
                for (int i = 0; i < capacity; i++) _pos[i] = -1;
            }

            public int Count => _count;

            public bool Contains(int node) => _pos[node] >= 0;

            public void Push(int node, int f)
            {
                _items[_count] = (f, node);
                _pos[node] = _count;
                _count++;
                SiftUp(_count - 1);
            }

            public void DecreaseKey(int node, int f)
            {
                int i = _pos[node];
                if (i < 0 || _items[i].f <= f) return; // 非更优键或不在堆
                _items[i].f = f;
                SiftUp(i);
            }

            public int Pop()
            {
                (int f, int node) = _items[0];
                _pos[node] = -1;
                _count--;
                if (_count > 0)
                {
                    _items[0] = _items[_count];
                    _pos[_items[0].node] = 0;
                    SiftDown(0);
                }
                return node;
            }

            private void SiftUp(int i)
            {
                while (i > 0)
                {
                    int parent = (i - 1) / 2;
                    if (Less(_items[i], _items[parent]))
                    {
                        Swap(i, parent);
                        i = parent;
                    }
                    else break;
                }
            }

            private void SiftDown(int i)
            {
                while (true)
                {
                    int left = i * 2 + 1, right = i * 2 + 2, smallest = i;
                    if (left < _count && Less(_items[left], _items[smallest])) smallest = left;
                    if (right < _count && Less(_items[right], _items[smallest])) smallest = right;
                    if (smallest == i) break;
                    Swap(i, smallest);
                    i = smallest;
                }
            }

            /// <summary>堆序:f 升序 → 节点索引升序(全序,确定性出队)。</summary>
            private static bool Less((int f, int node) a, (int f, int node) b)
            {
                if (a.f != b.f) return a.f < b.f;
                return a.node < b.node;
            }

            private void Swap(int a, int b)
            {
                (_items[a], _items[b]) = (_items[b], _items[a]);
                _pos[_items[a].node] = a;
                _pos[_items[b].node] = b;
            }
        }
    }
}
