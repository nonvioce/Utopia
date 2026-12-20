using System;
using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Rules;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 85 批 smoke：技能商店「已习得」列表 tab。
    /// 由 RunSmoke 调用；期望值全部从现场 sim.Rules.Skills / sim.Content.Skills 计算。
    /// </summary>
    private bool RunSkillOwnedSmoke(out string report)
    {
        ISimulation sim = _simHost.Simulation;
        ISkillRules rules = sim.Rules.Skills;
        IContent content = sim.Content;

        _hud.OpenSkillShop();

        int baselineGranted = rules.Granted.Count;
        bool tabsOk = _hud.SkillShopTabCount == 2
            && _hud.SkillShopShelfTabLabel == "货架"
            && _hud.SkillShopOwnedTabLabel == "已习得 " + baselineGranted
            && _hud.SkillShopShelfTabPressed
            && !_hud.SkillShopOwnedTabPressed
            && _hud.SkillShopMode == "shelf"
            && _hud.SkillShopRowCount == rules.ShopSlotCount;

        bool defaultOk = _hud.SkillShopOwnedRowCount == 0
            && !_hud.SkillShopOwnedEmptyVisible;

        // label：买一个（货架可买则走真实购买，否则走契约既有 GrantSkill 调试命令），
        // 验证 tab 文案随 Granted.Count 联动。
        bool grantedOk = false;
        for (int slot = 0; slot < rules.ShopSlotCount && !grantedOk; slot++)
        {
            int handle = rules.ShopSkillAt(slot);
            if (handle < 0 || !content.Skills.Contains(handle))
            {
                continue;
            }

            string skillId = content.Skills[handle].Id;
            CommandResult check = _simHost.ValidateBuySkill(skillId);
            if (!check.IsSuccess)
            {
                continue;
            }

            if (_simHost.TryBuySkill(skillId))
            {
                _simHost.StepTicks(0);
                grantedOk = true;
            }
        }

        if (!grantedOk)
        {
            for (int handle = 0; handle < content.Skills.Count; handle++)
            {
                if (rules.IsGranted(handle))
                {
                    continue;
                }

                CommandResult grant = sim.Execute(new GrantSkill(content.Skills[handle].Id));
                if (grant.IsSuccess)
                {
                    _simHost.StepTicks(0);
                    grantedOk = true;
                }

                break;
            }
        }

        int grantedAfter = rules.Granted.Count;
        bool labelOk = grantedOk
            && grantedAfter == baselineGranted + 1
            && _hud.SkillShopOwnedTabLabel == "已习得 " + grantedAfter;

        // 货架行稀有度基线：切 tab 后必须逐个保持不变。
        int slots = rules.ShopSlotCount;
        var shelfTexts = new string[slots];
        var shelfVariations = new string[slots];
        for (int slot = 0; slot < slots; slot++)
        {
            shelfTexts[slot] = _hud.SkillShopRarityText(slot);
            shelfVariations[slot] = _hud.SkillShopRarityVariation(slot);
        }

        // rows：切到已习得，行数/名称/稀有度变体/详情按钮可用性与 Granted 顺序一致。
        _hud.SetSkillShopMode("owned");
        IReadOnlyList<int> granted = rules.Granted;
        var ownedHandles = new List<int>(granted.Count);
        var expectedIds = new List<string>(granted.Count);
        for (int i = 0; i < granted.Count; i++)
        {
            int handle = granted[i];
            if (!content.Skills.Contains(handle))
            {
                continue;
            }

            ownedHandles.Add(handle);
            expectedIds.Add(content.Skills[handle].Id);
        }

        bool rowsOk = _hud.SkillShopMode == "owned"
            && _hud.SkillShopOwnedTabPressed
            && !_hud.SkillShopShelfTabPressed
            && _hud.SkillShopOwnedRowCount == granted.Count
            && _hud.SkillShopOwnedRowCount == ownedHandles.Count
            && !_hud.SkillShopOwnedEmptyVisible;
        for (int i = 0; i < ownedHandles.Count; i++)
        {
            SkillDef definition = content.Skills[ownedHandles[i]];
            string expectedVariation = definition.Rarity switch
            {
                SkillRarity.Rare => "TagLabelRare",
                SkillRarity.Legendary => "TagLabelLegendary",
                _ => "TagLabelCommon",
            };
            rowsOk &= _hud.SkillShopOwnedRowName(i) == definition.Name
                && _hud.SkillShopOwnedRarityVariation(i) == expectedVariation
                && !_hud.SkillShopOwnedRowDetailDisabled(i);
        }

        string expectedHandlesText = string.Join(",", expectedIds);
        bool orderOk = _hud.SkillShopOwnedHandlesText == expectedHandlesText;

        // detail：点首行详情走既有 DetailRequested → SkillDetailPanel；关闭后不残留。
        bool detailOk = false;
        if (ownedHandles.Count > 0 && _hud.PressSkillShopOwnedDetail(0))
        {
            SkillDef first = content.Skills[ownedHandles[0]];
            detailOk = _hud.SkillDetailOpen
                && _hud.SkillDetailTitle == first.Name
                && _hud.SkillDetailEffectRows == Math.Max(1, first.Effects.Count);
            _hud.CloseSkillDetail();
            detailOk &= !_hud.SkillDetailOpen;
        }

        // shelfKept：owned 模式下货架行未因切 tab 被重建破坏。
        bool shelfKeptOk = true;
        for (int slot = 0; slot < slots; slot++)
        {
            shelfKeptOk &= _hud.SkillShopRarityText(slot) == shelfTexts[slot]
                && _hud.SkillShopRarityVariation(slot) == shelfVariations[slot];
        }

        // empty：正常 smoke 主路径已授予至少 1 个技能；零已习得空态由 --fontcheck 新档路径覆盖。
        bool emptyOk = true;
        if (rules.Granted.Count == 0)
        {
            _hud.SetSkillShopMode("owned");
            emptyOk = _hud.SkillShopOwnedEmptyVisible
                && _hud.SkillShopOwnedEmptyText == "还没有习得技能"
                && _hud.SkillShopOwnedEmptyActionText == "看货架"
                && _hud.PressSkillShopOwnedEmptyAction()
                && _hud.SkillShopMode == "shelf"
                && _hud.SkillShopShelfTabPressed
                && !_hud.SkillShopOwnedTabPressed;
            _hud.SetSkillShopMode("owned");
        }

        // switch：非法值归一为 shelf；来回切 tab 不改行数/货架槽位数/金币。
        int ownedRowsBefore = _hud.SkillShopOwnedRowCount;
        long goldBeforeSwitch = GoldOf(sim);
        _hud.SetSkillShopMode("bogus");
        bool switchOk = _hud.SkillShopMode == "shelf"
            && _hud.SkillShopShelfTabPressed
            && !_hud.SkillShopOwnedTabPressed;
        _hud.SetSkillShopMode("owned");
        switchOk &= _hud.SkillShopMode == "owned"
            && _hud.SkillShopOwnedRowCount == ownedRowsBefore
            && GoldOf(sim) == goldBeforeSwitch;
        _hud.SetSkillShopMode("shelf");
        switchOk &= _hud.SkillShopMode == "shelf"
            && _hud.SkillShopOwnedRowCount == ownedRowsBefore
            && _hud.SkillShopRowCount == slots
            && GoldOf(sim) == goldBeforeSwitch;

        for (int slot = 0; slot < slots; slot++)
        {
            shelfKeptOk &= _hud.SkillShopRarityText(slot) == shelfTexts[slot]
                && _hud.SkillShopRarityVariation(slot) == shelfVariations[slot];
        }

        // reopened：关掉再打开保持当前 tab；最后还原 shelf 并关闭，避免影响后续 smoke 段。
        _hud.SetSkillShopMode("owned");
        _hud.CloseSkillShop();
        _hud.OpenSkillShop();
        bool reopenedOk = _hud.SkillShopMode == "owned"
            && _hud.SkillShopOwnedTabPressed
            && _hud.SkillShopOwnedRowCount == rules.Granted.Count;
        _hud.SetSkillShopMode("shelf");
        _hud.CloseSkillShop();

        bool ok = tabsOk
            && defaultOk
            && labelOk
            && rowsOk
            && orderOk
            && detailOk
            && emptyOk
            && switchOk
            && shelfKeptOk
            && reopenedOk;

        report = "skillOwned: tabs=" + tabsOk
            + " default=" + defaultOk
            + " label=" + labelOk
            + " rows=" + rowsOk
            + " order=" + orderOk
            + " detail=" + detailOk
            + " empty=" + emptyOk
            + " switch=" + switchOk
            + " shelfKept=" + shelfKeptOk
            + " reopened=" + reopenedOk
            + " ok=" + ok + "\n";
        return ok;
    }
}
