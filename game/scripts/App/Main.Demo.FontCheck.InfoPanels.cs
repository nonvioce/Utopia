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

    private async Task<bool> CheckInfoPanelsAsync(ISimulation sim, StringBuilder report, Vector2 viewport)
    {
        bool ok = true;
        bool shopSearchOk = true;
        bool shopFilterOk = true;
        bool shopSortOk = true;
        Rect2 shopFilterRowRect = default;
        Rect2 shopSortRect = default;
        bool requestSortOk = true;
        Rect2 requestSortRect = default;
        int shopFilterCanBuyCount = 0;
        Control actionBar = _hud.GetNode<Control>("SafeMargin/VBox/ActionBar");
        Control topBar = _hud.GetNode<Control>("SafeMargin/VBox/TopBar");
        float topBarBottom = topBar.GlobalPosition.Y + topBar.Size.Y;
        // 商店面板：与信息面板同一停靠位，底边不得压到操作栏；每行都来自 Content.Animals。
        // OpenPanel 会滑入 0.15s，必须等落位后再量，否则量到的是动画中途。
        _hud.OpenShop();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control shopPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/ShopPanel");
        Rect2 shopRect = shopPanel.GetGlobalRect();
        bool shopFits = shopPanel.Visible
            && shopRect.Size.Y > 0f
            && Mathf.Abs(shopRect.Size.Y - 452f) <= 1f
            && shopRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && _hud.ShopRowCount == sim.Content.Animals.Count;

        // 第 108/109 项：商店搜索行与状态筛选行位于 HeaderRow 与 ShopScroll 之间，
        // 面板高 452（324+56+8+56+8）；默认空搜索全量、现场按 AnimalDef.Name 现算命中、
        // 无命中出搜索空态并可一键清除；三档布局下面板与搜索行 / 筛选行都不出屏。
        _hud.ClearShopSearch();
        _hud.RefreshShop();
        Control shopHeader = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/ShopPanel/ShopVBox/HeaderRow");
        Control shopGoldLabel = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/ShopPanel/ShopVBox/HeaderRow/ShopGoldLabel");
        Control shopSortButton = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/ShopPanel/ShopVBox/HeaderRow/ShopSortButton");
        Control shopCloseButton = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/ShopPanel/ShopVBox/HeaderRow/ShopCloseButton");
        Control shopScroll = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/ShopPanel/ShopVBox/ShopScroll");
        Control shopSearchRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/ShopPanel/ShopVBox/ShopSearchRow");
        Control shopSearchEditNode = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/ShopPanel/ShopVBox/ShopSearchRow/ShopSearchEdit");
        Control shopSearchClearNode = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/ShopPanel/ShopVBox/ShopSearchRow/ShopSearchClearButton");
        Control shopSearchEmptyNode = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/ShopPanel/EmptyStateSearch");
        Rect2 shopHeaderRect = shopHeader.GetGlobalRect();
        Rect2 shopScrollRect = shopScroll.GetGlobalRect();
        Rect2 shopSearchRowRect = shopSearchRow.GetGlobalRect();
        Rect2 shopSearchEditRect = shopSearchEditNode.GetGlobalRect();
        Rect2 shopSearchClearRect = shopSearchClearNode.GetGlobalRect();
        bool InsideShopRect(Rect2 inner) =>
            inner.Position.X >= shopRect.Position.X - 0.5f
            && inner.Position.Y >= shopRect.Position.Y - 0.5f
            && inner.End.X <= shopRect.End.X + 0.5f
            && inner.End.Y <= shopRect.End.Y + 0.5f;
        bool ShopOverlapBeyondHalf(Rect2 a, Rect2 b) =>
            Mathf.Min(a.End.X, b.End.X) - Mathf.Max(a.Position.X, b.Position.X) > 0.5f
            && Mathf.Min(a.End.Y, b.End.Y) - Mathf.Max(a.Position.Y, b.Position.Y) > 0.5f;
        int shopAnimalTotal = sim.Content.Animals.Count;
        shopSearchOk = shopPanel.Visible
            && shopRect.Size.Y > 0f
            && Mathf.Abs(shopRect.Size.Y - 452f) <= 1f
            && shopRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && shopRect.Position.X >= -0.5f
            && shopRect.End.X <= viewport.X + 0.5f
            && shopSearchRow is HBoxContainer
            && shopSearchRow.Visible
            && shopSearchRow.IsVisibleInTree()
            && shopHeader.Visible
            && shopScroll.Visible
            && shopSearchRow.GetParent() == shopHeader.GetParent()
            && shopHeader.GetIndex() < shopSearchRow.GetIndex()
            && shopSearchRow.GetIndex() < shopScroll.GetIndex()
            && shopSearchRowRect.Size.X > 0f
            && shopSearchRowRect.Size.Y > 0f
            && shopHeaderRect.End.Y <= shopSearchRowRect.Position.Y + 0.5f
            && shopSearchRowRect.End.Y <= shopScrollRect.Position.Y + 0.5f
            && InsideShopRect(shopSearchRowRect)
            && shopSearchEditNode is LineEdit shopSearchEdit
            && shopSearchEdit.Visible
            && shopSearchEdit.IsVisibleInTree()
            && shopSearchEdit.PlaceholderText == "搜索名称"
            && shopSearchEdit.ClearButtonEnabled
            && shopSearchEdit.GetParent() == shopSearchRow
            && shopSearchEditRect.Size.X > 0f
            && shopSearchEditRect.Size.Y >= 56f - 0.5f
            && InsideShopRect(shopSearchEditRect)
            && shopSearchClearNode is Button shopSearchClear
            && shopSearchClear is TouchTarget
            && shopSearchClear.Visible
            && shopSearchClear.IsVisibleInTree()
            && shopSearchClear.Text == "清除"
            && shopSearchClear.GetParent() == shopSearchRow
            && shopSearchClearRect.Size.X >= 88f - 0.5f
            && shopSearchClearRect.Size.Y >= 56f - 0.5f
            && InsideShopRect(shopSearchClearRect)
            && !ShopOverlapBeyondHalf(shopSearchEditRect, shopSearchClearRect)
            && _hud.ShopSearch == string.Empty
            && _hud.ShopSearchText == string.Empty
            && _hud.ShopSearchMatchCount == shopAnimalTotal
            && _hud.ShopVisibleRowCount == shopAnimalTotal
            && !_hud.ShopSearchEmpty
            && !_hud.ShopSearchEmptyVisible
            && shopSearchEmptyNode is EmptyState shopSearchEmpty
            && shopSearchEmpty.GetParent() == shopPanel
            && !shopSearchEmpty.Visible
            && shopSearchEmpty.MessageText == "没有匹配的条目"
            && shopSearchEmpty.ActionText == "清除搜索";

        var shopNormNames = new string[shopAnimalTotal];
        for (int h = 0; h < shopAnimalTotal; h++)
        {
            shopNormNames[h] = (sim.Content.Animals[h].Name ?? string.Empty).ToLowerInvariant();
        }

        bool ShopNameMatches(string? name, string normalizedQuery) =>
            normalizedQuery.Length == 0
            || (name ?? string.Empty).ToLowerInvariant()
                .Contains(normalizedQuery, StringComparison.Ordinal);

        int CountShopSearchHits(string normalizedQuery)
        {
            int hits = 0;
            for (int h = 0; h < shopNormNames.Length; h++)
            {
                if (ShopNameMatches(sim.Content.Animals[h].Name, normalizedQuery))
                {
                    hits++;
                }
            }

            return hits;
        }

        string shopSearchQuery = string.Empty;
        int shopSearchQueryHits = 0;
        for (int h = 0; h < shopNormNames.Length && shopSearchQuery.Length == 0; h++)
        {
            string norm = shopNormNames[h].Trim();
            for (int len = 1; len <= norm.Length && shopSearchQuery.Length == 0; len++)
            {
                string candidate = norm.Substring(0, len);
                int hits = CountShopSearchHits(candidate);
                if (hits > 0 && hits < shopAnimalTotal)
                {
                    shopSearchQuery = candidate;
                    shopSearchQueryHits = hits;
                }
            }
        }

        for (int h = 0; h < shopNormNames.Length && shopSearchQuery.Length == 0; h++)
        {
            string norm = shopNormNames[h].Trim();
            if (norm.Length == 0)
            {
                continue;
            }

            int hits = CountShopSearchHits(norm);
            if (hits > 0)
            {
                shopSearchQuery = norm;
                shopSearchQueryHits = hits;
            }
        }

        if (shopSearchQuery.Length > 0)
        {
            _hud.SetShopSearch(shopSearchQuery);
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            shopSearchOk &= _hud.ShopSearch == shopSearchQuery
                && _hud.ShopSearchMatchCount == shopSearchQueryHits
                && _hud.ShopVisibleRowCount == shopSearchQueryHits
                && _hud.ShopSearchEmptyVisible == (shopSearchQueryHits == 0);
            _hud.SetShopSearch("zz-nosuchanimal-zz");
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            shopSearchOk &= _hud.ShopSearch == "zz-nosuchanimal-zz"
                && _hud.ShopSearchEmpty
                && _hud.ShopSearchEmptyVisible
                && _hud.ShopVisibleRowCount == 0
                && _hud.ShopSearchMatchCount == 0
                && _hud.ShopSearchEmptyText == "没有匹配的条目"
                && _hud.ShopSearchEmptyActionText == "清除搜索";
            _hud.PressShopSearchClear();
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            shopSearchOk &= _hud.ShopSearch == string.Empty
                && _hud.ShopSearchText == string.Empty
                && _hud.ShopVisibleRowCount == shopAnimalTotal
                && !_hud.ShopSearchEmptyVisible;
        }

        // 第 109 项：商店状态筛选行（全部/可买/不可买）位于搜索行与滚动区之间，面板高 452；
        // 状态只读 _simHost.ValidateBuyAnimal(id).IsSuccess 现算，与行内「购买」按钮同一判定；
        // 三档切换只改行根节点可见性，隐藏行照算，空态优先级 内容空 > 搜索空 > 筛选空。
        _hud.SetShopFilter(string.Empty);
        _hud.ClearShopSearch();
        _hud.RefreshShop();
        Control shopFilterRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/ShopPanel/ShopVBox/ShopFilterRow");
        Control shopFilterButton0 = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/ShopPanel/ShopVBox/ShopFilterRow/ShopFilterButton0");
        Control shopFilterButton1 = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/ShopPanel/ShopVBox/ShopFilterRow/ShopFilterButton1");
        Control shopFilterButton2 = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/ShopPanel/ShopVBox/ShopFilterRow/ShopFilterButton2");
        Control shopFilterEmptyNode = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/ShopPanel/EmptyStateFilter");
        shopFilterRowRect = shopFilterRow.GetGlobalRect();
        Control[] shopFilterButtonNodes =
        {
            shopFilterButton0, shopFilterButton1, shopFilterButton2,
        };
        string[] shopFilterButtonLabels = { "全部", "可买", "不可买" };
        float[] shopFilterButtonWidths = { 88f, 120f, 144f };
        var shopFilterButtonRects = new Rect2[3];
        for (int f = 0; f < 3; f++)
        {
            shopFilterButtonRects[f] = shopFilterButtonNodes[f].GetGlobalRect();
        }

        ButtonGroup? shopFilterGroup = (shopFilterButton0 as Button)?.ButtonGroup;
        bool shopFilterButtonsOk = shopFilterGroup is not null;
        for (int f = 0; f < 3; f++)
        {
            if (shopFilterButtonNodes[f] is not TouchTarget shopFilterButton)
            {
                shopFilterButtonsOk = false;
                continue;
            }

            shopFilterButtonsOk &= shopFilterButton.ToggleMode
                && shopFilterButton.ButtonGroup == shopFilterGroup
                && shopFilterButton.Visible
                && shopFilterButton.IsVisibleInTree()
                && shopFilterButton.Text == shopFilterButtonLabels[f]
                && shopFilterButton.GetParent() == shopFilterRow
                && shopFilterButton.Size.X >= shopFilterButtonWidths[f] - 0.5f
                && shopFilterButton.Size.Y >= 56f - 0.5f
                && InsideShopRect(shopFilterButtonRects[f]);
        }

        shopFilterButtonsOk &=
            !ShopOverlapBeyondHalf(shopFilterButtonRects[0], shopFilterButtonRects[1])
            && !ShopOverlapBeyondHalf(shopFilterButtonRects[0], shopFilterButtonRects[2])
            && !ShopOverlapBeyondHalf(shopFilterButtonRects[1], shopFilterButtonRects[2]);
        bool shopFilterEmptyDefaultOk = shopFilterEmptyNode is EmptyState shopFilterEmptyState
            && shopFilterEmptyState.GetParent() == shopPanel
            && !shopFilterEmptyState.Visible
            && shopFilterEmptyState.MessageText == "这一类还没有条目"
            && shopFilterEmptyState.ActionText == "看全部";

        var shopFilterValid = new bool[shopAnimalTotal];
        var shopFilterCanBuy = new bool[shopAnimalTotal];
        int shopFilterBlockedCount = 0;
        shopFilterCanBuyCount = 0;
        for (int h = 0; h < shopAnimalTotal; h++)
        {
            string animalId = sim.Content.Animals[h].Id;
            shopFilterValid[h] = sim.Content.Animals.TryGet(
                    animalId,
                    out AnimalDef? shopAnimalDef,
                    out _)
                && shopAnimalDef is not null;
            shopFilterCanBuy[h] = shopFilterValid[h]
                && _simHost.ValidateBuyAnimal(animalId).IsSuccess;
            if (shopFilterCanBuy[h])
            {
                shopFilterCanBuyCount++;
            }
            else if (shopFilterValid[h])
            {
                shopFilterBlockedCount++;
            }
        }

        shopFilterOk = shopPanel.Visible
            && shopRect.Size.Y > 0f
            && Mathf.Abs(shopRect.Size.Y - 452f) <= 1f
            && shopRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && shopRect.Position.X >= -0.5f
            && shopRect.End.X <= viewport.X + 0.5f
            && shopFilterRow is HBoxContainer
            && shopFilterRow.Visible
            && shopFilterRow.IsVisibleInTree()
            && shopFilterRow.GetParent() == shopHeader.GetParent()
            && shopFilterRow.GetChildCount() == 3
            && shopFilterRowRect.Size.X > 0f
            && shopFilterRowRect.Size.Y > 0f
            && InsideShopRect(shopFilterRowRect)
            && shopSearchRowRect.End.Y <= shopFilterRowRect.Position.Y + 0.5f
            && shopFilterRowRect.End.Y <= shopScrollRect.Position.Y + 0.5f
            && shopHeader.GetIndex() < shopSearchRow.GetIndex()
            && shopSearchRow.GetIndex() < shopFilterRow.GetIndex()
            && shopFilterRow.GetIndex() < shopScroll.GetIndex()
            && shopFilterButtonsOk
            && _hud.ShopFilter == string.Empty
            && _hud.ShopFilterPressedAt(0)
            && !_hud.ShopFilterPressedAt(1)
            && !_hud.ShopFilterPressedAt(2)
            && _hud.ShopVisibleRowCount == shopAnimalTotal
            && !_hud.ShopFilterEmptyVisible
            && shopFilterEmptyDefaultOk;

        _hud.PressShopFilter(1);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        shopFilterOk &= _hud.ShopFilter == "canBuy"
            && _hud.ShopFilterPressedAt(1)
            && !_hud.ShopFilterPressedAt(0)
            && !_hud.ShopFilterPressedAt(2)
            && _hud.ShopVisibleRowCount == shopFilterCanBuyCount
            && _hud.ShopFilterEmptyVisible == (shopFilterCanBuyCount == 0);
        _hud.PressShopFilter(2);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        shopFilterOk &= _hud.ShopFilter == "blocked"
            && _hud.ShopFilterPressedAt(2)
            && !_hud.ShopFilterPressedAt(0)
            && !_hud.ShopFilterPressedAt(1)
            && _hud.ShopVisibleRowCount == shopFilterBlockedCount
            && _hud.ShopFilterEmptyVisible == (shopFilterBlockedCount == 0);
        _hud.PressShopFilter(0);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        shopFilterOk &= _hud.ShopFilter == string.Empty
            && _hud.ShopFilterPressedAt(0)
            && _hud.ShopVisibleRowCount == shopAnimalTotal
            && !_hud.ShopFilterEmptyVisible;

        int shopFilterZeroIndex = -1;
        string shopFilterZeroKey = string.Empty;
        if (shopAnimalTotal > 0 && shopFilterCanBuyCount == 0)
        {
            shopFilterZeroIndex = 1;
            shopFilterZeroKey = "canBuy";
        }
        else if (shopAnimalTotal > 0 && shopFilterBlockedCount == 0)
        {
            shopFilterZeroIndex = 2;
            shopFilterZeroKey = "blocked";
        }

        if (shopFilterZeroIndex >= 0)
        {
            _hud.PressShopFilter(shopFilterZeroIndex);
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            shopFilterOk &= _hud.ShopFilter == shopFilterZeroKey
                && _hud.ShopFilterEmpty
                && _hud.ShopFilterEmptyVisible
                && _hud.ShopFilterEmptyText == "这一类还没有条目"
                && _hud.ShopFilterEmptyActionText == "看全部"
                && _hud.ShopVisibleRowCount == 0;
            _hud.PressShopFilterEmptyAction();
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            shopFilterOk &= _hud.ShopFilter == string.Empty
                && _hud.ShopFilterPressedAt(0)
                && _hud.ShopVisibleRowCount == shopAnimalTotal
                && !_hud.ShopFilterEmptyVisible;
        }

        _hud.SetShopFilter(string.Empty);

        bool shopSearchTiersOk = true;
        bool shopFilterTiersOk = true;
        bool shopSortTiersOk = true;
        foreach (LayoutTier tier in LayoutTiers)
        {
            shopSearchTiersOk &= await ApplyLayoutSizeAsync(tier.Width, tier.Height);
            await TwoLayoutFramesAsync();
            _hud.CloseShop();
            _hud.OpenShop();
            await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
            Rect2 tierShopRect = shopPanel.GetGlobalRect();
            Rect2 tierActionRect = actionBar.GetGlobalRect();
            Vector2 tierViewport = GetViewport().GetVisibleRect().Size;
            Rect2 tierRowRect = shopSearchRow.GetGlobalRect();
            Rect2 tierEditRect = shopSearchEditNode.GetGlobalRect();
            Rect2 tierClearRect = shopSearchClearNode.GetGlobalRect();
            Rect2 tierFilterRowRect = shopFilterRow.GetGlobalRect();
            Rect2 tierFilter0Rect = shopFilterButton0.GetGlobalRect();
            Rect2 tierFilter1Rect = shopFilterButton1.GetGlobalRect();
            Rect2 tierFilter2Rect = shopFilterButton2.GetGlobalRect();
            Rect2 tierSortRect = shopSortButton.GetGlobalRect();
            Rect2 tierGoldLabelRect = shopGoldLabel.GetGlobalRect();
            Rect2 tierCloseButtonRect = shopCloseButton.GetGlobalRect();
            bool InsideTierShop(Rect2 inner) =>
                inner.Position.X >= tierShopRect.Position.X - 0.5f
                && inner.Position.Y >= tierShopRect.Position.Y - 0.5f
                && inner.End.X <= tierShopRect.End.X + 0.5f
                && inner.End.Y <= tierShopRect.End.Y + 0.5f;
            bool InsideTierViewport(Rect2 inner) =>
                inner.Position.X >= -0.5f
                && inner.Position.Y >= -0.5f
                && inner.End.X <= tierViewport.X + 0.5f
                && inner.End.Y <= tierViewport.Y + 0.5f;
            shopSearchTiersOk &= tierShopRect.Size.Y > 0f
                && Mathf.Abs(tierShopRect.Size.Y - 452f) <= 1f
                && tierShopRect.End.Y <= tierActionRect.Position.Y + 0.5f
                && tierShopRect.Position.X >= -0.5f
                && tierShopRect.End.X <= tierViewport.X + 0.5f
                && tierRowRect.Size.X > 0f
                && tierRowRect.Size.Y > 0f
                && tierEditRect.Size.X > 0f
                && tierEditRect.Size.Y >= 56f - 0.5f
                && tierClearRect.Size.X >= 88f - 0.5f
                && tierClearRect.Size.Y >= 56f - 0.5f
                && InsideTierShop(tierRowRect)
                && InsideTierShop(tierEditRect)
                && InsideTierShop(tierClearRect)
                && InsideTierViewport(tierRowRect)
                && InsideTierViewport(tierEditRect)
                && InsideTierViewport(tierClearRect);
            shopFilterTiersOk &= tierFilterRowRect.Size.X > 0f
                && tierFilterRowRect.Size.Y >= 56f - 0.5f
                && tierFilter0Rect.Size.X >= 88f - 0.5f
                && tierFilter0Rect.Size.Y >= 56f - 0.5f
                && tierFilter1Rect.Size.X >= 120f - 0.5f
                && tierFilter1Rect.Size.Y >= 56f - 0.5f
                && tierFilter2Rect.Size.X >= 144f - 0.5f
                && tierFilter2Rect.Size.Y >= 56f - 0.5f
                && InsideTierShop(tierFilterRowRect)
                && InsideTierShop(tierFilter0Rect)
                && InsideTierShop(tierFilter1Rect)
                && InsideTierShop(tierFilter2Rect)
                && InsideTierViewport(tierFilterRowRect)
                && InsideTierViewport(tierFilter0Rect)
                && InsideTierViewport(tierFilter1Rect)
                && InsideTierViewport(tierFilter2Rect);
            shopSortTiersOk &= tierSortRect.Size.X >= 170f - 0.5f
                && tierSortRect.Size.Y >= 56f - 0.5f
                && InsideTierShop(tierSortRect)
                && InsideTierViewport(tierSortRect)
                && !ShopOverlapBeyondHalf(tierSortRect, tierGoldLabelRect)
                && !ShopOverlapBeyondHalf(tierSortRect, tierCloseButtonRect);
            _hud.SetShopFilter(string.Empty);
            _hud.ClearShopSearch();
            _hud.CloseShop();
        }

        shopSearchTiersOk &= await ApplyLayoutSizeAsync(1080, 1920);
        await TwoLayoutFramesAsync();
        shopSearchOk &= shopSearchTiersOk;
        shopFilterOk &= shopFilterTiersOk;
        shopSortOk &= shopSortTiersOk;
        _hud.SetShopFilter(string.Empty);
        _hud.ClearShopSearch();
        _hud.CloseShop();

        // 第 110 项：HeaderRow 排序按钮（GoldLabel 与 CloseButton 之间）单按钮循环四档，
        // 只改 _rowBox 子节点顺序；期望首 Id 由现场 AnimalDef.Name / BuyCost 现算。
        _hud.OpenShop();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        _hud.SetShopSort(string.Empty);
        _hud.RefreshShop();
        shopSortRect = shopSortButton.GetGlobalRect();
        Rect2 shopSortHeaderRect = shopHeader.GetGlobalRect();
        Rect2 shopSortGoldRect = shopGoldLabel.GetGlobalRect();
        Rect2 shopSortCloseRect = shopCloseButton.GetGlobalRect();
        bool InsideSortHeader(Rect2 inner) =>
            inner.Position.X >= shopSortHeaderRect.Position.X - 0.5f
            && inner.Position.Y >= shopSortHeaderRect.Position.Y - 0.5f
            && inner.End.X <= shopSortHeaderRect.End.X + 0.5f
            && inner.End.Y <= shopSortHeaderRect.End.Y + 0.5f;

        int sortAnimalTotal = sim.Content.Animals.Count;
        var sortIds = new string[sortAnimalTotal];
        var sortNames = new string[sortAnimalTotal];
        var sortCosts = new long[sortAnimalTotal];
        for (int h = 0; h < sortAnimalTotal; h++)
        {
            sortIds[h] = sim.Content.Animals[h].Id;
            sortNames[h] = sim.Content.Animals[h].Name ?? string.Empty;
            sortCosts[h] = sim.Content.Animals[h].BuyCost;
        }

        int[] ShopSortOrder(Comparison<int> compare)
        {
            var list = new List<int>(sortAnimalTotal);
            for (int k = 0; k < sortAnimalTotal; k++)
            {
                list.Add(k);
            }

            list.Sort(compare);
            return list.ToArray();
        }

        int[] sortDefaultOrder = ShopSortOrder((a, b) => a.CompareTo(b));
        int[] sortNameOrder = ShopSortOrder((a, b) =>
        {
            int primary = string.CompareOrdinal(
                sortNames[a].ToLowerInvariant(),
                sortNames[b].ToLowerInvariant());
            if (primary != 0)
            {
                return primary;
            }

            int exact = string.CompareOrdinal(sortNames[a], sortNames[b]);
            return exact != 0 ? exact : a.CompareTo(b);
        });
        int[] sortCostAscOrder = ShopSortOrder((a, b) =>
        {
            int primary = sortCosts[a].CompareTo(sortCosts[b]);
            return primary != 0 ? primary : a.CompareTo(b);
        });
        int[] sortCostDescOrder = ShopSortOrder((a, b) =>
        {
            int primary = sortCosts[b].CompareTo(sortCosts[a]);
            return primary != 0 ? primary : a.CompareTo(b);
        });
        string SortFirstId(int[] order) =>
            sortAnimalTotal > 0 ? sortIds[order[0]] : string.Empty;

        bool sortButtonOk = shopSortButton is TouchTarget
            && shopSortButton.Visible
            && shopSortButton.IsVisibleInTree()
            && ((Button)shopSortButton).Text == "排序：默认"
            && shopSortButton.GetParent() == shopHeader
            && shopSortButton.Size.X >= 170f - 0.5f
            && shopSortButton.Size.Y >= 56f - 0.5f
            && shopHeader.GetChildCount() == 4
            && shopHeader.GetChild(0).Name == "ShopTitle"
            && shopHeader.GetChild(1).Name == "ShopGoldLabel"
            && shopHeader.GetChild(2).Name == "ShopSortButton"
            && shopHeader.GetChild(3).Name == "ShopCloseButton"
            && shopSortRect.Size.X > 0f
            && shopSortRect.Size.Y > 0f
            && InsideShopRect(shopSortRect)
            && InsideSortHeader(shopSortRect)
            && !ShopOverlapBeyondHalf(shopSortRect, shopSortGoldRect)
            && !ShopOverlapBeyondHalf(shopSortRect, shopSortCloseRect)
            && _hud.ShopSort == string.Empty
            && _hud.ShopSortLabel == "排序：默认";
        shopSortOk &= sortButtonOk
            && _hud.ShopRowAnimalIdAt(0) == SortFirstId(sortDefaultOrder);

        string[] sortLabels = { "排序：名称", "排序：买价↑", "排序：买价↓", "排序：默认" };
        string[] sortKeys = { "name", "costAsc", "costDesc", string.Empty };
        string[] sortFirsts =
        {
            SortFirstId(sortNameOrder),
            SortFirstId(sortCostAscOrder),
            SortFirstId(sortCostDescOrder),
            SortFirstId(sortDefaultOrder),
        };
        for (int s = 0; s < sortKeys.Length; s++)
        {
            _hud.ShopSortButtonNode.EmitSignal(Button.SignalName.Pressed);
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            shopSortOk &= _hud.ShopSort == sortKeys[s]
                && _hud.ShopSortLabel == sortLabels[s]
                && _hud.ShopSortButtonNode.Text == _hud.ShopSortLabel
                && _hud.ShopRowAnimalIdAt(0) == sortFirsts[s];
        }

        _hud.SetShopSort("costAsc");
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        shopSortOk &= _hud.ShopRowAnimalIdAt(0) == SortFirstId(sortCostAscOrder)
            && _hud.ShopSortLabel == "排序：买价↑";
        _hud.SetShopSort(string.Empty);
        _hud.CloseShop();
        if (!shopFits || !shopSearchOk || !shopFilterOk || !shopSortOk)
        {
            ok = false;
        }

        // 委托面板：与商店同一停靠位；委托行与需求行数必须与内容表一致，
        // 每个需求行的进度与「交 1」按钮必须在行内、不压 header、按钮互不重叠。
        _hud.OpenRequests();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control requestPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/RequestPanel");
        Rect2 requestRect = requestPanel.GetGlobalRect();
        Control requestRows = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/RequestPanel/RequestVBox/RequestScroll/RequestRows");
        int expectedRequestCropRows = 0;
        for (int i = 0; i < sim.Content.Requests.Count; i++)
        {
            expectedRequestCropRows += sim.Content.Requests[i].Requirements.Count;
        }

        bool requestCropRowsInside = true;
        bool requestCropButtonsSeparated = true;
        int requestCropRowsSeen = 0;
        string requestCropDetail = string.Empty;
        var requestHandInRects = new List<Rect2>();
        foreach (Node requestNode in requestRows.GetChildren())
        {
            if (requestNode is not VBoxContainer box || box.GetChildCount() < 2)
            {
                continue;
            }

            Rect2 headerRect = ((Control)box.GetChild(0)).GetGlobalRect();
            for (int i = 1; i < box.GetChildCount(); i++)
            {
                if (box.GetChild(i) is not HBoxContainer cropLine || cropLine.GetChildCount() != 2)
                {
                    requestCropRowsInside = false;
                    continue;
                }

                requestCropRowsSeen++;
                Rect2 lineRect = cropLine.GetGlobalRect();
                var progress = (Control)cropLine.GetChild(0);
                var handIn = (Control)cropLine.GetChild(1);
                Rect2 progressRect = progress.GetGlobalRect();
                Rect2 handInRect = handIn.GetGlobalRect();
                bool inside = lineRect.Size.X > 0f
                    && lineRect.Position.X >= requestRect.Position.X - 0.5f
                    && lineRect.End.X <= requestRect.End.X + 0.5f
                    && progressRect.Size.X > 0f && progressRect.Size.Y > 0f
                    && handInRect.Size.X > 0f && handInRect.Size.Y > 0f
                    && progressRect.Position.X >= lineRect.Position.X - 0.5f
                    && progressRect.Position.Y >= lineRect.Position.Y - 0.5f
                    && progressRect.End.X <= lineRect.End.X + 0.5f
                    && progressRect.End.Y <= lineRect.End.Y + 0.5f
                    && handInRect.Position.X >= lineRect.Position.X - 0.5f
                    && handInRect.Position.Y >= lineRect.Position.Y - 0.5f
                    && handInRect.End.X <= lineRect.End.X + 0.5f
                    && handInRect.End.Y <= lineRect.End.Y + 0.5f
                    && !lineRect.Intersects(headerRect);
                if (!inside && requestCropDetail.Length == 0)
                {
                    requestCropDetail = "handIn@"
                        + handInRect.Position.X.ToString("0.0") + ","
                        + handInRect.Position.Y.ToString("0.0")
                        + " line=" + lineRect.Size.X.ToString("0.0")
                        + "x" + lineRect.Size.Y.ToString("0.0");
                }

                requestCropRowsInside &= inside;
                for (int r = 0; r < requestHandInRects.Count; r++)
                {
                    requestCropButtonsSeparated &= !requestHandInRects[r].Intersects(handInRect);
                }

                requestHandInRects.Add(handInRect);
            }
        }

        bool requestCropRowsOk = requestCropRowsInside
            && requestCropButtonsSeparated
            && requestCropRowsSeen == expectedRequestCropRows
            && _hud.RequestCropRowCount == expectedRequestCropRows;

        // 委托名称搜索行：位于 HeaderRow 与 RequestScroll 之间；占位「搜索名称」+ 触控清除按钮；
        // 命中过滤只切外层行显隐，无命中走搜索空态「没有匹配的委托 / 清除搜索」，清除后还原全量。
        Control requestVBox = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/RequestPanel/RequestVBox");
        Control requestHeader = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/RequestPanel/RequestVBox/HeaderRow");
        Control requestScroll = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/RequestPanel/RequestVBox/RequestScroll");
        Rect2 requestScrollRect = requestScroll.GetGlobalRect();
        Control requestSearchRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/RequestPanel/RequestVBox/RequestSearchRow");
        LineEdit requestSearchEdit = _hud.GetNode<LineEdit>(
            "SafeMargin/VBox/InfoSlot/RequestPanel/RequestVBox/RequestSearchRow/RequestSearchEdit");
        Button requestSearchClear = _hud.GetNode<Button>(
            "SafeMargin/VBox/InfoSlot/RequestPanel/RequestVBox/RequestSearchRow/RequestSearchClearButton");
        Rect2 requestSearchRowRect = requestSearchRow.GetGlobalRect();
        Rect2 requestSearchEditRect = requestSearchEdit.GetGlobalRect();
        Rect2 requestSearchClearRect = requestSearchClear.GetGlobalRect();
        bool InsideRequestRect(Rect2 inner) =>
            inner.Position.X >= requestRect.Position.X - 0.5f
            && inner.Position.Y >= requestRect.Position.Y - 0.5f
            && inner.End.X <= requestRect.End.X + 0.5f
            && inner.End.Y <= requestRect.End.Y + 0.5f;
        bool OverlapBeyondHalf(Rect2 a, Rect2 b) =>
            MathF.Min(a.End.X, b.End.X) - MathF.Max(a.Position.X, b.Position.X) > 0.5f
            && MathF.Min(a.End.Y, b.End.Y) - MathF.Max(a.Position.Y, b.Position.Y) > 0.5f;
        bool requestSearchOk = requestPanel.Visible
            && requestSearchRow.Visible
            && requestSearchRow is HBoxContainer
            && requestSearchRow.GetParent() == requestVBox
            && requestSearchRowRect.Size.X > 0f
            && requestSearchRowRect.Size.Y > 0f
            && requestHeader.GetIndex() < requestSearchRow.GetIndex()
            && requestSearchRow.GetIndex() < requestScroll.GetIndex()
            && requestSearchRowRect.End.Y <= requestScrollRect.Position.Y + 0.5f
            && requestSearchEdit.Visible
            && requestSearchEdit.IsVisibleInTree()
            && requestSearchEdit.Size.X > 0f
            && requestSearchEdit.Size.Y > 0f
            && requestSearchEdit.Size.Y >= 56f - 0.5f
            && requestSearchEdit.PlaceholderText == "搜索名称"
            && requestSearchEdit.ClearButtonEnabled
            && InsideRequestRect(requestSearchEditRect)
            && requestSearchClear.Visible
            && requestSearchClear.IsVisibleInTree()
            && requestSearchClear is TouchTarget
            && requestSearchClear.Text == "清除"
            && requestSearchClear.Size.X > 0f
            && requestSearchClear.Size.Y > 0f
            && requestSearchClear.Size.X >= 88f - 0.5f
            && requestSearchClear.Size.Y >= 56f - 0.5f
            && InsideRequestRect(requestSearchClearRect)
            && !OverlapBeyondHalf(requestSearchEditRect, requestSearchClearRect)
            && _hud.RequestSearch == string.Empty
            && _hud.RequestSearchText == string.Empty
            && !_hud.RequestSearchEmpty
            && !_hud.RequestSearchEmptyVisible
            && _hud.RequestVisibleRowCount == sim.Content.Requests.Count;
        string requestSearchQuery = string.Empty;
        if (sim.Content.Requests.Count > 0)
        {
            string probeName = (sim.Content.Requests[0].Name ?? string.Empty).Trim();
            requestSearchQuery = probeName.Length >= 2
                ? probeName.Substring(0, 2)
                : probeName;
        }

        string requestSearchNormalized = requestSearchQuery.Trim().ToLowerInvariant();
        int requestSearchMatches = 0;
        for (int i = 0; i < sim.Content.Requests.Count; i++)
        {
            string definitionName = sim.Content.Requests[i].Name ?? string.Empty;
            if (requestSearchNormalized.Length == 0
                || definitionName.ToLowerInvariant()
                    .Contains(requestSearchNormalized, StringComparison.Ordinal))
            {
                requestSearchMatches++;
            }
        }

        int requestRowCountBefore = _hud.RequestRowCount;
        int requestCropRowCountBefore = _hud.RequestCropRowCount;
        _hud.SetRequestSearch(requestSearchQuery);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        requestSearchOk &= requestSearchQuery.Length > 0
            && requestSearchMatches > 0
            && _hud.RequestSearch == requestSearchNormalized
            && _hud.RequestVisibleRowCount == requestSearchMatches
            && _hud.RequestRowCount == requestRowCountBefore
            && _hud.RequestCropRowCount == requestCropRowCountBefore
            && !_hud.RequestSearchEmpty;
        _hud.SetRequestSearch("__none__");
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        requestSearchOk &= _hud.RequestSearchEmpty
            && _hud.RequestSearchEmptyVisible
            && _hud.RequestVisibleRowCount == 0
            && _hud.RequestSearchEmptyText == "没有匹配的委托"
            && _hud.RequestSearchEmptyActionText == "清除搜索";
        Control? requestSearchEmptyNode = _hud.GetNodeOrNull<Control>(
            "SafeMargin/VBox/InfoSlot/RequestPanel/EmptyStateSearch");
        requestSearchOk &= requestSearchEmptyNode is not null
            && requestSearchEmptyNode.Visible
            && requestSearchEmptyNode.IsVisibleInTree()
            && InsideRequestRect(requestSearchEmptyNode.GetGlobalRect());
        _hud.ClearRequestSearch();
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        requestSearchOk &= _hud.RequestSearch == string.Empty
            && requestSearchEdit.Text == string.Empty
            && _hud.RequestVisibleRowCount == sim.Content.Requests.Count
            && !_hud.RequestSearchEmpty
            && !_hud.RequestSearchEmptyVisible;

        // 委托状态筛选：三个互斥按钮追加在搜索行尾，行高不被撑高；切换只改可见行数。
        string[] requestFilterLabels = { "全部", "待接单", "已接单" };
        float[] requestFilterWidths = { 88f, 120f, 120f };
        var requestFilterRects = new List<Rect2>();
        bool requestFilterOk = requestSearchRowRect.Size.Y <= 56.5f
            && _hud.RequestStatusFilter == string.Empty
            && _hud.RequestStatusFilterTabs == 3
            && _hud.RequestStatusFilterPressedAt(0)
            && !_hud.RequestStatusFilterPressedAt(1)
            && !_hud.RequestStatusFilterPressedAt(2);
        for (int i = 0; i < 3; i++)
        {
            Button requestFilterButton = _hud.RequestStatusFilterButton(i);
            if (requestFilterButton is null)
            {
                requestFilterOk = false;
                continue;
            }

            Rect2 requestFilterRect = requestFilterButton.GetGlobalRect();
            bool singleOk = requestFilterButton is TouchTarget
                && requestFilterButton.Visible
                && requestFilterButton.IsVisibleInTree()
                && requestFilterButton.Text == requestFilterLabels[i]
                && _hud.RequestStatusFilterTextAt(i) == requestFilterLabels[i]
                && requestFilterButton.GetParent() == requestSearchRow
                && requestFilterButton.Size.X >= requestFilterWidths[i] - 0.5f
                && requestFilterButton.Size.Y >= 56f - 0.5f
                && InsideRequestRect(requestFilterRect)
                && !OverlapBeyondHalf(requestFilterRect, requestSearchEditRect)
                && !OverlapBeyondHalf(requestFilterRect, requestSearchClearRect);
            for (int r = 0; r < requestFilterRects.Count; r++)
            {
                singleOk &= !OverlapBeyondHalf(requestFilterRects[r], requestFilterRect);
            }

            requestFilterRects.Add(requestFilterRect);
            requestFilterOk &= singleOk;
        }

        int requestPendingCount = 0;
        for (int i = 0; i < sim.Content.Requests.Count; i++)
        {
            if (sim.Validate(new AcceptRequest(sim.Content.Requests[i].Id)).IsSuccess)
            {
                requestPendingCount++;
            }
        }

        _hud.SetRequestStatusFilter("pending");
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        requestFilterOk &= _hud.RequestStatusFilter == "pending"
            && _hud.RequestStatusFilterPressedAt(1)
            && !_hud.RequestStatusFilterPressedAt(0)
            && !_hud.RequestStatusFilterPressedAt(2)
            && _hud.RequestVisibleRowCount == requestPendingCount
            && _hud.RequestRowCount == requestRowCountBefore
            && _hud.RequestCropRowCount == requestCropRowCountBefore;
        _hud.SetRequestStatusFilter("accepted");
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        requestFilterOk &= _hud.RequestStatusFilter == "accepted"
            && _hud.RequestStatusFilterPressedAt(2)
            && !_hud.RequestStatusFilterPressedAt(0)
            && !_hud.RequestStatusFilterPressedAt(1)
            && _hud.RequestVisibleRowCount == sim.Content.Requests.Count - requestPendingCount
            && _hud.RequestRowCount == requestRowCountBefore
            && _hud.RequestCropRowCount == requestCropRowCountBefore;
        _hud.SetRequestStatusFilter(string.Empty);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        requestFilterOk &= _hud.RequestStatusFilter == string.Empty
            && _hud.RequestStatusFilterPressedAt(0)
            && _hud.RequestVisibleRowCount == sim.Content.Requests.Count
            && _hud.RequestRowCount == requestRowCountBefore
            && _hud.RequestCropRowCount == requestCropRowCountBefore
            && !_hud.RequestStatusFilterEmptyVisible;

        // 第 111 项：HeaderRow 排序按钮（GoldLabel 与 CloseButton 之间）单按钮循环四档，
        // 只改 _rowBox 子节点顺序；期望首 Id 由现场 RequestDef.Name / RewardGold 现算。
        _hud.OpenRequests();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        _hud.SetRequestSort(string.Empty);
        _hud.SetRequestSearch(string.Empty);
        _hud.SetRequestStatusFilter(string.Empty);
        _hud.RefreshRequests();
        Control requestGoldLabel = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/RequestPanel/RequestVBox/HeaderRow/RequestGoldLabel");
        Button requestSortButton = _hud.GetNode<Button>(
            "SafeMargin/VBox/InfoSlot/RequestPanel/RequestVBox/HeaderRow/RequestSortButton");
        Control requestCloseButton = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/RequestPanel/RequestVBox/HeaderRow/RequestCloseButton");
        requestSortRect = requestSortButton.GetGlobalRect();
        Rect2 requestSortHeaderRect = requestHeader.GetGlobalRect();
        Rect2 requestSortGoldRect = requestGoldLabel.GetGlobalRect();
        Rect2 requestSortCloseRect = requestCloseButton.GetGlobalRect();
        bool InsideSortRequestHeader(Rect2 inner) =>
            inner.Position.X >= requestSortHeaderRect.Position.X - 0.5f
            && inner.Position.Y >= requestSortHeaderRect.Position.Y - 0.5f
            && inner.End.X <= requestSortHeaderRect.End.X + 0.5f
            && inner.End.Y <= requestSortHeaderRect.End.Y + 0.5f;

        int requestSortTotal = sim.Content.Requests.Count;
        var requestSortIds = new string[requestSortTotal];
        var requestSortNames = new string[requestSortTotal];
        var requestSortRewards = new long[requestSortTotal];
        for (int h = 0; h < requestSortTotal; h++)
        {
            requestSortIds[h] = sim.Content.Requests[h].Id;
            requestSortNames[h] = sim.Content.Requests[h].Name ?? string.Empty;
            requestSortRewards[h] = sim.Content.Requests[h].RewardGold;
        }

        int[] RequestSortOrder(Comparison<int> compare)
        {
            var list = new List<int>(requestSortTotal);
            for (int k = 0; k < requestSortTotal; k++)
            {
                list.Add(k);
            }

            list.Sort(compare);
            return list.ToArray();
        }

        int[] requestSortDefaultOrder = RequestSortOrder((a, b) => a.CompareTo(b));
        int[] requestSortNameOrder = RequestSortOrder((a, b) =>
        {
            int primary = string.CompareOrdinal(
                requestSortNames[a].ToLowerInvariant(),
                requestSortNames[b].ToLowerInvariant());
            if (primary != 0)
            {
                return primary;
            }

            int exact = string.CompareOrdinal(requestSortNames[a], requestSortNames[b]);
            return exact != 0 ? exact : a.CompareTo(b);
        });
        int[] requestSortRewardAscOrder = RequestSortOrder((a, b) =>
        {
            int primary = requestSortRewards[a].CompareTo(requestSortRewards[b]);
            return primary != 0 ? primary : a.CompareTo(b);
        });
        int[] requestSortRewardDescOrder = RequestSortOrder((a, b) =>
        {
            int primary = requestSortRewards[b].CompareTo(requestSortRewards[a]);
            return primary != 0 ? primary : a.CompareTo(b);
        });
        string RequestSortFirstId(int[] order) =>
            requestSortTotal > 0 ? requestSortIds[order[0]] : string.Empty;

        bool sortRequestButtonOk = requestSortButton is TouchTarget
            && requestSortButton == _hud.RequestSortButtonNode
            && requestSortButton.Visible
            && requestSortButton.IsVisibleInTree()
            && requestSortButton.Text == "排序：默认"
            && requestSortButton.GetParent() == requestHeader
            && requestSortButton.Size.X >= 170f - 0.5f
            && requestSortButton.Size.Y >= 56f - 0.5f
            && requestHeader.GetChildCount() == 4
            && requestHeader.GetChild(0).Name == "RequestTitle"
            && requestHeader.GetChild(1).Name == "RequestGoldLabel"
            && requestHeader.GetChild(2).Name == "RequestSortButton"
            && requestHeader.GetChild(3).Name == "RequestCloseButton"
            && requestSortRect.Size.X > 0f
            && requestSortRect.Size.Y > 0f
            && InsideRequestRect(requestSortRect)
            && InsideSortRequestHeader(requestSortRect)
            && !OverlapBeyondHalf(requestSortRect, requestSortGoldRect)
            && !OverlapBeyondHalf(requestSortRect, requestSortCloseRect)
            && _hud.RequestSort == string.Empty
            && _hud.RequestSortLabel == "排序：默认";
        requestSortOk &= sortRequestButtonOk
            && _hud.RequestRowRequestIdAt(0) == RequestSortFirstId(requestSortDefaultOrder);

        string[] requestSortLabels = { "排序：名称", "排序：奖励↑", "排序：奖励↓", "排序：默认" };
        string[] requestSortKeys = { "name", "rewardAsc", "rewardDesc", string.Empty };
        string[] requestSortFirsts =
        {
            RequestSortFirstId(requestSortNameOrder),
            RequestSortFirstId(requestSortRewardAscOrder),
            RequestSortFirstId(requestSortRewardDescOrder),
            RequestSortFirstId(requestSortDefaultOrder),
        };
        for (int s = 0; s < requestSortKeys.Length; s++)
        {
            _hud.RequestSortButtonNode.EmitSignal(Button.SignalName.Pressed);
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            requestSortOk &= _hud.RequestSort == requestSortKeys[s]
                && _hud.RequestSortLabel == requestSortLabels[s]
                && _hud.RequestSortButtonNode.Text == _hud.RequestSortLabel
                && _hud.RequestRowRequestIdAt(0) == requestSortFirsts[s];
        }

        _hud.SetRequestSort("rewardAsc");
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        requestSortOk &= _hud.RequestRowRequestIdAt(0) == RequestSortFirstId(requestSortRewardAscOrder)
            && _hud.RequestSortLabel == "排序：奖励↑";
        _hud.SetRequestSort(string.Empty);

        bool tierRequestSortTiersOk = true;
        foreach (LayoutTier tier in LayoutTiers)
        {
            tierRequestSortTiersOk &= await ApplyLayoutSizeAsync(tier.Width, tier.Height);
            await TwoLayoutFramesAsync();
            _hud.SetRequestSort(string.Empty);
            _hud.RefreshRequests();
            Rect2 tierRequestRect = requestPanel.GetGlobalRect();
            Rect2 tierRequestSortRect = requestSortButton.GetGlobalRect();
            Rect2 tierRequestSortGoldRect = requestGoldLabel.GetGlobalRect();
            Rect2 tierRequestSortCloseRect = requestCloseButton.GetGlobalRect();
            Vector2 tierRequestSortViewport = GetViewport().GetVisibleRect().Size;
            bool InsideTierRequestSort(Rect2 inner) =>
                inner.Position.X >= tierRequestRect.Position.X - 0.5f
                && inner.Position.Y >= tierRequestRect.Position.Y - 0.5f
                && inner.End.X <= tierRequestRect.End.X + 0.5f
                && inner.End.Y <= tierRequestRect.End.Y + 0.5f;
            bool InsideTierRequestSortViewport(Rect2 inner) =>
                inner.Position.X >= -0.5f
                && inner.Position.Y >= -0.5f
                && inner.End.X <= tierRequestSortViewport.X + 0.5f
                && inner.End.Y <= tierRequestSortViewport.Y + 0.5f;
            tierRequestSortTiersOk &= tierRequestRect.Size.Y > 0f
                && Mathf.Abs(tierRequestRect.Size.Y - 324f) <= 1f
                && tierRequestRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
                && tierRequestRect.Position.X >= -0.5f
                && tierRequestRect.End.X <= tierRequestSortViewport.X + 0.5f
                && tierRequestSortRect.Size.X >= 170f - 0.5f
                && tierRequestSortRect.Size.Y >= 56f - 0.5f
                && InsideTierRequestSort(tierRequestSortRect)
                && InsideTierRequestSortViewport(tierRequestSortRect)
                && requestHeader.GetChildCount() == 4
                && requestHeader.GetChild(0).Name == "RequestTitle"
                && requestHeader.GetChild(1).Name == "RequestGoldLabel"
                && requestHeader.GetChild(2).Name == "RequestSortButton"
                && requestHeader.GetChild(3).Name == "RequestCloseButton"
                && !OverlapBeyondHalf(tierRequestSortRect, tierRequestSortGoldRect)
                && !OverlapBeyondHalf(tierRequestSortRect, tierRequestSortCloseRect);
        }

        await ApplyLayoutSizeAsync(1080, 1920);
        await TwoLayoutFramesAsync();
        requestSortOk &= tierRequestSortTiersOk;
        _hud.SetRequestSort(string.Empty);
        _hud.RefreshRequests();

        bool requestsFit = requestPanel.Visible
            && requestRect.Size.Y > 0f
            && requestRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && _hud.RequestRowCount == sim.Content.Requests.Count
            && requestCropRowsOk
            && requestSearchOk
            && requestFilterOk
            && requestSortOk;
        _hud.CloseRequests();
        if (!requestsFit)
        {
            ok = false;
        }

        // 技能商店面板：与商店/委托同一停靠位，槽位数必须与 Rules.Skills.ShopSlotCount 一致。
        _hud.OpenSkillShop();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control skillPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/SkillShopPanel");
        Rect2 skillRect = skillPanel.GetGlobalRect();
        int skillSlotCount = sim.Rules.Skills.ShopSlotCount;
        bool skillsFit = skillPanel.Visible
            && skillRect.Size.Y > 0f
            && skillRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && _hud.SkillShopRowCount == skillSlotCount;

        // 已习得 tab：tab 行可见、两个 tab 尺寸/位置/不重叠且在滚动区之上；
        // 默认货架，切已习得覆盖零态空态（新 dev 档 Granted.Count == 0）或首行。
        bool Inside(Rect2 inner, Rect2 outer) =>
            inner.Position.X >= outer.Position.X - 0.5f
            && inner.Position.Y >= outer.Position.Y - 0.5f
            && inner.End.X <= outer.End.X + 0.5f
            && inner.End.Y <= outer.End.Y + 0.5f;
        int grantedCount = sim.Rules.Skills.Granted.Count;
        Control tabRow = _hud.SkillShopTabRow;
        Control skillScroll = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/SkillShopPanel/SkillShopVBox/SkillShopScroll");
        Rect2 scrollRect = skillScroll.GetGlobalRect();
        Control shelfTab = tabRow.GetChildCount() > 0 ? tabRow.GetChild<Control>(0) : null!;
        Control ownedTab = tabRow.GetChildCount() > 1 ? tabRow.GetChild<Control>(1) : null!;
        bool skillOwnedOk = tabRow.Visible
            && tabRow.IsVisibleInTree()
            && _hud.SkillShopTabCount == 2
            && shelfTab is not null
            && ownedTab is not null
            && shelfTab.Visible
            && ownedTab.Visible;
        if (shelfTab is not null && ownedTab is not null)
        {
            Rect2 shelfTabRect = shelfTab.GetGlobalRect();
            Rect2 ownedTabRect = ownedTab.GetGlobalRect();
            // tab 视觉高 64（与日志筛选 tab 同档），TouchTarget 热区扩到至少 88×88：
            // 宽度按视觉矩形断言，高度按命中矩形（Max(视觉, MinHitSize)）断言。
            skillOwnedOk &= shelfTab is TouchTarget
                && ownedTab is TouchTarget
                && shelfTabRect.Size.X >= 88f
                && shelfTabRect.Size.Y > 0f
                && ownedTabRect.Size.X >= 88f
                && ownedTabRect.Size.Y > 0f
                && Mathf.Max(shelfTabRect.Size.Y, TouchTarget.MinHitSize.Y) >= 88f
                && Mathf.Max(ownedTabRect.Size.Y, TouchTarget.MinHitSize.Y) >= 88f
                && Inside(shelfTabRect, skillRect)
                && Inside(ownedTabRect, skillRect)
                && !shelfTabRect.Intersects(ownedTabRect)
                && shelfTabRect.End.Y <= scrollRect.Position.Y + 0.5f
                && ownedTabRect.End.Y <= scrollRect.Position.Y + 0.5f;
        }

        skillOwnedOk &= _hud.SkillShopMode == "shelf"
            && _hud.SkillShopOwnedTabLabel == "已习得 " + grantedCount;
        _hud.SetSkillShopMode("owned");
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        skillOwnedOk &= _hud.SkillShopMode == "owned"
            && _hud.SkillShopOwnedRowCount == grantedCount;
        Control ownedBox = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/SkillShopPanel/SkillShopVBox/SkillShopScroll/SkillShopOwnedRows");
        if (grantedCount == 0)
        {
            Control ownedEmpty = ownedBox.GetNodeOrNull<Control>("EmptyState")!;
            Rect2 emptyRect = ownedEmpty is not null ? ownedEmpty.GetGlobalRect() : default;
            skillOwnedOk &= _hud.SkillShopOwnedEmptyVisible
                && _hud.SkillShopOwnedEmptyText == "还没有习得技能"
                && _hud.SkillShopOwnedEmptyActionText == "看货架"
                && ownedEmpty is not null
                && emptyRect.Size.Y > 0f
                && Inside(emptyRect, skillRect);
            skillOwnedOk &= _hud.PressSkillShopOwnedEmptyAction()
                && _hud.SkillShopMode == "shelf";
        }
        else
        {
            Control firstRow = ownedBox.GetChildCount() > 0 ? ownedBox.GetChild<Control>(0) : null!;
            Rect2 rowRect = firstRow is not null ? firstRow.GetGlobalRect() : default;
            skillOwnedOk &= _hud.SkillShopOwnedRowName(0).Length > 0
                && firstRow is not null
                && rowRect.Size.Y > 0f
                && Inside(rowRect, skillRect);
        }

        _hud.SetSkillShopMode("shelf");
        skillOwnedOk &= _hud.SkillShopMode == "shelf";

        // 已习得排序按钮：三态循环文案/状态、几何在 tab 行内且不吃掉两个 tab，
        // 切 rarity 后已习得行数与空态口径不回归，最后还原 granted + shelf。
        _hud.SetSkillShopMode("owned");
        Control skillSortButton = _hud.SkillShopOwnedSortButton;
        bool skillOwnedSortOk = _hud.SkillShopMode == "owned"
            && tabRow.Visible
            && _hud.SkillShopOwnedSort == "granted"
            && _hud.SkillShopOwnedSortLabel == "排序：获得顺序"
            && _hud.SkillShopTabCount == 2;
        if (skillSortButton is null || shelfTab is null || ownedTab is null)
        {
            skillOwnedSortOk = false;
        }
        else
        {
            Rect2 sortRect = skillSortButton.GetGlobalRect();
            Rect2 shelfTabRect = shelfTab.GetGlobalRect();
            Rect2 ownedTabRect = ownedTab.GetGlobalRect();
            skillOwnedSortOk &= skillSortButton.Visible
                && skillSortButton.IsVisibleInTree()
                && skillSortButton is TouchTarget
                && sortRect.Size.X >= 88f
                && sortRect.Size.Y > 0f
                && Mathf.Max(sortRect.Size.Y, TouchTarget.MinHitSize.Y) >= 88f
                && Inside(sortRect, skillRect)
                && !sortRect.Intersects(shelfTabRect)
                && !sortRect.Intersects(ownedTabRect)
                && sortRect.End.Y <= scrollRect.Position.Y + 0.5f;
        }

        _hud.CycleSkillShopOwnedSort();
        skillOwnedSortOk &= _hud.SkillShopOwnedSort == "rarity"
            && _hud.SkillShopOwnedSortLabel == "排序：稀有度↓";
        _hud.CycleSkillShopOwnedSort();
        skillOwnedSortOk &= _hud.SkillShopOwnedSort == "name"
            && _hud.SkillShopOwnedSortLabel == "排序：名称";
        _hud.CycleSkillShopOwnedSort();
        skillOwnedSortOk &= _hud.SkillShopOwnedSort == "granted"
            && _hud.SkillShopOwnedSortLabel == "排序：获得顺序";
        _hud.SetSkillShopOwnedSort("rarity");
        skillOwnedSortOk &= _hud.SkillShopOwnedSort == "rarity"
            && _hud.SkillShopOwnedSortLabel == "排序：稀有度↓"
            && _hud.SkillShopOwnedRowCount == grantedCount
            && (grantedCount != 0 || _hud.SkillShopOwnedEmptyVisible);
        _hud.SetSkillShopOwnedSort("granted");
        _hud.SetSkillShopMode("shelf");
        skillOwnedSortOk &= _hud.SkillShopOwnedSort == "granted"
            && _hud.SkillShopOwnedSortLabel == "排序：获得顺序"
            && _hud.SkillShopMode == "shelf";

        // 已习得搜索行：货架态隐藏；owned 态位于 tab 行下、滚动区上，LineEdit 占位「搜索名称」
        // + TouchTarget 清除按钮；搜索空态可一键清除并恢复全量，零习得保持原空态。
        Control ownedSearchRow = _hud.SkillShopOwnedSearchRow;
        Control ownedSearchEdit = _hud.SkillShopOwnedSearchField;
        Control ownedSearchClear = _hud.SkillShopOwnedSearchClearButton;
        bool skillOwnedSearchOk = ownedSearchRow is not null
            && ownedSearchEdit is not null
            && ownedSearchClear is not null
            && !ownedSearchRow.Visible
            && !ownedSearchRow.IsVisibleInTree();
        _hud.SetSkillShopMode("owned");
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        Control ownedScrollNow = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/SkillShopPanel/SkillShopVBox/SkillShopScroll");
        Rect2 ownedScrollRect = ownedScrollNow.GetGlobalRect();
        if (ownedSearchRow is not null && ownedSearchEdit is not null && ownedSearchClear is not null)
        {
            Rect2 searchRowRect = ownedSearchRow.GetGlobalRect();
            Rect2 searchEditRect = ownedSearchEdit.GetGlobalRect();
            Rect2 searchClearRect = ownedSearchClear.GetGlobalRect();
            Rect2 ownedSortRect = skillSortButton is not null ? skillSortButton.GetGlobalRect() : default;
            Rect2 ownedTabRectNow = ownedTab is not null ? ownedTab.GetGlobalRect() : default;
            LineEdit? searchEditNode = ownedSearchEdit as LineEdit;
            skillOwnedSearchOk &= ownedSearchRow.Visible
                && ownedSearchRow.IsVisibleInTree()
                && ownedSearchEdit.Visible
                && searchEditNode is not null
                && ownedSearchEdit.Size.X > 0f
                && ownedSearchEdit.Size.Y > 0f
                && searchEditNode.PlaceholderText == "搜索名称"
                && ownedSearchClear is TouchTarget
                && searchClearRect.Size.X >= 88f
                && Inside(searchRowRect, skillRect)
                && Inside(searchEditRect, skillRect)
                && Inside(searchClearRect, skillRect)
                && !searchRowRect.Intersects(ownedSortRect)
                && !searchRowRect.Intersects(ownedTabRectNow)
                && searchRowRect.End.Y <= ownedScrollRect.Position.Y + 0.5f
                && _hud.SkillShopOwnedSearch == string.Empty
                && !_hud.SkillShopOwnedSearchEmpty
                && _hud.SkillShopOwnedRowCount == grantedCount;
        }

        _hud.SetSkillShopOwnedSearch("__none__");
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        if (grantedCount > 0)
        {
            Control ownedSearchEmpty = ownedBox.GetNodeOrNull<Control>("EmptyState")!;
            Rect2 searchEmptyRect = ownedSearchEmpty is not null
                ? ownedSearchEmpty.GetGlobalRect()
                : default;
            skillOwnedSearchOk &= _hud.SkillShopOwnedRowCount == 0
                && _hud.SkillShopOwnedSearchEmpty
                && _hud.SkillShopOwnedEmptyVisible
                && _hud.SkillShopOwnedEmptyText == "没有匹配的技能"
                && _hud.SkillShopOwnedEmptyActionText == "清除搜索"
                && ownedSearchEmpty is not null
                && searchEmptyRect.Size.Y > 0f
                && Inside(searchEmptyRect, skillRect);
            skillOwnedSearchOk &= _hud.PressSkillShopOwnedEmptyAction()
                && _hud.SkillShopOwnedSearch == string.Empty
                && !_hud.SkillShopOwnedSearchEmpty
                && !_hud.SkillShopOwnedEmptyVisible
                && _hud.SkillShopOwnedRowCount == grantedCount;
        }
        else
        {
            skillOwnedSearchOk &= _hud.SkillShopOwnedRowCount == 0
                && !_hud.SkillShopOwnedSearchEmpty
                && _hud.SkillShopOwnedEmptyVisible
                && _hud.SkillShopOwnedEmptyText == "还没有习得技能"
                && _hud.SkillShopOwnedEmptyActionText == "看货架"
                && _hud.PressSkillShopOwnedEmptyAction()
                && _hud.SkillShopMode == "shelf";
        }

        _hud.ClearSkillShopOwnedSearch();
        _hud.SetSkillShopMode("shelf");
        skillOwnedSearchOk &= _hud.SkillShopOwnedSearch == string.Empty
            && !_hud.SkillShopOwnedSearchEmpty
            && _hud.SkillShopMode == "shelf"
            && ownedSearchRow is not null
            && !ownedSearchRow.Visible;

        // 已习得稀有度筛选：行首 OptionButton（全部稀有度/普通/稀有/传说），
        // owned 态可见、TouchOptionTarget 触控档、几何落在搜索行内且不压搜索框/清除按钮；
        // 选传说过滤后行数按现场计算，复位回全部。
        Control ownedRarityControl = _hud.SkillShopOwnedRarityOption;
        OptionButton? ownedRarityOption = ownedRarityControl as OptionButton;
        bool skillOwnedRarityOk = ownedRarityControl is not null
            && ownedRarityControl is TouchOptionTarget
            && ownedRarityOption is not null;
        _hud.SetSkillShopMode("owned");
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        if (ownedRarityControl is not null && ownedRarityOption is not null
            && ownedSearchRow is not null && ownedSearchEdit is not null
            && ownedSearchClear is not null)
        {
            Rect2 rarityRect = ownedRarityControl.GetGlobalRect();
            Rect2 searchRowRectNow = ownedSearchRow.GetGlobalRect();
            Rect2 searchEditRectNow = ownedSearchEdit.GetGlobalRect();
            Rect2 searchClearRectNow = ownedSearchClear.GetGlobalRect();
            Rect2 tabRowRectNow = tabRow.GetGlobalRect();
            Control ownedScrollAfter = _hud.GetNode<Control>(
                "SafeMargin/VBox/InfoSlot/SkillShopPanel/SkillShopVBox/SkillShopScroll");
            Rect2 ownedScrollRectNow = ownedScrollAfter.GetGlobalRect();
            bool Overlaps(Rect2 a, Rect2 b) =>
                a.Position.X < b.End.X - 0.5f
                && b.Position.X < a.End.X - 0.5f
                && a.Position.Y < b.End.Y - 0.5f
                && b.Position.Y < a.End.Y - 0.5f;
            skillOwnedRarityOk &= ownedRarityControl.Visible
                && ownedRarityControl.IsVisibleInTree()
                && rarityRect.Size.X > 0f
                && rarityRect.Size.Y >= 56f
                && Inside(rarityRect, searchRowRectNow)
                && Inside(rarityRect, skillRect)
                && !Overlaps(rarityRect, searchEditRectNow)
                && !Overlaps(rarityRect, searchClearRectNow)
                && searchRowRectNow.Position.Y >= tabRowRectNow.End.Y - 0.5f
                && searchRowRectNow.End.Y <= ownedScrollRectNow.Position.Y + 0.5f
                && _hud.SkillShopOwnedRarityOptionCount == 4
                && _hud.SkillShopOwnedRarityOptionText == "全部稀有度"
                && _hud.SkillShopOwnedRarity == string.Empty
                && !_hud.SkillShopOwnedRarityEmpty;
        }

        int legendaryGrantedCount = 0;
        IReadOnlyList<int> legendaryGranted = sim.Rules.Skills.Granted;
        for (int i = 0; i < legendaryGranted.Count; i++)
        {
            int handle = legendaryGranted[i];
            if (sim.Content.Skills.Contains(handle)
                && sim.Content.Skills[handle].Rarity == SkillRarity.Legendary)
            {
                legendaryGrantedCount++;
            }
        }

        _hud.SetSkillShopOwnedRarity("legendary");
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        skillOwnedRarityOk &= _hud.SkillShopOwnedRarity == "legendary"
            && _hud.SkillShopOwnedRarityOptionText == "传说"
            && (legendaryGrantedCount == 0
                || _hud.SkillShopOwnedRowCount == legendaryGrantedCount);
        _hud.ResetSkillShopOwnedRarity();
        skillOwnedRarityOk &= _hud.SkillShopOwnedRarity == string.Empty
            && _hud.SkillShopOwnedRarityOptionText == "全部稀有度"
            && _hud.SkillShopOwnedRowCount == grantedCount
            && !_hud.SkillShopOwnedRarityEmpty;
        _hud.SetSkillShopMode("shelf");
        skillOwnedRarityOk &= _hud.SkillShopMode == "shelf";

        _hud.CloseSkillShop();
        if (!skillsFit || !skillOwnedOk || !skillOwnedSortOk || !skillOwnedSearchOk
            || !skillOwnedRarityOk)
        {
            ok = false;
        }

        // 技能详情浮层：打开后必须完整落在竖屏内，且至少有一行内容（效果或空态）。
        bool detailFits = false;
        if (sim.Content.Skills.Count > 0)
        {
            _hud.OpenSkillDetail(sim.Content.Skills[0].Id);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Control detailPanel = _hud.GetNode<Control>("SkillDetailOverlay/SkillDetailPanel");
            Rect2 detailRect = detailPanel.GetGlobalRect();
            detailFits = _hud.SkillDetailOpen
                && detailPanel.Visible
                && detailRect.Size.X > 0f
                && detailRect.Size.Y > 0f
                && detailRect.Position.X >= -0.5f
                && detailRect.Position.Y >= -0.5f
                && detailRect.End.X <= viewport.X + 0.5f
                && detailRect.End.Y <= viewport.Y + 0.5f
                && _hud.SkillDetailEffectRows >= 1;
            _hud.CloseSkillDetail();
            detailFits &= !_hud.SkillDetailOpen;
        }

        if (!detailFits)
        {
            ok = false;
        }

        // 图鉴面板：与技能商店同一停靠位，行数必须与 Content.Bibles 一致。
        _hud.OpenBible();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control biblePanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/BiblePanel");
        Rect2 bibleRect = biblePanel.GetGlobalRect();
        bool biblesFit = biblePanel.Visible
            && bibleRect.Size.Y > 0f
            && bibleRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && _hud.BibleRowCount == sim.Content.Bibles.Count;

        // 行内「详情」按钮：必须在行矩形与面板矩形内，不能被 324 高的面板挤出去。
        Control bibleRows = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/BiblePanel/BibleVBox/BibleScroll/BibleRows");
        bool bibleDetailButtonsInside = true;
        int bibleDetailButtonsSeen = 0;
        foreach (Node rowNode in bibleRows.GetChildren())
        {
            if (rowNode is not HBoxContainer row || row is EmptyState || row.GetChildCount() == 0)
            {
                continue;
            }

            Control detailButton = (Control)row.GetChild(row.GetChildCount() - 1);
            Rect2 rowRect = row.GetGlobalRect();
            Rect2 buttonRect = detailButton.GetGlobalRect();
            bibleDetailButtonsSeen++;
            bibleDetailButtonsInside &= buttonRect.Size.X > 0f
                && buttonRect.Size.Y > 0f
                && buttonRect.Position.X >= rowRect.Position.X - 0.5f
                && buttonRect.Position.Y >= rowRect.Position.Y - 0.5f
                && buttonRect.End.X <= rowRect.End.X + 0.5f
                && buttonRect.End.Y <= rowRect.End.Y + 0.5f
                && buttonRect.End.X <= bibleRect.End.X + 0.5f;
        }

        bibleDetailButtonsInside &= bibleDetailButtonsSeen == sim.Content.Bibles.Count;

        // 分类 tab：全部/作物/产物（按 Content.Bibles 实际出现的 Kind 收集）；
        // 行可见、高度 > 0，每个 tab 按钮矩形宽高 > 0 且落在图鉴面板矩形内。
        int bibleFilterKindCount = 0;
        var bibleFilterKinds = new List<string>();
        int bibleProductEntries = 0;
        for (int i = 0; i < sim.Content.Bibles.Count; i++)
        {
            string kind = sim.Content.Bibles[i].Kind ?? string.Empty;
            if (kind.Length > 0 && !bibleFilterKinds.Contains(kind))
            {
                bibleFilterKinds.Add(kind);
                bibleFilterKindCount++;
            }

            if (kind == "product")
            {
                bibleProductEntries++;
            }
        }

        bool bibleFilterOk = _hud.BibleFilterTabs == 1 + bibleFilterKindCount
            && _hud.BibleFilterTabs >= 3
            && _hud.BibleFilter.Length == 0;
        Control bibleFilterRow = _hud.BibleFilterRow;
        Rect2 bibleFilterRowRect = bibleFilterRow.GetGlobalRect();
        bibleFilterOk &= bibleFilterRow.Visible && bibleFilterRowRect.Size.Y > 0f;
        int bibleFilterButtonsSeen = 0;
        foreach (Node tabNode in bibleFilterRow.GetChildren())
        {
            if (tabNode is not Control tabControl)
            {
                bibleFilterOk = false;
                continue;
            }

            Rect2 tabRect = tabControl.GetGlobalRect();
            bibleFilterButtonsSeen++;
            bibleFilterOk &= tabRect.Size.X > 0f
                && tabRect.Size.Y > 0f
                && tabRect.Position.X >= bibleRect.Position.X - 0.5f
                && tabRect.Position.Y >= bibleRect.Position.Y - 0.5f
                && tabRect.End.X <= bibleRect.End.X + 0.5f
                && tabRect.End.Y <= bibleRect.End.Y + 0.5f;
        }

        bibleFilterOk &= bibleFilterButtonsSeen == _hud.BibleFilterTabs;

        // 排序按钮：标题行内可见、文案含「排序」、不压标题/关闭按钮，标题宽度不被挤断。
        Label bibleTitleLabel = _hud.GetNode<Label>(
            "SafeMargin/VBox/InfoSlot/BiblePanel/BibleVBox/HeaderRow/BibleTitle");
        Control bibleCloseButton = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/BiblePanel/BibleVBox/HeaderRow/BibleCloseButton");
        Control bibleSortButton = _hud.BibleSortButton;
        Rect2 bibleSortRect = bibleSortButton.GetGlobalRect();
        Rect2 bibleTitleRect = bibleTitleLabel.GetGlobalRect();
        Rect2 bibleCloseRect = bibleCloseButton.GetGlobalRect();
        bool bibleSortOk = _hud.BibleSort == "rarity"
            && bibleSortButton.Visible
            && bibleSortButton is Button sortButton
            && sortButton.Text.Length > 0
            && sortButton.Text.Contains("排序", StringComparison.Ordinal)
            && bibleSortRect.Size.X > 0f
            && bibleSortRect.Size.Y > 0f
            && bibleSortRect.Position.X >= bibleRect.Position.X - 0.5f
            && bibleSortRect.Position.Y >= bibleRect.Position.Y - 0.5f
            && bibleSortRect.End.X <= bibleRect.End.X + 0.5f
            && bibleSortRect.End.Y <= bibleRect.End.Y + 0.5f
            && !bibleSortRect.Intersects(bibleTitleRect)
            && !bibleSortRect.Intersects(bibleCloseRect)
            && bibleTitleLabel.Visible
            && bibleTitleLabel.Size.X > 0f
            && bibleTitleLabel.GetMinimumSize().X <= bibleTitleLabel.Size.X + 0.5f;

        // 「只看未发现」开关：标题行内可见、宽高 > 0、在面板矩形内、与标题/排序/关闭不重叠；
        // 默认未按下且筛选空态隐藏；随后切到不存在的分类验证列表空态矩形与复位。
        Control bibleUndiscoveredButton = _hud.BibleUndiscoveredButton;
        Rect2 bibleUndiscoveredRect = bibleUndiscoveredButton.GetGlobalRect();
        bool bibleUndiscoveredOk = bibleUndiscoveredButton.Visible
            && bibleUndiscoveredRect.Size.X > 0f
            && bibleUndiscoveredRect.Size.Y > 0f
            && bibleUndiscoveredRect.Position.X >= bibleRect.Position.X - 0.5f
            && bibleUndiscoveredRect.Position.Y >= bibleRect.Position.Y - 0.5f
            && bibleUndiscoveredRect.End.X <= bibleRect.End.X + 0.5f
            && bibleUndiscoveredRect.End.Y <= bibleRect.End.Y + 0.5f
            && bibleUndiscoveredButton is Button undiscoveredButton
            && undiscoveredButton.Text == "只看未发现"
            && !bibleUndiscoveredRect.Intersects(bibleTitleRect)
            && !bibleUndiscoveredRect.Intersects(bibleSortRect)
            && !bibleUndiscoveredRect.Intersects(bibleCloseRect)
            && bibleTitleLabel.GetMinimumSize().X <= bibleTitleLabel.Size.X + 0.5f
            && !_hud.BibleOnlyUndiscovered
            && !_hud.BibleFilterEmptyVisible;

        _hud.SetBibleFilter("__none__");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        bool bibleFilterEmptyOk = _hud.BibleFilterEmptyVisible
            && _hud.BibleFilterEmptyText == "这一类还没有记录"
            && _hud.BibleVisibleRowCount == 0;
        Control? bibleFilterEmptyNode = null;
        foreach (Node rowNode in bibleRows.GetChildren())
        {
            if (rowNode is Control rowControl && rowControl.Visible)
            {
                bibleFilterEmptyNode = rowControl;
            }
        }

        if (bibleFilterEmptyNode is null)
        {
            bibleFilterEmptyOk = false;
        }
        else
        {
            Rect2 emptyRect = bibleFilterEmptyNode.GetGlobalRect();
            bibleFilterEmptyOk &= emptyRect.Size.X > 0f
                && emptyRect.Size.Y > 0f
                && emptyRect.Position.X >= bibleRect.Position.X - 0.5f
                && emptyRect.Position.Y >= bibleRect.Position.Y - 0.5f
                && emptyRect.End.X <= bibleRect.End.X + 0.5f
                && emptyRect.End.Y <= bibleRect.End.Y + 0.5f;
        }

        _hud.ResetBibleFilters();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        bibleFilterEmptyOk &= !_hud.BibleFilterEmptyVisible
            && _hud.BibleFilter.Length == 0;
        bibleUndiscoveredOk &= bibleFilterEmptyOk;

        // 名称搜索行：分类 tab 行下、滚动区上；占位「搜索名称」+ 88 触控清除按钮；
        // 搜索无命中走空态「没有匹配的条目 / 清除搜索」，真实信号清除后还原全量。
        Control bibleSearchRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/BiblePanel/BibleVBox/BibleSearchRow");
        LineEdit bibleSearchEdit = _hud.GetNode<LineEdit>(
            "SafeMargin/VBox/InfoSlot/BiblePanel/BibleVBox/BibleSearchRow/BibleSearchEdit");
        Button bibleSearchClear = _hud.GetNode<Button>(
            "SafeMargin/VBox/InfoSlot/BiblePanel/BibleVBox/BibleSearchRow/BibleSearchClearButton");
        Control bibleScroll = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/BiblePanel/BibleVBox/BibleScroll");
        Rect2 bibleSearchRowRect = bibleSearchRow.GetGlobalRect();
        Rect2 bibleSearchEditRect = bibleSearchEdit.GetGlobalRect();
        Rect2 bibleSearchClearRect = bibleSearchClear.GetGlobalRect();
        Rect2 bibleScrollRect = bibleScroll.GetGlobalRect();
        bool bibleSearchOk = bibleSearchRow.Visible
            && bibleSearchRow is HBoxContainer
            && bibleSearchRowRect.Size.X > 0f
            && bibleSearchRowRect.Size.Y > 0f
            && Inside(bibleSearchRowRect, bibleRect)
            && bibleSearchRowRect.Position.Y >= bibleFilterRowRect.End.Y - 0.5f
            && bibleSearchRowRect.End.Y <= bibleScrollRect.Position.Y + 0.5f
            && !bibleSearchRowRect.Intersects(bibleFilterRowRect)
            && !bibleSearchRowRect.Intersects(bibleScrollRect)
            && bibleSearchEdit.Visible
            && bibleSearchEdit.Size.X > 0f
            && bibleSearchEdit.Size.Y > 0f
            && bibleSearchEdit.PlaceholderText == "搜索名称"
            && Inside(bibleSearchEditRect, bibleRect)
            && bibleSearchClear.Visible
            && bibleSearchClear is TouchTarget
            && bibleSearchClear.Text == "清除"
            && bibleSearchClearRect.Size.X >= 88f - 0.5f
            && Mathf.Max(bibleSearchClearRect.Size.Y, TouchTarget.MinHitSize.Y) >= 88f - 0.5f
            && Inside(bibleSearchClearRect, bibleRect);
        _hud.SetBibleSearch("zzzz-no-match");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        bibleSearchOk &= _hud.BibleSearchEmptyVisible
            && _hud.BibleSearchEmptyText == "没有匹配的条目"
            && _hud.BibleVisibleRowCount == 0
            && !_hud.BibleFilterEmptyVisible;
        _hud.PressBibleSearchClear();
        bibleSearchOk &= _hud.BibleSearch == string.Empty
            && _hud.BibleSearchText == string.Empty
            && !_hud.BibleSearchEmptyVisible
            && _hud.BibleVisibleRowCount == _hud.BibleRowCount;

        // 条目详情浮层：必须完整落在竖屏内；标题与正文最长文案不得截断。
        bool bibleDetailFits = false;
        bool bibleDetailTitleFits = false;
        bool bibleDetailBodyFits = false;
        int fontDetailHandle = -1;
        for (int i = 0; i < sim.Content.Bibles.Count; i++)
        {
            BibleDef bibleDefinition = sim.Content.Bibles[i];
            if (bibleDefinition.Kind != "crop"
                || !sim.Content.Crops.TryGet(bibleDefinition.Target, out CropDef? probeCrop, out _)
                || probeCrop is null)
            {
                continue;
            }

            if (sim.World.TryFind<BibleEntry>(i, out EntityId detailEntity)
                && sim.World.Get<BibleEntry>(detailEntity).Discovered)
            {
                fontDetailHandle = i;
                break;
            }

            sim.Execute(new DiscoverBibleEntry(bibleDefinition.Id));
            fontDetailHandle = i;
            break;
        }

        if (fontDetailHandle >= 0)
        {
            _hud.OpenBibleDetail(fontDetailHandle);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Control fontDetailPanel = _hud.GetNode<Control>("BibleDetailOverlay/BibleDetailPanel");
            Label fontDetailTitle = _hud.GetNode<Label>(
                "BibleDetailOverlay/BibleDetailPanel/BibleDetailVBox/BibleDetailHeader/BibleDetailTitle");
            Control fontDetailBody = _hud.GetNode<Control>(
                "BibleDetailOverlay/BibleDetailPanel/BibleDetailVBox/BibleDetailScroll/BibleDetailBody");
            Rect2 fontDetailRect = fontDetailPanel.GetGlobalRect();
            bibleDetailFits = _hud.BibleDetailOpen
                && fontDetailPanel.Visible
                && fontDetailRect.Size.X > 0f
                && fontDetailRect.Size.Y > 0f
                && fontDetailRect.Position.X >= -0.5f
                && fontDetailRect.Position.Y >= -0.5f
                && fontDetailRect.End.X <= viewport.X + 0.5f
                && fontDetailRect.End.Y <= viewport.Y + 0.5f
                && _hud.BibleDetailRowCount >= 1;
            bibleDetailTitleFits = fontDetailTitle.Visible
                && fontDetailTitle.Size.X > 0f
                && fontDetailTitle.GetMinimumSize().X <= fontDetailTitle.Size.X + 0.5f;
            bibleDetailBodyFits = fontDetailBody.GetChildCount() > 0;
            foreach (Node lineNode in fontDetailBody.GetChildren())
            {
                if (lineNode is not Label line)
                {
                    bibleDetailBodyFits = false;
                    continue;
                }

                bibleDetailBodyFits &= line.Visible
                    && line.Size.X > 0f
                    && line.Size.Y > 0f
                    && !line.ClipText
                    && line.AutowrapMode != TextServer.AutowrapMode.Off
                    && line.GetMinimumSize().X <= line.Size.X + 0.5f;
            }

            _hud.CloseBibleDetail();
        }

        // 切换分类只切行显隐，不撑高面板；测完还原「全部」。
        Rect2 bibleRectBeforeFilter = biblePanel.GetGlobalRect();
        _hud.SetBibleFilter("product");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Rect2 bibleRectFiltered = biblePanel.GetGlobalRect();
        bibleFilterOk &= _hud.BibleVisibleRowCount == bibleProductEntries
            && Mathf.Abs(bibleRectFiltered.Size.X - bibleRectBeforeFilter.Size.X) <= 0.5f
            && Mathf.Abs(bibleRectFiltered.Size.Y - bibleRectBeforeFilter.Size.Y) <= 0.5f;
        _hud.SetBibleFilter(string.Empty);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        _hud.CloseBible();
        if (!biblesFit
            || !bibleDetailButtonsInside
            || !bibleDetailFits
            || !bibleDetailTitleFits
            || !bibleDetailBodyFits
            || !bibleFilterOk
            || !bibleSortOk
            || !bibleUndiscoveredOk
            || !bibleSearchOk)
        {
            ok = false;
        }

        // 事件日志：与图鉴同一停靠位；行数取 min(20, 日志实体数)，
        // 行矩形互不重叠、不越面板右边界；顶栏「日志」按钮不压暂停按钮。
        _hud.OpenLog();
        await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        Control logPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/LogPanel");
        Rect2 logRect = logPanel.GetGlobalRect();
        Control logRows = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/LogPanel/LogVBox/LogScroll/LogRows");
        int expectedLogRows = Math.Min(20, sim.World.Count<EventLogEntry>());
        bool logRowsOk = true;
        var logRowRects = new List<Rect2>();
        foreach (Node rowNode in logRows.GetChildren())
        {
            if (rowNode is EmptyState)
            {
                continue;
            }

            if (rowNode is not Control row)
            {
                logRowsOk = false;
                continue;
            }

            Rect2 rowRect = row.GetGlobalRect();
            logRowsOk &= rowRect.Size.X > 0f
                && rowRect.Position.X >= logRect.Position.X - 0.5f
                && rowRect.End.X <= logRect.End.X + 0.5f;
            for (int r = 0; r < logRowRects.Count; r++)
            {
                logRowsOk &= !logRowRects[r].Intersects(rowRect);
            }

            logRowRects.Add(rowRect);
        }

        bool logFits = logPanel.Visible
            && logRect.Size.Y > 0f
            && logRect.Position.X >= -0.5f
            && logRect.Position.Y >= topBarBottom - 0.5f
            && logRect.End.X <= viewport.X + 0.5f
            && logRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f
            && _hud.LogRowCount == expectedLogRows
            && logRowsOk;
        int logRowsSeen = _hud.LogRowCount;

        // 分类 tab：5 个按钮同一行、两两不相交、不越面板右边界、不低于标题栏底边。
        Control logHeader = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/LogPanel/LogVBox/HeaderRow");
        Control logFilterRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/LogPanel/LogVBox/FilterRow");
        Rect2 logHeaderRect = logHeader.GetGlobalRect();
        bool logFilterRowOk = _hud.LogFilterTabs == 5;
        var logFilterRects = new List<Rect2>();
        float logFilterY = 0f;
        foreach (Node filterNode in logFilterRow.GetChildren())
        {
            if (filterNode is not Button filterButton)
            {
                logFilterRowOk = false;
                continue;
            }

            Rect2 filterRect = filterButton.GetGlobalRect();
            if (logFilterRects.Count == 0)
            {
                logFilterY = filterRect.Position.Y;
            }

            logFilterRowOk &= filterRect.Size.X > 0f
                && filterRect.Size.Y > 0f
                && Mathf.IsEqualApprox(filterRect.Position.Y, logFilterY)
                && filterRect.Position.X >= logRect.Position.X - 0.5f
                && filterRect.End.X <= logRect.End.X + 0.5f
                && filterRect.Position.Y >= logHeaderRect.End.Y - 0.5f;
            for (int r = 0; r < logFilterRects.Count; r++)
            {
                logFilterRowOk &= !logFilterRects[r].Intersects(filterRect);
            }

            logFilterRects.Add(filterRect);
        }

        logFilterRowOk &= logFilterRects.Count == 5;

        // dev 新档预种 10 株，农场分类一定有记录，且每行仍以「第 N 天」开头。
        _hud.SetLogFilter("farm");
        bool logFarmOk = _hud.LogFilter == "farm" && _hud.LogRowCount >= 1;
        foreach (Node rowNode in logRows.GetChildren())
        {
            if (rowNode is EmptyState)
            {
                continue;
            }

            logFarmOk &= rowNode is Label farmLabel
                && farmLabel.Text.StartsWith("第 ", StringComparison.Ordinal);
        }

        _hud.SetLogFilter(string.Empty);

        // 日志搜索行：分类 tab 行下、滚动区上；占位「搜索记录」+ 88 触控清除按钮；
        // 搜索无命中走空态「没有匹配的记录 / 清除搜索」，真实信号清除后还原全量。
        Control logSearchRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/LogPanel/LogVBox/LogSearchRow");
        LineEdit logSearchEdit = _hud.GetNode<LineEdit>(
            "SafeMargin/VBox/InfoSlot/LogPanel/LogVBox/LogSearchRow/LogSearchEdit");
        Button logSearchClear = _hud.GetNode<Button>(
            "SafeMargin/VBox/InfoSlot/LogPanel/LogVBox/LogSearchRow/LogSearchClearButton");
        Control logScroll = _hud.GetNode<Control>(
            "SafeMargin/VBox/InfoSlot/LogPanel/LogVBox/LogScroll");
        Rect2 logSearchRowRect = logSearchRow.GetGlobalRect();
        Rect2 logSearchEditRect = logSearchEdit.GetGlobalRect();
        Rect2 logSearchClearRect = logSearchClear.GetGlobalRect();
        Rect2 logFilterRowRect = logFilterRow.GetGlobalRect();
        Rect2 logScrollRect = logScroll.GetGlobalRect();
        bool logSearchOk = logSearchRow.Visible
            && logSearchRow is HBoxContainer
            && logSearchRowRect.Size.X > 0f
            && logSearchRowRect.Size.Y > 0f
            && Inside(logSearchRowRect, logRect)
            && logSearchRowRect.Position.Y >= logFilterRowRect.End.Y - 0.5f
            && logSearchRowRect.End.Y <= logScrollRect.Position.Y + 0.5f
            && !logSearchRowRect.Intersects(logFilterRowRect)
            && !logSearchRowRect.Intersects(logScrollRect)
            && logSearchEdit.Visible
            && logSearchEdit.Size.X > 0f
            && logSearchEdit.Size.Y > 0f
            && logSearchEdit.PlaceholderText == "搜索记录"
            && Inside(logSearchEditRect, logRect)
            && logSearchClear.Visible
            && logSearchClear is TouchTarget
            && logSearchClear.Text == "清除"
            && logSearchClearRect.Size.X >= 88f - 0.5f
            && Mathf.Max(logSearchClearRect.Size.Y, TouchTarget.MinHitSize.Y) >= 88f - 0.5f
            && Inside(logSearchClearRect, logRect);
        _hud.SetLogSearch("zzzz-no-match");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        logSearchOk &= _hud.LogSearchEmpty
            && _hud.LogRowCount == 0
            && _hud.LogEmptyVisible
            && _hud.LogEmptyMessage == "没有匹配的记录"
            && _hud.LogEmptyActionText == "清除搜索";
        _hud.PressLogSearchClear();
        logSearchOk &= !_hud.LogSearchEmpty
            && _hud.LogSearch == string.Empty
            && !_hud.LogEmptyVisible
            && _hud.LogRowCount == expectedLogRows;
        _hud.CloseLog();

        Control logButton = _hud.GetNode<Control>(
            "SafeMargin/VBox/TopBar/TopVBox/TopRow/LogButton");
        Control pauseButton = _hud.GetNode<Control>(
            "SafeMargin/VBox/TopBar/TopVBox/TopRow/PauseButton");
        Rect2 logButtonRect = logButton.GetGlobalRect();
        Rect2 pauseButtonRect = pauseButton.GetGlobalRect();
        bool logButtonInside = logButtonRect.Size.X > 0f
            && logButtonRect.Size.Y > 0f
            && logButtonRect.Position.Y >= topBar.GlobalPosition.Y - 0.5f
            && logButtonRect.End.Y <= topBarBottom + 0.5f
            && logButtonRect.Position.X >= -0.5f
            && logButtonRect.End.X <= viewport.X + 0.5f
            && !logButtonRect.Intersects(pauseButtonRect);

        // 未读红点：先用一条真实命令产生日志让它可见，再断言完全落在「日志」按钮内。
        _simHost.TryBuyItem("watering_can");
        _hud.RefreshLogBadge();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Control logBadge = _hud.GetNode<Control>(
            "SafeMargin/VBox/TopBar/TopVBox/TopRow/LogButton/LogBadge");
        Rect2 logBadgeRect = logBadge.GetGlobalRect();
        bool logBadgeInside = logBadge.Visible
            && logBadgeRect.Size.X > 0f
            && logBadgeRect.Size.Y > 0f
            && logBadgeRect.Position.X >= logButtonRect.Position.X - 0.5f
            && logBadgeRect.Position.Y >= logButtonRect.Position.Y - 0.5f
            && logBadgeRect.End.X <= logButtonRect.End.X + 0.5f
            && logBadgeRect.End.Y <= logButtonRect.End.Y + 0.5f;
        if (!logFits || !logButtonInside || !logFilterRowOk || !logFarmOk || !logBadgeInside || !logSearchOk)
        {
            ok = false;
        }

        // 地块信息面板：生长进度条与「本轮/剩余时间」两行必须落在面板内，
        // 文字不截断，面板底边不压操作栏；1080×1920 竖屏必须完整可见。
        bool plotInfoFits = false;
        bool plotProgressInside = false;
        bool plotStateInside = false;
        bool plotValueInside = false;
        bool plotLabelsUnclipped = false;
        Rect2 plotInfoRect = default;
        Rect2 plotProgressRect = default;
        string plotInfoText = string.Empty;
        bool plotTagFits = false;
        bool plotTagClearOfTop = false;
        bool plotTagClearOfInfo = false;
        Rect2 plotTagRect = default;
        string plotTagText = string.Empty;
        if (TryFindCropPlot(sim, matureOnly: false, out int infoPlot, out _))
        {
            _world.SelectPlot(infoPlot);
            await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
            Control infoPanel = _hud.GetNode<Control>("SafeMargin/VBox/InfoSlot/InfoPanel");
            Control infoProgress = _hud.GetNode<Control>(
                "SafeMargin/VBox/InfoSlot/InfoPanel/InfoVBox/InfoProgress");
            Label infoState = _hud.GetNode<Label>(
                "SafeMargin/VBox/InfoSlot/InfoPanel/InfoVBox/StateLabel");
            Label infoValue = _hud.GetNode<Label>(
                "SafeMargin/VBox/InfoSlot/InfoPanel/InfoVBox/ValueLabel");
            Label infoStatusTag = _hud.GetNode<Label>(
                "SafeMargin/VBox/InfoSlot/InfoPanel/InfoVBox/TitleRow/StatusTag");
            plotInfoRect = infoPanel.GetGlobalRect();
            plotProgressRect = infoProgress.GetGlobalRect();
            Rect2 infoStateRect = infoState.GetGlobalRect();
            Rect2 infoValueRect = infoValue.GetGlobalRect();
            bool InsideInfoPanel(Rect2 rect) => rect.Size.X > 0f
                && rect.Size.Y > 0f
                && rect.Position.X >= plotInfoRect.Position.X - 0.5f
                && rect.Position.Y >= plotInfoRect.Position.Y - 0.5f
                && rect.End.X <= plotInfoRect.End.X + 0.5f
                && rect.End.Y <= plotInfoRect.End.Y + 0.5f;
            plotInfoFits = infoPanel.Visible
                && plotInfoRect.Size.Y > 0f
                && plotInfoRect.Position.Y >= topBarBottom - 0.5f
                && plotInfoRect.End.X <= viewport.X + 0.5f
                && plotInfoRect.End.Y <= actionBar.GlobalPosition.Y + 0.5f;
            plotProgressInside = infoProgress.Visible && InsideInfoPanel(plotProgressRect);
            plotStateInside = infoState.Visible && InsideInfoPanel(infoStateRect);
            plotValueInside = infoValue.Visible && InsideInfoPanel(infoValueRect);
            bool plotStatusTagInside = !infoStatusTag.Visible
                || InsideInfoPanel(infoStatusTag.GetGlobalRect());
            plotValueInside &= plotStatusTagInside;
            plotLabelsUnclipped = infoState.GetMinimumSize().X <= infoState.Size.X + 0.5f
                && infoValue.GetMinimumSize().X <= infoValue.Size.X + 0.5f;
            plotInfoText = "[" + infoState.Text + "] [" + infoValue.Text + "]";

            // 世界层选中标签：1080×1920 内完整可见，且不被顶栏与信息面板矩形覆盖。
            plotTagRect = _hud.PlotTagRect;
            plotTagText = _hud.PlotTagText;
            plotTagFits = _hud.PlotTagVisible
                && plotTagText.Length > 0
                && plotTagRect.Size.X > 0f
                && plotTagRect.Size.Y > 0f
                && plotTagRect.Position.X >= -0.5f
                && plotTagRect.Position.Y >= -0.5f
                && plotTagRect.End.X <= viewport.X + 0.5f
                && plotTagRect.End.Y <= viewport.Y + 0.5f;
            plotTagClearOfTop = plotTagRect.Position.Y >= topBarBottom - 0.5f;
            plotTagClearOfInfo = !plotTagRect.Intersects(plotInfoRect);
        }

        if (!plotInfoFits
            || !plotProgressInside
            || !plotStateInside
            || !plotValueInside
            || !plotLabelsUnclipped
            || !plotTagFits
            || !plotTagClearOfTop
            || !plotTagClearOfInfo)
        {
            ok = false;
        }

        // 道具面板：第 4 个 tab 与 6 行道具必须落在 258 高的 PanelBody 内；
        // 每行的「买」「用」「用在此地块」不能越出面板且两两不重叠，
        // 目标标签必须落在 ItemHeader 内且不压金币，4 个 tab 互不重叠。
        if (TryFindCropPlot(sim, matureOnly: false, out int itemTargetPlot, out _))
        {
            _world.SelectPlot(itemTargetPlot);
        }

        _hud.OpenItems();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Control panelBodyForItems = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody");
        Control itemPanel = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ItemPanel");
        Control itemRows = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ItemPanel/ItemScroll/ItemRows");
        Rect2 itemRect = itemPanel.GetGlobalRect();
        float panelBodyBottomForItems = panelBodyForItems.GlobalPosition.Y + panelBodyForItems.Size.Y;
        bool itemsFit = itemPanel.Visible
            && itemRect.Size.Y > 0f
            && itemRect.End.Y <= panelBodyBottomForItems + 0.5f
            && _hud.ItemRowCount == sim.Content.Items.Count;
        bool itemButtonsInside = itemPanel.Visible;
        Control itemScroll = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ItemPanel/ItemScroll");
        Rect2 itemScrollRect = itemScroll.GetGlobalRect();
        Rect2 itemRowsRect = itemRows.GetGlobalRect();
        bool itemScrollClipOk = itemScroll.ClipContents
            && itemRowsRect.Position.X >= itemRect.Position.X - 0.5f
            && itemRowsRect.End.X <= itemRect.End.X + 0.5f;
        itemButtonsInside &= itemScrollClipOk;
        bool itemButtonsSeparated = itemPanel.Visible;
        int itemButtonsSeen = 0;
        int itemDetailButtonsSeen = 0;
        bool itemDetailRowsOk = true;
        bool itemDescriptionsVisible = true;
        string itemButtonsDetail = string.Empty;
        foreach (Node rowNode in itemRows.GetChildren())
        {
            int rowButtonCount = 0;
            int rowDetailButtons = 0;
            var rowButtonRects = new List<Rect2>(4);
            foreach (Node child in rowNode.GetChildren())
            {
                if (child is not Button button)
                {
                    continue;
                }

                itemButtonsSeen++;
                rowButtonCount++;
                Rect2 buttonRect = button.GetGlobalRect();
                rowButtonRects.Add(buttonRect);
                if (button.Text == "详情")
                {
                    rowDetailButtons++;
                    if (button is TouchTarget && buttonRect.Size.X >= 96f - 0.5f)
                    {
                        itemDetailButtonsSeen++;
                    }
                }

                // 搜索行加入后固定 258 面板的滚动视口变矮，视口外行由 ScrollContainer 裁切：
                // 按钮要么整体落在面板内，要么落在被裁切的滚动内容内且滚动内容宽度不越面板。
                bool inside = buttonRect.Size.X > 0f
                    && buttonRect.Size.Y > 0f
                    && ((buttonRect.Position.X >= itemRect.Position.X - 0.5f
                            && buttonRect.Position.Y >= itemRect.Position.Y - 0.5f
                            && buttonRect.End.X <= itemRect.End.X + 0.5f
                            && buttonRect.End.Y <= itemRect.End.Y + 0.5f)
                        || (itemScrollClipOk && Inside(buttonRect, itemRowsRect)));
                if (!inside && itemButtonsDetail.Length == 0)
                {
                    itemButtonsDetail = button.Text + "@"
                        + buttonRect.Position.X.ToString("0.0") + ","
                        + buttonRect.Position.Y.ToString("0.0") + " "
                        + buttonRect.Size.X.ToString("0.0") + "x"
                        + buttonRect.Size.Y.ToString("0.0");
                }

                itemButtonsInside &= inside;
            }

            itemButtonsSeparated &= rowButtonCount == 4;
            itemDetailRowsOk &= rowDetailButtons == 1;
            if (rowNode.GetChildCount() > 2
                && rowNode.GetChild(2) is Label descriptionLabel)
            {
                itemDescriptionsVisible &=
                    descriptionLabel.GetGlobalRect().Size.X > 0f;
            }
            else
            {
                itemDescriptionsVisible = false;
            }

            for (int a = 0; a < rowButtonRects.Count; a++)
            {
                for (int b = a + 1; b < rowButtonRects.Count; b++)
                {
                    itemButtonsSeparated &= !rowButtonRects[a].Intersects(rowButtonRects[b]);
                }
            }
        }

        Control itemHeader = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ItemPanel/ItemHeader");
        Control itemGold = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ItemPanel/ItemHeader/ItemGold");
        Control itemTarget = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ItemPanel/ItemHeader/ItemTarget");
        Rect2 itemHeaderRect = itemHeader.GetGlobalRect();
        Rect2 itemGoldRect = itemGold.GetGlobalRect();
        Rect2 itemTargetRect = itemTarget.GetGlobalRect();
        bool itemTargetInside = itemTargetRect.Size.X > 0f
            && itemTargetRect.Size.Y > 0f
            && itemTargetRect.Position.X >= itemHeaderRect.Position.X - 0.5f
            && itemTargetRect.Position.Y >= itemHeaderRect.Position.Y - 0.5f
            && itemTargetRect.End.X <= itemHeaderRect.End.X + 0.5f
            && itemTargetRect.End.Y <= itemHeaderRect.End.Y + 0.5f;
        bool itemTargetSeparated = !itemTargetRect.Intersects(itemGoldRect);

        Control tabsRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/TabsRow");
        Rect2 tabsRect = tabsRow.GetGlobalRect();
        Control[] tabButtons =
        {
            _hud.GetNode<Control>("SafeMargin/VBox/ActionBar/BottomVBox/TabsRow/ActionTab"),
            _hud.GetNode<Control>("SafeMargin/VBox/ActionBar/BottomVBox/TabsRow/WarehouseTab"),
            _hud.GetNode<Control>("SafeMargin/VBox/ActionBar/BottomVBox/TabsRow/SeedTab"),
            _hud.GetNode<Control>("SafeMargin/VBox/ActionBar/BottomVBox/TabsRow/ItemTab"),
            _hud.GetNode<Control>("SafeMargin/VBox/ActionBar/BottomVBox/TabsRow/BuildTab"),
        };
        bool tabsInside = true;
        var tabRects = new Rect2[tabButtons.Length];
        for (int i = 0; i < tabButtons.Length; i++)
        {
            tabRects[i] = tabButtons[i].GetGlobalRect();
            tabsInside &= tabRects[i].Size.X > 0f
                && tabRects[i].Size.Y > 0f
                && tabRects[i].Position.X >= tabsRect.Position.X - 0.5f
                && tabRects[i].Position.Y >= tabsRect.Position.Y - 0.5f
                && tabRects[i].End.X <= tabsRect.End.X + 0.5f
                && tabRects[i].End.Y <= tabsRect.End.Y + 0.5f;
        }

        for (int i = 0; i < tabRects.Length; i++)
        {
            for (int j = i + 1; j < tabRects.Length; j++)
            {
                tabsInside &= !tabRects[i].Intersects(tabRects[j]);
            }
        }

        // 道具名称搜索行：位于 ItemHeader 与 ItemScroll 之间；占位「搜索名称」+ 触控清除按钮；
        // 命中过滤只切行显隐，无命中走搜索空态「没有匹配的道具 / 清除搜索」，清除后还原全量。
        Control itemSearchRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ItemPanel/ItemSearchRow");
        LineEdit itemSearchEdit = _hud.GetNode<LineEdit>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ItemPanel/ItemSearchRow/ItemSearchEdit");
        Button itemSearchClear = _hud.GetNode<Button>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ItemPanel/ItemSearchRow/ItemSearchClearButton");
        Rect2 itemSearchRowRect = itemSearchRow.GetGlobalRect();
        Rect2 itemSearchEditRect = itemSearchEdit.GetGlobalRect();
        Rect2 itemSearchClearRect = itemSearchClear.GetGlobalRect();
        bool itemSearchOk = itemSearchRow.Visible
            && itemSearchRow is HBoxContainer
            && itemSearchRowRect.Size.X > 0f
            && itemSearchRowRect.Size.Y > 0f
            && itemHeader.GetIndex() < itemSearchRow.GetIndex()
            && itemSearchRow.GetIndex() < itemScroll.GetIndex()
            && itemSearchRowRect.Position.Y >= itemHeader.GetGlobalRect().End.Y - 0.5f
            && itemSearchRowRect.End.Y <= itemScrollRect.Position.Y + 0.5f
            && !itemSearchRowRect.Intersects(itemScrollRect)
            && itemSearchEdit.Visible
            && itemSearchEdit.IsVisibleInTree()
            && itemSearchEdit.Size.X > 0f
            && itemSearchEdit.Size.Y >= 56f - 0.5f
            && itemSearchEdit.PlaceholderText == "搜索名称"
            && itemSearchEdit.ClearButtonEnabled
            && Inside(itemSearchEditRect, itemPanel.GetGlobalRect())
            && itemSearchClear.Visible
            && itemSearchClear.IsVisibleInTree()
            && itemSearchClear is TouchTarget
            && itemSearchClear.Text == "清除"
            && itemSearchClear.Size.X >= 88f - 0.5f
            && itemSearchClear.Size.Y >= 56f - 0.5f
            && Inside(itemSearchClearRect, itemPanel.GetGlobalRect())
            && !itemSearchEditRect.Intersects(itemSearchClearRect)
            && _hud.ItemSearch == string.Empty
            && _hud.ItemSearchText == string.Empty
            && !_hud.ItemSearchEmpty
            && !_hud.ItemSearchEmptyVisible
            && _hud.ItemVisibleRowCount == sim.Content.Items.Count;
        string itemSearchQuery = string.Empty;
        if (sim.Content.Items.Count > 0)
        {
            string probeName = (sim.Content.Items[0].Name ?? string.Empty).Trim();
            itemSearchQuery = probeName.Length >= 2
                ? probeName.Substring(0, 2)
                : probeName;
        }

        string itemSearchNormalized = itemSearchQuery.Trim().ToLowerInvariant();
        int itemSearchMatches = 0;
        for (int i = 0; i < sim.Content.Items.Count; i++)
        {
            string definitionName = sim.Content.Items[i].Name ?? string.Empty;
            if (itemSearchNormalized.Length == 0
                || definitionName.ToLowerInvariant()
                    .Contains(itemSearchNormalized, StringComparison.Ordinal))
            {
                itemSearchMatches++;
            }
        }

        _hud.SetItemSearch(itemSearchQuery);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        itemSearchOk &= itemSearchQuery.Length > 0
            && itemSearchMatches > 0
            && _hud.ItemSearch == itemSearchNormalized
            && _hud.ItemVisibleRowCount == itemSearchMatches
            && !_hud.ItemSearchEmpty;
        _hud.SetItemSearch("__none__");
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        itemSearchOk &= _hud.ItemSearchEmpty
            && _hud.ItemSearchEmptyVisible
            && _hud.ItemVisibleRowCount == 0
            && _hud.ItemSearchEmptyText == "没有匹配的道具"
            && _hud.ItemSearchEmptyActionText == "清除搜索";
        Control? itemSearchEmptyNode = _hud.GetNodeOrNull<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ItemPanel/EmptyStateSearch");
        itemSearchOk &= itemSearchEmptyNode is not null
            && itemSearchEmptyNode.Visible
            && Inside(itemSearchEmptyNode.GetGlobalRect(), itemPanel.GetGlobalRect());
        _hud.ClearItemSearch();
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        itemSearchOk &= _hud.ItemSearch == string.Empty
            && itemSearchEdit.Text == string.Empty
            && _hud.ItemVisibleRowCount == sim.Content.Items.Count
            && !_hud.ItemSearchEmpty
            && !_hud.ItemSearchEmptyVisible;

        // 道具类型筛选行：位于 ItemSearchRow 与 ItemScroll 之间，行高不被撑高；
        // 按钮依次「全部」+ 枚举顺序类型名、尺寸 88/112×56、互不重叠且在面板内；
        // 切档只改可见行数，复位回「全部」还原全表。
        Control itemFilterRow = _hud.GetNode<Control>(
            "SafeMargin/VBox/ActionBar/BottomVBox/PanelBody/ItemPanel/ItemFilterRow");
        Rect2 itemFilterRowRect = itemFilterRow.GetGlobalRect();
        ItemKind[] itemFilterKinds =
        {
            ItemKind.Water,
            ItemKind.Work,
            ItemKind.Price,
            ItemKind.Quantity,
        };
        string[] itemFilterKindKeys = { "water", "work", "price", "quantity" };
        string[] itemFilterKindLabels = { "浇水", "工量", "加价", "增产" };
        var itemFilterLabels = new List<string> { "全部" };
        var itemFilterWidths = new List<float> { 88f };
        string firstItemFilterKey = string.Empty;
        int firstItemFilterExpected = 0;
        for (int k = 0; k < itemFilterKinds.Length; k++)
        {
            int kindCount = 0;
            for (int i = 0; i < sim.Content.Items.Count; i++)
            {
                if (sim.Content.Items[i].Kind == itemFilterKinds[k])
                {
                    kindCount++;
                }
            }

            if (kindCount == 0)
            {
                continue;
            }

            if (firstItemFilterKey.Length == 0)
            {
                firstItemFilterKey = itemFilterKindKeys[k];
                firstItemFilterExpected = kindCount;
            }

            itemFilterLabels.Add(itemFilterKindLabels[k]);
            itemFilterWidths.Add(112f);
        }

        int itemFilterTabCount = _hud.ItemFilterTabs;
        int itemRowCountBeforeFilter = _hud.ItemRowCount;
        var itemFilterRects = new List<Rect2>();
        bool defaultItemFilterPressed = _hud.ItemFilterPressedAt(0);
        for (int i = 1; i < itemFilterTabCount; i++)
        {
            defaultItemFilterPressed &= !_hud.ItemFilterPressedAt(i);
        }

        bool itemFilterOk = itemPanel.Visible
            && itemFilterRow.Visible
            && itemFilterRow.IsVisibleInTree()
            && itemFilterRow is HBoxContainer
            && itemFilterRow.GetParent() == itemPanel
            && itemFilterRow.GetIndex() > itemSearchRow.GetIndex()
            && itemFilterRow.GetIndex() < itemScroll.GetIndex()
            && itemFilterRowRect.Size.X > 0f
            && itemFilterRowRect.Size.Y > 0f
            && itemFilterRowRect.Size.Y <= 56.5f
            && itemFilterRowRect.Position.Y >= itemSearchRowRect.End.Y - 0.5f
            && itemFilterRowRect.End.Y <= itemScrollRect.Position.Y + 0.5f
            && Inside(itemFilterRowRect, itemPanel.GetGlobalRect())
            && _hud.ItemFilter == string.Empty
            && itemFilterTabCount == itemFilterLabels.Count
            && defaultItemFilterPressed
            && _hud.ItemVisibleRowCount == _hud.ItemRowCount
            && _hud.ItemRowCount == sim.Content.Items.Count;
        for (int i = 0; i < itemFilterLabels.Count; i++)
        {
            Button itemFilterButton = _hud.ItemFilterButton(i);
            if (itemFilterButton is null)
            {
                itemFilterOk = false;
                continue;
            }

            Rect2 itemFilterRect = itemFilterButton.GetGlobalRect();
            bool singleOk = itemFilterButton is TouchTarget
                && itemFilterButton.Visible
                && itemFilterButton.IsVisibleInTree()
                && itemFilterButton.Text == itemFilterLabels[i]
                && _hud.ItemFilterTextAt(i) == itemFilterLabels[i]
                && itemFilterButton.GetParent() == itemFilterRow
                && itemFilterButton.Size.X >= itemFilterWidths[i] - 0.5f
                && itemFilterButton.Size.Y >= 56f - 0.5f
                && Inside(itemFilterRect, itemPanel.GetGlobalRect());
            for (int r = 0; r < itemFilterRects.Count; r++)
            {
                singleOk &= !OverlapBeyondHalf(itemFilterRects[r], itemFilterRect);
            }

            itemFilterRects.Add(itemFilterRect);
            itemFilterOk &= singleOk;
        }

        if (firstItemFilterKey.Length > 0)
        {
            _hud.SetItemFilter(firstItemFilterKey);
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            itemFilterOk &= _hud.ItemFilter == firstItemFilterKey
                && _hud.ItemFilterPressedAt(1)
                && !_hud.ItemFilterPressedAt(0)
                && (firstItemFilterExpected > 0
                    ? _hud.ItemVisibleRowCount == firstItemFilterExpected
                        && !_hud.ItemFilterEmptyVisible
                    : _hud.ItemVisibleRowCount == 0 && _hud.ItemFilterEmptyVisible)
                && _hud.ItemRowCount == itemRowCountBeforeFilter;
            _hud.SetItemFilter(string.Empty);
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            itemFilterOk &= _hud.ItemFilter == string.Empty
                && _hud.ItemFilterPressedAt(0)
                && _hud.ItemVisibleRowCount == _hud.ItemRowCount
                && _hud.ItemRowCount == itemRowCountBeforeFilter;
        }

        // 第 113 项：排序循环按钮挂在 ItemFilterRow 行尾（类型 tab 之后），170×56 TouchTarget、
        // 默认文案「排序：默认」、非 ToggleMode / 无 ButtonGroup；真实 Pressed 信号四档循环 +
        // 现场按 Id / Name / Price 现算首 Id；三档布局下不越面板与视口、与全部 tab 不重叠。
        _hud.SetItemSearch(string.Empty);
        _hud.SetItemFilter(string.Empty);
        _hud.SetItemSort(string.Empty);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        Button itemSortButton = _hud.ItemSortButtonNode;
        Rect2 itemSortRect = itemSortButton.GetGlobalRect();
        var itemSortTabs = new List<Rect2>();

        int itemSortTotal = sim.Content.Items.Count;
        var itemSortIds = new string[itemSortTotal];
        var itemSortNames = new string[itemSortTotal];
        var itemSortCosts = new long[itemSortTotal];
        for (int h = 0; h < itemSortTotal; h++)
        {
            ItemDef itemSortDef = sim.Content.Items[h];
            itemSortIds[h] = itemSortDef.Id;
            itemSortNames[h] = itemSortDef.Name ?? string.Empty;
            itemSortCosts[h] = itemSortDef.Price;
        }

        int[] ItemSortOrder(Comparison<int> compare)
        {
            var order = new List<int>(itemSortTotal);
            for (int h = 0; h < itemSortTotal; h++)
            {
                order.Add(h);
            }

            order.Sort(compare);
            return order.ToArray();
        }

        int[] itemSortNameOrder = ItemSortOrder((a, b) =>
        {
            int primary = string.CompareOrdinal(
                itemSortNames[a].ToLowerInvariant(),
                itemSortNames[b].ToLowerInvariant());
            if (primary != 0)
            {
                return primary;
            }

            int exact = string.CompareOrdinal(itemSortNames[a], itemSortNames[b]);
            return exact != 0 ? exact : a.CompareTo(b);
        });
        int[] itemSortPriceAscOrder = ItemSortOrder((a, b) =>
        {
            int primary = itemSortCosts[a].CompareTo(itemSortCosts[b]);
            return primary != 0 ? primary : a.CompareTo(b);
        });
        int[] itemSortPriceDescOrder = ItemSortOrder((a, b) =>
        {
            int primary = itemSortCosts[b].CompareTo(itemSortCosts[a]);
            return primary != 0 ? primary : a.CompareTo(b);
        });
        string ItemSortFirstId(int[] order) =>
            itemSortTotal > 0 ? itemSortIds[order[0]] : string.Empty;

        Vector2 itemSortViewport = GetViewport().GetVisibleRect().Size;
        bool itemSortOk = itemPanel.Visible
            && itemSortButton is TouchTarget itemSortTarget
            && itemSortButton.Visible
            && itemSortButton.IsVisibleInTree()
            && itemSortButton.Name == "ItemSortButton"
            && itemSortButton.Text == "排序：默认"
            && itemSortButton.GetParent() == itemFilterRow
            && !itemSortTarget.ToggleMode
            && itemSortButton.ButtonGroup is null
            && itemSortButton.Size.X >= 170f - 0.5f
            && itemSortButton.Size.Y >= 56f - 0.5f
            && itemSortRect.Size.X >= 170f - 0.5f
            && itemSortRect.Size.Y >= 56f - 0.5f
            && Inside(itemSortRect, itemPanel.GetGlobalRect())
            && itemSortRect.Position.X >= -0.5f
            && itemSortRect.Position.Y >= -0.5f
            && itemSortRect.End.X <= itemSortViewport.X + 0.5f
            && itemSortRect.End.Y <= itemSortViewport.Y + 0.5f
            && itemFilterRow.GetChildCount() == itemFilterTabCount + 1
            && itemFilterRow.GetChild(itemFilterTabCount) == itemSortButton
            && _hud.ItemFilterTabs == itemFilterTabCount
            && _hud.ItemFilter == string.Empty
            && _hud.ItemSort == string.Empty
            && _hud.ItemSortLabel == "排序：默认";
        for (int i = 0; i < itemFilterTabCount; i++)
        {
            Button itemSortTab = _hud.ItemFilterButton(i);
            Rect2 itemSortTabRect = itemSortTab is not null ? itemSortTab.GetGlobalRect() : default;
            itemSortTabs.Add(itemSortTabRect);
            itemSortOk &= itemSortTab is not null
                && itemFilterRow.GetChild(i) == itemSortTab
                && !OverlapBeyondHalf(itemSortTabRect, itemSortRect)
                && Inside(itemSortTabRect, itemPanel.GetGlobalRect());
        }

        _hud.ItemSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        itemSortOk &= _hud.ItemSort == "name"
            && _hud.ItemSortLabel == "排序：名称"
            && _hud.ItemSortButtonNode.Text == _hud.ItemSortLabel;
        if (itemSortTotal > 0)
        {
            itemSortOk &= _hud.ItemRowIdAt(0) == ItemSortFirstId(itemSortNameOrder);
        }

        _hud.ItemSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        itemSortOk &= _hud.ItemSort == "priceAsc"
            && _hud.ItemSortLabel == "排序：单价↑"
            && _hud.ItemSortButtonNode.Text == _hud.ItemSortLabel;
        if (itemSortTotal > 0)
        {
            itemSortOk &= _hud.ItemRowIdAt(0) == ItemSortFirstId(itemSortPriceAscOrder);
        }

        _hud.ItemSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        itemSortOk &= _hud.ItemSort == "priceDesc"
            && _hud.ItemSortLabel == "排序：单价↓"
            && _hud.ItemSortButtonNode.Text == _hud.ItemSortLabel;
        if (itemSortTotal > 0)
        {
            itemSortOk &= _hud.ItemRowIdAt(0) == ItemSortFirstId(itemSortPriceDescOrder);
        }

        _hud.ItemSortButtonNode.EmitSignal(Button.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        itemSortOk &= _hud.ItemSort == string.Empty
            && _hud.ItemSortLabel == "排序：默认"
            && _hud.ItemSortButtonNode.Text == _hud.ItemSortLabel;
        if (itemSortTotal > 0)
        {
            itemSortOk &= _hud.ItemRowIdAt(0) == itemSortIds[0];
        }

        _hud.SetItemSort("priceAsc");
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        itemSortOk &= _hud.ItemSortLabel == "排序：单价↑";
        if (itemSortTotal > 0)
        {
            itemSortOk &= _hud.ItemRowIdAt(0) == ItemSortFirstId(itemSortPriceAscOrder);
        }

        _hud.SetItemSort(string.Empty);
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);

        bool tierItemSortTiersOk = true;
        foreach (LayoutTier tier in LayoutTiers)
        {
            _hud.SetItemSort(string.Empty);
            _hud.RefreshItems();
            tierItemSortTiersOk &= await ApplyLayoutSizeAsync(tier.Width, tier.Height);
            await TwoLayoutFramesAsync();
            Rect2 tierItemRect = itemPanel.GetGlobalRect();
            Rect2 tierSortRect = _hud.ItemSortButtonNode.GetGlobalRect();
            Vector2 tierViewport = GetViewport().GetVisibleRect().Size;
            float tierPanelBodyBottom = panelBodyForItems.GlobalPosition.Y
                + panelBodyForItems.Size.Y;
            bool TierItemSortInsidePanel(Rect2 inner) =>
                inner.Position.X >= tierItemRect.Position.X - 0.5f
                && inner.Position.Y >= tierItemRect.Position.Y - 0.5f
                && inner.End.X <= tierItemRect.End.X + 0.5f
                && inner.End.Y <= tierItemRect.End.Y + 0.5f;
            tierItemSortTiersOk &= tierItemRect.Size.Y > 0f
                && tierItemRect.End.Y <= tierPanelBodyBottom + 0.5f
                && tierItemRect.Position.X >= -0.5f
                && tierItemRect.Position.Y >= -0.5f
                && tierItemRect.End.X <= tierViewport.X + 0.5f
                && tierItemRect.End.Y <= tierViewport.Y + 0.5f
                && tierSortRect.Size.X >= 170f - 0.5f
                && tierSortRect.Size.Y >= 56f - 0.5f
                && TierItemSortInsidePanel(tierSortRect)
                && tierSortRect.Position.X >= -0.5f
                && tierSortRect.Position.Y >= -0.5f
                && tierSortRect.End.X <= tierViewport.X + 0.5f
                && tierSortRect.End.Y <= tierViewport.Y + 0.5f
                && itemFilterRow.GetChildCount() == itemFilterTabCount + 1
                && itemFilterRow.GetChild(itemFilterTabCount) == _hud.ItemSortButtonNode;
            for (int i = 0; i < itemFilterTabCount; i++)
            {
                Button tierTab = _hud.ItemFilterButton(i);
                Rect2 tierTabRect = tierTab.GetGlobalRect();
                tierItemSortTiersOk &= itemFilterRow.GetChild(i) == tierTab
                    && !OverlapBeyondHalf(tierTabRect, tierSortRect);
            }
        }

        tierItemSortTiersOk &= await ApplyLayoutSizeAsync(1080, 1920);
        await TwoLayoutFramesAsync();
        itemSortOk &= tierItemSortTiersOk;

        _hud.SetItemSort(string.Empty);
        _hud.RefreshItems();

        if (!itemsFit || !itemButtonsInside || !itemButtonsSeparated
            || !itemTargetInside || !itemTargetSeparated || !tabsInside
            || itemDetailButtonsSeen != sim.Content.Items.Count
            || !itemDetailRowsOk || !itemDescriptionsVisible
            || !itemSearchOk || !itemFilterOk || !itemSortOk)
        {
            ok = false;
        }

        report.AppendLine(
            "shop_fits=" + shopFits
            + " shop_rect=" + shopRect.Position.X.ToString("0.0") + "," + shopRect.Position.Y.ToString("0.0")
            + " " + shopRect.Size.X.ToString("0.0") + "x" + shopRect.Size.Y.ToString("0.0")
            + " shop_bottom=" + shopRect.End.Y.ToString("0.0")
            + " action_top=" + actionBar.GlobalPosition.Y.ToString("0.0")
            + " shop_rows=" + _hud.ShopRowCount + "/" + sim.Content.Animals.Count
            + " shop_search=" + shopSearchOk
            + " shop_filter=" + shopFilterOk
            + " shop_filter_canbuy=" + shopFilterCanBuyCount
            + " shop_filter_row=" + shopFilterRowRect.Position.X.ToString("0.0") + ","
            + shopFilterRowRect.Position.Y.ToString("0.0") + " "
            + shopFilterRowRect.Size.X.ToString("0.0") + "x"
            + shopFilterRowRect.Size.Y.ToString("0.0")
            + " shop_sort=" + shopSortOk
            + " shop_sort_rect=" + shopSortRect.Position.X.ToString("0.0") + ","
            + shopSortRect.Position.Y.ToString("0.0") + " "
            + shopSortRect.Size.X.ToString("0.0") + "x"
            + shopSortRect.Size.Y.ToString("0.0")
            + " shop_search_row=" + shopSearchRowRect.Position.X.ToString("0.0") + ","
            + shopSearchRowRect.Position.Y.ToString("0.0") + " "
            + shopSearchRowRect.Size.X.ToString("0.0") + "x"
            + shopSearchRowRect.Size.Y.ToString("0.0")
            + " shop_search_hits=" + shopSearchQueryHits
            + " requests_fits=" + requestsFit
            + " request_rect=" + requestRect.Position.X.ToString("0.0") + "," + requestRect.Position.Y.ToString("0.0")
            + " " + requestRect.Size.X.ToString("0.0") + "x" + requestRect.Size.Y.ToString("0.0")
            + " request_bottom=" + requestRect.End.Y.ToString("0.0")
            + " request_rows=" + _hud.RequestRowCount + "/" + sim.Content.Requests.Count
            + " request_crop_rows=" + requestCropRowsSeen + "/" + expectedRequestCropRows
            + " request_crop_rows_ok=" + requestCropRowsOk
            + " request_crop_detail=" + requestCropDetail
            + " request_search=" + requestSearchOk
            + " request_filter=" + requestFilterOk
            + " request_sort=" + requestSortOk
            + " request_sort_rect=" + requestSortRect.Position.X.ToString("0.0") + ","
            + requestSortRect.Position.Y.ToString("0.0") + " "
            + requestSortRect.Size.X.ToString("0.0") + "x"
            + requestSortRect.Size.Y.ToString("0.0")
            + " skills_fits=" + skillsFit
            + " skill_rect=" + skillRect.Position.X.ToString("0.0") + "," + skillRect.Position.Y.ToString("0.0")
            + " " + skillRect.Size.X.ToString("0.0") + "x" + skillRect.Size.Y.ToString("0.0")
            + " skill_bottom=" + skillRect.End.Y.ToString("0.0")
            + " skill_rows=" + _hud.SkillShopRowCount + "/" + skillSlotCount
            + " skill_owned=" + skillOwnedOk
            + " skill_owned_sort=" + skillOwnedSortOk
            + " skill_owned_search=" + skillOwnedSearchOk
            + " skill_owned_rarity=" + skillOwnedRarityOk
            + " bibles_fits=" + biblesFit
            + " bible_rect=" + bibleRect.Position.X.ToString("0.0") + "," + bibleRect.Position.Y.ToString("0.0")
            + " " + bibleRect.Size.X.ToString("0.0") + "x" + bibleRect.Size.Y.ToString("0.0")
            + " bible_bottom=" + bibleRect.End.Y.ToString("0.0")
            + " bible_rows=" + _hud.BibleRowCount + "/" + sim.Content.Bibles.Count
            + " bible_sort=" + bibleSortOk
            + " bible_undiscovered=" + bibleUndiscoveredOk
            + " bible_search=" + bibleSearchOk
            + " bible_filter=" + bibleFilterOk
            + " bible_detail_buttons_inside=" + bibleDetailButtonsInside
            + " bible_detail_buttons=" + bibleDetailButtonsSeen + "/" + sim.Content.Bibles.Count
            + " bible_detail_fits=" + bibleDetailFits
            + " bible_detail_title_fits=" + bibleDetailTitleFits
            + " bible_detail_body_fits=" + bibleDetailBodyFits
            + " log_fits=" + logFits
            + " log_rect=" + logRect.Position.X.ToString("0.0") + "," + logRect.Position.Y.ToString("0.0")
            + " " + logRect.Size.X.ToString("0.0") + "x" + logRect.Size.Y.ToString("0.0")
            + " log_bottom=" + logRect.End.Y.ToString("0.0")
            + " log_rows=" + logRowsSeen + "/" + expectedLogRows
            + " log_button_inside=" + logButtonInside
            + " log_filter_tabs=" + _hud.LogFilterTabs + " log_filter_row_ok=" + logFilterRowOk
            + " log_farm_ok=" + logFarmOk
            + " log_badge_inside=" + logBadgeInside
            + " log_badge_rect=" + logBadgeRect.Position.X.ToString("0.0") + ","
            + logBadgeRect.Position.Y.ToString("0.0") + " "
            + logBadgeRect.Size.X.ToString("0.0") + "x"
            + logBadgeRect.Size.Y.ToString("0.0")
            + " log_search=" + logSearchOk
            + " items_fits=" + itemsFit
            + " item_rect=" + itemRect.Position.X.ToString("0.0") + "," + itemRect.Position.Y.ToString("0.0")
            + " " + itemRect.Size.X.ToString("0.0") + "x" + itemRect.Size.Y.ToString("0.0")
            + " item_bottom=" + itemRect.End.Y.ToString("0.0")
            + " panel_body_bottom=" + panelBodyBottomForItems.ToString("0.0")
            + " item_rows=" + _hud.ItemRowCount + "/" + sim.Content.Items.Count
            + " item_search=" + itemSearchOk
            + " item_filter=" + itemFilterOk
            + " item_sort=" + itemSortOk
            + " item_sort_rect=" + itemSortRect.Position.X.ToString("0.0") + ","
            + itemSortRect.Position.Y.ToString("0.0") + " "
            + itemSortRect.Size.X.ToString("0.0") + "x"
            + itemSortRect.Size.Y.ToString("0.0")
            + " item_buttons_inside=" + itemButtonsInside
            + " item_buttons_separated=" + itemButtonsSeparated
            + " item_buttons_seen=" + itemButtonsSeen
            + " item_target_inside=" + itemTargetInside
            + " item_target_separated=" + itemTargetSeparated
            + " item_target=" + _hud.ItemTargetLabel
            + " item_bad=" + itemButtonsDetail
            + " item_detail_buttons=" + itemDetailButtonsSeen + "/" + sim.Content.Items.Count
            + " tabs_inside=" + tabsInside
            + " plot_info_fits=" + plotInfoFits
            + " plot_info_rect=" + plotInfoRect.Position.X.ToString("0.0") + ","
            + plotInfoRect.Position.Y.ToString("0.0") + " "
            + plotInfoRect.Size.X.ToString("0.0") + "x" + plotInfoRect.Size.Y.ToString("0.0")
            + " plot_info_bottom=" + plotInfoRect.End.Y.ToString("0.0")
            + " plot_progress_rect=" + plotProgressRect.Position.X.ToString("0.0") + ","
            + plotProgressRect.Position.Y.ToString("0.0") + " "
            + plotProgressRect.Size.X.ToString("0.0") + "x" + plotProgressRect.Size.Y.ToString("0.0")
            + " plot_progress_inside=" + plotProgressInside
            + " plot_state_inside=" + plotStateInside
            + " plot_value_inside=" + plotValueInside
            + " plot_labels_unclipped=" + plotLabelsUnclipped
            + " plot_text=" + plotInfoText
            + " plot_tag_fits=" + plotTagFits
            + " plot_tag_clear_top=" + plotTagClearOfTop
            + " plot_tag_clear_info=" + plotTagClearOfInfo
            + " plot_tag_rect=" + plotTagRect.Position.X.ToString("0.0") + ","
            + plotTagRect.Position.Y.ToString("0.0") + " "
            + plotTagRect.Size.X.ToString("0.0") + "x" + plotTagRect.Size.Y.ToString("0.0")
            + " plot_tag_text=" + plotTagText
            + " detail_fits=" + detailFits);
        return ok;
    }
}
