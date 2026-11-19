using System;
using System.IO;
using SimCore.Infra;
using SimCore.World;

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
    }
}
