using System;
using System.IO;
using SimCore.Components;
using SimCore.Domain.AutoCore;
using SimCore.Domain.WorldCore;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>S 批新增用例共用的最小引擎/事件辅助(减少测试样板重复)。</summary>
    public static class TestSim
    {
        public static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        public static SimEngine NewEngine(ulong seed = 20261114,
            int playerX = 0, int playerY = 0, int monsterX = 40, int monsterY = 0,
            ushort race = 0, ushort cls = 0)
        {
            SimEngine engine = SimEngine.Create(DataDir(), seed);
            engine.StartNewGame(new Cell(playerX, playerY), new Cell(monsterX, monsterY), race, cls);
            return engine;
        }

        public static void Directed<T>(SimEngine engine, ushort type, EntityId target, EntityId source,
            in T payload) where T : unmanaged
        {
            engine.Arena.Reset();
            uint h = engine.Arena.Alloc(payload);
            engine.Bus.Publish(SimEvent.Directed(type, target, source, Fp32.Zero, h));
        }

        /// <summary>直接注册机器(绕过套件/知识;与 AutoLogicTests 同款)。</summary>
        public static uint PlaceMachine(SimEngine engine, Cell cell, string id)
        {
            ushort refId = engine.Content.MachineIdOf(id);
            Assert.NotEqual((ushort)0, refId);
            uint machine = engine.Auto.DebugAddMachine(refId, cell, engine.Player);
            Assert.NotEqual(0u, machine);
            return machine;
        }

        /// <summary>系统行为放置方块(actor=0:跳过材料/可达校验)。</summary>
        public static void PlaceBlock(SimEngine engine, Cell cell, ushort block)
        {
            engine.WorldCore.EnsureLoaded(cell);
            Directed(engine, EventIds.BlockChangeRequest, default, default,
                new BlockChangePayload(cell, block, BlockActions.Place, default));
            Assert.Equal(block, engine.WorldCore.GetBlock(cell));
        }

        /// <summary>翻转机括(命令当场生效;不推进 tick)。</summary>
        public static void ToggleMachine(SimEngine engine, uint machine)
            => Directed(engine, EventIds.MachineToggleRequest, engine.Player, engine.Player,
                new MachineTogglePayload(machine));

        /// <summary>玩家所在格。</summary>
        public static Cell PlayerCell(SimEngine engine)
            => engine.World.Get<CompPosition>(engine.Player).Cell;

        /// <summary>在玩家附近找一段连续草地(测试地图确定性生成,扫描结果稳定)。</summary>
        public static Cell FindGrassRun(SimEngine engine, int length)
        {
            for (int y = -8; y <= 8; y++)
            {
                for (int x = -20; x <= 20 - length; x++)
                {
                    bool ok = true;
                    for (int i = 0; i < length; i++)
                    {
                        Cell c = new Cell(x + i, y);
                        engine.WorldCore.EnsureLoaded(c);
                        if (engine.WorldCore.GetBlock(c) != BlockIds.Grass)
                        {
                            ok = false;
                            break;
                        }
                    }
                    if (ok) return new Cell(x, y);
                }
            }
            throw new InvalidOperationException("测试地图附近找不到连续草地(测试前提不成立)");
        }
    }
}
