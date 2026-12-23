using System.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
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

    private async Task<bool> CheckGrowthPanelsAsync(ISimulation sim, StringBuilder report, Vector2 viewport)
    {
        bool ok = true;
        Control actionBar = _hud.GetNode<Control>("SafeMargin/VBox/ActionBar");
        // 成长面板：执照 + 研究树都放在滚动区里；行数必须等于内容表，
        // 行内按钮横向与纵向都不出面板，研究区有真实前置链。
        _hud.OpenGrowth();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control growthPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/GrowthPanel");
        Control growthLicenseList = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GrowthPanel/GrowthVBox/GrowthScroll/GrowthRows/LicenseList");
        Control growthResearchList = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GrowthPanel/GrowthVBox/GrowthScroll/GrowthRows/ResearchList");
        Rect2 growthRect = growthPanel.GetGlobalRect();
        int growthButtonsSeen = 0;
        bool growthDetailButtonsOk = true;
        bool growthRowsInside = growthPanel.Visible
            && growthRect.Size.Y > 0f
            && growthRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && growthRect.Position.X >= -0.5f
            && growthRect.End.X <= viewport.X + 0.5f;
        foreach (Control growthList in new[] { growthLicenseList, growthResearchList })
        {
            foreach (Node rowNode in growthList.GetChildren())
            {
                int rowButtons = 0;
                foreach (Node child in rowNode.GetChildren())
                {
                    if (child is not Button growthButton)
                    {
                        continue;
                    }

                    rowButtons++;
                    growthButtonsSeen++;
                    Rect2 buttonRect = growthButton.GetGlobalRect();
                    // 纵向超出面板的是滚动区里的后续行，只校验横向；
                    // 按钮不能跑到面板上沿之外。
                    growthRowsInside &= buttonRect.Size.X > 0f
                        && buttonRect.Size.Y > 0f
                        && buttonRect.Position.X >= growthRect.Position.X - 0.5f
                        && buttonRect.End.X <= growthRect.End.X + 0.5f
                        && buttonRect.Position.Y >= growthRect.Position.Y - 0.5f;
                    if (rowButtons == 1)
                    {
                        growthDetailButtonsOk &= growthButton.Text == "详情"
                            && growthButton is TouchTarget
                            && buttonRect.Size.X >= 96f - 0.5f;
                    }
                }

                growthDetailButtonsOk &= rowButtons == 2;
            }
        }

        bool growthPanelOk = growthRowsInside
            && _hud.LicenseRowCount == sim.Content.Licenses.Count
            && _hud.ResearchRowCount == sim.Content.Research.Count
            && growthButtonsSeen == (_hud.LicenseRowCount + _hud.ResearchRowCount) * 2
            && growthDetailButtonsOk
            && _hud.LicenseRowText("strawberry_license").Contains("草莓", StringComparison.Ordinal)
            && _hud.ResearchRowText("carrot_breed").Contains("前置", StringComparison.Ordinal);

        // 状态筛选行：三按钮「全部 / 可买 / 已完成」在 HeaderRow 与 GrowthScroll 之间，
        // 面板高 444（380+64）；默认「全部」，切档后可见行数与现场解锁/Validate 一致。
        Control growthHeader = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GrowthPanel/GrowthVBox/HeaderRow");
        Control growthFilterRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GrowthPanel/GrowthVBox/GrowthFilterRow");
        Control growthScroll = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GrowthPanel/GrowthVBox/GrowthScroll");
        Rect2 headerRect = growthHeader.GetGlobalRect();
        Rect2 filterRowRect = growthFilterRow.GetGlobalRect();
        Rect2 scrollRect = growthScroll.GetGlobalRect();
        string[] growthFilterLabels = { "全部", "可买", "已完成" };
        float[] growthFilterWidths = { 88f, 120f, 144f };
        var growthFilterRects = new List<Rect2>();
        bool growthFilterOk = growthPanel.Visible
            && growthRect.Size.Y > 0f
            && Mathf.Abs(growthRect.Size.Y - 508f) <= 1f
            && growthRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && growthRect.Position.X >= -0.5f
            && growthRect.End.X <= viewport.X + 0.5f
            && growthHeader.Visible
            && growthFilterRow.Visible
            && growthScroll.Visible
            && filterRowRect.Size.X > 0f
            && filterRowRect.Size.Y > 0f
            && filterRowRect.Position.Y >= headerRect.End.Y - 0.5f
            && filterRowRect.Position.Y >= growthRect.Position.Y - 0.5f
            && filterRowRect.End.Y <= scrollRect.Position.Y + 0.5f
            && filterRowRect.Position.X >= growthRect.Position.X - 0.5f
            && filterRowRect.End.X <= growthRect.End.X + 0.5f
            && _hud.GrowthFilterTabs == 3
            && _hud.GrowthFilter == string.Empty
            && _hud.GrowthFilterPressedAt(0)
            && !_hud.GrowthFilterPressedAt(1)
            && !_hud.GrowthFilterPressedAt(2)
            && _hud.GrowthVisibleRowCount == _hud.LicenseRowCount + _hud.ResearchRowCount;
        for (int i = 0; i < 3; i++)
        {
            Button filterButton = _hud.GrowthFilterButton(i);
            Rect2 filterRect = filterButton.GetGlobalRect();
            growthFilterOk &= filterButton is TouchTarget
                && filterButton.Visible
                && filterButton.IsVisibleInTree()
                && filterButton.Text == growthFilterLabels[i]
                && filterButton.GetParent() == growthFilterRow
                && filterRect.Size.X >= growthFilterWidths[i] - 0.5f
                && filterRect.Size.Y >= 56f - 0.5f
                && filterRect.Position.X >= growthRect.Position.X - 0.5f
                && filterRect.Position.Y >= growthRect.Position.Y - 0.5f
                && filterRect.End.X <= growthRect.End.X + 0.5f
                && filterRect.End.Y <= growthRect.End.Y + 0.5f;
            for (int j = 0; j < growthFilterRects.Count; j++)
            {
                growthFilterOk &= !growthFilterRects[j].Intersects(filterRect);
            }

            growthFilterRects.Add(filterRect);
        }

        int growthDoneExpected = 0;
        for (int h = 0; h < sim.Content.Licenses.Count; h++)
        {
            string id = sim.Content.Licenses[h].Id;
            sim.Content.Licenses.TryGet(id, out _, out int handle);
            if (sim.Rules.Unlocks.IsLicenseUnlocked(handle))
            {
                growthDoneExpected++;
            }
        }

        for (int h = 0; h < sim.Content.Research.Count; h++)
        {
            string id = sim.Content.Research[h].Id;
            sim.Content.Research.TryGet(id, out _, out int handle);
            if (sim.Rules.Unlocks.IsResearchUnlocked(handle))
            {
                growthDoneExpected++;
            }
        }

        int growthBuyExpected = 0;
        for (int h = 0; h < sim.Content.Licenses.Count; h++)
        {
            string id = sim.Content.Licenses[h].Id;
            sim.Content.Licenses.TryGet(id, out _, out int handle);
            if (!sim.Rules.Unlocks.IsLicenseUnlocked(handle)
                && _simHost.ValidateBuyLicense(id).IsSuccess)
            {
                growthBuyExpected++;
            }
        }

        for (int h = 0; h < sim.Content.Research.Count; h++)
        {
            string id = sim.Content.Research[h].Id;
            sim.Content.Research.TryGet(id, out _, out int handle);
            if (!sim.Rules.Unlocks.IsResearchUnlocked(handle)
                && _simHost.ValidateBuyResearch(id).IsSuccess)
            {
                growthBuyExpected++;
            }
        }

        int growthTotalRows = _hud.LicenseRowCount + _hud.ResearchRowCount;
        int growthLicenseRows = _hud.LicenseRowCount;
        int growthResearchRows = _hud.ResearchRowCount;
        _hud.SetGrowthFilter("done");
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        bool growthDoneEmpty = growthTotalRows > 0 && growthDoneExpected == 0;
        growthFilterOk &= _hud.GrowthFilter == "done"
            && _hud.GrowthFilterPressedAt(2)
            && !_hud.GrowthFilterPressedAt(0)
            && !_hud.GrowthFilterPressedAt(1)
            && _hud.LicenseRowCount == growthLicenseRows
            && _hud.ResearchRowCount == growthResearchRows
            && _hud.GrowthVisibleRowCount == growthDoneExpected
            && (growthDoneEmpty ? _hud.GrowthFilterEmptyVisible : !_hud.GrowthFilterEmptyVisible);
        _hud.SetGrowthFilter("buy");
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        bool growthBuyEmpty = growthTotalRows > 0 && growthBuyExpected == 0;
        growthFilterOk &= _hud.GrowthFilter == "buy"
            && _hud.GrowthFilterPressedAt(1)
            && !_hud.GrowthFilterPressedAt(0)
            && !_hud.GrowthFilterPressedAt(2)
            && _hud.LicenseRowCount == growthLicenseRows
            && _hud.ResearchRowCount == growthResearchRows
            && _hud.GrowthVisibleRowCount == growthBuyExpected
            && (growthBuyEmpty ? _hud.GrowthFilterEmptyVisible : !_hud.GrowthFilterEmptyVisible);
        _hud.SetGrowthFilter(string.Empty);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        growthFilterOk &= _hud.GrowthFilter == string.Empty
            && _hud.GrowthFilterPressedAt(0)
            && !_hud.GrowthFilterPressedAt(1)
            && !_hud.GrowthFilterPressedAt(2)
            && _hud.GrowthVisibleRowCount == growthTotalRows
            && !_hud.GrowthFilterEmptyVisible;

        // 名称搜索行：位于 HeaderRow 与 GrowthFilterRow 之间；默认空搜索全量，命中现场统计，
        // 无命中出搜索空态，清除后还原全量；测完复位再关面板。
        Control growthSearchRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GrowthPanel/GrowthVBox/GrowthSearchRow");
        Control growthSearchEditNode = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GrowthPanel/GrowthVBox/GrowthSearchRow/GrowthSearchEdit");
        Control growthSearchClearNode = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/GrowthPanel/GrowthVBox/GrowthSearchRow/GrowthSearchClearButton");
        Rect2 searchRowRect = growthSearchRow.GetGlobalRect();
        Rect2 searchEditRect = growthSearchEditNode.GetGlobalRect();
        Rect2 searchClearRect = growthSearchClearNode.GetGlobalRect();
        static bool OverlapBeyondHalf(Rect2 a, Rect2 b) =>
            a.Position.X + 0.5f < b.End.X
            && b.Position.X + 0.5f < a.End.X
            && a.Position.Y + 0.5f < b.End.Y
            && b.Position.Y + 0.5f < a.End.Y;
        bool InsideGrowthRect(Rect2 inner) =>
            inner.Position.X >= growthRect.Position.X - 0.5f
            && inner.Position.Y >= growthRect.Position.Y - 0.5f
            && inner.End.X <= growthRect.End.X + 0.5f
            && inner.End.Y <= growthRect.End.Y + 0.5f;
        bool growthSearchOk = growthPanel.Visible
            && growthRect.Size.Y > 0f
            && Mathf.Abs(growthRect.Size.Y - 508f) <= 1f
            && growthRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && growthRect.Position.X >= -0.5f
            && growthRect.End.X <= viewport.X + 0.5f
            && growthSearchRow is HBoxContainer
            && growthSearchRow.Visible
            && growthSearchRow.IsVisibleInTree()
            && growthSearchEditNode is LineEdit searchEdit
            && growthSearchClearNode is Button searchClear
            && searchClear is TouchTarget
            && searchEdit.Visible
            && searchEdit.IsVisibleInTree()
            && searchClear.Visible
            && searchClear.IsVisibleInTree()
            && growthSearchRow.GetParent() == growthFilterRow.GetParent()
            && searchEdit.GetParent() == growthSearchRow
            && searchClear.GetParent() == growthSearchRow
            && growthHeader.GetIndex() < growthSearchRow.GetIndex()
            && growthSearchRow.GetIndex() < growthFilterRow.GetIndex()
            && searchEdit.PlaceholderText == "搜索名称"
            && searchEdit.ClearButtonEnabled
            && searchClear.Text == "清除"
            && searchRowRect.Size.X > 0f
            && searchRowRect.Size.Y > 0f
            && searchEditRect.Size.X > 0f
            && searchEditRect.Size.Y >= 56f - 0.5f
            && searchClearRect.Size.X >= 88f - 0.5f
            && searchClearRect.Size.Y >= 56f - 0.5f
            && InsideGrowthRect(searchRowRect)
            && InsideGrowthRect(searchEditRect)
            && InsideGrowthRect(searchClearRect)
            && !OverlapBeyondHalf(searchEditRect, searchClearRect)
            && searchRowRect.Position.Y >= headerRect.End.Y - 0.5f
            && searchRowRect.End.Y <= filterRowRect.Position.Y + 0.5f
            && _hud.GrowthSearch == string.Empty
            && _hud.GrowthSearchMatchCount == _hud.LicenseRowCount + _hud.ResearchRowCount
            && _hud.GrowthVisibleRowCount == growthTotalRows
            && !_hud.GrowthSearchEmpty
            && !_hud.GrowthSearchEmptyVisible;

        string SearchNorm(string? text) =>
            (text ?? string.Empty).Trim().ToLowerInvariant();
        bool SearchNameMatches(string? name, string normalizedQuery) =>
            normalizedQuery.Length == 0
            || (name ?? string.Empty).ToLowerInvariant()
                .Contains(normalizedQuery, StringComparison.Ordinal);
        string searchQuery = string.Empty;
        for (int h = 0; h < sim.Content.Licenses.Count && searchQuery.Length == 0; h++)
        {
            string name = (sim.Content.Licenses[h].Name ?? string.Empty).Trim();
            if (name.Length > 0)
            {
                searchQuery = name.Length >= 2 ? name.Substring(0, 2) : name;
            }
        }

        for (int h = 0; h < sim.Content.Research.Count && searchQuery.Length == 0; h++)
        {
            string name = (sim.Content.Research[h].Name ?? string.Empty).Trim();
            if (name.Length > 0)
            {
                searchQuery = name.Length >= 2 ? name.Substring(0, 2) : name;
            }
        }

        string normalizedSearchQuery = SearchNorm(searchQuery);
        int expectedSearchHits = 0;
        for (int h = 0; h < sim.Content.Licenses.Count; h++)
        {
            if (SearchNameMatches(sim.Content.Licenses[h].Name, normalizedSearchQuery))
            {
                expectedSearchHits++;
            }
        }

        for (int h = 0; h < sim.Content.Research.Count; h++)
        {
            if (SearchNameMatches(sim.Content.Research[h].Name, normalizedSearchQuery))
            {
                expectedSearchHits++;
            }
        }

        if (searchQuery.Length > 0 && expectedSearchHits > 0)
        {
            _hud.SetGrowthSearch(searchQuery);
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            growthSearchOk &= _hud.GrowthSearch == normalizedSearchQuery
                && _hud.GrowthVisibleRowCount == expectedSearchHits
                && _hud.LicenseRowCount == growthLicenseRows
                && _hud.ResearchRowCount == growthResearchRows;
            _hud.SetGrowthSearch("__none__");
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            growthSearchOk &= _hud.GrowthSearchEmpty
                && _hud.GrowthSearchEmptyVisible
                && _hud.GrowthVisibleRowCount == 0;
            _hud.ClearGrowthSearch();
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            growthSearchOk &= _hud.GrowthSearch == string.Empty
                && _hud.GrowthVisibleRowCount == growthTotalRows
                && !_hud.GrowthSearchEmpty
                && !_hud.GrowthSearchEmptyVisible;
        }
        else
        {
            growthSearchOk = false;
        }

        // 排序循环按钮：挂在 GrowthFilterRow 行尾（3 个状态 tab 之后），170×56 TouchTarget、
        // 非 ToggleMode / 无 ButtonGroup；真实 Pressed 信号四档循环 + 现场现算首 Id。
        _hud.ClearGrowthSearch();
        _hud.SetGrowthFilter(string.Empty);
        _hud.SetGrowthSort(string.Empty);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        Button growthSortButton = _hud.GrowthSortButtonNode;
        Rect2 growthSortRect = growthSortButton.GetGlobalRect();

        int growthSortLicenseTotal = sim.Content.Licenses.Count;
        var growthSortLicenseIds = new string[growthSortLicenseTotal];
        var growthSortLicenseNames = new string[growthSortLicenseTotal];
        var growthSortLicenseCosts = new long[growthSortLicenseTotal];
        for (int h = 0; h < growthSortLicenseTotal; h++)
        {
            growthSortLicenseIds[h] = sim.Content.Licenses[h].Id;
            growthSortLicenseNames[h] = string.Empty;
            growthSortLicenseCosts[h] = 0;
            if (sim.Content.Licenses.TryGet(
                    growthSortLicenseIds[h],
                    out LicenseDef? licenseSortDef,
                    out _)
                && licenseSortDef is not null)
            {
                growthSortLicenseNames[h] = licenseSortDef.Name ?? string.Empty;
                growthSortLicenseCosts[h] = licenseSortDef.Cost;
            }
        }

        int growthSortResearchDepth(int handle, int guard)
        {
            if (guard > sim.Content.Research.Count)
            {
                return 0;
            }

            string requires = sim.Content.Research[handle].Requires;
            if (string.IsNullOrEmpty(requires)
                || !sim.Content.Research.TryGet(requires, out _, out int parent))
            {
                return 0;
            }

            return growthSortResearchDepth(parent, guard + 1) + 1;
        }

        int growthSortResearchTotal = sim.Content.Research.Count;
        var growthSortResearchDepths = new Dictionary<int, int>();
        var growthSortResearchOrder = new List<int>(growthSortResearchTotal);
        for (int h = 0; h < growthSortResearchTotal; h++)
        {
            growthSortResearchDepths[h] = growthSortResearchDepth(h, 0);
            growthSortResearchOrder.Add(h);
        }

        growthSortResearchOrder.Sort((a, b) =>
        {
            int depth = growthSortResearchDepths[a].CompareTo(growthSortResearchDepths[b]);
            return depth != 0 ? depth : a.CompareTo(b);
        });
        var growthSortResearchIds = new string[growthSortResearchTotal];
        var growthSortResearchNames = new string[growthSortResearchTotal];
        var growthSortResearchCosts = new long[growthSortResearchTotal];
        for (int i = 0; i < growthSortResearchTotal; i++)
        {
            string id = sim.Content.Research[growthSortResearchOrder[i]].Id;
            growthSortResearchIds[i] = id;
            growthSortResearchNames[i] = string.Empty;
            growthSortResearchCosts[i] = 0;
            if (sim.Content.Research.TryGet(
                    id,
                    out ResearchDef? researchSortDef,
                    out _)
                && researchSortDef is not null)
            {
                growthSortResearchNames[i] = researchSortDef.Name ?? string.Empty;
                growthSortResearchCosts[i] = researchSortDef.Cost;
            }
        }

        int[] GrowthSortOrder(int count, Comparison<int> compare)
        {
            var order = new List<int>(count);
            for (int h = 0; h < count; h++)
            {
                order.Add(h);
            }

            order.Sort(compare);
            return order.ToArray();
        }

        int[] GrowthSortOrderFor(string[] names, long[] costs, string sort)
        {
            int count = names.Length;
            if (sort == "name")
            {
                return GrowthSortOrder(count, (a, b) =>
                {
                    int primary = string.CompareOrdinal(
                        names[a].ToLowerInvariant(),
                        names[b].ToLowerInvariant());
                    if (primary != 0)
                    {
                        return primary;
                    }

                    int exact = string.CompareOrdinal(names[a], names[b]);
                    return exact != 0 ? exact : a.CompareTo(b);
                });
            }

            if (sort == "costAsc")
            {
                return GrowthSortOrder(count, (a, b) =>
                {
                    int primary = costs[a].CompareTo(costs[b]);
                    return primary != 0 ? primary : a.CompareTo(b);
                });
            }

            if (sort == "costDesc")
            {
                return GrowthSortOrder(count, (a, b) =>
                {
                    int primary = costs[b].CompareTo(costs[a]);
                    return primary != 0 ? primary : a.CompareTo(b);
                });
            }

            return GrowthSortOrder(count, (a, b) => a.CompareTo(b));
        }

        int[] growthSortLicenseDefaultOrder =
            GrowthSortOrderFor(growthSortLicenseNames, growthSortLicenseCosts, string.Empty);
        int[] growthSortLicenseNameOrder =
            GrowthSortOrderFor(growthSortLicenseNames, growthSortLicenseCosts, "name");
        int[] growthSortLicenseCostAscOrder =
            GrowthSortOrderFor(growthSortLicenseNames, growthSortLicenseCosts, "costAsc");
        int[] growthSortLicenseCostDescOrder =
            GrowthSortOrderFor(growthSortLicenseNames, growthSortLicenseCosts, "costDesc");
        int[] growthSortResearchDefaultOrder =
            GrowthSortOrderFor(growthSortResearchNames, growthSortResearchCosts, string.Empty);
        int[] growthSortResearchNameOrder =
            GrowthSortOrderFor(growthSortResearchNames, growthSortResearchCosts, "name");
        int[] growthSortResearchCostAscOrder =
            GrowthSortOrderFor(growthSortResearchNames, growthSortResearchCosts, "costAsc");
        int[] growthSortResearchCostDescOrder =
            GrowthSortOrderFor(growthSortResearchNames, growthSortResearchCosts, "costDesc");
        string GrowthSortLicenseFirstId(int[] order) =>
            growthSortLicenseTotal > 0 ? growthSortLicenseIds[order[0]] : string.Empty;
        string GrowthSortResearchFirstId(int[] order) =>
            growthSortResearchTotal > 0 ? growthSortResearchIds[order[0]] : string.Empty;

        bool growthSortOk = growthPanel.Visible
            && Mathf.Abs(growthRect.Size.Y - 508f) <= 1f
            && growthRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && growthRect.Position.X >= -0.5f
            && growthRect.End.X <= viewport.X + 0.5f
            && growthSortButton is TouchTarget growthSortTarget
            && growthSortButton.Visible
            && growthSortButton.IsVisibleInTree()
            && growthSortButton.Name == "GrowthSortButton"
            && growthSortButton.Text == "排序：默认"
            && growthSortButton.GetParent() == growthFilterRow
            && !growthSortTarget.ToggleMode
            && growthSortButton.ButtonGroup is null
            && growthSortButton.Size.X >= 170f - 0.5f
            && growthSortButton.Size.Y >= 56f - 0.5f
            && growthSortRect.Size.X >= 170f - 0.5f
            && growthSortRect.Size.Y >= 56f - 0.5f
            && InsideGrowthRect(growthSortRect)
            && growthSortRect.Position.X >= -0.5f
            && growthSortRect.End.X <= viewport.X + 0.5f
            && growthFilterRow.GetChildCount() == 3 + 1
            && growthFilterRow.GetChild(3) == growthSortButton
            && growthFilterRow.GetChild(0) == _hud.GrowthFilterButton(0)
            && growthFilterRow.GetChild(1) == _hud.GrowthFilterButton(1)
            && growthFilterRow.GetChild(2) == _hud.GrowthFilterButton(2)
            && _hud.GrowthFilterTabs == 3
            && _hud.GrowthFilter == string.Empty
            && _hud.GrowthFilterPressedAt(0)
            && _hud.GrowthSort == string.Empty
            && _hud.GrowthSortLabel == "排序：默认";
        for (int i = 0; i < growthFilterRects.Count; i++)
        {
            growthSortOk &= !OverlapBeyondHalf(growthFilterRects[i], growthSortRect);
        }

        _hud.GrowthSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        growthSortOk &= _hud.GrowthSort == "name"
            && _hud.GrowthSortLabel == "排序：名称"
            && _hud.GrowthSortButtonNode.Text == _hud.GrowthSortLabel;
        if (growthSortLicenseTotal > 0)
        {
            growthSortOk &= _hud.GrowthLicenseIdAt(0)
                == GrowthSortLicenseFirstId(growthSortLicenseNameOrder);
        }

        if (growthSortResearchTotal > 0)
        {
            growthSortOk &= _hud.GrowthResearchIdAt(0)
                == GrowthSortResearchFirstId(growthSortResearchNameOrder);
        }

        _hud.GrowthSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        growthSortOk &= _hud.GrowthSort == "costAsc"
            && _hud.GrowthSortLabel == "排序：费用↑"
            && _hud.GrowthSortButtonNode.Text == _hud.GrowthSortLabel;
        if (growthSortLicenseTotal > 0)
        {
            growthSortOk &= _hud.GrowthLicenseIdAt(0)
                == GrowthSortLicenseFirstId(growthSortLicenseCostAscOrder);
        }

        if (growthSortResearchTotal > 0)
        {
            growthSortOk &= _hud.GrowthResearchIdAt(0)
                == GrowthSortResearchFirstId(growthSortResearchCostAscOrder);
        }

        _hud.GrowthSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        growthSortOk &= _hud.GrowthSort == "costDesc"
            && _hud.GrowthSortLabel == "排序：费用↓"
            && _hud.GrowthSortButtonNode.Text == _hud.GrowthSortLabel;
        if (growthSortLicenseTotal > 0)
        {
            growthSortOk &= _hud.GrowthLicenseIdAt(0)
                == GrowthSortLicenseFirstId(growthSortLicenseCostDescOrder);
        }

        if (growthSortResearchTotal > 0)
        {
            growthSortOk &= _hud.GrowthResearchIdAt(0)
                == GrowthSortResearchFirstId(growthSortResearchCostDescOrder);
        }

        _hud.GrowthSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        growthSortOk &= _hud.GrowthSort == string.Empty
            && _hud.GrowthSortLabel == "排序：默认"
            && _hud.GrowthSortButtonNode.Text == _hud.GrowthSortLabel;
        if (growthSortLicenseTotal > 0)
        {
            growthSortOk &= _hud.GrowthLicenseIdAt(0)
                == GrowthSortLicenseFirstId(growthSortLicenseDefaultOrder);
        }

        if (growthSortResearchTotal > 0)
        {
            growthSortOk &= _hud.GrowthResearchIdAt(0)
                == GrowthSortResearchFirstId(growthSortResearchDefaultOrder);
        }

        _hud.SetGrowthSort(string.Empty);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        growthSortOk &= _hud.GrowthSort == string.Empty
            && _hud.GrowthSortLabel == "排序：默认"
            && _hud.GrowthSortButtonNode.Text == "排序：默认"
            && _hud.GrowthVisibleRowCount == growthTotalRows
            && !_hud.GrowthSearchEmptyVisible
            && !_hud.GrowthFilterEmptyVisible;
        if (growthSortLicenseTotal > 0)
        {
            growthSortOk &= _hud.GrowthLicenseIdAt(0)
                == GrowthSortLicenseFirstId(growthSortLicenseDefaultOrder)
                && _hud.GrowthLicenseIdAt(0) == growthSortLicenseIds[0];
        }

        if (growthSortResearchTotal > 0)
        {
            growthSortOk &= _hud.GrowthResearchIdAt(0)
                == GrowthSortResearchFirstId(growthSortResearchDefaultOrder)
                && _hud.GrowthResearchIdAt(0) == growthSortResearchIds[0];
        }

        _hud.SetGrowthSort(string.Empty);
        _hud.ClearGrowthSearch();
        _hud.ResetGrowthFilter();
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        _hud.CloseGrowth();

        // 城镇面板：场所 + 投资都放在滚动区里；行数必须等于内容表，
        // 行内按钮横向与纵向都不出面板，场所条件与投资分红有真实文案。
        _hud.OpenTown();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control townPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/TownPanel");
        Control townPlaceList = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/TownPanel/TownVBox/TownScroll/TownRows/PlaceList");
        Control townInvestmentList = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/TownPanel/TownVBox/TownScroll/TownRows/InvestmentList");
        Rect2 townRect = townPanel.GetGlobalRect();
        int townButtonsSeen = 0;
        bool townRowsInside = townPanel.Visible
            && townRect.Size.Y > 0f
            && townRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && townRect.Position.X >= -0.5f
            && townRect.End.X <= viewport.X + 0.5f;
        foreach (Control townList in new[] { townPlaceList, townInvestmentList })
        {
            foreach (Node rowNode in townList.GetChildren())
            {
                foreach (Node child in rowNode.GetChildren())
                {
                    if (child is not Button townButton)
                    {
                        continue;
                    }

                    townButtonsSeen++;
                    Rect2 buttonRect = townButton.GetGlobalRect();
                    townRowsInside &= buttonRect.Size.X > 0f
                        && buttonRect.Size.Y > 0f
                        && buttonRect.Position.X >= townRect.Position.X - 0.5f
                        && buttonRect.End.X <= townRect.End.X + 0.5f
                        && buttonRect.Position.Y >= townRect.Position.Y - 0.5f;
                }
            }
        }

        bool townPanelOk = townRowsInside
            && _hud.PlaceRowCount == sim.Content.Places.Count
            && _hud.InvestmentRowCount == sim.Content.Investments.Count
            && townButtonsSeen == (_hud.PlaceRowCount + _hud.InvestmentRowCount) * 2
            && _hud.PlaceRowText("farmers_market").Contains(
                "建成任意 3 栋建筑",
                StringComparison.Ordinal)
            && _hud.InvestmentRowText("bakery_bond").Contains(
                "月分红",
                StringComparison.Ordinal);

        // 名称搜索行：位于 HeaderRow 与 TownFilterRow 之间，面板高 508（444+64）；
        // 默认空搜索全量，命中现场统计，无命中出搜索空态，清除后还原全量；测完复位再关面板。
        Control townHeader = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/TownPanel/TownVBox/HeaderRow");
        Control townScroll = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/TownPanel/TownVBox/TownScroll");
        Control townSearchRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/TownPanel/TownVBox/TownSearchRow");
        Control townFilterRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/TownPanel/TownVBox/TownFilterRow");
        Control townSearchEditNode = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/TownPanel/TownVBox/TownSearchRow/TownSearchEdit");
        Control townSearchClearNode = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/TownPanel/TownVBox/TownSearchRow/TownSearchClearButton");
        Rect2 townHeaderRect = townHeader.GetGlobalRect();
        Rect2 townScrollRect = townScroll.GetGlobalRect();
        Rect2 townSearchRowRect = townSearchRow.GetGlobalRect();
        Rect2 townFilterRowRect = townFilterRow.GetGlobalRect();
        Rect2 townSearchEditRect = townSearchEditNode.GetGlobalRect();
        Rect2 townSearchClearRect = townSearchClearNode.GetGlobalRect();
        bool InsideTownRect(Rect2 inner) =>
            inner.Position.X >= townRect.Position.X - 0.5f
            && inner.Position.Y >= townRect.Position.Y - 0.5f
            && inner.End.X <= townRect.End.X + 0.5f
            && inner.End.Y <= townRect.End.Y + 0.5f;
        int townPlaceRows = _hud.PlaceRowCount;
        int townInvestmentRows = _hud.InvestmentRowCount;
        int townTotalRows = townPlaceRows + townInvestmentRows;
        bool townSearchOk = townPanel.Visible
            && townRect.Size.Y > 0f
            && Mathf.Abs(townRect.Size.Y - 508f) <= 1f
            && townRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && townRect.Position.X >= -0.5f
            && townRect.End.X <= viewport.X + 0.5f
            && townSearchRow is HBoxContainer
            && townSearchRow.Visible
            && townSearchRow.IsVisibleInTree()
            && townHeader.Visible
            && townFilterRow.Visible
            && townScroll.Visible
            && townSearchEditNode is LineEdit townSearchEdit
            && townSearchClearNode is Button townSearchClear
            && townSearchClear is TouchTarget
            && townSearchEdit.Visible
            && townSearchEdit.IsVisibleInTree()
            && townSearchClear.Visible
            && townSearchClear.IsVisibleInTree()
            && townSearchRow.GetParent() == townHeader.GetParent()
            && townSearchEdit.GetParent() == townSearchRow
            && townSearchClear.GetParent() == townSearchRow
            && townHeader.GetIndex() < townSearchRow.GetIndex()
            && townSearchRow.GetIndex() < townFilterRow.GetIndex()
            && townFilterRow.GetIndex() < townScroll.GetIndex()
            && townSearchEdit.PlaceholderText == "搜索名称"
            && townSearchEdit.ClearButtonEnabled
            && townSearchClear.Text == "清除"
            && townSearchRowRect.Size.X > 0f
            && townSearchRowRect.Size.Y > 0f
            && townSearchEditRect.Size.X > 0f
            && townSearchEditRect.Size.Y >= 56f - 0.5f
            && townSearchClearRect.Size.X >= 88f - 0.5f
            && townSearchClearRect.Size.Y >= 56f - 0.5f
            && InsideTownRect(townSearchRowRect)
            && InsideTownRect(townSearchEditRect)
            && InsideTownRect(townSearchClearRect)
            && !OverlapBeyondHalf(townSearchEditRect, townSearchClearRect)
            && townSearchRowRect.Position.Y >= townHeaderRect.End.Y - 0.5f
            && townSearchRowRect.End.Y <= townFilterRowRect.Position.Y + 0.5f
            && townFilterRowRect.End.Y <= townScrollRect.Position.Y + 0.5f
            && _hud.TownSearch == string.Empty
            && _hud.TownSearchMatchCount == townTotalRows
            && _hud.TownVisibleRowCount == townTotalRows
            && _hud.PlaceTitleVisible
            && _hud.InvestmentTitleVisible;

        string townSearchQuery = string.Empty;
        for (int h = 0; h < sim.Content.Places.Count && townSearchQuery.Length == 0; h++)
        {
            string name = (sim.Content.Places[h].Name ?? string.Empty).Trim();
            if (name.Length > 0)
            {
                townSearchQuery = name.Length >= 2 ? name.Substring(0, 2) : name;
            }
        }

        for (int h = 0; h < sim.Content.Investments.Count && townSearchQuery.Length == 0; h++)
        {
            string name = (sim.Content.Investments[h].Name ?? string.Empty).Trim();
            if (name.Length > 0)
            {
                townSearchQuery = name.Length >= 2 ? name.Substring(0, 2) : name;
            }
        }

        string normalizedTownSearchQuery = SearchNorm(townSearchQuery);
        int expectedTownSearchHits = 0;
        for (int h = 0; h < sim.Content.Places.Count; h++)
        {
            if (SearchNameMatches(sim.Content.Places[h].Name, normalizedTownSearchQuery))
            {
                expectedTownSearchHits++;
            }
        }

        for (int h = 0; h < sim.Content.Investments.Count; h++)
        {
            if (SearchNameMatches(sim.Content.Investments[h].Name, normalizedTownSearchQuery))
            {
                expectedTownSearchHits++;
            }
        }

        if (townSearchQuery.Length > 0 && expectedTownSearchHits > 0)
        {
            _hud.SetTownSearch(townSearchQuery);
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            townSearchOk &= _hud.TownSearch == normalizedTownSearchQuery
                && _hud.TownVisibleRowCount == expectedTownSearchHits
                && _hud.PlaceRowCount == townPlaceRows
                && _hud.InvestmentRowCount == townInvestmentRows;
            _hud.SetTownSearch("__none__");
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            townSearchOk &= _hud.TownSearchEmpty
                && _hud.TownSearchEmptyVisible
                && _hud.TownVisibleRowCount == 0
                && (sim.Content.Places.Count == 0 || !_hud.PlaceTitleVisible)
                && (sim.Content.Investments.Count == 0 || !_hud.InvestmentTitleVisible);
            _hud.ClearTownSearch();
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            townSearchOk &= _hud.TownSearch == string.Empty
                && _hud.TownVisibleRowCount == townTotalRows
                && _hud.TownSearchMatchCount == townTotalRows
                && !_hud.TownSearchEmpty
                && !_hud.TownSearchEmptyVisible
                && _hud.PlaceTitleVisible
                && _hud.InvestmentTitleVisible;
        }
        else
        {
            townSearchOk = false;
        }

        // 状态筛选行：三按钮「全部 / 可做 / 已完成」位于搜索行与 TownScroll 之间，
        // 面板高 508（444+64）；默认全部，切档后可见行数与现场 IsPlaceOpened /
        // SharesOf / Validate 一致，空档按现场出筛选空态。
        string[] townFilterLabels = { "全部", "可做", "已完成" };
        float[] townFilterWidths = { 88f, 120f, 144f };
        var townFilterRects = new List<Rect2>();
        bool townFilterOk = townPanel.Visible
            && townRect.Size.Y > 0f
            && Mathf.Abs(townRect.Size.Y - 508f) <= 1f
            && townRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && townRect.Position.X >= -0.5f
            && townRect.End.X <= viewport.X + 0.5f
            && townFilterRow.Visible
            && townFilterRow.IsVisibleInTree()
            && townFilterRowRect.Size.X > 0f
            && townFilterRowRect.Size.Y > 0f
            && townSearchRowRect.End.Y <= townFilterRowRect.Position.Y + 0.5f
            && townFilterRowRect.End.Y <= townScrollRect.Position.Y + 0.5f
            && townFilterRowRect.Position.Y >= townHeaderRect.End.Y - 0.5f
            && townFilterRowRect.Position.X >= townRect.Position.X - 0.5f
            && townFilterRowRect.End.X <= townRect.End.X + 0.5f
            && _hud.TownFilterTabs == 3
            && _hud.TownFilter == string.Empty
            && _hud.TownFilterPressedAt(0)
            && !_hud.TownFilterPressedAt(1)
            && !_hud.TownFilterPressedAt(2)
            && _hud.TownVisibleRowCount == townTotalRows
            && !_hud.TownFilterEmptyVisible;
        for (int i = 0; i < 3; i++)
        {
            Button townFilterButton = _hud.TownFilterButtonAt(i);
            Rect2 townFilterButtonRect = townFilterButton.GetGlobalRect();
            townFilterOk &= townFilterButton is TouchTarget
                && townFilterButton.Visible
                && townFilterButton.IsVisibleInTree()
                && townFilterButton.Text == townFilterLabels[i]
                && _hud.TownFilterTextAt(i) == townFilterLabels[i]
                && townFilterButton.GetParent() == townFilterRow
                && townFilterButtonRect.Size.X >= townFilterWidths[i] - 0.5f
                && townFilterButtonRect.Size.Y >= 56f - 0.5f
                && InsideTownRect(townFilterButtonRect);
            for (int j = 0; j < townFilterRects.Count; j++)
            {
                townFilterOk &= !OverlapBeyondHalf(townFilterRects[j], townFilterButtonRect);
            }

            townFilterRects.Add(townFilterButtonRect);
        }

        int townTodoExpected = 0;
        int townDoneExpected = 0;
        for (int h = 0; h < sim.Content.Places.Count; h++)
        {
            string id = sim.Content.Places[h].Id;
            bool valid = sim.Content.Places.TryGet(id, out PlaceDef? placeDef, out int handle)
                && handle >= 0
                && placeDef is not null;
            bool placeDone = valid && sim.Rules.Unlocks.IsPlaceOpened(handle);
            bool placeCanDo = valid
                && !placeDone
                && _simHost.ValidateOpenPlace(id).IsSuccess;
            if (placeDone)
            {
                townDoneExpected++;
            }

            if (placeCanDo)
            {
                townTodoExpected++;
            }
        }

        for (int h = 0; h < sim.Content.Investments.Count; h++)
        {
            string id = sim.Content.Investments[h].Id;
            bool valid = sim.Content.Investments.TryGet(
                    id,
                    out InvestmentDef? investmentDef,
                    out int handle)
                && handle >= 0
                && investmentDef is not null;
            int shares = valid ? TownPanel.SharesOf(sim, handle) : 0;
            bool investmentDone = valid && shares > 0 && investmentDef!.CostUpPercent <= 0;
            bool investmentCanDo = valid
                && !investmentDone
                && _simHost.ValidatePurchaseInvestment(id).IsSuccess;
            if (investmentDone)
            {
                townDoneExpected++;
            }

            if (investmentCanDo)
            {
                townTodoExpected++;
            }
        }

        _hud.PressTownFilter(1);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        bool townTodoEmpty = townTotalRows > 0 && townTodoExpected == 0;
        townFilterOk &= _hud.TownFilter == "todo"
            && _hud.TownFilterPressedAt(1)
            && !_hud.TownFilterPressedAt(0)
            && !_hud.TownFilterPressedAt(2)
            && _hud.TownVisibleRowCount == townTodoExpected
            && _hud.PlaceRowCount == sim.Content.Places.Count
            && _hud.InvestmentRowCount == sim.Content.Investments.Count
            && (townTodoEmpty
                ? _hud.TownFilterEmpty && _hud.TownFilterEmptyVisible
                : !_hud.TownFilterEmptyVisible);
        _hud.PressTownFilter(2);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        bool townDoneEmpty = townTotalRows > 0 && townDoneExpected == 0;
        townFilterOk &= _hud.TownFilter == "done"
            && _hud.TownFilterPressedAt(2)
            && !_hud.TownFilterPressedAt(0)
            && !_hud.TownFilterPressedAt(1)
            && _hud.TownVisibleRowCount == townDoneExpected
            && _hud.PlaceRowCount == sim.Content.Places.Count
            && _hud.InvestmentRowCount == sim.Content.Investments.Count
            && (townDoneEmpty
                ? _hud.TownFilterEmpty && _hud.TownFilterEmptyVisible
                : !_hud.TownFilterEmptyVisible);
        _hud.PressTownFilter(0);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        townFilterOk &= _hud.TownFilter == string.Empty
            && _hud.TownFilterPressedAt(0)
            && !_hud.TownFilterPressedAt(1)
            && !_hud.TownFilterPressedAt(2)
            && _hud.TownVisibleRowCount == townTotalRows
            && !_hud.TownFilterEmptyVisible
            && _hud.PlaceTitleVisible
            && _hud.InvestmentTitleVisible;

        // 排序循环按钮：挂在 TownFilterRow 行尾（3 个状态 tab 之后），170×56 TouchTarget、
        // 非 ToggleMode / 无 ButtonGroup；真实 Pressed 信号四档循环 + 现场现算首 Id。
        _hud.ClearTownSearch();
        _hud.SetTownFilter(string.Empty);
        _hud.SetTownSort(string.Empty);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        Button townSortButton = _hud.TownSortButtonNode;
        Rect2 townSortRect = townSortButton.GetGlobalRect();

        int townSortPlaceTotal = sim.Content.Places.Count;
        var townSortPlaceIds = new string[townSortPlaceTotal];
        var townSortPlaceNames = new string[townSortPlaceTotal];
        var townSortPlaceCosts = new long[townSortPlaceTotal];
        for (int h = 0; h < townSortPlaceTotal; h++)
        {
            townSortPlaceIds[h] = sim.Content.Places[h].Id;
            townSortPlaceNames[h] = string.Empty;
            townSortPlaceCosts[h] = 0;
            if (sim.Content.Places.TryGet(
                    townSortPlaceIds[h],
                    out PlaceDef? placeSortDef,
                    out _)
                && placeSortDef is not null)
            {
                townSortPlaceNames[h] = placeSortDef.Name ?? string.Empty;
                townSortPlaceCosts[h] = placeSortDef.Cost;
            }
        }

        int townSortInvestmentTotal = sim.Content.Investments.Count;
        var townSortInvestmentIds = new string[townSortInvestmentTotal];
        var townSortInvestmentNames = new string[townSortInvestmentTotal];
        var townSortInvestmentCosts = new long[townSortInvestmentTotal];
        for (int h = 0; h < townSortInvestmentTotal; h++)
        {
            townSortInvestmentIds[h] = sim.Content.Investments[h].Id;
            townSortInvestmentNames[h] = string.Empty;
            townSortInvestmentCosts[h] = 0;
            if (sim.Content.Investments.TryGet(
                    townSortInvestmentIds[h],
                    out InvestmentDef? investmentSortDef,
                    out _)
                && investmentSortDef is not null)
            {
                townSortInvestmentNames[h] = investmentSortDef.Name ?? string.Empty;
                townSortInvestmentCosts[h] = investmentSortDef.Cost;
            }
        }

        int[] TownSortOrder(int count, Comparison<int> compare)
        {
            var order = new List<int>(count);
            for (int h = 0; h < count; h++)
            {
                order.Add(h);
            }

            order.Sort(compare);
            return order.ToArray();
        }

        int[] TownSortOrderFor(string[] names, long[] costs, string sort)
        {
            int count = names.Length;
            if (sort == "name")
            {
                return TownSortOrder(count, (a, b) =>
                {
                    int primary = string.CompareOrdinal(
                        names[a].ToLowerInvariant(),
                        names[b].ToLowerInvariant());
                    if (primary != 0)
                    {
                        return primary;
                    }

                    int exact = string.CompareOrdinal(names[a], names[b]);
                    return exact != 0 ? exact : a.CompareTo(b);
                });
            }

            if (sort == "costAsc")
            {
                return TownSortOrder(count, (a, b) =>
                {
                    int primary = costs[a].CompareTo(costs[b]);
                    return primary != 0 ? primary : a.CompareTo(b);
                });
            }

            if (sort == "costDesc")
            {
                return TownSortOrder(count, (a, b) =>
                {
                    int primary = costs[b].CompareTo(costs[a]);
                    return primary != 0 ? primary : a.CompareTo(b);
                });
            }

            return TownSortOrder(count, (a, b) => a.CompareTo(b));
        }

        int[] townSortPlaceDefaultOrder =
            TownSortOrderFor(townSortPlaceNames, townSortPlaceCosts, string.Empty);
        int[] townSortPlaceNameOrder =
            TownSortOrderFor(townSortPlaceNames, townSortPlaceCosts, "name");
        int[] townSortPlaceCostAscOrder =
            TownSortOrderFor(townSortPlaceNames, townSortPlaceCosts, "costAsc");
        int[] townSortPlaceCostDescOrder =
            TownSortOrderFor(townSortPlaceNames, townSortPlaceCosts, "costDesc");
        int[] townSortInvestmentDefaultOrder =
            TownSortOrderFor(townSortInvestmentNames, townSortInvestmentCosts, string.Empty);
        int[] townSortInvestmentNameOrder =
            TownSortOrderFor(townSortInvestmentNames, townSortInvestmentCosts, "name");
        int[] townSortInvestmentCostAscOrder =
            TownSortOrderFor(townSortInvestmentNames, townSortInvestmentCosts, "costAsc");
        int[] townSortInvestmentCostDescOrder =
            TownSortOrderFor(townSortInvestmentNames, townSortInvestmentCosts, "costDesc");
        string TownSortPlaceFirstId(int[] order) =>
            townSortPlaceTotal > 0 ? townSortPlaceIds[order[0]] : string.Empty;
        string TownSortInvestmentFirstId(int[] order) =>
            townSortInvestmentTotal > 0 ? townSortInvestmentIds[order[0]] : string.Empty;

        bool townSortOk = townPanel.Visible
            && Mathf.Abs(townRect.Size.Y - 508f) <= 1f
            && townRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && townRect.Position.X >= -0.5f
            && townRect.End.X <= viewport.X + 0.5f
            && townSortButton is TouchTarget townSortTarget
            && townSortButton.Visible
            && townSortButton.IsVisibleInTree()
            && townSortButton.Name == "TownSortButton"
            && townSortButton.Text == "排序：默认"
            && townSortButton.GetParent() == townFilterRow
            && !townSortTarget.ToggleMode
            && townSortButton.ButtonGroup is null
            && townSortButton.Size.X >= 170f - 0.5f
            && townSortButton.Size.Y >= 56f - 0.5f
            && townSortRect.Size.X >= 170f - 0.5f
            && townSortRect.Size.Y >= 56f - 0.5f
            && InsideTownRect(townSortRect)
            && townSortRect.Position.X >= -0.5f
            && townSortRect.End.X <= viewport.X + 0.5f
            && townFilterRow.GetChildCount() == 3 + 1
            && townFilterRow.GetChild(3) == townSortButton
            && townFilterRow.GetChild(0) == _hud.TownFilterButtonAt(0)
            && townFilterRow.GetChild(1) == _hud.TownFilterButtonAt(1)
            && townFilterRow.GetChild(2) == _hud.TownFilterButtonAt(2)
            && _hud.TownFilterTabs == 3
            && _hud.TownFilter == string.Empty
            && _hud.TownFilterPressedAt(0)
            && _hud.TownSort == string.Empty
            && _hud.TownSortLabel == "排序：默认";
        for (int i = 0; i < townFilterRects.Count; i++)
        {
            townSortOk &= !OverlapBeyondHalf(townFilterRects[i], townSortRect);
        }

        _hud.TownSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        townSortOk &= _hud.TownSort == "name"
            && _hud.TownSortLabel == "排序：名称"
            && _hud.TownSortButtonNode.Text == _hud.TownSortLabel;
        if (townSortPlaceTotal > 0)
        {
            townSortOk &= _hud.TownPlaceIdAt(0) == TownSortPlaceFirstId(townSortPlaceNameOrder);
        }

        if (townSortInvestmentTotal > 0)
        {
            townSortOk &= _hud.TownInvestmentIdAt(0)
                == TownSortInvestmentFirstId(townSortInvestmentNameOrder);
        }

        _hud.TownSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        townSortOk &= _hud.TownSort == "costAsc"
            && _hud.TownSortLabel == "排序：费用↑"
            && _hud.TownSortButtonNode.Text == _hud.TownSortLabel;
        if (townSortPlaceTotal > 0)
        {
            townSortOk &= _hud.TownPlaceIdAt(0)
                == TownSortPlaceFirstId(townSortPlaceCostAscOrder);
        }

        if (townSortInvestmentTotal > 0)
        {
            townSortOk &= _hud.TownInvestmentIdAt(0)
                == TownSortInvestmentFirstId(townSortInvestmentCostAscOrder);
        }

        _hud.TownSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        townSortOk &= _hud.TownSort == "costDesc"
            && _hud.TownSortLabel == "排序：费用↓"
            && _hud.TownSortButtonNode.Text == _hud.TownSortLabel;
        if (townSortPlaceTotal > 0)
        {
            townSortOk &= _hud.TownPlaceIdAt(0)
                == TownSortPlaceFirstId(townSortPlaceCostDescOrder);
        }

        if (townSortInvestmentTotal > 0)
        {
            townSortOk &= _hud.TownInvestmentIdAt(0)
                == TownSortInvestmentFirstId(townSortInvestmentCostDescOrder);
        }

        _hud.TownSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        townSortOk &= _hud.TownSort == string.Empty
            && _hud.TownSortLabel == "排序：默认"
            && _hud.TownSortButtonNode.Text == _hud.TownSortLabel;
        if (townSortPlaceTotal > 0)
        {
            townSortOk &= _hud.TownPlaceIdAt(0)
                == TownSortPlaceFirstId(townSortPlaceDefaultOrder);
        }

        if (townSortInvestmentTotal > 0)
        {
            townSortOk &= _hud.TownInvestmentIdAt(0)
                == TownSortInvestmentFirstId(townSortInvestmentDefaultOrder);
        }

        _hud.SetTownSort(string.Empty);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        townSortOk &= _hud.TownSort == string.Empty
            && _hud.TownSortLabel == "排序：默认"
            && _hud.TownSortButtonNode.Text == "排序：默认"
            && _hud.TownVisibleRowCount == townTotalRows
            && !_hud.TownSearchEmptyVisible
            && !_hud.TownFilterEmptyVisible;
        if (townSortPlaceTotal > 0)
        {
            townSortOk &= _hud.TownPlaceIdAt(0)
                == TownSortPlaceFirstId(townSortPlaceDefaultOrder)
                && _hud.TownPlaceIdAt(0) == townSortPlaceIds[0];
        }

        if (townSortInvestmentTotal > 0)
        {
            townSortOk &= _hud.TownInvestmentIdAt(0)
                == TownSortInvestmentFirstId(townSortInvestmentDefaultOrder)
                && _hud.TownInvestmentIdAt(0) == townSortInvestmentIds[0];
        }

        _hud.SetTownFilter(string.Empty);
        _hud.ClearTownSearch();
        _hud.CloseTown();

        // 观光面板：行数必须等于内容表，行内按钮横向与纵向都不出面板，
        // 评分、发现条件与状态文案有真实内容。
        _hud.OpenTours();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control tourPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/TourPanel");
        Control tourList = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/TourPanel/TourVBox/TourScroll/TourRows/TourList");
        Rect2 tourRect = tourPanel.GetGlobalRect();
        int tourButtonsSeen = 0;
        bool tourRowsInside = tourPanel.Visible
            && tourRect.Size.Y > 0f
            && tourRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && tourRect.Position.X >= -0.5f
            && tourRect.End.X <= viewport.X + 0.5f;
        foreach (Node rowNode in tourList.GetChildren())
        {
            foreach (Node child in rowNode.GetChildren())
            {
                if (child is not Button tourButton)
                {
                    continue;
                }

                tourButtonsSeen++;
                Rect2 buttonRect = tourButton.GetGlobalRect();
                tourRowsInside &= buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && buttonRect.Position.X >= tourRect.Position.X - 0.5f
                    && buttonRect.End.X <= tourRect.End.X + 0.5f
                    && buttonRect.Position.Y >= tourRect.Position.Y - 0.5f;
            }
        }

        bool tourPanelOk = tourRowsInside
            && _hud.TourRowCount == sim.Content.Tours.Count
            && tourButtonsSeen == _hud.TourRowCount * 2
            && _hud.TourRowText("farm_walk").Contains("建筑 3 栋", StringComparison.Ordinal)
            && _hud.TourRowText("starlight").Contains("仓库有 草莓", StringComparison.Ordinal);

        // 状态筛选行：四按钮「全部 / 未发现 / 已发现 / 冷却中」位于 HeaderRow 与 TourScroll 之间，
        // 面板高 508（444+64）；默认全部，切档后可见行数按现场 Rules.Tours 的发现 / 冷却状态现算。
        Control tourHeader = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/TourPanel/TourVBox/HeaderRow");
        Control tourScroll = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/TourPanel/TourVBox/TourScroll");
        Control tourFilterRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/TourPanel/TourVBox/TourFilterRow");
        Rect2 tourHeaderRect = tourHeader.GetGlobalRect();
        Rect2 tourScrollRect = tourScroll.GetGlobalRect();
        Rect2 tourFilterRowRect = tourFilterRow.GetGlobalRect();
        bool InsideTourRect(Rect2 inner) =>
            inner.Position.X >= tourRect.Position.X - 0.5f
            && inner.Position.Y >= tourRect.Position.Y - 0.5f
            && inner.End.X <= tourRect.End.X + 0.5f
            && inner.End.Y <= tourRect.End.Y + 0.5f;

        int tourAllCount = 0;
        int tourUndiscoveredExpected = 0;
        int tourDiscoveredExpected = 0;
        int tourCooldownExpected = 0;
        for (int h = 0; h < sim.Content.Tours.Count; h++)
        {
            string tourId = sim.Content.Tours[h].Id;
            if (!sim.Content.Tours.TryGet(tourId, out TourDef? tourDef, out int tourHandle)
                || tourDef is null)
            {
                continue;
            }

            tourAllCount++;
            bool tourDiscoveredNow = sim.Rules.Tours.IsTourDiscovered(tourHandle);
            bool tourCooldownNow = sim.Rules.Tours.IsTourOnCooldown(tourHandle);
            if (!tourDiscoveredNow)
            {
                tourUndiscoveredExpected++;
            }
            else if (tourCooldownNow)
            {
                tourCooldownExpected++;
            }
            else
            {
                tourDiscoveredExpected++;
            }
        }

        string[] tourFilterLabels = { "全部", "未发现", "已发现", "冷却中" };
        float[] tourFilterWidths = { 88f, 144f, 144f, 144f };
        var tourFilterRects = new List<Rect2>();
        bool tourFilterOk = tourPanel.Visible
            && Mathf.Abs(tourRect.Size.Y - 508f) <= 1f
            && tourRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && tourRect.Position.X >= -0.5f
            && tourRect.End.X <= viewport.X + 0.5f
            && tourFilterRow is HBoxContainer
            && tourFilterRow.Visible
            && tourFilterRow.IsVisibleInTree()
            && tourFilterRow.GetParent() == tourHeader.GetParent()
            && tourHeader.GetIndex() < tourFilterRow.GetIndex()
            && tourFilterRow.GetIndex() < tourScroll.GetIndex()
            && tourFilterRowRect.Size.X > 0f
            && tourFilterRowRect.Size.Y > 0f
            && InsideTourRect(tourFilterRowRect)
            && tourHeaderRect.End.Y <= tourFilterRowRect.Position.Y + 0.5f
            && tourFilterRowRect.End.Y <= tourScrollRect.Position.Y + 0.5f
            && _hud.TourFilterTabs == 4
            && _hud.TourFilter == string.Empty
            && _hud.TourFilterPressedAt(0)
            && !_hud.TourFilterPressedAt(1)
            && !_hud.TourFilterPressedAt(2)
            && !_hud.TourFilterPressedAt(3)
            && _hud.TourVisibleRowCount == tourAllCount
            && _hud.TourRowCount == sim.Content.Tours.Count
            && !_hud.TourFilterEmptyVisible;
        for (int i = 0; i < 4; i++)
        {
            Button tourFilterButton = _hud.TourFilterButtonAt(i);
            Rect2 tourFilterButtonRect = tourFilterButton.GetGlobalRect();
            tourFilterOk &= tourFilterButton is TouchTarget
                && tourFilterButton.Visible
                && tourFilterButton.IsVisibleInTree()
                && tourFilterButton.Name == "TourFilterButton" + i
                && tourFilterButton.Text == tourFilterLabels[i]
                && _hud.TourFilterTextAt(i) == tourFilterLabels[i]
                && tourFilterButton.GetParent() == tourFilterRow
                && tourFilterButtonRect.Size.X >= tourFilterWidths[i] - 0.5f
                && tourFilterButtonRect.Size.Y >= 56f - 0.5f
                && InsideTourRect(tourFilterButtonRect);
            for (int j = 0; j < tourFilterRects.Count; j++)
            {
                tourFilterOk &= !OverlapBeyondHalf(tourFilterRects[j], tourFilterButtonRect);
            }

            tourFilterRects.Add(tourFilterButtonRect);
        }

        bool TourFilterEmptyExpected(int count) => count == 0 && tourAllCount > 0;
        _hud.PressTourFilter(1);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        tourFilterOk &= _hud.TourFilter == "undiscovered"
            && _hud.TourFilterPressedAt(1)
            && !_hud.TourFilterPressedAt(0)
            && !_hud.TourFilterPressedAt(2)
            && !_hud.TourFilterPressedAt(3)
            && _hud.TourVisibleRowCount == tourUndiscoveredExpected
            && _hud.TourRowCount == sim.Content.Tours.Count
            && _hud.TourFilterEmpty == TourFilterEmptyExpected(tourUndiscoveredExpected)
            && _hud.TourFilterEmptyVisible == TourFilterEmptyExpected(tourUndiscoveredExpected);
        _hud.PressTourFilter(2);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        tourFilterOk &= _hud.TourFilter == "discovered"
            && _hud.TourFilterPressedAt(2)
            && !_hud.TourFilterPressedAt(0)
            && !_hud.TourFilterPressedAt(1)
            && !_hud.TourFilterPressedAt(3)
            && _hud.TourVisibleRowCount == tourDiscoveredExpected
            && _hud.TourRowCount == sim.Content.Tours.Count
            && _hud.TourFilterEmpty == TourFilterEmptyExpected(tourDiscoveredExpected)
            && _hud.TourFilterEmptyVisible == TourFilterEmptyExpected(tourDiscoveredExpected);
        _hud.PressTourFilter(3);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        tourFilterOk &= _hud.TourFilter == "cooldown"
            && _hud.TourFilterPressedAt(3)
            && !_hud.TourFilterPressedAt(0)
            && !_hud.TourFilterPressedAt(1)
            && !_hud.TourFilterPressedAt(2)
            && _hud.TourVisibleRowCount == tourCooldownExpected
            && _hud.TourRowCount == sim.Content.Tours.Count
            && _hud.TourFilterEmpty == TourFilterEmptyExpected(tourCooldownExpected)
            && _hud.TourFilterEmptyVisible == TourFilterEmptyExpected(tourCooldownExpected);
        _hud.PressTourFilter(0);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        tourFilterOk &= _hud.TourFilter == string.Empty
            && _hud.TourFilterPressedAt(0)
            && !_hud.TourFilterPressedAt(1)
            && !_hud.TourFilterPressedAt(2)
            && !_hud.TourFilterPressedAt(3)
            && _hud.TourVisibleRowCount == tourAllCount
            && _hud.TourRowCount == sim.Content.Tours.Count
            && !_hud.TourFilterEmpty
            && !_hud.TourFilterEmptyVisible;

        bool tourFilterTiersOk = true;
        foreach (LayoutTier tier in LayoutTiers)
        {
            tourFilterTiersOk &= await ApplyLayoutSizeAsync(tier.Width, tier.Height);
            await TwoLayoutFramesAsync();
            Rect2 tierTourRect = tourPanel.GetGlobalRect();
            Rect2 tierActionRect = actionBar.GetGlobalRect();
            Vector2 tierViewport = GetViewport().GetVisibleRect().Size;
            tourFilterTiersOk &= tierTourRect.Size.Y > 0f
                && Mathf.Abs(tierTourRect.Size.Y - 508f) <= 1f
                && tierTourRect.End.Y <= tierActionRect.Position.Y + 0.5f
                && tierTourRect.Position.X >= -0.5f
                && tierTourRect.End.X <= tierViewport.X + 0.5f;
            for (int i = 0; i < 4; i++)
            {
                Button tierButton = _hud.TourFilterButtonAt(i);
                Rect2 tierButtonRect = tierButton.GetGlobalRect();
                tourFilterTiersOk &= tierButtonRect.Size.X > 0f
                    && tierButtonRect.Size.Y > 0f
                    && tierButtonRect.Position.X >= tierTourRect.Position.X - 0.5f
                    && tierButtonRect.Position.Y >= tierTourRect.Position.Y - 0.5f
                    && tierButtonRect.End.X <= tierTourRect.End.X + 0.5f
                    && tierButtonRect.End.Y <= tierTourRect.End.Y + 0.5f;
            }
        }

        tourFilterTiersOk &= await ApplyLayoutSizeAsync(1080, 1920);
        await TwoLayoutFramesAsync();
        tourFilterOk &= tourFilterTiersOk;

        // 名称搜索行：位于 HeaderRow 与 TourFilterRow 之间，面板高 508（444+64）；
        // 默认空搜索全量，命中数按现场 TourDef.Name 现算，无命中出搜索空态并可一键清除；
        // 搜索与状态筛选叠加时可见行数按两者交集现算，测完复位再关面板。
        _hud.SetTourFilter(string.Empty);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        Control tourSearchRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/TourPanel/TourVBox/TourSearchRow");
        Control tourSearchEditNode = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/TourPanel/TourVBox/TourSearchRow/TourSearchEdit");
        Control tourSearchClearNode = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/TourPanel/TourVBox/TourSearchRow/TourSearchClearButton");
        Rect2 tourSearchRowRect = tourSearchRow.GetGlobalRect();
        Rect2 tourSearchEditRect = tourSearchEditNode.GetGlobalRect();
        Rect2 tourSearchClearRect = tourSearchClearNode.GetGlobalRect();
        bool tourSearchOk = tourPanel.Visible
            && tourRect.Size.Y > 0f
            && Mathf.Abs(tourRect.Size.Y - 508f) <= 1f
            && tourRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && tourRect.Position.X >= -0.5f
            && tourRect.End.X <= viewport.X + 0.5f
            && tourSearchRow is HBoxContainer
            && tourSearchRow.Visible
            && tourSearchRow.IsVisibleInTree()
            && tourHeader.Visible
            && tourFilterRow.Visible
            && tourScroll.Visible
            && tourSearchEditNode is LineEdit tourSearchEdit
            && tourSearchClearNode is Button tourSearchClear
            && tourSearchClear is TouchTarget
            && tourSearchEdit.Visible
            && tourSearchEdit.IsVisibleInTree()
            && tourSearchClear.Visible
            && tourSearchClear.IsVisibleInTree()
            && tourSearchRow.GetParent() == tourHeader.GetParent()
            && tourSearchEdit.GetParent() == tourSearchRow
            && tourSearchClear.GetParent() == tourSearchRow
            && tourHeader.GetIndex() < tourSearchRow.GetIndex()
            && tourSearchRow.GetIndex() < tourFilterRow.GetIndex()
            && tourFilterRow.GetIndex() < tourScroll.GetIndex()
            && tourSearchEdit.PlaceholderText == "搜索名称"
            && tourSearchEdit.ClearButtonEnabled
            && tourSearchClear.Text == "清除"
            && tourSearchRowRect.Size.X > 0f
            && tourSearchRowRect.Size.Y > 0f
            && tourSearchEditRect.Size.X > 0f
            && tourSearchEditRect.Size.Y >= 56f - 0.5f
            && tourSearchClearRect.Size.X >= 88f - 0.5f
            && tourSearchClearRect.Size.Y >= 56f - 0.5f
            && InsideTourRect(tourSearchRowRect)
            && InsideTourRect(tourSearchEditRect)
            && InsideTourRect(tourSearchClearRect)
            && !OverlapBeyondHalf(tourSearchEditRect, tourSearchClearRect)
            && tourHeaderRect.End.Y <= tourSearchRowRect.Position.Y + 0.5f
            && tourSearchRowRect.End.Y <= tourFilterRowRect.Position.Y + 0.5f
            && _hud.TourSearch == string.Empty
            && _hud.TourSearchMatchCount == tourAllCount
            && _hud.TourVisibleRowCount == tourAllCount
            && !_hud.TourSearchEmptyVisible;

        string[] tourNormNames = new string[sim.Content.Tours.Count];
        var tourRowValid = new bool[sim.Content.Tours.Count];
        for (int h = 0; h < sim.Content.Tours.Count; h++)
        {
            string tourId = sim.Content.Tours[h].Id;
            tourNormNames[h] = string.Empty;
            if (sim.Content.Tours.TryGet(tourId, out TourDef? normDef, out _)
                && normDef is not null)
            {
                tourRowValid[h] = true;
                tourNormNames[h] = (normDef.Name ?? string.Empty).ToLowerInvariant();
            }
        }

        int CountTourSearchHits(string normalizedQuery)
        {
            int hits = 0;
            for (int h = 0; h < tourNormNames.Length; h++)
            {
                if (tourRowValid[h] && SearchNameMatches(tourNormNames[h], normalizedQuery))
                {
                    hits++;
                }
            }

            return hits;
        }

        string tourSearchQuery = string.Empty;
        int tourSearchQueryHits = 0;
        for (int h = 0; h < tourNormNames.Length && tourSearchQuery.Length == 0; h++)
        {
            if (!tourRowValid[h] || tourNormNames[h].Length == 0)
            {
                continue;
            }

            for (int len = 1; len <= tourNormNames[h].Length && tourSearchQuery.Length == 0; len++)
            {
                string candidate = tourNormNames[h].Substring(0, len);
                int hits = CountTourSearchHits(candidate);
                if (hits > 0 && hits < tourAllCount)
                {
                    tourSearchQuery = candidate;
                    tourSearchQueryHits = hits;
                }
            }
        }

        for (int h = 0; h < tourNormNames.Length && tourSearchQuery.Length == 0; h++)
        {
            if (!tourRowValid[h] || tourNormNames[h].Length == 0)
            {
                continue;
            }

            int hits = CountTourSearchHits(tourNormNames[h]);
            if (hits > 0)
            {
                tourSearchQuery = tourNormNames[h];
                tourSearchQueryHits = hits;
            }
        }

        if (tourSearchQuery.Length > 0 && tourSearchQueryHits > 0)
        {
            _hud.SetTourSearch(tourSearchQuery);
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            tourSearchOk &= _hud.TourSearch == tourSearchQuery
                && _hud.TourSearchMatchCount == tourSearchQueryHits
                && _hud.TourVisibleRowCount == tourSearchQueryHits
                && _hud.TourSearchEmptyVisible == (tourSearchQueryHits == 0);
            _hud.SetTourSearch("zz-nosuchtour-zz");
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            tourSearchOk &= _hud.TourSearch == "zz-nosuchtour-zz"
                && _hud.TourSearchEmpty
                && _hud.TourSearchEmptyVisible
                && _hud.TourVisibleRowCount == 0
                && _hud.TourSearchMatchCount == 0
                && _hud.TourSearchEmptyText == "没有匹配的条目"
                && _hud.TourSearchEmptyActionText == "清除搜索";
            _hud.PressTourSearchClear();
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            tourSearchOk &= _hud.TourSearch == string.Empty
                && _hud.TourVisibleRowCount == tourAllCount
                && !_hud.TourSearchEmptyVisible;

            int tourSearchUndiscoveredExpected = 0;
            for (int h = 0; h < sim.Content.Tours.Count; h++)
            {
                if (!tourRowValid[h])
                {
                    continue;
                }

                string tourId = sim.Content.Tours[h].Id;
                if (sim.Content.Tours.TryGet(tourId, out _, out int tourHandle)
                    && SearchNameMatches(tourNormNames[h], tourSearchQuery)
                    && !sim.Rules.Tours.IsTourDiscovered(tourHandle))
                {
                    tourSearchUndiscoveredExpected++;
                }
            }

            _hud.SetTourSearch(tourSearchQuery);
            _hud.PressTourFilter(1);
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            tourSearchOk &= _hud.TourFilter == "undiscovered"
                && _hud.TourFilterPressedAt(1)
                && _hud.TourVisibleRowCount == tourSearchUndiscoveredExpected
                && _hud.TourSearchMatchCount == tourSearchQueryHits;
            _hud.PressTourFilter(0);
            _hud.ClearTourSearch();
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            tourSearchOk &= _hud.TourFilter == string.Empty
                && _hud.TourSearch == string.Empty
                && _hud.TourVisibleRowCount == tourAllCount;
        }

        bool tourSearchTiersOk = true;
        foreach (LayoutTier tier in LayoutTiers)
        {
            tourSearchTiersOk &= await ApplyLayoutSizeAsync(tier.Width, tier.Height);
            await TwoLayoutFramesAsync();
            Rect2 tierTourRect = tourPanel.GetGlobalRect();
            Rect2 tierActionRect = actionBar.GetGlobalRect();
            Vector2 tierViewport = GetViewport().GetVisibleRect().Size;
            Rect2 tierSearchRowRect = tourSearchRow.GetGlobalRect();
            Rect2 tierEditRect = tourSearchEditNode.GetGlobalRect();
            Rect2 tierClearRect = tourSearchClearNode.GetGlobalRect();
            bool TierInside(Rect2 inner) =>
                inner.Position.X >= tierTourRect.Position.X - 0.5f
                && inner.Position.Y >= tierTourRect.Position.Y - 0.5f
                && inner.End.X <= tierTourRect.End.X + 0.5f
                && inner.End.Y <= tierTourRect.End.Y + 0.5f;
            tourSearchTiersOk &= tierTourRect.Size.Y > 0f
                && Mathf.Abs(tierTourRect.Size.Y - 508f) <= 1f
                && tierTourRect.End.Y <= tierActionRect.Position.Y + 0.5f
                && tierTourRect.Position.X >= -0.5f
                && tierTourRect.End.X <= tierViewport.X + 0.5f
                && tierSearchRowRect.Size.X > 0f
                && tierSearchRowRect.Size.Y > 0f
                && tierEditRect.Size.X > 0f
                && tierEditRect.Size.Y >= 56f - 0.5f
                && tierClearRect.Size.X >= 88f - 0.5f
                && tierClearRect.Size.Y >= 56f - 0.5f
                && TierInside(tierSearchRowRect)
                && TierInside(tierEditRect)
                && TierInside(tierClearRect);
            for (int i = 0; i < 4; i++)
            {
                Button tierButton = _hud.TourFilterButtonAt(i);
                Rect2 tierButtonRect = tierButton.GetGlobalRect();
                tourSearchTiersOk &= tierButtonRect.Size.X > 0f
                    && tierButtonRect.Size.Y > 0f
                    && TierInside(tierButtonRect);
            }
        }

        tourSearchTiersOk &= await ApplyLayoutSizeAsync(1080, 1920);
        await TwoLayoutFramesAsync();
        tourSearchOk &= tourSearchTiersOk;

        // 排序循环按钮：挂在 TourFilterRow 行尾（4 个状态 tab 之后），170×56 TouchTarget、
        // 非 ToggleMode / 无 ButtonGroup；真实 Pressed 信号四档循环 + 现场现算首 Id。
        _hud.SetTourSearch(string.Empty);
        _hud.SetTourFilter(string.Empty);
        _hud.SetTourSort(string.Empty);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        Button tourSortButton = _hud.TourSortButtonNode;
        Rect2 tourSortRect = tourSortButton.GetGlobalRect();

        int tourSortTotal = sim.Content.Tours.Count;
        var tourSortIds = new string[tourSortTotal];
        var tourSortNames = new string[tourSortTotal];
        var tourSortCosts = new long[tourSortTotal];
        for (int h = 0; h < tourSortTotal; h++)
        {
            tourSortIds[h] = sim.Content.Tours[h].Id;
            tourSortNames[h] = string.Empty;
            tourSortCosts[h] = 0;
            if (sim.Content.Tours.TryGet(tourSortIds[h], out TourDef? sortDef, out _)
                && sortDef is not null)
            {
                tourSortNames[h] = sortDef.Name ?? string.Empty;
                tourSortCosts[h] = sortDef.ExecCost;
            }
        }

        int[] TourSortOrder(Comparison<int> compare)
        {
            var order = new List<int>(tourSortTotal);
            for (int h = 0; h < tourSortTotal; h++)
            {
                order.Add(h);
            }

            order.Sort(compare);
            return order.ToArray();
        }

        int[] tourSortNameOrder = TourSortOrder((a, b) =>
        {
            int primary = string.CompareOrdinal(
                tourSortNames[a].ToLowerInvariant(),
                tourSortNames[b].ToLowerInvariant());
            if (primary != 0)
            {
                return primary;
            }

            int exact = string.CompareOrdinal(tourSortNames[a], tourSortNames[b]);
            return exact != 0 ? exact : a.CompareTo(b);
        });
        int[] tourSortCostAscOrder = TourSortOrder((a, b) =>
        {
            int primary = tourSortCosts[a].CompareTo(tourSortCosts[b]);
            return primary != 0 ? primary : a.CompareTo(b);
        });
        int[] tourSortCostDescOrder = TourSortOrder((a, b) =>
        {
            int primary = tourSortCosts[b].CompareTo(tourSortCosts[a]);
            return primary != 0 ? primary : a.CompareTo(b);
        });
        string TourSortFirstId(int[] order) =>
            tourSortTotal > 0 ? tourSortIds[order[0]] : string.Empty;

        bool tourSortOk = tourPanel.Visible
            && Mathf.Abs(tourRect.Size.Y - 508f) <= 1f
            && tourRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && tourRect.Position.X >= -0.5f
            && tourRect.End.X <= viewport.X + 0.5f
            && tourSortButton is TouchTarget tourSortTarget
            && tourSortButton.Visible
            && tourSortButton.IsVisibleInTree()
            && tourSortButton.Name == "TourSortButton"
            && tourSortButton.Text == "排序：默认"
            && tourSortButton.GetParent() == tourFilterRow
            && !tourSortTarget.ToggleMode
            && tourSortButton.ButtonGroup is null
            && tourSortButton.Size.X >= 170f - 0.5f
            && tourSortButton.Size.Y >= 56f - 0.5f
            && tourSortRect.Size.X > 0f
            && tourSortRect.Size.Y > 0f
            && InsideTourRect(tourSortRect)
            && tourSortRect.Position.X >= -0.5f
            && tourSortRect.End.X <= viewport.X + 0.5f
            && tourFilterRow.GetChildCount() == 5
            && tourFilterRow.GetChild(4) == tourSortButton
            && tourFilterRow.GetChild(0).Name == "TourFilterButton0"
            && tourFilterRow.GetChild(1).Name == "TourFilterButton1"
            && tourFilterRow.GetChild(2).Name == "TourFilterButton2"
            && tourFilterRow.GetChild(3).Name == "TourFilterButton3"
            && _hud.TourFilterTabs == 4
            && _hud.TourFilter == string.Empty
            && _hud.TourSort == string.Empty
            && _hud.TourSortLabel == "排序：默认";
        for (int i = 0; i < tourFilterRects.Count; i++)
        {
            tourSortOk &= !OverlapBeyondHalf(tourFilterRects[i], tourSortRect);
        }

        _hud.TourSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        tourSortOk &= _hud.TourSort == "name"
            && _hud.TourSortLabel == "排序：名称"
            && _hud.TourSortButtonNode.Text == _hud.TourSortLabel;
        if (tourSortTotal > 0)
        {
            tourSortOk &= _hud.TourRowIdAt(0) == TourSortFirstId(tourSortNameOrder);
        }

        _hud.TourSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        tourSortOk &= _hud.TourSort == "costAsc"
            && _hud.TourSortLabel == "排序：费用↑"
            && _hud.TourSortButtonNode.Text == _hud.TourSortLabel;
        if (tourSortTotal > 0)
        {
            tourSortOk &= _hud.TourRowIdAt(0) == TourSortFirstId(tourSortCostAscOrder);
        }

        _hud.TourSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        tourSortOk &= _hud.TourSort == "costDesc"
            && _hud.TourSortLabel == "排序：费用↓"
            && _hud.TourSortButtonNode.Text == _hud.TourSortLabel;
        if (tourSortTotal > 0)
        {
            tourSortOk &= _hud.TourRowIdAt(0) == TourSortFirstId(tourSortCostDescOrder);
        }

        _hud.TourSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        tourSortOk &= _hud.TourSort == string.Empty
            && _hud.TourSortLabel == "排序：默认"
            && _hud.TourSortButtonNode.Text == _hud.TourSortLabel;
        if (tourSortTotal > 0)
        {
            tourSortOk &= _hud.TourRowIdAt(0) == tourSortIds[0];
        }

        _hud.SetTourSort("costAsc");
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        tourSortOk &= _hud.TourSortLabel == "排序：费用↑";
        if (tourSortTotal > 0)
        {
            tourSortOk &= _hud.TourRowIdAt(0) == TourSortFirstId(tourSortCostAscOrder);
        }

        _hud.SetTourSort(string.Empty);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);

        bool tierTourSortTiersOk = true;
        foreach (LayoutTier tier in LayoutTiers)
        {
            _hud.SetTourSort(string.Empty);
            tierTourSortTiersOk &= await ApplyLayoutSizeAsync(tier.Width, tier.Height);
            await TwoLayoutFramesAsync();
            Rect2 tierTourSortPanelRect = tourPanel.GetGlobalRect();
            Rect2 tierTourSortActionRect = actionBar.GetGlobalRect();
            Vector2 tierTourSortViewport = GetViewport().GetVisibleRect().Size;
            Rect2 tierTourSortRect = _hud.TourSortButtonNode.GetGlobalRect();
            bool TierSortInsidePanel(Rect2 inner) =>
                inner.Position.X >= tierTourSortPanelRect.Position.X - 0.5f
                && inner.Position.Y >= tierTourSortPanelRect.Position.Y - 0.5f
                && inner.End.X <= tierTourSortPanelRect.End.X + 0.5f
                && inner.End.Y <= tierTourSortPanelRect.End.Y + 0.5f;
            tierTourSortTiersOk &= tierTourSortPanelRect.Size.Y > 0f
                && Mathf.Abs(tierTourSortPanelRect.Size.Y - 508f) <= 1f
                && tierTourSortPanelRect.End.Y <= tierTourSortActionRect.Position.Y + 0.5f
                && tierTourSortPanelRect.Position.X >= -0.5f
                && tierTourSortPanelRect.End.X <= tierTourSortViewport.X + 0.5f
                && tierTourSortRect.Size.X >= 170f - 0.5f
                && tierTourSortRect.Size.Y >= 56f - 0.5f
                && TierSortInsidePanel(tierTourSortRect)
                && tierTourSortRect.Position.X >= -0.5f
                && tierTourSortRect.End.X <= tierTourSortViewport.X + 0.5f
                && tourFilterRow.GetChildCount() == 5
                && tourFilterRow.GetChild(4) == _hud.TourSortButtonNode
                && tourFilterRow.GetChild(0).Name == "TourFilterButton0"
                && tourFilterRow.GetChild(1).Name == "TourFilterButton1"
                && tourFilterRow.GetChild(2).Name == "TourFilterButton2"
                && tourFilterRow.GetChild(3).Name == "TourFilterButton3";
            for (int i = 0; i < 4; i++)
            {
                Rect2 tierTabRect = _hud.TourFilterButtonAt(i).GetGlobalRect();
                tierTourSortTiersOk &= !OverlapBeyondHalf(tierTabRect, tierTourSortRect);
            }
        }

        tierTourSortTiersOk &= await ApplyLayoutSizeAsync(1080, 1920);
        await TwoLayoutFramesAsync();
        tourSortOk &= tierTourSortTiersOk;

        _hud.SetTourSort(string.Empty);
        _hud.RefreshTours();

        _hud.ClearTourSearch();
        _hud.SetTourFilter(string.Empty);
        _hud.CloseTours();

        // 评鉴面板：3 行赛事、每行 3 个按钮，行/按钮都不出面板；
        // 文案里同时有参赛作物与数量、报名费与头名奖金。
        bool contestSearchOk = true;
        _hud.OpenContests();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control contestPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/ContestPanel");
        Control contestList = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/ContestPanel/ContestVBox/ContestScroll/ContestRows/ContestList");
        Rect2 contestRect = contestPanel.GetGlobalRect();
        int contestButtonsSeen = 0;
        bool contestRowsInside = contestPanel.Visible
            && contestRect.Size.Y > 0f
            && contestRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && contestRect.Position.X >= -0.5f
            && contestRect.End.X <= viewport.X + 0.5f;
        foreach (Node rowNode in contestList.GetChildren())
        {
            foreach (Node child in rowNode.GetChildren())
            {
                if (child is not HBoxContainer actions)
                {
                    continue;
                }

                foreach (Node actionNode in actions.GetChildren())
                {
                    if (actionNode is not Button contestButton)
                    {
                        continue;
                    }

                    contestButtonsSeen++;
                    Rect2 buttonRect = contestButton.GetGlobalRect();
                    contestRowsInside &= buttonRect.Size.X > 0f
                        && buttonRect.Size.Y > 0f
                        && buttonRect.Position.X >= contestRect.Position.X - 0.5f
                        && buttonRect.End.X <= contestRect.End.X + 0.5f
                        && buttonRect.Position.Y >= contestRect.Position.Y - 0.5f
                        && buttonRect.End.Y <= contestRect.End.Y + 0.5f;
                }
            }
        }

        bool contestPanelOk = contestRowsInside
            && _hud.ContestRowCount == sim.Content.Contests.Count
            && _hud.ContestRowCount == 3
            && contestButtonsSeen == _hud.ContestRowCount * 3
            && _hud.ContestRowText("egg_show").Contains("鸡蛋×2", StringComparison.Ordinal)
            && _hud.ContestRowText("egg_show").Contains("头名 220 金", StringComparison.Ordinal)
            && _hud.ContestRowText("berry_show").Contains("草莓×2", StringComparison.Ordinal)
            && _hud.ContestRowText("egg_show").Contains("开放", StringComparison.Ordinal);

        // 评鉴排序循环按钮：HeaderRow 第 3 位（标题 / 金币 / 排序 / 关闭），170×56 TouchTarget；
        // 真实 Pressed 信号四档循环 + 现场 sim.Content.Contests 现算首 Id；三档分辨率不重叠不出界。
        _hud.SetContestSort(string.Empty);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        Button contestSortButton = _hud.ContestSortButtonNode;
        Control contestSortHeader = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/ContestPanel/ContestVBox/HeaderRow");
        Control contestSortTitle = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/ContestPanel/ContestVBox/HeaderRow/ContestTitle");
        Control contestSortGold = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/ContestPanel/ContestVBox/HeaderRow/ContestGoldLabel");
        Control contestSortClose = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/ContestPanel/ContestVBox/HeaderRow/ContestCloseButton");
        Rect2 contestSortRect = contestSortButton.GetGlobalRect();
        Rect2 contestSortHeaderRect = contestSortHeader.GetGlobalRect();
        Rect2 contestSortTitleRect = contestSortTitle.GetGlobalRect();
        Rect2 contestSortGoldRect = contestSortGold.GetGlobalRect();
        Rect2 contestSortCloseRect = contestSortClose.GetGlobalRect();
        bool InsideContestSortPanel(Rect2 inner) =>
            inner.Position.X >= contestRect.Position.X - 0.5f
            && inner.Position.Y >= contestRect.Position.Y - 0.5f
            && inner.End.X <= contestRect.End.X + 0.5f
            && inner.End.Y <= contestRect.End.Y + 0.5f;
        bool InsideContestSortHeader(Rect2 inner) =>
            inner.Position.X >= contestSortHeaderRect.Position.X - 0.5f
            && inner.Position.Y >= contestSortHeaderRect.Position.Y - 0.5f
            && inner.End.X <= contestSortHeaderRect.End.X + 0.5f
            && inner.End.Y <= contestSortHeaderRect.End.Y + 0.5f;

        int contestSortTotal = sim.Content.Contests.Count;
        var contestSortIds = new string[contestSortTotal];
        var contestSortNames = new string[contestSortTotal];
        var contestSortRewards = new long[contestSortTotal];
        for (int h = 0; h < contestSortTotal; h++)
        {
            contestSortIds[h] = sim.Content.Contests[h].Id;
            contestSortNames[h] = string.Empty;
            contestSortRewards[h] = 0;
            if (sim.Content.Contests.TryGet(contestSortIds[h], out ContestDef? sortDef, out _)
                && sortDef is not null)
            {
                contestSortNames[h] = sortDef.Name ?? string.Empty;
                contestSortRewards[h] = sortDef.PrizeGold;
            }
        }

        int[] ContestSortOrder(Comparison<int> compare)
        {
            var order = new List<int>(contestSortTotal);
            for (int h = 0; h < contestSortTotal; h++)
            {
                order.Add(h);
            }

            order.Sort(compare);
            return order.ToArray();
        }

        int[] contestSortDefaultOrder = ContestSortOrder((a, b) => a.CompareTo(b));
        int[] contestSortNameOrder = ContestSortOrder((a, b) =>
        {
            int primary = string.CompareOrdinal(
                contestSortNames[a].ToLowerInvariant(),
                contestSortNames[b].ToLowerInvariant());
            if (primary != 0)
            {
                return primary;
            }

            int exact = string.CompareOrdinal(contestSortNames[a], contestSortNames[b]);
            return exact != 0 ? exact : a.CompareTo(b);
        });
        int[] contestSortRewardAscOrder = ContestSortOrder((a, b) =>
        {
            int primary = contestSortRewards[a].CompareTo(contestSortRewards[b]);
            return primary != 0 ? primary : a.CompareTo(b);
        });
        int[] contestSortRewardDescOrder = ContestSortOrder((a, b) =>
        {
            int primary = contestSortRewards[b].CompareTo(contestSortRewards[a]);
            return primary != 0 ? primary : a.CompareTo(b);
        });
        string ContestSortFirstId(int[] order) =>
            contestSortTotal > 0 ? contestSortIds[order[0]] : string.Empty;

        bool contestSortOk = contestPanel.Visible
            && Mathf.Abs(contestRect.Size.Y - 444f) <= 1f
            && contestRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && contestRect.Position.X >= -0.5f
            && contestRect.End.X <= viewport.X + 0.5f
            && contestSortButton is TouchTarget contestSortTarget
            && contestSortButton == _hud.ContestSortButtonNode
            && contestSortButton.Visible
            && contestSortButton.IsVisibleInTree()
            && contestSortButton.Name == "ContestSortButton"
            && contestSortButton.Text == "排序：默认"
            && contestSortButton.GetParent() == contestSortHeader
            && !contestSortTarget.ToggleMode
            && contestSortButton.ButtonGroup is null
            && contestSortButton.Size.X >= 170f - 0.5f
            && contestSortButton.Size.Y >= 56f - 0.5f
            && contestSortRect.Size.X >= 170f - 0.5f
            && contestSortRect.Size.Y >= 56f - 0.5f
            && InsideContestSortPanel(contestSortRect)
            && InsideContestSortHeader(contestSortRect)
            && contestSortRect.Position.X >= -0.5f
            && contestSortRect.End.X <= viewport.X + 0.5f
            && contestSortHeader.GetChildCount() == 4
            && contestSortHeader.GetChild(0).Name == "ContestTitle"
            && contestSortHeader.GetChild(1).Name == "ContestGoldLabel"
            && contestSortHeader.GetChild(2).Name == "ContestSortButton"
            && contestSortHeader.GetChild(3).Name == "ContestCloseButton"
            && contestSortHeader.GetChild(2) == contestSortButton
            && contestSortTitle.Visible
            && contestSortTitleRect.Size.X > 0f
            && !OverlapBeyondHalf(contestSortTitleRect, contestSortRect)
            && !OverlapBeyondHalf(contestSortTitleRect, contestSortGoldRect)
            && !OverlapBeyondHalf(contestSortTitleRect, contestSortCloseRect)
            && !OverlapBeyondHalf(contestSortRect, contestSortGoldRect)
            && !OverlapBeyondHalf(contestSortRect, contestSortCloseRect)
            && _hud.ContestSort == string.Empty
            && _hud.ContestSortLabel == "排序：默认";

        _hud.ContestSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        contestSortOk &= _hud.ContestSort == "name"
            && _hud.ContestSortLabel == "排序：名称"
            && _hud.ContestSortButtonNode.Text == _hud.ContestSortLabel;
        if (contestSortTotal > 0)
        {
            contestSortOk &= _hud.ContestRowIdAt(0) == ContestSortFirstId(contestSortNameOrder);
        }

        _hud.ContestSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        contestSortOk &= _hud.ContestSort == "rewardAsc"
            && _hud.ContestSortLabel == "排序：奖励↑"
            && _hud.ContestSortButtonNode.Text == _hud.ContestSortLabel;
        if (contestSortTotal > 0)
        {
            contestSortOk &= _hud.ContestRowIdAt(0) == ContestSortFirstId(contestSortRewardAscOrder);
        }

        _hud.ContestSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        contestSortOk &= _hud.ContestSort == "rewardDesc"
            && _hud.ContestSortLabel == "排序：奖励↓"
            && _hud.ContestSortButtonNode.Text == _hud.ContestSortLabel;
        if (contestSortTotal > 0)
        {
            contestSortOk &= _hud.ContestRowIdAt(0) == ContestSortFirstId(contestSortRewardDescOrder);
        }

        _hud.ContestSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        contestSortOk &= _hud.ContestSort == string.Empty
            && _hud.ContestSortLabel == "排序：默认"
            && _hud.ContestSortButtonNode.Text == _hud.ContestSortLabel;
        if (contestSortTotal > 0)
        {
            contestSortOk &= _hud.ContestRowIdAt(0) == contestSortIds[0];
        }

        _hud.SetContestSort(string.Empty);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        contestSortOk &= _hud.ContestSort == string.Empty
            && _hud.ContestSortLabel == "排序：默认";
        if (contestSortTotal > 0)
        {
            contestSortOk &= _hud.ContestRowIdAt(0) == contestSortIds[0];
        }

        bool tierContestSortTiersOk = true;
        foreach (LayoutTier tier in LayoutTiers)
        {
            tierContestSortTiersOk &= await ApplyLayoutSizeAsync(tier.Width, tier.Height);
            await TwoLayoutFramesAsync();
            _hud.SetContestSort(string.Empty);
            _hud.RefreshContests();
            Rect2 tierContestSortPanelRect = contestPanel.GetGlobalRect();
            Rect2 tierContestSortActionRect = actionBar.GetGlobalRect();
            Vector2 tierContestSortViewport = GetViewport().GetVisibleRect().Size;
            Rect2 tierContestSortRect = contestSortButton.GetGlobalRect();
            Rect2 tierContestSortHeaderRect = contestSortHeader.GetGlobalRect();
            Rect2 tierContestSortTitleRect = contestSortTitle.GetGlobalRect();
            Rect2 tierContestSortGoldRect = contestSortGold.GetGlobalRect();
            Rect2 tierContestSortCloseRect = contestSortClose.GetGlobalRect();
            bool TierContestSortInsidePanel(Rect2 inner) =>
                inner.Position.X >= tierContestSortPanelRect.Position.X - 0.5f
                && inner.Position.Y >= tierContestSortPanelRect.Position.Y - 0.5f
                && inner.End.X <= tierContestSortPanelRect.End.X + 0.5f
                && inner.End.Y <= tierContestSortPanelRect.End.Y + 0.5f;
            bool TierContestSortInsideHeader(Rect2 inner) =>
                inner.Position.X >= tierContestSortHeaderRect.Position.X - 0.5f
                && inner.Position.Y >= tierContestSortHeaderRect.Position.Y - 0.5f
                && inner.End.X <= tierContestSortHeaderRect.End.X + 0.5f
                && inner.End.Y <= tierContestSortHeaderRect.End.Y + 0.5f;
            tierContestSortTiersOk &= tierContestSortPanelRect.Size.Y > 0f
                && Mathf.Abs(tierContestSortPanelRect.Size.Y - 444f) <= 1f
                && tierContestSortPanelRect.End.Y <= tierContestSortActionRect.Position.Y + 0.5f
                && tierContestSortPanelRect.Position.X >= -0.5f
                && tierContestSortPanelRect.End.X <= tierContestSortViewport.X + 0.5f
                && tierContestSortRect.Size.X >= 170f - 0.5f
                && tierContestSortRect.Size.Y >= 56f - 0.5f
                && TierContestSortInsidePanel(tierContestSortRect)
                && TierContestSortInsideHeader(tierContestSortRect)
                && tierContestSortRect.Position.X >= -0.5f
                && tierContestSortRect.End.X <= tierContestSortViewport.X + 0.5f
                && contestSortHeader.GetChildCount() == 4
                && contestSortHeader.GetChild(0).Name == "ContestTitle"
                && contestSortHeader.GetChild(1).Name == "ContestGoldLabel"
                && contestSortHeader.GetChild(2).Name == "ContestSortButton"
                && contestSortHeader.GetChild(3).Name == "ContestCloseButton"
                && contestSortHeader.GetChild(2) == contestSortButton
                && contestSortTitle.Visible
                && tierContestSortTitleRect.Size.X > 0f
                && !OverlapBeyondHalf(tierContestSortTitleRect, tierContestSortRect)
                && !OverlapBeyondHalf(tierContestSortTitleRect, tierContestSortGoldRect)
                && !OverlapBeyondHalf(tierContestSortTitleRect, tierContestSortCloseRect)
                && !OverlapBeyondHalf(tierContestSortRect, tierContestSortGoldRect)
                && !OverlapBeyondHalf(tierContestSortRect, tierContestSortCloseRect);
        }

        tierContestSortTiersOk &= await ApplyLayoutSizeAsync(1080, 1920);
        await TwoLayoutFramesAsync();
        _hud.SetContestSort(string.Empty);
        _hud.RefreshContests();
        contestSortOk &= tierContestSortTiersOk;

        // 评鉴名称搜索行：位于 HeaderRow 与 ContestScroll 之间，面板高 444（380+56+8）；
        // 默认空搜索全量，命中数按现场 ContestDef.Name 现算，无命中出搜索空态并可一键清除；
        // 三档分辨率复核搜索行 / 输入框 / 清除按钮几何后再关面板。
        _hud.SetContestSearch(string.Empty);
        _hud.SetContestSort(string.Empty);
        _hud.RefreshContests();
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        contestRect = contestPanel.GetGlobalRect();
        Control contestSearchRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/ContestPanel/ContestVBox/ContestSearchRow");
        Control contestSearchEditNode = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/ContestPanel/ContestVBox/ContestSearchRow/ContestSearchEdit");
        Control contestSearchClearNode = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/ContestPanel/ContestVBox/ContestSearchRow/ContestSearchClearButton");
        Control contestScroll = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/ContestPanel/ContestVBox/ContestScroll");
        Control contestSearchEmptyNode = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/ContestPanel/EmptyStateSearch");
        Rect2 contestSearchRowRect = contestSearchRow.GetGlobalRect();
        Rect2 contestSearchEditRect = contestSearchEditNode.GetGlobalRect();
        Rect2 contestSearchClearRect = contestSearchClearNode.GetGlobalRect();
        Rect2 contestSearchScrollRect = contestScroll.GetGlobalRect();
        contestSearchOk &= contestPanel.Visible
            && contestRect.Size.Y > 0f
            && Mathf.Abs(contestRect.Size.Y - 444f) <= 1f
            && contestRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && contestRect.Position.X >= -0.5f
            && contestRect.End.X <= viewport.X + 0.5f
            && contestSearchRow is HBoxContainer
            && contestSearchRow.Visible
            && contestSearchRow.IsVisibleInTree()
            && contestSearchRow.GetParent() == contestSortHeader.GetParent()
            && contestSortHeader.GetIndex() < contestSearchRow.GetIndex()
            && contestSearchRow.GetIndex() < contestScroll.GetIndex()
            && contestSearchEditNode is LineEdit contestSearchEdit
            && contestSearchClearNode is Button contestSearchClear
            && contestSearchClear is TouchTarget
            && contestSearchEdit.Visible
            && contestSearchEdit.IsVisibleInTree()
            && contestSearchClear.Visible
            && contestSearchClear.IsVisibleInTree()
            && contestSearchEdit.GetParent() == contestSearchRow
            && contestSearchClear.GetParent() == contestSearchRow
            && contestSearchEdit.PlaceholderText == "搜索名称"
            && contestSearchEdit.ClearButtonEnabled
            && contestSearchEdit.SizeFlagsHorizontal == Control.SizeFlags.ExpandFill
            && contestSearchClear.Text == "清除"
            && contestSearchRowRect.Size.X > 0f
            && contestSearchRowRect.Size.Y > 0f
            && contestSearchEditRect.Size.X > 0f
            && contestSearchEditRect.Size.Y >= 56f - 0.5f
            && contestSearchClearRect.Size.X >= 88f - 0.5f
            && contestSearchClearRect.Size.Y >= 56f - 0.5f
            && InsideContestSortPanel(contestSearchRowRect)
            && InsideContestSortPanel(contestSearchEditRect)
            && InsideContestSortPanel(contestSearchClearRect)
            && !OverlapBeyondHalf(contestSearchEditRect, contestSearchClearRect)
            && !OverlapBeyondHalf(contestSortHeaderRect, contestSearchRowRect)
            && contestSortHeaderRect.End.Y <= contestSearchRowRect.Position.Y + 0.5f
            && contestSearchRowRect.End.Y <= contestSearchScrollRect.Position.Y + 0.5f
            && _hud.ContestSearch == string.Empty
            && _hud.ContestSearchText == string.Empty
            && _hud.ContestSearchMatchCount == _hud.ContestRowCount
            && _hud.ContestVisibleRowCount == _hud.ContestRowCount
            && !_hud.ContestSearchEmpty
            && !_hud.ContestSearchEmptyVisible
            && contestSearchEmptyNode is EmptyState
            && contestSearchEmptyNode.GetParent() == contestPanel
            && !contestSearchEmptyNode.Visible
            && contestList.GetNodeOrNull("EmptyStateSearch") is null
            && contestScroll.GetNodeOrNull("EmptyStateSearch") is null
            && _hud.ContestSearchEmptyText == "没有匹配的条目"
            && _hud.ContestSearchEmptyActionText == "清除搜索"
            && _hud.ContestSearchEmptyActionNode is not null
            && _hud.ContestSearchEmptyActionNode.Name == "Action";
        for (int h = 0; h < contestSortTotal; h++)
        {
            contestSearchOk &= _hud.ContestRowVisible(contestSortIds[h]);
        }

        var contestNormNames = new string[contestSortTotal];
        var contestRowValid = new bool[contestSortTotal];
        for (int h = 0; h < contestSortTotal; h++)
        {
            contestNormNames[h] = string.Empty;
            if (sim.Content.Contests.TryGet(contestSortIds[h], out ContestDef? normContestDef, out _)
                && normContestDef is not null)
            {
                contestRowValid[h] = true;
                contestNormNames[h] = (normContestDef.Name ?? string.Empty).ToLowerInvariant();
            }
        }

        int CountContestSearchHits(string normalizedQuery)
        {
            int hits = 0;
            for (int h = 0; h < contestNormNames.Length; h++)
            {
                if (contestRowValid[h] && SearchNameMatches(contestNormNames[h], normalizedQuery))
                {
                    hits++;
                }
            }

            return hits;
        }

        string contestSearchQuery = string.Empty;
        int contestSearchQueryHits = 0;
        for (int h = 0; h < contestNormNames.Length && contestSearchQuery.Length == 0; h++)
        {
            if (!contestRowValid[h] || contestNormNames[h].Length == 0)
            {
                continue;
            }

            for (int len = 1; len <= contestNormNames[h].Length && contestSearchQuery.Length == 0; len++)
            {
                string candidate = contestNormNames[h].Substring(0, len);
                int hits = CountContestSearchHits(candidate);
                if (hits > 0 && hits < contestSortTotal)
                {
                    contestSearchQuery = candidate;
                    contestSearchQueryHits = hits;
                }
            }
        }

        for (int h = 0; h < contestNormNames.Length && contestSearchQuery.Length == 0; h++)
        {
            if (!contestRowValid[h] || contestNormNames[h].Length == 0)
            {
                continue;
            }

            int hits = CountContestSearchHits(contestNormNames[h]);
            if (hits > 0)
            {
                contestSearchQuery = contestNormNames[h];
                contestSearchQueryHits = hits;
            }
        }

        if (contestSearchQuery.Length > 0 && contestSearchQueryHits > 0)
        {
            _hud.SetContestSearch(contestSearchQuery);
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            bool contestSearchRowsOk = true;
            for (int h = 0; h < contestSortTotal; h++)
            {
                contestSearchRowsOk &= _hud.ContestRowVisible(contestSortIds[h])
                    == (contestRowValid[h]
                        && SearchNameMatches(contestNormNames[h], contestSearchQuery));
            }

            contestSearchOk &= _hud.ContestSearch == contestSearchQuery
                && _hud.ContestSearchMatchCount == contestSearchQueryHits
                && _hud.ContestVisibleRowCount == contestSearchQueryHits
                && _hud.ContestSearchEmptyVisible == (contestSearchQueryHits == 0)
                && _hud.ContestRowCount == contestSortTotal
                && contestSearchRowsOk;
        }

        _hud.SetContestSearch("zzz__no_match__zzz");
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        contestSearchOk &= _hud.ContestSearch == "zzz__no_match__zzz"
            && _hud.ContestSearchEmpty
            && _hud.ContestSearchEmptyVisible
            && _hud.ContestVisibleRowCount == 0
            && _hud.ContestSearchMatchCount == 0
            && _hud.ContestSearchEmptyText == "没有匹配的条目"
            && _hud.ContestSearchEmptyActionText == "清除搜索"
            && contestSearchEmptyNode is EmptyState
            && contestSearchEmptyNode.GetParent() == contestPanel
            && contestSearchEmptyNode.Visible
            && contestSearchEmptyNode.IsVisibleInTree();
        Button? contestSearchEmptyAction = _hud.ContestSearchEmptyActionNode;
        contestSearchEmptyAction?.EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        contestSearchOk &= contestSearchEmptyAction is not null
            && _hud.ContestSearch == string.Empty
            && _hud.ContestSearchText == string.Empty
            && _hud.ContestVisibleRowCount == _hud.ContestRowCount
            && !_hud.ContestSearchEmpty
            && !_hud.ContestSearchEmptyVisible;

        bool tierContestSearchTiersOk = true;
        foreach (LayoutTier tier in LayoutTiers)
        {
            tierContestSearchTiersOk &= await ApplyLayoutSizeAsync(tier.Width, tier.Height);
            await TwoLayoutFramesAsync();
            _hud.SetContestSearch(string.Empty);
            _hud.RefreshContests();
            Rect2 tierContestSearchPanelRect = contestPanel.GetGlobalRect();
            Rect2 tierContestSearchActionRect = actionBar.GetGlobalRect();
            Vector2 tierContestSearchViewport = GetViewport().GetVisibleRect().Size;
            Rect2 tierContestSearchRowRect = contestSearchRow.GetGlobalRect();
            Rect2 tierContestSearchEditRect = contestSearchEditNode.GetGlobalRect();
            Rect2 tierContestSearchClearRect = contestSearchClearNode.GetGlobalRect();
            Rect2 tierContestSearchHeaderRect = contestSortHeader.GetGlobalRect();
            Rect2 tierContestSearchScrollRect = contestScroll.GetGlobalRect();
            bool TierContestSearchInside(Rect2 inner) =>
                inner.Position.X >= tierContestSearchPanelRect.Position.X - 0.5f
                && inner.Position.Y >= tierContestSearchPanelRect.Position.Y - 0.5f
                && inner.End.X <= tierContestSearchPanelRect.End.X + 0.5f
                && inner.End.Y <= tierContestSearchPanelRect.End.Y + 0.5f;
            tierContestSearchTiersOk &= tierContestSearchPanelRect.Size.Y > 0f
                && Mathf.Abs(tierContestSearchPanelRect.Size.Y - 444f) <= 1f
                && tierContestSearchPanelRect.End.Y <= tierContestSearchActionRect.Position.Y + 0.5f
                && tierContestSearchPanelRect.Position.X >= -0.5f
                && tierContestSearchPanelRect.End.X <= tierContestSearchViewport.X + 0.5f
                && tierContestSearchRowRect.Size.X > 0f
                && tierContestSearchRowRect.Size.Y > 0f
                && tierContestSearchEditRect.Size.X > 0f
                && tierContestSearchEditRect.Size.Y >= 56f - 0.5f
                && tierContestSearchClearRect.Size.X >= 88f - 0.5f
                && tierContestSearchClearRect.Size.Y >= 56f - 0.5f
                && TierContestSearchInside(tierContestSearchRowRect)
                && TierContestSearchInside(tierContestSearchEditRect)
                && TierContestSearchInside(tierContestSearchClearRect)
                && !OverlapBeyondHalf(tierContestSearchHeaderRect, tierContestSearchRowRect)
                && tierContestSearchHeaderRect.End.Y <= tierContestSearchRowRect.Position.Y + 0.5f
                && tierContestSearchRowRect.End.Y <= tierContestSearchScrollRect.Position.Y + 0.5f;
        }

        tierContestSearchTiersOk &= await ApplyLayoutSizeAsync(1080, 1920);
        await TwoLayoutFramesAsync();
        _hud.SetContestSearch(string.Empty);
        _hud.SetContestSort(string.Empty);
        _hud.RefreshContests();
        contestSearchOk &= tierContestSearchTiersOk;

        _hud.CloseContests();
        if (!growthPanelOk || !growthFilterOk || !growthSearchOk || !growthSortOk
            || !townPanelOk || !townSearchOk || !townFilterOk || !townSortOk
            || !tourPanelOk || !tourFilterOk || !tourSearchOk || !tourSortOk || !contestPanelOk
            || !contestSortOk || !contestSearchOk)
        {
            ok = false;
        }

        report.AppendLine(
            "growth_fits=" + growthRowsInside
            + " growth_rect=" + growthRect.Position.X.ToString("0.0") + ","
            + growthRect.Position.Y.ToString("0.0") + " "
            + growthRect.Size.X.ToString("0.0") + "x" + growthRect.Size.Y.ToString("0.0")
            + " growth_bottom=" + growthRect.End.Y.ToString("0.0")
            + " growth_buttons=" + growthButtonsSeen
            + " growth_ok=" + growthPanelOk
            + " growth_filter=" + growthFilterOk
            + " growth_search=" + growthSearchOk
            + " growth_sort=" + growthSortOk
            + " town_fits=" + townRowsInside
            + " town_buttons=" + townButtonsSeen
            + " town_ok=" + townPanelOk
            + " town_search=" + townSearchOk
            + " town_filter=" + townFilterOk
            + " town_sort=" + townSortOk
            + " tour_fits=" + tourRowsInside
            + " tour_rect=" + tourRect.Position.X.ToString("0.0") + ","
            + tourRect.Position.Y.ToString("0.0") + " "
            + tourRect.Size.X.ToString("0.0") + "x" + tourRect.Size.Y.ToString("0.0")
            + " tour_bottom=" + tourRect.End.Y.ToString("0.0")
            + " tour_buttons=" + tourButtonsSeen
            + " tour_ok=" + tourPanelOk
            + " tour_filter=" + tourFilterOk
            + " tour_search=" + tourSearchOk
            + " tour_search_row=" + tourSearchRowRect.Position.X.ToString("0.0") + ","
            + tourSearchRowRect.Position.Y.ToString("0.0") + " "
            + tourSearchRowRect.Size.X.ToString("0.0") + "x"
            + tourSearchRowRect.Size.Y.ToString("0.0")
            + " tour_search_hits=" + tourSearchQueryHits
            + " tour_sort=" + tourSortOk
            + " tour_sort_rect=" + tourSortRect.Position.X.ToString("0.0") + ","
            + tourSortRect.Position.Y.ToString("0.0") + " "
            + tourSortRect.Size.X.ToString("0.0") + "x" + tourSortRect.Size.Y.ToString("0.0")
            + " contest_fits=" + contestRowsInside
            + " contest_rect=" + contestRect.Position.X.ToString("0.0") + ","
            + contestRect.Position.Y.ToString("0.0") + " "
            + contestRect.Size.X.ToString("0.0") + "x" + contestRect.Size.Y.ToString("0.0")
            + " contest_bottom=" + contestRect.End.Y.ToString("0.0")
            + " contest_rows=" + _hud.ContestRowCount
            + " contest_buttons=" + contestButtonsSeen
            + " contest_ok=" + contestPanelOk
            + " contest_sort=" + contestSortOk
            + " contest_search=" + contestSearchOk
            + " contest_search_row=" + contestSearchRowRect.Position.X.ToString("0.0") + ","
            + contestSearchRowRect.Position.Y.ToString("0.0") + " "
            + contestSearchRowRect.Size.X.ToString("0.0") + "x"
            + contestSearchRowRect.Size.Y.ToString("0.0")
            + " contest_search_hits=" + contestSearchQueryHits);
        return ok;
    }
}
