using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Rules;
using Funfun.Sim.State;
using Funfun.Sim.Time;
using Funfun.Game.Assets;
using Funfun.Game.Audio;
using Funfun.Game.Camera;
using Funfun.Game.Input;
using Funfun.Game.Sim;
using Funfun.Game.UI;
using Funfun.Game.World;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 技能商店闭环 smoke：货架、购买、刷新、自动刷新与存档往返。
    /// 由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs。
    /// </summary>
    private bool RunSkillsSmoke(ISimulation active, out string report)
    {
        // 技能商店闭环：真实 BuySkill / RefreshSkillShop 命令走 Validate → Execute → 事件；
        // 断言货架、扣费、已售、重复购买、未知内容、非本店、刷新、存档往返与自动刷新。
        bool skillShelfOk = false;
        bool skillBuyOk = false;
        bool skillAlreadyOk = false;
        bool skillUnknownOk = false;
        bool skillNotInShopOk = false;
        bool skillRefreshOk = false;
        bool skillSaveOk = false;
        bool skillAutoOk = false;
        int skillSlots = 0;
        int skillFilled = 0;
        int skillGrantEvents = 0;
        int skillRefreshEvents = 0;
        int skillAutoEvents = 0;
        int skillAlreadyCode = 0;
        int skillUnknownCode = 0;
        int skillNotInShopCode = 0;
        long skillGoldBefore = 0;
        long skillGoldAfter = 0;
        long skillPrice = 0;
        long skillRefreshCost = 0;
        long skillRefreshCount = 0;
        long skillRefreshCountAfter = 0;
        long skillAutoCountBefore = 0;
        long skillAutoCountAfter = 0;
        long skillUntilRefresh = 0;
        int skillRefreshOffers = 0;
        int skillAutoOffers = 0;
        bool skillAutoPaid = true;
        long skillAutoCost = -1;
        string skillBoughtId = string.Empty;
        string skillOffShelfId = string.Empty;
        int skillBoughtHandle = -1;
        if (active.World.TryFirst<SkillShopState>(out EntityId skillShopEntity))
        {
            SkillShopState shopState = active.World.Get<SkillShopState>(skillShopEntity);
            skillRefreshCount = shopState.RefreshCount;

            ISkillRules skillRules = active.Rules.Skills;
            skillSlots = skillRules.ShopSlotCount;
            bool pricesOk = true;
            for (int slot = 0; slot < skillSlots; slot++)
            {
                if (skillRules.ShopSkillAt(slot) >= 0)
                {
                    skillFilled++;
                    pricesOk &= skillRules.ShopPriceAt(slot) > 0;
                }
            }

            skillUntilRefresh = skillRules.TicksUntilShopRefresh();
            skillShelfOk = skillSlots == 3 && skillFilled == 3 && pricesOk && skillUntilRefresh > 0;

            if (skillRules.ShopSkillAt(0) >= 0)
            {
                skillBoughtHandle = skillRules.ShopSkillAt(0);
                skillBoughtId = active.Content.Skills[skillBoughtHandle].Id;
                skillPrice = skillRules.ShopPriceAt(0);
                skillGoldBefore = GoldOf(active);

                SimHost.SkillGrantedEventHandler onSkillGranted = (skillHandle, paid, price) =>
                {
                    if (skillHandle == skillBoughtHandle && paid)
                    {
                        skillGrantEvents++;
                    }
                };
                _simHost.SkillGranted += onSkillGranted;
                CommandResult buySkill = active.Execute(new BuySkill(skillBoughtId));
                _simHost.StepTicks(0);
                _simHost.SkillGranted -= onSkillGranted;

                skillGoldAfter = GoldOf(active);
                skillBuyOk = buySkill.IsSuccess
                    && buySkill.GoldDelta == -skillPrice
                    && buySkill.Amount == 0
                    && skillGrantEvents == 1
                    && skillRules.IsGranted(skillBoughtHandle)
                    && skillRules.IsShopSlotSold(0)
                    && skillGoldBefore - skillGoldAfter == skillPrice;

                CommandResult already = active.Validate(new BuySkill(skillBoughtId));
                skillAlreadyCode = (int)already.Error;
                skillAlreadyOk = !already.IsSuccess && already.Error == CommandError.SkillAlreadyGranted;

                CommandResult unknownSkill = active.Validate(new BuySkill("no_such_skill"));
                skillUnknownCode = (int)unknownSkill.Error;
                skillUnknownOk = !unknownSkill.IsSuccess && unknownSkill.Error == CommandError.UnknownContent;

                for (int handle = 0; handle < active.Content.Skills.Count; handle++)
                {
                    if (skillRules.IsGranted(handle))
                    {
                        continue;
                    }

                    bool onShelf = false;
                    for (int slot = 0; slot < skillSlots; slot++)
                    {
                        if (skillRules.ShopSkillAt(slot) == handle)
                        {
                            onShelf = true;
                            break;
                        }
                    }

                    if (!onShelf)
                    {
                        skillOffShelfId = active.Content.Skills[handle].Id;
                        break;
                    }
                }

                if (skillOffShelfId.Length > 0)
                {
                    CommandResult notInShop = active.Validate(new BuySkill(skillOffShelfId));
                    skillNotInShopCode = (int)notInShop.Error;
                    skillNotInShopOk = !notInShop.IsSuccess && notInShop.Error == CommandError.SkillNotInShop;
                }

                skillRefreshCost = skillRules.ShopRefreshCost;
                long goldBeforeRefresh = GoldOf(active);
                SimHost.SkillShopRefreshedEventHandler onRefresh = (paid, cost, offers) =>
                {
                    if (paid)
                    {
                        skillRefreshEvents++;
                        skillRefreshOffers = offers;
                    }
                };
                _simHost.SkillShopRefreshed += onRefresh;
                CommandResult refresh = active.Execute(new RefreshSkillShop());
                _simHost.StepTicks(0);
                _simHost.SkillShopRefreshed -= onRefresh;

                skillRefreshCountAfter = active.World.Get<SkillShopState>(skillShopEntity).RefreshCount;
                bool clearedSold = true;
                bool grantedOffShelf = true;
                for (int slot = 0; slot < skillSlots; slot++)
                {
                    clearedSold &= !skillRules.IsShopSlotSold(slot);
                    if (skillRules.ShopSkillAt(slot) == skillBoughtHandle)
                    {
                        grantedOffShelf = false;
                    }
                }

                skillRefreshOk = refresh.IsSuccess
                    && refresh.GoldDelta == -skillRefreshCost
                    && refresh.Amount == 3
                    && skillRefreshEvents == 1
                    && skillRefreshOffers == 3
                    && skillGoldBefore - GoldOf(active) == skillPrice + skillRefreshCost
                    && clearedSold
                    && grantedOffShelf
                    && skillRefreshCountAfter == skillRefreshCount + 1;

                if (_factory is not null && _content is not null)
                {
                    long goldBeforeSave = GoldOf(active);
                    long refreshCountBeforeSave = skillRefreshCountAfter;
                    SimulationLoadResult loadedSkill = _factory.Load(
                        _content,
                        active.Save(),
                        DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    if (loadedSkill.IsSuccess && loadedSkill.Simulation is not null)
                    {
                        ISimulation copy = loadedSkill.Simulation;
                        ISkillRules copyRules = copy.Rules.Skills;
                        long copyRefreshCount = copy.World.TryFirst<SkillShopState>(out EntityId copyShop)
                            ? copy.World.Get<SkillShopState>(copyShop).RefreshCount
                            : -1;
                        bool slotsMatch = true;
                        for (int slot = 0; slot < skillSlots; slot++)
                        {
                            slotsMatch &= copyRules.ShopSkillAt(slot) == skillRules.ShopSkillAt(slot)
                                && copyRules.IsShopSlotSold(slot) == skillRules.IsShopSlotSold(slot);
                        }

                        skillSaveOk = copyRules.IsGranted(skillBoughtHandle)
                            && copyRules.Granted.Count == skillRules.Granted.Count
                            && copyRefreshCount == refreshCountBeforeSave
                            && GoldOf(copy) == goldBeforeSave
                            && slotsMatch;
                    }
                }

                skillAutoCountBefore = skillRefreshCountAfter;
                long until = active.Rules.Skills.TicksUntilShopRefresh();
                SimHost.SkillShopRefreshedEventHandler onAuto = (paid, cost, offers) =>
                {
                    if (!paid)
                    {
                        skillAutoEvents++;
                        skillAutoPaid = paid;
                        skillAutoCost = cost;
                        skillAutoOffers = offers;
                    }
                };
                _simHost.SkillShopRefreshed += onAuto;
                _simHost.StepTicks((int)until + 1);
                _simHost.SkillShopRefreshed -= onAuto;

                skillAutoCountAfter = active.World.Get<SkillShopState>(skillShopEntity).RefreshCount;
                skillAutoOk = skillAutoEvents == 1
                    && !skillAutoPaid
                    && skillAutoCost == 0
                    && skillAutoOffers == 3
                    && skillAutoCountAfter == skillAutoCountBefore + 1;
            }
        }

        report = "skills: slots=" + skillSlots + " filled=" + skillFilled
            + " untilRefresh=" + skillUntilRefresh
            + " bought=" + skillBoughtId + " price=" + skillPrice
            + " gold=" + skillGoldBefore + "->" + skillGoldAfter
            + " shelfOk=" + skillShelfOk + " buyOk=" + skillBuyOk + "\n"
            + "skillsFail: already=" + skillAlreadyOk + "(code " + skillAlreadyCode + ")"
            + " unknown=" + skillUnknownOk + "(code " + skillUnknownCode + ")"
            + " notInShop=" + skillNotInShopOk + "(code " + skillNotInShopCode + ")"
            + " offShelf=" + skillOffShelfId + "\n"
            + "skillsRefresh: cost=" + skillRefreshCost
            + " events=" + skillRefreshEvents + " offers=" + skillRefreshOffers
            + " count=" + skillRefreshCount + "->" + skillRefreshCountAfter
            + " refreshOk=" + skillRefreshOk + " saveOk=" + skillSaveOk + "\n"
            + "skillsAuto: from=" + skillAutoCountBefore + "->" + skillAutoCountAfter
            + " events=" + skillAutoEvents + " paid=" + skillAutoPaid
            + " cost=" + skillAutoCost + " offers=" + skillAutoOffers
            + " autoOk=" + skillAutoOk + "\n";
        return skillShelfOk
            && skillBuyOk
            && skillAlreadyOk
            && skillUnknownOk
            && skillNotInShopOk
            && skillRefreshOk
            && skillSaveOk
            && skillAutoOk;
    }
}
