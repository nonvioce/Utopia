using System;
using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Rules;
using Funfun.Sim.State;
using Funfun.Game.Sim;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 22 批 smoke：技能详情浮层。
    /// 由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs。
    /// </summary>
    private bool RunSkillDetailSmoke(out string report)
    {
        // 第 22 批 smoke：技能详情浮层（由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs）。
        bool skillDetailOk = false;
        bool skillDetailCloseOk = false;
        bool skillDetailUnknownOk = false;
        int skillDetailEffects = 0;
        string skillDetailTitle = string.Empty;
        string skillDetailRarity = string.Empty;
        string skillDetailPrice = string.Empty;
        string skillDetailFirstEffect = string.Empty;
        {
            ISimulation detailSim = _simHost.Simulation;
            ISkillRules detailRules = detailSim.Rules.Skills;
            SkillDef? detailDef = null;
            long detailPrice = 0;
            for (int slot = 0; slot < detailRules.ShopSlotCount; slot++)
            {
                int detailHandle = detailRules.ShopSkillAt(slot);
                if (detailHandle >= 0 && detailSim.Content.Skills.Contains(detailHandle))
                {
                    detailDef = detailSim.Content.Skills[detailHandle];
                    detailPrice = detailRules.ShopPriceAt(slot);
                    break;
                }
            }

            if (detailDef is not null)
            {
                string expectedRarity = detailDef.Rarity switch
                {
                    SkillRarity.Common => "普通",
                    SkillRarity.Rare => "稀有",
                    SkillRarity.Legendary => "传说",
                    _ => string.Empty,
                };
                _hud.OpenSkillDetail(detailDef.Id);
                skillDetailEffects = _hud.SkillDetailEffectRows;
                skillDetailTitle = _hud.SkillDetailTitle;
                skillDetailRarity = _hud.SkillDetailRarity;
                skillDetailPrice = _hud.SkillDetailPrice;
                skillDetailFirstEffect = _hud.SkillDetailEffectText(0);
                skillDetailOk = _hud.SkillDetailOpen
                    && skillDetailTitle == detailDef.Name
                    && skillDetailRarity.Length > 0
                    && skillDetailRarity == expectedRarity
                    && skillDetailPrice.Contains(detailPrice.ToString())
                    && skillDetailEffects == Math.Max(1, detailDef.Effects.Count)
                    && (detailDef.Effects.Count == 0
                        || (skillDetailFirstEffect.Length > 0
                            && skillDetailFirstEffect != "（无附加效果）"));
                _hud.CloseSkillDetail();
                skillDetailCloseOk = !_hud.SkillDetailOpen;
            }

            // 找不到内容时直接返回：不崩、不弹空浮层。
            _hud.OpenSkillDetail("no_such_skill_xxx");
            skillDetailUnknownOk = !_hud.SkillDetailOpen;
        }

        report = "skillDetail: open=" + skillDetailOk + " close=" + skillDetailCloseOk
            + " unknown=" + skillDetailUnknownOk + " effects=" + skillDetailEffects
            + " title=" + skillDetailTitle + " rarity=" + skillDetailRarity
            + " price=" + skillDetailPrice + " first=" + skillDetailFirstEffect + "\n";
        return skillDetailOk && skillDetailCloseOk && skillDetailUnknownOk;
    }
}
