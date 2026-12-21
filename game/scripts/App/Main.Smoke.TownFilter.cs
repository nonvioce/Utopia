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
    /// 第 104 项 smoke：城镇面板状态筛选（全部 / 可做 / 已完成）+ 筛选空态一键看全部。
    /// 期望值全部从现场 live.Content.Places / Investments、live.Rules.Unlocks.IsPlaceOpened、
    /// TownPanel.SharesOf 与 ValidateOpenPlace / ValidatePurchaseInvestment 逐条现算，
    /// 不写死条数与状态；整段零命令、不发开放/入股/详情/关闭/下一步信号。
    /// </summary>
    private bool RunTownFilterSmoke(out string report)
    {
        const string panelPath = "SafeMargin/VBox/InfoSlot/TownPanel";
        const string vboxPath = panelPath + "/TownVBox";
        const string headerPath = vboxPath + "/HeaderRow";
        const string titlePath = headerPath + "/TownTitle";
        const string filterRowPath = vboxPath + "/TownFilterRow";
        const string scrollPath = vboxPath + "/TownScroll";
        const string rowsPath = scrollPath + "/TownRows";
        const string placeListPath = rowsPath + "/PlaceList";
        const string investmentListPath = rowsPath + "/InvestmentList";
        const string filterEmptyPath = panelPath + "/EmptyStateFilter";

        ISimulation live = _simHost.Simulation;
        IContent content = live.Content;
        IContentTable<PlaceDef> places = content.Places;
        IContentTable<InvestmentDef> investments = content.Investments;
        int placeTotal = places.Count;
        int investmentTotal = investments.Count;
        int total = placeTotal + investmentTotal;
        int monthIndex = live.Date.Year * 12 + live.Date.Month;

        var placeIds = new string[placeTotal];
        var placeHandles = new int[placeTotal];
        var placeDone = new bool[placeTotal];
        var placeCanDo = new bool[placeTotal];
        var placeOpened = new bool[placeTotal];
        var placeMet = new bool[placeTotal];
        var placeCheckOk = new bool[placeTotal];
        var placeCheckErr = new CommandError[placeTotal];
        int todoVisible = 0;
        int doneVisible = 0;
        int openedPlaces = 0;
        for (int i = 0; i < placeTotal; i++)
        {
            string id = places[i].Id;
            placeIds[i] = id;
            bool valid = places.TryGet(id, out PlaceDef? definition, out int handle)
                && handle >= 0
                && definition is not null;
            if (valid)
            {
                placeHandles[i] = handle;
                placeDone[i] = live.Rules.Unlocks.IsPlaceOpened(handle);
                placeMet[i] = live.Rules.Unlocks.ArePlaceConditionsMet(handle);
            }
            else
            {
                placeHandles[i] = -1;
                placeDone[i] = false;
                placeMet[i] = false;
            }

            CommandResult check = _simHost.ValidateOpenPlace(id);
            placeCheckOk[i] = check.IsSuccess;
            placeCheckErr[i] = check.Error;
            placeOpened[i] = placeDone[i];
            placeCanDo[i] = valid && !placeDone[i] && check.IsSuccess;
            if (placeDone[i])
            {
                doneVisible++;
                openedPlaces++;
            }

            if (placeCanDo[i])
            {
                todoVisible++;
            }
        }

        var investmentIds = new string[investmentTotal];
        var investmentHandles = new int[investmentTotal];
        var investmentShares = new int[investmentTotal];
        var investmentCost = new long[investmentTotal];
        var investmentDividend = new long[investmentTotal];
        var investmentDone = new bool[investmentTotal];
        var investmentCanDo = new bool[investmentTotal];
        var investmentCheckOk = new bool[investmentTotal];
        var investmentCheckErr = new CommandError[investmentTotal];
        int investedCount = 0;
        for (int i = 0; i < investmentTotal; i++)
        {
            string id = investments[i].Id;
            investmentIds[i] = id;
            bool valid = investments.TryGet(id, out InvestmentDef? definition, out int handle)
                && handle >= 0
                && definition is not null;
            if (valid)
            {
                investmentHandles[i] = handle;
                investmentShares[i] = TownPanel.SharesOf(live, handle);
                investmentCost[i] = live.Rules.Economy.InvestmentCost(handle);
                investmentDividend[i] = live.Rules.Economy.InvestmentDividend(handle, monthIndex);
                investmentDone[i] = investmentShares[i] > 0 && definition!.CostUpPercent <= 0;
            }
            else
            {
                investmentHandles[i] = -1;
                investmentShares[i] = 0;
                investmentCost[i] = 0;
                investmentDividend[i] = 0;
                investmentDone[i] = false;
            }

            CommandResult check = _simHost.ValidatePurchaseInvestment(id);
            investmentCheckOk[i] = check.IsSuccess;
            investmentCheckErr[i] = check.Error;
            investmentCanDo[i] = valid && !investmentDone[i] && check.IsSuccess;
            if (investmentShares[i] > 0)
            {
                investedCount++;
            }

            if (investmentDone[i])
            {
                doneVisible++;
            }

            if (investmentCanDo[i])
            {
                todoVisible++;
            }
        }

        int allVisible = placeTotal + investmentTotal;
        string expectedTitle = "城镇 · 场所 " + openedPlaces + "/" + placeTotal
            + " · 投资 " + investedCount + "/" + investmentTotal;

        int hudOpenEvents = 0;
        int hudBuyEvents = 0;
        int panelOpenEvents = 0;
        int panelBuyEvents = 0;
        int panelPlaceDetailEvents = 0;
        int panelInvestmentDetailEvents = 0;
        int panelCloseEvents = 0;
        int panelNextStepEvents = 0;
        int simPlaceOpenedEvents = 0;
        int simInvestmentPurchasedEvents = 0;
        Hud.OpenPlaceRequestedEventHandler onHudOpen = _ => hudOpenEvents++;
        Hud.BuyInvestmentRequestedEventHandler onHudBuy = _ => hudBuyEvents++;
        TownPanel? townPanelNode = _hud.GetNodeOrNull<TownPanel>(panelPath);
        TownPanel.OpenPlaceRequestedEventHandler onPanelOpen = _ => panelOpenEvents++;
        TownPanel.BuyInvestmentRequestedEventHandler onPanelBuy = _ => panelBuyEvents++;
        TownPanel.PlaceDetailRequestedEventHandler onPanelPlaceDetail =
            _ => panelPlaceDetailEvents++;
        TownPanel.InvestmentDetailRequestedEventHandler onPanelInvestmentDetail =
            _ => panelInvestmentDetailEvents++;
        TownPanel.CloseRequestedEventHandler onPanelClose = () => panelCloseEvents++;
        TownPanel.NextStepRequestedEventHandler onPanelNextStep = _ => panelNextStepEvents++;
        void OnPlaceOpened(int placeHandle) => simPlaceOpenedEvents++;
        void OnInvestmentPurchased(int investmentHandle, int shares, long cost) =>
            simInvestmentPurchasedEvents++;
        _hud.OpenPlaceRequested += onHudOpen;
        _hud.BuyInvestmentRequested += onHudBuy;
        if (townPanelNode is not null)
        {
            townPanelNode.OpenPlaceRequested += onPanelOpen;
            townPanelNode.BuyInvestmentRequested += onPanelBuy;
            townPanelNode.PlaceDetailRequested += onPanelPlaceDetail;
            townPanelNode.InvestmentDetailRequested += onPanelInvestmentDetail;
            townPanelNode.CloseRequested += onPanelClose;
            townPanelNode.NextStepRequested += onPanelNextStep;
        }

        _simHost.PlaceOpened += OnPlaceOpened;
        _simHost.InvestmentPurchased += OnInvestmentPurchased;

        _hud.OpenTown();
        _hud.SetTownFilter(string.Empty);
        _hud.ClearTownSearch();
        _hud.RefreshTown();
        SettleTownSearchLayoutForSmoke();
        SettleTownFilterLayoutForSmoke();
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
        HBoxContainer? filterRowNode = _hud.GetNodeOrNull<HBoxContainer>(filterRowPath);
        HBoxContainer filterRow = _hud.TownFilterRowNode;

        Rect2 panelRect = panel?.GetGlobalRect() ?? default;
        bool InsidePanel(Rect2 inner) =>
            inner.Position.X >= panelRect.Position.X - 0.5f
            && inner.Position.Y >= panelRect.Position.Y - 0.5f
            && inner.End.X <= panelRect.End.X + 0.5f
            && inner.End.Y <= panelRect.End.Y + 0.5f;

        var baselinePlaceText = new string[placeTotal];
        var baselinePlaceOpenEnabled = new bool[placeTotal];
        for (int i = 0; i < placeTotal; i++)
        {
            baselinePlaceText[i] = _hud.PlaceRowText(placeIds[i]);
            baselinePlaceOpenEnabled[i] = _hud.PlaceOpenEnabled(placeIds[i]);
        }

        var baselineInvestmentText = new string[investmentTotal];
        var baselineInvestmentBuyEnabled = new bool[investmentTotal];
        for (int i = 0; i < investmentTotal; i++)
        {
            baselineInvestmentText[i] = _hud.InvestmentRowText(investmentIds[i]);
            baselineInvestmentBuyEnabled[i] = _hud.InvestmentBuyEnabled(investmentIds[i]);
        }

        long baselineGold = GoldOf(live);
        string baselineGuidance = townPanelNode?.GuidanceText ?? string.Empty;
        bool baselineGuidanceVisible = townPanelNode is not null && townPanelNode.GuidanceVisible;
        string baselineTitle = title?.Text ?? string.Empty;

        bool NoCommandUnchanged()
        {
            if (hudOpenEvents != 0
                || hudBuyEvents != 0
                || panelOpenEvents != 0
                || panelBuyEvents != 0
                || panelPlaceDetailEvents != 0
                || panelInvestmentDetailEvents != 0
                || panelCloseEvents != 0
                || panelNextStepEvents != 0
                || simPlaceOpenedEvents != 0
                || simInvestmentPurchasedEvents != 0
                || GoldOf(live) != baselineGold
                || townPanelNode is null
                || townPanelNode.GuidanceText != baselineGuidance
                || townPanelNode.GuidanceVisible != baselineGuidanceVisible
                || (title?.Text ?? string.Empty) != baselineTitle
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
                if (openedNow != placeDone[i]
                    || openedNow != placeOpened[i]
                    || metNow != placeMet[i]
                    || checkNow.IsSuccess != placeCheckOk[i]
                    || checkNow.Error != placeCheckErr[i]
                    || _hud.PlaceRowText(placeIds[i]) != baselinePlaceText[i]
                    || _hud.PlaceOpenEnabled(placeIds[i]) != baselinePlaceOpenEnabled[i])
                {
                    return false;
                }
            }

            for (int i = 0; i < investmentTotal; i++)
            {
                int handle = investmentHandles[i];
                int sharesNow = handle >= 0 ? TownPanel.SharesOf(live, handle) : 0;
                long costNow = handle >= 0 ? live.Rules.Economy.InvestmentCost(handle) : 0;
                long dividendNow = handle >= 0
                    ? live.Rules.Economy.InvestmentDividend(handle, monthIndex)
                    : 0;
                CommandResult checkNow = _simHost.ValidatePurchaseInvestment(investmentIds[i]);
                if (sharesNow != investmentShares[i]
                    || costNow != investmentCost[i]
                    || dividendNow != investmentDividend[i]
                    || checkNow.IsSuccess != investmentCheckOk[i]
                    || checkNow.Error != investmentCheckErr[i]
                    || _hud.InvestmentRowText(investmentIds[i]) != baselineInvestmentText[i]
                    || _hud.InvestmentBuyEnabled(investmentIds[i])
                        != baselineInvestmentBuyEnabled[i])
                {
                    return false;
                }
            }

            return true;
        }

        bool noCommandOk = NoCommandUnchanged();

        // field：筛选行位于搜索行与滚动区之间；三个按钮 88/120/144 × 56、都在面板内；
        // 默认「全部」按下且全量可见。
        string[] expectedLabels = { "全部", "可做", "已完成" };
        float[] expectedWidths = { 88f, 120f, 144f };
        bool fieldOk = _hud.TownFilterTabs == 3
            && filterRowNode is HBoxContainer
            && filterRow == filterRowNode
            && vbox is not null
            && filterRow.GetParent() == vbox
            && header is not null
            && searchRow is not null
            && scroll is not null
            && header.GetIndex() < searchRow.GetIndex()
            && searchRow.GetIndex() < filterRow.GetIndex()
            && filterRow.GetIndex() < scroll.GetIndex()
            && _hud.TownFilter == string.Empty
            && _hud.TownFilterPressedAt(0)
            && !_hud.TownFilterPressedAt(1)
            && !_hud.TownFilterPressedAt(2)
            && _hud.TownVisibleRowCount == allVisible
            && _hud.PlaceRowCount == placeTotal
            && _hud.InvestmentRowCount == investmentTotal
            && !_hud.TownFilterEmpty
            && !_hud.TownFilterEmptyVisible
            && !_hud.TownSearchEmpty
            && !_hud.TownSearchEmptyVisible;
        for (int i = 0; i < 3; i++)
        {
            Button button = _hud.TownFilterButtonAt(i);
            fieldOk &= button is TouchTarget
                && _hud.TownFilterTextAt(i) == expectedLabels[i]
                && button.Text == expectedLabels[i]
                && button.GetParent() == filterRow
                && button.Size.X >= expectedWidths[i] - 0.5f
                && button.Size.Y >= 56f - 0.5f
                && InsidePanel(button.GetGlobalRect());
        }

        // tabs：走三个筛选按钮的 Pressed 真实信号链切档，按钮互斥且状态键归一。
        bool tabsOk = true;
        _hud.PressTownFilter(1);
        tabsOk &= _hud.TownFilter == "todo"
            && _hud.TownFilterPressedAt(1)
            && !_hud.TownFilterPressedAt(0)
            && !_hud.TownFilterPressedAt(2);
        _hud.PressTownFilter(2);
        tabsOk &= _hud.TownFilter == "done"
            && _hud.TownFilterPressedAt(2)
            && !_hud.TownFilterPressedAt(0)
            && !_hud.TownFilterPressedAt(1);
        _hud.PressTownFilter(0);
        tabsOk &= _hud.TownFilter == string.Empty
            && _hud.TownFilterPressedAt(0)
            && !_hud.TownFilterPressedAt(1)
            && !_hud.TownFilterPressedAt(2);

        // filter：逐条核对行显隐（只看 Done / CanDo），隐藏行文案与可用性照旧。
        bool rowsMatchBaselineOk = true;
        bool FilterCheck(string key, bool doneFilter, int expectedVisible)
        {
            _hud.SetTownFilter(key);
            int expectedPlacesVisible = 0;
            int expectedInvestmentsVisible = 0;
            bool ok = _hud.TownFilter == key;
            for (int i = 0; i < placeTotal; i++)
            {
                bool expected = doneFilter ? placeDone[i] : placeCanDo[i];
                if (expected)
                {
                    expectedPlacesVisible++;
                }

                ok &= _hud.PlaceRowVisible(placeIds[i]) == expected;
                rowsMatchBaselineOk &= _hud.PlaceRowText(placeIds[i]) == baselinePlaceText[i]
                    && _hud.PlaceOpenEnabled(placeIds[i]) == baselinePlaceOpenEnabled[i];
            }

            for (int i = 0; i < investmentTotal; i++)
            {
                bool expected = doneFilter ? investmentDone[i] : investmentCanDo[i];
                if (expected)
                {
                    expectedInvestmentsVisible++;
                }

                ok &= _hud.InvestmentRowVisible(investmentIds[i]) == expected;
                rowsMatchBaselineOk &= _hud.InvestmentRowText(investmentIds[i])
                        == baselineInvestmentText[i]
                    && _hud.InvestmentBuyEnabled(investmentIds[i])
                        == baselineInvestmentBuyEnabled[i];
            }

            ok &= _hud.VisiblePlaceRowCount == expectedPlacesVisible
                && _hud.VisibleInvestmentRowCount == expectedInvestmentsVisible
                && _hud.TownVisibleRowCount == expectedVisible
                && _hud.TownVisibleRowCount
                    == expectedPlacesVisible + expectedInvestmentsVisible
                && _hud.PlaceRowCount == placeTotal
                && _hud.InvestmentRowCount == investmentTotal;
            return ok;
        }

        bool filterOk = FilterCheck("todo", false, todoVisible)
            && FilterCheck("done", true, doneVisible)
            && rowsMatchBaselineOk;
        _hud.SetTownFilter("invalid");
        filterOk &= _hud.TownFilter == string.Empty
            && _hud.TownFilterPressedAt(0)
            && _hud.TownVisibleRowCount == allVisible;
        _hud.SetTownFilter("  ");
        filterOk &= _hud.TownFilter == string.Empty
            && _hud.TownFilterPressedAt(0)
            && _hud.TownVisibleRowCount == allVisible;
        _hud.SetTownFilter(null);
        filterOk &= _hud.TownFilter == string.Empty
            && _hud.TownFilterPressedAt(0)
            && _hud.TownVisibleRowCount == allVisible;

        // sections：某段可见 0 行且该段有内容时隐藏段标题；切回全部两段标题都可见。
        bool SectionsMatch(string key)
        {
            _hud.SetTownFilter(key);
            bool ok = true;
            if (placeTotal == 0)
            {
                ok &= _hud.PlaceTitleVisible;
            }
            else
            {
                int visiblePlaces = 0;
                for (int i = 0; i < placeTotal; i++)
                {
                    if (key == "done" ? placeDone[i] : placeCanDo[i])
                    {
                        visiblePlaces++;
                    }
                }

                ok &= _hud.PlaceTitleVisible == (visiblePlaces > 0);
            }

            if (investmentTotal == 0)
            {
                ok &= _hud.InvestmentTitleVisible;
            }
            else
            {
                int visibleInvestments = 0;
                for (int i = 0; i < investmentTotal; i++)
                {
                    if (key == "done" ? investmentDone[i] : investmentCanDo[i])
                    {
                        visibleInvestments++;
                    }
                }

                ok &= _hud.InvestmentTitleVisible == (visibleInvestments > 0);
            }

            return ok;
        }

        bool sectionsOk = SectionsMatch("todo") && SectionsMatch("done");
        _hud.SetTownFilter(string.Empty);
        sectionsOk &= _hud.PlaceTitleVisible && _hud.InvestmentTitleVisible;

        // empty：找现场 0 行档（done 优先，再 todo）；有空态档时严格断言，无则跳过只记标记。
        int zeroTabIndex = -1;
        string zeroTabKey = string.Empty;
        if (total > 0 && doneVisible == 0)
        {
            zeroTabIndex = 2;
            zeroTabKey = "done";
        }
        else if (total > 0 && todoVisible == 0)
        {
            zeroTabIndex = 1;
            zeroTabKey = "todo";
        }

        Control? filterEmptyNode = _hud.GetNodeOrNull<Control>(filterEmptyPath);
        bool emptyOk;
        bool actionOk = true;
        if (zeroTabIndex >= 0)
        {
            emptyOk = filterEmptyNode is EmptyState
                && panel is not null
                && filterEmptyNode.GetParent() == panel
                && rows is not null
                && rows.GetNodeOrNull("EmptyStateFilter") is null
                && placeList is not null
                && placeList.GetNodeOrNull("EmptyStateFilter") is null
                && investmentList is not null
                && investmentList.GetNodeOrNull("EmptyStateFilter") is null
                && _hud.TownFilterEmptyText == "这一类还没有条目"
                && _hud.TownFilterEmptyActionText == "看全部"
                && _hud.TownFilterEmptyActionNode is not null;
            _hud.SetTownFilter(zeroTabKey);
            emptyOk &= filterEmptyNode is not null
                && filterEmptyNode.Visible
                && filterEmptyNode.IsVisibleInTree()
                && _hud.TownFilterEmpty
                && _hud.TownFilterEmptyVisible
                && _hud.TownVisibleRowCount == 0
                && !_hud.TownSearchEmpty
                && !_hud.TownSearchEmptyVisible;
            _hud.SetTownFilter(string.Empty);
            emptyOk &= filterEmptyNode is not null
                && !filterEmptyNode.Visible
                && !_hud.TownFilterEmpty
                && !_hud.TownFilterEmptyVisible
                && _hud.TownVisibleRowCount == allVisible;

            _hud.SetTownFilter(zeroTabKey);
            _hud.PressTownFilterEmptyAction();
            actionOk = _hud.TownFilter == string.Empty
                && _hud.TownFilterPressedAt(0)
                && !_hud.TownFilterPressedAt(1)
                && !_hud.TownFilterPressedAt(2)
                && _hud.TownVisibleRowCount == allVisible
                && !_hud.TownFilterEmpty
                && !_hud.TownFilterEmptyVisible;
        }
        else
        {
            emptyOk = true;
            actionOk = true;
            _hud.SetTownFilter(string.Empty);
        }

        // counts：标题全表口径三档一致；行数恒为内容表条数；两段可见数合计一致。
        bool countsOk = title is not null && title.Text == expectedTitle;
        string[] allKeys = { string.Empty, "todo", "done" };
        for (int i = 0; i < allKeys.Length; i++)
        {
            _hud.SetTownFilter(allKeys[i]);
            countsOk &= title is not null
                && title.Text == expectedTitle
                && _hud.PlaceRowCount == places.Count
                && _hud.InvestmentRowCount == investments.Count
                && _hud.VisiblePlaceRowCount + _hud.VisibleInvestmentRowCount
                    == _hud.TownVisibleRowCount;
        }

        noCommandOk &= NoCommandUnchanged();

        // restore：复位筛选并收面板。
        _hud.SetTownFilter(string.Empty);
        _hud.RefreshTown();
        bool restoreOk = _hud.TownFilter == string.Empty
            && _hud.TownFilterPressedAt(0)
            && !_hud.TownFilterPressedAt(1)
            && !_hud.TownFilterPressedAt(2)
            && _hud.TownVisibleRowCount == allVisible
            && _hud.PlaceRowCount == placeTotal
            && _hud.InvestmentRowCount == investmentTotal
            && !_hud.TownFilterEmpty
            && !_hud.TownFilterEmptyVisible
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
        _hud.OpenPlaceRequested -= onHudOpen;
        _hud.BuyInvestmentRequested -= onHudBuy;
        if (townPanelNode is not null)
        {
            townPanelNode.OpenPlaceRequested -= onPanelOpen;
            townPanelNode.BuyInvestmentRequested -= onPanelBuy;
            townPanelNode.PlaceDetailRequested -= onPanelPlaceDetail;
            townPanelNode.InvestmentDetailRequested -= onPanelInvestmentDetail;
            townPanelNode.CloseRequested -= onPanelClose;
            townPanelNode.NextStepRequested -= onPanelNextStep;
        }

        bool ok = fieldOk
            && tabsOk
            && filterOk
            && sectionsOk
            && emptyOk
            && actionOk
            && countsOk
            && noCommandOk
            && restoreOk;
        report = "townFilter: field=" + fieldOk
            + " tabs=" + tabsOk
            + " filter=" + filterOk
            + " sections=" + sectionsOk
            + " empty=" + emptyOk
            + " action=" + actionOk
            + " counts=" + countsOk
            + " noCommand=" + noCommandOk
            + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        if (zeroTabIndex < 0)
        {
            report += "townFilterNote: empty=none skipped\n";
        }

        return ok;
    }

    /// <summary>smoke 同步布局夹具：只触发容器排序与最小尺寸，不改生产几何。</summary>
    private void SettleTownFilterLayoutForSmoke()
    {
        Control? safe = _hud.GetNodeOrNull<Control>("SafeMargin");
        Control? vbox = _hud.GetNodeOrNull<Control>("SafeMargin/VBox");
        Control? infoSlot = vbox?.GetNodeOrNull<Control>("InfoSlot");
        Control? panel = infoSlot?.GetNodeOrNull<Control>("TownPanel");
        Control? townVBox = panel?.GetNodeOrNull<Control>("TownVBox");
        Control? header = townVBox?.GetNodeOrNull<Control>("HeaderRow");
        Control? searchRow = townVBox?.GetNodeOrNull<Control>("TownSearchRow");
        Control? filterRow = townVBox?.GetNodeOrNull<Control>("TownFilterRow");
        Control? scroll = townVBox?.GetNodeOrNull<Control>("TownScroll");
        Control? rows = scroll?.GetNodeOrNull<Control>("TownRows");
        if (filterRow is not null)
        {
            for (int i = 0; i < filterRow.GetChildCount(); i++)
            {
                if (filterRow.GetChild(i) is Control button)
                {
                    button.UpdateMinimumSize();
                }
            }
        }

        safe?.Notification((int)Container.NotificationSortChildren);
        vbox?.Notification((int)Container.NotificationSortChildren);
        infoSlot?.Notification((int)Container.NotificationSortChildren);
        panel?.Notification((int)Container.NotificationSortChildren);
        townVBox?.Notification((int)Container.NotificationSortChildren);
        header?.Notification((int)Container.NotificationSortChildren);
        searchRow?.Notification((int)Container.NotificationSortChildren);
        filterRow?.Notification((int)Container.NotificationSortChildren);
        scroll?.Notification((int)Container.NotificationSortChildren);
        rows?.Notification((int)Container.NotificationSortChildren);
        filterRow?.UpdateMinimumSize();
        townVBox?.UpdateMinimumSize();
        panel?.UpdateMinimumSize();
    }
}
