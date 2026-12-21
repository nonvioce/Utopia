using System;
using System.Collections.Generic;
using Funfun.Game.Sim;
using Funfun.Game.UI;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 109 项 smoke：商店（动物）面板状态筛选（全部 / 可买 / 不可买）+ 筛选空态一键看全部。
    /// 期望值全部从现场 live.Content.Animals、TryGet 与 _simHost.ValidateBuyAnimal(id).IsSuccess
    /// 逐条现算，不写死条数与状态；整段零命令、不发购买/详情/关闭/下一步与商店请求信号、
    /// 不改金币 / 实体 / 已养数 / 行文案与购买按钮可用性 / 标题 / 引导与存档。
    /// </summary>
    private bool RunShopFilterSmoke(ISimulation live, out string report)
    {
        const string panelPath = "SafeMargin/VBox/InfoSlot/ShopPanel";
        const string vboxPath = panelPath + "/ShopVBox";
        const string headerPath = vboxPath + "/HeaderRow";
        const string titlePath = headerPath + "/ShopTitle";
        const string goldPath = headerPath + "/ShopGoldLabel";
        const string filterRowPath = vboxPath + "/ShopFilterRow";
        const string scrollPath = vboxPath + "/ShopScroll";
        const string rowsPath = scrollPath + "/ShopRows";
        const string filterEmptyPath = panelPath + "/EmptyStateFilter";
        const string searchEmptyPath = panelPath + "/EmptyStateSearch";

        IContentTable<AnimalDef> animals = live.Content.Animals;
        int animalTotal = animals.Count;

        var animalIds = new string[animalTotal];
        var animalNames = new string[animalTotal];
        var normName = new string[animalTotal];
        var valid = new bool[animalTotal];
        var canBuy = new bool[animalTotal];
        var handles = new int[animalTotal];
        int allCount = 0;
        int canBuyCount = 0;
        int blockedCount = 0;
        for (int i = 0; i < animalTotal; i++)
        {
            animalIds[i] = animals[i].Id;
            animalNames[i] = animals[i].Name ?? string.Empty;
            normName[i] = animalNames[i].ToLowerInvariant();
            valid[i] = animals.TryGet(animalIds[i], out AnimalDef? def_i, out int handle_i)
                && def_i is not null;
            handles[i] = valid[i] ? handle_i : -1;
            canBuy[i] = valid[i] && _simHost.ValidateBuyAnimal(animalIds[i]).IsSuccess;
            if (valid[i])
            {
                allCount++;
            }

            if (canBuy[i])
            {
                canBuyCount++;
            }
            else if (valid[i])
            {
                blockedCount++;
            }
        }

        bool NameHit(int i, string normalizedQuery) =>
            normalizedQuery.Length == 0
            || normName[i].Contains(normalizedQuery, StringComparison.Ordinal);

        int NameMatchCount(string normalizedQuery)
        {
            int count = 0;
            for (int i = 0; i < animalTotal; i++)
            {
                if (NameHit(i, normalizedQuery))
                {
                    count++;
                }
            }

            return count;
        }

        bool KeyMatch(int i, string key) =>
            key.Length == 0
            || (key == "canBuy" && canBuy[i])
            || (key == "blocked" && valid[i] && !canBuy[i]);

        int ExpectedVisible(string normalizedQuery, string key)
        {
            int count = 0;
            for (int i = 0; i < animalTotal; i++)
            {
                if (NameHit(i, normalizedQuery) && KeyMatch(i, key))
                {
                    count++;
                }
            }

            return count;
        }

        int hudBuyAnimalEvents = 0;
        int hudShopEvents = 0;
        int panelBuyEvents = 0;
        int panelDetailEvents = 0;
        int panelCloseEvents = 0;
        int panelNextStepEvents = 0;
        int simBoughtEvents = 0;

        Hud.BuyAnimalRequestedEventHandler onHudBuyAnimal = _ => hudBuyAnimalEvents++;
        Hud.ShopRequestedEventHandler onHudShop = () => hudShopEvents++;
        ShopPanel? shopPanelNode = _hud.GetNodeOrNull<ShopPanel>(panelPath);
        ShopPanel.BuyRequestedEventHandler onPanelBuy = _ => panelBuyEvents++;
        ShopPanel.AnimalDetailRequestedEventHandler onPanelDetail =
            _ => panelDetailEvents++;
        ShopPanel.CloseRequestedEventHandler onPanelClose = () => panelCloseEvents++;
        ShopPanel.NextStepRequestedEventHandler onPanelNextStep =
            _ => panelNextStepEvents++;
        void OnAnimalBought(int animalValue, int animalHandle) => simBoughtEvents++;

        _hud.BuyAnimalRequested += onHudBuyAnimal;
        _hud.ShopRequested += onHudShop;
        if (shopPanelNode is not null)
        {
            shopPanelNode.BuyRequested += onPanelBuy;
            shopPanelNode.AnimalDetailRequested += onPanelDetail;
            shopPanelNode.CloseRequested += onPanelClose;
            shopPanelNode.NextStepRequested += onPanelNextStep;
        }

        _simHost.AnimalBought += OnAnimalBought;

        _hud.SetShopFilter(string.Empty);
        _hud.ClearShopSearch();
        _hud.CloseShop();
        _hud.OpenShop();
        _hud.RefreshShop();
        SettleShopFilterLayoutForSmoke();
        _hud.RefreshShop();

        Control? panel = _hud.GetNodeOrNull<Control>(panelPath);
        Control? vbox = _hud.GetNodeOrNull<Control>(vboxPath);
        Control? header = _hud.GetNodeOrNull<Control>(headerPath);
        Control? scroll = _hud.GetNodeOrNull<Control>(scrollPath);
        Control? rows = _hud.GetNodeOrNull<Control>(rowsPath);
        Label? title = _hud.GetNodeOrNull<Label>(titlePath);
        Label? goldLabel = _hud.GetNodeOrNull<Label>(goldPath);
        Control? actionBar = _hud.GetNodeOrNull<Control>("SafeMargin/VBox/ActionBar");
        Control? searchRowNode = _hud.GetNodeOrNull<Control>(vboxPath + "/ShopSearchRow");
        HBoxContainer? filterRowNode = _hud.GetNodeOrNull<HBoxContainer>(filterRowPath);
        HBoxContainer filterRow = _hud.ShopFilterRowNode;
        Control? filterEmptyNode = _hud.GetNodeOrNull<Control>(filterEmptyPath);
        Control? searchEmptyNode = _hud.GetNodeOrNull<Control>(searchEmptyPath);
        Control? contentEmptyNode = _hud.GetNodeOrNull<Control>(rowsPath + "/EmptyState");

        var ownedBefore = new int[animalTotal];
        var buyEnabledBefore = new bool[animalTotal];
        var infoBefore = new string[animalTotal];
        for (int i = 0; i < animalTotal; i++)
        {
            ownedBefore[i] = handles[i] >= 0
                ? live.Rules.Production.AnimalCount(handles[i])
                : 0;
            buyEnabledBefore[i] = _hud.ShopBuyEnabled(animalIds[i]);
            infoBefore[i] = _hud.ShopRowInfoText(animalIds[i]);
        }

        long baselineGold = GoldOf(live);
        int baselineAnimals = live.World.Count<Animal>();
        string baselineTitle = title?.Text ?? string.Empty;
        string baselineGoldLabel = goldLabel?.Text ?? string.Empty;
        string baselineGuidance = shopPanelNode?.GuidanceText ?? string.Empty;
        bool baselineGuidanceVisible = shopPanelNode is not null
            && shopPanelNode.GuidanceVisible;

        bool NoCommandUnchanged()
        {
            if (hudBuyAnimalEvents != 0
                || hudShopEvents != 0
                || panelBuyEvents != 0
                || panelDetailEvents != 0
                || panelCloseEvents != 0
                || panelNextStepEvents != 0
                || simBoughtEvents != 0
                || GoldOf(live) != baselineGold
                || live.World.Count<Animal>() != baselineAnimals
                || _hud.ShopRowCount != animalTotal
                || shopPanelNode is null
                || shopPanelNode.GuidanceText != baselineGuidance
                || shopPanelNode.GuidanceVisible != baselineGuidanceVisible
                || (title?.Text ?? string.Empty) != baselineTitle
                || (goldLabel?.Text ?? string.Empty) != baselineGoldLabel)
            {
                return false;
            }

            for (int i = 0; i < animalTotal; i++)
            {
                int ownedNow = handles[i] >= 0
                    ? live.Rules.Production.AnimalCount(handles[i])
                    : 0;
                if (ownedNow != ownedBefore[i]
                    || _hud.ShopBuyEnabled(animalIds[i]) != buyEnabledBefore[i]
                    || _hud.ShopRowInfoText(animalIds[i]) != infoBefore[i])
                {
                    return false;
                }
            }

            return true;
        }

        bool noCommandOk = NoCommandUnchanged();

        // field：筛选行位于搜索行与 ShopScroll 之间；三按钮 88/120/144 × 56、都在面板内；
        // 默认「全部」按下且全量可见、空态隐藏、EmptyStateFilter 挂 ShopPanel 自身。
        Rect2 panelRect = panel?.GetGlobalRect() ?? default;
        bool InsidePanel(Rect2 inner) =>
            inner.Position.X >= panelRect.Position.X - 0.5f
            && inner.Position.Y >= panelRect.Position.Y - 0.5f
            && inner.End.X <= panelRect.End.X + 0.5f
            && inner.End.Y <= panelRect.End.Y + 0.5f;
        bool OverlapBeyondHalf(Rect2 a, Rect2 b) =>
            MathF.Min(a.End.X, b.End.X) - MathF.Max(a.Position.X, b.Position.X) > 0.5f
            && MathF.Min(a.End.Y, b.End.Y) - MathF.Max(a.Position.Y, b.Position.Y) > 0.5f;

        string[] expectedLabels = { "全部", "可买", "不可买" };
        float[] expectedWidths = { 88f, 120f, 144f };
        bool buttonsOk = _hud.ShopFilterTabs == 3;
        ButtonGroup? buttonGroup = null;
        var buttonRects = new Rect2[3];
        for (int i = 0; i < 3; i++)
        {
            Button button = _hud.ShopFilterButtonAt(i);
            if (button is not null)
            {
                buttonGroup ??= button.ButtonGroup;
                buttonRects[i] = button.GetGlobalRect();
            }

            buttonsOk &= button is TouchTarget
                && button.Name == "ShopFilterButton" + i
                && _hud.ShopFilterTextAt(i) == expectedLabels[i]
                && button.Text == expectedLabels[i]
                && button.ToggleMode
                && button.ButtonGroup is not null
                && button.GetParent() == filterRow
                && button.Size.X >= expectedWidths[i] - 0.5f
                && button.Size.Y >= 56f - 0.5f
                && InsidePanel(buttonRects[i]);
        }

        for (int i = 0; i < 3; i++)
        {
            Button button = _hud.ShopFilterButtonAt(i);
            if (button is null)
            {
                continue;
            }

            buttonsOk &= button.ButtonGroup == buttonGroup;
        }

        buttonsOk &= !OverlapBeyondHalf(buttonRects[0], buttonRects[1])
            && !OverlapBeyondHalf(buttonRects[0], buttonRects[2])
            && !OverlapBeyondHalf(buttonRects[1], buttonRects[2]);

        bool defaultStateOk = _hud.ShopFilter == string.Empty
            && _hud.ShopFilterPressedAt(0)
            && !_hud.ShopFilterPressedAt(1)
            && !_hud.ShopFilterPressedAt(2)
            && _hud.ShopVisibleRowCount == allCount
            && _hud.ShopSearchMatchCount == allCount
            && _hud.ShopRowCount == animalTotal
            && !_hud.ShopFilterEmpty
            && !_hud.ShopFilterEmptyVisible
            && _hud.ShopFilterEmptyActionNode is not null
            && _hud.ShopFilterEmptyActionNode.Name == "Action"
            && filterEmptyNode is EmptyState
            && panel is not null
            && filterEmptyNode.GetParent() == panel
            && scroll is not null
            && scroll.GetNodeOrNull("EmptyStateFilter") is null
            && rows is not null
            && rows.GetNodeOrNull("EmptyStateFilter") is null
            && !filterEmptyNode.Visible
            && _hud.ShopFilterEmptyText == "这一类还没有条目"
            && _hud.ShopFilterEmptyActionText == "看全部";
        bool defaultRowsOk = true;
        for (int i = 0; i < animalTotal; i++)
        {
            defaultRowsOk &= _hud.ShopRowVisible(animalIds[i]);
        }

        bool fieldOk = filterRowNode is HBoxContainer
            && filterRow == filterRowNode
            && filterRow == _hud.ShopFilterRowNode
            && vbox is not null
            && filterRow.GetParent() == vbox
            && filterRow.GetChildCount() == 3
            && header is not null
            && searchRowNode is not null
            && scroll is not null
            && header.GetIndex() < searchRowNode.GetIndex()
            && searchRowNode.GetIndex() < filterRow.GetIndex()
            && filterRow.GetIndex() < scroll.GetIndex()
            && buttonsOk
            && panel is not null
            && Mathf.Abs(panelRect.Size.Y - 452f) <= 1f
            && actionBar is not null
            && panelRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && defaultStateOk
            && defaultRowsOk;

        // tabs：走三个筛选按钮的 Pressed 真实信号链切档，按钮互斥且可见数匹配现场期望。
        bool tabsOk = true;
        _hud.PressShopFilter(1);
        tabsOk &= _hud.ShopFilter == "canBuy"
            && _hud.ShopFilterPressedAt(1)
            && !_hud.ShopFilterPressedAt(0)
            && !_hud.ShopFilterPressedAt(2)
            && _hud.ShopVisibleRowCount == canBuyCount;
        _hud.PressShopFilter(2);
        tabsOk &= _hud.ShopFilter == "blocked"
            && _hud.ShopFilterPressedAt(2)
            && !_hud.ShopFilterPressedAt(0)
            && !_hud.ShopFilterPressedAt(1)
            && _hud.ShopVisibleRowCount == blockedCount;
        _hud.PressShopFilter(0);
        tabsOk &= _hud.ShopFilter == string.Empty
            && _hud.ShopFilterPressedAt(0)
            && !_hud.ShopFilterPressedAt(1)
            && !_hud.ShopFilterPressedAt(2)
            && _hud.ShopVisibleRowCount == allCount;

        // filter：逐条核对行显隐（只看 CanBuy / 内容缺失），隐藏行文案与可用性照旧；
        // 非筛选键一律归一为 ""；搜索与筛选按 NameMatched && RowMatchesFilter 叠加。
        bool rowsMatchBaselineOk = true;
        bool FilterCheck(string key, bool expectCanBuy)
        {
            _hud.SetShopFilter(key);
            bool ok = _hud.ShopFilter == key
                && _hud.ShopRowCount == animalTotal
                && _hud.ShopSearchMatchCount == allCount
                && _hud.ShopVisibleRowCount
                    == (expectCanBuy ? canBuyCount : blockedCount);
            for (int i = 0; i < animalTotal; i++)
            {
                bool expected = expectCanBuy
                    ? valid[i] && canBuy[i]
                    : valid[i] && !canBuy[i];
                ok &= _hud.ShopRowVisible(animalIds[i]) == expected;
                rowsMatchBaselineOk &= _hud.ShopBuyEnabled(animalIds[i])
                        == buyEnabledBefore[i]
                    && _hud.ShopRowInfoText(animalIds[i]) == infoBefore[i];
            }

            return ok;
        }

        bool filterOk = FilterCheck("canBuy", true)
            && FilterCheck("blocked", false)
            && rowsMatchBaselineOk;
        _hud.SetShopFilter("invalid");
        filterOk &= _hud.ShopFilter == string.Empty
            && _hud.ShopFilterPressedAt(0)
            && _hud.ShopVisibleRowCount == allCount;
        _hud.SetShopFilter("  ");
        filterOk &= _hud.ShopFilter == string.Empty
            && _hud.ShopFilterPressedAt(0)
            && _hud.ShopVisibleRowCount == allCount;
        _hud.SetShopFilter(null);
        filterOk &= _hud.ShopFilter == string.Empty
            && _hud.ShopFilterPressedAt(0)
            && _hud.ShopVisibleRowCount == allCount;

        string query = string.Empty;
        bool distinguishable = false;
        for (int i = 0; i < animalTotal && !distinguishable; i++)
        {
            string norm = normName[i].Trim();
            for (int len = 1; len <= norm.Length && !distinguishable; len++)
            {
                string candidate = norm.Substring(0, len);
                int hits = NameMatchCount(candidate);
                if (hits > 0 && hits < animalTotal)
                {
                    query = candidate;
                    distinguishable = true;
                }
            }
        }

        for (int i = 0; i < animalTotal && query.Length == 0; i++)
        {
            string norm = normName[i].Trim();
            if (norm.Length == 0)
            {
                continue;
            }

            int hits = NameMatchCount(norm);
            if (hits > 0)
            {
                query = norm;
            }
        }

        bool overlaySkipped = false;
        if (query.Length > 0)
        {
            _hud.SetShopSearch(query);
            _hud.SetShopFilter("blocked");
            int expectedOverlayVisible = 0;
            bool overlayRowsOk = true;
            for (int i = 0; i < animalTotal; i++)
            {
                bool expected = NameHit(i, query) && valid[i] && !canBuy[i];
                if (expected)
                {
                    expectedOverlayVisible++;
                }

                overlayRowsOk &= _hud.ShopRowVisible(animalIds[i]) == expected;
            }

            filterOk &= _hud.ShopSearch == query
                && _hud.ShopSearchMatchCount == NameMatchCount(query)
                && _hud.ShopVisibleRowCount == expectedOverlayVisible
                && _hud.ShopVisibleRowCount == ExpectedVisible(query, "blocked")
                && overlayRowsOk;
            _hud.ClearShopSearch();
        }
        else
        {
            overlaySkipped = true;
        }

        noCommandOk &= NoCommandUnchanged();

        // empty：找现场 0 行档（canBuy 优先，再 blocked）；有空态档时严格断言，无则跳过记注记。
        _hud.ClearShopSearch();
        int zeroTabIndex = -1;
        string zeroTabKey = string.Empty;
        if (animalTotal > 0 && canBuyCount == 0)
        {
            zeroTabIndex = 1;
            zeroTabKey = "canBuy";
        }
        else if (animalTotal > 0 && blockedCount == 0)
        {
            zeroTabIndex = 2;
            zeroTabKey = "blocked";
        }

        bool emptyOk;
        bool actionOk = true;
        if (zeroTabIndex >= 0)
        {
            emptyOk = filterEmptyNode is EmptyState
                && panel is not null
                && filterEmptyNode.GetParent() == panel
                && scroll is not null
                && filterEmptyNode.GetParent() != scroll
                && rows is not null
                && scroll.GetNodeOrNull("EmptyStateFilter") is null
                && rows.GetNodeOrNull("EmptyStateFilter") is null
                && _hud.ShopFilterEmptyText == "这一类还没有条目"
                && _hud.ShopFilterEmptyActionText == "看全部"
                && _hud.ShopFilterEmptyActionNode is not null;
            _hud.SetShopFilter(zeroTabKey);
            bool hiddenRowsOk = true;
            for (int i = 0; i < animalTotal; i++)
            {
                hiddenRowsOk &= !_hud.ShopRowVisible(animalIds[i]);
            }

            emptyOk &= filterEmptyNode is not null
                && filterEmptyNode.Visible
                && filterEmptyNode.IsVisibleInTree()
                && _hud.ShopFilterEmpty
                && _hud.ShopFilterEmptyVisible
                && _hud.ShopVisibleRowCount == 0
                && hiddenRowsOk
                && !_hud.ShopSearchEmpty
                && !_hud.ShopSearchEmptyVisible
                && (searchEmptyNode is null || !searchEmptyNode.Visible)
                && (contentEmptyNode is null || !contentEmptyNode.Visible);
            _hud.SetShopFilter(string.Empty);
            emptyOk &= filterEmptyNode is not null
                && !filterEmptyNode.Visible
                && !_hud.ShopFilterEmpty
                && !_hud.ShopFilterEmptyVisible
                && _hud.ShopVisibleRowCount == allCount;

            _hud.SetShopFilter(zeroTabKey);
            _hud.PressShopFilterEmptyAction();
            actionOk = _hud.ShopFilter == string.Empty
                && _hud.ShopFilterPressedAt(0)
                && !_hud.ShopFilterPressedAt(1)
                && !_hud.ShopFilterPressedAt(2)
                && _hud.ShopVisibleRowCount == allCount
                && !_hud.ShopFilterEmpty
                && !_hud.ShopFilterEmptyVisible;
        }
        else
        {
            emptyOk = true;
            actionOk = true;
            _hud.SetShopFilter("canBuy");
            emptyOk &= !_hud.ShopFilterEmpty && !_hud.ShopFilterEmptyVisible;
            _hud.SetShopFilter("blocked");
            emptyOk &= !_hud.ShopFilterEmpty && !_hud.ShopFilterEmptyVisible;
            _hud.SetShopFilter(string.Empty);
        }

        // counts：标题 / 金币 / 引导三档一致且等于基线；行文案与购买可用性全档不变；
        // 行数恒为内容表条数；金币与逐条已养数整段前后不变。
        bool countsOk = GoldOf(live) == baselineGold;
        string[] allKeys = { string.Empty, "canBuy", "blocked" };
        for (int k = 0; k < allKeys.Length; k++)
        {
            _hud.SetShopFilter(allKeys[k]);
            countsOk &= _hud.ShopFilter == allKeys[k]
                && (title?.Text ?? string.Empty) == baselineTitle
                && (goldLabel?.Text ?? string.Empty) == baselineGoldLabel
                && _hud.ShopGuidanceText == baselineGuidance
                && _hud.ShopGuidanceVisible == baselineGuidanceVisible
                && _hud.ShopRowCount == animalTotal;
            for (int i = 0; i < animalTotal; i++)
            {
                int ownedNow = handles[i] >= 0
                    ? live.Rules.Production.AnimalCount(handles[i])
                    : 0;
                countsOk &= ownedNow == ownedBefore[i]
                    && _hud.ShopBuyEnabled(animalIds[i]) == buyEnabledBefore[i]
                    && _hud.ShopRowInfoText(animalIds[i]) == infoBefore[i];
            }
        }

        noCommandOk &= NoCommandUnchanged();

        // restore：复位筛选 / 关面板再开保持当前档 / 复位回全量可见 / 关闭面板。
        _hud.SetShopFilter("blocked");
        _hud.ResetShopFilter();
        _hud.RefreshShop();
        bool allRowsVisibleOk = true;
        for (int i = 0; i < animalTotal; i++)
        {
            allRowsVisibleOk &= _hud.ShopRowVisible(animalIds[i]);
        }

        bool restoreOk = _hud.ShopFilter == string.Empty
            && _hud.ShopFilterPressedAt(0)
            && !_hud.ShopFilterPressedAt(1)
            && !_hud.ShopFilterPressedAt(2)
            && _hud.ShopVisibleRowCount == allCount
            && _hud.ShopRowCount == animalTotal
            && !_hud.ShopFilterEmpty
            && !_hud.ShopFilterEmptyVisible
            && allRowsVisibleOk
            && _hud.ShopOpen;
        _hud.CloseShop();
        restoreOk &= !_hud.ShopOpen;

        _hud.SetShopFilter("blocked");
        _hud.CloseShop();
        _hud.OpenShop();
        restoreOk &= _hud.ShopFilter == "blocked"
            && _hud.ShopFilterPressedAt(2);
        _hud.SetShopFilter(string.Empty);
        restoreOk &= _hud.ShopFilter == string.Empty
            && _hud.ShopFilterPressedAt(0)
            && _hud.ShopVisibleRowCount == allCount
            && !_hud.ShopFilterEmptyVisible;
        noCommandOk &= NoCommandUnchanged();

        _hud.SetShopFilter(string.Empty);
        _hud.ClearShopSearch();
        _hud.RefreshShop();
        _hud.CloseShop();
        noCommandOk &= NoCommandUnchanged();

        _simHost.AnimalBought -= OnAnimalBought;
        _hud.BuyAnimalRequested -= onHudBuyAnimal;
        _hud.ShopRequested -= onHudShop;
        if (shopPanelNode is not null)
        {
            shopPanelNode.BuyRequested -= onPanelBuy;
            shopPanelNode.AnimalDetailRequested -= onPanelDetail;
            shopPanelNode.CloseRequested -= onPanelClose;
            shopPanelNode.NextStepRequested -= onPanelNextStep;
        }

        bool ok = fieldOk
            && tabsOk
            && filterOk
            && emptyOk
            && actionOk
            && countsOk
            && noCommandOk
            && restoreOk;
        report = "shopFilter: field=" + fieldOk
            + " tabs=" + tabsOk
            + " filter=" + filterOk
            + " empty=" + emptyOk
            + " action=" + actionOk
            + " counts=" + countsOk
            + " noCommand=" + noCommandOk
            + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        if (zeroTabIndex < 0)
        {
            report += animalTotal == 0
                ? "shopFilterNote: content-empty skipped (content Animals empty)\n"
                : "shopFilterNote: empty=none skipped\n";
        }

        if (overlaySkipped)
        {
            report += "shopFilterNote: overlay skipped (no animal name)\n";
        }

        return ok;
    }

    /// <summary>smoke 同步布局夹具：只触发容器排序与最小尺寸，不改生产几何。</summary>
    private void SettleShopFilterLayoutForSmoke()
    {
        Control? safe = _hud.GetNodeOrNull<Control>("SafeMargin");
        Control? vbox = _hud.GetNodeOrNull<Control>("SafeMargin/VBox");
        Control? infoSlot = vbox?.GetNodeOrNull<Control>("InfoSlot");
        Control? panel = infoSlot?.GetNodeOrNull<Control>("ShopPanel");
        Control? shopVBox = panel?.GetNodeOrNull<Control>("ShopVBox");
        Control? header = shopVBox?.GetNodeOrNull<Control>("HeaderRow");
        Control? searchRow = shopVBox?.GetNodeOrNull<Control>("ShopSearchRow");
        Control? searchEdit = searchRow?.GetNodeOrNull<Control>("ShopSearchEdit");
        Control? searchClear = searchRow?.GetNodeOrNull<Control>("ShopSearchClearButton");
        Control? filterRow = shopVBox?.GetNodeOrNull<Control>("ShopFilterRow");
        Control? scroll = shopVBox?.GetNodeOrNull<Control>("ShopScroll");
        Control? rows = scroll?.GetNodeOrNull<Control>("ShopRows");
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

        searchEdit?.UpdateMinimumSize();
        searchClear?.UpdateMinimumSize();
        searchRow?.UpdateMinimumSize();
        filterRow?.UpdateMinimumSize();
        safe?.Notification((int)Container.NotificationSortChildren);
        vbox?.Notification((int)Container.NotificationSortChildren);
        infoSlot?.Notification((int)Container.NotificationSortChildren);
        panel?.Notification((int)Container.NotificationSortChildren);
        shopVBox?.Notification((int)Container.NotificationSortChildren);
        header?.Notification((int)Container.NotificationSortChildren);
        searchRow?.Notification((int)Container.NotificationSortChildren);
        filterRow?.Notification((int)Container.NotificationSortChildren);
        scroll?.Notification((int)Container.NotificationSortChildren);
        rows?.Notification((int)Container.NotificationSortChildren);
        filterRow?.UpdateMinimumSize();
        shopVBox?.UpdateMinimumSize();
        panel?.UpdateMinimumSize();
    }
}
