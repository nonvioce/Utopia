using System;
using System.Diagnostics;
using System.IO;
using SimCore.Components;
using SimCore.Content;
using SimCore.Domain.AICore;
using SimCore.Domain.AutoCore;
using SimCore.Domain.EntityCore;
using SimCore.Domain.FarmCore;
using SimCore.Domain.ItemCore;
using SimCore.Domain.MoralityCore;
using SimCore.Domain.QuestCore;
using SimCore.Domain.WorldCore;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>M3 后期自动化:机器/能源/管道/农场机/刷怪塔/逻辑/小队/劳动/性能。</summary>
    [Collection("PerfSerial")]
    public class M3IntegrationTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static SimEngine NewEngine(ulong seed = 20261023)
        {
            SimEngine engine = SimEngine.Create(DataDir(), seed);
            engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
            return engine;
        }

        private static void Directed<T>(SimEngine engine, ushort type, EntityId target, EntityId source,
            Fp32 value, in T payload) where T : unmanaged
        {
            engine.Arena.Reset();
            uint h = engine.Arena.Alloc(payload);
            engine.Bus.Publish(SimEvent.Directed(type, target, source, value, h));
        }

        private static Cell[] FindGrassCells(SimEngine engine, Cell center, int n, int radius = 8)
        {
            var found = new Cell[n];
            int count = 0;
            for (int r = 1; r <= radius && count < n; r++)
            {
                for (int dy = -r; dy <= r && count < n; dy++)
                {
                    for (int dx = -r; dx <= r && count < n; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        var c = new Cell(center.X + dx, center.Y + dy);
                        if (!engine.WorldCore.IsCellLoaded(c)) continue;
                        if (engine.WorldCore.NaturalBase(c) != BlockIds.Grass) continue;
                        if (engine.WorldCore.GetBlock(c) != BlockIds.Grass) continue;
                        if (engine.Auto.IsMachineCell(c)) continue;
                        if (engine.FarmPlots.PlotIdAtCell(c) != 0) continue;
                        found[count++] = c;
                    }
                }
            }
            Assert.Equal(n, count);
            return found;
        }

        private static void KillMonster(SimEngine engine)
        {
            Directed(engine, EventIds.DamageRequest, engine.Monster, default, Fp32.FromInt(9999),
                new DamagePayload(DamageType.True, 0));
            engine.Tick();
        }

        private static uint Place(SimEngine engine, EntityId actor, Cell cell, string machineId)
        {
            ushort machine = engine.Content.MachineIdOf(machineId);
            Assert.NotEqual((ushort)0, machine);
            int before = engine.Auto.MachineCount;
            Directed(engine, EventIds.MachinePlaceRequest, actor, actor, Fp32.Zero,
                new MachinePlacePayload(machine, cell, 0));
            Assert.Equal(before + 1, engine.Auto.MachineCount);
            return engine.Auto.MachineIdAtCell(cell);
        }

        private static ushort MachineRefOf(SimEngine engine, string id)
        {
            ushort h = engine.Content.MachineIdOf(id);
            if (h == 0) throw new Xunit.Sdk.XunitException("机器不存在:" + id);
            return h;
        }

        [Fact]
        public void 机器_放置耗套件_能源供电_加工投料取货()
        {
            SimEngine engine = NewEngine();
            KillMonster(engine);
            Cell center = engine.World.Get<CompPosition>(engine.Player).Cell;
            Cell[] cells = FindGrassCells(engine, center, 2, 3);
            engine.World.Get<CompPosition>(engine.Player).Cell = cells[0];
            ushort kit = engine.Content.ItemIdOf("item:machine_kit");
            engine.GrantItem(engine.Player, kit, 4);
            ushort ore = engine.Content.ItemIdOf("item:stone_ore");
            engine.GrantItem(engine.Player, ore, 4);

            uint smelter = Place(engine, engine.Player, cells[0], "machine:smelter");
            for (int i = 0; i < 10; i++) engine.Tick();
            Assert.Equal(MachineState.MissingInput, engine.Auto.Machine(smelter));

            Directed(engine, EventIds.MachineInsertRequest, engine.Player, engine.Player, Fp32.Zero,
                new MachineIoPayload(smelter, ore, 2));
            for (int i = 0; i < 100; i++) engine.Tick();
            Assert.Equal(2, engine.Items.Count(engine.Player, ore)); // 4 持有,2 投料
            Assert.True(engine.Auto.OutputCount(smelter) > 0);
            Assert.True(engine.Auto.TryGetOutput(smelter, 0, out ushort iron, out int qty));
            Assert.Equal(engine.Content.ItemIdOf("item:iron_ingot"), iron);
            Directed(engine, EventIds.MachineExtractRequest, engine.Player, engine.Player, Fp32.Zero,
                new MachineIoPayload(smelter, iron, qty));
            Assert.True(engine.Items.Count(engine.Player, iron) > 0);
        }

        [Fact]
        public void 管道_加工机输出自动送入下游装配机()
        {
            SimEngine engine = NewEngine();
            KillMonster(engine);
            Cell center = engine.World.Get<CompPosition>(engine.Player).Cell;
            Cell[] cells = FindGrassCells(engine, center, 4, 4);
            engine.World.Get<CompPosition>(engine.Player).Cell = cells[0];
            ushort kit = engine.Content.ItemIdOf("item:machine_kit");
            engine.GrantItem(engine.Player, kit, 8);
            uint smelter = Place(engine, engine.Player, cells[0], "machine:smelter");
            uint pipe = Place(engine, engine.Player, cells[2], "machine:pipe");
            uint assembler = Place(engine, engine.Player, cells[3], "machine:assembler");
            // 显式连接管道与两端
            Directed(engine, EventIds.NetworkConnectRequest, engine.Player, engine.Player, Fp32.Zero,
                new NetworkConnectPayload(smelter, pipe, NetworkKinds.Pipe));
            Directed(engine, EventIds.NetworkConnectRequest, engine.Player, engine.Player, Fp32.Zero,
                new NetworkConnectPayload(pipe, assembler, NetworkKinds.Pipe));
            ushort ore = engine.Content.ItemIdOf("item:stone_ore");
            ushort wood = engine.Content.ItemIdOf("item:wood");
            engine.GrantItem(engine.Player, ore, 4);
            engine.GrantItem(engine.Player, wood, 4);
            Directed(engine, EventIds.MachineInsertRequest, engine.Player, engine.Player, Fp32.Zero,
                new MachineIoPayload(smelter, ore, 4));
            Directed(engine, EventIds.MachineInsertRequest, engine.Player, engine.Player, Fp32.Zero,
                new MachineIoPayload(assembler, wood, 4));
            for (int i = 0; i < 300; i++) engine.Tick();
            Assert.True(engine.Auto.OutputCount(assembler) > 0, "管道应把铁锭送入装配机并产出铁剑");
            Assert.True(engine.Auto.TryGetOutput(assembler, 0, out ushort output, out _));
            Assert.Equal(engine.Content.ItemIdOf("item:iron_sword"), output);
        }

        [Fact]
        public void 逻辑_开关驱动指示灯()
        {
            SimEngine engine = NewEngine();
            KillMonster(engine);
            Cell center = engine.World.Get<CompPosition>(engine.Player).Cell;
            Cell[] cells = FindGrassCells(engine, center, 2, 3);
            engine.World.Get<CompPosition>(engine.Player).Cell = cells[0];
            engine.GrantItem(engine.Player, engine.Content.ItemIdOf("item:machine_kit"), 4);
            uint sw = Place(engine, engine.Player, cells[0], "machine:logic_switch");
            uint lamp = Place(engine, engine.Player, cells[1], "machine:logic_lamp");
            Directed(engine, EventIds.NetworkConnectRequest, engine.Player, engine.Player, Fp32.Zero,
                new NetworkConnectPayload(sw, lamp, NetworkKinds.Logic));
            engine.Tick();
            Assert.Equal(MachineState.Idle, engine.Auto.Machine(lamp));
            Directed(engine, EventIds.MachineToggleRequest, engine.Player, engine.Player, Fp32.Zero,
                new MachineTogglePayload(sw));
            engine.Tick();
            Assert.Equal(MachineState.Working, engine.Auto.Machine(lamp));
        }

        [Fact]
        public void 存档_机器缓冲与网络往返()
        {
            string saveRoot = Path.Combine(Path.GetTempPath(), "simcore_m3_save_" + Guid.NewGuid().ToString("N"));
            try
            {
                SimEngine engine = SimEngine.Create(DataDir(), 20261023, saveRoot);
                engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
                KillMonster(engine);
                Cell center = engine.World.Get<CompPosition>(engine.Player).Cell;
                Cell[] cells = FindGrassCells(engine, center, 2, 3);
                engine.World.Get<CompPosition>(engine.Player).Cell = cells[0];
                engine.GrantItem(engine.Player, engine.Content.ItemIdOf("item:machine_kit"), 4);
                uint smelter = Place(engine, engine.Player, cells[0], "machine:smelter");
                ushort ore = engine.Content.ItemIdOf("item:stone_ore");
                engine.GrantItem(engine.Player, ore, 2);
                Directed(engine, EventIds.MachineInsertRequest, engine.Player, engine.Player, Fp32.Zero,
                    new MachineIoPayload(smelter, ore, 2));
                Assert.True(engine.SaveGame(1));
                Assert.True(engine.LoadGame(1));
                Assert.Equal(1, engine.Auto.MachineCount);
                Assert.True(engine.Auto.TryGetMachine(smelter, out MachineView view));
                Assert.Equal(MachineState.Idle, view.State);
                Assert.Equal(1, engine.Auto.InputCount(smelter));
            }
            finally
            {
                if (Directory.Exists(saveRoot)) Directory.Delete(saveRoot, true);
            }
        }

        [Fact]
        public void 农业机_自动浇水收获作物()
        {
            SimEngine engine = NewEngine();
            KillMonster(engine);
            Cell center = engine.World.Get<CompPosition>(engine.Player).Cell;
            Cell cropCell = FindGrassCells(engine, center, 1, 3)[0];
            engine.World.Get<CompPosition>(engine.Player).Cell = cropCell;
            ushort seed = engine.Content.ItemIdOf("item:wheat_seed");
            engine.GrantItem(engine.Player, seed, 1);
            Directed(engine, EventIds.PlantRequest, engine.Player, engine.Player, Fp32.Zero,
                new PlantPayload(cropCell, seed));
            Assert.NotEqual(0, engine.FarmPlots.PlotIdAtCell(cropCell));

            Cell irrCell = FindGrassCells(engine, cropCell, 1, 3)[0];
            engine.Auto.DebugAddMachine(
                engine.Content.MachineIdOf("machine:irrigator"), irrCell, engine.Player);
            engine.DebugFarmAdvance(50000);
            Assert.True(engine.Items.Count(engine.Player, engine.Content.ItemIdOf("item:wheat")) > 0,
                "灌溉机应自动收获并入库");
        }

        [Fact]
        public void 刷怪塔_夜间生成()
        {
            SimEngine engine = NewEngine();
            KillMonster(engine);
            Cell center = engine.World.Get<CompPosition>(engine.Player).Cell;
            Cell spawnCell = FindGrassCells(engine, center, 1, 4)[0];
            engine.Auto.DebugAddMachine(
                engine.Content.MachineIdOf("machine:goblin_spawner"), spawnCell, engine.Player);
            int before = engine.World.AliveCount;
            engine.DebugFarmAdvance(25000);
            Assert.True(engine.World.AliveCount > before, "夜间刷怪塔应生成怪物");
        }

        [Fact]
        public void AI_宠物任务队列与小队指令()
        {
            SimEngine engine = NewEngine();
            KillMonster(engine);
            Cell center = engine.World.Get<CompPosition>(engine.Player).Cell;
            EntityId pet = engine.SpawnMonster(new Cell(center.X + 2, center.Y));
            Assert.True(pet.IsValid);
            engine.World.Add(pet, new CompTaming { Tameness = Fp32.One, Tamer = engine.Player, EscapeCooldown = 0 });

            Directed(engine, EventIds.TaskAssignRequest, pet, engine.Player, Fp32.Zero,
                new TaskAssignPayload(TaskTypes.Farm, engine.Player, engine.Player));
            Assert.Equal(TaskTypes.Farm, engine.AI.FirstTask(pet));

            Directed(engine, EventIds.SquadOrderRequest, pet, engine.Player, Fp32.Zero,
                new SquadOrderPayload(2, default));
            Assert.Equal(2, engine.AI.SquadOrder(pet));
            Assert.Equal(engine.Player, engine.AI.SquadLeader(pet));
        }

        [Fact]
        public void 存档_宠物任务与小队指令往返()
        {
            string saveRoot = Path.Combine(Path.GetTempPath(), "simcore_m3_ai_" + Guid.NewGuid().ToString("N"));
            try
            {
                SimEngine engine = SimEngine.Create(DataDir(), 20261023, saveRoot);
                engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
                KillMonster(engine);
                Cell center = engine.World.Get<CompPosition>(engine.Player).Cell;
                EntityId pet = engine.SpawnMonster(new Cell(center.X + 2, center.Y));
                engine.World.Add(pet, new CompTaming { Tameness = Fp32.One, Tamer = engine.Player, EscapeCooldown = 0 });
                if (engine.World.Has<CompDespawnRule>(pet)) engine.World.Remove<CompDespawnRule>(pet);
                Directed(engine, EventIds.TaskAssignRequest, pet, engine.Player, Fp32.Zero,
                    new TaskAssignPayload(TaskTypes.Farm, engine.Player, engine.Player));
                Directed(engine, EventIds.SquadOrderRequest, pet, engine.Player, Fp32.Zero,
                    new SquadOrderPayload(2, default));

                Assert.True(engine.SaveGame(1));
                Assert.True(engine.LoadGame(1));
                Assert.Equal(TaskTypes.Farm, engine.AI.FirstTask(pet));
                Assert.Equal(2, engine.AI.SquadOrder(pet));
                Assert.Equal(engine.Player, engine.AI.SquadLeader(pet));
            }
            finally
            {
                if (Directory.Exists(saveRoot)) Directory.Delete(saveRoot, true);
            }
        }

        [Fact]
        [Trait("Category", "Perf")]
        public void 性能_一万机器批量tick不破预算()
        {
            SimEngine engine = NewEngine();
            KillMonster(engine);
            // 直接注册 10000 台机器(自检/压测口),排成 100×100;全部为加工机,无输入→空闲
            ushort smelter = MachineRefOf(engine, "machine:smelter");
            for (int y = 0; y < 100; y++)
                for (int x = 0; x < 100; x++)
                    engine.Auto.DebugAddMachine(smelter, new Cell(200 + x, 200 + y));
            Assert.Equal(10000, engine.Auto.MachineCount);

            // 图重建一次后,测 10 个 tick 的平均耗时(机器无投料,主要走批处理/状态机)
            engine.Auto.BeginTick(engine.TickCount);
            engine.Auto.Tick();
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < 10; i++)
            {
                engine.Tick();
            }
            sw.Stop();
            double avgMs = sw.Elapsed.TotalMilliseconds / 10.0;
            Assert.True(avgMs < 8.0, $"10000 机器平均 tick {avgMs:F2}ms 超过 QA-PERF-003 预算 8ms");
        }
    }
}
