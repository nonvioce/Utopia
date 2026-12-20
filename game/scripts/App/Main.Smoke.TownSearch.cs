using System;
using Funfun.Game.Sim;
using Funfun.Game.UI;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 101 项 smoke：城镇面板名称搜索框（场所 / 投资名称子串匹配 / 归一 /
    /// 搜索空态与清除 / 零命令副作用）。
    /// 期望值全部从现场 live.Content.Places / Investments、live.Rules.Unlocks /
    /// Economy、TownPanel.SharesOf 与 ValidateOpenPlace / ValidatePurchaseInvestment
    /// 逐条现算，不写死条数与命中数。
    /// </summary>
    private bool RunTownSearchSmoke(out string report)
    {
        const string panelPath = "SafeMargin/VBox/InfoSlot/TownPanel";
        const string vboxPath = panelPath + "/TownVBox";
        const string headerPath = vboxPath + "/HeaderRow";
        const string scrollPath = vboxPath + "/TownScroll";
        const string rowsPath = scrollPath + "/TownRows";
        const string placeListPath = rowsPath + "/PlaceList";
        const string investmentListPath = rowsPath + "/InvestmentList";
        const string titlePath = headerPath + "/TownTitle";
        const string searchEmptyPath = panelPath + "/EmptyStateSearch";

        ISimulation live = _simHost.Simulation;
        IContent content = live.Content;
        IContentTable<PlaceDef> places = content.Places;
        IContentTable<InvestmentDef> investments = content.Investments;
        int placeTotal = places.Count;
        int investmentTotal = investments.Count;
        int total = placeTotal + investmentTotal;

        static string Normalize(string? text) =>
            (text ?? string.Empty).Trim().ToLowerInvariant();

        static bool NameMatches(string? name, string normalizedQuery) =>
            normalizedQuery.Length == 0
            || (name ?? string.Empty).ToLowerInvariant()
                .Contains(normalizedQuery, StringComparison.Ordinal);

        var placeIds = new string[placeTotal];
        var placeNames = new string[placeTotal];
        var placeHandles = new int[placeTotal];
        var placeOpened = new bool[placeTotal];
        var placeMet = new bool[placeTotal];
        var placeCheckOk = new bool[placeTotal];
        var placeCheckErr = new CommandError[placeTotal];
        int openedPlaces = 0;
        for (int i = 0; i < placeTotal; i++)
        {
            string id = places[i].Id;
            placeIds[i] = id;
            placeNames[i] = string.Empty;
            if (places.TryGet(id, out PlaceDef? definition, out int handle)
                && handle >= 0)
            {
                placeHandles[i] = handle;
                placeOpened[i] = live.Rules.Unlocks.IsPlaceOpened(handle);
                placeMet[i] = live.Rules.Unlocks.ArePlaceConditionsMet(handle);
                if (definition is not null)
                {
                    placeNames[i] = definition.Name ?? string.Empty;
                }
            }
            else
            {
                placeHandles[i] = -1;
                placeOpened[i] = false;
                placeMet[i] = false;
            }

            CommandResult check = _simHost.ValidateOpenPlace(id);
            placeCheckOk[i] = check.IsSuccess;
            placeCheckErr[i] = check.Error;
            if (placeOpened[i])
            {
                openedPlaces++;
            }
        }

        var investmentIds = new string[investmentTotal];
        var investmentNames = new string[investmentTotal];
        var investmentHandles = new int[investmentTotal];
        var investmentShares = new int[investmentTotal];
        var investmentCheckOk = new bool[investmentTotal];
        var investmentCheckErr = new CommandError[investmentTotal];
        int investedCount = 0;
        for (int i = 0; i < investmentTotal; i++)
        {
            string id = investments[i].Id;
            investmentIds[i] = id;
            investmentNames[i] = string.Empty;
            if (investments.TryGet(id, out InvestmentDef? definition, out int handle)
                && handle >= 0)
            {
                investmentHandles[i] = handle;
                investmentShares[i] = TownPanel.SharesOf(live, handle);
                if (definition is not null)
                {
                    investmentNames[i] = definition.Name ?? string.Empty;
                }
            }
            else
            {
                investmentHandles[i] = -1;
                investmentShares[i] = 0;
            }

            CommandResult check = _simHost.ValidatePurchaseInvestment(id);
            investmentCheckOk[i] = check.IsSuccess;
            investmentCheckErr[i] = check.Error;
            if (investmentShares[i] > 0)
            {
                investedCount++;
            }
        }

        string expectedTitle = "城镇 · 场所 " + openedPlaces + "/" + placeTotal
            + " · 投资 " + investedCount + "/" + investmentTotal;

        int NameMatchCount(string normalizedQuery)
        {
            int count = 0;
            for (int i = 0; i < placeTotal; i++)
            {
                if (NameMatches(placeNames[i], normalizedQuery))
                {
                    count++;
                }
            }

            for (int i = 0; i < investmentTotal; i++)
            {
                if (NameMatches(investmentNames[i], normalizedQuery))
                {
                    count++;
                }
            }

            return count;
        }

        int openPlaceEvents = 0;
        int buyInvestmentEvents = 0;
        int placeDetailEvents = 0;
        int investmentDetailEvents = 0;
        int placeOpenedEvents = 0;
        int investmentPurchasedEvents = 0;
        Hud.OpenPlaceRequestedEventHandler onHudOpenPlace = _ => openPlaceEvents++;
        Hud.BuyInvestmentRequestedEventHandler onHudBuyInvestment = _ => buyInvestmentEvents++;
        TownPanel? townPanelNode = _hud.GetNodeOrNull<TownPanel>(panelPath);
        TownPanel.OpenPlaceRequestedEventHandler onPanelOpenPlace = _ => openPlaceEvents++;
        TownPanel.BuyInvestmentRequestedEventHandler onPanelBuyInvestment = _ => buyInvestmentEvents++;
        TownPanel.PlaceDetailRequestedEventHandler onPlaceDetail = _ => placeDetailEvents++;
        TownPanel.InvestmentDetailRequestedEventHandler onInvestmentDetail =
            _ => investmentDetailEvents++;
        void OnPlaceOpened(int placeHandle) => placeOpenedEvents++;
        void OnInvestmentPurchased(int investmentHandle, int shares, long cost) =>
            investmentPurchasedEvents++;
        _hud.OpenPlaceRequested += onHudOpenPlace;
        _hud.BuyInvestmentRequested += onHudBuyInvestment;
        if (townPanelNode is not null)
        {
            townPanelNode.OpenPlaceRequested += onPanelOpenPlace;
            townPanelNode.BuyInvestmentRequested += onPanelBuyInvestment;
            townPanelNode.PlaceDetailRequested += onPlaceDetail;
            townPanelNode.InvestmentDetailRequested += onInvestmentDetail;
        }

        _simHost.PlaceOpened += OnPlaceOpened;
        _simHost.InvestmentPurchased += OnInvestmentPurchased;

        _hud.OpenTown();
        _hud.ClearTownSearch();
        _hud.RefreshTown();
        SettleTownSearchLayoutForSmoke();
        _hud.RefreshTown();

        Control? panel = _hud.GetNodeOrNull<Control>(panelPath);
        Control? vbox = _hud.GetNodeOrNull<Control>(vboxPath);
        Control? header = _hud.GetNodeOrNull<Control>(headerPath);
        Control? scroll = _hud.GetNodeOrNull<Control>(scrollPath);
        Control? rows = _hud.GetNodeOrNull<Control>(rowsPath);
        Control? placeList = _hud.GetNodeOrNull<Control>(placeListPath);
        Control? investmentList = _hud.GetNodeOrNull<Control>(investmentListPath);
        Label? title = _hud.GetNodeOrNull<Label>(titlePath);
        Control? searchRow = _hud.TownSearchRowNode;
        LineEdit? searchEdit = _hud.TownSearchField;
        Button? searchClear = _hud.TownSearchClearButton;

        var baselinePlaceText = new string[placeTotal];
        var baselinePlaceOpenEnabled = new bool[placeTotal];
        var baselinePlaceDetailEnabled = new bool[placeTotal];
        for (int i = 0; i < placeTotal; i++)
        {
            baselinePlaceText[i] = _hud.PlaceRowText(placeIds[i]);
            baselinePlaceOpenEnabled[i] = _hud.PlaceOpenEnabled(placeIds[i]);
            baselinePlaceDetailEnabled[i] = _hud.PlaceDetailEnabled(placeIds[i]);
        }

        var baselineInvestmentText = new string[investmentTotal];
        var baselineInvestmentBuyEnabled = new bool[investmentTotal];
        var baselineInvestmentDetailEnabled = new bool[investmentTotal];
        for (int i = 0; i < investmentTotal; i++)
        {
            baselineInvestmentText[i] = _hud.InvestmentRowText(investmentIds[i]);
            baselineInvestmentBuyEnabled[i] = _hud.InvestmentBuyEnabled(investmentIds[i]);
            baselineInvestmentDetailEnabled[i] = _hud.InvestmentDetailEnabled(investmentIds[i]);
        }

        long baselineGold = GoldOf(live);
        string baselineGuidance = townPanelNode?.GuidanceText ?? string.Empty;
        bool baselineGuidanceVisible = townPanelNode is not null && townPanelNode.GuidanceVisible;

        bool NoCommandUnchanged()
        {
            if (openPlaceEvents != 0
                || buyInvestmentEvents != 0
                || placeDetailEvents != 0
                || investmentDetailEvents != 0
                || placeOpenedEvents != 0
                || investmentPurchasedEvents != 0
                || GoldOf(live) != baselineGold
                || townPanelNode is null
                || townPanelNode.GuidanceText != baselineGuidance
                || townPanelNode.GuidanceVisible != baselineGuidanceVisible
                || _hud.TownDetailOpen)
            {
                return false;
            }

            for (int i = 0; i < placeTotal; i++)
            {
                int handle = placeHandles[i];
                bool openedNow = handle >= 0 && live.Rules.Unlocks.IsPlaceOpened(handle);
                bool metNow = handle >= 0 && live.Rules.Unlocks.ArePlaceConditionsMet(handle);
                CommandResult checkNow = _simHost.ValidateOpenPlace(placeIds[i]);
                if (openedNow != placeOpened[i]
                    || metNow != placeMet[i]
                    || checkNow.IsSuccess != placeCheckOk[i]
                    || checkNow.Error != placeCheckErr[i]
                    || _hud.PlaceRowText(placeIds[i]) != baselinePlaceText[i]
                    || _hud.PlaceOpenEnabled(placeIds[i]) != baselinePlaceOpenEnabled[i]
                    || _hud.PlaceDetailEnabled(placeIds[i]) != baselinePlaceDetailEnabled[i])
                {
                    return false;
                }
            }

            for (int i = 0; i < investmentTotal; i++)
            {
                int handle = investmentHandles[i];
                int sharesNow = handle >= 0 ? TownPanel.SharesOf(live, handle) : 0;
                CommandResult checkNow = _simHost.ValidatePurchaseInvestment(investmentIds[i]);
                if (sharesNow != investmentShares[i]
                    || checkNow.IsSuccess != investmentCheckOk[i]
                    || checkNow.Error != investmentCheckErr[i]
                    || _hud.InvestmentRowText(investmentIds[i]) != baselineInvestmentText[i]
                    || _hud.InvestmentBuyEnabled(investmentIds[i]) != baselineInvestmentBuyEnabled[i]
                    || _hud.InvestmentDetailEnabled(investmentIds[i])
                        != baselineInvestmentDetailEnabled[i])
                {
                    return false;
                }
            }

            return true;
        }

        bool noCommandOk = NoCommandUnchanged();

        // field：搜索行位于 HeaderRow 与 TownScroll 之间；输入框 + 清除按钮几何；
        // 默认空搜索全量可见且两段标题可见。
        bool defaultStateOk = _hud.TownSearch == string.Empty
            && _hud.TownSearchText == string.Empty
            && searchEdit is not null
            && searchEdit.Text == string.Empty
            && _hud.TownSearchMatchCount == total
            && _hud.TownVisibleRowCount == total
            && _hud.PlaceRowCount == placeTotal
            && _hud.InvestmentRowCount == investmentTotal
            && !_hud.TownSearchEmpty
            && !_hud.TownSearchEmptyVisible
            && _hud.PlaceTitleVisible
            && _hud.InvestmentTitleVisible;
        bool fieldOk = searchRow is HBoxContainer
            && searchRow == _hud.TownSearchRowNode
            && vbox is not null
            && searchRow.GetParent() == vbox
            && searchEdit is not null
            && searchClear is not null
            && searchEdit == _hud.TownSearchField
            && searchClear == _hud.TownSearchClearButton
            && searchEdit.GetParent() == searchRow
            && searchClear.GetParent() == searchRow
            && searchEdit.PlaceholderText == "搜索名称"
            && searchEdit.ClearButtonEnabled
            && searchEdit.Size.Y >= 56f - 0.5f
            && searchClear is TouchTarget
            && searchClear.Text == "清除"
            && searchClear.Size.X >= 88f - 0.5f
            && searchClear.Size.Y >= 56f - 0.5f
            && header is not null
            && scroll is not null
            && header.GetIndex() < searchRow.GetIndex()
            && searchRow.GetIndex() < scroll.GetIndex()
            && defaultStateOk;

        // 现场取一个能命中至少 1 条 Name 的 1–2 字子串作查询。
        string query = string.Empty;
        for (int i = 0; i < placeTotal && query.Length == 0; i++)
        {
            string name = placeNames[i].Trim();
            if (name.Length == 0)
            {
                continue;
            }

            string candidate = name.Length >= 2 ? name.Substring(0, 2) : name;
            if (NameMatchCount(Normalize(candidate)) > 0)
            {
                query = candidate;
            }
        }

        for (int i = 0; i < investmentTotal && query.Length == 0; i++)
        {
            string name = investmentNames[i].Trim();
            if (name.Length == 0)
            {
                continue;
            }

            string candidate = name.Length >= 2 ? name.Substring(0, 2) : name;
            if (NameMatchCount(Normalize(candidate)) > 0)
            {
                query = candidate;
            }
        }

        string normalizedQuery = Normalize(query);
        int narrowExpected = NameMatchCount(normalizedQuery);
        bool narrowOk = false;
        bool normalizeOk = false;
        bool emptyOk = false;
        bool clearOk = false;
        bool placeIdProbeSkipped = false;
        bool investmentIdProbeSkipped = false;

        if (query.Length > 0)
        {
            // narrow：只按 Name 匹配；行数不变；两段标题按现场可见行收口。
            _hud.SetTownSearch(query);
            int expectedPlaceVisible = 0;
            int expectedInvestmentVisible = 0;
            bool rowsMatch = true;
            for (int i = 0; i < placeTotal; i++)
            {
                bool expectedVisible = NameMatches(placeNames[i], normalizedQuery);
                if (expectedVisible)
                {
                    expectedPlaceVisible++;
                }

                rowsMatch &= _hud.PlaceRowVisible(placeIds[i]) == expectedVisible;
            }

            for (int i = 0; i < investmentTotal; i++)
            {
                bool expectedVisible = NameMatches(investmentNames[i], normalizedQuery);
                if (expectedVisible)
                {
                    expectedInvestmentVisible++;
                }

                rowsMatch &= _hud.InvestmentRowVisible(investmentIds[i]) == expectedVisible;
            }

            bool titlesOk = _hud.PlaceTitleVisible == (placeTotal == 0 || expectedPlaceVisible > 0)
                && _hud.InvestmentTitleVisible
                    == (investmentTotal == 0 || expectedInvestmentVisible > 0);
            narrowOk = narrowExpected > 0
                && _hud.TownSearch == normalizedQuery
                && _hud.TownSearchText == query
                && _hud.TownSearchMatchCount == narrowExpected
                && _hud.TownVisibleRowCount == narrowExpected
                && _hud.VisiblePlaceRowCount == expectedPlaceVisible
                && _hud.VisibleInvestmentRowCount == expectedInvestmentVisible
                && rowsMatch
                && titlesOk
                && _hud.PlaceRowCount == placeTotal
                && _hud.InvestmentRowCount == investmentTotal
                && !_hud.TownSearchEmpty
                && !_hud.TownSearchEmptyVisible;
            noCommandOk &= NoCommandUnchanged();

            // normalize：两侧空白 + 大小写归一；纯空白不过滤；Id 不作匹配对象。
            string spacedUpper = "  " + query.ToUpperInvariant() + "  ";
            _hud.SetTownSearch(spacedUpper);
            bool spacedUpperOk = _hud.TownSearch == normalizedQuery
                && _hud.TownSearchText == spacedUpper
                && _hud.TownSearchMatchCount == narrowExpected
                && _hud.TownVisibleRowCount == narrowExpected
                && _hud.VisiblePlaceRowCount == expectedPlaceVisible
                && _hud.VisibleInvestmentRowCount == expectedInvestmentVisible;
            _hud.SetTownSearch("   ");
            bool blankOk = _hud.TownSearch == string.Empty
                && _hud.TownVisibleRowCount == total
                && _hud.TownSearchMatchCount == total
                && !_hud.TownSearchEmpty;

            bool placeIdOk = true;
            string placeProbeId = string.Empty;
            for (int i = 0; i < placeTotal && placeProbeId.Length == 0; i++)
            {
                string candidateId = placeIds[i];
                string normalizedId = Normalize(candidateId);
                if (normalizedId.Length > 0 && NameMatchCount(normalizedId) == 0)
                {
                    placeProbeId = candidateId;
                }
            }

            if (placeProbeId.Length > 0)
            {
                _hud.SetTownSearch(placeProbeId);
                placeIdOk = _hud.TownSearch == Normalize(placeProbeId)
                    && _hud.TownSearchMatchCount == 0
                    && _hud.TownVisibleRowCount == 0
                    && _hud.TownSearchEmpty == (total > 0)
                    && _hud.TownSearchEmptyVisible == (total > 0);
            }
            else
            {
                placeIdProbeSkipped = true;
            }

            bool investmentIdOk = true;
            string investmentProbeId = string.Empty;
            for (int i = 0; i < investmentTotal && investmentProbeId.Length == 0; i++)
            {
                string candidateId = investmentIds[i];
                string normalizedId = Normalize(candidateId);
                if (normalizedId.Length > 0 && NameMatchCount(normalizedId) == 0)
                {
                    investmentProbeId = candidateId;
                }
            }

            if (investmentProbeId.Length > 0)
            {
                _hud.SetTownSearch(investmentProbeId);
                investmentIdOk = _hud.TownSearch == Normalize(investmentProbeId)
                    && _hud.TownSearchMatchCount == 0
                    && _hud.TownVisibleRowCount == 0
                    && _hud.TownSearchEmpty == (total > 0)
                    && _hud.TownSearchEmptyVisible == (total > 0);
            }
            else
            {
                investmentIdProbeSkipped = true;
            }

            _hud.ClearTownSearch();
            normalizeOk = spacedUpperOk
                && blankOk
                && placeIdOk
                && investmentIdOk
                && _hud.TownSearch == string.Empty
                && _hud.TownVisibleRowCount == total;
            noCommandOk &= NoCommandUnchanged();

            // empty：无命中显示搜索空态；节点挂 TownPanel 自身；两段标题按现场收口。
            _hud.SetTownSearch("__none__");
            Control? searchEmptyNode = _hud.GetNodeOrNull<Control>(searchEmptyPath);
            bool hiddenDetailsOk = true;
            for (int i = 0; i < placeTotal; i++)
            {
                hiddenDetailsOk &= !_hud.PlaceRowVisible(placeIds[i])
                    && _hud.PlaceDetailEnabled(placeIds[i]);
            }

            for (int i = 0; i < investmentTotal; i++)
            {
                hiddenDetailsOk &= !_hud.InvestmentRowVisible(investmentIds[i])
                    && _hud.InvestmentDetailEnabled(investmentIds[i]);
            }

            emptyOk = NameMatchCount("__none__") == 0
                && _hud.TownSearch == "__none__"
                && _hud.TownVisibleRowCount == 0
                && _hud.VisiblePlaceRowCount == 0
                && _hud.VisibleInvestmentRowCount == 0
                && _hud.TownSearchMatchCount == 0
                && _hud.TownSearchEmpty
                && _hud.TownSearchEmptyVisible
                && _hud.TownSearchEmptyText == "没有匹配的条目"
                && _hud.TownSearchEmptyActionText == "清除搜索"
                && _hud.TownSearchEmptyActionNode is not null
                && searchEmptyNode is EmptyState
                && panel is not null
                && searchEmptyNode.GetParent() == panel
                && searchEmptyNode.Visible
                && searchEmptyNode.IsVisibleInTree()
                && rows is not null
                && rows.GetNodeOrNull("EmptyStateSearch") is null
                && placeList is not null
                && placeList.GetNodeOrNull("EmptyStateSearch") is null
                && investmentList is not null
                && investmentList.GetNodeOrNull("EmptyStateSearch") is null
                && _hud.PlaceRowCount == placeTotal
                && _hud.InvestmentRowCount == investmentTotal
                && _hud.PlaceTitleVisible == (placeTotal == 0)
                && _hud.InvestmentTitleVisible == (investmentTotal == 0)
                && hiddenDetailsOk;
            noCommandOk &= NoCommandUnchanged();

            // clear：搜索空态下走清除按钮真实 Pressed 信号还原；SetSearch + ClearSearch 同样还原。
            _hud.PressTownSearchClear();
            bool pressClearOk = _hud.TownSearchField.Text == string.Empty
                && _hud.TownSearchText == string.Empty
                && _hud.TownSearch == string.Empty
                && _hud.TownVisibleRowCount == total
                && _hud.TownSearchMatchCount == total
                && !_hud.TownSearchEmpty
                && !_hud.TownSearchEmptyVisible
                && _hud.PlaceTitleVisible
                && _hud.InvestmentTitleVisible;
            _hud.SetTownSearch(query);
            _hud.ClearTownSearch();
            bool apiClearOk = _hud.TownSearch == string.Empty
                && _hud.TownSearchText == string.Empty
                && _hud.TownVisibleRowCount == total
                && !_hud.TownSearchEmpty
                && !_hud.TownSearchEmptyVisible;
            clearOk = pressClearOk && apiClearOk;
            noCommandOk &= NoCommandUnchanged();
        }

        noCommandOk &= NoCommandUnchanged();

        // restore：清搜索 + 刷新并收面板。
        _hud.ClearTownSearch();
        _hud.RefreshTown();
        bool restoreOk = _hud.TownSearch == string.Empty
            && _hud.TownSearchText == string.Empty
            && _hud.TownVisibleRowCount == total
            && _hud.TownSearchMatchCount == total
            && _hud.PlaceRowCount == placeTotal
            && _hud.InvestmentRowCount == investmentTotal
            && !_hud.TownSearchEmpty
            && !_hud.TownSearchEmptyVisible
            && _hud.PlaceTitleVisible
            && _hud.InvestmentTitleVisible
            && title is not null
            && title.Text == expectedTitle;
        _hud.CloseTown();
        restoreOk &= !_hud.TownPanelOpen;
        noCommandOk &= NoCommandUnchanged();

        _simHost.PlaceOpened -= OnPlaceOpened;
        _simHost.InvestmentPurchased -= OnInvestmentPurchased;
        _hud.OpenPlaceRequested -= onHudOpenPlace;
        _hud.BuyInvestmentRequested -= onHudBuyInvestment;
        if (townPanelNode is not null)
        {
            townPanelNode.OpenPlaceRequested -= onPanelOpenPlace;
            townPanelNode.BuyInvestmentRequested -= onPanelBuyInvestment;
            townPanelNode.PlaceDetailRequested -= onPlaceDetail;
            townPanelNode.InvestmentDetailRequested -= onInvestmentDetail;
        }

        bool ok = fieldOk
            && narrowOk
            && normalizeOk
            && emptyOk
            && clearOk
            && noCommandOk
            && restoreOk;
        report = "townSearch: field=" + fieldOk
            + " narrow=" + narrowOk
            + " normalize=" + normalizeOk
            + " empty=" + emptyOk
            + " clear=" + clearOk
            + " noCommand=" + noCommandOk
            + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        if (placeIdProbeSkipped)
        {
            report += "townSearchNote: placeId skipped (every id appears in a name)\n";
        }

        if (investmentIdProbeSkipped)
        {
            report += "townSearchNote: investmentId skipped (every id appears in a name)\n";
        }

        return ok;
    }

    /// <summary>smoke 同步布局夹具：只触发容器排序与最小尺寸，不改生产几何。</summary>
    private void SettleTownSearchLayoutForSmoke()
    {
        Control? safe = _hud.GetNodeOrNull<Control>("SafeMargin");
        Control? vbox = _hud.GetNodeOrNull<Control>("SafeMargin/VBox");
        Control? infoSlot = vbox?.GetNodeOrNull<Control>("InfoSlot");
        Control? panel = infoSlot?.GetNodeOrNull<Control>("TownPanel");
        Control? townVBox = panel?.GetNodeOrNull<Control>("TownVBox");
        Control? header = townVBox?.GetNodeOrNull<Control>("HeaderRow");
        Control? searchRow = townVBox?.GetNodeOrNull<Control>("TownSearchRow");
        Control? searchEdit = searchRow?.GetNodeOrNull<Control>("TownSearchEdit");
        Control? searchClear = searchRow?.GetNodeOrNull<Control>("TownSearchClearButton");
        Control? scroll = townVBox?.GetNodeOrNull<Control>("TownScroll");
        Control? rows = scroll?.GetNodeOrNull<Control>("TownRows");
        searchEdit?.UpdateMinimumSize();
        searchClear?.UpdateMinimumSize();
        searchRow?.UpdateMinimumSize();
        safe?.Notification((int)Container.NotificationSortChildren);
        vbox?.Notification((int)Container.NotificationSortChildren);
        infoSlot?.Notification((int)Container.NotificationSortChildren);
        panel?.Notification((int)Container.NotificationSortChildren);
        townVBox?.Notification((int)Container.NotificationSortChildren);
        header?.Notification((int)Container.NotificationSortChildren);
        searchRow?.Notification((int)Container.NotificationSortChildren);
        scroll?.Notification((int)Container.NotificationSortChildren);
        rows?.Notification((int)Container.NotificationSortChildren);
    }
}
