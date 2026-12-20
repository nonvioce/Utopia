using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 84 批 smoke：图鉴「只看未发现」开关与筛选空态。
    /// 由 RunSmoke 调用；期望值全部从 sim.Content.Bibles 与现场 BibleEntry.Discovered 计算。
    /// </summary>
    private bool RunBibleUndiscoveredSmoke(out string report)
    {
        ISimulation sim = _simHost.Simulation;
        IContentTable<BibleDef> bibles = sim.Content.Bibles;
        int total = bibles.Count;

        bool Found(int handle) =>
            TryReadBible(sim, handle, out BibleEntry entry) && entry.Discovered;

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
        List<int> nameOrder = Order("name");
        string expectedDefaultAll = Join(defaultOrder);
        string expectedNameAll = Join(nameOrder);

        int discoveredCount = 0;
        int undiscoveredCount = 0;
        var undiscoveredDefault = new List<int>();
        var undiscoveredName = new List<int>();
        var cropUndiscovered = new List<int>();
        int cropUndiscoveredCount = 0;
        int discoveredHandle = -1;
        int undiscoveredHandle = -1;
        for (int i = 0; i < defaultOrder.Count; i++)
        {
            int handle = defaultOrder[i];
            if (Found(handle))
            {
                discoveredCount++;
                if (discoveredHandle < 0)
                {
                    discoveredHandle = handle;
                }
            }
            else
            {
                undiscoveredCount++;
                undiscoveredDefault.Add(handle);
                if (undiscoveredHandle < 0)
                {
                    undiscoveredHandle = handle;
                }

                if ((bibles[handle].Kind ?? string.Empty) == "crop")
                {
                    cropUndiscoveredCount++;
                    cropUndiscovered.Add(handle);
                }
            }
        }

        for (int i = 0; i < nameOrder.Count; i++)
        {
            int handle = nameOrder[i];
            if (!Found(handle))
            {
                undiscoveredName.Add(handle);
            }
        }

        string expectedUndiscovered = Join(undiscoveredDefault);
        string expectedUndiscoveredName = Join(undiscoveredName);
        string expectedCropUndiscovered = Join(cropUndiscovered);
        string expectedTitle = "图鉴 已发现 " + discoveredCount + "/" + total;

        _hud.OpenBible();
        Label titleLabel = _hud.GetNode<Label>(
            "SafeMargin/VBox/InfoSlot/BiblePanel/BibleVBox/HeaderRow/BibleTitle");
        var detailProbes = new List<int>();
        if (discoveredHandle >= 0)
        {
            detailProbes.Add(discoveredHandle);
        }

        if (undiscoveredHandle >= 0)
        {
            detailProbes.Add(undiscoveredHandle);
        }

        var detailBaseline = new List<bool>(detailProbes.Count);
        bool detailStateOk = true;
        for (int i = 0; i < detailProbes.Count; i++)
        {
            int handle = detailProbes[i];
            bool disabled = _hud.BibleDetailButtonDisabled(handle);
            detailBaseline.Add(disabled);
            detailStateOk &= disabled == !Found(handle);
        }

        bool DetailProbesMatch()
        {
            bool matches = true;
            for (int i = 0; i < detailProbes.Count; i++)
            {
                matches &= _hud.BibleDetailButtonDisabled(detailProbes[i]) == detailBaseline[i];
            }

            return matches;
        }

        bool toggleOk = !_hud.BibleOnlyUndiscovered
            && !_hud.BibleUndiscoveredButtonPressed
            && _hud.BibleUndiscoveredButtonLabel == "只看未发现";
        _hud.ToggleBibleOnlyUndiscovered();
        toggleOk &= _hud.BibleOnlyUndiscovered
            && _hud.BibleUndiscoveredButtonPressed
            && _hud.BibleUndiscoveredButtonLabel == "只看未发现";
        detailStateOk &= DetailProbesMatch();
        _hud.ToggleBibleOnlyUndiscovered();
        toggleOk &= !_hud.BibleOnlyUndiscovered && !_hud.BibleUndiscoveredButtonPressed;
        detailStateOk &= DetailProbesMatch();
        _hud.SetBibleOnlyUndiscovered(true);
        toggleOk &= _hud.BibleOnlyUndiscovered && _hud.BibleUndiscoveredButtonPressed;
        detailStateOk &= DetailProbesMatch();

        bool filteredOk = _hud.BibleVisibleHandlesText == expectedUndiscovered
            && _hud.BibleVisibleRowCount == undiscoveredCount
            && _hud.BibleRowCount == total
            && titleLabel.Text == expectedTitle;

        _hud.SetBibleFilter("crop");
        _hud.SetBibleOnlyUndiscovered(true);
        bool combinedOk = _hud.BibleVisibleHandlesText == expectedCropUndiscovered
            && _hud.BibleVisibleRowCount == cropUndiscoveredCount
            && _hud.BibleRowCount == total;
        for (int handle = 0; handle < total; handle++)
        {
            bool expectedVisible = !Found(handle)
                && (bibles[handle].Kind ?? string.Empty) == "crop";
            combinedOk &= _hud.BibleRowVisible(handle) == expectedVisible;
        }

        detailStateOk &= DetailProbesMatch();
        _hud.SetBibleFilter(string.Empty);
        combinedOk &= _hud.BibleFilter.Length == 0
            && _hud.BibleVisibleHandlesText == expectedUndiscovered
            && _hud.BibleVisibleRowCount == undiscoveredCount;

        _hud.ResetBibleFilters();
        _hud.SetBibleFilter("__none__");
        bool emptyOk = _hud.BibleFilter == "__none__"
            && _hud.BibleFilterEmptyVisible
            && _hud.BibleFilterEmptyText == "这一类还没有记录"
            && _hud.BibleVisibleRowCount == 0
            && _hud.BibleHandlesText == expectedDefaultAll;
        detailStateOk &= DetailProbesMatch();

        _hud.ResetBibleFilters();
        bool resetOk = _hud.BibleFilter.Length == 0
            && !_hud.BibleOnlyUndiscovered
            && !_hud.BibleUndiscoveredButtonPressed
            && !_hud.BibleFilterEmptyVisible
            && _hud.BibleVisibleRowCount == total
            && _hud.BibleVisibleHandlesText == expectedDefaultAll;
        detailStateOk &= DetailProbesMatch();

        _hud.SetBibleSort("name");
        _hud.SetBibleOnlyUndiscovered(true);
        bool sortKeptOk = _hud.BibleSort == "name"
            && _hud.BibleHandlesText == expectedNameAll
            && _hud.BibleVisibleHandlesText == expectedUndiscoveredName
            && _hud.BibleVisibleRowCount == undiscoveredCount
            && _hud.BibleRowCount == total;
        detailStateOk &= DetailProbesMatch();
        _hud.SetBibleSort("rarity");
        _hud.SetBibleOnlyUndiscovered(false);

        _hud.SetBibleFilter("crop");
        _hud.SetBibleOnlyUndiscovered(true);
        _hud.CloseBible();
        _hud.OpenBible();
        bool reopenedOk = _hud.BibleFilter == "crop"
            && _hud.BibleOnlyUndiscovered
            && _hud.BibleUndiscoveredButtonPressed
            && _hud.BibleVisibleHandlesText == expectedCropUndiscovered
            && _hud.BibleVisibleRowCount == cropUndiscoveredCount;
        detailStateOk &= DetailProbesMatch();

        _hud.ResetBibleFilters();
        _hud.SetBibleSort("rarity");
        bool restoredOk = _hud.BibleFilter.Length == 0
            && !_hud.BibleOnlyUndiscovered
            && !_hud.BibleUndiscoveredButtonPressed
            && _hud.BibleSort == "rarity"
            && !_hud.BibleFilterEmptyVisible
            && _hud.BibleVisibleRowCount == total;
        detailStateOk &= DetailProbesMatch();
        _hud.CloseBible();
        reopenedOk &= restoredOk;

        bool ok = toggleOk
            && filteredOk
            && combinedOk
            && emptyOk
            && resetOk
            && detailStateOk
            && sortKeptOk
            && reopenedOk;

        report = "bibleUndiscovered: toggle=" + toggleOk
            + " filtered=" + filteredOk
            + " combined=" + combinedOk
            + " empty=" + emptyOk
            + " reset=" + resetOk
            + " detailState=" + detailStateOk
            + " sortKept=" + sortKeptOk
            + " reopened=" + reopenedOk
            + " ok=" + ok + "\n";
        return ok;
    }
}
