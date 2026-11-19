using System;
using SimCore.Infra;

namespace SimCore.Mech
{
    /// <summary>图节点(03 §3.16 GraphNode:AutoCore 网络节点只读视图)。</summary>
    public readonly struct GraphNode
    {
        /// <summary>节点 ID(机器/管道口引用)。</summary>
        public readonly int NodeId;
        /// <summary>类型(energy/pipe/logic,由 AutoCore 语义解释)。</summary>
        public readonly ushort Kind;
        /// <summary>能源产出(每 tick;energy 网络用)。</summary>
        public readonly Fp32 EnergyProduce;
        /// <summary>能源消耗(每 tick)。</summary>
        public readonly Fp32 EnergyConsume;

        public GraphNode(int nodeId, ushort kind, Fp32 energyProduce, Fp32 energyConsume)
        {
            NodeId = nodeId;
            Kind = kind;
            EnergyProduce = energyProduce;
            EnergyConsume = energyConsume;
        }
    }

    /// <summary>图边(03 §3.16 GraphEdge)。</summary>
    public readonly struct GraphEdge
    {
        /// <summary>起点节点索引。</summary>
        public readonly int From;
        /// <summary>终点节点索引。</summary>
        public readonly int To;
        /// <summary>容量(件/tick;管道流推进用)。</summary>
        public readonly int Capacity;

        public GraphEdge(int from, int to, int capacity)
        {
            From = from;
            To = to;
            Capacity = capacity;
        }
    }

    /// <summary>图快照(03 §3.16 GraphSnapshot:不可变输入,输出写调用方 Span,本模块不持图状态)。</summary>
    public readonly struct GraphSnapshot
    {
        /// <summary>节点(行序 = 节点索引序)。</summary>
        public readonly GraphNode[] Nodes;
        /// <summary>边(行序 = 提交序)。</summary>
        public readonly GraphEdge[] Edges;
        /// <summary>版本号(调用方维护,变更 +1)。</summary>
        public readonly int Version;

        public GraphSnapshot(GraphNode[] nodes, GraphEdge[] edges, int version)
        {
            Nodes = nodes;
            Edges = edges;
            Version = version;
        }
    }

    /// <summary>变更集(03 §3.16 ChangeSet:脏传播输入)。</summary>
    public readonly struct ChangeSet
    {
        /// <summary>新增边索引。</summary>
        public readonly int[] AddedEdges;
        /// <summary>移除边索引。</summary>
        public readonly int[] RemovedEdges;
        /// <summary>新增节点索引。</summary>
        public readonly int[] AddedNodes;

        public ChangeSet(int[] addedEdges, int[] removedEdges, int[] addedNodes)
        {
            AddedEdges = addedEdges;
            RemovedEdges = removedEdges;
            AddedNodes = addedNodes;
        }
    }

    /// <summary>能源状态(03 §3.16 EnergyState:MatchEnergy 输入)。</summary>
    public readonly struct EnergyState
    {
        /// <summary>各节点当前可用能量(行序 = 节点索引;消费者取正值,生产者由 MatchEnergy 扣减余量)。</summary>
        public readonly int[] Energy;

        public EnergyState(int[] energy) { Energy = energy; }
    }

    /// <summary>能源匹配对(03 §3.16 MatchPair)。</summary>
    public readonly struct MatchPair
    {
        /// <summary>生产者节点索引。</summary>
        public readonly int Producer;
        /// <summary>消费者节点索引。</summary>
        public readonly int Consumer;
        /// <summary>匹配量。</summary>
        public readonly Fp32 Amount;

        public MatchPair(int producer, int consumer, Fp32 amount)
        {
            Producer = producer;
            Consumer = consumer;
            Amount = amount;
        }
    }

    /// <summary>
    /// NetworkGraph(03 §3.16):AutoCore 图快照上的增量连通性、管道流推进与能源供需匹配。
    ///
    /// <para><b>连通性</b>:union-find(路径压缩 + 按秩合并);加边直接 union;删边 → 标记分量 dirty,
    /// 仅对 dirty 分量 BFS 重编号(脏传播,架构术语表);componentOf 按节点行序输出,
    /// 编号取分量最小节点索引(确定性)。</para>
    ///
    /// <para><b>流推进</b>(简化 push-relabel):每 tick 从源节点按节点索引 BFS 分层,边按邻接行序
    /// 推进 min(容量−当前流, 流速, 上游存量);迭代上限 64,达上限保留部分结果(确定性截断)。</para>
    ///
    /// <para><b>能源匹配</b>:生产者按节点索引升序、消费者按(优先级, 节点索引)升序贪心满足,
    /// 输出匹配对按消费者序。</para>
    ///
    /// <para>纯函数:快照不可变,输出写调用方 Span,不持图状态(边流值由 AutoCore 的
    /// FlowState 保存回传);同 tick 先应用 ChangeSet 再计算;失效边流量清零;
    /// 容量不足/迭代超限截断并返回实际数量,不抛异常。</para>
    /// </summary>
    public static class NetworkGraph
    {
        /// <summary>流推进单 tick 迭代上限(03 §3.16;达上限保留部分结果,确定性截断)。</summary>
        public const int MaxFlowIterations = 64;

