using System;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Sim;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的顾客订单部分：顶栏订单条、交付意图与可用性刷新。</summary>
public partial class Hud
{
    private HBoxContainer _orderBar = null!;
    private Label _orderLabel = null!;
    private Button _orderButton = null!;

    [Signal]
    public delegate void DeliveryRequestedEventHandler();

    /// <summary>订单条是否可见；smoke / fontcheck 断言用。</summary>
    public bool OrderBarVisible => _orderBar.Visible;

    public string OrderText => _orderLabel.Text;

    public bool OrderDeliverEnabled => !_orderButton.Disabled;

    /// <summary>_Ready 期间取顶栏订单条节点；按钮只发意图，不执行命令。</summary>
    private void ReadyOrder()
    {
        _orderBar = GetNode<HBoxContainer>(
            "SafeMargin/VBox/TopBar/TopVBox/OrderBar");
        _orderLabel = _orderBar.GetNode<Label>("OrderLabel");
        _orderButton = _orderBar.GetNode<Button>("OrderButton");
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
            _orderLabel.Text = string.Empty;
            _orderButton.Disabled = true;
            return;
        }

        IContent content = _host.Simulation.Content;
        CustomerDef customer = content.Customers[order.CustomerHandle];
        if (!content.Crops.TryGetHandle(customer.Crop, out int cropHandle))
        {
            _orderBar.Visible = false;
            _orderLabel.Text = string.Empty;
            _orderButton.Disabled = true;
            return;
        }

        long unitPrice = _host.Simulation.Rules.Price.DeliveryPayout(
            order.CustomerHandle,
            cropHandle,
            1);
        long today = _host.Simulation.Calendar.DayIndex(_host.Simulation.Tick);
        int expireDays = Math.Max(1, content.Tuning.Delivery.ExpireDays);
        long remaining = Math.Max(0, order.DayIndex + expireDays - today);

        _orderLabel.Text = "订单 · " + customer.Name + " · " + content.Crops[cropHandle].Name
            + "×" + order.Required + " · 单价 " + unitPrice + " 金 · 剩余 " + remaining + " 天";
        _orderButton.Disabled = !_host.CanFulfillDelivery();
        _orderBar.Visible = true;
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
