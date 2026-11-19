using System.Collections.Generic;
using SimCore.Infra;
using SimCore.Save;
using System.Text.Json.Nodes;

namespace SimCore.Domain.EconomyCore
{
    // 由 EconomyCore.cs 拆出:存档段(ISaveSource)与 0x170/0x171/0x178/0x179/0x17A 事件载荷(仅拆文件,内容与顺序未变)。
    public sealed partial class EconomyCore : IEconomyQuery, ISaveSource
    {
        // ==================== ISaveSource(06 §6.9:城镇与订单) ====================

        /// <summary>写出:城镇库存/价格缓存/last_settle + 订单簿。</summary>
        public void WriteSave(SaveWriter w)
        {
            JsonObject s = w.Section("economy");
            var towns = new JsonObject();
            foreach (KeyValuePair<uint, TownState> kv in _towns)
            {
                var stock = new JsonObject();
                foreach (KeyValuePair<ushort, int> st in kv.Value.Stock) stock[st.Key.ToString()] = st.Value;
                var prices = new JsonObject();
                foreach (KeyValuePair<ushort, Fp32> pc in kv.Value.PriceCache) prices[pc.Key.ToString()] = pc.Value.Raw;
                towns[kv.Key.ToString()] = new JsonObject
                {
                    ["stock"] = stock, ["prices"] = prices, ["last_settle"] = kv.Value.LastSettleTick,
                };
            }
            s["towns"] = towns;
            var orders = new JsonArray();
            foreach (KeyValuePair<uint, MarketOrder> kv in _orders)
            {
                orders.Add(new JsonObject
                {
                    ["id"] = kv.Value.OrderId, ["town"] = kv.Value.TownId, ["owner"] = kv.Value.Owner.Value,
                    ["item"] = (int)kv.Value.ItemId, ["count"] = kv.Value.Count, ["limit"] = kv.Value.Limit.Raw,
                    ["side"] = (int)kv.Value.Side, ["tick"] = kv.Value.Tick,
                });
            }
            s["orders"] = orders;
            s["next_order"] = _nextOrderId;
            (ulong e0, ulong e1) = _economyRng.State;
            s["economy_rng"] = new JsonObject { ["s0"] = e0, ["s1"] = e1 };
        }

        /// <summary>读回:重建城镇与订单簿。</summary>
        public void LoadSave(SaveReader r)
        {
            _towns.Clear();
            _orders.Clear();
            JsonObject? s = r.Section("economy");
            if (s == null) return;
            if (s["towns"] is JsonObject towns)
            {
                foreach (KeyValuePair<string, JsonNode?> kv in towns)
                {
                    if (kv.Value is not JsonObject t) continue;
                    var town = new TownState { LastSettleTick = t["last_settle"]?.GetValue<ulong>() ?? 0 };
                    if (t["stock"] is JsonObject stock)
                        foreach (KeyValuePair<string, JsonNode?> st in stock)
                            town.Stock[ushort.Parse(st.Key)] = st.Value!.GetValue<int>();
                    if (t["prices"] is JsonObject prices)
                        foreach (KeyValuePair<string, JsonNode?> pc in prices)
                            town.PriceCache[ushort.Parse(pc.Key)] = Fp32.FromRaw(pc.Value!.GetValue<int>());
                    _towns[uint.Parse(kv.Key)] = town;
                }
            }
            // 恢复城镇定义;旧档(M1)无库存的城镇补默认商品,保证读档后可直接交易。
            foreach (KeyValuePair<uint, TownState> kv in _towns)
            {
                ApplyTownDefinition(kv.Key, kv.Value);
                if (kv.Value.Stock.Count > 0) kv.Value.Initialized = true;
                else EnsureTownStock(kv.Key);
            }
            if (s["orders"] is JsonArray orders)
            {
                foreach (JsonNode? node in orders)
                {
                    if (node is not JsonObject o) continue;
                    var order = new MarketOrder
                    {
                        OrderId = o["id"]!.GetValue<uint>(), TownId = o["town"]!.GetValue<uint>(),
                        Owner = new EntityId(o["owner"]!.GetValue<uint>()), ItemId = (ushort)o["item"]!.GetValue<int>(),
                        Count = o["count"]!.GetValue<int>(), Limit = Fp32.FromRaw(o["limit"]!.GetValue<int>()),
                        Side = (byte)o["side"]!.GetValue<int>(), Tick = o["tick"]!.GetValue<ulong>(),
                    };
                    _orders[order.OrderId] = order;
                }
            }
            _nextOrderId = s["next_order"]?.GetValue<uint>() ?? (uint)(_orders.Count + 1);
            if (s["economy_rng"] is JsonObject economyRng)
                _economyRng = RngStream.FromState(
                    economyRng["s0"]!.GetValue<ulong>(), economyRng["s1"]!.GetValue<ulong>());
        }
    }

