using System;
using System.Collections.Generic;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Domain.EntityCore;
using DomainItem = SimCore.Domain.ItemCore;

namespace SimCore.World
{
    /// <summary>
    /// 统一技能/天赋的引擎级入口(S 批):桥按这些方法访问,不直接摸组件。
    /// 金币洗点在这里扣钱,噩梦难度在这里拒绝。
    /// </summary>
    public sealed partial class SimEngine
    {
        /// <summary>玩家当前技能等级(未拥有 = 0)。</summary>
        public int SkillLevelOf(EntityId entity, ushort skillRef)
            => _entityCore.SkillLevelOf(entity, skillRef);

        /// <summary>玩家未花天赋点。</summary>
        public int TalentPoints => _entityCore.TalentPointsOf(Player);

        /// <summary>玩家已花天赋点。</summary>
        public int TalentSpent => _entityCore.TalentSpentOf(Player);

        /// <summary>玩家待选三选一等级(0 = 无)。</summary>
        public int PendingTalentDraft => _entityCore.PendingDraftLevel(Player);

        /// <summary>待选候选技能句柄(只读副本;空 = 无待选)。</summary>
        public IReadOnlyList<uint> TalentDraftChoices => _entityCore.TalentDraftChoicesOf(Player);

        /// <summary>动态技能等级上限(3..6)。</summary>
        public int SkillMaxLevel => _entityCore.SkillMaxLevel(Player);

        /// <summary>授予技能(支线/调试/测试;正式内容走 0x1E0)。</summary>
        public bool GrantSkill(ushort skillRef, SkillSource source = SkillSource.Quest)
            => _entityCore.GrantSkill(Player, skillRef, source);

        /// <summary>升 1 级(扣天赋点)。</summary>
        public bool UpgradeSkill(ushort skillRef) => _entityCore.UpgradeSkill(Player, skillRef);

        /// <summary>选择三选一候选。</summary>
        public bool ChooseTalentDraft(int index) => _entityCore.ChooseTalentDraft(Player, index);

        /// <summary>跳过一次三选一换 1 点。</summary>
        public bool SkipTalentDraft() => _entityCore.SkipTalentDraft(Player);

        /// <summary>配置主动快捷槽(slot 0/1;ref 0 = 清空)。</summary>
        public bool SetActiveSkill(int slot, ushort skillRef) => _entityCore.SetActiveSkill(Player, slot, skillRef);

        /// <summary>主动快捷槽引用。</summary>
        public ushort ActiveSkillAt(int slot) => _entityCore.ActiveSlotRef(Player, slot);

        /// <summary>洗点费用 = 已花点数 × 单价(progression.respec_unit_cost)。</summary>
        public int RespecCost => _entityCore.TalentSpentOf(Player) * Math.Max(1, _content.Progression.RespecUnitCost);

        /// <summary>
        /// 金币洗点:噩梦(ironman)拒绝;金币不足拒绝;成功后技能全回 1 级并返还点数。
        /// </summary>
        public bool RespecSkills()
        {
            if (!Player.IsValid || !_entityCore.IsAlive(Player) || _difficultyDto.Ironman) return false;
            int spent = _entityCore.TalentSpentOf(Player);
            if (spent <= 0) return false;
            int cost = spent * Math.Max(1, _content.Progression.RespecUnitCost);
            ushort gold = _content.ItemIdOf("item:gold");
            if (gold == 0 || _itemCore.Count(Player, gold) < cost) return false;
            for (int i = 0; i < cost; i++)
                _itemCore.ConsumeOne(Player, gold, DomainItem.TransferReasons.Consume);
            return _entityCore.RespecSkills(Player);
        }

        /// <summary>玩家静态技能标志位(<see cref="SkillFlagBits"/>)。</summary>
        public ushort SkillFlags => _entityCore.SkillFlagsOf(Player);

        /// <summary>技能书/被动列表的只读查询(桥用)。</summary>
        public bool TryGetSkill(ushort skillRef, out SkillDto dto) => _content.TryGetSkill(skillRef, out dto);
    }
}
