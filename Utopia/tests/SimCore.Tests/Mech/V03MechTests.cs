using System;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using Xunit;

namespace SimCore.Tests.Mech
{
    /// <summary>
    /// v0.3 机制模块单测(03 §3.9/3.10/3.11/3.6/3.15/3.13/3.16 测试要点):
    /// GrowthCurves/PricingModel/KnowledgeGate/GeneticsEngine/MutationTable/Pathfinding/NetworkGraph。
    /// </summary>
    public class V03MechTests
    {
        // ==================== GrowthCurves(03 §3.9) ====================

        [Fact]
        public void 成长曲线_等级经验表与二分()
        {
            var table = new long[] { 0, 0, 100, 300, 600, 1000 }; // 每级 100/200/300/400 累计
            var p = new GrowthParams(Fp32.Zero, Fp32.Zero, Fp32.Zero, 5, table);

            Assert.Equal(0L, GrowthCurves.ExpForLevel(1, in p));
            Assert.Equal(300L, GrowthCurves.ExpForLevel(3, in p));
            Assert.Equal(1000L, GrowthCurves.ExpForLevel(5, in p));
            Assert.Equal(1000L, GrowthCurves.ExpForLevel(99, in p)); // clamp 表尾

            Assert.Equal(1, GrowthCurves.LevelForExp(99, in p));
            Assert.Equal(2, GrowthCurves.LevelForExp(100, in p));
            Assert.Equal(2, GrowthCurves.LevelForExp(299, in p));
            Assert.Equal(3, GrowthCurves.LevelForExp(300, in p));
            Assert.Equal(5, GrowthCurves.LevelForExp(int.MaxValue, in p)); // clamp 上限
        }

        [Fact]
        public void 成长曲线_熟练度档位()
        {
            Span<int> thresholds = stackalloc int[] { 100, 300 };
            Assert.Equal(0, GrowthCurves.ProficiencyTier(99, thresholds));
            Assert.Equal(1, GrowthCurves.ProficiencyTier(100, thresholds));
            Assert.Equal(1, GrowthCurves.ProficiencyTier(299, thresholds));
            Assert.Equal(2, GrowthCurves.ProficiencyTier(300, thresholds));
            Assert.Equal(0, GrowthCurves.ProficiencyTier(50, ReadOnlySpan<int>.Empty));
        }

        // ==================== PricingModel(03 §3.10) ====================

        [Fact]
        public void 物价_供需公式()
        {
            var p = new PriceParams(Fp32.FromInt(10), Fp32.FromRatio(1, 2), Fp32.FromRatio(1, 2), Fp32.FromInt(2));
            Assert.Equal(Fp32.FromInt(10).Raw, PricingModel.NextPriceTick(in p, 100, 100).Raw); // 供需平衡 = 基准
            Assert.Equal(Fp32.FromInt(20).Raw, PricingModel.NextPriceTick(in p, 0, 100).Raw);   // 零库存 = Max
            var flat = new PriceParams(Fp32.FromInt(10), Fp32.Zero, Fp32.One, Fp32.One);
            Assert.Equal(Fp32.FromInt(10).Raw, PricingModel.NextPriceTick(in flat, 5, 500).Raw); // K=0 恒基准
        }

        [Fact]
        public void 物价_挂单全序排序()
        {
            // 买价降序 → tick 升序 → id 升序;卖价升序
            var a = new OrderView(Fp32.FromInt(10), 100, 2, PricingModel.OrderSide.Buy, 5);
            var b = new OrderView(Fp32.FromInt(10), 100, 1, PricingModel.OrderSide.Buy, 5);
            var c = new OrderView(Fp32.FromInt(9), 50, 1, PricingModel.OrderSide.Buy, 5);
            Assert.True(PricingModel.CompareOrder(in b, in a) < 0); // 同价同 tick:id 小者先
            Assert.True(PricingModel.CompareOrder(in a, in c) < 0); // 买价高者先

            var ask = new OrderView(Fp32.FromInt(10), 100, 1, PricingModel.OrderSide.Sell, 5);
            var bid = new OrderView(Fp32.FromInt(10), 100, 2, PricingModel.OrderSide.Buy, 5);
            Assert.True(PricingModel.CanMatch(in bid, in ask));
            Assert.False(PricingModel.CanMatch(in ask, in bid)); // 方向颠倒不撮合

            // 买卖混合排序必须是严格弱序:买组在前,且 cmp(a,b) 与 cmp(b,a) 反号。
            Assert.True(PricingModel.CompareOrder(in bid, in ask) < 0);
            Assert.True(PricingModel.CompareOrder(in ask, in bid) > 0);
        }

