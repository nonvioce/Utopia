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
    /// <summary>
    /// 第 90 批 smoke：技能商店「已习得」列表名称搜索（名称子串匹配 / 归一 / 与三态排序叠加 /
    /// 搜索空态与清除 / 详情浮层 / 切 tab 关开保持 / 零命令副作用）。
    /// 由 RunSmoke 调用；期望值全部从现场 sim.Rules.Skills / sim.Content.Skills 计算。
    /// </summary>
    private bool RunSkillOwnedSearchSmoke(out string report)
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

        // 近似 85/87 的授予做法：先尝试买货架一个，买不到走契约既有 GrantSkill，
        // 再补授到至少 2 条已习得以便搜索可区分。
        if (CollectGrantedDefinitions().Count < 2)
        {
            for (int slot = 0; slot < rules.ShopSlotCount; slot++)
            {
                int handle = rules.ShopSkillAt(slot);
                if (handle < 0 || !content.Skills.Contains(handle) || rules.IsGranted(handle))
                {
                    continue;
                }

                string skillId = content.Skills[handle].Id;
                if (!_simHost.ValidateBuySkill(skillId).IsSuccess)
                {
                    continue;
                }

                if (_simHost.TryBuySkill(skillId))
                {
                    _simHost.StepTicks(0);
                    break;
                }
            }
        }

        for (int handle = 0;
             handle < content.Skills.Count && CollectGrantedDefinitions().Count < 2;
             handle++)
        {
            if (!content.Skills.Contains(handle) || rules.IsGranted(handle))
            {
                continue;
            }

            CommandResult grant = sim.Execute(new GrantSkill(content.Skills[handle].Id));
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
        for (int slot = 0; slot < slots; slot++)
        {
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
                if (rules.IsShopSlotSold(slot) != soldStates[slot])
                {
                    return false;
                }
            }

            return true;
        }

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

        List<SkillDef> FilterExpected(string query)
        {
            string normalized = (query ?? string.Empty).Trim().ToLowerInvariant();
            var result = new List<SkillDef>();
            for (int i = 0; i < grantedDefs.Count; i++)
            {
                SkillDef definition = grantedDefs[i];
                if (normalized.Length == 0
                    || (definition.Name ?? string.Empty)
                        .ToLowerInvariant()
                        .Contains(normalized, StringComparison.Ordinal))
                {
                    result.Add(definition);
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

        string expectedGranted = JoinIds(grantedDefs);
        bool noCommandOk = true;

        // field：货架态搜索行隐藏；切已习得后可见，占位「搜索名称」，默认空搜索全量。
        Control searchRow = _hud.SkillShopOwnedSearchRow;
        LineEdit searchField = _hud.SkillShopOwnedSearchField;
        Button searchClear = _hud.SkillShopOwnedSearchClearButton;
        bool fieldOk = searchField.PlaceholderText == "搜索名称"
            && searchClear.Text == "清除"
            && !searchRow.Visible
            && !searchRow.IsVisibleInTree();
        _hud.SetSkillShopMode("owned");
        fieldOk &= _hud.SkillShopMode == "owned"
            && searchRow.Visible
            && searchRow.IsVisibleInTree()
            && searchField.Visible
            && searchField.IsVisibleInTree()
            && _hud.SkillShopOwnedSearch == string.Empty
            && _hud.SkillShopOwnedSearchText == string.Empty
            && !_hud.SkillShopOwnedSearchEmpty
            && _hud.SkillShopOwnedRowCount == grantedDefs.Count
            && _hud.SkillShopOwnedHandlesText == expectedGranted;
        noCommandOk &= NoCommandUnchanged() && ShelfUnchanged();

        // narrow：取一条已习得定义 D，按 D.Name 过滤出子集（granted 原序）；清空还原。
        _hud.SetSkillShopOwnedSort("granted");
        SkillDef sampleDef = grantedDefs.Count > 0 ? grantedDefs[0] : null!;
        string sampleName = sampleDef is null ? string.Empty : sampleDef.Name ?? string.Empty;
        string normalizedSample = sampleName.Trim().ToLowerInvariant();
        List<SkillDef> expectedNarrowDefs = FilterExpected(sampleName);
        string expectedNarrow = JoinIds(expectedNarrowDefs);
        _hud.SetSkillShopOwnedSearch(sampleName);
        bool narrowOk = sampleDef is not null
            && _hud.SkillShopOwnedSearch == normalizedSample
            && _hud.SkillShopOwnedRowCount == expectedNarrowDefs.Count
            && _hud.SkillShopOwnedHandlesText == expectedNarrow
            && !_hud.SkillShopOwnedSearchEmpty
            && expectedNarrowDefs.Count > 0;
        _hud.ClearSkillShopOwnedSearch();
        narrowOk &= _hud.SkillShopOwnedSearch == string.Empty
            && _hud.SkillShopOwnedSearchText == string.Empty
            && _hud.SkillShopOwnedRowCount == grantedDefs.Count
            && _hud.SkillShopOwnedHandlesText == expectedGranted
            && !_hud.SkillShopOwnedSearchEmpty;
        noCommandOk &= NoCommandUnchanged() && ShelfUnchanged();

        // normalize：前后空白 / 大小写归一；纯空白回到全量。
        _hud.SetSkillShopOwnedSearch("  " + sampleName + "  ");
        bool spacedOk = normalizedSample.Length > 0
            && _hud.SkillShopOwnedSearch == normalizedSample
            && _hud.SkillShopOwnedHandlesText == expectedNarrow;
        _hud.SetSkillShopOwnedSearch("  " + sampleName.ToUpperInvariant() + "  ");
        bool upperOk = _hud.SkillShopOwnedSearch == normalizedSample
            && _hud.SkillShopOwnedHandlesText == expectedNarrow;
        _hud.SetSkillShopOwnedSearch("   ");
        bool blankOk = _hud.SkillShopOwnedSearch == string.Empty
            && _hud.SkillShopOwnedRowCount == grantedDefs.Count
            && _hud.SkillShopOwnedHandlesText == expectedGranted
            && !_hud.SkillShopOwnedSearchEmpty;
        bool normalizeOk = spacedOk && upperOk && blankOk;
        noCommandOk &= NoCommandUnchanged() && ShelfUnchanged();

        // combined：选一个能命中且不全中的查询词，分别叠加名称 / 稀有度排序。
        string combinedQuery = string.Empty;
        for (int i = 0; i < grantedDefs.Count; i++)
        {
            string candidate = grantedDefs[i].Name ?? string.Empty;
            if (candidate.Trim().Length == 0)
            {
                continue;
            }

            List<SkillDef> matched = FilterExpected(candidate);
            if (matched.Count > 0 && matched.Count < grantedDefs.Count)
            {
                combinedQuery = candidate;
                break;
            }
        }

        if (combinedQuery.Length == 0 && grantedDefs.Count > 0)
        {
            combinedQuery = grantedDefs[0].Name ?? string.Empty;
        }

        List<SkillDef> combinedDefs = FilterExpected(combinedQuery);
        string expectedCombinedName = JoinIds(OrderExpected(combinedDefs, "name"));
        string expectedCombinedRarity = JoinIds(OrderExpected(combinedDefs, "rarity"));
        string combinedNormalized = combinedQuery.Trim().ToLowerInvariant();
        _hud.SetSkillShopOwnedSearch(combinedQuery);
        _hud.SetSkillShopOwnedSort("name");
        bool combinedNameOk = _hud.SkillShopOwnedSort == "name"
            && _hud.SkillShopOwnedSearch == combinedNormalized
            && _hud.SkillShopOwnedRowCount == combinedDefs.Count
            && _hud.SkillShopOwnedHandlesText == expectedCombinedName;
        _hud.SetSkillShopOwnedSort("rarity");
        bool combinedRarityOk = _hud.SkillShopOwnedSort == "rarity"
            && _hud.SkillShopOwnedSearch == combinedNormalized
            && _hud.SkillShopOwnedRowCount == combinedDefs.Count
            && _hud.SkillShopOwnedHandlesText == expectedCombinedRarity;
        _hud.SetSkillShopOwnedSort("granted");
        bool combinedOk = combinedQuery.Length > 0
            && combinedDefs.Count > 0
            && combinedNameOk
            && combinedRarityOk;
        noCommandOk &= NoCommandUnchanged() && ShelfUnchanged();

        // empty：无命中 → 搜索空态「没有匹配的技能 / 清除搜索」；货架槽位/金币/已习得数不变。
        _hud.SetSkillShopOwnedSearch("__none__");
        bool emptyOk = _hud.SkillShopOwnedSearch == "__none__"
            && _hud.SkillShopOwnedRowCount == 0
            && _hud.SkillShopOwnedSearchEmpty
            && _hud.SkillShopOwnedEmptyVisible
            && _hud.SkillShopOwnedEmptyText == "没有匹配的技能"
            && _hud.SkillShopOwnedEmptyActionText == "清除搜索"
            && _hud.SkillShopRowCount == slots
            && GoldOf(sim) == commandGold
            && rules.Granted.Count == commandGranted;
        noCommandOk &= NoCommandUnchanged() && ShelfUnchanged();

        // clear：空态动作清除（ClearOwnedSearch）与「清除」按钮 Pressed 真实信号链路都还原。
        bool emptyActionCleared = _hud.PressSkillShopOwnedEmptyAction();
        bool clearActionOk = emptyActionCleared
            && _hud.SkillShopOwnedSearch == string.Empty
            && _hud.SkillShopOwnedSearchText == string.Empty
            && !_hud.SkillShopOwnedSearchEmpty
            && !_hud.SkillShopOwnedEmptyVisible
            && _hud.SkillShopOwnedRowCount == grantedDefs.Count
            && _hud.SkillShopOwnedHandlesText == expectedGranted;
        _hud.SetSkillShopOwnedSearch(sampleName);
        _hud.PressSkillShopOwnedSearchClear();
        bool clearButtonOk = _hud.SkillShopOwnedSearch == string.Empty
            && _hud.SkillShopOwnedSearchText == string.Empty
            && !_hud.SkillShopOwnedSearchEmpty
            && !_hud.SkillShopOwnedEmptyVisible
            && _hud.SkillShopOwnedRowCount == grantedDefs.Count
            && _hud.SkillShopOwnedHandlesText == expectedGranted;
        bool clearOk = clearActionOk && clearButtonOk;
        noCommandOk &= NoCommandUnchanged() && ShelfUnchanged();

        // detail：过滤态点首行详情打开既有浮层，标题与过滤后首行一致，关闭后收起。
        _hud.SetSkillShopOwnedSearch(combinedQuery);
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

        noCommandOk &= NoCommandUnchanged() && ShelfUnchanged();

        // kept：切 tab、关开面板后搜索词与过滤结果保持。
        _hud.SetSkillShopOwnedSearch(sampleName);
        string keptHandles = _hud.SkillShopOwnedHandlesText;
        _hud.SetSkillShopMode("shelf");
        bool keptShelfOk = _hud.SkillShopOwnedSearch == normalizedSample;
        _hud.SetSkillShopMode("owned");
        bool keptOwnedOk = _hud.SkillShopOwnedSearch == normalizedSample
            && _hud.SkillShopOwnedRowCount == expectedNarrowDefs.Count
            && _hud.SkillShopOwnedHandlesText == keptHandles
            && keptHandles == expectedNarrow;
        _hud.CloseSkillShop();
        _hud.OpenSkillShop();
        bool keptReopenOk = _hud.SkillShopMode == "owned"
            && _hud.SkillShopOwnedSearch == normalizedSample
            && _hud.SkillShopOwnedRowCount == expectedNarrowDefs.Count
            && _hud.SkillShopOwnedHandlesText == keptHandles;
        bool keptOk = keptShelfOk && keptOwnedOk && keptReopenOk;
        noCommandOk &= NoCommandUnchanged() && ShelfUnchanged();

        // restore：清搜索 + 默认排序 + 货架并关闭，避免影响后续 smoke 段。
        _hud.ClearSkillShopOwnedSearch();
        _hud.SetSkillShopOwnedSort("granted");
        _hud.SetSkillShopMode("shelf");
        _hud.CloseSkillShop();
        bool restoreOk = _hud.SkillShopOwnedSearch == string.Empty
            && _hud.SkillShopOwnedSearchText == string.Empty
            && !_hud.SkillShopOwnedSearchEmpty
            && _hud.SkillShopOwnedSort == "granted"
            && _hud.SkillShopOwnedSortLabel == "排序：获得顺序"
            && _hud.SkillShopMode == "shelf"
            && _hud.SkillShopOwnedRowCount == grantedDefs.Count
            && _hud.SkillShopOwnedHandlesText == expectedGranted
            && _hud.SkillShopRowCount == slots;
        noCommandOk &= NoCommandUnchanged() && ShelfUnchanged();

        bool ok = fieldOk
            && narrowOk
            && normalizeOk
            && combinedOk
            && emptyOk
            && clearOk
            && detailOk
            && keptOk
            && noCommandOk
            && restoreOk;
        report = "skillOwnedSearch: field=" + fieldOk
            + " narrow=" + narrowOk
            + " normalize=" + normalizeOk
            + " combined=" + combinedOk
            + " empty=" + emptyOk
            + " clear=" + clearOk
            + " detail=" + detailOk
            + " kept=" + keptOk
            + " noCommand=" + noCommandOk
            + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        return ok;
    }
}
