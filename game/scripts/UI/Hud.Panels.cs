using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Game.Assets;
using Funfun.Game.Sim;
using Funfun.Game.World;
using Godot;


namespace Funfun.Game.UI;

public partial class Hud : Control
{
    public void OpenWarehouse() => SetMode(BottomMode.Warehouse);

    public void OpenSeeds() => SetMode(BottomMode.Seed);

    public void OpenActions() => SetMode(BottomMode.Action);

    /// <summary>打开动物商店；与信息面板互斥，先收起当前选中详情。</summary>
    public void OpenShop()
    {
        CancelBuildMode();
        CloseItems();
        _infoPanel.Clear();
        ApplyBottomLayout();
        _skillShopPanel.ClosePanel();
        CloseBible();
        CloseWorkers();
        CloseGathering();
        CloseVehicles();
        CloseGrowth();
        CloseTown();
        CloseTours();
        CloseContests();
        CloseLog();
        _shopPanel.OpenPanel();
    }

    public void CloseShop()
    {
        CloseAnimalDetail();
        _shopPanel.ClosePanel();
    }

    public void RefreshShop() => _shopPanel.Refresh();

    private void OnShopMenuPressed()
    {
        // 商店入口挂在系统面板里：先关掉模态层，再由 Main 打开底部商店。
        CloseSystemPanel();
        EmitSignal(SignalName.ShopRequested);
    }

    /// <summary>打开系统面板并刷新槽位元数据；面板打开期间挡住底层点击。</summary>
    public void OpenSystemPanel(string info)
    {
        CancelDeleteConfirm();
        CancelBuildMode();
        CloseItems();
        CloseShop();
        CloseRequests();
        CloseSkillShop();
        CloseBible();
        CloseWorkers();
        CloseGathering();
        CloseVehicles();
        CloseGrowth();
        CloseTown();
        CloseTours();
        CloseContests();
        CloseLog();
        SetSystemInfo(info);
        bool first = !_systemOpen;
        _systemOpen = true;
        _systemOverlay.Visible = true;
        if (first)
        {
            UiMotionHost.For(_systemOverlay).ShowOverlay(_systemOverlay, _systemPanel);
        }

        RefreshOpportunities();
    }

    public void CloseSystemPanel()
    {
        CancelDeleteConfirm();
        if (!_systemOpen && !_systemOverlay.Visible)
        {
            return;
        }

        _systemOpen = false;
        if (_systemOverlay.Visible)
        {
            UiMotionHost.For(_systemOverlay).HideOverlay(_systemOverlay, _systemPanel);
            return;
        }

        _systemOverlay.Visible = false;
    }

    public void SetSystemInfo(string info) => _systemInfo.Text = info ?? string.Empty;

    /// <summary>读档替换模拟实例前调用：清掉选中与飘字，避免把旧世界的差额飘到新世界上。</summary>
    public void PrepareRebind()
    {
        CloseResumePrompt();
        CancelBuildMode();
        _lastGold = long.MinValue;
        _goldTween?.Kill();
        _goldTween = null;
        _goldShown = 0;
        _notices.Clear();
        _noticeCurrent = string.Empty;
        _noticeCurrentKind = ToastKind.Info;
        _noticeTimer = 0f;
        _noticeLabel.ResetToast();
        CloseItems();
        CloseShop();
        CloseRequests();
        CloseSkillShop();
        CloseBible();
        CloseWorkers();
        CloseGathering();
        CloseVehicles();
        CloseGrowth();
        CloseTown();
        CloseTours();
        CloseContests();
        CloseLog();
        CloseStory();
        CloseMods();
        CancelOnboarding();
        ClearSelection();
    }

    public string CurrentCropId => _currentCropId;

    public int SeedCellCount => _seedGrid.GetChildCount();

    public int SeedGridColumns => _seedGrid.Columns;

    public string SeedTitleText => _seedTitle.Text;

    public string CurrentSeedButtonText => _currentSeedButton.Text;

    public Button? SeedCellButton(string cropId) =>
        _seedCells.TryGetValue(cropId, out (TouchTarget Button, Label Sub) cell) ? cell.Button : null;

    public string SeedCellSubText(string cropId) =>
        _seedCells.TryGetValue(cropId, out (TouchTarget Button, Label Sub) cell) ? cell.Sub.Text : string.Empty;

    public string SeedCellTooltip(string cropId) =>
        _seedCells.TryGetValue(cropId, out (TouchTarget Button, Label Sub) cell)
            ? cell.Button.TooltipText
            : string.Empty;

    public bool SeedCellDisabled(string cropId) =>
        _seedCells.TryGetValue(cropId, out (TouchTarget Button, Label Sub) cell) && cell.Button.Disabled;

    public string SelectedWarehouseCropId => _warehouse.SelectedCropId;