        // ==================== KnowledgeGate(03 §3.11,含 v0.3 融合) ====================

        [Fact]
        public void 知识门_融合判定_双阈值()
        {
            // 用真实数据表(data/knowledge/fusions.json:gather×farm 50/50 → knowledge:wild_seed)
            ContentDB content = ContentDB.Load(DataDir());
            Assert.Empty(content.Errors);

            byte gather = (byte)Direction.Gather;

            // 进度不足:不命中
            var below = new DirectionProgress(49, 50, 0, 0, 0, 0);
            Span<ushort> outRules = stackalloc ushort[4];
            Assert.Equal(0, KnowledgeGate.CheckFusion(gather, in below, content, outRules));

            // 恰达阈值:命中并输出待解锁知识
            var at = new DirectionProgress(50, 50, 0, 0, 0, 0);
            int n = KnowledgeGate.CheckFusion(gather, in at, content, outRules);
            Assert.Equal(1, n);
            Assert.Equal(content.KnowledgeIdOf("knowledge:wild_seed"), outRules[0]);

            // 无关方向变更:无规则
            Assert.Equal(0, KnowledgeGate.CheckFusion((byte)Direction.Tech, in at, content, outRules));

            // 位集幂等
            var bits = new KnowledgeBitset();
            ushort wildSeed = content.KnowledgeIdOf("knowledge:wild_seed");
            Assert.True(KnowledgeGate.ApplyUnlock(wildSeed, ref bits, content));
            Assert.False(KnowledgeGate.ApplyUnlock(wildSeed, ref bits, content));
        }

        // ==================== GeneticsEngine(03 §3.6) ====================

        private static GeneDto TestGene()
        {
            var allele0a = new AlleleDto(0, new[] { new StatModifier((ushort)StatKey.MaxHp, Fp32.FromInt(10), StatMode.Add) });
            var allele0b = new AlleleDto(1, new[] { new StatModifier((ushort)StatKey.MaxHp, Fp32.FromInt(20), StatMode.Add) });
            var allele1a = new AlleleDto(0, new[] { new StatModifier((ushort)StatKey.Attack, Fp32.FromInt(1), StatMode.Add) });
            var allele1b = new AlleleDto(1, new[] { new StatModifier((ushort)StatKey.Attack, Fp32.FromInt(3), StatMode.Add) });
            var loci = new[]
            {
                new LocusDto(0, new[] { allele0a, allele0b }, 0, Fp32.Zero), // 显性
                new LocusDto(1, new[] { allele1a, allele1b }, 2, Fp32.Zero), // 共显
            };
            return new GeneDto(1, loci, Array.Empty<byte>());
        }

        [Fact]
        public void 遗传_跨种族按category_map映射位点()
        {
            var allele0 = new AlleleDto(0, Array.Empty<StatModifier>());
            var allele1 = new AlleleDto(1, Array.Empty<StatModifier>());
            var motherTable = new GeneDto(1,
                new[] { new LocusDto(0, new[] { allele0, allele1 }, 0, Fp32.Zero) },
                Array.Empty<byte>(),
                new[] { new GeneCrossCompat(2, new byte[] { 1 }) });
            var fatherTable = new GeneDto(2,
                new[]
                {
                    new LocusDto(0, new[] { allele0 }, 0, Fp32.Zero),
                    new LocusDto(1, new[] { allele0, allele1 }, 0, Fp32.Zero),
                },
                Array.Empty<byte>());

            // 母系位点 0 → 父系位点 1;父系位点 0 只有等位基因 0,位点 1 有 0/1。
            var mother = new byte[] { 0, 0, 0, 0 };
            var father = new byte[] { 0, 0, 0, 0, 1, 1, 1, 1 };
            ReadOnlySpan<MaterialInfluence> noMaterials = ReadOnlySpan<MaterialInfluence>.Empty;

            bool sawMappedAllele = false;
            for (ulong seed = 1; seed <= 200 && !sawMappedAllele; seed++)
            {
                var rng = RngStream.Create(seed);
                byte[] child = GeneticsEngine.Cross(mother, father, ref rng, noMaterials,
                    motherTable, fatherTable);
                Assert.True(GeneticsEngine.Validate(child, motherTable));
                if (child[1] == 1 || child[3] == 1) sawMappedAllele = true;
            }
            Assert.True(sawMappedAllele, "父系等位基因应来自映射后的位点 1");
        }

