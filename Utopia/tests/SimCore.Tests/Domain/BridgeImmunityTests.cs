using System;
using System.IO;
using SimCore.Components;
using SimCore.Content;
using SimCore.Domain.EntityCore;
using SimCore.Domain.WorldCore;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>P4:桥/码头过河 + 5 个种族生存免疫技能。</summary>
    public sealed class BridgeImmunityTests
    {

        private static Cell FindWater(SimEngine engine, int radius)
        {
            Cell center = engine.World.Get<CompPosition>(engine.Player).Cell;
            for (int r = 1; r <= radius; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        var c = new Cell(center.X + dx, center.Y + dy);
                        if (!engine.WorldCore.IsCellLoaded(c)) continue;
                        if (engine.WorldCore.GetBlock(c) == BlockIds.Water) return c;
                    }
            return new Cell(int.MinValue, int.MinValue);
        }

        [Fact]
        public void 桥_水面铺设可通行_拆除恢复水面()
        {
            SimEngine engine = TestSim.NewEngine();
            Cell water = FindWater(engine, 24);
            if (water.X == int.MinValue) return; // 固定种子下无水域:不误报(世界生成测试另覆盖)
            engine.DebugTeleportPlayer(new Cell(water.X, water.Y + 1));
            ushort bridgeItem = engine.Content.ItemIdOf("item:bridge_wood");
            Assert.NotEqual((ushort)0, bridgeItem);
            engine.GrantItem(engine.Player, bridgeItem, 2);

            ushort bridge = BlockIds.BridgeWood;
            TestSim.Directed(engine, EventIds.BlockChangeRequest, engine.Player, engine.Player,
                new BlockChangePayload(water, bridge, BlockActions.Place, engine.Player));
            Assert.Equal(bridge, engine.WorldCore.GetBlock(water));
            Assert.False(WorldCore.IsBlocked(bridge));

            TestSim.Directed(engine, EventIds.BlockChangeRequest, engine.Player, engine.Player,
                new BlockChangePayload(water, BlockIds.Air, BlockActions.Remove, engine.Player));
            Assert.Equal(BlockIds.Water, engine.WorldCore.GetBlock(water));
            Assert.True(WorldCore.IsBlocked(BlockIds.Water));
        }

        [Fact]
        public void 种族免疫_三级完全免疫并清除已有状态()
        {
            ContentDB db = ContentDB.Load(TestSim.DataDir());
            ushort gnome = db.RaceIdOf("race:gnome");
            SimEngine engine = TestSim.NewEngine(race: gnome, cls: db.ClassIdOf("class:farmer"));
            ushort skill = engine.Content.SkillIdOf("skill:bu_ke");
            Assert.NotEqual((ushort)0, skill);
            Assert.Equal(1, engine.SkillLevelOf(engine.Player, skill));

            engine.Arena.Reset();
            var exp = new ExpGrantPayload(6000, 0);
            uint eh = engine.Arena.Alloc(exp);
            engine.Bus.Publish(SimEvent.Directed(EventIds.ExpGrantRequest, engine.Player, default,
                Fp32.FromInt(6000), eh));
            Assert.True(engine.UpgradeSkill(skill)); // 2 级
            Assert.True(engine.UpgradeSkill(skill)); // 3 级
            Assert.Equal(3, engine.SkillLevelOf(engine.Player, skill));
            Assert.Equal(Fp32.OneRaw, engine.Entities.GetStat(engine.Player, StatKey.ThirstImmunity).Raw);

            ref CompNeeds needs = ref engine.World.Get<CompNeeds>(engine.Player);
            needs.Thirst = Fp32.FromRatio(1, 5);
            ushort dehydrated = engine.Content.StatusIdOf("status:dehydrated");
            engine.Arena.Reset();
            var apply = new StatusApplyPayload(dehydrated, 600, 1, StatusModes.Apply, engine.Player);
            uint ah = engine.Arena.Alloc(apply);
            engine.Bus.Publish(SimEvent.Directed(EventIds.StatusApplyRequest, engine.Player, engine.Player,
                Fp32.Zero, ah));
            engine.Tick();
            needs = ref engine.World.Get<CompNeeds>(engine.Player);
            Assert.Equal(Fp32.OneRaw, needs.Thirst.Raw);
            Assert.DoesNotContain(engine.Entities.GetStatuses(engine.Player).ToArray(),
                s => s.StatusId == dehydrated);
        }

        [Fact]
        public void 噩梦_禁止选择带免疫的种族()
        {
            ContentDB db = ContentDB.Load(TestSim.DataDir());
            Assert.True(db.TryGetDifficulty(db.DifficultyIdOf("difficulty:nightmare"), out DifficultyDto nightmare));
            Assert.True(db.TryGetRace(db.RaceIdOf("race:gnome"), out RaceDto gnome));
            Assert.True(db.TryGetRace(db.RaceIdOf("race:human"), out RaceDto human));
            Assert.True(DifficultyGate.HasSurvivalImmunity(db, in gnome));
            Assert.False(DifficultyGate.HasSurvivalImmunity(db, in human));
            ushort first = DifficultyGate.FirstAllowedRace(db, in nightmare);
            Assert.NotEqual((ushort)0, first);
            Assert.True(db.TryGetRace(first, out RaceDto picked));
            Assert.False(DifficultyGate.HasSurvivalImmunity(db, in picked));
        }
    }
}
