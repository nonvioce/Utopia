using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的道具详情部分：道具面板行内「详情」入口与只读浮层，不改模拟状态。</summary>
public partial class Hud
{
    private Control _itemDetailOverlay = null!;
    private ItemDetailPanel _itemDetailPanel = null!;
    private ColorRect _itemDetailBackdrop = null!;
    private bool _itemDetailOpen;

    public bool ItemDetailOpen => _itemDetailOpen;

    public string ItemDetailTitle => _itemDetailPanel.TitleText;

    public string ItemDetailKind => _itemDetailPanel.KindText;

    public int ItemDetailRowCount => _itemDetailPanel.RowCount;

    public string ItemDetailRowText(int index) => _itemDetailPanel.RowTextAt(index);

    public bool ItemDetailEnabled(string itemId) =>
        ItemPanelOpen && _itemPanel.ItemDetailEnabled(itemId);

    public void PressItemDetail(string itemId) => _itemPanel.PressItemDetail(itemId);

    /// <summary>_Ready 期间取详情浮层节点并接线；只此一处初始化。</summary>
    private void ReadyItemDetail()
    {
        _itemDetailOverlay = GetNode<Control>("ItemDetailOverlay");
        _itemDetailBackdrop = GetNode<ColorRect>(
            "ItemDetailOverlay/ItemDetailBackdrop");
        _itemDetailPanel = GetNode<ItemDetailPanel>(
            "ItemDetailOverlay/ItemDetailPanel");
        _itemDetailOverlay.Visible = false;
        _itemDetailOpen = false;
        _itemDetailPanel.Hide();
        _itemDetailPanel.ApplyStyles();
        _itemDetailPanel.CloseRequested += CloseItemDetail;
        _itemDetailBackdrop.GuiInput += OnItemDetailBackdropInput;
        _itemPanel.ItemDetailRequested += OpenItemDetail;
    }

    /// <summary>
    /// 打开道具详情：只在道具面板已开且内容表命中时打开；持有数只读
    /// Rules.Inventory.CountItems，找不到内容直接返回，不弹空浮层。
    /// </summary>
    public void OpenItemDetail(string itemId)
    {
        if (!ItemPanelOpen || _host is null || string.IsNullOrWhiteSpace(itemId))
        {
            return;
        }

        ISimulation simulation = _host.Simulation;
        if (!simulation.Content.Items.TryGet(itemId, out ItemDef? definition, out int handle)
            || definition is null)
        {
            return;
        }

        int units = simulation.Rules.Inventory.CountItems(handle);
        ItemDetailText.DetailRow[] rows = ItemDetailText.Rows(definition, units);
        bool first = !_itemDetailOpen;
        _itemDetailOpen = true;
        _itemDetailPanel.Show(
            definition.Name ?? string.Empty,
            ItemDetailText.KindText,
            rows);
        _itemDetailOverlay.Visible = true;
        if (first)
        {
            UiMotionHost.For(_itemDetailOverlay).ShowOverlay(
                _itemDetailOverlay,
                _itemDetailPanel);
        }
    }

    /// <summary>关闭详情浮层与遮罩；道具面板保持原样。</summary>
    public void CloseItemDetail()
    {
        if (!_itemDetailOpen && !_itemDetailOverlay.Visible)
        {
            return;
        }

        _itemDetailOpen = false;
        if (_itemDetailOverlay.Visible)
        {
            UiMotionHost.For(_itemDetailOverlay).HideOverlay(
                _itemDetailOverlay,
                _itemDetailPanel,
                () =>
                {
                    _itemDetailPanel.Hide();
                    _itemDetailOverlay.Visible = false;
                });
            return;
        }

        _itemDetailPanel.Hide();
        _itemDetailOverlay.Visible = false;
    }

    /// <summary>smoke/演示用：走与点击「关闭」按钮相同的信号链路。</summary>
    public void PressItemDetailClose() => _itemDetailPanel.PressClose();

    /// <summary>smoke/演示用：走与点击遮罩相同的处理函数。</summary>
    public void PressItemDetailBackdrop() =>
        OnItemDetailBackdropInput(new InputEventMouseButton
        {
            Pressed = true,
            ButtonIndex = MouseButton.Left,
        });

    /// <summary>点遮罩关闭；鼠标左键与触屏都接受，不处理滚动或移动。</summary>
    private void OnItemDetailBackdropInput(InputEvent @event)
    {
        if ((@event is InputEventMouseButton mouse
                && mouse.Pressed
                && mouse.ButtonIndex == MouseButton.Left)
            || (@event is InputEventScreenTouch touch && touch.Pressed))
        {
            CloseItemDetail();
        }
    }
}
