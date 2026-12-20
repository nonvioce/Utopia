using System;
using System.Collections.Generic;
using Funfun.Game.UI;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Rules;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    private static string OwnedRarityKeyForSmoke(SkillRarity rarity) => rarity switch
    {
        SkillRarity.Common => SkillShopPanel.OwnedRarityCommon,
        SkillRarity.Rare => SkillShopPanel.OwnedRarityRare,
        SkillRarity.Legendary => SkillShopPanel.OwnedRarityLegendary,
        _ => string.Empty,
    };

    /// <summary>
    /// 第 93 项 smoke：技能商店「已习得」列表稀有度筛选（下拉选项 / 真实信号 / 与名称搜索和
    /// 三态排序叠加 / 空态优先级与复位 / 详情浮层 / 零命令副作用）。
    /// 由 RunSmoke 调用；期望值全部从现场 sim.Rules.Skills / sim.Content.Skills 计算。
    /// </summary>
    private bool RunSkillOwnedRaritySmoke(out string report)
    {
        ISimulation sim = _simHost.Simulation;
        ISkillRules rules = sim.Rules.Skills;
        IContent content = sim.Content;

        _hud.OpenSkillShop();
        _hud.SetSkillShopMode("shelf");

        List<SkillDef> CollectGrantedDefinitions()
        {
            var result = new List<SkillDef>();
            IReadOnlyList<int> current = rules.Granted;
            for (int i = 0; i < current.Count; i++)
            {
                int handle = current[i];
                if (content.Skills.Contains(handle))
                {
                    result.Add(content.Skills[handle]);
                }
            }

            return result;
        }

        // 补授到三种在场稀有度各至少 1 条（只对 Content.Skills 实际存在的稀有度）。
        SkillRarity[] allRarities =
        {
            SkillRarity.Common,
            SkillRarity.Rare,
            SkillRarity.Legendary,
        };
        for (int r = 0; r < allRarities.Length; r++)
        {
            SkillRarity rarity = allRarities[r];
            List<SkillDef> current = CollectGrantedDefinitions();
            bool covered = false;
            for (int i = 0; i < current.Count; i++)
            {
                if (current[i].Rarity == rarity)
                {
                    covered = true;
                    break;
                }
            }

            if (covered)
            {
                continue;
            }

            int pickHandle = -1;
            for (int handle = 0; handle < content.Skills.Count; handle++)
            {
                if (content.Skills.Contains(handle)
                    && content.Skills[handle].Rarity == rarity
                    && !rules.IsGranted(handle))
                {
                    pickHandle = handle;
                    break;
                }
            }

            if (pickHandle < 0)
            {
                continue;
            }

            CommandResult grant = sim.Execute(new GrantSkill(content.Skills[pickHandle].Id));
            if (grant.IsSuccess)
            {
                _simHost.StepTicks(0);
            }
        }

        _hud.RefreshSkillShop();
        _hud.SetSkillShopMode("shelf");

        int slots = rules.ShopSlotCount;
        var shelfTexts = new string[slots];
        var shelfVariations = new string[slots];
        var soldStates = new bool[slots];
        var shelfHandles = new int[slots];
        for (int slot = 0; slot < slots; slot++)
        {
            shelfHandles[slot] = rules.ShopSkillAt(slot);
            shelfTexts[slot] = _hud.SkillShopRarityText(slot);
            shelfVariations[slot] = _hud.SkillShopRarityVariation(slot);
            soldStates[slot] = rules.IsShopSlotSold(slot);
        }

        long commandGold = GoldOf(sim);
        int commandGranted = rules.Granted.Count;
        List<SkillDef> grantedDefs = CollectGrantedDefinitions();

        bool NoCommandUnchanged()
        {
            if (GoldOf(sim) != commandGold || rules.Granted.Count != commandGranted)
            {
                return false;
            }

            for (int slot = 0; slot < slots; slot++)
            {
                if (rules.ShopSkillAt(slot) != shelfHandles[slot]
                    || rules.IsShopSlotSold(slot) != soldStates[slot]
                    || _hud.SkillShopRowCount != slots
                    || _hud.SkillShopRarityText(slot) != shelfTexts[slot]
                    || _hud.SkillShopRarityVariation(slot) != shelfVariations[slot])
                {
                    return false;
                }
            }

            return true;
        }

        List<SkillDef> FilterByRarity(List<SkillDef> source, string rarity)
        {
            if (rarity.Length == 0)
            {
                return new List<SkillDef>(source);
            }

            var result = new List<SkillDef>();
            for (int i = 0; i < source.Count; i++)
            {
                if (OwnedRarityKeyForSmoke(source[i].Rarity) == rarity)
                {
                    result.Add(source[i]);
                }
            }

            return result;
        }

        List<SkillDef> FilterByName(List<SkillDef> source, string query)
        {
            string normalized = (query ?? string.Empty).Trim().ToLowerInvariant();
            if (normalized.Length == 0)
            {
                return new List<SkillDef>(source);
            }

            var result = new List<SkillDef>();
            for (int i = 0; i < source.Count; i++)
            {
                if ((source[i].Name ?? string.Empty)
                    .ToLowerInvariant()
                    .Contains(normalized, StringComparison.Ordinal))
                {
                    result.Add(source[i]);
                }
            }

            return result;
        }

        List<SkillDef> OrderExpected(List<SkillDef> source, string sort)
        {
            var pairs = new List<(int Index, SkillDef Def)>(source.Count);
            for (int i = 0; i < source.Count; i++)
            {
                pairs.Add((i, source[i]));
            }

            if (sort == "rarity")
            {
                pairs.Sort((left, right) =>
                {
                    int primary = ((int)right.Def.Rarity).CompareTo((int)left.Def.Rarity);
                    return primary != 0 ? primary : left.Index.CompareTo(right.Index);
                });
            }
            else if (sort == "name")
            {
                pairs.Sort((left, right) =>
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
            }

            var ordered = new List<SkillDef>(pairs.Count);
            for (int i = 0; i < pairs.Count; i++)
            {
                ordered.Add(pairs[i].Def);
            }

            return ordered;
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

        string ExpectedVariation(SkillRarity rarity) => rarity switch
        {
            SkillRarity.Rare => "TagLabelRare",
            SkillRarity.Legendary => "TagLabelLegendary",
            _ => "TagLabelCommon",
        };

        string expectedGranted = JoinIds(grantedDefs);
        bool noCommandOk = true;

        // field：货架态筛选行隐藏；owned 态下拉控件可见、4 项文案、默认全部、在搜索框之前。
        Control searchRow = _hud.SkillShopOwnedSearchRow;
        Control rarityControl = _hud.SkillShopOwnedRarityOption;
        Control searchFieldNode = _hud.SkillShopOwnedSearchField;
        TouchOptionTarget? rarityOption = rarityControl as TouchOptionTarget;
        OptionButton? rarityButton = rarityControl as OptionButton;
        bool fieldOk = searchRow is not null
            && rarityControl is not null
            && rarityOption is not null
            && rarityButton is not null
            && searchFieldNode is not null
            && searchRow.GetNodeOrNull<OptionButton>("OwnedRarityOption") == rarityButton
            && !searchRow.Visible
            && !searchRow.IsVisibleInTree()
            && _hud.SkillShopOwnedRarityOptionCount == 4
            && _hud.SkillShopOwnedRarityOptionTextAt(0) == "全部稀有度"
            && _hud.SkillShopOwnedRarityOptionTextAt(1) == "普通"
            && _hud.SkillShopOwnedRarityOptionTextAt(2) == "稀有"
            && _hud.SkillShopOwnedRarityOptionTextAt(3) == "传说"
            && _hud.SkillShopOwnedRarityOptionTextAt(-1) == string.Empty
            && _hud.SkillShopOwnedRarityOptionTextAt(4) == string.Empty
            && rarityOption.GetIndex() < searchFieldNode.GetIndex();

        _hud.SetSkillShopMode("owned");
        _hud.SetSkillShopOwnedSort("granted");
        _hud.ClearSkillShopOwnedSearch();
        _hud.ResetSkillShopOwnedRarity();
        if (rarityOption is not null && rarityButton is not null
            && searchRow is not null && rarityControl is not null)
        {
            fieldOk &= _hud.SkillShopMode == "owned"
                && searchRow.Visible
                && searchRow.IsVisibleInTree()
                && rarityControl.Visible
                && rarityControl.IsVisibleInTree()
                && rarityOption.Selected == 0
                && _hud.SkillShopOwnedRarity == string.Empty
                && _hud.SkillShopOwnedRarityOptionText == "全部稀有度"
                && !_hud.SkillShopOwnedRarityEmpty
                && _hud.SkillShopOwnedRowCount == grantedDefs.Count
                && _hud.SkillShopOwnedHandlesText == expectedGranted;
        }

        noCommandOk &= NoCommandUnchanged();

        // option：走真实 ItemSelected 信号逐项验证；空白/大小写归一；非法值归为全部。
        string[] rarityKeys = { "common", "rare", "legendary" };
        string[] rarityLabels = { "普通", "稀有", "传说" };
        bool optionOk = true;
        for (int i = 0; i < rarityKeys.Length; i++)
        {
            string rarity = rarityKeys[i];
            List<SkillDef> expected = FilterByRarity(grantedDefs, rarity);
            _hud.SelectSkillShopOwnedRarityOption(i + 1);
            optionOk &= _hud.SkillShopOwnedRarity == rarity
                && _hud.SkillShopOwnedRarityOptionText == rarityLabels[i];
            if (expected.Count > 0)
            {
                optionOk &= _hud.SkillShopOwnedRowCount == expected.Count
                    && _hud.SkillShopOwnedHandlesText == JoinIds(expected)
                    && !_hud.SkillShopOwnedRarityEmpty;
            }
            else
            {
                optionOk &= _hud.SkillShopOwnedRowCount == 0
                    && _hud.SkillShopOwnedRarityEmpty;
            }
        }

        _hud.SelectSkillShopOwnedRarityOption(0);
        optionOk &= _hud.SkillShopOwnedRarity == string.Empty
            && _hud.SkillShopOwnedRarityOptionText == "全部稀有度"
            && _hud.SkillShopOwnedRowCount == grantedDefs.Count
            && _hud.SkillShopOwnedHandlesText == expectedGranted;
        _hud.SetSkillShopOwnedRarity("  RARE  ");
        optionOk &= _hud.SkillShopOwnedRarity == "rare"
            && _hud.SkillShopOwnedRarityOptionText == "稀有"
            && (rarityButton is null || rarityButton.Selected == 2);
        _hud.SetSkillShopOwnedRarity("__none__");
        optionOk &= _hud.SkillShopOwnedRarity == string.Empty
            && _hud.SkillShopOwnedRarityOptionText == "全部稀有度"
            && _hud.SkillShopOwnedRowCount == grantedDefs.Count
            && _hud.SkillShopOwnedHandlesText == expectedGranted
            && !_hud.SkillShopOwnedRarityEmpty;
        noCommandOk &= NoCommandUnchanged();

        // filter：单类只显示该类行，变体与现场 Rarity 一致，名称集合一致；往返无残留。
        bool filterOk = true;
        for (int i = 0; i < rarityKeys.Length; i++)
        {
            string rarity = rarityKeys[i];
            List<SkillDef> expected = FilterByRarity(grantedDefs, rarity);
            if (expected.Count == 0)
            {
                continue;
            }

            var expectedNames = new HashSet<string>();
            for (int n = 0; n < expected.Count; n++)
            {
                expectedNames.Add(expected[n].Name ?? string.Empty);
            }

            _hud.SetSkillShopOwnedRarity(rarity);
            filterOk &= _hud.SkillShopOwnedRarity == rarity
                && _hud.SkillShopOwnedRowCount == expected.Count
                && _hud.SkillShopOwnedHandlesText == JoinIds(expected);
            for (int row = 0; row < _hud.SkillShopOwnedRowCount; row++)
            {
                filterOk &= _hud.SkillShopOwnedRarityVariation(row)
                        == ExpectedVariation(expected[row].Rarity)
                    && expectedNames.Contains(_hud.SkillShopOwnedRowName(row));
            }
        }

        _hud.ResetSkillShopOwnedRarity();
        filterOk &= _hud.SkillShopOwnedRarity == string.Empty
            && _hud.SkillShopOwnedRarityOptionText == "全部稀有度"
            && _hud.SkillShopOwnedRowCount == grantedDefs.Count
            && _hud.SkillShopOwnedHandlesText == expectedGranted
            && !_hud.SkillShopOwnedRarityEmpty;
        noCommandOk &= NoCommandUnchanged();

        // combo：稀有度 × 名称搜索互不清对方状态；搜索空优先于稀有度空。
        string comboRarity = string.Empty;
        for (int i = 0; i < rarityKeys.Length; i++)
        {
            if (FilterByRarity(grantedDefs, rarityKeys[i]).Count > 0)
            {
                comboRarity = rarityKeys[i];
                break;
            }
        }

        List<SkillDef> comboRarityDefs = FilterByRarity(grantedDefs, comboRarity);
        string comboQuery = comboRarityDefs.Count > 0
            ? comboRarityDefs[0].Name ?? string.Empty
            : string.Empty;
        string comboNormalized = comboQuery.Trim().ToLowerInvariant();
        List<SkillDef> comboExpected = FilterByName(comboRarityDefs, comboQuery);
        _hud.SetSkillShopOwnedRarity(comboRarity);
        _hud.SetSkillShopOwnedSearch(comboQuery);
        bool comboOk = comboRarity.Length > 0
            && comboExpected.Count > 0
            && _hud.SkillShopOwnedRarity == comboRarity
            && _hud.SkillShopOwnedSearch == comboNormalized
            && _hud.SkillShopOwnedRowCount == comboExpected.Count
            && _hud.SkillShopOwnedHandlesText == JoinIds(comboExpected)
            && !_hud.SkillShopOwnedSearchEmpty;

        string otherRarity = string.Empty;
        List<SkillDef> otherExpected = new();
        for (int i = 0; i < rarityKeys.Length; i++)
        {
            if (rarityKeys[i] == comboRarity)
            {
                continue;
            }

            List<SkillDef> candidate = FilterByName(
                FilterByRarity(grantedDefs, rarityKeys[i]),
                comboQuery);
            if (otherRarity.Length == 0 || candidate.Count == 0)
            {
                otherRarity = rarityKeys[i];
                otherExpected = candidate;
            }

            if (candidate.Count == 0)
            {
                break;
            }
        }

        if (otherRarity.Length > 0)
        {
            _hud.SetSkillShopOwnedRarity(otherRarity);
            comboOk &= _hud.SkillShopOwnedRarity == otherRarity
                && _hud.SkillShopOwnedSearch == comboNormalized
                && _hud.SkillShopOwnedRowCount == otherExpected.Count
                && _hud.SkillShopOwnedHandlesText == JoinIds(otherExpected);
            if (otherExpected.Count == 0)
            {
                comboOk &= _hud.SkillShopOwnedSearchEmpty
                    && !_hud.SkillShopOwnedRarityEmpty
                    && _hud.SkillShopOwnedEmptyText == "没有匹配的技能";
            }

            _hud.SetSkillShopOwnedSearch("__nomatch__");
            comboOk &= _hud.SkillShopOwnedRarity == otherRarity
                && _hud.SkillShopOwnedSearch == "__nomatch__"
                && _hud.SkillShopOwnedRowCount == 0
                && _hud.SkillShopOwnedSearchEmpty
                && !_hud.SkillShopOwnedRarityEmpty;
            _hud.ClearSkillShopOwnedSearch();
            List<SkillDef> otherRarityDefs = FilterByRarity(grantedDefs, otherRarity);
            comboOk &= _hud.SkillShopOwnedRarity == otherRarity
                && _hud.SkillShopOwnedSearch == string.Empty
                && _hud.SkillShopOwnedRowCount == otherRarityDefs.Count
                && _hud.SkillShopOwnedHandlesText == JoinIds(otherRarityDefs);
        }

        _hud.ClearSkillShopOwnedSearch();
        _hud.ResetSkillShopOwnedRarity();
        noCommandOk &= NoCommandUnchanged();

        // sortKept：稀有度筛选 + 稀有度/名称排序，重建行后筛选仍生效、状态互不覆盖。
        string sortRarity = comboRarity;
        List<SkillDef> sortDefs = FilterByRarity(grantedDefs, sortRarity);
        _hud.SetSkillShopOwnedRarity(sortRarity);
        _hud.SetSkillShopOwnedSort("rarity");
        bool sortKeptOk = sortRarity.Length > 0
            && sortDefs.Count > 0
            && _hud.SkillShopOwnedSort == "rarity"
            && _hud.SkillShopOwnedRarity == sortRarity
            && _hud.SkillShopOwnedRowCount == sortDefs.Count
            && _hud.SkillShopOwnedHandlesText == JoinIds(OrderExpected(sortDefs, "rarity"));
        _hud.SetSkillShopOwnedSort("name");
        sortKeptOk &= _hud.SkillShopOwnedSort == "name"
            && _hud.SkillShopOwnedRarity == sortRarity
            && _hud.SkillShopOwnedRowCount == sortDefs.Count
            && _hud.SkillShopOwnedHandlesText == JoinIds(OrderExpected(sortDefs, "name"));
        _hud.SetSkillShopOwnedSort("granted");
        sortKeptOk &= _hud.SkillShopOwnedSort == "granted"
            && _hud.SkillShopOwnedRarity == sortRarity
            && _hud.SkillShopOwnedHandlesText == JoinIds(sortDefs);
        _hud.ResetSkillShopOwnedRarity();
        sortKeptOk &= _hud.SkillShopOwnedRarity == string.Empty
            && _hud.SkillShopOwnedSort == "granted"
            && _hud.SkillShopOwnedRowCount == grantedDefs.Count
            && _hud.SkillShopOwnedHandlesText == expectedGranted;
        noCommandOk &= NoCommandUnchanged();

        // empty / reset：按现场是否有「无已习得的稀有度」走对应分支；
        // 三种都在场时覆盖搜索空优先，并验证 ResetOwnedRarity 只清稀有度不清搜索词。
        string missingRarity = string.Empty;
        for (int i = 0; i < rarityKeys.Length; i++)
        {
            if (FilterByRarity(grantedDefs, rarityKeys[i]).Count == 0)
            {
                missingRarity = rarityKeys[i];
                break;
            }
        }

        bool emptyOk;
        bool resetOk;
        _hud.ClearSkillShopOwnedSearch();
        _hud.ResetSkillShopOwnedRarity();
        string sampleName = grantedDefs.Count > 0 ? grantedDefs[0].Name ?? string.Empty : string.Empty;
        if (missingRarity.Length > 0)
        {
            string missingLabel = missingRarity == "common"
                ? "普通"
                : missingRarity == "rare" ? "稀有" : "传说";
            _hud.SetSkillShopOwnedRarity(missingRarity);
            emptyOk = _hud.SkillShopOwnedRarity == missingRarity
                && _hud.SkillShopOwnedRarityOptionText == missingLabel
                && _hud.SkillShopOwnedRowCount == 0
                && _hud.SkillShopOwnedRarityEmpty
                && !_hud.SkillShopOwnedSearchEmpty
                && _hud.SkillShopOwnedEmptyVisible
                && _hud.SkillShopOwnedEmptyText == "这一稀有度还没有习得"
                && _hud.SkillShopOwnedEmptyActionText == "看全部稀有度";

            // 空态动作「看全部稀有度」走真实信号清稀有度并还原全量。
            resetOk = _hud.PressSkillShopOwnedEmptyAction()
                && _hud.SkillShopOwnedRarity == string.Empty
                && _hud.SkillShopOwnedRarityOptionText == "全部稀有度"
                && !_hud.SkillShopOwnedRarityEmpty
                && !_hud.SkillShopOwnedSearchEmpty
                && _hud.SkillShopOwnedRowCount == grantedDefs.Count
                && _hud.SkillShopOwnedHandlesText == expectedGranted;

            // 搜索非空且无命中时搜索空优先于稀有度空。
            int expectedHits = FilterByName(grantedDefs, sampleName).Count;
            string expectedHitHandles = JoinIds(FilterByName(grantedDefs, sampleName));
            _hud.SetSkillShopOwnedSearch(sampleName);
            _hud.SetSkillShopOwnedRarity(missingRarity);
            emptyOk &= _hud.SkillShopOwnedSearch == sampleName.Trim().ToLowerInvariant()
                && _hud.SkillShopOwnedRowCount == 0
                && _hud.SkillShopOwnedSearchEmpty
                && !_hud.SkillShopOwnedRarityEmpty
                && _hud.SkillShopOwnedEmptyText == "没有匹配的技能"
                && _hud.SkillShopOwnedEmptyActionText == "清除搜索"
                && _hud.SkillShopOwnedRarity == missingRarity;

            // 直接复位稀有度只清稀有度，不得清空搜索词。
            _hud.ResetSkillShopOwnedRarity();
            resetOk &= _hud.SkillShopOwnedRarity == string.Empty
                && _hud.SkillShopOwnedSearch == sampleName.Trim().ToLowerInvariant()
                && _hud.SkillShopOwnedRowCount == expectedHits
                && _hud.SkillShopOwnedHandlesText == expectedHitHandles
                && !_hud.SkillShopOwnedRarityEmpty;
        }
        else
        {
            _hud.SetSkillShopOwnedRarity(comboRarity);
            _hud.SetSkillShopOwnedSearch("__none__");
            emptyOk = _hud.SkillShopOwnedRarity == comboRarity
                && _hud.SkillShopOwnedSearch == "__none__"
                && _hud.SkillShopOwnedRowCount == 0
                && _hud.SkillShopOwnedSearchEmpty
                && !_hud.SkillShopOwnedRarityEmpty
                && _hud.SkillShopOwnedEmptyVisible
                && _hud.SkillShopOwnedEmptyText == "没有匹配的技能"
                && _hud.SkillShopOwnedEmptyActionText == "清除搜索";

            resetOk = _hud.PressSkillShopOwnedEmptyAction()
                && _hud.SkillShopOwnedSearch == string.Empty
                && _hud.SkillShopOwnedRarity == comboRarity
                && _hud.SkillShopOwnedRowCount == FilterByRarity(grantedDefs, comboRarity).Count
                && !_hud.SkillShopOwnedEmptyVisible;
            _hud.SetSkillShopOwnedSearch(sampleName);
            _hud.ResetSkillShopOwnedRarity();
            int expectedHits = FilterByName(grantedDefs, sampleName).Count;
            resetOk &= _hud.SkillShopOwnedRarity == string.Empty
                && _hud.SkillShopOwnedSearch == sampleName.Trim().ToLowerInvariant()
                && _hud.SkillShopOwnedRowCount == expectedHits
                && _hud.SkillShopOwnedHandlesText == JoinIds(FilterByName(grantedDefs, sampleName))
                && !_hud.SkillShopOwnedRarityEmpty;
        }

        _hud.ClearSkillShopOwnedSearch();
        _hud.ResetSkillShopOwnedRarity();
        noCommandOk &= NoCommandUnchanged();

        // detail：筛选态点首行详情仍打开既有浮层，关闭后筛选状态不变。
        _hud.SetSkillShopOwnedRarity(comboRarity);
        int detailRowsBefore = _hud.SkillShopOwnedRowCount;
        string detailHandlesBefore = _hud.SkillShopOwnedHandlesText;
        bool detailOk;
        if (detailRowsBefore > 0 && _hud.PressSkillShopOwnedDetail(0))
        {
            detailOk = _hud.SkillDetailOpen
                && _hud.SkillDetailTitle == _hud.SkillShopOwnedRowName(0)
                && _hud.SkillShopOwnedRarity == comboRarity
                && _hud.SkillShopOwnedRowCount == detailRowsBefore
                && _hud.SkillShopOwnedHandlesText == detailHandlesBefore;
            _hud.CloseSkillDetail();
            detailOk &= !_hud.SkillDetailOpen
                && _hud.SkillShopOwnedRarity == comboRarity
                && _hud.SkillShopOwnedRowCount == detailRowsBefore
                && _hud.SkillShopOwnedHandlesText == detailHandlesBefore;
        }
        else
        {
            detailOk = detailRowsBefore == 0;
        }

        _hud.ResetSkillShopOwnedRarity();
        noCommandOk &= NoCommandUnchanged();

        // restore：复位搜索/稀有度/排序 + 货架并关闭，避免影响后续 smoke 段。
        _hud.ClearSkillShopOwnedSearch();
        _hud.ResetSkillShopOwnedRarity();
        _hud.SetSkillShopOwnedSort("granted");
        _hud.SetSkillShopMode("shelf");
        _hud.CloseSkillShop();
        bool restoreOk = _hud.SkillShopOwnedRarity == string.Empty
            && _hud.SkillShopOwnedRarityOptionText == "全部稀有度"
            && _hud.SkillShopMode == "shelf"
            && _hud.SkillShopOwnedSearch == string.Empty
            && !_hud.SkillShopOwnedSearchEmpty
            && !_hud.SkillShopOwnedRarityEmpty
            && _hud.SkillShopOwnedRowCount == grantedDefs.Count
            && _hud.SkillShopOwnedHandlesText == expectedGranted
            && _hud.SkillShopOwnedSort == "granted"
            && _hud.SkillShopRowCount == slots;
        noCommandOk &= NoCommandUnchanged();

        bool ok = fieldOk
            && optionOk
            && filterOk
            && comboOk
            && sortKeptOk
            && emptyOk
            && resetOk
            && detailOk
            && noCommandOk
            && restoreOk;
        report = "skillOwnedRarity: field=" + fieldOk
            + " option=" + optionOk
            + " filter=" + filterOk
            + " combo=" + comboOk
            + " sortKept=" + sortKeptOk
            + " empty=" + emptyOk
            + " reset=" + resetOk
            + " detail=" + detailOk
            + " noCommand=" + noCommandOk
            + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        return ok;
    }
}