        [Fact]
        public void 遗传_杂交确定性与表现型()
        {
            GeneDto gene = TestGene();
            var mother = new byte[] { 0, 0, 0, 0, 1, 1, 1, 1 }; // 位点0纯合a0、位点1纯合a1
            var father = new byte[] { 0, 1, 0, 1, 1, 1, 1, 1 };

            Assert.True(GeneticsEngine.Validate(mother, gene));
            Assert.True(GeneticsEngine.Validate(father, gene));
            Assert.False(GeneticsEngine.Validate(new byte[] { 0, 9, 0, 0 }, gene)); // 等位基因越界

            // 同 rng 状态同输入 → 同子代(确定性)
            var rng1 = RngStream.Create(42);
            var rng2 = RngStream.Create(42);
            ReadOnlySpan<MaterialInfluence> noMaterials = ReadOnlySpan<MaterialInfluence>.Empty;
            byte[] child1 = GeneticsEngine.Cross(mother, father, ref rng1, noMaterials, gene, gene);
            byte[] child2 = GeneticsEngine.Cross(mother, father, ref rng2, noMaterials, gene, gene);
            Assert.Equal(child1, child2);

            // 显性:位点0 取低索引等位(a0 = hp +10)
            Span<StatModifier> mods = stackalloc StatModifier[8];
            int n = GeneticsEngine.Phenotype(new byte[] { 0, 1, 0, 0, 1, 1, 1, 0 }, gene, mods);
            // 位点0:显性取 a0 → hp+10;位点1:共显 a1+a0 → attack 均值 (3+1)/2 = 2
            Fp32 hp = Fp32.Zero, atk = Fp32.Zero;
            for (int i = 0; i < n; i++)
            {
                if (mods[i].StatKey == (ushort)StatKey.MaxHp) hp = mods[i].Value;
                if (mods[i].StatKey == (ushort)StatKey.Attack) atk = mods[i].Value;
            }
            Assert.Equal(Fp32.FromInt(10).Raw, hp.Raw);
            Assert.Equal(Fp32.FromInt(2).Raw, atk.Raw);
        }

        // ==================== MutationTable(03 §3.15) ====================

        [Fact]
        public void 变异表_抽取与治疗反查()
        {
            ContentDB content = ContentDB.Load(DataDir());
            Assert.Empty(content.Errors);

            var rng = RngStream.Create(7);
            var ctx = new MutationContext(0, 0, 1, null, 0, null);
            // M0 新增 mutations 数据:随机类必命中表内条目
            ushort mutation = MutationTable.RollMutation(ref rng, MutationCategory.Random, in ctx, content);
            Assert.NotEqual((ushort)0, mutation);
            Assert.True(content.TryGetMutation(mutation, out _));
            Assert.False(MutationTable.TryGetCure(999, content, out _));
        }

        // ==================== Pathfinding(03 §3.13) ====================

        private static CostMapSnapshot OpenMap(int w, int h)
        {
            return new CostMapSnapshot(w, h, new byte[w * h], 1);
        }

        [Fact]
        public void 寻路_直线与不可达()
        {
            var map = OpenMap(10, 10);
            var req = new PathRequest(1, 1, new Cell(0, 0), new Cell(5, 5));
            PathResult result = Pathfinding.FindPath(in req, in map);
            Assert.Equal(PathStatus.Found, result.Status);
            Assert.Equal(new Cell(0, 0), result.Waypoints[0]);
            Assert.Equal(new Cell(5, 5), result.Waypoints[^1]);
            Assert.True(result.Waypoints.Length <= 12); // 切比雪夫 5 + 对角段 ≤ 11 步

            // 起点被挡 → Unreachable
            var blocked = new byte[100];
            blocked[0] = 1;
            var wallMap = new CostMapSnapshot(10, 10, blocked, 1);
            Assert.Equal(PathStatus.Unreachable, Pathfinding.FindPath(in req, in wallMap).Status);

            // 墙封死目标
            var boxed = new byte[100];
            for (int x = 0; x < 10; x++) { boxed[5 * 10 + x] = 1; boxed[x * 10 + 5] = 1; } // 十字墙
            var boxReq = new PathRequest(2, 1, new Cell(0, 0), new Cell(9, 9));
            var boxedMap = new CostMapSnapshot(10, 10, boxed, 1);
            Assert.NotEqual(PathStatus.Found, Pathfinding.FindPath(in boxReq, in boxedMap).Status);
        }

