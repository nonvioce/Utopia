using System;
using System.IO;
using SimCore.Components;
using SimCore.Content;
using SimCore.Domain.AutoCore;
using SimCore.Domain.BreedCore;
using SimCore.Domain.EconomyCore;
using SimCore.Domain.EntityCore;
using SimCore.Domain.FarmCore;
using SimCore.Domain.ItemCore;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// M0 域覆盖补强:农场生长/繁殖驯服/经济交易撮合/自动化机器。
    /// 目的:把 SimCore 总行覆盖率抬到 70% 门槛(08 §8.4),并回归 v0.3 域最小闭环。
    /// </summary>
    public class M0DomainCoverageTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static SimEngine NewEngine(ulong seed = 5150)
        {
            var engine = SimEngine.Create(DataDir(), seed);
            // 固定困难档:本类测域覆盖,不依赖 P0.5 的默认难度。
            engine.StartNewGame(new Cell(0, 0), new Cell(1, 0), 0, 0, 0,
                engine.Content.DifficultyIdOf("difficulty:hard"));
            return engine;
        }

        private static void KillMonster(SimEngine engine)
        {
            engine.Arena.Reset();
            var dmg = new DamagePayload(DamageType.True, 0);
            uint h = engine.Arena.Alloc(dmg);
            engine.Bus.Publish(SimEvent.Directed(EventIds.DamageRequest, engine.Monster, default, Fp32.FromInt(9999), h));
            engine.Tick();
        }

        private static void Directed<T>(SimEngine engine, ushort type, EntityId target, EntityId source, Fp32 value, in T payload)
            where T : unmanaged
        {
            engine.Arena.Reset();
            uint h = engine.Arena.Alloc(payload);
            engine.Bus.Publish(SimEvent.Directed(type, target, source, value, h));
        }

        [Fact]
        public void 农场_种植浇水生长成熟收获全链路()
        {
            SimEngine engine = NewEngine();
            KillMonster(engine);

            ushort seed = engine.Content.ItemIdOf("item:berry_seed");
            engine.GrantItem(engine.Player, seed, 1);
            // M4 手动浇水需携带浇水工具。
            engine.GrantItem(engine.Player, engine.Content.ItemIdOf("item:watering_can"), 1);
            Assert.Equal(1, engine.Items.Count(engine.Player, seed));

            int grown = 0, harvested = 0;
            engine.Bus.Subscribe(EventIds.CropGrown, (in SimEvent ev) => grown++);
            engine.Bus.Subscribe(EventIds.CropHarvested, (in SimEvent ev) => harvested++);

            var cell = new Cell(engine.World.Get<CompPosition>(engine.Player).Cell.X + 1,
                engine.World.Get<CompPosition>(engine.Player).Cell.Y);
            Directed(engine, EventIds.PlantRequest, engine.Player, engine.Player, Fp32.Zero,
                new PlantPayload(cell, seed));
            Assert.Equal(0, engine.Items.Count(engine.Player, seed)); // 种子消耗

            // 未熟收获被拒
            Directed(engine, EventIds.HarvestRequest, engine.Player, engine.Player, Fp32.Zero, new HarvestPayload(1));
            Assert.Equal(0, harvested);

            // 定期浇水(每生长周期补水),跑到成熟(M2:多阶段,以 IsMature 判定)。
            bool matured = false;
            for (int t = 0; t < 120000; t++)
            {
                if (t % 10 == 0) // 每生长结算周期补水
                {
                    // 自动浇水(模式 1):不受水壶容量限制;本用例只验证生长/收获链路。
                    Directed(engine, EventIds.WaterRequest, engine.Player, engine.Player, Fp32.Zero,
                        new WaterPayload(1, Fp32.One, 1));
                }
                if (t % 1000 == 0) // M1 天气/低温可能造成环境伤害;长跑测试定期治疗保活
                {
                    Directed(engine, EventIds.DamageRequest, engine.Player, default, -Fp32.FromInt(1000),
                        new DamagePayload(DamageType.True, 0));
                }
                engine.Tick();
                if (engine.FarmPlots.IsMature(1)) { matured = true; break; }
            }
            Assert.True(matured, "作物应在 120000 tick 内成熟");
            Assert.True(grown >= 1);

            Directed(engine, EventIds.HarvestRequest, engine.Player, engine.Player, Fp32.Zero, new HarvestPayload(1));
            Assert.Equal(1, harvested);
        }

        [Fact]
        public void 繁殖与驯服_子代落成与CompTaming挂接()
        {
            SimEngine engine = NewEngine();
            int born = 0, tamed = 0, laid = 0;
            engine.Bus.Subscribe(EventIds.OffspringBorn, (in SimEvent ev) => born++);
            engine.Bus.Subscribe(EventIds.Tamed, (in SimEvent ev) => tamed++);
            engine.Bus.Subscribe(EventIds.EggLaid, (in SimEvent ev) => laid++);

            EntityId second = engine.SpawnMonster(new Cell(2, 0));
            Assert.True(second.IsValid);

            // 繁殖:两只哥布林(卵生)→ 0x159 产蛋;孵化到期后 0x158 → 0x104 落成
            int before = engine.World.AliveCount;
            Directed(engine, EventIds.BreedRequest, engine.Player, engine.Player, Fp32.Zero,
                new BreedPayload(engine.Monster, second, engine.Player));
            engine.Tick();
            Assert.Equal(1, laid);
            Assert.Equal(0, born);
            Assert.Equal(1, engine.Breeds.EggCount);
            for (int i = 0; i <= BreedCore.HatchTicks; i++)
            {
                // 孵化等待期间保活(两只测试怪物会攻击玩家)
                engine.World.Get<CompStats>(engine.Player).Hp = Fp32.FromInt(9999);
                engine.Tick();
            }
            Assert.Equal(1, born);
            Assert.True(engine.World.AliveCount >= before, "子代应经 0x158 生成实体");

            // 驯服:把第二只打到 1 HP,连续投网(每次消耗一件)。
            ushort net = engine.Content.ItemIdOf("item:capture_net");
            engine.GrantItem(engine.Player, net, 20);
            engine.Arena.Reset();
            var dmg = new DamagePayload(DamageType.True, 0);
            uint dh = engine.Arena.Alloc(dmg);
            engine.Bus.Publish(SimEvent.Directed(EventIds.DamageRequest, second, default, Fp32.FromInt(89), dh));

            for (int i = 0; i < 20 && tamed == 0; i++)
            {
                Directed(engine, EventIds.TameAttemptRequest, engine.Player, engine.Player, Fp32.Zero,
                    new TamePayload(second, net));
            }
            Assert.True(tamed >= 1, "20 次投网应至少成功一次");
            Assert.True(engine.World.Has<CompTaming>(second));
            Assert.Equal(engine.Player, engine.World.Get<CompTaming>(second).Tamer);

            // 驯服衰减/逃逸扫描路径(每 3600 tick)
            for (int i = 0; i < 3700; i++) engine.Tick();
        }

        [Fact]
        public void 经济_买卖与订单撮合()
        {
            SimEngine engine = NewEngine();
            KillMonster(engine);
            ushort berry = engine.Content.ItemIdOf("item:berry");
            ushort gold = engine.Content.ItemIdOf("item:gold");
            engine.GrantItem(engine.Player, berry, 5);

            int trades = 0, fills = 0;
            engine.Bus.Subscribe(EventIds.TradeCompleted, (in SimEvent ev) => trades++);
            engine.Bus.Subscribe(EventIds.OrderFilled, (in SimEvent ev) => fills++);

            int goldBefore = engine.Items.Count(engine.Player, gold);
            int berryBefore = engine.Items.Count(engine.Player, berry);

            // 卖出 2 浆果(城镇库存吸纳,金币池无限)
            Directed(engine, EventIds.TradeRequest, engine.Player, engine.Player, Fp32.Zero,
                new TradePayload(1, berry, 2, PricingModel.OrderSide.Sell));
            int goldAfterSell = engine.Items.Count(engine.Player, gold);
            Assert.True(goldAfterSell > goldBefore, "卖出应获得金币");
            Assert.Equal(berryBefore - 2, engine.Items.Count(engine.Player, berry));

            // 买回 1 浆果(城镇已有库存)
            Directed(engine, EventIds.TradeRequest, engine.Player, engine.Player, Fp32.Zero,
                new TradePayload(1, berry, 1, PricingModel.OrderSide.Buy));
            Assert.Equal(berryBefore - 1, engine.Items.Count(engine.Player, berry));
            Assert.Equal(2, trades);

            // 挂买卖单 → 每 10 tick 撮合
            Directed(engine, EventIds.OrderPlaceRequest, engine.Player, engine.Player, Fp32.Zero,
                new OrderPayload(1, berry, 1, Fp32.FromInt(20), PricingModel.OrderSide.Buy));
            Directed(engine, EventIds.OrderPlaceRequest, engine.Player, engine.Player, Fp32.Zero,
                new OrderPayload(1, berry, 1, Fp32.FromInt(1), PricingModel.OrderSide.Sell));
            for (int i = 0; i < 20; i++) engine.Tick();
            Assert.True(fills >= 1, "买卖单应在撮合周期成交");
        }

        [Fact]
        public void 自动化_机器放置加工与网络连接()
        {
            SimEngine engine = NewEngine();
            KillMonster(engine);

            int stateEvents = 0, netEvents = 0;
            engine.Bus.Subscribe(EventIds.MachineStateChanged, (in SimEvent ev) => stateEvents++);
            engine.Bus.Subscribe(EventIds.NetworkChanged, (in SimEvent ev) => netEvents++);

            // M3:机器放置消耗机械套件;先找一块可放置草地
            ushort machineRef = engine.Content.MachineIdOf("machine:smelter");
            Assert.NotEqual((ushort)0, machineRef);
            Assert.True(engine.Content.TryGetMachine(machineRef, out MachineDto machine));
            Assert.Equal(MachineCategory.Crafter, machine.Category);
            Cell p = engine.World.Get<CompPosition>(engine.Player).Cell;
            Cell cell = default;
            bool found = false;
            for (int r = 1; r <= 3 && !found; r++)
                for (int dy = -r; dy <= r && !found; dy++)
                    for (int dx = -r; dx <= r && !found; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        var c = new Cell(p.X + dx, p.Y + dy);
                        if (!engine.WorldCore.IsCellLoaded(c)) continue;
                        if (engine.WorldCore.GetBlock(c) != SimCore.Domain.WorldCore.BlockIds.Grass) continue;
                        if (engine.FarmPlots.PlotIdAtCell(c) != 0) continue;
                        cell = c; found = true;
                    }
            Assert.True(found);
            ushort kit = engine.Content.ItemIdOf("item:machine_kit");
            engine.GrantItem(engine.Player, kit, 2);
            Directed(engine, EventIds.MachinePlaceRequest, engine.Player, engine.Player, Fp32.Zero,
                new MachinePlacePayload(machineRef, cell, 0));
            Assert.True(stateEvents >= 1, "放置应发布 Idle 状态");
            uint smelter = engine.Auto.MachineIdAtCell(cell);
            Assert.NotEqual(0u, smelter);

            // 无投料 → 缺输入(不凭空加工;P3 已删除能源)
            for (int i = 0; i < 130; i++) engine.Tick();
            Assert.Equal(MachineState.MissingInput, engine.Auto.Machine(smelter));

            // 放置管道并显式连接管道网 → 0x1A9
            Cell pipeCell = new Cell(cell.X + 1, cell.Y);
            uint pipe = engine.Auto.DebugAddMachine(
                engine.Content.MachineIdOf("machine:pipe"), pipeCell, engine.Player);
            Assert.NotEqual(0u, pipe);
            Directed(engine, EventIds.NetworkConnectRequest, engine.Player, engine.Player, Fp32.Zero,
                new NetworkConnectPayload(smelter, pipe, NetworkKinds.Pipe));
            Assert.True(netEvents >= 1, "连接应发布网络变化");
            for (int i = 0; i < 20; i++) engine.Tick();
            Assert.Equal(MachineState.MissingInput, engine.Auto.Machine(smelter));
        }
    }
}