    /// <summary>0x170 TradeRequest 载荷(04 §4.9)。</summary>
    public readonly struct TradePayload
    {
        /// <summary>城镇 ID。</summary>
        public readonly uint TownId;
        /// <summary>物品句柄。</summary>
        public readonly ushort ItemId;
        /// <summary>数量。</summary>
        public readonly int Qty;
        /// <summary>方向(0 买 / 1 卖,PricingModel.OrderSide)。</summary>
        public readonly byte Kind;
        /// <summary>品质(0 凡 / 1 良 / 2 上 / 3 极;卖出门控)。</summary>
        public readonly byte Quality;

        public TradePayload(uint townId, ushort itemId, int qty, byte kind, byte quality = 0)
        {
            TownId = townId;
            ItemId = itemId;
            Qty = qty;
            Kind = kind;
            Quality = quality;
        }
    }

    /// <summary>0x171 OrderPlaceRequest 载荷(04 §4.9)。</summary>
    public readonly struct OrderPayload
    {
        /// <summary>城镇 ID。</summary>
        public readonly uint TownId;
        /// <summary>物品句柄。</summary>
        public readonly ushort ItemId;
        /// <summary>数量。</summary>
        public readonly int Qty;
        /// <summary>限价。</summary>
        public readonly Fp32 Limit;
        /// <summary>方向(0 买 / 1 卖)。</summary>
        public readonly byte Side;

        public OrderPayload(uint townId, ushort itemId, int qty, Fp32 limit, byte side)
        {
            TownId = townId;
            ItemId = itemId;
            Qty = qty;
            Limit = limit;
            Side = side;
        }
    }

    /// <summary>0x178 TradeCompleted 载荷(04 §4.9)。</summary>
    public readonly struct TradeInfoPayload
    {
        public readonly EntityId Actor;
        public readonly uint TownId;
        public readonly ushort ItemId;
        public readonly int Qty;
        public readonly Fp32 UnitPrice;
        public readonly byte Kind;

        public TradeInfoPayload(EntityId actor, uint townId, ushort itemId, int qty, Fp32 unitPrice, byte kind)
        {
            Actor = actor;
            TownId = townId;
            ItemId = itemId;
            Qty = qty;
            UnitPrice = unitPrice;
            Kind = kind;
        }
    }

    /// <summary>0x179 PriceChanged 载荷(04 §4.9)。</summary>
    public readonly struct PriceInfoPayload
    {
        public readonly uint TownId;
        public readonly ushort ItemId;
        public readonly Fp32 Old;
        public readonly Fp32 New;
        public readonly byte Reason;

        public PriceInfoPayload(uint townId, ushort itemId, Fp32 old, Fp32 @new, byte reason)
        {
            TownId = townId;
            ItemId = itemId;
            Old = old;
            New = @new;
            Reason = reason;
        }
    }

    /// <summary>0x17A OrderFilled 载荷(04 §4.9)。</summary>
    public readonly struct FillInfoPayload
    {
        public readonly uint OrderId;
        public readonly uint CounterpartyId;
        public readonly Fp32 Price;
        public readonly int Qty;

        public FillInfoPayload(uint orderId, uint counterpartyId, Fp32 price, int qty)
        {
            OrderId = orderId;
            CounterpartyId = counterpartyId;
            Price = price;
            Qty = qty;
        }
    }
}
