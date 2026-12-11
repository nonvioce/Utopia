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

    public bool ItemPanelOpen => _itemPanel.Visible;

    public int ItemRowCount => _itemPanel.RowCount;

    public bool ItemBuyEnabled(string itemId) => _itemPanel.BuyEnabled(itemId);

    public bool ItemUseEnabled(string itemId) => _itemPanel.UseEnabled(itemId);

    public string ItemInventoryLabel(string itemId) => _itemPanel.InventoryLabel(itemId);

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