    /// <summary>底部三块面板切换：只改可见性，不触发相机 Fit。</summary>
    private void SetMode(BottomMode mode)
    {
        // 离开建造 tab 就结束放置模式：高亮不能留在世界层，避免点了别的面板还以为是建造。
        if (_mode == BottomMode.Build && mode != BottomMode.Build)
        {
            _buildPanel.Cancel();
        }

        // 离开操作 tab 即取消已武装的连续地块操作，避免隐藏按钮仍在吃后续点击。
        if (_mode == BottomMode.Action && mode != BottomMode.Action)
        {
            CancelPlotActionContinuation();
        }

        CloseRecipeDetail();
        CloseAnimalDetail();
        CloseContestDetail();
        CloseRequestDetail();
        CloseBuildDetail();
        CloseCropDetail();
        CloseGrowthDetail();
        CloseItemDetail();

        _mode = mode;
        // 底部面板与委托/技能商店/图鉴互斥：切 tab 时先收起底部浮层。
        _requestPanel.ClosePanel();
        _skillShopPanel.ClosePanel();
        CloseBible();
        _logPanel.ClosePanel();
        CloseGathering();
        CloseVehicles();
        CloseGrowth();
        CloseTown();
        CloseTours();
        CloseContests();
        _actionRow.Visible = mode == BottomMode.Action;
        _warehouse.Visible = mode == BottomMode.Warehouse;
        _seedPanel.Visible = mode == BottomMode.Seed;
        _itemPanel.Visible = mode == BottomMode.Items;
        _buildPanel.Visible = mode == BottomMode.Build;
        _actionTab.ButtonPressed = mode == BottomMode.Action;
        _warehouseTab.ButtonPressed = mode == BottomMode.Warehouse;
        _seedTab.ButtonPressed = mode == BottomMode.Seed;
        _itemTab.ButtonPressed = mode == BottomMode.Items;
        _buildTab.ButtonPressed = mode == BottomMode.Build;
        _tabIndicatorIndex = (int)mode;
        ScheduleTabIndicator(animate: true);
        if (mode == BottomMode.Seed)
        {
            RefreshSeedGridIfNeeded();
        }

        ApplyBottomLayout();

        Control? content = mode switch
        {
            BottomMode.Warehouse => _warehouse,
            BottomMode.Seed => _seedPanel,
            BottomMode.Items => _itemPanel,
            BottomMode.Build => _buildPanel,
            _ => null,
        };
        if (content is not null)
        {
            UiMotionHost.For(content).ShowPanel(content);
        }

        if (mode == BottomMode.Warehouse)
        {
            _warehouse.Refresh();
        }
        else if (mode == BottomMode.Items)
        {
            _itemPanel.SetTargetPlot(_selectedPlot);
            _itemPanel.Refresh();
        }
        else if (mode == BottomMode.Build)
        {
            _buildPanel.Refresh();
        }
    }

    /// <summary>仓库子面板入口：Main/smoke 只通过 Hud 调，不直接摸子节点。</summary>
    public void RefreshWarehouse() => _warehouse.Refresh();

    public string WarehouseFilter => _warehouse.ActiveFilter;

    public string WarehouseSort => _warehouse.ActiveSort;

    public string WarehouseFilterOptionText => _warehouse.FilterOptionText;

    public string WarehouseSortOptionText => _warehouse.SortOptionText;

    public int WarehouseSortOptionCount => _warehouse.SortOptionCount;

    public string WarehouseSortOptionTextAt(int index) => _warehouse.SortOptionTextAt(index);

    public int WarehouseCellCount => _warehouse.CellCount;

    public string WarehouseCellOrderText => _warehouse.CellOrderText;

    public string WarehouseCellPriceText(string cropId) => _warehouse.CellPriceText(cropId);

    public string WarehouseCellCountText(string cropId) => _warehouse.CellCountText(cropId);

    public void SetWarehouseFilter(string filter) => _warehouse.SetFilter(filter);

    public void SetWarehouseSort(string sort) => _warehouse.SetSort(sort);

    public void SelectWarehouseSortOption(int index) => _warehouse.SelectSortOption(index);

    public string WarehouseSearch => _warehouse.ActiveSearch;

    public string WarehouseSearchText => _warehouse.SearchText;

    public bool WarehouseSearchEmpty => _warehouse.SearchEmpty;

    public void SetWarehouseSearch(string text) => _warehouse.SetSearch(text);

    public void ClearWarehouseSearch() => _warehouse.ClearSearch();

    public void PressWarehouseSearchClear() => _warehouse.PressSearchClear();

    public void SelectWarehouseCrop(string cropId) => _warehouse.SelectCrop(cropId);

    public void SellSelected(int units) => _warehouse.SellSelected(units);

    public int SelectedWarehouseStock() => _warehouse.SelectedStock();

    public int SelectedWarehouseQuantity => _warehouse.SelectedQuantity;

    public string WarehouseQuantityText => _warehouse.QuantityText;

    public void SetWarehouseQuantity(int units) => _warehouse.SetQuantity(units);

    public void PressWarehouseSell() => _warehouse.PressSell();

    public void PressWarehouseQuantityOne() => _warehouse.PressQuantityOne();

