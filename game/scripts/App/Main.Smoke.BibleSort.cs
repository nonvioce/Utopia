using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Content;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 83 批 smoke：图鉴列表排序三态（稀有度 / 稀有度↓ / 名称）。
    /// 由 RunSmoke 调用；期望顺序全部从 sim.Content.Bibles 现场计算，不写死条目分布。
    /// </summary>
    private bool RunBibleSortSmoke(out string report)
    {
        ISimulation sim = _simHost.Simulation;
        IContentTable<BibleDef> bibles = sim.Content.Bibles;
        int total = bibles.Count;

        List<int> Order(string sort)
        {
            var order = new List<int>(total);
            for (int handle = 0; handle < total; handle++)
            {
                order.Add(handle);
            }

            order.Sort((a, b) =>
            {
                int primary = sort switch
                {
                    "rarity_desc" => bibles[b].Rank.CompareTo(bibles[a].Rank),
                    "name" => string.CompareOrdinal(
                        bibles[a].Name ?? string.Empty,
                        bibles[b].Name ?? string.Empty),
                    _ => bibles[a].Rank.CompareTo(bibles[b].Rank),
                };
                return primary != 0
                    ? primary
                    : string.CompareOrdinal(bibles[a].Id, bibles[b].Id);
            });
            return order;
        }

        string Join(List<int> handles)
        {
            var parts = new List<string>(handles.Count);
            for (int i = 0; i < handles.Count; i++)
            {
                parts.Add(handles[i].ToString());
            }

            return string.Join(",", parts);
        }

        List<int> defaultOrder = Order("rarity");
        List<int> descOrder = Order("rarity_desc");
        List<int> nameOrder = Order("name");
        string expectedDefault = Join(defaultOrder);
        string expectedDesc = Join(descOrder);
        string expectedName = Join(nameOrder);

        int cropCount = 0;
        var cropNameOrder = new List<int>();
        for (int i = 0; i < nameOrder.Count; i++)
        {
            if ((bibles[nameOrder[i]].Kind ?? string.Empty) == "crop")
            {
                cropCount++;
                cropNameOrder.Add(nameOrder[i]);
            }
        }

        string expectedCropName = Join(cropNameOrder);

        _hud.OpenBible();
        bool rowCountStable = _hud.BibleRowCount == total;
        var disabledBefore = new List<bool>(total);
        for (int handle = 0; handle < total; handle++)
        {
            disabledBefore.Add(_hud.BibleDetailButtonDisabled(handle));
        }

        bool DetailStateMatches()
        {
            bool matches = true;
            for (int handle = 0; handle < total; handle++)
            {
                matches &= _hud.BibleDetailButtonDisabled(handle) == disabledBefore[handle];
            }

            return matches;
        }

        // 三态循环与非法值：rarity → rarity_desc → name → rarity；bogus 不改状态。
        bool defaultModeOk = _hud.BibleSort == "rarity"
            && _hud.BibleSortLabel == "排序：稀有度";
        _hud.CycleBibleSort();
        bool descModeOk = _hud.BibleSort == "rarity_desc"
            && _hud.BibleSortLabel == "排序：稀有度↓";
        rowCountStable &= _hud.BibleRowCount == total;
        _hud.CycleBibleSort();
        bool nameModeOk = _hud.BibleSort == "name"
            && _hud.BibleSortLabel == "排序：名称";
        rowCountStable &= _hud.BibleRowCount == total;
        _hud.CycleBibleSort();
        bool cycleBackOk = _hud.BibleSort == "rarity"
            && _hud.BibleSortLabel == "排序：稀有度";
        rowCountStable &= _hud.BibleRowCount == total;
        _hud.SetBibleSort("bogus");
        bool bogusOk = _hud.BibleSort == "rarity"
            && _hud.BibleSortLabel == "排序：稀有度";
        int modes = (defaultModeOk ? 1 : 0) + (descModeOk ? 1 : 0) + (nameModeOk ? 1 : 0);

        // 默认排序：Rank 升序 + Id 序数（不回归）。
        bool defaultOk = _hud.BibleSort == "rarity"
            && _hud.BibleHandlesText == expectedDefault;
        rowCountStable &= _hud.BibleRowCount == total;

        // 稀有度降序。
        _hud.SetBibleSort("rarity_desc");
        bool descOk = _hud.BibleSort == "rarity_desc"
            && _hud.BibleHandlesText == expectedDesc;
        bool detailStateOk = DetailStateMatches();
        rowCountStable &= _hud.BibleRowCount == total;

        // 名称：Name 序数升序 + Id 序数。
        _hud.SetBibleSort("name");
        bool nameOk = _hud.BibleSort == "name"
            && _hud.BibleHandlesText == expectedName;
        detailStateOk &= DetailStateMatches();
        rowCountStable &= _hud.BibleRowCount == total;

        // 切排序保留筛选：先回到 rarity，筛 crop 后再切 name（触发重建）。
        _hud.SetBibleSort("rarity");
        rowCountStable &= _hud.BibleRowCount == total;
        _hud.SetBibleFilter("crop");
        _hud.SetBibleSort("name");
        bool filterKeptOk = _hud.BibleFilter == "crop"
            && _hud.BibleVisibleRowCount == cropCount
            && _hud.BibleVisibleHandlesText == expectedCropName
            && _hud.BibleHandlesText == expectedName;
        rowCountStable &= _hud.BibleRowCount == total;
        _hud.SetBibleFilter(string.Empty);
        bool filterRestoreOk = _hud.BibleFilter.Length == 0
            && _hud.BibleVisibleRowCount == total
            && _hud.BibleVisibleHandlesText == expectedName;
        filterKeptOk &= filterRestoreOk;
        detailStateOk &= DetailStateMatches();
        rowCountStable &= _hud.BibleRowCount == total;

        // 面板常驻：关掉再打开保持当前排序。
        _hud.SetBibleSort("name");
        rowCountStable &= _hud.BibleRowCount == total;
        _hud.CloseBible();
        _hud.OpenBible();
        bool reopenedOk = _hud.BibleSort == "name"
            && _hud.BibleSortLabel == "排序：名称"
            && _hud.BibleHandlesText == expectedName;
        detailStateOk &= DetailStateMatches();
        rowCountStable &= _hud.BibleRowCount == total;

        // 还原默认排序与「全部」并关闭，避免影响后续 smoke。
        _hud.SetBibleSort("rarity");
        _hud.SetBibleFilter(string.Empty);
        bool restoredOk = _hud.BibleSort == "rarity"
            && _hud.BibleSortLabel == "排序：稀有度"
            && _hud.BibleFilter.Length == 0
            && _hud.BibleVisibleRowCount == total;
        rowCountStable &= _hud.BibleRowCount == total;
        _hud.CloseBible();

        bool ok = defaultModeOk
            && descModeOk
            && nameModeOk
            && cycleBackOk
            && bogusOk
            && defaultOk
            && descOk
            && nameOk
            && filterKeptOk
            && rowCountStable
            && detailStateOk
            && reopenedOk
            && restoredOk;

        report = "bibleSort: modes=" + modes
            + " default=" + defaultOk
            + " desc=" + descOk
            + " name=" + nameOk
            + " filterKept=" + filterKeptOk
            + " rowCountStable=" + rowCountStable
            + " detailState=" + detailStateOk
            + " reopened=" + reopenedOk
            + " ok=" + ok + "\n";
        return ok;
    }
}
