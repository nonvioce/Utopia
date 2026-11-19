using System;
using System.IO;
using SimCore.Components;
using SimCore.Domain.AICore;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>M4 任务队列:优先级排序与失败回滚(0x190/0x198)。</summary>
    public class M4TaskPriorityTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static SimEngine NewEngine(ulong seed = 20261030)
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

        [Fact]
        public void 任务队列_按优先级降序排列()
        {
            SimEngine engine = NewEngine();
            EntityId worker = engine.Monster;
            Assert.True(engine.World.Exists(worker));

            Directed(engine, EventIds.TaskAssignRequest, worker, engine.Player, Fp32.Zero,
                new TaskAssignPayload(TaskTypes.Gather, default, engine.Player, 10));
            Directed(engine, EventIds.TaskAssignRequest, worker, engine.Player, Fp32.Zero,
                new TaskAssignPayload(TaskTypes.Farm, default, engine.Player, 5));
            Directed(engine, EventIds.TaskAssignRequest, worker, engine.Player, Fp32.Zero,
                new TaskAssignPayload(TaskTypes.Combat, default, engine.Player, 20));

            ref CompTaskQueue queue = ref engine.World.Get<CompTaskQueue>(worker);
            Assert.Equal(3, queue.Count);
            Assert.Equal(20, queue.Priorities[0]);
            Assert.Equal(10, queue.Priorities[1]);
            Assert.Equal(5, queue.Priorities[2]);
            Assert.Equal(TaskTypes.Combat, (ushort)(queue.TaskRefs[0] >> 24));
            Assert.Equal(TaskTypes.Gather, (ushort)(queue.TaskRefs[1] >> 24));
            Assert.Equal(TaskTypes.Farm, (ushort)(queue.TaskRefs[2] >> 24));
        }

        [Fact]
        public void 任务队列_失败回滚并广播()
        {
            SimEngine engine = NewEngine();
            EntityId worker = engine.Monster;
            int completed = 0;
            bool success = true;
            engine.Bus.Subscribe(EventIds.TaskCompleted, (in SimEvent ev) =>
            {
                completed++;
                success = ev.Value.Raw != 0;
            });

            // 怪物没有自有地块 → Farm 任务必然失败。
            Directed(engine, EventIds.TaskAssignRequest, worker, engine.Player, Fp32.Zero,
                new TaskAssignPayload(TaskTypes.Farm, default, engine.Player, 50));
            Assert.Equal(1, engine.World.Get<CompTaskQueue>(worker).Count);

            for (int i = 0; i < 20 && engine.World.Get<CompTaskQueue>(worker).Count > 0; i++)
                engine.Tick();

            Assert.Equal(0, engine.World.Get<CompTaskQueue>(worker).Count);
            Assert.Equal(1, completed);
            Assert.False(success, "失败回滚应以 success=false 广播 0x198");
        }
    }
}
