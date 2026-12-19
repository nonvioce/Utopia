using System;
using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Sim;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 82 批 smoke：图鉴分类筛选（全部/作物/产物）。
    /// 由 RunSmoke 调用；期望值从 sim.Content.Bibles 现场统计，不写死条目分布。
    /// </summary>
    private bool RunBibleFilterSmoke(out string report)
    {
        ISimulation sim = _simHost.Simulation;
        IContentTable<BibleDef> bibles = sim.Content.Bibles;
        int total = bibles.Count;
        var kinds = new List<string>();
        int cropCount = 0;
        int productCount = 0;
        int undiscoveredHandle = -1;
        for (int handle = 0; handle < total; handle++)
        {
            string kind = bibles[handle].Kind ?? string.Empty;
            if (kind.Length > 0 && !kinds.Contains(kind))
            {
                kinds.Add(kind);
            }

            if (kind == "crop")
            {
                cropCount++;
            }
            else if (kind == "product")
            {
                productCount++;
            }

            if (undiscoveredHandle < 0
                && TryReadBible(sim, handle, out BibleEntry entry)
                && !entry.Discovered)
            {
                undiscoveredHandle = handle;
            }
        }

        // 展示顺序与 BiblePanel.BuildRows 一致：Rank 升序，同 Rank 按 id 序数。
        var order = new List<int>(total);
        for (int handle = 0; handle < total; handle++)
        {
            order.Add(handle);
        }

        order.Sort((a, b) =>
        {
            int byRank = bibles[a].Rank.CompareTo(bibles[b].Rank);
            return byRank != 0
                ? byRank
                : string.CompareOrdinal(bibles[a].Id, bibles[b].Id);
        });
        var allHandles = new List<string>(total);
        for (int i = 0; i < order.Count; i++)
        {
            allHandles.Add(order[i].ToString());
        }

        string expectedAll = string.Join(",", allHandles);

        _hud.OpenBible();
        bool rowCountStable = _hud.BibleRowCount == total;
        int tabs = _hud.BibleFilterTabs;
        bool tabsOk = tabs == 1 + kinds.Count && _hud.BibleFilter.Length == 0;
        bool allOk = _hud.BibleVisibleRowCount == total
            && _hud.BibleVisibleHandlesText == expectedAll;
        rowCountStable &= _hud.BibleRowCount == total;

        _hud.SetBibleFilter("crop");
        bool cropsOk = _hud.BibleVisibleRowCount == cropCount;
        for (int handle = 0; handle < total; handle++)
        {
            bool expectedVisible = (bibles[handle].Kind ?? string.Empty) == "crop";
            cropsOk &= _hud.BibleRowVisible(handle) == expectedVisible;
        }

        cropsOk &= _hud.BibleRowCount == total;
        rowCountStable &= _hud.BibleRowCount == total;

        _hud.SetBibleFilter("product");
        bool productsOk = _hud.BibleVisibleRowCount == productCount;
        for (int handle = 0; handle < total; handle++)
        {
            bool expectedVisible = (bibles[handle].Kind ?? string.Empty) == "product";
            productsOk &= _hud.BibleRowVisible(handle) == expectedVisible;
        }

        productsOk &= _hud.BibleRowCount == total;
        rowCountStable &= _hud.BibleRowCount == total;

        _hud.SetBibleFilter(string.Empty);
        bool backToAllOk = _hud.BibleVisibleRowCount == total
            && _hud.BibleVisibleHandlesText == expectedAll;
        for (int handle = 0; handle < total; handle++)
        {
            backToAllOk &= _hud.BibleRowVisible(handle);
        }

        rowCountStable &= _hud.BibleRowCount == total;

        // 筛选只改显隐：未发现条目的详情按钮禁用态在切换筛选前后保持一致。
        bool detailStateOk = true;
        if (undiscoveredHandle >= 0)
        {
            bool before = _hud.BibleDetailButtonDisabled(undiscoveredHandle);
            string kind = bibles[undiscoveredHandle].Kind ?? string.Empty;
            _hud.SetBibleFilter(kind);
            bool during = _hud.BibleDetailButtonDisabled(undiscoveredHandle);
            bool duringVisible = _hud.BibleRowVisible(undiscoveredHandle);
            _hud.SetBibleFilter(string.Empty);
            bool after = _hud.BibleDetailButtonDisabled(undiscoveredHandle);
            detailStateOk = before && before == during && during == after && duringVisible;
        }
        else
        {
            // 兜底：没有未发现条目时，逐条核对切换筛选不改变详情按钮可用性。
            var beforeStates = new List<bool>(total);
            for (int handle = 0; handle < total; handle++)
            {
                beforeStates.Add(_hud.BibleDetailButtonDisabled(handle));
            }

            _hud.SetBibleFilter("crop");
            for (int handle = 0; handle < total; handle++)
            {
                detailStateOk &= _hud.BibleDetailButtonDisabled(handle) == beforeStates[handle];
            }

            _hud.SetBibleFilter("product");
            for (int handle = 0; handle < total; handle++)
            {
                detailStateOk &= _hud.BibleDetailButtonDisabled(handle) == beforeStates[handle];
            }

            _hud.SetBibleFilter(string.Empty);
            for (int handle = 0; handle < total; handle++)
            {
                detailStateOk &= _hud.BibleDetailButtonDisabled(handle) == beforeStates[handle];
            }
        }

        // 面板常驻：切走再打开保持上次筛选；结束后还原「全部」并关闭，避免影响后续 smoke。
        _hud.SetBibleFilter("product");
        rowCountStable &= _hud.BibleRowCount == total;
        _hud.CloseBible();
        _hud.OpenBible();
        bool reopenedOk = _hud.BibleFilter == "product"
            && _hud.BibleVisibleRowCount == productCount;
        rowCountStable &= _hud.BibleRowCount == total;
        _hud.SetBibleFilter(string.Empty);
        _hud.CloseBible();

        bool ok = tabsOk
            && allOk
            && cropsOk
            && productsOk
            && backToAllOk
            && detailStateOk
            && rowCountStable
            && reopenedOk
            && _hud.BibleFilter.Length == 0;

        report = "bibleFilter: tabs=" + tabs
            + " all=" + allOk
            + " crops=" + cropsOk
            + " products=" + productsOk
            + " backToAll=" + backToAllOk
            + " detailState=" + detailStateOk
            + " rowCountStable=" + rowCountStable
            + " reopened=" + reopenedOk
            + " ok=" + ok + "\n";
        return ok;
    }
}
