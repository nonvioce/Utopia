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
    /// 第 108 项 smoke：商店（动物）面板名称搜索框（按 AnimalDef.Name 归一化子串匹配 /
    /// 搜索空态 / 清除 / 零命令副作用）。期望值全部从现场 live.Content.Animals 名称与
    /// live.Rules.Production.AnimalCount 逐条现算，不写死条数与名称；
    /// 整段零命令、不发购买/详情/关闭/下一步与商店请求信号，不改金币、实体、已养数、
    /// 行口径（标题 / 金币 / 引导 / 详情可用性）与存档。
    /// </summary>
    private bool RunShopSearchSmoke(ISimulation live, out string report)
    {
        const string panelPath = "SafeMargin/VBox/InfoSlot/ShopPanel";
        const string vboxPath = panelPath + "/ShopVBox";
        const string headerPath = vboxPath + "/HeaderRow";
        const string titlePath = headerPath + "/ShopTitle";
        const string goldPath = headerPath + "/ShopGoldLabel";
        const string scrollPath = vboxPath + "/ShopScroll";
        const string rowsPath = scrollPath + "/ShopRows";
        const string searchEmptyPath = panelPath + "/EmptyStateSearch";

        IContentTable<AnimalDef> animals = live.Content.Animals;
        int animalTotal = animals.Count;

        var animalIds = new string[animalTotal];
        var animalNames = new string[animalTotal];
        var normName = new string[animalTotal];
        var handles = new int[animalTotal];
        for (int i = 0; i < animalTotal; i++)
        {
            animalIds[i] = animals[i].Id;
            animalNames[i] = animals[i].Name ?? string.Empty;
            normName[i] = animalNames[i].ToLowerInvariant();
            handles[i] = animals.TryGetHandle(animalIds[i], out int handle) ? handle : -1;
        }

        bool Matched(int i, string normalizedQuery) =>
            normalizedQuery.Length == 0
            || animalNames[i].ToLowerInvariant()
                .Contains(normalizedQuery, StringComparison.Ordinal);

        int MatchCount(string normalizedQuery)
        {
            int count = 0;
            for (int i = 0; i < animalTotal; i++)
            {
                if (Matched(i, normalizedQuery))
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

        _hud.CloseShop();
        _hud.OpenShop();
        _hud.ClearShopSearch();
        _hud.RefreshShop();
        SettleShopSearchLayoutForSmoke();
        _hud.RefreshShop();

        Control? panel = _hud.GetNodeOrNull<Control>(panelPath);
        Control? vbox = _hud.GetNodeOrNull<Control>(vboxPath);
        Control? header = _hud.GetNodeOrNull<Control>(headerPath);
        Control? scroll = _hud.GetNodeOrNull<Control>(scrollPath);
        Control? rows = _hud.GetNodeOrNull<Control>(rowsPath);
        Label title = _hud.GetNode<Label>(titlePath);
        Label goldLabel = _hud.GetNode<Label>(goldPath);
        Control? searchRowNode = _hud.GetNodeOrNull<Control>(vboxPath + "/ShopSearchRow");
        Control? searchEditNode =
            _hud.GetNodeOrNull<Control>(vboxPath + "/ShopSearchRow/ShopSearchEdit");
        Control? searchClearNode =
            _hud.GetNodeOrNull<Control>(vboxPath + "/ShopSearchRow/ShopSearchClearButton");
        HBoxContainer? searchRow = _hud.ShopSearchRowNode;
        LineEdit? searchEdit = _hud.ShopSearchFieldNode;
        Button? searchClear = _hud.ShopSearchClearButtonNode;
        Control? searchEmptyNode = _hud.GetNodeOrNull<Control>(searchEmptyPath);
        Control? contentEmptyNode = _hud.GetNodeOrNull<Control>(rowsPath + "/EmptyState");

        var ownedBefore = new int[animalTotal];
        var detailBefore = new bool[animalTotal];
        for (int i = 0; i < animalTotal; i++)
        {
            ownedBefore[i] = handles[i] >= 0
                ? live.Rules.Production.AnimalCount(handles[i])
                : 0;
            detailBefore[i] = _hud.AnimalDetailEnabled(animalIds[i]);
        }

        long baselineGold = GoldOf(live);
        int baselineAnimals = live.World.Count<Animal>();
        string baselineTitle = title.Text;
        string baselineGoldLabel = goldLabel.Text;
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
                || title.Text != baselineTitle
                || goldLabel.Text != baselineGoldLabel)
            {
                return false;
            }

            for (int i = 0; i < animalTotal; i++)
            {
                int ownedNow = handles[i] >= 0
                    ? live.Rules.Production.AnimalCount(handles[i])
                    : 0;
                if (ownedNow != ownedBefore[i]
                    || _hud.AnimalDetailEnabled(animalIds[i]) != detailBefore[i])
                {
                    return false;
                }
            }

            return true;
        }

        bool noCommandOk = NoCommandUnchanged();

        // field：搜索行位于 HeaderRow 与 ShopScroll 之间；输入框 56 高 + 清除按钮 88×56；
        // 默认空搜索全量可见、搜索空态隐藏、EmptyStateSearch 挂 ShopPanel 自身。
        Rect2 panelRect = panel?.GetGlobalRect() ?? default;
        bool InsidePanel(Rect2 inner) =>
            inner.Position.X >= panelRect.Position.X - 0.5f
            && inner.Position.Y >= panelRect.Position.Y - 0.5f
            && inner.End.X <= panelRect.End.X + 0.5f
            && inner.End.Y <= panelRect.End.Y + 0.5f;
        bool OverlapBeyondHalf(Rect2 a, Rect2 b) =>
            MathF.Min(a.End.X, b.End.X) - MathF.Max(a.Position.X, b.Position.X) > 0.5f
            && MathF.Min(a.End.Y, b.End.Y) - MathF.Max(a.Position.Y, b.Position.Y) > 0.5f;
        Rect2 searchRowRect = searchRow?.GetGlobalRect() ?? default;
        Rect2 searchEditRect = searchEdit?.GetGlobalRect() ?? default;
        Rect2 searchClearRect = searchClear?.GetGlobalRect() ?? default;

        bool defaultStateOk = _hud.ShopSearch == string.Empty
            && _hud.ShopSearchText == string.Empty
            && searchEdit is not null
            && searchEdit.Text == string.Empty
            && _hud.ShopSearchMatchCount == animalTotal
            && _hud.ShopVisibleRowCount == animalTotal
            && _hud.ShopRowCount == animalTotal
            && !_hud.ShopSearchEmpty
            && !_hud.ShopSearchEmptyVisible
            && _hud.ShopSearchEmptyActionNode is not null
            && _hud.ShopSearchEmptyActionNode.Name == "Action"
            && _hud.ShopSearchEmptyText == "没有匹配的条目"
            && _hud.ShopSearchEmptyActionText == "清除搜索";
        bool defaultRowsOk = true;
        for (int i = 0; i < animalTotal; i++)
        {
            defaultRowsOk &= _hud.ShopRowVisible(animalIds[i]);
        }

        bool fieldOk = searchRow is HBoxContainer
            && searchRow == searchRowNode
            && searchRow == _hud.ShopSearchRowNode
            && vbox is not null
            && searchRow.GetParent() == vbox
            && searchRow.GetChildCount() == 2
            && searchEdit is not null
            && searchClear is not null
            && searchEdit == searchEditNode
            && searchClear == searchClearNode
            && searchEdit == _hud.ShopSearchFieldNode
            && searchClear == _hud.ShopSearchClearButtonNode
            && searchEdit.GetParent() == searchRow
            && searchClear.GetParent() == searchRow
            && searchEdit.PlaceholderText == "搜索名称"
            && searchEdit.ClearButtonEnabled
            && searchEdit.Size.Y >= 56f - 0.5f
            && searchClear is TouchTarget
            && searchClear.Text == "清除"
            && searchClear.Size.X >= 88f - 0.5f
            && searchClear.Size.Y >= 56f - 0.5f
            && InsidePanel(searchRowRect)
            && InsidePanel(searchEditRect)
            && InsidePanel(searchClearRect)
            && !OverlapBeyondHalf(searchEditRect, searchClearRect)
            && header is not null
            && scroll is not null
            && header.GetIndex() < searchRow.GetIndex()
            && searchRow.GetIndex() < scroll.GetIndex()
            && panel is not null
            && Mathf.Abs(panelRect.Size.Y - 388f) <= 1f
            && searchEmptyNode is EmptyState
            && searchEmptyNode.GetParent() == panel
            && scroll.GetNodeOrNull("EmptyStateSearch") is null
            && rows is not null
            && rows.GetNodeOrNull("EmptyStateSearch") is null
            && defaultStateOk
            && defaultRowsOk;

        // 现场取归一后名称子串：优先 0 < 命中数 < 全表，退化取整串保证至少 1 条命中。
        string query = string.Empty;
        int queryHits = 0;
        bool distinguishable = false;
        for (int i = 0; i < animalTotal && !distinguishable; i++)
        {
            string norm = normName[i].Trim();
            for (int len = 1; len <= norm.Length && !distinguishable; len++)
            {
                string candidate = norm.Substring(0, len);
                int hits = MatchCount(candidate);
                if (hits > 0 && hits < animalTotal)
                {
                    query = candidate;
                    queryHits = hits;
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

            int hits = MatchCount(norm);
            if (hits > 0)
            {
                query = norm;
                queryHits = hits;
            }
        }

        // narrow：只按 Name 匹配，行数不变；命中行可见、未命中行隐藏。
        bool narrowOk = true;
        bool narrowSkipped = false;
        if (distinguishable)
        {
            _hud.SetShopSearch(query);
            bool narrowRowsOk = true;
            for (int i = 0; i < animalTotal; i++)
            {
                narrowRowsOk &= _hud.ShopRowVisible(animalIds[i]) == Matched(i, query);
            }

            narrowOk &= _hud.ShopSearch == query
                && _hud.ShopSearchText == query
                && _hud.ShopSearchMatchCount == queryHits
                && _hud.ShopVisibleRowCount == queryHits
                && narrowRowsOk
                && _hud.ShopRowCount == animalTotal
                && !_hud.ShopSearchEmpty
                && !_hud.ShopSearchEmptyVisible;
        }
        else
        {
            narrowSkipped = true;
        }

        noCommandOk &= NoCommandUnchanged();

        // normalize：两侧去空白 + 小写；纯空白不过滤；无命中词与空串/清空复位。
        bool normalizeOk = true;
        if (query.Length > 0)
        {
            string spaced = "  " + query + "  ";
            _hud.SetShopSearch(spaced);
            normalizeOk &= _hud.ShopSearch == query
                && _hud.ShopSearchText == spaced
                && _hud.ShopSearchMatchCount == queryHits
                && _hud.ShopVisibleRowCount == queryHits;
        }

        _hud.SetShopSearch("ZZ-NoSuchAnimal-zz");
        normalizeOk &= _hud.ShopSearch == "zz-nosuchanimal-zz"
            && _hud.ShopSearchMatchCount == 0
            && _hud.ShopVisibleRowCount == 0;
        _hud.SetShopSearch("   ");
        normalizeOk &= _hud.ShopSearch == string.Empty
            && _hud.ShopSearchMatchCount == animalTotal
            && _hud.ShopVisibleRowCount == animalTotal;
        _hud.SetShopSearch(null!);
        normalizeOk &= _hud.ShopSearch == string.Empty
            && _hud.ShopVisibleRowCount == animalTotal;
        _hud.ClearShopSearch();
        normalizeOk &= _hud.ShopSearch == string.Empty
            && _hud.ShopSearchText == string.Empty
            && _hud.ShopVisibleRowCount == animalTotal;
        noCommandOk &= NoCommandUnchanged();

        // empty：无命中显示搜索空态；节点挂 ShopPanel 自身、绝不进 ShopScroll / ShopRows；
        // 内容空（行内 EmptyState）与搜索空互斥。
        bool emptyOk = true;
        bool contentEmptySkipped = false;
        if (animalTotal > 0)
        {
            _hud.SetShopSearch("zz-nosuchanimal-zz");
            bool hiddenRowsOk = true;
            for (int i = 0; i < animalTotal; i++)
            {
                hiddenRowsOk &= !_hud.ShopRowVisible(animalIds[i]);
            }

            emptyOk = _hud.ShopSearch == "zz-nosuchanimal-zz"
                && _hud.ShopSearchMatchCount == 0
                && _hud.ShopVisibleRowCount == 0
                && _hud.ShopRowCount == animalTotal
                && hiddenRowsOk
                && _hud.ShopSearchEmpty
                && _hud.ShopSearchEmptyVisible
                && _hud.ShopSearchEmptyText == "没有匹配的条目"
                && _hud.ShopSearchEmptyActionText == "清除搜索"
                && _hud.ShopSearchEmptyActionNode is not null
                && _hud.ShopSearchEmptyActionNode.Name == "Action"
                && searchEmptyNode is EmptyState
                && panel is not null
                && searchEmptyNode.GetParent() == panel
                && scroll is not null
                && scroll.GetNodeOrNull("EmptyStateSearch") is null
                && rows is not null
                && rows.GetNodeOrNull("EmptyStateSearch") is null
                && searchEmptyNode.Visible
                && searchEmptyNode.IsVisibleInTree()
                && contentEmptyNode is EmptyState
                && !contentEmptyNode.Visible;
        }
        else
        {
            contentEmptySkipped = true;
        }

        _hud.ClearShopSearch();
        emptyOk &= _hud.ShopSearch == string.Empty
            && _hud.ShopVisibleRowCount == animalTotal
            && !_hud.ShopSearchEmpty
            && !_hud.ShopSearchEmptyVisible;
        noCommandOk &= NoCommandUnchanged();

        // clear：走搜索清除按钮真实 Pressed 信号链与搜索空态 Action 真实信号链复位。
        bool clearOk = true;
        if (query.Length > 0)
        {
            _hud.SetShopSearch(query);
            _hud.PressShopSearchClear();
            clearOk &= _hud.ShopSearch == string.Empty
                && _hud.ShopSearchText == string.Empty
                && _hud.ShopSearchMatchCount == animalTotal
                && _hud.ShopVisibleRowCount == animalTotal
                && !_hud.ShopSearchEmpty
                && !_hud.ShopSearchEmptyVisible;
        }

        _hud.SetShopSearch("zz-nosuchanimal-zz");
        Button? emptyAction = _hud.ShopSearchEmptyActionNode;
        emptyAction?.EmitSignal(Button.SignalName.Pressed);
        clearOk &= emptyAction is not null
            && _hud.ShopSearch == string.Empty
            && _hud.ShopSearchText == string.Empty
            && _hud.ShopSearchMatchCount == animalTotal
            && _hud.ShopVisibleRowCount == animalTotal
            && !_hud.ShopSearchEmpty
            && !_hud.ShopSearchEmptyVisible;
        noCommandOk &= NoCommandUnchanged();

        // restore：清搜索 + 刷新并收面板；关面板再开保持当前词，再清除收尾。
        string restoreQuery = query.Length > 0 ? query : "zz-nosuchanimal-zz";
        _hud.SetShopSearch(restoreQuery);
        _hud.ClearShopSearch();
        _hud.RefreshShop();
        bool allRowsVisibleOk = true;
        for (int i = 0; i < animalTotal; i++)
        {
            allRowsVisibleOk &= _hud.ShopRowVisible(animalIds[i]);
        }

        bool restoreOk = _hud.ShopSearch == string.Empty
            && _hud.ShopSearchText == string.Empty
            && _hud.ShopVisibleRowCount == animalTotal
            && _hud.ShopSearchMatchCount == animalTotal
            && _hud.ShopRowCount == animalTotal
            && !_hud.ShopSearchEmpty
            && !_hud.ShopSearchEmptyVisible
            && allRowsVisibleOk
            && _hud.ShopOpen;
        _hud.CloseShop();
        restoreOk &= !_hud.ShopOpen;

        _hud.SetShopSearch(restoreQuery);
        _hud.CloseShop();
        _hud.OpenShop();
        restoreOk &= _hud.ShopSearch == restoreQuery
            && _hud.ShopSearchText == restoreQuery;
        _hud.ClearShopSearch();
        restoreOk &= _hud.ShopSearch == string.Empty
            && _hud.ShopSearchText == string.Empty
            && _hud.ShopVisibleRowCount == animalTotal
            && !_hud.ShopSearchEmptyVisible;
        noCommandOk &= NoCommandUnchanged();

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
            && narrowOk
            && normalizeOk
            && emptyOk
            && clearOk
            && noCommandOk
            && restoreOk;
        report = "shopSearch: field=" + fieldOk
            + " narrow=" + narrowOk
            + " normalize=" + normalizeOk
            + " empty=" + emptyOk
            + " clear=" + clearOk
            + " noCommand=" + noCommandOk
            + " restore=" + restoreOk
            + " ok=" + ok + "\n";
        if (narrowSkipped)
        {
            report += "shopSearchNote: narrow skipped ("
                + (query.Length == 0 ? "no animal name" : "no distinguishing substring")
                + ")\n";
        }

        if (contentEmptySkipped)
        {
            report += "shopSearchNote: content-empty skipped (content Animals empty)\n";
        }

        return ok;
    }

    /// <summary>smoke 同步布局夹具：只触发容器排序与最小尺寸，不改生产几何。</summary>
    private void SettleShopSearchLayoutForSmoke()
    {
        Control? safe = _hud.GetNodeOrNull<Control>("SafeMargin");
        Control? vbox = _hud.GetNodeOrNull<Control>("SafeMargin/VBox");
        Control? infoSlot = vbox?.GetNodeOrNull<Control>("InfoSlot");
        Control? panel = infoSlot?.GetNodeOrNull<Control>("ShopPanel");
        Control? shopVBox = panel?.GetNodeOrNull<Control>("ShopVBox");
        Control? header = shopVBox?.GetNodeOrNull<Control>("HeaderRow");
        Control? searchRow = shopVBox?.GetNodeOrNull<Control>("ShopSearchRow");
        Control? scroll = shopVBox?.GetNodeOrNull<Control>("ShopScroll");
        Control? rows = scroll?.GetNodeOrNull<Control>("ShopRows");
        Control? searchEdit = searchRow?.GetNodeOrNull<Control>("ShopSearchEdit");
        Control? searchClear = searchRow?.GetNodeOrNull<Control>("ShopSearchClearButton");
        searchEdit?.UpdateMinimumSize();
        searchClear?.UpdateMinimumSize();
        searchRow?.UpdateMinimumSize();
        safe?.Notification((int)Container.NotificationSortChildren);
        vbox?.Notification((int)Container.NotificationSortChildren);
        infoSlot?.Notification((int)Container.NotificationSortChildren);
        panel?.Notification((int)Container.NotificationSortChildren);
        shopVBox?.Notification((int)Container.NotificationSortChildren);
        header?.Notification((int)Container.NotificationSortChildren);
        searchRow?.Notification((int)Container.NotificationSortChildren);
        scroll?.Notification((int)Container.NotificationSortChildren);
        rows?.Notification((int)Container.NotificationSortChildren);
        searchRow?.UpdateMinimumSize();
        shopVBox?.UpdateMinimumSize();
        panel?.UpdateMinimumSize();
    }
}
