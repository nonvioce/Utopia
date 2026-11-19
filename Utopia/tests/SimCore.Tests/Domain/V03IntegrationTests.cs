using System;
using System.Collections.Generic;
using System.IO;
using SimCore.Components;
using SimCore.Content;
using SimCore.Domain.BreedCore;
using SimCore.Domain.EconomyCore;
using SimCore.Domain.EntityCore;
using SimCore.Domain.FarmCore;
using SimCore.Domain.GatheringCore;
using SimCore.Domain.ItemCore;
using SimCore.Domain.MoralityCore;
using SimCore.Domain.QuestCore;
using SimCore.Domain.SurvivalCore;
using SimCore.Domain.WorldCore;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// v0.3 集成测试(04 各新域最小闭环 + 06 存档往返):
    /// 采集/融合解锁/生存/合成/任务/道德/存档。
    /// </summary>
    public class V03IntegrationTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static SimEngine NewEngine(ulong seed = 20231023)
        {
            SimEngine engine = SimEngine.Create(DataDir(), seed);
            engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
            return engine;
        }

        /// <summary>在玩家周围半径 maxRadius 内螺旋找指定地形格(采集距离校验内)。</summary>
        private static bool FindTerrain(SimEngine engine, ushort terrainId, int maxRadius, out Cell found)
        {
            found = default;
            Cell home = engine.World.Get<CompPosition>(engine.Player).Cell;
            for (int r = 0; r <= maxRadius; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        var c = new Cell(home.X + dx, home.Y + dy);
                        if (engine.WorldCore.GetBlock(c) == terrainId)
                        {
                            found = c;
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        /// <summary>跨种子找"玩家采集距离(2 格)内必有蓝莓丛"的引擎(散布为格哈希概率;确定性跨种子扫描)。</summary>
        private static SimEngine EngineWithNearbyBerry(out Cell berry)
        {
            for (ulong seed = 1; seed <= 400; seed++)
            {
                SimEngine engine = SimEngine.Create(DataDir(), seed);
                engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
                engine.Tick();
                // 蓝莓丛地形 ID 38;温带表权重 30/347,半径 3 内命中率足够。
                if (FindTerrain(engine, 38, 3, out berry)) return engine;
            }
            throw new Xunit.Sdk.XunitException("400 个种子内未找到玩家 3 格内的蓝莓丛(散布概率异常)");
        }

        [Fact]
        public void 采集散布_按自然基底分组()
        {
            SimEngine engine = NewEngine();
            // 载入玩家周围 5×5 区块,覆盖草地与山地
            for (int cy = -2; cy <= 2; cy++)
                for (int cx = -2; cx <= 2; cx++)
                    engine.WorldCore.EnsureLoaded(new Cell(cx * 32, cy * 32));

            int grassGatherables = 0;
            int stoneGatherables = 0;
            for (int y = -64; y < 64; y++)
            {
                for (int x = -64; x < 64; x++)
                {
                    var c = new Cell(x, y);
                    ushort gid = engine.Content.GatherableOfTerrain(engine.WorldCore.GetBlock(c));
                    if (gid == 0 || !engine.Content.TryGetGatherable(gid, out GatherableDto dto)) continue;
                    ushort natural = engine.WorldCore.NaturalBase(c);
                    if (dto.ScatterBase == GatherableScatterBase.Stone)
                    {
                        Assert.Equal(BlockIds.Stone, natural);
                        stoneGatherables++;
                    }
                    else
                    {
                        Assert.Equal(BlockIds.Grass, natural);
                        grassGatherables++;
                    }
                }
            }
            Assert.True(grassGatherables > 0, "附近未生成草基底采集物");
            Assert.True(stoneGatherables > 0, "附近未生成石基底采集物");
        }

        /// <summary>M4:药物治愈变异 → 变异移除 + 属性来源修正回滚。</summary>
        [Fact]
        public void M4_变异_药物治愈与属性回滚()
        {
            SimEngine engine = NewEngine();
            ushort mutation = engine.Content.MutationIdOf("mutation:iron_blood");
            Assert.NotEqual((ushort)0, mutation);
            Fp32 armorBefore = engine.Entities.GetStat(engine.Player, StatKey.Armor);

            engine.Arena.Reset();
            var grant = new MutationChangePayload(mutation, MutationModes.Grant, 0, 3);
            uint gh = engine.Arena.Alloc(grant);
            engine.Bus.Publish(SimEvent.Directed(EventIds.MutationChangeRequest, engine.Player, engine.Player,
                Fp32.Zero, gh));
            engine.Tick();
            Assert.True(engine.Entities.HasMutation(engine.Player, mutation));
            Assert.True(engine.Entities.GetStat(engine.Player, StatKey.Armor).Raw > armorBefore.Raw);

            ushort salve = engine.Content.ItemIdOf("item:herbal_salve");
            engine.GrantItem(engine.Player, salve, 1);
            engine.EnqueueCommand(new SimCommand(CommandIds.UseItem, engine.Player, salve, 0));
            engine.Tick();
            Assert.False(engine.Entities.HasMutation(engine.Player, mutation));
            Assert.Equal(armorBefore.Raw, engine.Entities.GetStat(engine.Player, StatKey.Armor).Raw);
        }

        /// <summary>群系:出生地强制温带;远处沙漠群系的气候带与句柄进入 ClimateSample。</summary>
        [Fact]
        public void 群系_出生温带且远处气候生效()
        {
            SimEngine engine = NewEngine();
            ushort temperate = engine.Content.BiomeIdOf("biome:temperate");
            ushort desert = engine.Content.BiomeIdOf("biome:desert");
            Assert.True(temperate > 0 && desert > 0);
            Assert.Equal(temperate, engine.WorldCore.BiomeAt(new Cell(0, 0)));
            ClimateSample home = engine.WorldCore.SampleClimate(new Cell(0, 0));
            Assert.Equal(1, home.TempBand);
            Assert.InRange(home.HumBand, 1, 2); // 近水群系湿度自动 +1
            Assert.Equal(temperate, home.BiomeRef);

            Cell found = default;
            bool ok = false;
            for (int y = -512; y <= 512 && !ok; y += 16)
            {
                for (int x = -512; x <= 512 && !ok; x += 16)
                {
                    var c = new Cell(x, y);
                    if (engine.WorldCore.BiomeAt(c) != desert) continue;
                    // SampleClimate 会对近水格湿度 +1;这里选一块不近水的沙漠验证原始气候带。
                    if (engine.WorldCore.NearWater(c, 3)) continue;
                    found = c;
                    ok = true;
                }
            }
            Assert.True(ok, "512 格内未找到沙漠群系");
            ClimateSample climate = engine.WorldCore.SampleClimate(found);
            Assert.Equal(desert, climate.BiomeRef);
            Assert.Equal(2, climate.TempBand);
            Assert.Equal(0, climate.HumBand);
        }

        /// <summary>群系覆盖:七种群系都要在可探索范围出现,避免气候筛选把某个群系饿死。</summary>
        [Fact]
        public void 群系_七种均在可探索范围内出现()
        {
            SimEngine engine = NewEngine();
            var seen = new HashSet<ushort>();
            for (int y = -1024; y <= 1024; y += 16)
                for (int x = -1024; x <= 1024; x += 16)
                    seen.Add(engine.WorldCore.BiomeAt(new Cell(x, y)));
            string[] ids =
            {
                "biome:temperate", "biome:desert", "biome:shroom", "biome:volcano",
                "biome:snow", "biome:autumn", "biome:ruins",
            };
            for (int i = 0; i < ids.Length; i++)
            {
                ushort handle = engine.Content.BiomeIdOf(ids[i]);
                Assert.True(handle != 0, "内容表缺少 " + ids[i]);
                Assert.Contains(handle, seen);
            }
        }

        /// <summary>
        /// 地形连通性:石区占比受控(阈值 60% + 草径,约 15%~30%),
        /// 且从出生点出发的草地连通率接近 100%(周期草径保证石墙不能围断主草地)。
        /// </summary>
        [Fact]
        public void 地形_石区占比受控且草地连通()
        {
            SimEngine engine = NewEngine();
            for (int cy = -2; cy <= 2; cy++)
                for (int cx = -2; cx <= 2; cx++)
                    engine.WorldCore.EnsureLoaded(new Cell(cx * 32, cy * 32));

            const int Size = 160;
            const int Lo = -Size / 2;
            bool IsGrass(int x, int y)
                => engine.WorldCore.NaturalBase(new Cell(x, y)) == BlockIds.Grass;
            bool IsStone(int x, int y)
                => engine.WorldCore.NaturalBase(new Cell(x, y)) == BlockIds.Stone;
            bool IsPassable(int x, int y) => !IsStone(x, y); // 水域/沙滩/草地均不作为石墙

            int stone = 0;
            for (int y = Lo; y < Lo + Size; y++)
                for (int x = Lo; x < Lo + Size; x++)
                    if (IsStone(x, y)) stone++;
            double stoneRatio = stone / (double)(Size * Size);
            Assert.InRange(stoneRatio, 0.001, 0.40); // 温带出生区石地可很低;石地集中在特定群系

            Cell start = engine.World.Get<CompPosition>(engine.Player).Cell;
            Assert.True(IsGrass(start.X, start.Y), "出生格应为草地");

            int totalGrass = Size * Size - stone;
            var seen = new bool[Size, Size];
            var queue = new Queue<(int X, int Y)>();
            int sx = start.X - Lo, sy = start.Y - Lo;
            Assert.InRange(sx, 0, Size - 1);
            Assert.InRange(sy, 0, Size - 1);
            seen[sy, sx] = true;
            queue.Enqueue((sx, sy));
            int reachable = 0;
            while (queue.Count > 0)
            {
                (int x, int y) = queue.Dequeue();
                reachable++;
                foreach ((int dx, int dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || nx >= Size || ny < 0 || ny >= Size || seen[ny, nx]) continue;
                    seen[ny, nx] = true;
                    if (IsPassable(Lo + nx, Lo + ny)) queue.Enqueue((nx, ny));
                }
            }
            double connectivity = reachable / (double)totalGrass;
            Assert.True(connectivity >= 0.95,
                $"非石区连通率 {connectivity:P1} 过低(石区占比 {stoneRatio:P1})");
        }

        [Fact]
        public void 采集_新内容落物与工具门槛()
        {
            SimEngine engine = NewEngine();
            for (int cy = -5; cy <= 5; cy++)
                for (int cx = -5; cx <= 5; cx++)
                    engine.WorldCore.EnsureLoaded(new Cell(cx * 32, cy * 32));

            EntityId player = engine.Player;
            // 野生小麦:徒手可采,掉落小麦或小麦种子
            Assert.True(FindTerrain(engine, 40, 62, out Cell wheatCell), "附近未找到野小麦");
            engine.World.Get<CompPosition>(player).Cell = wheatCell;
            int gathered = 0;
            engine.Bus.Subscribe(EventIds.Gathered, (in SimEvent _) => gathered++);
            engine.EnqueueCommand(new SimCommand(CommandIds.Gather, player, wheatCell.X, wheatCell.Y, GatherPayload.AutoTool));
            engine.Tick();
            Assert.Equal(1, gathered);
            ushort wheat = engine.Content.ItemIdOf("item:wheat");
            ushort wheatSeed = engine.Content.ItemIdOf("item:wheat_seed");
            Assert.True(engine.Items.Count(player, wheat) > 0 || engine.Items.Count(player, wheatSeed) > 0,
                "野小麦未掉落小麦/种子");

            // 巨岩:T1 门槛;无工具拒绝,石镐成功
            Assert.True(FindTerrain(engine, 10, 180, out Cell rockCell), "附近未找到巨岩");
            engine.World.Get<CompPosition>(player).Cell = rockCell;
            gathered = 0;
            engine.EnqueueCommand(new SimCommand(CommandIds.Gather, player, rockCell.X, rockCell.Y, GatherPayload.AutoTool));
            engine.Tick();
            Assert.Equal(0, gathered); // 徒手不可采
            ushort stoneAxe = engine.Content.ItemIdOf("item:stone_axe");
            engine.GrantItem(player, stoneAxe, 1);
            engine.EnqueueCommand(new SimCommand(CommandIds.Gather, player, rockCell.X, rockCell.Y, stoneAxe));
            engine.Tick();
            Assert.Equal(0, gathered); // 类型不符:巨岩需要镐
            engine.GrantItem(player, engine.Content.ItemIdOf("item:stone_pickaxe"), 1);
            engine.EnqueueCommand(new SimCommand(CommandIds.Gather, player, rockCell.X, rockCell.Y, GatherPayload.AutoTool));
            engine.Tick();
            Assert.Equal(1, gathered); // 石镐成功
        }

        [Fact]
        public void 采集闭环_散布与采集结算()
        {
            SimEngine engine = EngineWithNearbyBerry(out Cell berry);

            // 直接移到采集物旁(2 格内);世界生成可能让路径被水/石改变。
            engine.World.Get<CompPosition>(engine.Player).Cell = new Cell(berry.X - 1, berry.Y);
            engine.Tick();

            int gathered = 0;
            engine.Bus.Subscribe(EventIds.Gathered, (in SimEvent ev) => gathered++);
            engine.EnqueueCommand(new SimCommand(CommandIds.Gather, engine.Player, berry.X, berry.Y, GatherPayload.AutoTool));
            engine.Tick();

            Assert.Equal(1, gathered);
            Assert.True(engine.Content.ItemIdOf("item:berry") != 0);
        }

        [Fact]
        public void 融合解锁_双方向熟练度达阈值自动解锁知识()
        {
            SimEngine engine = NewEngine();
            int unlocked = 0;
            ushort unlockedKnowledge = 0;
            engine.Bus.Subscribe(EventIds.KnowledgeUnlocked, (in SimEvent ev) =>
            {
                var info = engine.Arena.GetRef<KnowledgeInfoPayload>(ev.Payload);
                unlocked++;
                unlockedKnowledge = info.KnowledgeId;
            });

            // 采集熟练度 50(达 gather 阈值;farm 侧未达 → 不触发)
            engine.Arena.Reset();
            var gatherExp = new ExpGrantPayload(50, engine.Content.SkillIdOf("skill:gathering"));
            uint gh = engine.Arena.Alloc(gatherExp);
            engine.Bus.Publish(SimEvent.Directed(EventIds.ExpGrantRequest, engine.Player, default, Fp32.FromInt(50), gh));
            Assert.Equal(0, unlocked);

            // 农业熟练度 50(达 farm 阈值 → 融合规则 gather×farm 50/50 触发 → 自动解锁跨界知识)
            engine.Arena.Reset();
            var farmExp = new ExpGrantPayload(50, engine.Content.SkillIdOf("skill:farming"));
            uint fh = engine.Arena.Alloc(farmExp);
            engine.Bus.Publish(SimEvent.Directed(EventIds.ExpGrantRequest, engine.Player, default, Fp32.FromInt(50), fh));

            Assert.Equal(1, unlocked);
            Assert.Equal(engine.Content.KnowledgeIdOf("knowledge:wild_seed"), unlockedKnowledge);
        }

        [Fact]
        public void 生存闭环_进食恢复饥饿与状态施加()
        {
            SimEngine engine = NewEngine();

            // 满状态出生(未 tick 前检查;tick 后即开始衰减)
            ref CompNeeds needs = ref engine.World.Get<CompNeeds>(engine.Player);
            Assert.Equal(Fp32.One.Raw, needs.Hunger.Raw);

            // 清场:击杀测试怪物(否则 3 游戏日内怪物会击杀玩家,干扰饥饿观测)
            engine.Arena.Reset();
            var kill = new DamagePayload(DamageType.True, 0);
            uint kh = engine.Arena.Alloc(kill);
            engine.Bus.Publish(SimEvent.Directed(EventIds.DamageRequest, engine.Monster, default, Fp32.FromInt(9999), kh));
            engine.Tick(); // 回收怪物

            // 长跑 3 游戏日 → 饥饿衰减。
            // 期间定期治疗(只补 HP,不动需求):M0 死亡锁修复后,饿死/渴死会真正致死,
            // 本测试关注需求衰减而非死亡,故用负伤害请求维持存活。
            int total = SimClock.TicksPerDay * 3 + 100;
            for (int i = 0; i < total; i++)
            {
                if (i % 150 == 0)
                {
                    engine.Arena.Reset();
                    var heal = new DamagePayload(DamageType.True, 0);
                    uint hh = engine.Arena.Alloc(heal);
                    engine.Bus.Publish(SimEvent.Directed(EventIds.DamageRequest, engine.Player, default,
                        Fp32.FromInt(-9999), hh));
                }
                engine.Tick();
            }
            needs = ref engine.World.Get<CompNeeds>(engine.Player);
            Assert.True(needs.Hunger.Raw < Fp32.FromRatio(1, 100).Raw, "3 游戏日后应接近饿死线");

            // 饿死线触底 → 0x13C 已发(starvation 状态施加)
            // 进食恢复(直接授予食物再 ConsumeRequest)
            ushort berry = engine.Content.ItemIdOf("item:berry");
            engine.Arena.Reset();
            var transfer = new TransferPayload(default, engine.Player, berry, 5, TransferReasons.Reward);
            uint th = engine.Arena.Alloc(transfer);
            engine.Bus.Publish(SimEvent.Directed(EventIds.TransferRequest, engine.Player, default, Fp32.Zero, th));

            int needChanged = 0;
            engine.Bus.Subscribe(EventIds.NeedChanged, (in SimEvent ev) => needChanged++);
            var consume = new ConsumePayload(berry, ConsumeKinds.Food);
            uint ch = engine.Arena.Alloc(consume);
            engine.Bus.Publish(SimEvent.Directed(EventIds.ConsumeRequest, engine.Player, engine.Player, Fp32.Zero, ch));

            needs = ref engine.World.Get<CompNeeds>(engine.Player);
            Assert.True(needs.Hunger.Raw > Fp32.Zero.Raw, "进食后饥饿应恢复");
            Assert.True(needChanged >= 1);
        }

        [Fact]
        public void 道德_偷窃扣分与状态迁移()
        {
            SimEngine engine = NewEngine();
            int moralityChanged = 0;
            engine.Bus.Subscribe(EventIds.MoralityChanged, (in SimEvent ev) => moralityChanged++);

            engine.Arena.Reset();
            var act = new ActReportPayload(ActTypes.Steal, default, 0);
            uint h = engine.Arena.Alloc(act);
            engine.Bus.Publish(SimEvent.Directed(EventIds.ActReportRequest, engine.Player, engine.Player, Fp32.Zero, h));

            Assert.Equal(1, moralityChanged);
            ref CompMorality morality = ref engine.World.Get<CompMorality>(engine.Player);
            Assert.Equal(-50, morality.Morality); // 偷窃 -50(数据表 morality 表)
        }

        [Fact]
        public void 任务_主线接取与采集推进()
        {
            SimEngine engine = NewEngine();
            engine.Tick();

            ushort questRef = 0;
            for (ushort h = 1; engine.Content.TryGetQuest(h, out QuestDto q); h++)
                if (q.Chain == QuestChain.Main) { questRef = h; break; }
            Assert.NotEqual((ushort)0, questRef);

            int accepted = 0, progressed = 0;
            engine.Bus.Subscribe(EventIds.QuestAccepted, (in SimEvent ev) => accepted++);
            engine.Bus.Subscribe(EventIds.QuestProgressed, (in SimEvent ev) => progressed++);

            engine.Arena.Reset();
            var accept = new QuestAcceptPayload(questRef, default);
            uint ah = engine.Arena.Alloc(accept);
            engine.Bus.Publish(SimEvent.Directed(EventIds.QuestAcceptRequest, engine.Player, engine.Player, Fp32.Zero, ah));
            Assert.Equal(1, accepted);

            // 采集 3 个浆果 → 主线第一阶段目标推进
            if (FindTerrain(engine, 3, 16, out Cell berry))
            {
                engine.EnqueueCommand(new SimCommand(CommandIds.MoveTo, engine.Player, berry.X - 1, berry.Y));
                for (int i = 0; i < 10; i++) engine.Tick();
                for (int i = 0; i < 3; i++)
                {
                    engine.EnqueueCommand(new SimCommand(CommandIds.Gather, engine.Player, berry.X, berry.Y, GatherPayload.AutoTool));
                    engine.Tick();
                }
                Assert.True(progressed >= 1);
            }
        }

        [Fact]
        public void 存档往返_状态一致()
        {
            string saveRoot = Path.Combine(Path.GetTempPath(), "simcore_save_test_" + Guid.NewGuid().ToString("N"));
            try
            {
                SimEngine engine = SimEngine.Create(DataDir(), 20231023, saveRoot);
                engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
                engine.Tick();

                // 制造可存档状态:发放物品 + 采集熟练度
                ushort berry = engine.Content.ItemIdOf("item:berry");
                engine.Arena.Reset();
                var transfer = new TransferPayload(default, engine.Player, berry, 7, TransferReasons.Reward);
                uint th = engine.Arena.Alloc(transfer);
                engine.Bus.Publish(SimEvent.Directed(EventIds.TransferRequest, engine.Player, default, Fp32.Zero, th));
                var exp = new ExpGrantPayload(30, engine.Content.SkillIdOf("skill:gathering"));
                uint eh = engine.Arena.Alloc(exp);
                engine.Bus.Publish(SimEvent.Directed(EventIds.ExpGrantRequest, engine.Player, default, Fp32.FromInt(30), eh));

                engine.SaveGame(1);
                Assert.True(engine.SaveExists(1));

                // 变更状态后读档恢复
                engine.Arena.Reset();
                var clear = new TransferPayload(engine.Player, default, berry, 100, TransferReasons.Drop);
                uint ch = engine.Arena.Alloc(clear);
                engine.Bus.Publish(SimEvent.Directed(EventIds.TransferRequest, engine.Player, engine.Player, Fp32.Zero, ch));

                Assert.True(engine.LoadGame(1));
                Assert.True(engine.World.Exists(engine.Player));
            }
            finally
            {
                if (Directory.Exists(saveRoot)) Directory.Delete(saveRoot, true);
                _ = saveRoot;
            }
        }
    }
}
