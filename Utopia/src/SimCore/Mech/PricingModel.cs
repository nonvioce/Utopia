using System;
using SimCore.Infra;

namespace SimCore.Mech
{
    /// <summary>物价参数(03 §3.10 PriceParams,05 economy 表 base/k/min/max)。</summary>
    public readonly struct PriceParams
    {
        /// <summary>基准价。</summary>
        public readonly Fp32 Base;
        /// <summary>弹性系数(K=0 恒为 Base)。</summary>
        public readonly Fp32 K;
        /// <summary>最低倍率(0 &lt; Min ≤ Max,校验器保证)。</summary>
        public readonly Fp32 Min;
        /// <summary>最高倍率。</summary>
        public readonly Fp32 Max;

        public PriceParams(Fp32 priceBase, Fp32 k, Fp32 min, Fp32 max)
        {
            Base = priceBase;
            K = k;
            Min = min;
            Max = max;
        }
    }

    /// <summary>挂单视图(03 §3.10 OrderView:撮合排序与匹配判定输入)。</summary>
    public readonly struct OrderView
    {
        /// <summary>限价。</summary>
        public readonly Fp32 Price;
        /// <summary>挂单 tick(同价第二键)。</summary>
        public readonly ulong Tick;
        /// <summary>订单 ID(第三键,全序兜底)。</summary>
        public readonly uint OrderId;
        /// <summary>方向(0 买 / 1 卖)。</summary>
        public readonly byte Side;
        /// <summary>剩余数量。</summary>
        public readonly int Remaining;

        public OrderView(Fp32 price, ulong tick, uint orderId, byte side, int remaining)
        {
            Price = price;
            Tick = tick;
            OrderId = orderId;
            Side = side;
            Remaining = remaining;
        }
    }

    /// <summary>
    /// PricingModel(03 §3.10):供需驱动的单品价格纯函数与 NPC 挂单固定序排序。
    ///
    /// <para>价格公式:<c>price = Base × clamp(1 + K×(demand−stock)/stock, Min, Max)</c>,
    /// stock≤0 取 Max;全程 Fp32,先算比值再乘,项序固定,结果 RoundHalfUp。
    /// 函数不读时钟、不持状态,同参同值(确定性)。</para>
    ///
    /// <para>挂单排序:价格(买价降序/卖价升序,由 Side 决定)→ 挂单 Tick 升序 → OrderId 升序,
    /// 三级全序,禁止依赖排序稳定性(05 §5.2 / 04 §4.8 撮合行序)。</para>
    /// </summary>
    public static class PricingModel
    {
        /// <summary>挂单方向常量(OrderView.Side)。</summary>
        public static class OrderSide
        {
            public const byte Buy = 0;
            public const byte Sell = 1;
        }

        /// <summary>
        /// 单 tick 价格纯函数(供需驱动)。
        /// stock≤0 时直接取 Max×Base(除零保护);K=0 恒为 Base;结果 clamp 到 [Min,Max] 倍率域。
        /// </summary>
        public static Fp32 NextPriceTick(in PriceParams p, int stock, int demand)
        {
            if (stock <= 0) return p.Base * p.Max;
            if (p.K.Raw == 0) return p.Base;

            // ratio = (demand - stock) / stock,先比值再乘 K(项序固定)
            Fp32 ratio = (Fp32.FromInt(demand) - Fp32.FromInt(stock)) / Fp32.FromInt(stock);
            Fp32 factor = Fp32.One + p.K * ratio;
            factor = Fp32.Clamp(factor, p.Min, p.Max);
            return p.Base * factor;
        }

        /// <summary>
        /// 挂单排序比较(三级全序):价格(买降序/卖升序)→ Tick 升序 → OrderId 升序。
        /// 返回 &lt;0 表示 a 优先(排在 b 前);两单恒可比较,无相等返回(OrderId 唯一兜底)。
        /// </summary>
        public static int CompareOrder(in OrderView a, in OrderView b)
        {
            // 先按方向分组(Buy 在前),否则买卖混合时比较器不满足反对称性,
            // List.Sort 会抛 inconsistent comparison 或产生不确定顺序。
            if (a.Side != b.Side) return a.Side.CompareTo(b.Side);
            // 同方向内:买价高者优先、卖价低者优先
            int c = a.Side == OrderSide.Buy
                ? b.Price.Raw.CompareTo(a.Price.Raw)
                : a.Price.Raw.CompareTo(b.Price.Raw);
            if (c != 0) return c;
            c = a.Tick.CompareTo(b.Tick);
            if (c != 0) return c;
            return a.OrderId.CompareTo(b.OrderId);
        }

        /// <summary>撮合判定:买价 ≥ 卖价且双方剩余 &gt; 0(撮合量 = min(剩余),由 EconomyCore 循环调用)。</summary>
        public static bool CanMatch(in OrderView bid, in OrderView ask)
        {
            return bid.Side == OrderSide.Buy && ask.Side == OrderSide.Sell
                   && bid.Price.Raw >= ask.Price.Raw
                   && bid.Remaining > 0 && ask.Remaining > 0;
        }
    }
}
