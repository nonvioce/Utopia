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
    /// <summary>S 批:统一技能表、等级/费用/上限、天赋点、三选一、洗点、主动槽。</summary>
    public sealed class SkillTalentTests
    {
        private static void GrantExp(SimEngine engine, int exp)
        {
            engine.Arena.Reset();
            var payload = new ExpGrantPayload(exp, 0);
            uint h = engine.Arena.Alloc(payload);
            engine.Bus.Publish(SimEvent.Directed(EventIds.ExpGrantRequest, engine.Player, default,
                Fp32.FromInt(exp), h));
        }

        [Fact]
        public void 统一技能表_被动与主动同一句柄空间()
        {
            SimEngine engine = TestSim.NewEngine();
            ushort passive = engine.Content.SkillIdOf("passive:human_tenacity");
            ushort active = engine.Content.SkillIdOf("skill:qin_geng");
            Assert.NotEqual((ushort)0, passive);
            Assert.NotEqual((ushort)0, active);
            Assert.NotEqual(passive, active);
            Assert.True(engine.Content.TryGetSkill(passive, out SkillDto p));
            Assert.Equal(SkillKind.Passive, p.Kind);
            Assert.True(engine.Content.TryGetSkill(active, out SkillDto a));
            Assert.Equal(SkillKind.Active, a.Kind);
        }

        [Fact]
        public void 升级_费用一二四_受基础上限约束()
        {
            SimEngine engine = TestSim.NewEngine();
            ushort skill = engine.Content.SkillIdOf("passive:econ_caravan"); // 未拥有的一般被动
            Assert.True(engine.GrantSkill(skill));
            Assert.Equal(1, engine.SkillLevelOf(engine.Player, skill));
            Assert.Equal(1, engine.TalentPoints);

            // 升 2 级花 1 点
            Assert.True(engine.UpgradeSkill(skill));
            Assert.Equal(2, engine.SkillLevelOf(engine.Player, skill));
            Assert.Equal(0, engine.TalentPoints);
            Assert.Equal(1, engine.TalentSpent);

            // 升 3 级需要 2 点:点数不足拒绝,等级不变
            Assert.False(engine.UpgradeSkill(skill));
            Assert.Equal(2, engine.SkillLevelOf(engine.Player, skill));

            // 升到 5 级补 4 点,再升 3 级;基础上限 3,不能继续
            GrantExp(engine, 6000);
            Assert.True(engine.TalentPoints >= 4);
            Assert.True(engine.UpgradeSkill(skill));
            Assert.Equal(3, engine.SkillLevelOf(engine.Player, skill));
            Assert.False(engine.UpgradeSkill(skill));
        }

        [Fact]
        public void 被动等级缩放_属性随等级提升()
        {
            SimEngine engine = TestSim.NewEngine();
            ushort skill = engine.Content.SkillIdOf("passive:econ_caravan"); // hp_max +12
            Assert.True(engine.GrantSkill(skill));
            Fp32 hp1 = engine.Entities.GetStat(engine.Player, StatKey.MaxHp);
            Assert.True(engine.UpgradeSkill(skill));
            Fp32 hp2 = engine.Entities.GetStat(engine.Player, StatKey.MaxHp);
            Assert.True(hp2.Raw > hp1.Raw, "2 级被动的 hp_max 加成应高于 1 级");
        }

        [Fact]
        public void 五级触发三选一_同种子同候选_选择后入书()
        {
            SimEngine a = TestSim.NewEngine(777);
            SimEngine b = TestSim.NewEngine(777);
            GrantExp(a, 6000);
            GrantExp(b, 6000);
            Assert.True(a.Entities.LevelOf(a.Player) >= 5,
                $"expected level>=5, got level={a.Entities.LevelOf(a.Player)} exp={a.Entities.ExpOf(a.Player)} points={a.TalentPoints}");
            Assert.Equal(5, a.PendingTalentDraft);
            Assert.Equal(5, b.PendingTalentDraft);
            Assert.Equal(3, a.TalentDraftChoices.Count);
            Assert.Equal(a.TalentDraftChoices[0], b.TalentDraftChoices[0]);
            Assert.Equal(a.TalentDraftChoices[1], b.TalentDraftChoices[1]);
            Assert.Equal(a.TalentDraftChoices[2], b.TalentDraftChoices[2]);

            ushort chosen = (ushort)a.TalentDraftChoices[0];
            Assert.True(a.ChooseTalentDraft(0));
            Assert.Equal(0, a.PendingTalentDraft);
            Assert.Equal(1, a.SkillLevelOf(a.Player, chosen));
        }

        [Fact]
        public void 跳过三选一_换一天赋点()
        {
            SimEngine engine = TestSim.NewEngine();
            GrantExp(engine, 6000);
            int before = engine.TalentPoints;
            Assert.True(engine.SkipTalentDraft());
            Assert.Equal(before + 1, engine.TalentPoints);
            Assert.Equal(0, engine.PendingTalentDraft);
        }

        [Fact]
        public void 金币洗点_等级归一与点数返还()
        {
            SimEngine engine = TestSim.NewEngine();
            ushort skill = engine.Content.SkillIdOf("passive:econ_caravan");
            Assert.True(engine.GrantSkill(skill));
            Assert.True(engine.UpgradeSkill(skill));
            Assert.Equal(1, engine.TalentSpent);
            int cost = engine.RespecCost;
            Assert.True(cost > 0);
            Assert.True(engine.Items.Count(engine.Player, engine.Content.ItemIdOf("item:gold")) >= cost);
            Assert.True(engine.RespecSkills());
            Assert.Equal(1, engine.SkillLevelOf(engine.Player, skill));
            Assert.Equal(0, engine.TalentSpent);
        }

        [Fact]
        public void 主动槽_只有两个_可配置可清空()
        {
            SimEngine engine = TestSim.NewEngine();
            ushort a = engine.Content.SkillIdOf("skill:qin_geng");
            ushort b = engine.Content.SkillIdOf("skill:shou_huo");
            Assert.True(engine.SetActiveSkill(0, a));
            Assert.True(engine.SetActiveSkill(1, b));
            Assert.Equal(a, engine.ActiveSkillAt(0));
            Assert.Equal(b, engine.ActiveSkillAt(1));
            Assert.False(engine.SetActiveSkill(2, a)); // 非法槽位
            Assert.True(engine.SetActiveSkill(0, 0));  // 清空
            Assert.Equal((ushort)0, engine.ActiveSkillAt(0));
        }
    }
}
