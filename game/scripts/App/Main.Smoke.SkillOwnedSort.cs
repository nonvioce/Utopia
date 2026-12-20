using System;
using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Rules;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 87 批 smoke：技能商店「已习得」列表排序三态（获得顺序 / 稀有度↓ / 名称）。
    /// 由 RunSmoke 调用；期望值全部从现场 sim.Rules.Skills / sim.Content.Skills 计算。
    /// </summary>
    private bool RunSkillOwnedSortSmoke(out string report)
    {
        ISimulation sim = _simHost.Simulation;
        ISkillRules rules = sim.Rules.Skills;
        IContent content = sim.Content;

        _hud.OpenSkillShop();

        // 覆盖内容里可得的最高/最低稀有度各至多一条（同档优先已拥有，不足时才走 GrantSkill）。
        var availableHandles = new List<int>();
        for (int handle = 0; handle < content.Skills.Count; handle++)
        {
            if (content.Skills.Contains(handle))
            {
                availableHandles.Add(handle);
            }
        }

        if (availableHandles.Count > 0)
        {
            int minRarity = (int)SkillRarity.Legendary;
            int maxRarity = (int)SkillRarity.Common;
            for (int i = 0; i < availableHandles.Count; i++)
            {
                int rarity = (int)content.Skills[availableHandles[i]].Rarity;
                if (rarity < minRarity)
                {
                    minRarity = rarity;
                }

                if (rarity > maxRarity)
                {
                    maxRarity = rarity;
                }
            }

            var selected = new List<int>();
            void PickRarity(int rarity)
            {
                int picked = -1;
                int firstUnowned = -1;
                for (int i = 0; i < availableHandles.Count; i++)
                {
                    int handle = availableHandles[i];
                    if (selected.Contains(handle)
                        || (int)content.Skills[handle].Rarity != rarity)
                    {
                        continue;
                    }

                    if (rules.IsGranted(handle))
                    {
                        picked = handle;
                        break;
                    }

                    if (firstUnowned < 0)
                    {
                        firstUnowned = handle;
                    }
                }

                if (picked < 0)
                {
                    picked = firstUnowned;
                }

                if (picked < 0)
                {
                    return;
                }

                selected.Add(picked);
                if (rules.IsGranted(picked))
                {
                    return;
                }

                CommandResult grant = sim.Execute(new GrantSkill(content.Skills[picked].Id));
                if (grant.IsSuccess)
                {
                    _simHost.StepTicks(0);
                }
            }

            PickRarity(maxRarity);
            PickRarity(minRarity);
            if (minRarity == maxRarity)
            {
                PickRarity(maxRarity);
            }
        }

        int slots = rules.ShopSlotCount;
        var shelfTexts = new string[slots];
        var shelfVariations = new string[slots];
        var soldStates = new bool[slots];
        for (int slot = 0; slot < slots; slot++)
        {
            shelfTexts[slot] = _hud.SkillShopRarityText(slot);
            shelfVariations[slot] = _hud.SkillShopRarityVariation(slot);
            soldStates[slot] = rules.IsShopSlotSold(slot);
        }

        long commandGold = GoldOf(sim);
        int commandGranted = rules.Granted.Count;

        bool ShelfUnchanged()
        {
            if (_hud.SkillShopRowCount != slots)
            {
                return false;
            }

            for (int slot = 0; slot < slots; slot++)
            {
                if (_hud.SkillShopRarityText(slot) != shelfTexts[slot]
                    || _hud.SkillShopRarityVariation(slot) != shelfVariations[slot])
                {
                    return false;
                }
            }

            return true;
        }

        bool NoCommandUnchanged()
        {
            if (GoldOf(sim) != commandGold || rules.Granted.Count != commandGranted)
            {
                return false;
            }

            for (int slot = 0; slot < slots; slot++)
            {
                if (rules.IsShopSlotSold(slot) != soldStates[slot])
                {
                    return false;
                }
            }

            return true;
        }

        var grantedDefs = new List<SkillDef>();
        for (int i = 0; i < rules.Granted.Count; i++)
        {
            int handle = rules.Granted[i];
            if (content.Skills.Contains(handle))
            {
                grantedDefs.Add(content.Skills[handle]);
            }
        }

        string JoinIds(List<SkillDef> definitions)
        {
            var ids = new List<string>(definitions.Count);
            for (int i = 0; i < definitions.Count; i++)
            {
                ids.Add(definitions[i].Id);
            }

            return string.Join(",", ids);
        }

        string expectedGranted = JoinIds(grantedDefs);

        var rarityPairs = new List<(int Index, SkillDef Def)>();
        var namePairs = new List<(int Index, SkillDef Def)>();
        for (int i = 0; i < grantedDefs.Count; i++)
        {
            rarityPairs.Add((i, grantedDefs[i]));
            namePairs.Add((i, grantedDefs[i]));
        }

        rarityPairs.Sort((left, right) =>
        {
            int primary = ((int)right.Def.Rarity).CompareTo((int)left.Def.Rarity);
            return primary != 0 ? primary : left.Index.CompareTo(right.Index);
        });
        namePairs.Sort((left, right) =>
        {
            int primary = string.CompareOrdinal(
                left.Def.Name ?? string.Empty,
                right.Def.Name ?? string.Empty);
            if (primary != 0)
            {
                return primary;
            }

            primary = string.CompareOrdinal(
                left.Def.Id ?? string.Empty,
                right.Def.Id ?? string.Empty);
            return primary != 0 ? primary : left.Index.CompareTo(right.Index);
        });

        var rarityDefs = new List<SkillDef>(rarityPairs.Count);
        var nameDefs = new List<SkillDef>(namePairs.Count);
        for (int i = 0; i < rarityPairs.Count; i++)
        {
            rarityDefs.Add(rarityPairs[i].Def);
        }

        for (int i = 0; i < namePairs.Count; i++)
        {
            nameDefs.Add(namePairs[i].Def);
        }

        string expectedRarity = JoinIds(rarityDefs);
        string expectedName = JoinIds(nameDefs);

        string ExpectedVariation(SkillRarity rarity) => rarity switch
        {
            SkillRarity.Rare => "TagLabelRare",
            SkillRarity.Legendary => "TagLabelLegendary",
            _ => "TagLabelCommon",
        };

        bool noCommandOk = true;

        // modes：默认 granted，按钮是 tab 行可见子节点；三态循环与非法/空值/大小写归一。
        Control tabRow = _hud.SkillShopTabRow;
        Control sortButton = _hud.SkillShopOwnedSortButton;
        bool modesOk = tabRow.Visible
            && tabRow.IsVisibleInTree()
            && sortButton is not null
            && sortButton.Visible
            && sortButton.IsVisibleInTree()
            && sortButton.GetParent() == tabRow
            && tabRow.GetChildCount() == 4
            && tabRow.GetChild(0) is Button
            && tabRow.GetChild(1) is Button
            && tabRow.GetChild(2) is Control
            && tabRow.GetChild(3) == sortButton
            && _hud.SkillShopTabCount == 2
            && _hud.SkillShopOwnedSort == "granted"
            && _hud.SkillShopOwnedSortLabel == "排序：获得顺序";
        _hud.CycleSkillShopOwnedSort();
        modesOk &= _hud.SkillShopOwnedSort == "rarity"
            && _hud.SkillShopOwnedSortLabel == "排序：稀有度↓";
        _hud.CycleSkillShopOwnedSort();
        modesOk &= _hud.SkillShopOwnedSort == "name"
            && _hud.SkillShopOwnedSortLabel == "排序：名称";
        _hud.CycleSkillShopOwnedSort();
        modesOk &= _hud.SkillShopOwnedSort == "granted"
            && _hud.SkillShopOwnedSortLabel == "排序：获得顺序";
        _hud.SetSkillShopOwnedSort("RARITY");
        modesOk &= _hud.SkillShopOwnedSort == "rarity"
            && _hud.SkillShopOwnedSortLabel == "排序：稀有度↓";
        _hud.SetSkillShopOwnedSort("bogus");
        modesOk &= _hud.SkillShopOwnedSort == "granted"
            && _hud.SkillShopOwnedSortLabel == "排序：获得顺序";
        _hud.SetSkillShopOwnedSort("name");
        _hud.SetSkillShopOwnedSort("");
        modesOk &= _hud.SkillShopOwnedSort == "granted"
            && _hud.SkillShopOwnedSortLabel == "排序：获得顺序";
        noCommandOk &= NoCommandUnchanged();

        // default：切已习得后按 Granted 原顺序与数量。
        _hud.SetSkillShopMode("owned");
        bool defaultOk = _hud.SkillShopMode == "owned"
            && _hud.SkillShopOwnedSort == "granted"
            && _hud.SkillShopOwnedSortLabel == "排序：获得顺序"
            && _hud.SkillShopOwnedRowCount == rules.Granted.Count
            && _hud.SkillShopOwnedRowCount == grantedDefs.Count
            && _hud.SkillShopOwnedHandlesText == expectedGranted;
        noCommandOk &= NoCommandUnchanged();

        // rarity：Rarity 降序 + 同稀有度保持 Granted 原顺序（稳定）。
        _hud.SetSkillShopOwnedSort("rarity");
        bool rarityOk = _hud.SkillShopOwnedSort == "rarity"
            && _hud.SkillShopOwnedSortLabel == "排序：稀有度↓"
            && _hud.SkillShopOwnedRowCount == grantedDefs.Count
            && _hud.SkillShopOwnedHandlesText == expectedRarity;
        if (rarityDefs.Count > 0)
        {
            rarityOk &= _hud.SkillShopOwnedRowName(0) == rarityDefs[0].Name
                && _hud.SkillShopOwnedRarityVariation(0)
                    == ExpectedVariation(rarityDefs[0].Rarity);
        }

        noCommandOk &= NoCommandUnchanged();

        // name：Name 序数升序 + Id 序数升序 + 原序稳定。
        _hud.SetSkillShopOwnedSort("name");
        bool nameOk = _hud.SkillShopOwnedSort == "name"
            && _hud.SkillShopOwnedSortLabel == "排序：名称"
            && _hud.SkillShopOwnedRowCount == grantedDefs.Count
            && _hud.SkillShopOwnedHandlesText == expectedName;
        noCommandOk &= NoCommandUnchanged();

        // shelfKept：三态排序各走一遍，货架槽位数与逐槽稀有度文案/变体不变。
        bool shelfKeptOk = ShelfUnchanged();
        _hud.SetSkillShopOwnedSort("granted");
        shelfKeptOk &= ShelfUnchanged();
        _hud.SetSkillShopOwnedSort("rarity");
        shelfKeptOk &= ShelfUnchanged();
        _hud.SetSkillShopOwnedSort("name");
        shelfKeptOk &= ShelfUnchanged();
        noCommandOk &= NoCommandUnchanged();

        // kept：切 rarity 后关开面板保持排序，切 shelf 再切 owned 仍保持。
        _hud.SetSkillShopOwnedSort("rarity");
        string rarityHandlesBeforeClose = _hud.SkillShopOwnedHandlesText;
        _hud.CloseSkillShop();
        _hud.OpenSkillShop();
        bool keptOk = _hud.SkillShopOwnedSort == "rarity"
            && _hud.SkillShopOwnedSortLabel == "排序：稀有度↓"
            && _hud.SkillShopOwnedHandlesText == rarityHandlesBeforeClose
            && _hud.SkillShopOwnedHandlesText == expectedRarity;
        _hud.SetSkillShopMode("shelf");
        _hud.SetSkillShopMode("owned");
        keptOk &= _hud.SkillShopOwnedSort == "rarity"
            && _hud.SkillShopOwnedSortLabel == "排序：稀有度↓"
            && _hud.SkillShopOwnedHandlesText == expectedRarity;
        noCommandOk &= NoCommandUnchanged();
        shelfKeptOk &= ShelfUnchanged();

        // detail：rarity 态下点首行详情打开既有浮层，标题与首行一致，关闭后收起。
        _hud.SetSkillShopOwnedSort("rarity");
        bool detailOk;
        if (_hud.SkillShopOwnedRowCount > 0 && _hud.PressSkillShopOwnedDetail(0))
        {
            detailOk = _hud.SkillDetailOpen
                && _hud.SkillDetailTitle == _hud.SkillShopOwnedRowName(0);
            _hud.CloseSkillDetail();
            detailOk &= !_hud.SkillDetailOpen;
        }
        else
        {
            detailOk = _hud.SkillShopOwnedRowCount == 0;
        }

        noCommandOk &= NoCommandUnchanged();

        // 还原默认排序与货架并关闭，避免影响后续 smoke 段。
        _hud.SetSkillShopOwnedSort("granted");
        _hud.SetSkillShopMode("shelf");
        _hud.CloseSkillShop();
        noCommandOk &= NoCommandUnchanged();

        bool ok = modesOk
            && defaultOk
            && rarityOk
            && nameOk
            && keptOk
            && shelfKeptOk
            && noCommandOk
            && detailOk;

        report = "skillOwnedSort: modes=" + modesOk
            + " default=" + defaultOk
            + " rarity=" + rarityOk
            + " name=" + nameOk
            + " kept=" + keptOk
            + " shelfKept=" + shelfKeptOk
            + " noCommand=" + noCommandOk
            + " detail=" + detailOk
            + " ok=" + ok + "\n";
        return ok;
    }
}
