using Funfun.Game.Sim;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的道具部分：底部第 4 个 tab、面板开合与买/用意图转发。</summary>
public partial class Hud
{
    private ItemPanel _itemPanel = null!;
    private Button _itemTab = null!;

    [Signal]
    public delegate void ItemBuyRequestedEventHandler(string itemId);

    [Signal]
    public delegate void ItemUseRequestedEventHandler(string itemId);

    [Signal]
    public delegate void ItemUseAtRequestedEventHandler(string itemId, int plotValue);

    public bool ItemPanelOpen => _itemPanel.Visible;

    public int ItemRowCount => _itemPanel.RowCount;

    public bool ItemBuyEnabled(string itemId) => _itemPanel.BuyEnabled(itemId);

    public bool ItemUseEnabled(string itemId) => _itemPanel.UseEnabled(itemId);

    public bool ItemUseAtEnabled(string itemId) => _itemPanel.UseAtEnabled(itemId);

    public string ItemInventoryLabel(string itemId) => _itemPanel.InventoryLabel(itemId);

    public string ItemSearch => _itemPanel.ActiveSearch;

    public string ItemSearchText => _itemPanel.SearchText;

    public bool ItemSearchEmpty => _itemPanel.SearchEmpty;

    public bool ItemSearchEmptyVisible => _itemPanel.SearchEmptyVisible;

    public string ItemSearchEmptyText => _itemPanel.SearchEmptyText;

    public string ItemSearchEmptyActionText => _itemPanel.SearchEmptyActionText;

    public LineEdit ItemSearchField => _itemPanel.SearchFieldNode;

    public Button ItemSearchClearButton => _itemPanel.SearchClearButtonNode;

    public int ItemVisibleRowCount => _itemPanel.VisibleRowCount;

    public bool ItemRowVisible(string itemId) => _itemPanel.RowVisible(itemId);

    public void SetItemSearch(string text) => _itemPanel.SetSearch(text);

    public void ClearItemSearch() => _itemPanel.ClearSearch();

    public void PressItemSearchClear() => _itemPanel.PressSearchClear();

    public string ItemFilter => _itemPanel.Filter;

    public int ItemFilterTabs => _itemPanel.FilterTabCount;

    public Button ItemFilterButton(int index) => _itemPanel.FilterButtonNodeAt(index);

    public string ItemFilterTextAt(int index) => _itemPanel.FilterButtonTextAt(index);

    public bool ItemFilterPressedAt(int index) => _itemPanel.FilterButtonPressedAt(index);

    public Control ItemFilterRowNode => _itemPanel.FilterRowNode;

    public bool ItemFilterEmpty => _itemPanel.FilterEmpty;

    public bool ItemFilterEmptyVisible => _itemPanel.FilterEmptyVisible;

    public string ItemFilterEmptyText => _itemPanel.FilterEmptyText;

    public string ItemFilterEmptyActionText => _itemPanel.FilterEmptyActionText;

    public Button ItemFilterEmptyActionNode => _itemPanel.FilterEmptyActionNode;

    public int ItemSearchMatchCount => _itemPanel.SearchMatchCount;

    public void SetItemFilter(string key) => _itemPanel.SetFilter(key);

    public void ResetItemFilter() => _itemPanel.ResetFilterToAll();

    public void PressItemFilter(int index) => _itemPanel.PressFilter(index);

    public void PressItemFilterEmptyAction() => _itemPanel.PressFilterEmptyAction();

    public string ItemSort => _itemPanel.Sort;

    public string ItemSortLabel => _itemPanel.SortLabel;

    public Button ItemSortButtonNode => _itemPanel.SortButtonNode;

    public string ItemRowIdAt(int index) => _itemPanel.ItemRowIdAt(index);

    public void SetItemSort(string? sort) => _itemPanel.SetSort(sort);

    public void CycleItemSort() => _itemPanel.CycleSort();

    public string ItemTargetLabel => _itemPanel.TargetLabel;

    /// <summary>把世界选中地块同步给道具面板；0 = 未选中。</summary>
    public void SetItemTarget(int plotValue) => _itemPanel.SetTargetPlot(plotValue);

    public void BindItems(SimHost host) => _itemPanel.Bind(host);

    public void OpenItems() => SetMode(BottomMode.Items);

    public void RefreshItems() => _itemPanel.Refresh();

    /// <summary>浮层或其它 tab 打开时收起道具面板；只在道具 tab 激活时切回操作栏。</summary>
    private void CloseItems()
    {
        if (_mode == BottomMode.Items)
        {
            SetMode(BottomMode.Action);
        }
    }
}
