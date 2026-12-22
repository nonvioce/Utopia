using System;
using System.Collections.Generic;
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
    /// 第 117 项 smoke：成长面板排序切换（默认 / 名称 / 费用↑ / 费用↓）。
    /// 期望顺序全部从现场 live.Content.Licenses / Research 的 Id / Name / Cost 与
    /// 原序号（执照 = 内容表句柄序，研究 = 前置深度 + 句柄树序）逐条现算，不写死条数、
    /// 名称、费用或顺序；排序只改 _licenseList / _researchList 子节点顺序，与第 100 项
    /// 名称搜索 / 第 99 项状态筛选叠加；整段零命令、不触发购买 / 详情 / 关闭 / 下一步信号，
    /// 不改金币 / 解锁状态 / 行文案 / 可用性 / 标题 / 金币标签。
    /// </summary>
    private bool RunGrowthSortSmoke(out string report)
    {
        const string panelPath = "SafeMargin/VBox/InfoSlot/GrowthPanel";
        const string vboxPath = panelPath + "/GrowthVBox";
        const string headerPath = vboxPath + "/HeaderRow";
        const string titlePath = headerPath + "/GrowthTitle";
        const string goldPath = headerPath + "/GrowthGoldLabel";
        const string filterRowPath = vboxPath + "/GrowthFilterRow";

        ISimulation live = _simHost.Simulation;
        IContent content = live.Content;
        IContentTable<LicenseDef> licenses = content.Licenses;
        IContentTable<ResearchDef> research = content.Research;
        int licenseTotal = licenses.Count;
        int researchTotal = research.Count;
        int total = licenseTotal + researchTotal;

        static string Normalize(string? text) =>
            (text ?? string.Empty).Trim().ToLowerInvariant();

        static bool NameMatches(string? name, string normalizedQuery) =>
            normalizedQuery.Length == 0
            || (name ?? string.Empty).ToLowerInvariant()
                .Contains(normalizedQuery, StringComparison.Ordinal);

        var licenseIds = new string[licenseTotal];
        var licenseNames = new string[licenseTotal];
        var licenseCosts = new long[licenseTotal];
        var licenseHandles = new int[licenseTotal];
        var licenseValid = new bool[licenseTotal];
        var licenseDone = new bool[licenseTotal];
        var licenseCanBuy = new bool[licenseTotal];
        var licenseCheckOk = new bool[licenseTotal];
        var licenseCheckErr = new CommandError[licenseTotal];
        for (int i = 0; i < licenseTotal; i++)
        {
            string id = licenses[i].Id;
            licenseIds[i] = id;
            licenseNames[i] = string.Empty;
            licenseCosts[i] = 0;
            licenseHandles[i] = -1;
            if (licenses.TryGet(id, out LicenseDef? definition, out int handle)
                && handle >= 0
                && definition is not null)
            {
                licenseValid[i] = true;
                licenseHandles[i] = handle;
                licenseNames[i] = definition.Name ?? string.Empty;
                licenseCosts[i] = definition.Cost;
                licenseDone[i] = live.Rules.Unlocks.IsLicenseUnlocked(handle);
            }

            CommandResult check = _simHost.ValidateBuyLicense(id);
            licenseCheckOk[i] = check.IsSuccess;
            licenseCheckErr[i] = check.Error;
            licenseCanBuy[i] = !licenseDone[i] && check.IsSuccess;
        }

        int ResearchDepthOf(int handle, int guard)
        {
            if (guard > research.Count)
            {
                return 0;
            }

            string requires = research[handle].Requires;
            if (string.IsNullOrEmpty(requires)
                || !research.TryGet(requires, out _, out int parent))
            {
                return 0;
            }

            return ResearchDepthOf(parent, guard + 1) + 1;
        }

        var researchDepths = new Dictionary<int, int>();
        var researchOrder = new List<int>(researchTotal);
        for (int h = 0; h < researchTotal; h++)
        {
            researchDepths[h] = ResearchDepthOf(h, 0);
            researchOrder.Add(h);
        }

        researchOrder.Sort((a, b) =>
        {
            int depth = researchDepths[a].CompareTo(researchDepths[b]);
            return depth != 0 ? depth : a.CompareTo(b);
        });

        var researchIds = new string[researchTotal];
        var researchNames = new string[researchTotal];
        var researchCosts = new long[researchTotal];
        var researchHandles = new int[researchTotal];
        var researchValid = new bool[researchTotal];
        var researchDone = new bool[researchTotal];
        var researchCanBuy = new bool[researchTotal];
        var researchCheckOk = new bool[researchTotal];
        var researchCheckErr = new CommandError[researchTotal];
        for (int i = 0; i < researchTotal; i++)
        {
            string id = research[researchOrder[i]].Id;
            researchIds[i] = id;
            researchNames[i] = string.Empty;
            researchCosts[i] = 0;
            researchHandles[i] = -1;
            if (research.TryGet(id, out ResearchDef? definition, out int handle)
                && handle >= 0
                && definition is not null)
            {
                researchValid[i] = true;
                researchHandles[i] = handle;
                researchNames[i] = definition.Name ?? string.Empty;
                researchCosts[i] = definition.Cost;
                researchDone[i] = live.Rules.Unlocks.IsResearchUnlocked(handle);
            }

            CommandResult check = _simHost.ValidateBuyResearch(id);
            researchCheckOk[i] = check.IsSuccess;
            researchCheckErr[i] = check.Error;
            researchCanBuy[i] = !researchDone[i] && check.IsSuccess;
        }

        int[] BuildOrder(int count, Comparison<int> compare)
        {
            var list = new List<int>(count);
            for (int i = 0; i < count; i++)
            {
                list.Add(i);
            }

            list.Sort(compare);
            return list.ToArray();
        }

        int[] OrderFor(string[] names, long[] costs, string sort)
        {
            int count = names.Length;
            if (sort == "name")
            {
                return BuildOrder(count, (a, b) =>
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
                return BuildOrder(count, (a, b) =>
                {
                    int primary = costs[a].CompareTo(costs[b]);
                    return primary != 0 ? primary : a.CompareTo(b);
                });
            }

            if (sort == "costDesc")
            {
                return BuildOrder(count, (a, b) =>
                {
                    int primary = costs[b].CompareTo(costs[a]);
                    return primary != 0 ? primary : a.CompareTo(b);
                });
            }

            return BuildOrder(count, (a, b) => a.CompareTo(b));
        }

        int[] defaultLicenseOrder = OrderFor(licenseNames, licenseCosts, string.Empty);
        int[] nameLicenseOrder = OrderFor(licenseNames, licenseCosts, "name");
        int[] costAscLicenseOrder = OrderFor(licenseNames, licenseCosts, "costAsc");
        int[] costDescLicenseOrder = OrderFor(licenseNames, licenseCosts, "costDesc");
        int[] defaultResearchOrder = OrderFor(researchNames, researchCosts, string.Empty);
        int[] nameResearchOrder = OrderFor(researchNames, researchCosts, "name");
        int[] costAscResearchOrder = OrderFor(researchNames, researchCosts, "costAsc");
        int[] costDescResearchOrder = OrderFor(researchNames, researchCosts, "costDesc");

        bool LicenseNameHit(int i, string normalizedQuery) =>
            licenseValid[i] && NameMatches(licenseNames[i], normalizedQuery);

        bool ResearchNameHit(int i, string normalizedQuery) =>
            researchValid[i] && NameMatches(researchNames[i], normalizedQuery);

        int NameMatchCount(string normalizedQuery)
        {
            if (normalizedQuery.Length == 0)
            {
                return total;
            }

            int count = 0;
            for (int i = 0; i < licenseTotal; i++)
            {
                if (LicenseNameHit(i, normalizedQuery))
                {
                    count++;
                }
            }

            for (int i = 0; i < researchTotal; i++)
            {
                if (ResearchNameHit(i, normalizedQuery))
                {
                    count++;
                }
            }

            return count;
        }

        bool LicenseFilterOk(int i, string key) =>
            key.Length == 0
            || (key == "done" && licenseDone[i])
            || (key == "buy" && licenseCanBuy[i]);

        bool ResearchFilterOk(int i, string key) =>
            key.Length == 0
            || (key == "done" && researchDone[i])
            || (key == "buy" && researchCanBuy[i]);

        int hudBuyLicenseEvents = 0;
        int hudBuyResearchEvents = 0;
        int panelBuyLicenseEvents = 0;
        int panelBuyResearchEvents = 0;
        int panelLicenseDetailEvents = 0;
        int panelResearchDetailEvents = 0;
        int panelCloseEvents = 0;
        int panelNextStepEvents = 0;
        int simLicensePurchasedEvents = 0;
        int simResearchPurchasedEvents = 0;
        Hud.BuyLicenseRequestedEventHandler onHudBuyLicense = _ => hudBuyLicenseEvents++;
        Hud.BuyResearchRequestedEventHandler onHudBuyResearch = _ => hudBuyResearchEvents++;
        GrowthPanel? growthPanelNode = _hud.GetNodeOrNull<GrowthPanel>(panelPath);
        GrowthPanel.BuyLicenseRequestedEventHandler onPanelBuyLicense =
            _ => panelBuyLicenseEvents++;
        GrowthPanel.BuyResearchRequestedEventHandler onPanelBuyResearch =
            _ => panelBuyResearchEvents++;
        GrowthPanel.LicenseDetailRequestedEventHandler onPanelLicenseDetail =
            _ => panelLicenseDetailEvents++;
        GrowthPanel.ResearchDetailRequestedEventHandler onPanelResearchDetail =
            _ => panelResearchDetailEvents++;
        GrowthPanel.CloseRequestedEventHandler onPanelClose = () => panelCloseEvents++;
        GrowthPanel.NextStepRequestedEventHandler onPanelNextStep =
            _ => panelNextStepEvents++;
        void OnLicensePurchased(int licenseHandle) => simLicensePurchasedEvents++;
        void OnResearchPurchased(int researchHandle) => simResearchPurchasedEvents++;
        _hud.BuyLicenseRequested += onHudBuyLicense;
        _hud.BuyResearchRequested += onHudBuyResearch;
        if (growthPanelNode is not null)
        {
            growthPanelNode.BuyLicenseRequested += onPanelBuyLicense;
            growthPanelNode.BuyResearchRequested += onPanelBuyResearch;
            growthPanelNode.LicenseDetailRequested += onPanelLicenseDetail;
            growthPanelNode.ResearchDetailRequested += onPanelResearchDetail;
            growthPanelNode.CloseRequested += onPanelClose;
            growthPanelNode.NextStepRequested += onPanelNextStep;
        }

        _simHost.LicensePurchased += OnLicensePurchased;
        _simHost.ResearchPurchased += OnResearchPurchased;

        _hud.OpenGrowth();
        _hud.ClearGrowthSearch();
        _hud.SetGrowthFilter(string.Empty);
        _hud.SetGrowthSort(string.Empty);
        _hud.RefreshGrowth();
        SettleGrowthPanelLayoutForSmoke();
        Control? filterRowNode = _hud.GetNodeOrNull<Control>(filterRowPath);
        filterRowNode?.Notification((int)Container.NotificationSortChildren);
        _hud.RefreshGrowth();

        Label? title = _hud.GetNodeOrNull<Label>(titlePath);
        Label? goldLabel = _hud.GetNodeOrNull<Label>(goldPath);

        long baselineGold = GoldOf(live);
        string baselineTitle = title?.Text ?? string.Empty;
        string baselineGoldLabel = goldLabel?.Text ?? string.Empty;
        string baselineGuidance = growthPanelNode?.GuidanceText ?? string.Empty;
        bool baselineGuidanceVisible =
            growthPanelNode is not null && growthPanelNode.GuidanceVisible;
        int baselineLicenseCount = content.Licenses.Count;
        int baselineResearchCount = content.Research.Count;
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

        bool RowsUnchangedBaseline()
        {
            for (int i = 0; i < licenseTotal; i++)
            {
                if (_hud.LicenseRowText(licenseIds[i]) != baselineLicenseText[i]
                    || _hud.LicenseBuyEnabled(licenseIds[i]) != baselineLicenseBuyEnabled[i])
                {
                    return false;
                }
            }

            for (int i = 0; i < researchTotal; i++)
            {
                if (_hud.ResearchRowText(researchIds[i]) != baselineResearchText[i]
                    || _hud.ResearchBuyEnabled(researchIds[i]) != baselineResearchBuyEnabled[i])
                {
                    return false;
                }
            }

            return true;
        }

        bool NoCommandUnchanged()
        {
            if (hudBuyLicenseEvents != 0
                || hudBuyResearchEvents != 0
                || panelBuyLicenseEvents != 0
                || panelBuyResearchEvents != 0
                || panelLicenseDetailEvents != 0
                || panelResearchDetailEvents != 0
                || panelCloseEvents != 0
                || panelNextStepEvents != 0
                || simLicensePurchasedEvents != 0
                || simResearchPurchasedEvents != 0
                || GoldOf(live) != baselineGold
                || content.Licenses.Count != baselineLicenseCount
                || content.Research.Count != baselineResearchCount
                || (title?.Text ?? string.Empty) != baselineTitle
                || (goldLabel?.Text ?? string.Empty) != baselineGoldLabel
                || growthPanelNode is null
                || growthPanelNode.GuidanceText != baselineGuidance
                || growthPanelNode.GuidanceVisible != baselineGuidanceVisible
                || !RowsUnchangedBaseline())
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

        bool LicenseOrderOk(int[] expected)
        {
            if (licenseTotal == 0)
            {
                return true;
            }

            if (_hud.LicenseRowCount != licenseTotal)
            {
                return false;
            }

            for (int pos = 0; pos < licenseTotal; pos++)
            {
                if (_hud.GrowthLicenseIdAt(pos) != licenseIds[expected[pos]])
                {
                    return false;
                }
            }

            return _hud.GrowthLicenseIdAt(licenseTotal) == string.Empty
                && _hud.GrowthLicenseIdAt(-1) == string.Empty
                && _hud.GrowthLicenseIdAt(licenseTotal + 5) == string.Empty;
        }

        bool ResearchOrderOk(int[] expected)
        {
            if (researchTotal == 0)
            {
                return true;
            }

            if (_hud.ResearchRowCount != researchTotal)
            {
                return false;
            }

            for (int pos = 0; pos < researchTotal; pos++)
            {
                if (_hud.GrowthResearchIdAt(pos) != researchIds[expected[pos]])
                {
                    return false;
                }
            }

            return _hud.GrowthResearchIdAt(researchTotal) == string.Empty
                && _hud.GrowthResearchIdAt(-1) == string.Empty
                && _hud.GrowthResearchIdAt(researchTotal + 5) == string.Empty;
        }

        bool LabelIs(string expected) =>
            _hud.GrowthSortLabel == expected
            && _hud.GrowthSortButtonNode is not null
            && _hud.GrowthSortButtonNode.Text == expected;

        bool noCommandOk = NoCommandUnchanged();

        // field：排序按钮运行期挂在 GrowthFilterRow 行尾（3 个状态 tab 之后），170×56
        // TouchTarget、默认文案「排序：默认」、非 ToggleMode / 无 ButtonGroup；搜索行仍 2 子节点；
        // 默认行序 = 执照内容表原序 / 研究树序。
        Button sortButton = _hud.GrowthSortButtonNode;
        Rect2 sortRect = sortButton is not null ? sortButton.GetGlobalRect() : default;
        bool filterRowOrderOk = _hud.GrowthFilterRowNode.GetChildCount() == 3 + 1
            && _hud.GrowthFilterRowNode.GetChild(3) == sortButton;
        for (int i = 0; i < 3; i++)
        {
            filterRowOrderOk &= _hud.GrowthFilterRowNode.GetChild(i) == _hud.GrowthFilterButton(i);
        }

        bool fieldOk = _hud.GrowthSort == string.Empty
            && LabelIs("排序：默认")
            && sortButton is TouchTarget sortTarget
            && sortButton == _hud.GrowthSortButtonNode
            && sortButton.Name == "GrowthSortButton"
            && sortButton.GetParent() == _hud.GrowthFilterRowNode
            && sortButton.Visible
            && sortButton.IsVisibleInTree()
            && sortButton.Text == "排序：默认"
            && !sortTarget.ToggleMode
            && sortButton.ButtonGroup is null
            && sortButton.Size.X >= 170f - 0.5f
            && sortButton.Size.Y >= 56f - 0.5f
            && sortRect.Size.X > 0f
            && sortRect.Size.Y > 0f
            && filterRowOrderOk
            && _hud.GrowthFilterTabs == 3
            && _hud.GrowthFilter == string.Empty
            && _hud.GrowthFilterPressedAt(0)
            && !_hud.GrowthFilterPressedAt(1)
            && !_hud.GrowthFilterPressedAt(2)
            && _hud.GrowthSearchRowNode.GetChildCount() == 2
            && LicenseOrderOk(defaultLicenseOrder)
            && ResearchOrderOk(defaultResearchOrder)
            && _hud.GrowthVisibleRowCount == total
            && !_hud.GrowthSearchEmpty
            && !_hud.GrowthSearchEmptyVisible
            && !_hud.GrowthFilterEmpty
            && !_hud.GrowthFilterEmptyVisible
            && (licenseTotal == 0 || _hud.LicenseTitleVisible)
            && (researchTotal == 0 || _hud.ResearchTitleVisible)
            && RowsUnchangedBaseline();

        // label：四档文案 + 归一（大小写 / 空白 / 非法值 / null 一律回到默认）。
        bool labelOk = true;
        _hud.SetGrowthSort("name");
        labelOk &= _hud.GrowthSort == "name" && LabelIs("排序：名称");
        _hud.SetGrowthSort("costAsc");
        labelOk &= _hud.GrowthSort == "costAsc" && LabelIs("排序：费用↑");
        _hud.SetGrowthSort("costDesc");
        labelOk &= _hud.GrowthSort == "costDesc" && LabelIs("排序：费用↓");
        _hud.SetGrowthSort(string.Empty);
        labelOk &= _hud.GrowthSort == string.Empty && LabelIs("排序：默认");
        _hud.SetGrowthSort("NAME");
        labelOk &= _hud.GrowthSort == "name" && LabelIs("排序：名称");
        _hud.SetGrowthSort(" CostAsc ");
        labelOk &= _hud.GrowthSort == "costAsc" && LabelIs("排序：费用↑");
        _hud.SetGrowthSort("COSTDESC");
        labelOk &= _hud.GrowthSort == "costDesc" && LabelIs("排序：费用↓");
        _hud.SetGrowthSort("cost");
        labelOk &= _hud.GrowthSort == string.Empty && LabelIs("排序：默认");
        _hud.SetGrowthSort("done");
        labelOk &= _hud.GrowthSort == string.Empty && LabelIs("排序：默认");
        _hud.SetGrowthSort("buy");
        labelOk &= _hud.GrowthSort == string.Empty && LabelIs("排序：默认");
        _hud.SetGrowthSort("  ");
        labelOk &= _hud.GrowthSort == string.Empty && LabelIs("排序：默认");
        _hud.SetGrowthSort(null);
        labelOk &= _hud.GrowthSort == string.Empty && LabelIs("排序：默认");

        // cycle：真实 Pressed 信号链走一圈，再用 CycleGrowthSort 转发走一圈；
        // 每步断言档位 / 文案 / 两段视觉顺序。
        bool cycleOk = true;
        _hud.SetGrowthSort(string.Empty);
        cycleOk &= _hud.GrowthSort == string.Empty;
        _hud.GrowthSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.GrowthSort == "name" && LabelIs("排序：名称")
            && LicenseOrderOk(nameLicenseOrder) && ResearchOrderOk(nameResearchOrder);
        _hud.GrowthSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.GrowthSort == "costAsc" && LabelIs("排序：费用↑")
            && LicenseOrderOk(costAscLicenseOrder)
            && ResearchOrderOk(costAscResearchOrder);
        _hud.GrowthSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.GrowthSort == "costDesc" && LabelIs("排序：费用↓")
            && LicenseOrderOk(costDescLicenseOrder)
            && ResearchOrderOk(costDescResearchOrder);
        _hud.GrowthSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        cycleOk &= _hud.GrowthSort == string.Empty && LabelIs("排序：默认")
            && LicenseOrderOk(defaultLicenseOrder)
            && ResearchOrderOk(defaultResearchOrder);
        _hud.CycleGrowthSort();
        cycleOk &= _hud.GrowthSort == "name" && LabelIs("排序：名称")
            && LicenseOrderOk(nameLicenseOrder) && ResearchOrderOk(nameResearchOrder);
        _hud.CycleGrowthSort();
        cycleOk &= _hud.GrowthSort == "costAsc" && LabelIs("排序：费用↑")
            && LicenseOrderOk(costAscLicenseOrder)
            && ResearchOrderOk(costAscResearchOrder);
        _hud.CycleGrowthSort();
        cycleOk &= _hud.GrowthSort == "costDesc" && LabelIs("排序：费用↓")
            && LicenseOrderOk(costDescLicenseOrder)
            && ResearchOrderOk(costDescResearchOrder);
        _hud.CycleGrowthSort();
        cycleOk &= _hud.GrowthSort == string.Empty && LabelIs("排序：默认")
            && LicenseOrderOk(defaultLicenseOrder)
            && ResearchOrderOk(defaultResearchOrder);

        // order：四档逐档断言两段视觉顺序、幂等重复、RefreshGrowth 后再收口；
        // 全程行数 / 可见数 / 逐条文案与可用性不变。
        bool orderOk = true;
        string[] sortKeys = { string.Empty, "name", "costAsc", "costDesc" };
        string[] sortLabels = { "排序：默认", "排序：名称", "排序：费用↑", "排序：费用↓" };
        int[][] licenseSortOrders =
        {
            defaultLicenseOrder, nameLicenseOrder, costAscLicenseOrder, costDescLicenseOrder,
        };
        int[][] researchSortOrders =
        {
            defaultResearchOrder, nameResearchOrder, costAscResearchOrder,
            costDescResearchOrder,
        };
        for (int k = 0; k < sortKeys.Length; k++)
        {
            _hud.SetGrowthSort(sortKeys[k]);
            orderOk &= _hud.GrowthSort == sortKeys[k]
                && LabelIs(sortLabels[k])
                && LicenseOrderOk(licenseSortOrders[k])
                && ResearchOrderOk(researchSortOrders[k])
                && _hud.LicenseRowCount == licenseTotal
                && _hud.ResearchRowCount == researchTotal
                && _hud.GrowthVisibleRowCount == total
                && !_hud.GrowthSearchEmptyVisible
                && !_hud.GrowthFilterEmptyVisible
                && (licenseTotal == 0 || _hud.LicenseTitleVisible)
                && (researchTotal == 0 || _hud.ResearchTitleVisible)
                && RowsUnchangedBaseline()
                && (title?.Text ?? string.Empty) == baselineTitle
                && (goldLabel?.Text ?? string.Empty) == baselineGoldLabel;

            _hud.SetGrowthSort(sortKeys[k]);
            orderOk &= _hud.GrowthSort == sortKeys[k]
                && LicenseOrderOk(licenseSortOrders[k])
                && ResearchOrderOk(researchSortOrders[k]);
            _hud.RefreshGrowth();
            orderOk &= _hud.GrowthSort == sortKeys[k]
                && LicenseOrderOk(licenseSortOrders[k])
                && ResearchOrderOk(researchSortOrders[k]);
        }

        // compose：排序与名称搜索 / 状态筛选叠加；两段可见行相对顺序必须等于对应 order
        // 过滤后的序列。
        string query = string.Empty;
        for (int i = 0; i < licenseTotal && query.Length == 0; i++)
        {
            string norm = licenseNames[i].Trim().ToLowerInvariant();
            for (int len = 1; len <= norm.Length && query.Length == 0; len++)
            {
                string candidate = norm.Substring(0, len);
                int hits = NameMatchCount(candidate);
                if (hits > 0 && hits < total)
                {
                    query = candidate;
                }
            }
        }

        for (int i = 0; i < researchTotal && query.Length == 0; i++)
        {
            string norm = researchNames[i].Trim().ToLowerInvariant();
            for (int len = 1; len <= norm.Length && query.Length == 0; len++)
            {
                string candidate = norm.Substring(0, len);
                int hits = NameMatchCount(candidate);
                if (hits > 0 && hits < total)
                {
                    query = candidate;
                }
            }
        }

        bool composeOk = true;
        bool composeSkipped = query.Length == 0;
        if (!composeSkipped)
        {
            string normalizedQuery = Normalize(query);
            _hud.SetGrowthSearch(query);
            string[] composeFilters = { string.Empty, "buy", "done" };
            string[] composeSorts = { string.Empty, "name", "costAsc", "costDesc" };
            int expectedMatchCount = NameMatchCount(normalizedQuery);
            for (int f = 0; f < composeFilters.Length; f++)
            {
                for (int s = 0; s < composeSorts.Length; s++)
                {
                    _hud.SetGrowthFilter(composeFilters[f]);
                    _hud.SetGrowthSort(composeSorts[s]);
                    int expectedVisible = 0;
                    bool rowsOk = true;
                    for (int i = 0; i < licenseTotal; i++)
                    {
                        bool visible = LicenseNameHit(i, normalizedQuery)
                            && LicenseFilterOk(i, composeFilters[f]);
                        if (visible)
                        {
                            expectedVisible++;
                        }

                        rowsOk &= _hud.LicenseRowVisible(licenseIds[i]) == visible;
                    }

                    for (int i = 0; i < researchTotal; i++)
                    {
                        bool visible = ResearchNameHit(i, normalizedQuery)
                            && ResearchFilterOk(i, composeFilters[f]);
                        if (visible)
                        {
                            expectedVisible++;
                        }

                        rowsOk &= _hud.ResearchRowVisible(researchIds[i]) == visible;
                    }

                    var visibleLicenseIds = new List<string>();
                    for (int pos = 0; pos < licenseTotal; pos++)
                    {
                        string id = _hud.GrowthLicenseIdAt(pos);
                        if (id.Length > 0 && _hud.LicenseRowVisible(id))
                        {
                            visibleLicenseIds.Add(id);
                        }
                    }

                    var expectedLicenseIds = new List<string>();
                    for (int pos = 0; pos < licenseTotal; pos++)
                    {
                        int idx = licenseSortOrders[s][pos];
                        if (LicenseNameHit(idx, normalizedQuery)
                            && LicenseFilterOk(idx, composeFilters[f]))
                        {
                            expectedLicenseIds.Add(licenseIds[idx]);
                        }
                    }

                    var visibleResearchIds = new List<string>();
                    for (int pos = 0; pos < researchTotal; pos++)
                    {
                        string id = _hud.GrowthResearchIdAt(pos);
                        if (id.Length > 0 && _hud.ResearchRowVisible(id))
                        {
                            visibleResearchIds.Add(id);
                        }
                    }

                    var expectedResearchIds = new List<string>();
                    for (int pos = 0; pos < researchTotal; pos++)
                    {
                        int idx = researchSortOrders[s][pos];
                        if (ResearchNameHit(idx, normalizedQuery)
                            && ResearchFilterOk(idx, composeFilters[f]))
                        {
                            expectedResearchIds.Add(researchIds[idx]);
                        }
                    }

                    composeOk &= _hud.GrowthSearchMatchCount == expectedMatchCount
                        && _hud.GrowthSearch == normalizedQuery
                        && _hud.GrowthSort == composeSorts[s]
                        && _hud.GrowthFilter == composeFilters[f]
                        && _hud.GrowthVisibleRowCount == expectedVisible
                        && _hud.LicenseRowCount == licenseTotal
                        && _hud.ResearchRowCount == researchTotal
                        && rowsOk
                        && string.Join(",", visibleLicenseIds)
                            == string.Join(",", expectedLicenseIds)
                        && string.Join(",", visibleResearchIds)
                            == string.Join(",", expectedResearchIds);
                }
            }

            _hud.ClearGrowthSearch();
            _hud.SetGrowthFilter(string.Empty);
            _hud.SetGrowthSort(string.Empty);
        }

        noCommandOk &= NoCommandUnchanged();

        // restore：关面板再开保持当前档；Refresh 不丢档；Cycle 走一档；
        // 最后回默认并确认可见数与关闭态。
        bool restoreOk = true;
        _hud.SetGrowthSort("costDesc");
        _hud.CloseGrowth();
        _hud.OpenGrowth();
        restoreOk &= _hud.GrowthSort == "costDesc"
            && LabelIs("排序：费用↓")
            && LicenseOrderOk(costDescLicenseOrder)
            && ResearchOrderOk(costDescResearchOrder);
        _hud.SetGrowthSort("name");
        _hud.RefreshGrowth();
        restoreOk &= _hud.GrowthSort == "name"
            && LabelIs("排序：名称")
            && LicenseOrderOk(nameLicenseOrder)
            && ResearchOrderOk(nameResearchOrder);
        _hud.CycleGrowthSort();
        restoreOk &= _hud.GrowthSort == "costAsc"
            && LabelIs("排序：费用↑")
            && LicenseOrderOk(costAscLicenseOrder)
            && ResearchOrderOk(costAscResearchOrder);
        _hud.SetGrowthSort(string.Empty);
        restoreOk &= _hud.GrowthSort == string.Empty
            && LabelIs("排序：默认")
            && LicenseOrderOk(defaultLicenseOrder)
            && ResearchOrderOk(defaultResearchOrder)
            && _hud.GrowthVisibleRowCount == total;
        _hud.CloseGrowth();
        restoreOk &= !_hud.GrowthPanelOpen;

        noCommandOk &= NoCommandUnchanged();

        _hud.ClearGrowthSearch();
        _hud.SetGrowthFilter(string.Empty);
        _hud.SetGrowthSort(string.Empty);
        _hud.RefreshGrowth();
        _hud.CloseGrowth();

        _simHost.LicensePurchased -= OnLicensePurchased;
        _simHost.ResearchPurchased -= OnResearchPurchased;
        _hud.BuyLicenseRequested -= onHudBuyLicense;
        _hud.BuyResearchRequested -= onHudBuyResearch;
        if (growthPanelNode is not null)
        {
            growthPanelNode.BuyLicenseRequested -= onPanelBuyLicense;
            growthPanelNode.BuyResearchRequested -= onPanelBuyResearch;
            growthPanelNode.LicenseDetailRequested -= onPanelLicenseDetail;
            growthPanelNode.ResearchDetailRequested -= onPanelResearchDetail;
            growthPanelNode.CloseRequested -= onPanelClose;
            growthPanelNode.NextStepRequested -= onPanelNextStep;
        }

        bool ok = fieldOk
            && labelOk
            && cycleOk
            && orderOk
            && composeOk
            && noCommandOk
            && restoreOk;
        report = "growthSort: field=" + fieldOk
            + " label=" + labelOk
            + " cycle=" + cycleOk
            + " order=" + orderOk
            + " compose=" + composeOk
            + " noCommand=" + noCommandOk
            + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        if (licenseTotal == 0)
        {
            report += "growthSortNote: license total=0 order skipped\n";
        }

        if (researchTotal == 0)
        {
            report += "growthSortNote: research total=0 order skipped\n";
        }

        if (composeSkipped)
        {
            report += "growthSortNote: compose skipped (no distinguishable query)\n";
        }

        return ok;
    }
}