        [Fact]
        public void 寻路_单侧墙角禁止斜穿()
        {
            // (1,0) 被挡、(0,1) 为空:斜向 (0,0)->(1,1) 会贴着墙角穿过去,必须绕行。
            int w = 3, h = 3;
            var blocked = new byte[w * h];
            blocked[0 * w + 1] = 1;
            var map = new CostMapSnapshot(w, h, blocked, 1);
            var req = new PathRequest(3, 1, new Cell(0, 0), new Cell(1, 1));
            PathResult result = Pathfinding.FindPath(in req, in map);
            Assert.Equal(PathStatus.Found, result.Status);
            Assert.Equal(3, result.Waypoints.Length); // (0,0)->(0,1)->(1,1),不能 2 步斜穿
        }

        [Fact]
        public void 寻路_加权代价选择低成本路线()
        {
            int w = 3, h = 3;
            var costs = new byte[w * h];
            for (int x = 0; x < w; x++)
            {
                costs[x] = 10;       // y=0 高成本
                costs[1 * w + x] = 10; // y=1 高成本
                costs[2 * w + x] = 1;  // y=2 低成本
            }
            var map = new CostMapSnapshot(w, h, new byte[w * h], 1, costs);
            var req = new PathRequest(3, 1, new Cell(0, 1), new Cell(2, 1));
            PathResult result = Pathfinding.FindPath(in req, in map);
            Assert.Equal(PathStatus.Found, result.Status);
            bool usedCheapRow = false;
            for (int i = 0; i < result.Waypoints.Length; i++)
                if (result.Waypoints[i].Y == 2) usedCheapRow = true;
            Assert.True(usedCheapRow, "A* 应绕行低成本行");
        }

        [Fact]
        public void 寻路_绕墙不穿墙()
        {
            int w = 5, h = 7;
            var blocked = new byte[w * h];
            for (int y = 0; y < h - 1; y++) blocked[y * w + 2] = 1; // x=2,底部留缺口
            var map = new CostMapSnapshot(w, h, blocked, 1);
            var req = new PathRequest(4, 1, new Cell(0, 3), new Cell(4, 3));
            PathResult result = Pathfinding.FindPath(in req, in map);
            Assert.Equal(PathStatus.Found, result.Status);
            for (int i = 0; i < result.Waypoints.Length; i++)
                Assert.False(result.Waypoints[i].X == 2 && result.Waypoints[i].Y != h - 1, "路径不得穿墙");
        }

        // ==================== NetworkGraph(03 §3.16) ====================

        [Fact]
        public void 网络图_连通分量与流推进()
        {
            var nodes = new[]
            {
                new GraphNode(0, 0, Fp32.Zero, Fp32.Zero),
                new GraphNode(1, 0, Fp32.Zero, Fp32.Zero),
                new GraphNode(2, 0, Fp32.Zero, Fp32.Zero),
            };
            var edges = new[] { new GraphEdge(0, 1, 10), new GraphEdge(1, 2, 10) };
            var g = new GraphSnapshot(nodes, edges, 1);

            Span<int> componentOf = stackalloc int[3];
            int components = NetworkGraph.RebuildComponents(in g, default, componentOf);
            Assert.Equal(1, components);
            Assert.Equal(componentOf[0], componentOf[1]);
            Assert.Equal(componentOf[1], componentOf[2]);

            // 断开一条边 → 两个分量
            var cutEdges = new[] { new GraphEdge(0, 1, 10) };
            var cut = new GraphSnapshot(nodes, cutEdges, 2);
            components = NetworkGraph.RebuildComponents(in cut, default, componentOf);
            Assert.Equal(2, components);
            Assert.NotEqual(componentOf[0], componentOf[2]);

            // 流推进:源存量 10 → 容量 10 → 推进到下游
            Span<int> flowIn = stackalloc int[] { 10, 0, 0 };
            Span<int> flowOut = stackalloc int[3];
            NetworkGraph.AdvanceFlow(in g, flowIn, flowOut, NetworkGraph.MaxFlowIterations);
            Assert.True(flowOut[0] + flowOut[1] + flowOut[2] == 10);
        }

        private static string DataDir()
            => System.IO.Path.GetFullPath(System.IO.Path.Combine(AppContext.BaseDirectory, "../../../../../data"));
    }
}
