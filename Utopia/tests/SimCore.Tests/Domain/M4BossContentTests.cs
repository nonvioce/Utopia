using System;
using System.IO;
using SimCore.Components;
using SimCore.Content;
using SimCore.Domain.EntityCore;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>M4 官方内容:巨魔王、Boss 掉落、对话树与主线任务数据。</summary>
    public class M4BossContentTests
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
        public void 巨魔王_生成与掉落()
        {
            SimEngine engine = NewEngine();
            EntityId boss = engine.SpawnBoss(new Cell(10, 0));
            Assert.True(boss.IsValid);
            Assert.Equal(engine.Content.RaceIdOf("race:ogre_king"), engine.Entities.RaceOf(boss));
            Assert.True(engine.World.Has<CompLoot>(boss));
            Assert.True(engine.World.Has<CompAI>(boss));

            int lootDropped = 0;
            engine.Bus.Subscribe(EventIds.LootDropped, (in SimEvent _) => lootDropped++);
            Directed(engine, EventIds.DamageRequest, boss, engine.Player, Fp32.FromInt(9999),
                new DamagePayload(DamageType.True, 0));
            for (int i = 0; i < 3; i++) engine.Tick();
            Assert.False(engine.World.Exists(boss));
            Assert.Equal(1, lootDropped);
            Assert.True(engine.Items.GroundItemCount > 0);
        }

        [Fact]
        public void 主线任务与对话数据_引用完整()
        {
            SimEngine engine = NewEngine();
            Assert.True(engine.Content.TryGetQuest(8, out QuestDto town));
            Assert.Equal(QuestChain.Main, town.Chain);
            Assert.Single(town.Stages);
            Assert.Equal(QuestObjectiveType.Talk, town.Stages[0].Objectives[0].Type);

            Assert.True(engine.Content.TryGetQuest(9, out QuestDto farm));
            Assert.Equal(QuestObjectiveType.Collect, farm.Stages[0].Objectives[0].Type);

            Assert.True(engine.Content.TryGetQuest(10, out QuestDto boss));
            Assert.Equal(QuestObjectiveType.Kill, boss.Stages[0].Objectives[0].Type);
            Assert.NotEqual(0u, boss.Stages[0].Reward.PassiveId);
            Assert.True(engine.Content.TryGetPassive(boss.Stages[0].Reward.PassiveId, out PassiveDto talent));
            Assert.Equal(PassiveSourceKind.Boss, talent.SourceKind);

            Assert.True(engine.Content.TryGetDialogueByRole(2, out DialogueDto merchant));
            Assert.NotEmpty(merchant.Nodes);
            Assert.True(engine.Content.TryGetDialogueByRole(1, out DialogueDto farmer));
            Assert.NotEmpty(farmer.Nodes);
            Assert.True(engine.Content.TryGetDialogueByRole(3, out DialogueDto guard));
            Assert.NotEmpty(guard.Nodes);
        }
    }
}
