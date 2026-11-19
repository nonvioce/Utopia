using System;
using System.IO;
using SimCore.Components;
using SimCore.Content;
using SimCore.Domain.EntityCore;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>
    /// 被动属性消费点(M6 补线):hp_regen/mp_regen 每秒回复、cooldown_mult/cost_mult 乘算。
    /// 默认值(0 / 1)不改变旧行为,内容只在显式给了属性时才生效。
    /// </summary>
    public class M6PassiveHooksTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static SimEngine NewEngine(ulong seed = 424242)
        {
            SimEngine engine = SimEngine.Create(DataDir(), seed);
            engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
            return engine;
        }

        /// <summary>0x103 挂接被动(走正常请求链路,触发属性重编译)。</summary>
        private static void GrantPassive(SimEngine engine, string passiveId)
        {
            uint refId = engine.Content.PassiveIdOf(passiveId);
            Assert.NotEqual(0u, refId);
            engine.Arena.Reset();
            var payload = new PassiveChangePayload(refId, 0, (byte)PassiveSourceKind.Talent);
            uint h = engine.Arena.Alloc(payload);
            engine.Bus.Publish(SimEvent.Directed(EventIds.PassiveChangeRequest, engine.Player, engine.Player,
                Fp32.Zero, h));
        }

        [Fact]
        public void 回血被动_每秒回复且封顶最大生命()
        {
            // 对照组:同种子同指令,仅 B 挂 hp_regen 0.6/s 的被动(怪物伤害两边一致)
            SimEngine a = NewEngine();
            SimEngine b = NewEngine();
            GrantPassive(b, "passive:gather_tireless");

            a.World.Get<CompStats>(a.Player).Hp = Fp32.FromInt(50);
            b.World.Get<CompStats>(b.Player).Hp = Fp32.FromInt(50);
            for (int i = 0; i < 30; i++) { a.Tick(); b.Tick(); }

            Fp32 healed = b.World.Get<CompStats>(b.Player).Hp - a.World.Get<CompStats>(a.Player).Hp;
            // 0.6/s 折算到每 tick 有量化误差,允许 ±1 tick 的量级
            Assert.InRange(healed.Raw, Fp32.FromRatio(3, 5).Raw - 300, Fp32.FromRatio(3, 5).Raw + 300);

            // 封顶:贴满血再 tick,不越界
            ref CompStats stats = ref b.World.Get<CompStats>(b.Player);
            Fp32 maxHp = b.Entities.GetMaxHp(b.Player);
            stats.Hp = maxHp - Fp32.FromRatio(1, 10);
            for (int i = 0; i < 30; i++) b.Tick();
            Assert.True(stats.Hp.Raw <= maxHp.Raw);
        }

        [Fact]
        public void 无回血被动_生命不自然恢复()
        {
            SimEngine engine = NewEngine();
            ref CompStats stats = ref engine.World.Get<CompStats>(engine.Player);
            stats.Hp = Fp32.FromInt(50);
            Fp32 before = stats.Hp;
            for (int i = 0; i < 60; i++) engine.Tick();
            // 默认 hp_regen = 0:生命只会被伤害压低,绝不会回升
            Assert.True(stats.Hp.Raw <= before.Raw);
        }

        [Fact]
        public void 冷却倍率_乘算生效()
        {
            // A:无被动;B:挂 tech_tinkerer(cooldown ×0.88)。同种子同指令,仅倍率不同。
            SimEngine a = NewEngine();
            SimEngine b = NewEngine();
            GrantPassive(b, "passive:tech_tinkerer");

            foreach (SimEngine e in new[] { a, b })
            {
                Assert.True(e.GrantSkill(e.Content.SkillIdOf("skill:fei_shi")));
                Assert.True(e.SetActiveSkill(0, e.Content.SkillIdOf("skill:fei_shi")));
                e.EnqueueCommand(new SimCommand(CommandIds.BasicAttack, e.Player, (int)e.Monster.Value, 0));
                e.Tick();
                e.EnqueueCommand(new SimCommand(CommandIds.CastSkill, e.Player, 0, 0)); // 槽 0 = 飞石,冷却 90
                e.Tick();
            }

            ref CompSkills sa = ref a.World.Get<CompSkills>(a.Player);
            ref CompSkills sb = ref b.World.Get<CompSkills>(b.Player);
            int ia = BookIndex(sa, a.Content.SkillIdOf("skill:fei_shi"));
            int ib = BookIndex(sb, b.Content.SkillIdOf("skill:fei_shi"));
            Assert.True(ia >= 0 && ib >= 0);
            Assert.True(sa.Slots[ia].ReadyTick > 0, "A 应成功施法");
            Assert.True(sb.Slots[ib].ReadyTick > 0, "B 应成功施法");

            // 90 → round(90 × 0.88) = 79:就绪时刻差 11 tick
            Assert.Equal(11L, (long)sa.Slots[ia].ReadyTick - (long)sb.Slots[ib].ReadyTick);
        }

        private static int BookIndex(in CompSkills skills, ushort skillRef)
        {
            for (int i = 0; i < skills.Count; i++)
                if (skills.Slots[i].SkillRef == skillRef) return i;
            return -1;
        }

        [Fact]
        public void 蓝耗倍率_乘算生效()
        {
            SimEngine a = NewEngine();
            SimEngine b = NewEngine();
            GrantPassive(b, "passive:tech_efficient_cast"); // cost_mod ×0.9

            Fp32 beforeA = a.World.Get<CompStats>(a.Player).Mp;
            Fp32 beforeB = b.World.Get<CompStats>(b.Player).Mp;

            foreach (SimEngine e in new[] { a, b })
            {
                Assert.True(e.GrantSkill(e.Content.SkillIdOf("skill:fei_shi")));
                Assert.True(e.SetActiveSkill(0, e.Content.SkillIdOf("skill:fei_shi")));
                e.EnqueueCommand(new SimCommand(CommandIds.BasicAttack, e.Player, (int)e.Monster.Value, 0));
                e.Tick();
                e.EnqueueCommand(new SimCommand(CommandIds.CastSkill, e.Player, 0, 0));
                e.Tick();
            }

            // 飞石蓝耗 2 → 2 × 0.9 = 1.8(Q16.16 量化后按同式折算)
            Assert.Equal(Fp32.FromInt(2).Raw, (beforeA - a.World.Get<CompStats>(a.Player).Mp).Raw);
            Assert.Equal((Fp32.FromInt(2) * Fp32.FromRatio(9, 10)).Raw,
                (beforeB - b.World.Get<CompStats>(b.Player).Mp).Raw);
        }

        [Fact]
        public void 开档额外被动_挂上两个且重开不累积()
        {
            SimEngine engine = NewEngine(); // 默认 human + farmer
            int baseCount = engine.Entities.GetPassives(engine.Player).Length;
            Assert.Equal(3, baseCount); // tenacity + last_stand + green_thumb

            uint a = engine.Content.PassiveIdOf("passive:gather_keen_eye");
            uint b = engine.Content.PassiveIdOf("passive:tech_tinkerer");
            Assert.NotEqual(0u, a);
            Assert.NotEqual(0u, b);

            // 同一引擎上重开(主菜单"再开一档"路径):被动必须是新种族/职业 + 2 个自选
            ushort dwarf = engine.Content.RaceIdOf("race:dwarf");
            ushort farmer = engine.Content.ClassIdOf("class:farmer");
            engine.StartNewGame(new Cell(0, 0), new Cell(1, 0), dwarf, farmer);
            engine.GrantPassive(engine.Player, a);
            engine.GrantPassive(engine.Player, b);

            ReadOnlySpan<uint> owned = engine.Entities.GetPassives(engine.Player);
            Assert.Equal(5, owned.Length); // 矮人 1 + 不冷技能 1 + 农夫 1 + 自选 2
            bool hasA = false, hasB = false;
            for (int i = 0; i < owned.Length; i++)
            {
                if (owned[i] == a) hasA = true;
                if (owned[i] == b) hasB = true;
            }
            Assert.True(hasA);
            Assert.True(hasB);

            // 重复授予同一被动 = 静默去重(不占槽位)
            engine.GrantPassive(engine.Player, a);
            Assert.Equal(5, engine.Entities.GetPassives(engine.Player).Length);

            // 存档往返:被动列表不翻倍
            string root = Path.Combine(Path.GetTempPath(), "simcore_passive_" + Guid.NewGuid().ToString("N"));
            try
            {
                SimEngine saver = SimEngine.Create(DataDir(), 777, root);
                saver.StartNewGame(new Cell(0, 0), new Cell(1, 0), dwarf, farmer);
                saver.GrantPassive(saver.Player, a);
                saver.GrantPassive(saver.Player, b);
                Assert.Equal(5, saver.Entities.GetPassives(saver.Player).Length);
                Assert.True(saver.SaveGame(1));

                SimEngine loader = SimEngine.Create(DataDir(), 777, root);
                Assert.True(loader.LoadGame(1));
                Assert.Equal(5, loader.Entities.GetPassives(loader.Player).Length);
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        }
    }
}
