using System;
using Funfun.Game.UI;
using Funfun.Sim;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 94 项 smoke：道具面板名称搜索框（道具名子串匹配 / 归一 / 搜索空态与清除 /
    /// 详情兼容 / 零命令副作用）。期望值全部从现场 sim.Content.Items 与 Rules 计算。
    /// </summary>
    private bool RunItemSearchSmoke(out string report)
    {
        ISimulation sim = _simHost.Simulation;
        IContentTable<ItemDef> items = sim.Content.Items;
        int total = items.Count;

        static string Normalize(string? text) =>
            (text ?? string.Empty).Trim().ToLowerInvariant();

        static bool NameMatches(string? name, string normalizedQuery) =>
            normalizedQuery.Length == 0
            || (name ?? string.Empty).ToLowerInvariant()
                .Contains(normalizedQuery, StringComparison.Ordinal);

        int ExpectedVisible(string query)
        {
            string normalizedQuery = Normalize(query);
            int visible = 0;
            for (int handle = 0; handle < total; handle++)
            {
                if (NameMatches(items[handle].Name, normalizedQuery))
                {
                    visible++;
                }
            }

            return visible;
        }

        _hud.OpenItems();
        _hud.ClearItemSearch();
        _hud.RefreshItems();

        const string itemPanelPath =
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ItemPanel";
        Control? panel = _hud.GetNodeOrNull<Control>(itemPanelPath);
        Control? header = _hud.GetNodeOrNull<Control>(itemPanelPath + "/ItemHeader");
        Control? scroll = _hud.GetNodeOrNull<Control>(itemPanelPath + "/ItemScroll");
        Control? searchRow = _hud.GetNodeOrNull<Control>(itemPanelPath + "/ItemSearchRow");
        LineEdit? searchEdit = _hud.GetNodeOrNull<LineEdit>(
            itemPanelPath + "/ItemSearchRow/ItemSearchEdit");
        Button? searchClear = _hud.GetNodeOrNull<Button>(
            itemPanelPath + "/ItemSearchRow/ItemSearchClearButton");

        bool fieldOk = searchRow is HBoxContainer
            && searchEdit is not null
            && searchClear is not null
            && searchClear is TouchTarget
            && searchEdit.PlaceholderText == "搜索名称"
            && searchEdit.ClearButtonEnabled
            && searchClear.Text == "清除"
            && header is not null
            && scroll is not null
            && panel is not null
            && searchRow.GetParent() == panel
            && header.GetIndex() < searchRow.GetIndex()
            && searchRow.GetIndex() < scroll.GetIndex()
            && _hud.ItemSearchField == searchEdit
            && _hud.ItemSearchClearButton == searchClear
            && _hud.ItemSearch == string.Empty
            && _hud.ItemSearchText == string.Empty
            && _hud.ItemVisibleRowCount == total
            && _hud.ItemRowCount == total
            && !_hud.ItemSearchEmpty
            && !_hud.ItemSearchEmptyVisible
            && _hud.ItemSearchEmptyText == "没有匹配的道具"
            && _hud.ItemSearchEmptyActionText == "清除搜索";

        long baselineGold = GoldOf(sim);
        int baselineCount = items.Count;
        var baselineLabels = new string[total];
        var baselineBuy = new bool[total];
        var baselineUse = new bool[total];
        var baselineUseAt = new bool[total];
        for (int handle = 0; handle < total; handle++)
        {
            string id = items[handle].Id;
            baselineLabels[handle] = _hud.ItemInventoryLabel(id);
            baselineBuy[handle] = _hud.ItemBuyEnabled(id);
            baselineUse[handle] = _hud.ItemUseEnabled(id);
            baselineUseAt[handle] = _hud.ItemUseAtEnabled(id);
        }

        bool NoCommandUnchanged()
        {
            if (GoldOf(sim) != baselineGold
                || sim.Content.Items.Count != baselineCount)
            {
                return false;
            }

            for (int handle = 0; handle < baselineCount; handle++)
            {
                string id = sim.Content.Items[handle].Id;
                if (_hud.ItemInventoryLabel(id) != baselineLabels[handle]
                    || _hud.ItemBuyEnabled(id) != baselineBuy[handle]
                    || _hud.ItemUseEnabled(id) != baselineUse[handle]
                    || _hud.ItemUseAtEnabled(id) != baselineUseAt[handle])
                {
                    return false;
                }
            }

            return true;
        }

        bool noCommandOk = NoCommandUnchanged();

        // narrow：取现场第一条有名称道具的名称前 2 字（不足取整段）作查询。
        string query = string.Empty;
        for (int handle = 0; handle < total && query.Length == 0; handle++)
        {
            string name = (items[handle].Name ?? string.Empty).Trim();
            if (name.Length > 0)
            {
                query = name.Length >= 2 ? name.Substring(0, 2) : name;
            }
        }

        string normalizedQuery = Normalize(query);
        int narrowExpected = ExpectedVisible(query);
        bool narrowOk = false;
        bool normalizeOk = false;
        bool detailOk = false;
        string hitId = string.Empty;
        if (query.Length > 0)
        {
            _hud.SetItemSearch(query);
            bool rowsMatch = true;
            for (int handle = 0; handle < total; handle++)
            {
                bool expectedVisible = NameMatches(items[handle].Name, normalizedQuery);
                rowsMatch &= _hud.ItemRowVisible(items[handle].Id) == expectedVisible;
                if (expectedVisible && hitId.Length == 0)
                {
                    hitId = items[handle].Id;
                }
            }

            narrowOk = narrowExpected > 0
                && hitId.Length > 0
                && _hud.ItemSearch == normalizedQuery
                && _hud.ItemSearchText == query
                && _hud.ItemVisibleRowCount == narrowExpected
                && _hud.ItemRowCount == total
                && rowsMatch
                && !_hud.ItemSearchEmpty
                && !_hud.ItemSearchEmptyVisible;
            noCommandOk &= NoCommandUnchanged();

            // normalize：两侧空白 + 大小写归一；纯空白不过滤；Id 不作匹配对象。
            string spacedUpper = "  " + query.ToUpperInvariant() + "  ";
            _hud.SetItemSearch(spacedUpper);
            bool spacedUpperOk = _hud.ItemSearch == normalizedQuery
                && _hud.ItemSearchText == spacedUpper
                && _hud.ItemVisibleRowCount == narrowExpected
                && _hud.ItemRowCount == total;
            _hud.SetItemSearch("   ");
            bool blankOk = _hud.ItemSearch == string.Empty
                && _hud.ItemSearchText == "   "
                && _hud.ItemVisibleRowCount == total
                && _hud.ItemRowCount == total
                && !_hud.ItemSearchEmpty;
            string probeId = items[0].Id;
            int idMatches = ExpectedVisible(probeId);
            _hud.SetItemSearch(probeId);
            bool idNotMatched = _hud.ItemSearch == Normalize(probeId)
                && _hud.ItemVisibleRowCount == idMatches
                && _hud.ItemSearchEmpty == (idMatches == 0 && total > 0);
            _hud.ClearItemSearch();
            normalizeOk = spacedUpperOk
                && blankOk
                && idNotMatched
                && _hud.ItemSearch == string.Empty
                && _hud.ItemVisibleRowCount == total;
            noCommandOk &= NoCommandUnchanged();

            // empty：无命中显示搜索空态，既有行数不重建。
            _hud.SetItemSearch("__none__");
            bool emptyOk = ExpectedVisible("__none__") == 0
                && _hud.ItemSearch == "__none__"
                && _hud.ItemVisibleRowCount == 0
                && _hud.ItemRowCount == total
                && _hud.ItemSearchEmpty
                && _hud.ItemSearchEmptyVisible
                && _hud.ItemSearchEmptyText == "没有匹配的道具"
                && _hud.ItemSearchEmptyActionText == "清除搜索";

            // clear：搜索空态下走清除按钮真实 Pressed 信号还原；SetSearch + ClearSearch 同样还原。
            _hud.PressItemSearchClear();
            bool pressClearOk = _hud.ItemSearch == string.Empty
                && _hud.ItemSearchText == string.Empty
                && _hud.ItemVisibleRowCount == _hud.ItemRowCount
                && !_hud.ItemSearchEmpty
                && !_hud.ItemSearchEmptyVisible;
            _hud.SetItemSearch(query);
            _hud.ClearItemSearch();
            bool apiClearOk = _hud.ItemSearch == string.Empty
                && _hud.ItemSearchText == string.Empty
                && _hud.ItemVisibleRowCount == total
                && !_hud.ItemSearchEmptyVisible;

            // detail：匹配态下命中行仍可打开详情；关闭后搜索与可见数保持。
            _hud.SetItemSearch(query);
            bool detailEnabled = _hud.ItemDetailEnabled(hitId);
            string searchBeforeDetail = _hud.ItemSearch;
            int visibleBeforeDetail = _hud.ItemVisibleRowCount;
            _hud.PressItemDetail(hitId);
            bool detailOpened = _hud.ItemDetailOpen;
            _hud.CloseItemDetail();
            bool detailClosed = !_hud.ItemDetailOpen;
            bool detailKept = _hud.ItemSearch == searchBeforeDetail
                && _hud.ItemVisibleRowCount == visibleBeforeDetail;
            detailOk = detailEnabled && detailOpened && detailClosed && detailKept;
            noCommandOk &= NoCommandUnchanged();

            // restore：清搜索还原全量并切回操作栏。
            _hud.ClearItemSearch();
            _hud.RefreshItems();
            _hud.OpenActions();
            bool restoreOk = _hud.ItemSearch == string.Empty
                && _hud.ItemSearchText == string.Empty
                && _hud.ItemVisibleRowCount == total
                && !_hud.ItemSearchEmpty
                && !_hud.ItemSearchEmptyVisible
                && !_hud.ItemPanelOpen;
            noCommandOk &= NoCommandUnchanged();

            bool clearOk = pressClearOk && apiClearOk;
            bool ok = fieldOk
                && narrowOk
                && normalizeOk
                && emptyOk
                && clearOk
                && detailOk
                && noCommandOk
                && restoreOk;
            report = "itemSearch: field=" + fieldOk
                + " narrow=" + narrowOk
                + " normalize=" + normalizeOk
                + " empty=" + emptyOk
                + " clear=" + clearOk
                + " detail=" + detailOk
                + " noCommand=" + noCommandOk
                + " restore=" + restoreOk
                + " ok=" + ok + "\n";
            return ok;
        }

        _hud.ClearItemSearch();
        _hud.RefreshItems();
        _hud.OpenActions();
        noCommandOk &= NoCommandUnchanged();
        report = "itemSearch: field=" + fieldOk
            + " narrow=False normalize=False empty=False clear=False detail=False"
            + " noCommand=" + noCommandOk + " restore=True ok=False\n";
        return false;
    }
}
