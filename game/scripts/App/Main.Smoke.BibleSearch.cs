using System;
using System.Collections.Generic;
using Funfun.Game.UI;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 92 项 smoke：图鉴列表名称搜索框（定义名子串匹配 / 归一 / 分类×未发现×搜索×排序叠加 /
    /// 搜索空态与清除 / 零命令副作用）。期望值全部从现场 sim.Content.Bibles 与 BibleEntry 计算。
    /// </summary>
    private bool RunBibleSearchSmoke(out string report)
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

        static string Normalize(string? text) =>
            (text ?? string.Empty).Trim().ToLowerInvariant();

        static bool NameMatches(string name, string normalizedQuery) =>
            normalizedQuery.Length == 0
            || (name ?? string.Empty).ToLowerInvariant()
                .Contains(normalizedQuery, StringComparison.Ordinal);

        List<int> Expected(string sort, string kind, bool onlyUndiscovered, string query)
        {
            string normalizedQuery = Normalize(query);
            List<int> order = Order(sort);
            var result = new List<int>(order.Count);
            for (int i = 0; i < order.Count; i++)
            {
                int handle = order[i];
                string rowKind = bibles[handle].Kind ?? string.Empty;
                if (kind.Length > 0 && rowKind != kind)
                {
                    continue;
                }

                if (onlyUndiscovered && Found(handle))
                {
                    continue;
                }

                if (!NameMatches(bibles[handle].Name, normalizedQuery))
                {
                    continue;
                }

                result.Add(handle);
            }

            return result;
        }

        List<int> defaultOrder = Order("rarity");
        string expectedDefaultAll = Join(defaultOrder);

        _hud.OpenBible();
        _hud.ResetBibleFilters();
        _hud.SetBibleSort("rarity");
        _hud.ClearBibleSearch();

        const string bibleVBoxPath = "SafeMargin/VBox/InfoSlot/BiblePanel/BibleVBox";
        Control? headerRow = _hud.GetNodeOrNull<Control>(bibleVBoxPath + "/HeaderRow");
        Control? filterRow = _hud.GetNodeOrNull<Control>(bibleVBoxPath + "/BibleFilterRow");
        Control? searchRow = _hud.GetNodeOrNull<Control>(bibleVBoxPath + "/BibleSearchRow");
        Control? scroll = _hud.GetNodeOrNull<Control>(bibleVBoxPath + "/BibleScroll");
        LineEdit? searchEdit = searchRow?.GetNodeOrNull<LineEdit>("BibleSearchEdit");
        Button? searchClear = searchRow?.GetNodeOrNull<Button>("BibleSearchClearButton");

        var kinds = new List<string>();
        for (int handle = 0; handle < total; handle++)
        {
            string kind = bibles[handle].Kind ?? string.Empty;
            if (kind.Length > 0 && !kinds.Contains(kind))
            {
                kinds.Add(kind);
            }
        }

        bool fieldOk = searchRow is HBoxContainer
            && searchEdit is not null
            && searchClear is not null
            && searchClear is TouchTarget
            && searchEdit.PlaceholderText == "搜索名称"
            && searchEdit.ClearButtonEnabled
            && searchClear.Text == "清除"
            && filterRow is not null
            && headerRow is not null
            && scroll is not null
            && searchRow.GetParent() == filterRow.GetParent()
            && headerRow.GetIndex() < filterRow.GetIndex()
            && filterRow.GetIndex() < searchRow.GetIndex()
            && searchRow.GetIndex() < scroll.GetIndex()
            && _hud.BibleFilterTabs == 1 + kinds.Count;
        if (fieldOk)
        {
            SettleBiblePanelLayoutForSmoke();
            Rect2 searchRect = searchRow!.GetGlobalRect();
            Rect2 filterRect = filterRow!.GetGlobalRect();
            Rect2 scrollRect = scroll!.GetGlobalRect();
            fieldOk = searchRect.Size.X > 0f
                && searchRect.Size.Y > 0f
                && filterRect.Size.Y > 0f
                && scrollRect.Size.Y > 0f
                && searchRect.Position.Y >= filterRect.End.Y - 0.5f
                && searchRect.End.Y <= scrollRect.Position.Y + 0.5f;
        }

        long baselineGold = GoldOf(sim);
        int baselineDiscovered = CountDiscoveredBibles(sim);
        int baselineBibleCount = bibles.Count;
        var baselineEntries = new List<(bool Discovered, int Count)>(total);
        for (int handle = 0; handle < total; handle++)
        {
            baselineEntries.Add(TryReadBible(sim, handle, out BibleEntry entry)
                ? (entry.Discovered, entry.Count)
                : (false, 0));
        }

        bool NoCommandUnchanged()
        {
            if (GoldOf(sim) != baselineGold
                || CountDiscoveredBibles(sim) != baselineDiscovered
                || sim.Content.Bibles.Count != baselineBibleCount)
            {
                return false;
            }

            for (int handle = 0; handle < total; handle++)
            {
                (bool discovered, int count) = baselineEntries[handle];
                if (TryReadBible(sim, handle, out BibleEntry entry))
                {
                    if (entry.Discovered != discovered || entry.Count != count)
                    {
                        return false;
                    }
                }
                else if (discovered)
                {
                    return false;
                }
            }

            return true;
        }

        bool noCommandOk = NoCommandUnchanged();
        bool narrowOk = false;
        bool normalizeOk = false;
        bool comboOk = false;
        bool undiscoveredOk = false;
        bool sortKeptOk = false;
        bool emptyOk = false;
        bool clearOk = false;
        bool restoreOk = false;

        // narrow：取现场第一条有名称条目的名称前 2 字（不足取整段）查询。
        string sampleName = string.Empty;
        for (int i = 0; i < total && sampleName.Length == 0; i++)
        {
            string candidate = (bibles[i].Name ?? string.Empty).Trim();
            if (candidate.Length > 0)
            {
                sampleName = candidate;
            }
        }

        string query = sampleName.Length >= 2 ? sampleName.Substring(0, 2) : sampleName;
        string normalizedQuery = Normalize(query);
        List<int> expectedNarrow = Expected("rarity", string.Empty, false, query);
        string expectedNarrowText = Join(expectedNarrow);
        if (query.Length > 0)
        {
            _hud.SetBibleSearch(query);
            narrowOk = expectedNarrow.Count > 0
                && _hud.BibleSearch == normalizedQuery
                && _hud.BibleSearchText == query
                && _hud.BibleVisibleRowCount == expectedNarrow.Count
                && _hud.BibleVisibleHandlesText == expectedNarrowText
                && _hud.BibleRowCount == total
                && !_hud.BibleSearchEmptyVisible
                && !_hud.BibleFilterEmptyVisible;
            noCommandOk &= NoCommandUnchanged();

            // normalize：两侧空白 + 大小写归一后与 narrow 一致；纯空白/空串不过滤。
            string spacedUpper = "  " + query.ToUpperInvariant() + "  ";
            _hud.SetBibleSearch(spacedUpper);
            bool spacedUpperOk = _hud.BibleSearch == normalizedQuery
                && _hud.BibleSearchText == spacedUpper
                && _hud.BibleVisibleRowCount == expectedNarrow.Count
                && _hud.BibleVisibleHandlesText == expectedNarrowText;
            _hud.SetBibleSearch(query.ToLowerInvariant());
            bool lowerOk = _hud.BibleSearch == normalizedQuery
                && _hud.BibleVisibleRowCount == expectedNarrow.Count
                && _hud.BibleVisibleHandlesText == expectedNarrowText;
            _hud.SetBibleSearch("   ");
            bool spacesBlankOk = _hud.BibleSearch == string.Empty
                && _hud.BibleSearchText == "   "
                && _hud.BibleVisibleRowCount == total
                && _hud.BibleVisibleHandlesText == expectedDefaultAll
                && !_hud.BibleSearchEmptyVisible;
            _hud.SetBibleSearch(string.Empty);
            bool emptyBlankOk = _hud.BibleSearch == string.Empty
                && _hud.BibleSearchText == string.Empty
                && _hud.BibleVisibleRowCount == total
                && _hud.BibleVisibleHandlesText == expectedDefaultAll;
            normalizeOk = spacedUpperOk && lowerOk && spacesBlankOk && emptyBlankOk;
            noCommandOk &= NoCommandUnchanged();

            // combo：分类 × 搜索两轴互不影响。
            string comboKind = kinds.Contains("crop")
                ? "crop"
                : (kinds.Count > 0 ? kinds[0] : string.Empty);
            string comboQuery = string.Empty;
            for (int handle = 0; handle < total && comboQuery.Length == 0; handle++)
            {
                if ((bibles[handle].Kind ?? string.Empty) != comboKind)
                {
                    continue;
                }

                string name = (bibles[handle].Name ?? string.Empty).Trim();
                if (name.Length > 0)
                {
                    comboQuery = name.Length >= 2 ? name.Substring(0, 2) : name;
                }
            }

            bool comboOkInner = false;
            if (comboKind.Length > 0 && comboQuery.Length > 0)
            {
                string comboNormalized = Normalize(comboQuery);
                string expectedComboText = Join(Expected("rarity", comboKind, false, comboQuery));
                string expectedAllWithQueryText = Join(Expected("rarity", string.Empty, false, comboQuery));

                _hud.SetBibleFilter(comboKind);
                bool filterSetKeptSearch = _hud.BibleFilter == comboKind
                    && _hud.BibleSearch == string.Empty;

                _hud.SetBibleSearch(comboQuery);
                List<int> comboExpected = Expected("rarity", comboKind, false, comboQuery);
                bool comboFilteredOk = _hud.BibleFilter == comboKind
                    && _hud.BibleSearch == comboNormalized
                    && _hud.BibleVisibleRowCount == comboExpected.Count
                    && _hud.BibleVisibleHandlesText == expectedComboText
                    && _hud.BibleRowCount == total;

                _hud.SetBibleFilter(string.Empty);
                List<int> allWithCombo = Expected("rarity", string.Empty, false, comboQuery);
                bool filterSwitchKeptSearch = _hud.BibleFilter == string.Empty
                    && _hud.BibleSearch == comboNormalized
                    && _hud.BibleVisibleRowCount == allWithCombo.Count
                    && _hud.BibleVisibleHandlesText == expectedAllWithQueryText;

                _hud.SetBibleFilter(comboKind);
                _hud.SetBibleSearch(" " + comboQuery.ToUpperInvariant() + " ");
                bool searchKeptFilter = _hud.BibleFilter == comboKind
                    && _hud.BibleSearch == comboNormalized
                    && _hud.BibleVisibleRowCount == comboExpected.Count
                    && _hud.BibleVisibleHandlesText == expectedComboText;

                _hud.SetBibleSearch(string.Empty);
                _hud.SetBibleFilter(string.Empty);
                comboOkInner = filterSetKeptSearch
                    && comboFilteredOk
                    && filterSwitchKeptSearch
                    && searchKeptFilter;
            }

            comboOk = comboOkInner;
            noCommandOk &= NoCommandUnchanged();

            // undiscovered：只看未发现 × 搜索互不影响，未发现行按定义名参与匹配。
            int undiscoveredHandle = -1;
            int discoveredHandle = -1;
            for (int i = 0; i < total; i++)
            {
                int handle = defaultOrder[i];
                if (Found(handle))
                {
                    if (discoveredHandle < 0)
                    {
                        discoveredHandle = handle;
                    }
                }
                else if (undiscoveredHandle < 0)
                {
                    undiscoveredHandle = handle;
                }
            }

            if (undiscoveredHandle >= 0)
            {
                string undiscoveredName = (bibles[undiscoveredHandle].Name ?? string.Empty).Trim();
                string undiscoveredQuery = undiscoveredName.Length >= 2
                    ? undiscoveredName.Substring(0, 2)
                    : undiscoveredName;
                if (undiscoveredQuery.Length > 0)
                {
                    string undiscoveredNormalized = Normalize(undiscoveredQuery);
                    List<int> expectedUndiscovered = Expected(
                        "rarity",
                        string.Empty,
                        true,
                        undiscoveredQuery);
                    string expectedUndiscoveredText = Join(expectedUndiscovered);
                    List<int> expectedOnlyUndiscovered = Expected(
                        "rarity",
                        string.Empty,
                        true,
                        string.Empty);

                    _hud.SetBibleSearch(undiscoveredQuery);
                    bool searchBeforeToggle = _hud.BibleSearch == undiscoveredNormalized;
                    _hud.SetBibleOnlyUndiscovered(true);
                    bool toggleKeptSearch = _hud.BibleOnlyUndiscovered
                        && _hud.BibleSearch == undiscoveredNormalized;

                    bool undiscoveredVisible = _hud.BibleRowVisible(undiscoveredHandle);
                    bool discoveredWithMatchHidden = true;
                    for (int handle = 0; handle < total; handle++)
                    {
                        if (Found(handle)
                            && NameMatches(bibles[handle].Name, undiscoveredNormalized)
                            && _hud.BibleRowVisible(handle))
                        {
                            discoveredWithMatchHidden = false;
                        }
                    }

                    bool filteredOk = _hud.BibleVisibleRowCount == expectedUndiscovered.Count
                        && _hud.BibleVisibleHandlesText == expectedUndiscoveredText
                        && _hud.BibleRowCount == total;

                    _hud.ClearBibleSearch();
                    bool clearKeptToggle = _hud.BibleSearch == string.Empty
                        && _hud.BibleOnlyUndiscovered
                        && _hud.BibleVisibleRowCount == expectedOnlyUndiscovered.Count
                        && _hud.BibleVisibleHandlesText == Join(expectedOnlyUndiscovered);

                    _hud.SetBibleOnlyUndiscovered(false);
                    bool toggleOffOk = !_hud.BibleOnlyUndiscovered
                        && _hud.BibleSearch == string.Empty
                        && _hud.BibleVisibleRowCount == total
                        && _hud.BibleVisibleHandlesText == expectedDefaultAll;

                    undiscoveredOk = searchBeforeToggle
                        && toggleKeptSearch
                        && undiscoveredVisible
                        && discoveredWithMatchHidden
                        && filteredOk
                        && clearKeptToggle
                        && toggleOffOk;
                }
            }

            noCommandOk &= NoCommandUnchanged();

            // sortKept：排序重建行后搜索仍生效，切排序不清搜索。
            _hud.SetBibleSort("name");
            _hud.SetBibleSearch(query);
            List<int> expectedNameQuery = Expected("name", string.Empty, false, query);
            bool nameSortOk = _hud.BibleSort == "name"
                && _hud.BibleSearch == normalizedQuery
                && _hud.BibleVisibleRowCount == expectedNameQuery.Count
                && _hud.BibleVisibleHandlesText == Join(expectedNameQuery);
            _hud.SetBibleSort("rarity_desc");
            List<int> expectedDescQuery = Expected("rarity_desc", string.Empty, false, query);
            bool descSortOk = _hud.BibleSort == "rarity_desc"
                && _hud.BibleSearch == normalizedQuery
                && _hud.BibleVisibleRowCount == expectedDescQuery.Count
                && _hud.BibleVisibleHandlesText == Join(expectedDescQuery);
            _hud.SetBibleSort("rarity");
            _hud.ClearBibleSearch();
            bool restoreSortOk = _hud.BibleSort == "rarity"
                && _hud.BibleSearch == string.Empty
                && _hud.BibleVisibleRowCount == total
                && _hud.BibleVisibleHandlesText == expectedDefaultAll;
            sortKeptOk = nameSortOk && descSortOk && restoreSortOk;
            noCommandOk &= NoCommandUnchanged();
        }

        // empty：搜索无命中空态优先于分类空态；分类空态可复位「全部」。
        _hud.SetBibleSearch("zzzz-no-match");
        bool searchEmptyOk = _hud.BibleSearch == "zzzz-no-match"
            && _hud.BibleVisibleRowCount == 0
            && _hud.BibleSearchEmptyVisible
            && _hud.BibleSearchEmptyText == "没有匹配的条目"
            && !_hud.BibleFilterEmptyVisible;
        _hud.SetBibleFilter("__none__");
        bool stackedSearchEmptyOk = _hud.BibleFilter == "__none__"
            && _hud.BibleVisibleRowCount == 0
            && _hud.BibleSearchEmptyVisible
            && _hud.BibleSearchEmptyText == "没有匹配的条目"
            && !_hud.BibleFilterEmptyVisible;
        _hud.ClearBibleSearch();
        bool categoryEmptyOk = _hud.BibleFilter == "__none__"
            && _hud.BibleSearch == string.Empty
            && !_hud.BibleSearchEmptyVisible
            && _hud.BibleFilterEmptyVisible
            && _hud.BibleFilterEmptyText == "这一类还没有记录"
            && _hud.BibleVisibleRowCount == 0;
        _hud.ResetBibleFilters();
        bool resetEmptyOk = _hud.BibleFilter == string.Empty
            && !_hud.BibleSearchEmptyVisible
            && !_hud.BibleFilterEmptyVisible
            && _hud.BibleVisibleRowCount == total
            && _hud.BibleVisibleHandlesText == expectedDefaultAll;
        emptyOk = searchEmptyOk && stackedSearchEmptyOk && categoryEmptyOk && resetEmptyOk;
        noCommandOk &= NoCommandUnchanged();

        // clear：真实信号清空搜索；ResetBibleFilters 不清搜索词。
        bool clearOkInner = false;
        if (query.Length > 0)
        {
            string comboKind = kinds.Contains("crop")
                ? "crop"
                : (kinds.Count > 0 ? kinds[0] : string.Empty);
            _hud.SetBibleSearch(query);
            _hud.SetBibleFilter(comboKind);
            _hud.SetBibleOnlyUndiscovered(true);
            _hud.ResetBibleFilters();
            bool resetKeepsSearch = _hud.BibleFilter == string.Empty
                && !_hud.BibleOnlyUndiscovered
                && _hud.BibleSearch == normalizedQuery
                && _hud.BibleVisibleRowCount == expectedNarrow.Count
                && _hud.BibleVisibleHandlesText == expectedNarrowText;
            _hud.ClearBibleSearch();

            _hud.SetBibleSearch(query);
            _hud.PressBibleSearchClear();
            bool pressClearOk = _hud.BibleSearch == string.Empty
                && _hud.BibleSearchText == string.Empty
                && _hud.BibleVisibleRowCount == total
                && _hud.BibleVisibleHandlesText == expectedDefaultAll
                && !_hud.BibleSearchEmptyVisible;
            clearOkInner = resetKeepsSearch && pressClearOk;
        }

        clearOk = clearOkInner;
        noCommandOk &= NoCommandUnchanged();

        // restore：清搜索 + 复位筛选 + 默认排序 + 关闭，避免影响后续 smoke。
        _hud.ClearBibleSearch();
        _hud.ResetBibleFilters();
        _hud.SetBibleSort("rarity");
        _hud.CloseBible();
        restoreOk = _hud.BibleSearch == string.Empty
            && _hud.BibleSearchText == string.Empty
            && !_hud.BibleSearchEmptyVisible
            && !_hud.BibleOpen
            && _hud.BibleFilter == string.Empty
            && !_hud.BibleOnlyUndiscovered
            && _hud.BibleSort == "rarity"
            && _hud.BibleVisibleRowCount == total
            && _hud.BibleVisibleHandlesText == expectedDefaultAll;
        noCommandOk &= NoCommandUnchanged();

        bool ok = fieldOk
            && narrowOk
            && normalizeOk
            && comboOk
            && undiscoveredOk
            && sortKeptOk
            && emptyOk
            && clearOk
            && noCommandOk
            && restoreOk;
        report = "bibleSearch: field=" + fieldOk
            + " narrow=" + narrowOk
            + " normalize=" + normalizeOk
            + " combo=" + comboOk
            + " undiscovered=" + undiscoveredOk
            + " sortKept=" + sortKeptOk
            + " empty=" + emptyOk
            + " clear=" + clearOk
            + " noCommand=" + noCommandOk
            + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        return ok;
    }

    /// <summary>
    /// 无帧 smoke 环境下强制完成一次图鉴面板容器布局（仅测试夹具，不改生产几何/落点口径）。
    /// </summary>
    private void SettleBiblePanelLayoutForSmoke()
    {
        Control safe = _hud.GetNode<Control>("SafeMargin");
        Control vbox = _hud.GetNode<Control>("SafeMargin/VBox");
        Control infoSlot = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot");
        Control panel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/BiblePanel");
        Control bibleVBox = panel.GetNode<Control>("BibleVBox");
        Control header = bibleVBox.GetNode<Control>("HeaderRow");
        Control filter = bibleVBox.GetNode<Control>("BibleFilterRow");
        Control search = bibleVBox.GetNode<Control>("BibleSearchRow");
        Control scroll = bibleVBox.GetNode<Control>("BibleScroll");
        Control rows = scroll.GetNode<Control>("BibleRows");
        safe.Notification((int)Container.NotificationSortChildren);
        vbox.Notification((int)Container.NotificationSortChildren);
        infoSlot.Notification((int)Container.NotificationSortChildren);
        panel.Notification((int)Container.NotificationSortChildren);
        bibleVBox.Notification((int)Container.NotificationSortChildren);
        header.Notification((int)Container.NotificationSortChildren);
        filter.Notification((int)Container.NotificationSortChildren);
        search.Notification((int)Container.NotificationSortChildren);
        scroll.Notification((int)Container.NotificationSortChildren);
        rows.UpdateMinimumSize();
        search.UpdateMinimumSize();
        filter.UpdateMinimumSize();
        scroll.UpdateMinimumSize();
        bibleVBox.UpdateMinimumSize();
        panel.UpdateMinimumSize();
    }
}
