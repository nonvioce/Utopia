using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Events;
using Funfun.Sim.Rules;
using Funfun.Sim.Spatial;
using Funfun.Sim.State;
using Funfun.Sim.Time;

namespace Funfun.Game.DevSim;

/// <summary>
/// dev-only 的最小模拟：8×8 地块、钱包、时间推进、作物阶段生长、事件队列与最小命令集。
/// 只用于给表现层喂数据，不代表真实玩法规则。
/// </summary>
public sealed partial class DevSimulation : ISimulation
{

    /// <summary>
    /// 在剧情当前节点选择：应用金币（不足时截断）、赠礼与全田浇水，
    /// 按 Next 跳到分支节点或结束；节点下标口径与 <see cref="StoryState"/> 一致。
    /// </summary>
    private CommandResult ChooseStoryNow(ChooseStory choose)
    {
        _content.Stories.TryGet(choose.StoryId, out StoryDef definition, out int handle);
        _storyStateIds.TryGetValue(handle, out int entity);
        _world.TryGet(new EntityId(entity), out StoryState state);
        IReadOnlyList<StoryChoiceDef> choices = ChoicesOf(definition, state.NodeIndex);
        StoryChoiceDef choice = choices[choose.ChoiceIndex];

        long goldDelta = choice.GoldDelta;
        if (goldDelta < 0)
        {
            goldDelta = -Math.Min(_gold, -goldDelta);
        }

        if (goldDelta != 0)
        {
            SetGold(_gold + goldDelta);
        }

        int giftHandle = -1;
        int giftUnits = 0;
        if (!string.IsNullOrEmpty(choice.GiftCrop)
            && choice.GiftUnits > 0
            && _content.Crops.TryGetHandle(choice.GiftCrop, out giftHandle))
        {
            giftUnits = choice.GiftUnits;
            AddToBarn(choice.GiftCrop, giftUnits, quality: 0);
            // 赠礼既可能是作物（crop）也可能是蛋奶等产物（product）；各自只登记命中的一条。
            RegisterBibleFor("crop", choice.GiftCrop);
            RegisterBibleFor("product", choice.GiftCrop);
        }

        int wateredPlots = choice.WaterAll ? WaterAllCrops() : 0;
        Emit(new StoryChoiceMade(
            _tick,
            ++_seq,
            handle,
            state.NodeIndex,
            choose.ChoiceIndex,
            new RewardSummary(goldDelta, giftHandle, giftUnits, wateredPlots)));

        bool resolved = string.IsNullOrEmpty(choice.Next);
        int nextNode = state.NodeIndex;
        if (!resolved)
        {
            int nodeIndex = FindStoryNode(definition, choice.Next);
            if (nodeIndex < 0)
            {
                resolved = true;
            }
            else
            {
                nextNode = nodeIndex + 1;
            }
        }

        state.NodeIndex = nextNode;
        state.ChoiceIndex = choose.ChoiceIndex;
        state.Resolved = resolved;
        _world.Set(entity, state);

        if (resolved)
        {
            Emit(new StoryResolved(_tick, ++_seq, handle));
        }

        return CommandResult.Ok(goldDelta: goldDelta, amount: resolved ? 1 : 0);
    }

    private static IReadOnlyList<StoryChoiceDef> ChoicesOf(StoryDef definition, int nodeIndex)
    {
        if (nodeIndex <= 0)
        {
            return definition.Choices;
        }

        int index = nodeIndex - 1;
        return index < definition.Nodes.Count
            ? definition.Nodes[index].Choices
            : Array.Empty<StoryChoiceDef>();
    }

