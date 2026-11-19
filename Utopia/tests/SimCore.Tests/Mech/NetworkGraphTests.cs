using System;
using SimCore.Infra;
using SimCore.Mech;
using Xunit;

namespace SimCore.Tests.Mech
{
    /// <summary>NetworkGraph(03 §3.16):连通分量、管道流推进、能源匹配。</summary>
    public class NetworkGraphTests
    {
        private static GraphNode Node(int id, int produce = 0, int consume = 0)
            => new GraphNode(id, 0, Fp32.FromInt(produce), Fp32.FromInt(consume));

        [Fact]
        public void RebuildComponents_UnionFindAndIsolation()
        {
            var nodes = new[] { Node(0), Node(1), Node(2), Node(3), Node(4) };
            var edges = new[]
            {
                new GraphEdge(0, 1, 1),
                new GraphEdge(1, 2, 1),
                new GraphEdge(3, 4, 1),
                new GraphEdge(2, 3, 1), // 全部连成一个分量
            };
            var graph = new GraphSnapshot(nodes, edges, 1);
            var changes = new ChangeSet(Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>());
            Span<int> comp = stackalloc int[5];
            Assert.Equal(1, NetworkGraph.RebuildComponents(in graph, in changes, comp));
            for (int i = 0; i < 5; i++) Assert.Equal(0, comp[i]);

            // 移除 2-3 边 → 两个分量
            var split = new GraphSnapshot(nodes, edges[..3], 2);
            int n = NetworkGraph.RebuildComponents(in split, in changes, comp);
            Assert.Equal(2, n);
            Assert.Equal(comp[0], comp[1]);
            Assert.Equal(comp[1], comp[2]);
            Assert.Equal(comp[3], comp[4]);
            Assert.NotEqual(comp[2], comp[3]);

            // 空图 / 越界边
            var empty = new GraphSnapshot(Array.Empty<GraphNode>(), Array.Empty<GraphEdge>(), 0);
            Assert.Equal(0, NetworkGraph.RebuildComponents(in empty, in changes, Span<int>.Empty));

            var bad = new GraphSnapshot(nodes, new[] { new GraphEdge(-1, 9, 1) }, 3);
            Assert.Equal(5, NetworkGraph.RebuildComponents(in bad, in changes, comp));
        }

        [Fact]
        public void AdvanceFlow_PushesUntilStable_AndCapsIterations()
        {
            var nodes = new[] { Node(0), Node(1), Node(2) };
            var edges = new[] { new GraphEdge(0, 1, 5), new GraphEdge(1, 2, 10) };
            var graph = new GraphSnapshot(nodes, edges, 1);

            int[] inFlow = { 4, 0, 0 };
            int[] outFlow = new int[3];
            int iterations = NetworkGraph.AdvanceFlow(in graph, inFlow, outFlow, 8);
            Assert.InRange(iterations, 1, 8);
            Assert.Equal(0, outFlow[0]);
            Assert.Equal(0, outFlow[1]);
            Assert.True(outFlow[2] > 0, "源存量应沿管道推进到末端");

            int[] out2 = new int[3];
            Assert.Equal(0, NetworkGraph.AdvanceFlow(in graph, inFlow, out2, 0));
            var empty = new GraphSnapshot(Array.Empty<GraphNode>(), Array.Empty<GraphEdge>(), 0);
            Assert.Equal(0, NetworkGraph.AdvanceFlow(in empty, ReadOnlySpan<int>.Empty, Span<int>.Empty, 4));
        }

        [Fact]
        public void MatchEnergy_GreedyByIndex_AndBufferBound()
        {
            var nodes = new[]
            {
                Node(0, produce: 10),
                Node(1, consume: 5),
                Node(2, consume: 5),
                Node(3, produce: 2),
            };
            var graph = new GraphSnapshot(nodes, Array.Empty<GraphEdge>(), 1);
            var state = new EnergyState(new[] { 10, 5, 5, 2 });
            Span<MatchPair> matches = stackalloc MatchPair[8];
            int n = NetworkGraph.MatchEnergy(in graph, in state, matches);
            Assert.Equal(2, n);
            Assert.Equal(0, matches[0].Producer);
            Assert.Equal(1, matches[0].Consumer);
            Assert.Equal(5, matches[0].Amount.ToIntRounded());
            Assert.Equal(2, matches[1].Consumer);

            Span<MatchPair> tiny = stackalloc MatchPair[1];
            Assert.Equal(1, NetworkGraph.MatchEnergy(in graph, in state, tiny));

            // 单消费者由多个生产者供能、输出缓冲只有 1 格:必须截断而不是越界写。
            var multiProducer = new GraphSnapshot(new[]
            {
                Node(0, produce: 5),
                Node(1, produce: 5),
                Node(2, consume: 10),
            }, Array.Empty<GraphEdge>(), 1);
            var multiState = new EnergyState(new[] { 5, 5, 10 });
            Span<MatchPair> oneSlot = stackalloc MatchPair[1];
            Assert.Equal(1, NetworkGraph.MatchEnergy(in multiProducer, in multiState, oneSlot));

            // 同一生产者的盈余只能被消费一次:10 供给两个各需 8 的消费者 → 8 + 2。
            var shared = new GraphSnapshot(new[]
            {
                Node(0, produce: 10),
                Node(1, consume: 8),
                Node(2, consume: 8),
            }, Array.Empty<GraphEdge>(), 1);
            var sharedState = new EnergyState(new[] { 10, 8, 8 });
            Span<MatchPair> sharedOut = stackalloc MatchPair[4];
            Assert.Equal(2, NetworkGraph.MatchEnergy(in shared, in sharedState, sharedOut));
            Assert.Equal(8, sharedOut[0].Amount.ToIntRounded());
            Assert.Equal(2, sharedOut[1].Amount.ToIntRounded());

            // 无消费者 / 无生产者
            var noConsumers = new GraphSnapshot(new[] { Node(0, produce: 10) }, Array.Empty<GraphEdge>(), 1);
            Assert.Equal(0, NetworkGraph.MatchEnergy(in noConsumers, new EnergyState(new[] { 10 }), matches));
            var noProducers = new GraphSnapshot(new[] { Node(0, consume: 10) }, Array.Empty<GraphEdge>(), 1);
            Assert.Equal(0, NetworkGraph.MatchEnergy(in noProducers, new EnergyState(new[] { 10 }), matches));
        }
    }
}
