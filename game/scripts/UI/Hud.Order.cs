using System;
using Funfun.Game.Assets;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Sim;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的顾客订单部分：顶栏订单卡、交付意图与可用性刷新。</summary>
public partial class Hud
{
    private const float OrderButtonMinWidth = 240f;
    private const float OrderButtonHeight = 88f;

    private PanelContainer _orderBar = null!;
    private TextureRect _orderIcon = null!;
    private Label _orderTitle = null!;
    private Label _orderMeta = null!;
    private Button _orderButton = null!;

    [Signal]
    public delegate void DeliveryRequestedEventHandler();

    /// <summary>订单条是否可见；smoke / fontcheck 断言用。</summary>
    public bool OrderBarVisible => _orderBar.Visible;

    /// <summary>菜单/交付按钮读取的合并文案，仍包含顾客、作物、数量、单价与剩余。</summary>
    public string OrderText => _orderTitle.Text + " · " + _orderMeta.Text;

    public bool OrderDeliverEnabled => !_orderButton.Disabled;

    /// <summary>_Ready 期间取顶栏订单卡节点；按钮只发意图，不执行命令。</summary>
    private void ReadyOrder()
    {
        _orderBar = GetNode<PanelContainer>(
            "SafeMargin/VBox/TopBar/TopVBox/OrderBar");
        _orderIcon = _orderBar.GetNode<TextureRect>("OrderRow/OrderIcon");
        _orderTitle = _orderBar.GetNode<Label>("OrderRow/OrderTitle");
        _orderMeta = _orderBar.GetNode<Label>("OrderRow/OrderMeta");
        _orderButton = _orderBar.GetNode<Button>("OrderRow/OrderButton");
        _orderBar.Visible = false;
        _orderButton.Pressed += () => EmitSignal(SignalName.DeliveryRequested);
    }

    /// <summary>
    /// 只读 <see cref="DeliveryOrder"/> 单例：有效订单才显示；单价与剩余天数分别
    /// 取 Rules.Price.DeliveryPayout 与 Tuning.Delivery.ExpireDays，不重算规则。
    /// </summary>
    public void RefreshOrder()
    {
        if (_host is null
            || !TryGetDeliveryOrder(out DeliveryOrder order)
            || order.Phase != DeliveryPhase.Available
            || order.CustomerHandle < 0
            || !_host.Simulation.Content.Customers.Contains(order.CustomerHandle))
        {
            _orderBar.Visible = false;
            _orderTitle.Text = string.Empty;
            _orderMeta.Text = string.Empty;
            _orderButton.Disabled = true;
            return;
        }

        IContent content = _host.Simulation.Content;
        CustomerDef customer = content.Customers[order.CustomerHandle];
        if (!content.Crops.TryGetHandle(customer.Crop, out int cropHandle))
        {
            _orderBar.Visible = false;
            _orderTitle.Text = string.Empty;
            _orderMeta.Text = string.Empty;
            _orderButton.Disabled = true;
            return;
        }

        CropDef crop = content.Crops[cropHandle];
        long unitPrice = _host.Simulation.Rules.Price.DeliveryPayout(
            order.CustomerHandle,
            cropHandle,
            1);
        long today = _host.Simulation.Calendar.DayIndex(_host.Simulation.Tick);
        int expireDays = Math.Max(1, content.Tuning.Delivery.ExpireDays);
        long remaining = Math.Max(0, order.DayIndex + expireDays - today);

        _orderIcon.Texture = ResourceCatalog.Instance.SeedIcon(crop.Id)
            ?? ResourceCatalog.Instance.CropIcon(crop);
        _orderTitle.Text = customer.Name + "·" + crop.Name + "×" + order.Required;
        _orderMeta.Text = "单价 " + unitPrice + " 金 · 剩余 " + remaining + " 天";
        _orderButton.Disabled = !_host.CanFulfillDelivery();
        _orderBar.Visible = true;
        ApplyOrderButtonWidth();
    }

    /// <summary>主按钮宽度不得小于订单卡的 1/4；布局完成后再按真实宽度补一次。</summary>
    private void ApplyOrderButtonWidth()
    {
        float width = Mathf.Max(OrderButtonMinWidth, _orderBar.Size.X * 0.25f);
        _orderButton.CustomMinimumSize = new Vector2(width, OrderButtonHeight);
    }

    /// <summary>smoke 用：走与点击「交付」完全相同的信号链路。</summary>
    public void PressOrderDeliver()
    {
        if (!_orderButton.Disabled)
        {
            EmitSignal(SignalName.DeliveryRequested);
        }
    }

    private bool TryGetDeliveryOrder(out DeliveryOrder order)
    {
        if (_host is not null
            && _host.Simulation.World.TryFirst<DeliveryOrder>(out EntityId entity)
            && _host.Simulation.World.TryGet(entity, out order))
        {
            return true;
        }

        order = default;
        return false;
    }
}
