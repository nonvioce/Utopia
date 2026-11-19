using System;
using SimCore.Components;
using SimCore.Infra;
using ArchetypeId = SimCore.World.ArchetypeId;
using EcsWorld = SimCore.World.World;
using Xunit;

namespace SimCore.Tests.Infra
{
    /// <summary>
    /// ECS 存储测试(02 §2.7):spawn/迁移/查询顺序/generation 防悬垂。
    /// 查询顺序 = archetype id 升序 → 存储行序(确定性遍历纪律)。
    /// </summary>
    public class EcsTests
    {
        private static (EcsWorld world, ArchetypeId posArch) NewWorld()
        {
            var world = new EcsWorld();
            ArchetypeId posArch = world.CreateArchetype(typeof(CompPosition), typeof(CompStats));
            return (world, posArch);
        }

        [Fact]
        public void Spawn与组件访问()
        {
            (EcsWorld world, ArchetypeId arch) = NewWorld();
            EntityId id = world.Spawn(arch);
            Assert.True(id.IsValid);
            Assert.True(world.Exists(id));
            Assert.True(world.Has<CompPosition>(id));
            Assert.False(world.Has<CompMovement>(id));

            ref CompPosition pos = ref world.Get<CompPosition>(id);
            pos.Cell = new Cell(3, 4);
            Assert.Equal(new Cell(3, 4), world.Get<CompPosition>(id).Cell);
            Assert.Equal(1, world.AliveCount);
        }

        [Fact]
        public void Add组件_跨archetype迁移()
        {
            (EcsWorld world, ArchetypeId arch) = NewWorld();
            EntityId a = world.Spawn(arch);
            world.Get<CompPosition>(a).Cell = new Cell(0, 0);
            EntityId b = world.Spawn(arch);
            world.Get<CompPosition>(b).Cell = new Cell(1, 1);

            // b 先加 CompMovement → 迁移到新 archetype;a 留在原 archetype
            world.Add(b, new CompMovement { PathRef = -1, Speed = Fp32.FromRatio(1, 5), Progress = Fp32.Zero });
            Assert.True(world.Has<CompMovement>(b));
            Assert.False(world.Has<CompMovement>(a));

            // 查询顺序:archetype id 升序(02 §2.7)——先算两个 archetype 的哈希再断言顺序
            ArchetypeId idA = world.CreateArchetype(typeof(CompPosition), typeof(CompStats));
            ArchetypeId idB = world.CreateArchetype(typeof(CompPosition), typeof(CompStats), typeof(CompMovement));
            Span<EntityId> buffer = stackalloc EntityId[4];
            int n = world.QueryInto<CompPosition, CompStats>(buffer);
            Assert.Equal(2, n);
            EntityId first = idA.Hash <= idB.Hash ? a : b;
            EntityId second = first == a ? b : a;
            Assert.Equal(first, buffer[0]);
            Assert.Equal(second, buffer[1]);

            // 迁移后组件值保留
            Assert.Equal(new Cell(1, 1), world.Get<CompPosition>(b).Cell);
            Assert.Equal(2, world.Count<CompPosition, CompStats>());
        }

        [Fact]
        public void Remove组件_值保留其余()
        {
            (EcsWorld world, ArchetypeId arch) = NewWorld();
            EntityId id = world.Spawn(arch);
            world.Get<CompStats>(id).Hp = Fp32.FromInt(42);
            world.Add(id, new CompMovement { PathRef = -1, Speed = Fp32.One, Progress = Fp32.Zero });
            Assert.True(world.Has<CompMovement>(id));

            world.Remove<CompMovement>(id);
            Assert.False(world.Has<CompMovement>(id));
            Assert.True(world.Has<CompStats>(id));
            Assert.Equal(Fp32.FromInt(42).Raw, world.Get<CompStats>(id).Hp.Raw);
        }

        [Fact]
        public void Despawn与generation防悬垂()
        {
            (EcsWorld world, ArchetypeId arch) = NewWorld();
            EntityId id = world.Spawn(arch);
            Assert.Equal(1, id.Generation);

            world.Despawn(id);
            Assert.False(world.Exists(id));   // 立即可见为不存在
            Assert.Equal(0, world.AliveCount);

            world.ReclaimDespawned();
            Assert.False(world.Exists(id));   // 回收后旧 ID 仍无效(generation 已 +1)

            EntityId next = world.Spawn(arch); // 槽位复用
            Assert.Equal(id.Index, next.Index);
            Assert.Equal(2, next.Generation);  // generation+1
            Assert.False(world.Exists(id));    // 旧 ID 不指向新实体
            Assert.True(world.Exists(next));
        }

        [Fact]
        public void swapRemove_末行实体行号更新()
        {
            (EcsWorld world, ArchetypeId arch) = NewWorld();
            EntityId a = world.Spawn(arch);
            EntityId b = world.Spawn(arch);
            EntityId c = world.Spawn(arch);
            world.Get<CompPosition>(a).Cell = new Cell(0, 0);
            world.Get<CompPosition>(b).Cell = new Cell(1, 0);
            world.Get<CompPosition>(c).Cell = new Cell(2, 0);

            world.Despawn(a); // a 在行 0:末行 c 移到行 0
            world.ReclaimDespawned();

            // 查询顺序:b(原行1→仍在行1)、c(移到行0)→ 实际行序 c,b
            Span<EntityId> buffer = stackalloc EntityId[4];
            int n = world.QueryInto<CompPosition, CompStats>(buffer);
            Assert.Equal(2, n);
            Assert.Equal(c, buffer[0]); // c 被 swap 到行 0
            Assert.Equal(b, buffer[1]);
            Assert.Equal(new Cell(2, 0), world.Get<CompPosition>(c).Cell); // 数据随行移动
        }

        [Fact]
        public void 无效实体访问抛异常()
        {
            (EcsWorld world, ArchetypeId arch) = NewWorld();
            EntityId id = world.Spawn(arch);
            world.Despawn(id);
            world.ReclaimDespawned();
            Assert.Throws<SimException>(() => world.Get<CompPosition>(id));
            Assert.Throws<SimException>(() => world.Spawn(new ArchetypeId(0xDEAD)));
        }
    }
}
