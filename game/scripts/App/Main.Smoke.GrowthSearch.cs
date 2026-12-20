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
    /// 第 100 项 smoke：成长面板名称搜索框（执照 / 研究名称子串匹配 / 归一 /
    /// 搜索空态与清除 / 与状态筛选合取 / 零命令副作用）。
    /// 期望值全部从现场 live.Content.Licenses / Research、live.Rules.Unlocks 与
    /// ValidateBuyLicense / ValidateBuyResearch 逐条现算，不写死条数与命中数。
    /// </summary>
    private bool RunGrowthSearchSmoke(out string report)
    {
        const string panelPath = "SafeMargin/VBox/InfoSlot/GrowthPanel";
        const string vboxPath = panelPath + "/GrowthVBox";
        const string headerPath = vboxPath + "/HeaderRow";
        const string searchRowPath = vboxPath + "/GrowthSearchRow";
        const string filterRowPath = vboxPath + "/GrowthFilterRow";
        const string scrollPath = vboxPath + "/GrowthScroll";
        const string rowsPath = scrollPath + "/GrowthRows";
        const string licenseListPath = rowsPath + "/LicenseList";
        const string researchListPath = rowsPath + "/ResearchList";
        const string titlePath = headerPath + "/GrowthTitle";
        const string searchEmptyPath = panelPath + "/EmptyStateSearch";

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
        var licenseHandles = new int[licenseTotal];
        var licenseDone = new bool[licenseTotal];
        var licenseCheckOk = new bool[licenseTotal];
        var licenseCheckErr = new CommandError[licenseTotal];
        int doneLicenses = 0;
        for (int i = 0; i < licenseTotal; i++)
        {
            string id = licenses[i].Id;
            string name = licenses[i].Name ?? string.Empty;
            licenseIds[i] = id;
            licenseNames[i] = name;
            if (licenses.TryGet(id, out LicenseDef? definition, out int handle)
                && handle >= 0)
            {
                licenseHandles[i] = handle;
                licenseDone[i] = live.Rules.Unlocks.IsLicenseUnlocked(handle);
                if (definition is not null)
                {
                    licenseNames[i] = definition.Name ?? string.Empty;
                }
            }
            else
            {
                licenseHandles[i] = -1;
                licenseDone[i] = false;
            }

            CommandResult check = _simHost.ValidateBuyLicense(id);
            licenseCheckOk[i] = check.IsSuccess;
            licenseCheckErr[i] = check.Error;
            if (licenseDone[i])
            {
                doneLicenses++;
            }
        }

        var researchIds = new string[researchTotal];
        var researchNames = new string[researchTotal];
        var researchHandles = new int[researchTotal];
        var researchDone = new bool[researchTotal];
        var researchCheckOk = new bool[researchTotal];
        var researchCheckErr = new CommandError[researchTotal];
        int doneResearch = 0;
        for (int i = 0; i < researchTotal; i++)
        {
            string id = research[i].Id;
            string name = research[i].Name ?? string.Empty;
            researchIds[i] = id;
            researchNames[i] = name;
            if (research.TryGet(id, out ResearchDef? definition, out int handle)
                && handle >= 0)
            {
                researchHandles[i] = handle;
                researchDone[i] = live.Rules.Unlocks.IsResearchUnlocked(handle);
                if (definition is not null)
                {
                    researchNames[i] = definition.Name ?? string.Empty;
                }
            }
            else
            {
                researchHandles[i] = -1;
                researchDone[i] = false;
            }

            CommandResult check = _simHost.ValidateBuyResearch(id);
            researchCheckOk[i] = check.IsSuccess;
            researchCheckErr[i] = check.Error;
            if (researchDone[i])
            {
                doneResearch++;
            }
        }

        string expectedTitle = "成长 · 执照 " + doneLicenses + "/" + licenseTotal
            + " · 研究 " + doneResearch + "/" + researchTotal;

        int NameMatchCount(string normalizedQuery)
        {
            int count = 0;
            for (int i = 0; i < licenseTotal; i++)
            {
                if (NameMatches(licenseNames[i], normalizedQuery))
                {
                    count++;
                }
            }

            for (int i = 0; i < researchTotal; i++)
            {
                if (NameMatches(researchNames[i], normalizedQuery))
                {
                    count++;
                }
            }

            return count;
        }

        bool RowSatisfiesFilter(bool isLicense, int index, string key)
        {
            if (key == "done")
            {
                return isLicense ? licenseDone[index] : researchDone[index];
            }

            if (key == "buy")
            {
                return isLicense
                    ? !licenseDone[index] && licenseCheckOk[index]
                    : !researchDone[index] && researchCheckOk[index];
            }

            return true;
        }

        int buyLicenseEvents = 0;
        int buyResearchEvents = 0;
        int licenseDetailEvents = 0;
        int researchDetailEvents = 0;
        Hud.BuyLicenseRequestedEventHandler onBuyLicense = _ => buyLicenseEvents++;
        Hud.BuyResearchRequestedEventHandler onBuyResearch = _ => buyResearchEvents++;
        GrowthPanel? growthPanelNode = _hud.GetNodeOrNull<GrowthPanel>(panelPath);
        GrowthPanel.LicenseDetailRequestedEventHandler onLicenseDetail = _ => licenseDetailEvents++;
        GrowthPanel.ResearchDetailRequestedEventHandler onResearchDetail = _ => researchDetailEvents++;
        GrowthPanel.BuyLicenseRequestedEventHandler onPanelBuyLicense = _ => buyLicenseEvents++;
        GrowthPanel.BuyResearchRequestedEventHandler onPanelBuyResearch = _ => buyResearchEvents++;
        _hud.BuyLicenseRequested += onBuyLicense;
        _hud.BuyResearchRequested += onBuyResearch;
        if (growthPanelNode is not null)
        {
            growthPanelNode.LicenseDetailRequested += onLicenseDetail;
            growthPanelNode.ResearchDetailRequested += onResearchDetail;
            growthPanelNode.BuyLicenseRequested += onPanelBuyLicense;
            growthPanelNode.BuyResearchRequested += onPanelBuyResearch;
        }

        _hud.OpenGrowth();
        _hud.ClearGrowthSearch();
        _hud.ResetGrowthFilter();
        _hud.RefreshGrowth();
        Control? searchRowNode = _hud.GetNodeOrNull<Control>(searchRowPath);
        if (searchRowNode is not null)
        {
            searchRowNode.UpdateMinimumSize();
            searchRowNode.Notification((int)Container.NotificationSortChildren);
        }

        SettleGrowthPanelLayoutForSmoke();
        if (searchRowNode is not null)
        {
            searchRowNode.Notification((int)Container.NotificationSortChildren);
            searchRowNode.UpdateMinimumSize();
        }

        _hud.RefreshGrowth();

        Control? panel = _hud.GetNodeOrNull<Control>(panelPath);
        Control? vbox = _hud.GetNodeOrNull<Control>(vboxPath);
        Control? header = _hud.GetNodeOrNull<Control>(headerPath);
        Control? filterRow = _hud.GetNodeOrNull<Control>(filterRowPath);
        Control? scroll = _hud.GetNodeOrNull<Control>(scrollPath);
        Control? rows = _hud.GetNodeOrNull<Control>(rowsPath);
        Control? licenseList = _hud.GetNodeOrNull<Control>(licenseListPath);
        Control? researchList = _hud.GetNodeOrNull<Control>(researchListPath);
        Label? title = _hud.GetNodeOrNull<Label>(titlePath);
        Control? searchRow = _hud.GrowthSearchRowNode;
        LineEdit? searchEdit = _hud.GrowthSearchField;
        Button? searchClear = _hud.GrowthSearchClearButton;

        var baselineLicenseText = new string[licenseTotal];
        var baselineLicenseBuyEnabled = new bool[licenseTotal];
        var baselineLicenseDetailEnabled = new bool[licenseTotal];
        for (int i = 0; i < licenseTotal; i++)
        {
            baselineLicenseText[i] = _hud.LicenseRowText(licenseIds[i]);
            baselineLicenseBuyEnabled[i] = _hud.LicenseBuyEnabled(licenseIds[i]);
            baselineLicenseDetailEnabled[i] = _hud.LicenseDetailEnabled(licenseIds[i]);
        }

        var baselineResearchText = new string[researchTotal];
        var baselineResearchBuyEnabled = new bool[researchTotal];
        var baselineResearchDetailEnabled = new bool[researchTotal];
        for (int i = 0; i < researchTotal; i++)
        {
            baselineResearchText[i] = _hud.ResearchRowText(researchIds[i]);
            baselineResearchBuyEnabled[i] = _hud.ResearchBuyEnabled(researchIds[i]);
            baselineResearchDetailEnabled[i] = _hud.ResearchDetailEnabled(researchIds[i]);
        }

        long baselineGold = GoldOf(live);
        string baselineGuidance = growthPanelNode?.GuidanceText ?? string.Empty;
        bool baselineGuidanceVisible = growthPanelNode is not null && growthPanelNode.GuidanceVisible;

        bool NoCommandUnchanged()
        {
            if (buyLicenseEvents != 0
                || buyResearchEvents != 0
                || licenseDetailEvents != 0
                || researchDetailEvents != 0
                || GoldOf(live) != baselineGold
                || growthPanelNode is null
                || growthPanelNode.GuidanceText != baselineGuidance
                || growthPanelNode.GuidanceVisible != baselineGuidanceVisible)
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
                    || checkNow.Error != licenseCheckErr[i]
                    || _hud.LicenseRowText(licenseIds[i]) != baselineLicenseText[i]
                    || _hud.LicenseBuyEnabled(licenseIds[i]) != baselineLicenseBuyEnabled[i]
                    || _hud.LicenseDetailEnabled(licenseIds[i]) != baselineLicenseDetailEnabled[i])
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
                    || checkNow.Error != researchCheckErr[i]
                    || _hud.ResearchRowText(researchIds[i]) != baselineResearchText[i]
                    || _hud.ResearchBuyEnabled(researchIds[i]) != baselineResearchBuyEnabled[i]
                    || _hud.ResearchDetailEnabled(researchIds[i]) != baselineResearchDetailEnabled[i])
                {
                    return false;
                }
            }

            return true;
        }

        bool noCommandOk = NoCommandUnchanged();

        // field：搜索行位于 HeaderRow 与 GrowthFilterRow 之间；输入框 + 清除按钮几何；
        // 默认空搜索全量可见且两段标题可见。
        bool defaultStateOk = _hud.GrowthSearch == string.Empty
            && _hud.GrowthSearchText == string.Empty
            && searchEdit is not null
            && searchEdit.Text == string.Empty
            && _hud.GrowthSearchMatchCount == total
            && _hud.GrowthVisibleRowCount == total
            && _hud.LicenseRowCount == licenseTotal
            && _hud.ResearchRowCount == researchTotal
            && !_hud.GrowthSearchEmpty
            && !_hud.GrowthSearchEmptyVisible;
        bool fieldOk = searchRow is HBoxContainer
            && searchRow == searchRowNode
            && searchRow.GetParent() == vbox
            && searchEdit is not null
            && searchClear is not null
            && searchEdit == _hud.GrowthSearchField
            && searchClear == _hud.GrowthSearchClearButton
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
            && vbox is not null
            && filterRow is not null
            && scroll is not null
            && header.GetIndex() < searchRow.GetIndex()
            && searchRow.GetIndex() < filterRow.GetIndex()
            && filterRow.GetIndex() < scroll.GetIndex()
            && defaultStateOk;

        // 现场取一个能命中至少 1 条 Name 的 1–2 字子串作查询。
        string query = string.Empty;
        for (int i = 0; i < licenseTotal && query.Length == 0; i++)
        {
            string name = licenseNames[i].Trim();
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

        for (int i = 0; i < researchTotal && query.Length == 0; i++)
        {
            string name = researchNames[i].Trim();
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
        bool combineOk = false;
        bool filterEmptyOk = true;
        bool filterEmptySkipped = true;
        string filterEmptySkipReason = string.Empty;
        bool licenseIdProbeSkipped = false;
        bool researchIdProbeSkipped = false;

        if (query.Length > 0)
        {
            // narrow：只按 Name 匹配；行数不变；其余行隐藏但可用性照旧。
            _hud.SetGrowthSearch(query);
            bool rowsMatch = true;
            for (int i = 0; i < licenseTotal; i++)
            {
                bool expectedVisible = NameMatches(licenseNames[i], normalizedQuery);
                rowsMatch &= _hud.LicenseRowVisible(licenseIds[i]) == expectedVisible;
            }

            for (int i = 0; i < researchTotal; i++)
            {
                bool expectedVisible = NameMatches(researchNames[i], normalizedQuery);
                rowsMatch &= _hud.ResearchRowVisible(researchIds[i]) == expectedVisible;
            }

            narrowOk = narrowExpected > 0
                && _hud.GrowthSearch == normalizedQuery
                && _hud.GrowthSearchText == query
                && _hud.GrowthSearchMatchCount == narrowExpected
                && _hud.GrowthVisibleRowCount == narrowExpected
                && _hud.VisibleLicenseRowCount == narrowExpected
                && rowsMatch
                && _hud.LicenseRowCount == licenseTotal
                && _hud.ResearchRowCount == researchTotal
                && !_hud.GrowthSearchEmpty
                && !_hud.GrowthSearchEmptyVisible;
            noCommandOk &= NoCommandUnchanged();

            // normalize：两侧空白 + 大小写归一；纯空白不过滤；Id 不作匹配对象。
            string spacedUpper = "  " + query.ToUpperInvariant() + "  ";
            _hud.SetGrowthSearch(spacedUpper);
            bool spacedUpperOk = _hud.GrowthSearch == normalizedQuery
                && _hud.GrowthSearchText == spacedUpper
                && _hud.GrowthSearchMatchCount == narrowExpected
                && _hud.GrowthVisibleRowCount == narrowExpected;
            _hud.SetGrowthSearch("   ");
            bool blankOk = _hud.GrowthSearch == string.Empty
                && _hud.GrowthVisibleRowCount == total
                && _hud.GrowthSearchMatchCount == total
                && !_hud.GrowthSearchEmpty;

            bool licenseIdOk = true;
            string licenseProbeId = string.Empty;
            for (int i = 0; i < licenseTotal && licenseProbeId.Length == 0; i++)
            {
                string candidateId = licenseIds[i];
                string normalizedId = Normalize(candidateId);
                if (normalizedId.Length > 0 && NameMatchCount(normalizedId) == 0)
                {
                    licenseProbeId = candidateId;
                }
            }

            if (licenseProbeId.Length > 0)
            {
                _hud.SetGrowthSearch(licenseProbeId);
                licenseIdOk = _hud.GrowthSearch == Normalize(licenseProbeId)
                    && _hud.GrowthSearchMatchCount == 0
                    && _hud.GrowthVisibleRowCount == 0
                    && _hud.GrowthSearchEmpty == (total > 0)
                    && _hud.GrowthSearchEmptyVisible == (total > 0);
            }
            else
            {
                licenseIdProbeSkipped = true;
            }

            bool researchIdOk = true;
            string researchProbeId = string.Empty;
            for (int i = 0; i < researchTotal && researchProbeId.Length == 0; i++)
            {
                string candidateId = researchIds[i];
                string normalizedId = Normalize(candidateId);
                if (normalizedId.Length > 0 && NameMatchCount(normalizedId) == 0)
                {
                    researchProbeId = candidateId;
                }
            }

            if (researchProbeId.Length > 0)
            {
                _hud.SetGrowthSearch(researchProbeId);
                researchIdOk = _hud.GrowthSearch == Normalize(researchProbeId)
                    && _hud.GrowthSearchMatchCount == 0
                    && _hud.GrowthVisibleRowCount == 0
                    && _hud.GrowthSearchEmpty == (total > 0)
                    && _hud.GrowthSearchEmptyVisible == (total > 0);
            }
            else
            {
                researchIdProbeSkipped = true;
            }

            _hud.ClearGrowthSearch();
            normalizeOk = spacedUpperOk
                && blankOk
                && licenseIdOk
                && researchIdOk
                && _hud.GrowthSearch == string.Empty
                && _hud.GrowthVisibleRowCount == total;
            noCommandOk &= NoCommandUnchanged();

            // empty：无命中显示搜索空态；节点挂 GrowthPanel 自身；筛选空态隐藏。
            _hud.SetGrowthSearch("__none__");
            Control? searchEmptyNode = _hud.GetNodeOrNull<Control>(searchEmptyPath);
            bool hiddenDetailsOk = true;
            for (int i = 0; i < licenseTotal; i++)
            {
                hiddenDetailsOk &= !_hud.LicenseRowVisible(licenseIds[i])
                    && _hud.LicenseDetailEnabled(licenseIds[i]);
            }

            for (int i = 0; i < researchTotal; i++)
            {
                hiddenDetailsOk &= !_hud.ResearchRowVisible(researchIds[i])
                    && _hud.ResearchDetailEnabled(researchIds[i]);
            }

            emptyOk = NameMatchCount("__none__") == 0
                && _hud.GrowthSearch == "__none__"
                && _hud.GrowthVisibleRowCount == 0
                && _hud.GrowthSearchMatchCount == 0
                && _hud.GrowthSearchEmpty
                && _hud.GrowthSearchEmptyVisible
                && _hud.GrowthSearchEmptyText == "没有匹配的条目"
                && _hud.GrowthSearchEmptyActionText == "清除搜索"
                && _hud.GrowthSearchEmptyActionNode is not null
                && _hud.GrowthFilterEmpty == false
                && !_hud.GrowthFilterEmptyVisible
                && searchEmptyNode is EmptyState
                && panel is not null
                && searchEmptyNode.GetParent() == panel
                && searchEmptyNode.Visible
                && searchEmptyNode.IsVisibleInTree()
                && rows is not null
                && rows.GetNodeOrNull("EmptyStateSearch") is null
                && licenseList is not null
                && licenseList.GetNodeOrNull("EmptyStateSearch") is null
                && researchList is not null
                && researchList.GetNodeOrNull("EmptyStateSearch") is null
                && _hud.LicenseRowCount == licenseTotal
                && _hud.ResearchRowCount == researchTotal
                && (_hud.LicenseRowCount == 0 || !_hud.LicenseTitleVisible)
                && (_hud.ResearchRowCount == 0 || !_hud.ResearchTitleVisible)
                && hiddenDetailsOk;
            noCommandOk &= NoCommandUnchanged();

            // clear：搜索空态下走清除按钮真实 Pressed 信号还原；SetSearch + ClearSearch 同样还原。
            _hud.PressGrowthSearchClear();
            bool pressClearOk = _hud.GrowthSearchField.Text == string.Empty
                && _hud.GrowthSearchText == string.Empty
                && _hud.GrowthSearch == string.Empty
                && _hud.GrowthVisibleRowCount == total
                && _hud.GrowthSearchMatchCount == total
                && !_hud.GrowthSearchEmpty
                && !_hud.GrowthSearchEmptyVisible
                && !_hud.GrowthFilterEmptyVisible;
            _hud.SetGrowthSearch(query);
            _hud.ClearGrowthSearch();
            bool apiClearOk = _hud.GrowthSearch == string.Empty
                && _hud.GrowthSearchText == string.Empty
                && _hud.GrowthVisibleRowCount == total
                && !_hud.GrowthSearchEmpty
                && !_hud.GrowthSearchEmptyVisible;
            clearOk = pressClearOk && apiClearOk;
            noCommandOk &= NoCommandUnchanged();

            // combine：名称命中 && 状态筛选档 合取；按现场 Rules.Unlocks 与 Validate 逐条核对。
            _hud.ClearGrowthSearch();
            _hud.ResetGrowthFilter();
            bool CombineCheck(string key)
            {
                _hud.SetGrowthSearch(query);
                _hud.SetGrowthFilter(key);
                int expectedLicenseVisible = 0;
                int expectedResearchVisible = 0;
                bool ok = _hud.GrowthSearch == normalizedQuery
                    && _hud.GrowthFilter == key
                    && _hud.GrowthSearchMatchCount == narrowExpected;
                for (int i = 0; i < licenseTotal; i++)
                {
                    bool expected = NameMatches(licenseNames[i], normalizedQuery)
                        && RowSatisfiesFilter(true, i, key);
                    if (expected)
                    {
                        expectedLicenseVisible++;
                    }

                    ok &= _hud.LicenseRowVisible(licenseIds[i]) == expected;
                }

                for (int i = 0; i < researchTotal; i++)
                {
                    bool expected = NameMatches(researchNames[i], normalizedQuery)
                        && RowSatisfiesFilter(false, i, key);
                    if (expected)
                    {
                        expectedResearchVisible++;
                    }

                    ok &= _hud.ResearchRowVisible(researchIds[i]) == expected;
                }

                ok &= _hud.VisibleLicenseRowCount == expectedLicenseVisible
                    && _hud.VisibleResearchRowCount == expectedResearchVisible
                    && _hud.GrowthVisibleRowCount
                        == expectedLicenseVisible + expectedResearchVisible
                    && _hud.LicenseRowCount == licenseTotal
                    && _hud.ResearchRowCount == researchTotal;
                return ok;
            }

            combineOk = CombineCheck("done")
                && CombineCheck("buy")
                && CombineCheck(string.Empty);
            _hud.SetGrowthFilter(string.Empty);
            noCommandOk &= NoCommandUnchanged();

            // filterEmpty：找一档 f 与 q2，使 q2 只命中不满足 f 的行（命中但被筛选挡掉）。
            string filterKey = string.Empty;
            string filterQuery = string.Empty;
            string[] filterKeys = { "done", "buy" };
            for (int f = 0; f < filterKeys.Length && filterKey.Length == 0; f++)
            {
                string key = filterKeys[f];
                for (int i = 0; i < licenseTotal && filterKey.Length == 0; i++)
                {
                    if (RowSatisfiesFilter(true, i, key))
                    {
                        continue;
                    }

                    if (FindFilterEmptyQuery(licenseNames[i], key, out filterQuery))
                    {
                        filterKey = key;
                    }
                }

                for (int i = 0; i < researchTotal && filterKey.Length == 0; i++)
                {
                    if (RowSatisfiesFilter(false, i, key))
                    {
                        continue;
                    }

                    if (FindFilterEmptyQuery(researchNames[i], key, out filterQuery))
                    {
                        filterKey = key;
                    }
                }
            }

            bool FindFilterEmptyQuery(string name, string key, out string found)
            {
                found = string.Empty;
                string trimmed = name.Trim();
                if (trimmed.Length == 0)
                {
                    return false;
                }

                string[] candidates =
                {
                    trimmed,
                    trimmed.Length >= 2 ? trimmed.Substring(0, 2) : trimmed,
                    trimmed.Substring(0, 1),
                };
                for (int c = 0; c < candidates.Length; c++)
                {
                    string normalizedCandidate = Normalize(candidates[c]);
                    if (normalizedCandidate.Length == 0)
                    {
                        continue;
                    }

                    int hits = 0;
                    bool anySatisfies = false;
                    for (int i = 0; i < licenseTotal; i++)
                    {
                        if (NameMatches(licenseNames[i], normalizedCandidate))
                        {
                            hits++;
                            if (RowSatisfiesFilter(true, i, key))
                            {
                                anySatisfies = true;
                            }
                        }
                    }

                    for (int i = 0; i < researchTotal; i++)
                    {
                        if (NameMatches(researchNames[i], normalizedCandidate))
                        {
                            hits++;
                            if (RowSatisfiesFilter(false, i, key))
                            {
                                anySatisfies = true;
                            }
                        }
                    }

                    if (hits > 0 && !anySatisfies)
                    {
                        found = candidates[c];
                        return true;
                    }
                }

                return false;
            }

            if (filterKey.Length > 0)
            {
                _hud.ClearGrowthSearch();
                _hud.ResetGrowthFilter();
                _hud.SetGrowthSearch(filterQuery);
                _hud.SetGrowthFilter(filterKey);
                bool blockOk = _hud.GrowthSearchMatchCount > 0
                    && _hud.GrowthVisibleRowCount == 0
                    && _hud.GrowthFilterEmpty
                    && _hud.GrowthFilterEmptyVisible
                    && !_hud.GrowthSearchEmpty
                    && !_hud.GrowthSearchEmptyVisible
                    && _hud.GrowthFilterEmptyText == "这一类还没有条目"
                    && _hud.GrowthFilterEmptyActionText == "看全部";
                _hud.PressGrowthFilterEmptyAction();
                _hud.ClearGrowthSearch();
                blockOk &= _hud.GrowthFilter == string.Empty
                    && _hud.GrowthSearch == string.Empty
                    && _hud.GrowthVisibleRowCount == total
                    && !_hud.GrowthFilterEmptyVisible
                    && !_hud.GrowthSearchEmptyVisible;
                filterEmptyOk = blockOk;
                filterEmptySkipped = false;
                noCommandOk &= NoCommandUnchanged();
            }
            else
            {
                filterEmptySkipReason = "no name subset hits only filtered-out rows";
            }
        }
        else
        {
            filterEmptySkipReason = "no named rows";
        }

        noCommandOk &= NoCommandUnchanged();

        // restore：清搜索 + 复位筛选 + 刷新并收面板。
        _hud.ClearGrowthSearch();
        _hud.ResetGrowthFilter();
        _hud.RefreshGrowth();
        bool restoreOk = _hud.GrowthSearch == string.Empty
            && _hud.GrowthSearchText == string.Empty
            && _hud.GrowthVisibleRowCount == total
            && _hud.GrowthSearchMatchCount == total
            && _hud.LicenseRowCount == licenseTotal
            && _hud.ResearchRowCount == researchTotal
            && !_hud.GrowthSearchEmpty
            && !_hud.GrowthSearchEmptyVisible
            && !_hud.GrowthFilterEmpty
            && !_hud.GrowthFilterEmptyVisible
            && (_hud.LicenseRowCount == 0 || _hud.LicenseTitleVisible)
            && (_hud.ResearchRowCount == 0 || _hud.ResearchTitleVisible)
            && title is not null
            && title.Text == expectedTitle;
        _hud.CloseGrowth();
        restoreOk &= !_hud.GrowthPanelOpen;
        noCommandOk &= NoCommandUnchanged();

        _hud.BuyLicenseRequested -= onBuyLicense;
        _hud.BuyResearchRequested -= onBuyResearch;
        if (growthPanelNode is not null)
        {
            growthPanelNode.LicenseDetailRequested -= onLicenseDetail;
            growthPanelNode.ResearchDetailRequested -= onResearchDetail;
            growthPanelNode.BuyLicenseRequested -= onPanelBuyLicense;
            growthPanelNode.BuyResearchRequested -= onPanelBuyResearch;
        }

        bool ok = fieldOk
            && narrowOk
            && normalizeOk
            && emptyOk
            && clearOk
            && combineOk
            && filterEmptyOk
            && noCommandOk
            && restoreOk;
        report = "growthSearch: field=" + fieldOk
            + " narrow=" + narrowOk
            + " normalize=" + normalizeOk
            + " empty=" + emptyOk
            + " clear=" + clearOk
            + " combine=" + combineOk
            + " filterEmpty=" + filterEmptyOk
            + " noCommand=" + noCommandOk
            + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        if (licenseIdProbeSkipped)
        {
            report += "growthSearchNote: licenseId skipped (every id appears in a name)\n";
        }

        if (researchIdProbeSkipped)
        {
            report += "growthSearchNote: researchId skipped (every id appears in a name)\n";
        }

        if (filterEmptySkipped)
        {
            report += "growthSearchNote: filterEmpty=none skipped filterEmpty ("
                + filterEmptySkipReason + ")\n";
        }

        return ok;
    }
}