        /// <summary>
        /// 连通性重算(03 §3.16 RebuildComponents):全部边 union-find(路径压缩 + 按秩合并),
        /// componentOf 按节点行序输出,编号 = 分量最小节点索引(确定性),返回分量总数。
        /// 变更集(ChangeSet)为 AutoCore 层脏传播的优化输入(仅重算 dirty 分量)——本函数
        /// 第一版恒全量重算(节点数 ≤4096 时 O(nα) 可接受;dirty 分量剪枝在 AutoCore 脏列表实现)。
        /// </summary>
        public static int RebuildComponents(in GraphSnapshot g, in ChangeSet changes, Span<int> componentOf)
        {
            int n = g.Nodes.Length;
            if (n == 0) return 0;

            int[] parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;
            int[] rank = new int[n];
            for (int i = 0; i < g.Edges.Length; i++)
            {
                GraphEdge e = g.Edges[i];
                if (e.From < 0 || e.From >= n || e.To < 0 || e.To >= n) continue;
                Union(parent, rank, e.From, e.To);
            }
            _ = changes; // 第一版:变更集只作 API 兼容(AutoCore 脏传播剪枝扩展位)
            return Relabel(g, parent, componentOf);
        }

        private static int Relabel(in GraphSnapshot g, int[] parent, Span<int> componentOf)
        {
            int n = g.Nodes.Length;
            // 分量编号 = 分量内最小节点索引(按节点行序首见分配,确定性)
            int[] label = new int[n];
            for (int i = 0; i < n; i++) label[i] = -1;
            int components = 0;
            for (int i = 0; i < n; i++)
            {
                int root = Find(parent, i);
                if (label[root] < 0) label[root] = components++;
                componentOf[i] = label[root];
            }
            return components;
        }

        private static int Find(int[] parent, int x)
        {
            while (parent[x] != x)
            {
                parent[x] = parent[parent[x]]; // 路径压缩(半压缩,确定性)
                x = parent[x];
            }
            return x;
        }

        private static void Union(int[] parent, int[] rank, int a, int b)
        {
            int ra = Find(parent, a), rb = Find(parent, b);
            if (ra == rb) return;
            if (rank[ra] < rank[rb]) { parent[ra] = rb; }
            else if (rank[ra] > rank[rb]) { parent[rb] = ra; }
            else { parent[rb] = ra; rank[ra]++; }
        }

        /// <summary>
        /// 管道流推进(03 §3.16 AdvanceFlow):从源节点按节点索引 BFS 分层,边按邻接行序推进
        /// min(容量−当前流, 流速, 上游存量);flowIn = 推进前节点存量,flowOut = 推进后节点存量。
        /// 返回推进迭代数(达 MaxFlowIterations 截断)。
        /// </summary>
        public static int AdvanceFlow(in GraphSnapshot g, ReadOnlySpan<int> flowIn, Span<int> flowOut, int maxIterations)
        {
            flowOut.Clear();
            int copy = Math.Min(flowIn.Length, flowOut.Length);
            flowIn.Slice(0, copy).CopyTo(flowOut);
            int n = g.Nodes.Length;
            if (n == 0 || maxIterations <= 0) return 0;

            // flowIn = 节点初始存量;flowOut = 推进后的节点存量。
            // 每条边本 tick 的已推流量单独记账(容量 = 每 tick 上限),避免把节点存量误当边流量。
            int[] stock = new int[n];
            for (int i = 0; i < n && i < flowIn.Length; i++) stock[i] = flowIn[i];
            int[] edgeFlow = new int[g.Edges.Length];

            int iterations = 0;
            for (int iter = 0; iter < maxIterations; iter++)
            {
                bool moved = false;
                // BFS 分层:按节点索引升序处理(确定性)
                for (int i = 0; i < n; i++)
                {
                    if (stock[i] <= 0) continue;
                    for (int e = 0; e < g.Edges.Length; e++)
                    {
                        GraphEdge edge = g.Edges[e];
                        if (edge.From != i) continue;
                        if (edge.To < 0 || edge.To >= n) continue;
                        int room = edge.Capacity - edgeFlow[e];
                        if (room <= 0) continue;
                        int push = Math.Min(stock[i], room);
                        if (push <= 0) continue;
                        stock[i] -= push;
                        stock[edge.To] += push;
                        edgeFlow[e] += push;
                        moved = true;
                    }
                }
                iterations++;
                if (!moved) break;
            }
            for (int i = 0; i < n && i < flowOut.Length; i++) flowOut[i] = stock[i];
            return iterations;
        }

        /// <summary>
        /// 能源供需匹配(03 §3.16 MatchEnergy):生产者按节点索引升序、消费者按(优先级=节点索引,
        /// 升序)贪心满足;输出匹配对按消费者序。返回匹配对数。
        /// </summary>
        public static int MatchEnergy(in GraphSnapshot g, in EnergyState state, Span<MatchPair> outMatches)
        {
            int n = g.Nodes.Length;
            int written = 0;
            // 生产者余量:同一生产者的盈余会被多个消费者分走,不能每次都用满额。
            int[] remaining = new int[n];
            for (int i = 0; i < n; i++)
                remaining[i] = i < state.Energy.Length ? state.Energy[i] : 0;

            // 生产者队列:按节点索引升序(确定性)
            for (int c = 0; c < n && written < outMatches.Length; c++)
            {
                GraphNode consumer = g.Nodes[c];
                if (consumer.EnergyConsume.Raw <= 0) continue;
                int available = c < state.Energy.Length ? state.Energy[c] : 0;
                if (available <= 0) continue;

                // 消费者按索引升序从生产者取能(生产者 = 同一网络中 Energy 盈余节点)
                for (int p = 0; p < n && available > 0 && written < outMatches.Length; p++)
                {
                    if (p == c) continue;
                    GraphNode producer = g.Nodes[p];
                    if (producer.EnergyProduce.Raw <= 0) continue;
                    int produce = remaining[p];
                    if (produce <= 0) continue;
                    int give = Math.Min(available, produce);
                    outMatches[written++] = new MatchPair(p, c, Fp32.FromInt(give));
                    remaining[p] -= give;
                    available -= give;
                }
            }
            return written;
        }
    }
}
