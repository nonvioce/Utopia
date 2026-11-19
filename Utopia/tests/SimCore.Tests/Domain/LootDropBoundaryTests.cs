using System;
using System.IO;
using SimCore.Components;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// 掉落链路边界回归(CA2014):CombatCore 的 sub 缓冲已从 for 内移到循环外,
    /// 这里把 CompLoot 填到容量上界(8 张掉落表)后击杀,验证循环跑满仍不炸栈且掉落数正确。
    /// </summary>
    public class LootDropBoundaryTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        [Fact]
        public void 掉落_八张表上界_不抛栈溢出且掉落条数正确()
        {
            SimEngine engine = SimEngine.Create(DataDir(), 20261109);
            engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));

            // 击杀者用怪物而不是玩家:玩家带难度 loot_bonus,会按 drop_rate 额外重滚,
            // 这里需要确定的 8 条结果。
            EntityId victim = engine.SpawnBoss(new Cell(10, 0));
            EntityId killer = engine.SpawnBoss(new Cell(11, 0));
            Assert.True(engine.World.Has<CompLoot>(victim));

            // 循环上界 = Buf8<uint>.Capacity = 8:填满 8 张"每次 Roll 只产 1 条结果"的表。
            uint table = engine.Content.LootTableIdOf("loot:amber_vein");
            Assert.NotEqual(0u, table);
            ref CompLoot loot = ref engine.World.Get<CompLoot>(victim);
            for (int i = 0; i < Buf8<uint>.Capacity; i++) loot.DropTableRefs[i] = table;
            loot.Count = Buf8<uint>.Capacity;

            int dropped = -1;
            engine.Bus.Subscribe(EventIds.LootDropped, (in SimEvent ev) =>
                dropped = engine.Arena.GetRef<DropListPayload>(ev.Payload).Count);

            engine.Arena.Reset();
            uint h = engine.Arena.Alloc(new DamagePayload(DamageType.True, 0));
            engine.Bus.Publish(SimEvent.Directed(EventIds.DamageRequest, victim, killer, Fp32.FromInt(9999), h));
            for (int i = 0; i < 3; i++) engine.Tick();

            Assert.False(engine.World.Exists(victim));
            // 正好填满 Buf8<DropItem> 容量:8 张表 × 1 条结果 = 8 条(边界值)。
            Assert.Equal(Buf8<DropItem>.Capacity, dropped);
            Assert.True(engine.Items.GroundItemCount > 0);
        }
    }
}