    public void PressWarehouseQuantityTen() => _warehouse.PressQuantityTen();

    public void PressWarehouseQuantityAll() => _warehouse.PressQuantityAll();

    public string ShopGuidanceText => _shopPanel.GuidanceText;

    public bool ShopGuidanceVisible => _shopPanel.GuidanceVisible;

    public string ShopSearch => _shopPanel.Search;

    public string ShopSearchText => _shopPanel.SearchText;

    public int ShopSearchMatchCount => _shopPanel.SearchMatchCount;

    public int ShopVisibleRowCount => _shopPanel.VisibleRowCount;

    public bool ShopRowVisible(string animalId) => _shopPanel.RowVisible(animalId);

    public bool ShopSearchEmpty => _shopPanel.SearchEmpty;

    public bool ShopSearchEmptyVisible => _shopPanel.SearchEmptyVisible;

    public string ShopSearchEmptyText => _shopPanel.SearchEmptyText;

    public string ShopSearchEmptyActionText => _shopPanel.SearchEmptyActionText;

    public Button ShopSearchEmptyActionNode => _shopPanel.SearchEmptyActionNode;

    public LineEdit ShopSearchFieldNode => _shopPanel.SearchFieldNode;

    public Button ShopSearchClearButtonNode => _shopPanel.SearchClearButtonNode;

    public HBoxContainer ShopSearchRowNode => _shopPanel.SearchRowNode;

    public void SetShopSearch(string text) => _shopPanel.SetSearch(text);

    public void ClearShopSearch() => _shopPanel.ClearSearch();

    public void PressShopSearchClear() => _shopPanel.PressSearchClear();

    public string ShopFilter => _shopPanel.Filter;

    public int ShopFilterTabs => _shopPanel.FilterTabCount;

    public string ShopFilterTextAt(int index) => _shopPanel.FilterButtonTextAt(index);

    public bool ShopFilterPressedAt(int index) => _shopPanel.FilterButtonPressedAt(index);

    public Button ShopFilterButtonAt(int index) => _shopPanel.FilterButtonNodeAt(index);

    public HBoxContainer ShopFilterRowNode => _shopPanel.FilterRowNode;

    public bool ShopFilterEmpty => _shopPanel.FilterEmpty;

    public bool ShopFilterEmptyVisible => _shopPanel.FilterEmptyVisible;

    public string ShopFilterEmptyText => _shopPanel.FilterEmptyText;

    public string ShopFilterEmptyActionText => _shopPanel.FilterEmptyActionText;

    public Button ShopFilterEmptyActionNode => _shopPanel.FilterEmptyActionNode;

    public bool ShopBuyEnabled(string animalId) => _shopPanel.BuyEnabled(animalId);

    public string ShopRowInfoText(string animalId) => _shopPanel.RowInfoText(animalId);

    public void SetShopFilter(string? key) => _shopPanel.SetFilter(key);

    public void ResetShopFilter() => _shopPanel.ResetFilterToAll();

    public void PressShopFilter(int index) => _shopPanel.PressFilter(index);

    public void PressShopFilterEmptyAction() => _shopPanel.PressFilterEmptyAction();

    public string ShopSort => _shopPanel.Sort;

    public string ShopSortLabel => _shopPanel.SortLabel;

    public Button ShopSortButtonNode => _shopPanel.SortButtonNode;

    public string ShopRowAnimalIdAt(int index) => _shopPanel.RowAnimalIdAt(index);

    public void SetShopSort(string? sort) => _shopPanel.SetSort(sort);

    public void CycleShopSort() => _shopPanel.CycleSort();

    public string ItemGuidanceText => _itemPanel.GuidanceText;

    public bool ItemGuidanceVisible => _itemPanel.GuidanceVisible;

    public string BuildGuidanceText => _buildPanel.GuidanceText;

    public bool BuildGuidanceVisible => _buildPanel.GuidanceVisible;

    /// <summary>空态/引导按钮的统一下一步入口：先收起互斥面板，再切到目标 tab/入口。</summary>
    private void OnNextStepRequested(string target)
    {
        CloseShop();
        CloseRequests();
        CloseSkillShop();
        CloseBible();
        CloseWorkers();
        CloseGathering();
        CloseVehicles();
        CloseGrowth();
        CloseTown();
        CloseTours();
        CloseContests();
        CloseLog();
        CloseMods();
        CloseWeatherDetail();
        switch (target)
        {
            case "seeds":
                OpenSeeds();
                break;
            case "warehouse":
                OpenWarehouse();
                break;
            case "build":
                OpenBuilds();
                break;
            case "actions":
                OpenActions();
                break;
            case "shop":
                EmitSignal(SignalName.ShopRequested);
                break;
        }
    }

    public void OpenWeatherDetail() => _weatherPanel.Open();

    public void CloseWeatherDetail() => _weatherPanel.Close();

    /// <summary>smoke/demo 入口：走与顶栏点击相同的开合逻辑。</summary>
    public void PressWeatherEntry() => _weatherPanel.Toggle();


}
