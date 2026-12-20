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
    /// 第 99 项 smoke：成长面板状态筛选（全部 / 可买 / 已完成）+ 筛选空态一键看全部。
    /// 期望值全部从现场 live.Content.Licenses / Research、live.Rules.Unlocks 与
    /// ValidateBuyLicense / ValidateBuyResearch 逐条现算，不写死条数与解锁状态；
    /// 整段零命令、不发购买/详情信号、不改金币/解锁状态。
    /// </summary>
    private bool RunGrowthFilterSmoke(out string report)
    {
        const string panelPath = "SafeMargin/VBox/InfoSlot/GrowthPanel";
        const string headerPath = panelPath + "/GrowthVBox/HeaderRow";
        const string titlePath = headerPath + "/GrowthTitle";
        const string filterRowPath = panelPath + "/GrowthVBox/GrowthFilterRow";
        const string scrollPath = panelPath + "/GrowthVBox/GrowthScroll";
        const string rowsPath = scrollPath + "/GrowthRows";
        const string licenseListPath = rowsPath + "/LicenseList";
        const string researchListPath = rowsPath + "/ResearchList";
        const string filterEmptyPath = panelPath + "/EmptyStateFilter";

        ISimulation live = _simHost.Simulation;
        IContent content = live.Content;
        IContentTable<LicenseDef> licenses = content.Licenses;
        IContentTable<ResearchDef> research = content.Research;
        int licenseTotal = licenses.Count;
        int researchTotal = research.Count;
        int total = licenseTotal + researchTotal;

        var licenseIds = new string[licenseTotal];
        var licenseHandles = new int[licenseTotal];
        var licenseDone = new bool[licenseTotal];
        var licenseCheckOk = new bool[licenseTotal];
        var licenseCheckErr = new CommandError[licenseTotal];
        var licenseCanBuy = new bool[licenseTotal];
        int doneLicenses = 0;
        int buyLicenses = 0;
        for (int i = 0; i < licenseTotal; i++)
        {
            string id = licenses[i].Id;
            licenseIds[i] = id;
            if (licenses.TryGet(id, out _, out int handle) && handle >= 0)
            {
                licenseHandles[i] = handle;
                licenseDone[i] = live.Rules.Unlocks.IsLicenseUnlocked(handle);
            }
            else
            {
                licenseHandles[i] = -1;
                licenseDone[i] = false;
            }

            CommandResult check = _simHost.ValidateBuyLicense(id);
            licenseCheckOk[i] = check.IsSuccess;
            licenseCheckErr[i] = check.Error;
            licenseCanBuy[i] = !licenseDone[i] && check.IsSuccess;
            if (licenseDone[i])
            {
                doneLicenses++;
            }

            if (licenseCanBuy[i])
            {
                buyLicenses++;
            }
        }

        var researchIds = new string[researchTotal];
        var researchHandles = new int[researchTotal];
        var researchDone = new bool[researchTotal];
        var researchCheckOk = new bool[researchTotal];
        var researchCheckErr = new CommandError[researchTotal];
        var researchCanBuy = new bool[researchTotal];
        int doneResearch = 0;
        int buyResearch = 0;
        for (int i = 0; i < researchTotal; i++)
        {
            string id = research[i].Id;
            researchIds[i] = id;
            if (research.TryGet(id, out _, out int handle) && handle >= 0)
            {
                researchHandles[i] = handle;
                researchDone[i] = live.Rules.Unlocks.IsResearchUnlocked(handle);
            }
            else
            {
                researchHandles[i] = -1;
                researchDone[i] = false;
            }

            CommandResult check = _simHost.ValidateBuyResearch(id);
            researchCheckOk[i] = check.IsSuccess;
            researchCheckErr[i] = check.Error;
            researchCanBuy[i] = !researchDone[i] && check.IsSuccess;
            if (researchDone[i])
            {
                doneResearch++;
            }

            if (researchCanBuy[i])
            {
                buyResearch++;
            }
        }

        int doneCount = doneLicenses + doneResearch;
        int buyCount = buyLicenses + buyResearch;
        string expectedTitle = "成长 · 执照 " + doneLicenses + "/" + licenseTotal
            + " · 研究 " + doneResearch + "/" + researchTotal;

        int buyLicenseEvents = 0;
        int buyResearchEvents = 0;
        Hud.BuyLicenseRequestedEventHandler onBuyLicense = _ => buyLicenseEvents++;
        Hud.BuyResearchRequestedEventHandler onBuyResearch = _ => buyResearchEvents++;
        _hud.BuyLicenseRequested += onBuyLicense;
        _hud.BuyResearchRequested += onBuyResearch;

        _hud.OpenGrowth();
        _hud.SetGrowthFilter(string.Empty);
        _hud.RefreshGrowth();
        SettleGrowthPanelLayoutForSmoke();
        Control? filterRowNode = _hud.GetNodeOrNull<Control>(filterRowPath);
        filterRowNode?.Notification((int)Container.NotificationSortChildren);
        _hud.RefreshGrowth();

        Control filterRow = _hud.GrowthFilterRowNode;
        Control? panel = _hud.GetNodeOrNull<Control>(panelPath);
        Control? header = _hud.GetNodeOrNull<Control>(headerPath);
        Control? scroll = _hud.GetNodeOrNull<Control>(scrollPath);
        Control? rows = _hud.GetNodeOrNull<Control>(rowsPath);
        Control? licenseList = _hud.GetNodeOrNull<Control>(licenseListPath);
        Control? researchList = _hud.GetNodeOrNull<Control>(researchListPath);
        Label title = _hud.GetNode<Label>(titlePath);
        GrowthPanel? growthPanel = _hud.GetNodeOrNull<GrowthPanel>(panelPath);

        Rect2 panelRect = panel?.GetGlobalRect() ?? default;
        bool InsidePanel(Rect2 inner) =>
            inner.Position.X >= panelRect.Position.X - 0.5f
            && inner.Position.Y >= panelRect.Position.Y - 0.5f
            && inner.End.X <= panelRect.End.X + 0.5f
            && inner.End.Y <= panelRect.End.Y + 0.5f;

        var baselineLicenseText = new string[licenseTotal];
        var baselineLicenseBuyEnabled = new bool[licenseTotal];
        for (int i = 0; i < licenseTotal; i++)
        {
            baselineLicenseText[i] = _hud.LicenseRowText(licenseIds[i]);
            baselineLicenseBuyEnabled[i] = _hud.LicenseBuyEnabled(licenseIds[i]);
        }

        var baselineResearchText = new string[researchTotal];
        var baselineResearchBuyEnabled = new bool[researchTotal];
        for (int i = 0; i < researchTotal; i++)
        {
            baselineResearchText[i] = _hud.ResearchRowText(researchIds[i]);
            baselineResearchBuyEnabled[i] = _hud.ResearchBuyEnabled(researchIds[i]);
        }

        long baselineGold = GoldOf(live);
        string baselineGuidance = growthPanel?.GuidanceText ?? string.Empty;
        bool baselineGuidanceVisible = growthPanel is not null && growthPanel.GuidanceVisible;

        bool NoCommandUnchanged()
        {
            if (buyLicenseEvents != 0
                || buyResearchEvents != 0
                || GoldOf(live) != baselineGold
                || growthPanel is null
                || growthPanel.GuidanceText != baselineGuidance
                || growthPanel.GuidanceVisible != baselineGuidanceVisible)
            {
                return false;
            }

            for (int i = 0; i < licenseTotal; i++)
            {
                bool doneNow = licenseHandles[i] >= 0
                    && live.Rules.Unlocks.IsLicenseUnlocked(licenseHandles[i]);
                CommandResult checkNow = _simHost.ValidateBuyLicense(licenseIds[i]);
                if (doneNow != licenseDone[i]
                    || checkNow.IsSuccess != licenseCheckOk[i]
                    || checkNow.Error != licenseCheckErr[i])
                {
                    return false;
                }
            }

            for (int i = 0; i < researchTotal; i++)
            {
                bool doneNow = researchHandles[i] >= 0
                    && live.Rules.Unlocks.IsResearchUnlocked(researchHandles[i]);
                CommandResult checkNow = _simHost.ValidateBuyResearch(researchIds[i]);
                if (doneNow != researchDone[i]
                    || checkNow.IsSuccess != researchCheckOk[i]
                    || checkNow.Error != researchCheckErr[i])
                {
                    return false;
                }
            }

            return true;
        }

        bool noCommandOk = NoCommandUnchanged();

        // field：三个筛选按钮挂在 GrowthFilterRow 下、位于 HeaderRow 与 GrowthScroll 之间；
        // 默认「全部」按下；尺寸 88/120/144 × 56 且都在面板矩形内。
        string[] expectedLabels = { "全部", "可买", "已完成" };
        float[] expectedWidths = { 88f, 120f, 144f };
        bool defaultPressedOk = _hud.GrowthFilterPressedAt(0)
            && !_hud.GrowthFilterPressedAt(1)
            && !_hud.GrowthFilterPressedAt(2);
        bool fieldOk = _hud.GrowthFilterTabs == 3
            && filterRow is HBoxContainer
            && filterRow == filterRowNode
            && filterRow.GetParent() == panel?.GetNodeOrNull<Control>("GrowthVBox")
            && header is not null
            && scroll is not null
            && header.GetIndex() < filterRow.GetIndex()
            && filterRow.GetIndex() < scroll.GetIndex()
            && _hud.GrowthFilter == string.Empty
            && defaultPressedOk
            && _hud.GrowthVisibleRowCount == total
            && _hud.LicenseRowCount == licenseTotal
            && _hud.ResearchRowCount == researchTotal
            && _hud.LicenseRowCount == licenses.Count
            && _hud.ResearchRowCount == research.Count
            && !_hud.GrowthFilterEmpty
            && !_hud.GrowthFilterEmptyVisible;
        for (int i = 0; i < 3; i++)
        {
            Button button = _hud.GrowthFilterButton(i);
            fieldOk &= button is TouchTarget
                && _hud.GrowthFilterTextAt(i) == expectedLabels[i]
                && button.Text == expectedLabels[i]
                && button.GetParent() == filterRow
                && button.Size.X >= expectedWidths[i] - 0.5f
                && button.Size.Y >= 56f - 0.5f
                && InsidePanel(button.GetGlobalRect());
        }

        // tabs：走 Pressed 真实信号切档；零条档位断言显示筛选空态（内容空时沿用内容空态优先）。
        bool TabsCheck(int index, string key, int expectedCount)
        {
            _hud.PressGrowthFilter(index);
            bool pressedOk = _hud.GrowthFilterPressedAt(index);
            for (int other = 0; other < 3; other++)
            {
                if (other != index)
                {
                    pressedOk &= !_hud.GrowthFilterPressedAt(other);
                }
            }

            bool countOk;
            if (total > 0 && expectedCount == 0)
            {
                countOk = _hud.GrowthVisibleRowCount == 0
                    && _hud.GrowthFilterEmpty
                    && _hud.GrowthFilterEmptyVisible;
            }
            else
            {
                countOk = _hud.GrowthVisibleRowCount == expectedCount
                    && !_hud.GrowthFilterEmptyVisible;
            }

            return _hud.GrowthFilter == key && pressedOk && countOk;
        }

        bool tabsOk = TabsCheck(1, "buy", buyCount)
            && TabsCheck(2, "done", doneCount);
        _hud.PressGrowthFilter(0);
        tabsOk &= _hud.GrowthFilter == string.Empty
            && _hud.GrowthFilterPressedAt(0)
            && !_hud.GrowthFilterPressedAt(1)
            && !_hud.GrowthFilterPressedAt(2)
            && _hud.GrowthVisibleRowCount == total
            && !_hud.GrowthFilterEmptyVisible;

        // filter：逐条核对行显隐（只读 Rules.Unlocks 与 Validate）；每行可用性与文案隐藏行照算。
        bool rowsMatchBaselineOk = true;
        bool FilterCheck(string key, bool doneFilter)
        {
            _hud.SetGrowthFilter(key);
            int expectedLicenseVisible = 0;
            int expectedResearchVisible = 0;
            bool ok = _hud.GrowthFilter == key;
            for (int i = 0; i < licenseTotal; i++)
            {
                bool expected = doneFilter ? licenseDone[i] : licenseCanBuy[i];
                if (expected)
                {
                    expectedLicenseVisible++;
                }

                ok &= _hud.LicenseRowVisible(licenseIds[i]) == expected;
                rowsMatchBaselineOk &= _hud.LicenseBuyEnabled(licenseIds[i])
                        == baselineLicenseBuyEnabled[i]
                    && _hud.LicenseRowText(licenseIds[i]) == baselineLicenseText[i];
            }

            for (int i = 0; i < researchTotal; i++)
            {
                bool expected = doneFilter ? researchDone[i] : researchCanBuy[i];
                if (expected)
                {
                    expectedResearchVisible++;
                }

                ok &= _hud.ResearchRowVisible(researchIds[i]) == expected;
                rowsMatchBaselineOk &= _hud.ResearchBuyEnabled(researchIds[i])
                        == baselineResearchBuyEnabled[i]
                    && _hud.ResearchRowText(researchIds[i]) == baselineResearchText[i];
            }

            ok &= _hud.VisibleLicenseRowCount == expectedLicenseVisible
                && _hud.VisibleResearchRowCount == expectedResearchVisible
                && _hud.GrowthVisibleRowCount == expectedLicenseVisible + expectedResearchVisible
                && _hud.LicenseRowCount == licenseTotal
                && _hud.ResearchRowCount == researchTotal;
            return ok;
        }

        bool filterOk = FilterCheck("buy", false)
            && FilterCheck("done", true)
            && rowsMatchBaselineOk;
        _hud.SetGrowthFilter("invalid");
        filterOk &= _hud.GrowthFilter == string.Empty
            && _hud.GrowthVisibleRowCount == total
            && _hud.LicenseRowCount == licenseTotal
            && _hud.ResearchRowCount == researchTotal;
        _hud.SetGrowthFilter("  ");
        filterOk &= _hud.GrowthFilter == string.Empty
            && _hud.GrowthVisibleRowCount == total;

        // sections：筛选下某段可见行 0 条隐藏该段标题，>0 显示；「全部」下两段标题都可见。
        bool SectionsMatch(string key)
        {
            _hud.SetGrowthFilter(key);
            bool ok = true;
            if (licenseTotal == 0)
            {
                ok &= _hud.LicenseTitleVisible;
            }
            else
            {
                ok &= _hud.LicenseTitleVisible == (_hud.VisibleLicenseRowCount > 0);
            }

            if (researchTotal == 0)
            {
                ok &= _hud.ResearchTitleVisible;
            }
            else
            {
                ok &= _hud.ResearchTitleVisible == (_hud.VisibleResearchRowCount > 0);
            }

            return ok;
        }

        bool sectionsOk = SectionsMatch("buy") && SectionsMatch("done");
        _hud.SetGrowthFilter(string.Empty);
        sectionsOk &= _hud.LicenseTitleVisible && _hud.ResearchTitleVisible;

        // empty：找现场 0 行档（done 优先，再 buy）；有空态档时严格断言，无则跳过只断标记。
        int zeroTabIndex = -1;
        string zeroTabKey = string.Empty;
        if (total > 0 && doneCount == 0)
        {
            zeroTabIndex = 2;
            zeroTabKey = "done";
        }
        else if (total > 0 && buyCount == 0)
        {
            zeroTabIndex = 1;
            zeroTabKey = "buy";
        }

        Control? filterEmptyNode = _hud.GetNodeOrNull<Control>(filterEmptyPath);
        bool emptyOk;
        if (zeroTabIndex >= 0)
        {
            emptyOk = filterEmptyNode is EmptyState
                && panel is not null
                && filterEmptyNode.GetParent() == panel
                && rows is not null
                && rows.GetNodeOrNull("EmptyStateFilter") is null
                && licenseList is not null
                && licenseList.GetNodeOrNull("EmptyStateFilter") is null
                && researchList is not null
                && researchList.GetNodeOrNull("EmptyStateFilter") is null
                && _hud.GrowthFilterEmptyText == "这一类还没有条目"
                && _hud.GrowthFilterEmptyActionText == "看全部"
                && _hud.GrowthFilterEmptyActionNode is not null;
            _hud.SetGrowthFilter(zeroTabKey);
            emptyOk &= filterEmptyNode is not null
                && filterEmptyNode.Visible
                && filterEmptyNode.IsVisibleInTree()
                && _hud.GrowthFilterEmpty
                && _hud.GrowthFilterEmptyVisible
                && _hud.GrowthVisibleRowCount == 0;
            _hud.SetGrowthFilter(string.Empty);
            emptyOk &= filterEmptyNode is not null
                && !filterEmptyNode.Visible
                && !_hud.GrowthFilterEmpty
                && !_hud.GrowthFilterEmptyVisible
                && _hud.GrowthVisibleRowCount == total;
        }
        else
        {
            emptyOk = !_hud.GrowthFilterEmpty;
        }

        // action：有筛选空态时走「看全部」真实 Pressed 链路复位回「全部」。
        bool actionOk = true;
        if (zeroTabIndex >= 0)
        {
            _hud.SetGrowthFilter(zeroTabKey);
            _hud.PressGrowthFilterEmptyAction();
            actionOk = _hud.GrowthFilter == string.Empty
                && _hud.GrowthFilterPressedAt(0)
                && !_hud.GrowthFilterPressedAt(1)
                && !_hud.GrowthFilterPressedAt(2)
                && _hud.GrowthVisibleRowCount == _hud.LicenseRowCount + _hud.ResearchRowCount
                && _hud.GrowthVisibleRowCount == total
                && !_hud.GrowthFilterEmpty
                && !_hud.GrowthFilterEmptyVisible;
        }

        // counts：标题计数全表口径，不随筛选变化；两段行数恒为内容表条数。
        bool countsOk = title.Text == expectedTitle;
        string[] allKeys = { string.Empty, "buy", "done" };
        for (int i = 0; i < allKeys.Length; i++)
        {
            _hud.SetGrowthFilter(allKeys[i]);
            countsOk &= title.Text == expectedTitle
                && _hud.LicenseRowCount == licenses.Count
                && _hud.ResearchRowCount == research.Count;
        }

        noCommandOk &= NoCommandUnchanged();

        // restore：复位筛选并收面板。
        _hud.SetGrowthFilter(string.Empty);
        _hud.RefreshGrowth();
        bool restoreOk = _hud.GrowthFilter == string.Empty
            && _hud.GrowthFilterPressedAt(0)
            && !_hud.GrowthFilterPressedAt(1)
            && !_hud.GrowthFilterPressedAt(2)
            && _hud.GrowthVisibleRowCount == total
            && _hud.LicenseRowCount == licenseTotal
            && _hud.ResearchRowCount == researchTotal
            && !_hud.GrowthFilterEmpty
            && !_hud.GrowthFilterEmptyVisible
            && _hud.LicenseTitleVisible
            && _hud.ResearchTitleVisible
            && title.Text == expectedTitle;
        _hud.CloseGrowth();
        restoreOk &= !_hud.GrowthPanelOpen;
        noCommandOk &= NoCommandUnchanged();

        _hud.BuyLicenseRequested -= onBuyLicense;
        _hud.BuyResearchRequested -= onBuyResearch;

        bool ok = fieldOk
            && tabsOk
            && filterOk
            && sectionsOk
            && emptyOk
            && actionOk
            && countsOk
            && noCommandOk
            && restoreOk;
        report = "growthFilter: field=" + fieldOk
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
            report += "growthFilterNote: emptyTab=none skipped empty/action\n";
        }

        return ok;
    }

    /// <summary>
    /// 无帧 smoke 环境下强制完成一次成长面板容器布局（仅测试夹具，不改生产几何/落点口径）。
    /// </summary>
    private void SettleGrowthPanelLayoutForSmoke()
    {
        Control safe = _hud.GetNode<Control>("SafeMargin");
        Control vbox = _hud.GetNode<Control>("SafeMargin/VBox");
        Control infoSlot = vbox.GetNode<Control>("InfoSlot");
        Control panel = infoSlot.GetNode<Control>("GrowthPanel");
        Control growthVBox = panel.GetNode<Control>("GrowthVBox");
        Control header = growthVBox.GetNode<Control>("HeaderRow");
        Control filterRow = growthVBox.GetNode<Control>("GrowthFilterRow");
        Control scroll = growthVBox.GetNode<Control>("GrowthScroll");
        Control rows = scroll.GetNode<Control>("GrowthRows");
        for (int i = 0; i < filterRow.GetChildCount(); i++)
        {
            if (filterRow.GetChild(i) is Control button)
            {
                button.UpdateMinimumSize();
            }
        }

        safe.Notification((int)Container.NotificationSortChildren);
        vbox.Notification((int)Container.NotificationSortChildren);
        infoSlot.Notification((int)Container.NotificationSortChildren);
        panel.Notification((int)Container.NotificationSortChildren);
        growthVBox.Notification((int)Container.NotificationSortChildren);
        header.Notification((int)Container.NotificationSortChildren);
        filterRow.Notification((int)Container.NotificationSortChildren);
        scroll.Notification((int)Container.NotificationSortChildren);
        rows.UpdateMinimumSize();
        filterRow.UpdateMinimumSize();
        header.UpdateMinimumSize();
        scroll.UpdateMinimumSize();
        growthVBox.UpdateMinimumSize();
        panel.UpdateMinimumSize();
    }
}