    private static int FindStoryNode(StoryDef definition, string nodeId)
    {
        for (int i = 0; i < definition.Nodes.Count; i++)
        {
            if (string.Equals(definition.Nodes[i].Id, nodeId, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>给全田作物补满水并清掉干旱/涝害计数；返回受影响地块数。</summary>
    private int WaterAllCrops()
    {
        int watered = 0;
        foreach (EntityId entity in _world.EntitiesWith<Crop>())
        {
            Crop crop = _world.Get<Crop>(entity);
            crop.Water = _content.Constants.WaterMax;
            crop.DryTicks = 0;
            crop.FloodTicks = 0;
            crop.WateredFromTick = _tick;
            crop.WateredUntilTick = _tick + _content.Constants.WaterWindowTicks;
            _world.Set(entity, crop);
            watered++;
        }

        return watered;
    }

    /// <summary>把到达出现月份的剧情放进世界；读档恢复时不重播事件。</summary>
    private void ActivateDueStories(bool announce)
    {
        int monthIndex = (int)_calendar.MonthIndex(_tick);
        for (int handle = 0; handle < _content.Stories.Count; handle++)
        {
            if (_storyStateIds.ContainsKey(handle) || _content.Stories[handle].Month > monthIndex)
            {
                continue;
            }

            int entity = _world.Create();
            _world.Add(entity, new StoryState
            {
                StoryHandle = handle,
                Resolved = false,
                NodeIndex = 0,
                ChoiceIndex = -1,
            });
            _storyStateIds[handle] = entity;
            if (announce)
            {
                Emit(new StoryAvailable(_tick, ++_seq, handle));
            }
        }
    }

    // —— 顾客订单 ——

    /// <summary>
    /// 新档创建订单单例并生成第 0 天订单。读档缺 Delivery 字段时也走到这里，
    /// 但 announce 为 false 且不自动补单：没有订单就保持 Phase=None，等下一个日边界。
    /// </summary>
    private void InitializeDelivery(bool announce)
    {
        _deliveryId = _world.Create();
        _world.Add(_deliveryId, new DeliveryOrder
        {
            CustomerHandle = -1,
            DayIndex = -1,
            Phase = DeliveryPhase.None,
            Required = 0,
            PaidGold = 0,
        });

        if (announce)
        {
            CreateDailyDeliveryOrder(announce: true);
        }
    }

    /// <summary>日边界：先让旧订单过期，再生成当天订单；已交付的旧单不发过期事件。</summary>
    private void AdvanceDelivery()
    {
        long day = _calendar.DayIndex(_tick);
        if (_world.TryGet(new EntityId(_deliveryId), out DeliveryOrder order)
            && order.Phase == DeliveryPhase.Available)
        {
            int expireDays = Math.Max(1, _content.Tuning.Delivery.ExpireDays);
            if (day - order.DayIndex >= expireDays)
            {
                order.Phase = DeliveryPhase.Expired;
                _world.Set(_deliveryId, order);
                Emit(new DeliveryOrderExpired(_tick, ++_seq, order.CustomerHandle));
            }
        }

        CreateDailyDeliveryOrder(announce: true);
    }

    /// <summary>按「日序号 % 顾客数」轮换一位顾客下单；没有顾客或 OrdersPerDay ≤ 0 时清空订单。</summary>
    private void CreateDailyDeliveryOrder(bool announce)
    {
        if (!_world.TryGet(new EntityId(_deliveryId), out DeliveryOrder order))
        {
            order = new DeliveryOrder
            {
                CustomerHandle = -1,
                DayIndex = -1,
                Phase = DeliveryPhase.None,
                Required = 0,
                PaidGold = 0,
            };
        }

        int customerCount = _content.Customers.Count;
        if (customerCount <= 0 || _content.Tuning.Delivery.OrdersPerDay <= 0)
        {
            order.CustomerHandle = -1;
            order.DayIndex = -1;
            order.Phase = DeliveryPhase.None;
            order.Required = 0;
            order.PaidGold = 0;
            _world.Set(_deliveryId, order);
            return;
        }

        long day = _calendar.DayIndex(_tick);
        int customerHandle = (int)(day % customerCount);
        CustomerDef customer = _content.Customers[customerHandle];
        order.CustomerHandle = customerHandle;
        order.DayIndex = day;
        order.Phase = DeliveryPhase.Available;
        order.Required = Math.Max(0, customer.Units);
        order.PaidGold = 0;
        _world.Set(_deliveryId, order);

        if (announce)
        {
            int cropHandle = _content.Crops.TryGetHandle(customer.Crop, out int handle) ? handle : -1;
            Emit(new DeliveryOrderCreated(
                _tick,
                ++_seq,
                customerHandle,
                cropHandle,
                order.Required));
        }
    }

    private CommandResult ValidateFulfillDelivery()
    {
        if (!_world.TryGet(new EntityId(_deliveryId), out DeliveryOrder order)
            || order.CustomerHandle < 0
            || !_content.Customers.Contains(order.CustomerHandle))
        {
            return CommandResult.Fail(CommandError.NoActiveOrder);
        }

        if (order.Phase == DeliveryPhase.Fulfilled)
        {
            return CommandResult.Fail(CommandError.OrderAlreadyFulfilled);
        }

        if (order.Phase != DeliveryPhase.Available)
        {
            return CommandResult.Fail(CommandError.NoActiveOrder);
        }

        CustomerDef customer = _content.Customers[order.CustomerHandle];
        if (!_content.Crops.TryGetHandle(customer.Crop, out int cropHandle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        int required = Math.Max(0, order.Required);
        int stock = StockOf(customer.Crop);
        if (stock < required)
        {
            return CommandResult.Fail(CommandError.NotEnoughStock, required - stock);
        }

        long payout = _rules.Price.DeliveryPayout(order.CustomerHandle, cropHandle, required);
        return CommandResult.Ok(payout, default, required);
    }

    /// <summary>一次性扣货并结算；收入只调 <see cref="IRules.Price"/> 的 DeliveryPayout。</summary>
    private CommandResult FulfillDeliveryNow(FulfillDelivery fulfill)
    {
        // Validate 已保证订单可用；这里兜底防止直接 Execute 时越界。
        if (!_world.TryGet(new EntityId(_deliveryId), out DeliveryOrder order)
            || order.Phase != DeliveryPhase.Available
            || order.CustomerHandle < 0
            || !_content.Customers.Contains(order.CustomerHandle))
        {
            return CommandResult.Fail(CommandError.NoActiveOrder);
        }

        CustomerDef customer = _content.Customers[order.CustomerHandle];
        if (!_content.Crops.TryGetHandle(customer.Crop, out int cropHandle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        int units = Math.Max(0, order.Required);
        long payout = _rules.Price.DeliveryPayout(order.CustomerHandle, cropHandle, units);
        AddToBarn(customer.Crop, -units);

        order.Phase = DeliveryPhase.Fulfilled;
        order.PaidGold = payout;
        _world.Set(_deliveryId, order);
        SetGold(_gold + payout);
        Emit(new DeliveryOrderFulfilled(
            _tick,
            ++_seq,
            order.CustomerHandle,
            cropHandle,
            units,
            payout));
        return CommandResult.Ok(payout, default, units);
    }

    /// <summary>自动刷新：跨过 NextRefreshTick 时重掷一次，不扣费。</summary>
    private void AdvanceSkillShop()
    {
        if (!_world.TryGet(new EntityId(_skillShopId), out SkillShopState state)
            || _tick < state.NextRefreshTick)
        {
            return;
        }

        long period = Math.Max(1, _content.SkillShop.RefreshTicks);
        long next = state.NextRefreshTick + period;
        if (next <= _tick)
        {
            next = _tick + period;
        }

        state.RefreshCount++;
        state.NextRefreshTick = next;
        _world.Set(_skillShopId, state);

        int offers = RerollSkillShop(state.RefreshCount);
        Emit(new SkillShopRefreshed(_tick, ++_seq, false, 0, offers));
    }

    public IReadOnlyList<ISimEvent> DrainEvents()
    {
        if (_events.Count == 0)
        {
            return Array.Empty<ISimEvent>();
        }

        ISimEvent[] copy = _events.ToArray();
        _events.Clear();
        return copy;
    }
}
