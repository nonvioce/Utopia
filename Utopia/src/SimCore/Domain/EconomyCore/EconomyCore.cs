using System;
using System.Collections.Generic;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using DomainEntity = SimCore.Domain.EntityCore;
using DomainItem = SimCore.Domain.ItemCore;
using DomainMorality = SimCore.Domain.MoralityCore;
using System.Text.Json.Nodes;
using SimCore.Save;

namespace SimCore.Domain.EconomyCore
{
    /// <summary>经济查询接口(04 §4.9):物价/库存/交易许可只读视图。</summary>
    public interface IEconomyQuery
    {
        /// <summary>当前价(kind:0 买 / 1 卖)。</summary>
        Fp32 Price(uint townId, ushort itemId, byte kind);

        /// <summary>城镇库存。</summary>
        int Stock(uint townId, ushort itemId);

        /// <summary>交易许可(道德状态/阵营;敌视/通缉 = false)。</summary>
        bool CanTrade(EntityId actor, uint townId);
    }

    /// <summary>挂单(04 §4.9 market_orders 内存镜像)。</summary>
    public sealed class MarketOrder
    {
        public uint OrderId;
        public uint TownId;
        public EntityId Owner;
        public ushort ItemId;
        public int Count;
        public Fp32 Limit;
        public byte Side;      // 0 买 / 1 卖(PricingModel.OrderSide)
        public ulong Tick;     // 挂单 tick
    }

    /// <summary>城镇状态(04 §4.9 economy_towns 内存镜像)。</summary>
    public sealed class TownState
    {
        public Dictionary<ushort, int> Stock = new Dictionary<ushort, int>();
        public Dictionary<ushort, Fp32> PriceCache = new Dictionary<ushort, Fp32>();
        public ulong LastSettleTick;
        /// <summary>所属派系(M4;0 = 无)。</summary>
        public ushort FactionRef;
        /// <summary>是否已应用初始库存(防重复加点)。</summary>
        public bool Initialized;
        /// <summary>NPC 每日交易清单(M4 多城镇;空 = 回退全局默认清单)。</summary>
        public ushort[] ProduceItems = Array.Empty<ushort>();
        public ushort[] SeedItems = Array.Empty<ushort>();
        public ushort[] SupplyItems = Array.Empty<ushort>();
    }

    /// <summary>商店条目只读视图(M2 表现层交易面板)。</summary>
    public readonly struct ShopEntry
    {
        public readonly ushort ItemId;
        public readonly int Stock;
        public readonly Fp32 BuyPrice;
        public readonly Fp32 SellPrice;

        public ShopEntry(ushort itemId, int stock, Fp32 buyPrice, Fp32 sellPrice)
        {
            ItemId = itemId;
            Stock = stock;
            BuyPrice = buyPrice;
            SellPrice = sellPrice;
        }
    }

    /// <summary>
    /// EconomyCore(04 §4.9):城镇库存与动态物价、NPC 挂单撮合、交易结算、非活跃区 catch-up。
    ///
    /// <para><b>顺位 9</b>(Auto 之后):每 K=10 tick 按 PricingModel.CompareOrder 撮合
    /// market_orders → 成交 0x17A + 0x160 结算;PricingModel 依库存/需求更新价格 → 0x179。</para>
    ///
    /// <para><b>catch-up</b>(ADR-0005):城镇进入活跃区时按 tick-last_settle_tick 批量补算
    /// (第一版:直接跳到当前价,聚合为一次 0x179)。</para>
    ///
    /// <para><b>统一金币</b>(内容设计 5.9):余额 = 金币物品在 ItemCore 库存中的数量;
    /// 成交差额经 0x160 结算。</para>
    /// </summary>
    public sealed partial class EconomyCore : IEconomyQuery, ISaveSource
    {
        /// <summary>物价结算周期(tick)。</summary>
        public const int PriceInterval = 10;

        /// <summary>价格档位量化(1/100)。</summary>
        public static readonly Fp32 PriceQuantum = Fp32.FromRatio(1, 100);

        /// <summary>卖价相对买价的系数(买卖价差)。</summary>
        public static readonly Fp32 SellSpread = Fp32.FromRatio(3, 5);

        /// <summary>警惕道德状态的买价倍率/卖价折扣。</summary>
        public static readonly Fp32 WaryPriceMultiplier = Fp32.FromInt(2);

        /// <summary>城镇商品上限(商店查询缓冲)。</summary>
        public const int MaxShopEntries = 128;

        // ==================== 依赖 ====================

        private readonly IWorld _world;
        private readonly IEventBus _bus;
        private readonly TickArena _arena;
        private readonly IContent _content;
        private readonly DomainEntity.IEntityQuery _entityQuery;
        private readonly DomainItem.IItemQuery _itemQuery;

        /// <summary>道德查询(M2:敌视/通缉封锁交易,警惕价格翻倍)。</summary>
        private DomainMorality.IMoralityQuery? _morality;

        /// <summary>NPC 补货/需求随机流(Fork(Economy))。</summary>
        private RngStream _economyRng;

        /// <summary>报纸预报噪声随机流(独立 Fork,不扰动市场 RNG)。</summary>
        private RngStream _newsRng;

        /// <summary>最近一期报纸的节气(0..23;-1 = 尚未发行)。</summary>
        private int _newsTerm = -1;

        /// <summary>最近一期报纸 JSON。</summary>
        private string _newsJson = "{}";

        /// <summary>城镇:townId → 状态。第一版:单城镇(townId=1,开档时创建)。</summary>
        private readonly Dictionary<uint, TownState> _towns = new Dictionary<uint, TownState>();

        /// <summary>NPC 每日供给/需求的商品清单(装配期解析一次)。</summary>
        private ushort[] _produceItems = Array.Empty<ushort>();
        private ushort[] _seedItems = Array.Empty<ushort>();
        private ushort[] _supplyItems = Array.Empty<ushort>();

        /// <summary>订单簿:orderId → 订单(orderId 升序 = 创建序)。</summary>
        private readonly Dictionary<uint, MarketOrder> _orders = new Dictionary<uint, MarketOrder>();

        private uint _nextOrderId = 1;

        private ulong _tick;

        public EconomyCore(IWorld world, IEventBus bus, TickArena arena, IContent content,
            DomainEntity.IEntityQuery entityQuery, DomainItem.IItemQuery itemQuery, ulong worldSeed)
        {
            _world = world;
            _bus = bus;
            _arena = arena;
            _content = content;
            _entityQuery = entityQuery;
            _itemQuery = itemQuery;
            _economyRng = RngStream.Create(worldSeed).Fork(RngSalts.Economy);
            _newsRng = RngStream.Create(worldSeed).Fork(RngSalts.Economy ^ 0x4E455753UL);
        }

        /// <summary>最近一期报纸 JSON(表现层/桥读取)。</summary>
        public string NewspaperJson => _newsJson;

        /// <summary>注入道德查询(M2;构造序在 MoralityCore 之前)。</summary>
        public void SetMoralityQuery(DomainMorality.IMoralityQuery morality) => _morality = morality;

        /// <summary>每 tick 起始由 SimEngine 调用(时钟口径)。</summary>
        public void BeginTick(ulong tick) => _tick = tick;

        /// <summary>开档:创建默认城镇(固定城镇分布在出生点附近,内容设计 6.5;第一版单城镇)。</summary>
        public void EnsureTown(uint townId)
        {
            if (!_towns.ContainsKey(townId))
                _towns.Add(townId, new TownState { LastSettleTick = _tick });
        }

        /// <summary>开档:创建全部内容城镇;无 towns 数据 = 旧单城镇(1)。</summary>
        public void EnsureAllTowns()
        {
            if (_content.TownCount > 0)
            {
                for (ushort h = 1; h <= _content.TownCount; h++)
                {
                    if (!_content.TryGetTown(h, out TownDto def) || def.Id == 0) continue;
                    EnsureTownStock(def.Id);
                }
                return;
            }
            EnsureTownStock(1);
        }

        /// <summary>开档:城镇初始库存 + NPC 交易清单;优先数据表,缺省=旧硬编码。</summary>
        public void EnsureTownStock(uint townId)
        {
            EnsureTown(townId);
            TownState town = _towns[townId];
            if (town.Initialized) return;
            town.Initialized = true;

            if (_content.TryGetTown((ushort)townId, out TownDto def) && def.Id != 0)
            {
                town.FactionRef = def.FactionRef;
                town.ProduceItems = def.Produce;
                town.SeedItems = def.Seeds;
                town.SupplyItems = def.Supplies;
                for (int i = 0; i < def.Stock.Length; i++)
                    AddStock(town, def.Stock[i].ItemId, def.Stock[i].Count);
                return;
            }

            EnsureFallbackLists();
            town.ProduceItems = _produceItems;
            town.SeedItems = _seedItems;
            town.SupplyItems = _supplyItems;

            ushort Id(string id) => _content.ItemIdOf(id);
            AddStock(town, Id("item:wheat_seed"), 20);
            AddStock(town, Id("item:berry_seed"), 15);
            AddStock(town, Id("item:carrot_seed"), 10);
            AddStock(town, Id("item:tomato_seed"), 10);
            AddStock(town, Id("item:potato_seed"), 10);
            AddStock(town, Id("item:cabbage_seed"), 8);
            AddStock(town, Id("item:wheat"), 12);
            AddStock(town, Id("item:berry"), 10);
            AddStock(town, Id("item:stone_pickaxe"), 3);
            AddStock(town, Id("item:capture_net"), 5);
            AddStock(town, Id("item:bandage"), 5);
            AddStock(town, Id("item:spring_water"), 5);
            AddStock(town, Id("item:wood"), 30);
            AddStock(town, Id("item:stone_ore"), 30);
        }

        /// <summary>旧单城镇默认交易清单(仅在无 towns 数据时构建一次)。</summary>
        private void EnsureFallbackLists()
        {
            if (_produceItems.Length > 0) return;
            ushort Id(string id) => _content.ItemIdOf(id);
            _produceItems = BuildIds(Id, "item:wheat", "item:berry", "item:tomato", "item:carrot",
                "item:potato", "item:corn", "item:cabbage", "item:onion");
            _seedItems = BuildIds(Id, "item:wheat_seed", "item:berry_seed", "item:carrot_seed",
                "item:tomato_seed", "item:potato_seed", "item:cabbage_seed");
            _supplyItems = BuildIds(Id, "item:stone_pickaxe", "item:capture_net", "item:bandage",
                "item:spring_water", "item:wood", "item:stone_ore");
        }

        /// <summary>读档:只恢复城镇定义(不重复加初始库存)。</summary>
        private void ApplyTownDefinition(uint townId, TownState town)
        {
            if (_content.TryGetTown((ushort)townId, out TownDto def) && def.Id != 0)
            {
                town.FactionRef = def.FactionRef;
                town.ProduceItems = def.Produce;
                town.SeedItems = def.Seeds;
                town.SupplyItems = def.Supplies;
                return;
            }
            EnsureFallbackLists();
            town.ProduceItems = _produceItems;
            town.SeedItems = _seedItems;
            town.SupplyItems = _supplyItems;
        }

        private static ushort[] BuildIds(Func<string, ushort> resolve, params string[] ids)
        {
            var list = new List<ushort>();
            for (int i = 0; i < ids.Length; i++)
            {
                ushort id = resolve(ids[i]);
                if (id != 0) list.Add(id);
            }
            return list.ToArray();
        }

        private void AddStock(TownState town, ushort itemId, int qty)
        {
            if (itemId == 0 || qty <= 0) return;
            town.Stock[itemId] = (town.Stock.TryGetValue(itemId, out int cur) ? cur : 0) + qty;
            if (!town.PriceCache.ContainsKey(itemId) && _content.TryGetEconomyParams(itemId, out EconomyParams p))
                town.PriceCache[itemId] = p.Base;
        }

        // ==================== 请求处理(装配期注册) ====================

        /// <summary>
        /// 0x170 TradeRequest:CanTrade 校验(道德状态)→ 余额/库存/容量 → 总价按当前价格快照
        /// 计算 → 成交后 0x160 结算 → 0x178。金币 = 货币标签物品(第一版:item:gold)。
        /// </summary>
        public void OnTradeRequest(in SimEvent ev)
        {
            EntityId actor = ev.Target;
            if (!_entityQuery.IsAlive(actor)) return;

            var payload = _arena.GetRef<TradePayload>(ev.Payload);
            uint townId = payload.TownId;
            if (!_towns.ContainsKey(townId) || !_content.TryGetItem(payload.ItemId, out ItemDto item))
            {
                SimLog.Debug($"0x170 拒绝:城镇 {townId} 不存在或物品 {payload.ItemId} 非法");
                return;
            }
            if (!CanTrade(actor, townId))
            {
                SimLog.Debug($"0x170 拒绝:{actor} 道德状态禁止交易");
                return;
            }

            if (payload.Qty <= 0
                || (payload.Kind != PricingModel.OrderSide.Buy && payload.Kind != PricingModel.OrderSide.Sell))
            {
                SimLog.Debug($"0x170 拒绝:数量/方向非法({payload.Qty}/{payload.Kind})");
                return;
            }

            TownState town = _towns[townId];
            Fp32 unitPrice = TradeUnitPrice(actor, townId, payload);
            Fp32 total = unitPrice * Fp32.FromInt(payload.Qty);
            int goldTotal = Math.Max(1, total.ToIntFloor());

            ushort goldId = _content.ItemIdOf("item:gold");
            if (goldId == 0)
            {
                SimLog.Warn("0x170 拒绝:数据表缺 item:gold(货币)");
                return;
            }

            if (payload.Kind == PricingModel.OrderSide.Buy)
            {
                // 买:金币足够 + 城镇库存足够 + 背包容量
                if (_itemQuery.Count(actor, goldId) < goldTotal)
                {
                    SimLog.Debug($"0x170 拒绝:{actor} 金币不足({goldTotal})");
                    return;
                }
                int stock = town.Stock.TryGetValue(payload.ItemId, out int s) ? s : 0;
                if (stock < payload.Qty)
                {
                    SimLog.Debug($"0x170 拒绝:城镇库存不足({stock} < {payload.Qty})");
                    return;
                }
                if (!_itemQuery.HasCapacity(actor, payload.ItemId, payload.Qty))
                {
                    SimLog.Debug($"0x170 拒绝:{actor} 背包容量不足");
                    return;
                }
                Transfer(actor, default, goldId, goldTotal, DomainItem.TransferReasons.Trade);
                Transfer(default, actor, payload.ItemId, payload.Qty, DomainItem.TransferReasons.Trade);
                town.Stock[payload.ItemId] = stock - payload.Qty;
            }
            else
            {
                // 卖:物品足够 + 城镇金币池(第一版:城镇金币池无限,库存吸纳)
                if (!CanSell(actor, payload))
                {
                    SimLog.Debug($"0x170 拒绝:{actor} 品质 {payload.Quality} 物品不足");
                    return;
                }
                Transfer(actor, default, payload.ItemId, payload.Qty, DomainItem.TransferReasons.Trade,
                    payload.Quality, payload.Quality != 0);
                Transfer(default, actor, goldId, goldTotal, DomainItem.TransferReasons.Trade);
                town.Stock[payload.ItemId] = (town.Stock.TryGetValue(payload.ItemId, out int s) ? s : 0) + payload.Qty;
            }

            // 价格反馈(库存变化 → 需求/供给调整)
            var info = new TradeInfoPayload(actor, townId, payload.ItemId, payload.Qty, unitPrice, payload.Kind);
            uint h = _arena.Alloc(info);
            _bus.Publish(SimEvent.Broadcast(EventIds.TradeCompleted, actor, actor, total, h));
        }

        /// <summary>0x171 OrderPlaceRequest:余额/库存托管 → 订单簿(PricingModel.CompareOrder 排序)。</summary>
        public void OnOrderPlaceRequest(in SimEvent ev)
        {
            EntityId trader = ev.Target;
            if (!_entityQuery.IsAlive(trader)) return;

            var payload = _arena.GetRef<OrderPayload>(ev.Payload);
            if (!_towns.ContainsKey(payload.TownId))
            {
                SimLog.Debug($"0x171 拒绝:城镇 {payload.TownId} 不存在");
                return;
            }
            if (payload.Qty <= 0 || !_content.TryGetItem(payload.ItemId, out _))
            {
                SimLog.Debug($"0x171 拒绝:数量/物品非法({payload.Qty} / {payload.ItemId})");
                return;
            }
            if (payload.Side != PricingModel.OrderSide.Buy && payload.Side != PricingModel.OrderSide.Sell)
            {
                SimLog.Debug($"0x171 拒绝:非法挂单方向 {payload.Side}");
                return;
            }
            if (payload.Limit.Raw <= 0)
            {
                SimLog.Debug("0x171 拒绝:限价必须 > 0");
                return;
            }

            var order = new MarketOrder
            {
                OrderId = _nextOrderId++,
                TownId = payload.TownId,
                Owner = trader,
                ItemId = payload.ItemId,
                Count = payload.Qty,
                Limit = payload.Limit,
                Side = payload.Side,
                Tick = _tick,
            };
            _orders.Add(order.OrderId, order);
        }

        // ==================== tick 逻辑(顺位 9,02 §2.8) ====================

        /// <summary>每 K tick:撮合订单(固定序)→ 价格更新(0x179,1/100 量化)。</summary>
        public void Tick()
        {
            if (_tick % PriceInterval != 0) return;

            EnsureNewspaper();
            MatchOrders();
            if (_tick != 0 && _tick % (ulong)SimClock.TicksPerDay == 0)
                NpcMarketTick();
            UpdatePrices();
        }

        /// <summary>
        /// NPC 自主交易的最小模型(M2):每日 NPC 农民向城镇卖出农产品、买入种子,
        /// 工具少量补货;供需变化经 UpdatePrices 反映为价格波动(0x179)。
        /// 待 M3 接入真实 NPC 订单簿后可替换本方法,事件契约不变。
        /// </summary>
        private void NpcMarketTick()
        {
            // 确定性:经济 RNG 不能按字典插入序分配;按城镇 ID 升序遍历。
            var townIds = new List<uint>(_towns.Keys);
            townIds.Sort();
            for (int t = 0; t < townIds.Count; t++)
            {
                uint townId = townIds[t];
                if (!_towns.TryGetValue(townId, out TownState? maybeTown) || maybeTown is null) continue;
                TownState town = maybeTown;
                if (town.ProduceItems.Length == 0 && town.SeedItems.Length == 0
                    && town.SupplyItems.Length == 0)
                    ApplyTownDefinition(townId, town);
                for (int i = 0; i < town.ProduceItems.Length; i++)
                {
                    int qty = _economyRng.NextInt(1, 4);
                    town.Stock[town.ProduceItems[i]] = StockOf(town, town.ProduceItems[i]) + qty;
                }
                for (int i = 0; i < town.SeedItems.Length; i++)
                {
                    int qty = _economyRng.NextInt(0, 3);
                    town.Stock[town.SeedItems[i]] = Math.Max(0, StockOf(town, town.SeedItems[i]) - qty);
                }
                for (int i = 0; i < town.SupplyItems.Length; i++)
                {
                    if (_economyRng.NextChance(1, 3))
                        town.Stock[town.SupplyItems[i]] = StockOf(town, town.SupplyItems[i]) + 1;
                }
            }
        }

        private static int StockOf(TownState town, ushort itemId) =>
            town.Stock.TryGetValue(itemId, out int stock) ? stock : 0;

        /// <summary>撮合:买/卖订单按 CompareOrder 排序后贪心匹配 → 0x17A + 0x160 结算。</summary>
        private void MatchOrders()
        {
            // 收集活跃订单并按(物品, 价格序, tick, id)排序(确定性)
            var orders = new List<MarketOrder>(_orders.Count);
            foreach (KeyValuePair<uint, MarketOrder> kv in _orders)
            {
                if (kv.Value.Count > 0) orders.Add(kv.Value);
            }
            orders.Sort((a, b) =>
            {
                int c = a.TownId.CompareTo(b.TownId);
                if (c != 0) return c;
                c = a.ItemId.CompareTo(b.ItemId);
                if (c != 0) return c;
                return PricingModel.CompareOrder(new OrderView(a.Limit, a.Tick, a.OrderId, a.Side, a.Count),
                    new OrderView(b.Limit, b.Tick, b.OrderId, b.Side, b.Count));
            });

            for (int i = 0; i < orders.Count; i++)
            {
                MarketOrder bid = orders[i];
                if (bid.Side != PricingModel.OrderSide.Buy || bid.Count <= 0) continue;
                for (int j = 0; j < orders.Count && bid.Count > 0; j++)
                {
                    MarketOrder ask = orders[j];
                    if (ask.Side != PricingModel.OrderSide.Sell || ask.TownId != bid.TownId
                        || ask.ItemId != bid.ItemId || ask.Count <= 0) continue;
                    if (!PricingModel.CanMatch(new OrderView(bid.Limit, bid.Tick, bid.OrderId, bid.Side, bid.Count),
                            new OrderView(ask.Limit, ask.Tick, ask.OrderId, ask.Side, ask.Count)))
                        continue;
                    int qty = Math.Min(bid.Count, ask.Count);
                    // 成交价 = 卖方限价(先到者定价;第一版契约)
                    Fp32 price = ask.Limit;
                    Transfer(bid.Owner, ask.Owner, MoneyItemId, (price * Fp32.FromInt(qty)).ToIntFloor(), DomainItem.TransferReasons.Trade);
                    Transfer(ask.Owner, bid.Owner, bid.ItemId, qty, DomainItem.TransferReasons.Trade);
                    bid.Count -= qty;
                    ask.Count -= qty;

                    var fill = new FillInfoPayload(ask.OrderId, bid.OrderId, price, qty);
                    uint fh = _arena.Alloc(fill);
                    _bus.Publish(SimEvent.Broadcast(EventIds.OrderFilled, bid.Owner, ask.Owner, Fp32.FromInt(qty), fh));
                }
                if (bid.Count <= 0) _orders.Remove(bid.OrderId);
            }
        }

        /// <summary>价格更新:PricingModel 依库存/需求 → 0x179(档位变化才发)。</summary>
        private void UpdatePrices()
        {
            foreach (KeyValuePair<uint, TownState> kv in _towns)
            {
                TownState town = kv.Value;
                foreach (KeyValuePair<ushort, int> stockKv in town.Stock)
                {
                    if (!_content.TryGetEconomyParams(stockKv.Key, out EconomyParams p)) continue;
                    Fp32 old = town.PriceCache.TryGetValue(stockKv.Key, out Fp32 o) ? o : p.Base;
                    int demand = DemandOf(stockKv.Key);
                    Fp32 next = PricingModel.NextPriceTick(new PriceParams(p.Base, p.K, p.Min, p.Max), stockKv.Value, demand);
                    if (Math.Abs(next.Raw - old.Raw) >= PriceQuantum.Raw)
                    {
                        town.PriceCache[stockKv.Key] = next;
                        var info = new PriceInfoPayload(kv.Key, stockKv.Key, old, next, 0);
                        uint h = _arena.Alloc(info);
                        _bus.Publish(SimEvent.Broadcast(EventIds.PriceChanged, default, default, next, h));
                    }
                }
                town.LastSettleTick = _tick;
            }
        }

        /// <summary>每节气发行一期报纸:四版 + 带噪声的下一期行情预测。</summary>
        private void EnsureNewspaper()
        {
            byte term = Calendar.TermOfDay(Calendar.DayOfYear(_tick));
            if (term == _newsTerm) return;
            _newsTerm = term;
            if (!_content.TryGetNewspaper(out NewspaperDto paper))
            {
                _newsJson = "{}";
                return;
            }

            var sections = new JsonArray();
            for (int i = 0; i < paper.Sections.Length; i++)
            {
                NewspaperSectionDto s = paper.Sections[i];
                string text = s.Key switch
                {
                    "market" => MarketForecast(term, paper.ForecastNoise),
                    "weather" => WeatherReport(term),
                    "policy" => "政令平稳，税率未变。",
                    "social" => "商队往来正常，镇上无大事。",
                    _ => "",
                };
                sections.Add(new JsonObject
                {
                    ["key"] = s.Key,
                    ["title"] = s.Title,
                    ["text"] = text,
                });
            }
            _newsJson = new JsonObject
            {
                ["year"] = Calendar.DayOfTick(_tick) / SimClock.YearDays + 1,
                ["term"] = (int)term,
                ["sections"] = sections,
            }.ToJsonString();
        }

        private string MarketForecast(byte term, Fp32 noise)
        {
            byte next = (byte)((term + 1) % 24);
            int cur = _content.TryGetMarketTerm(term, out MarketTermDto c) ? c.DemandMult.Raw : Fp32.OneRaw;
            int nxt = _content.TryGetMarketTerm(next, out MarketTermDto n) ? n.DemandMult.Raw : Fp32.OneRaw;
            int dir = nxt > cur ? 1 : nxt < cur ? -1 : 0;
            int noisePct = (noise * Fp32.FromInt(100)).ToIntRounded();
            if (noisePct > 0 && _newsRng.NextChance(noisePct, 100)) dir = -dir;
            return dir > 0 ? "下期行情看涨。" : dir < 0 ? "下期行情看跌。" : "下期行情持平。";
        }

        private static string WeatherReport(byte term)
        {
            Fp32 temp = Calendar.TermTemperatureBaseline(term, 0x11);
            Fp32 hum = Calendar.TermHumidityBaseline(term, 0x11);
            return $"当前气温约 {temp.ToIntRounded()}℃，湿度约 {(hum * Fp32.FromInt(100)).ToIntRounded()}%。";
        }

        /// <summary>当前节气需求倍率(100 = 基准;UI 行情面板)。</summary>
        public int CurrentDemandPercent => DemandOf(0);

        /// <summary>需求基线:100 × 当前节气需求倍率;缺表 = 100。</summary>
        private int DemandOf(ushort itemId)
        {
            byte term = Calendar.TermOfDay(Calendar.DayOfYear(_tick));
            return _content.TryGetMarketTerm(term, out MarketTermDto m)
                ? MarketDemand.Demand(100, m)
                : 100;
        }

        private bool CanSell(EntityId actor, in TradePayload payload)
        {
            int available = payload.Quality == 0
                ? _itemQuery.Count(actor, payload.ItemId)
                : _itemQuery.CountQuality(actor, payload.ItemId, payload.Quality);
            return available >= payload.Qty;
        }

        private Fp32 TradeUnitPrice(EntityId actor, uint townId, in TradePayload payload)
        {
            Fp32 price = CurrentPrice(actor, townId, payload.ItemId, payload.Kind);
            return payload.Kind == PricingModel.OrderSide.Sell && payload.Quality > 0
                ? price * QualityPriceMult(payload.Quality)
                : price;
        }

        private void Transfer(EntityId from, EntityId to, ushort itemId, int qty, byte reason,
            byte quality = 0, bool strictQuality = false)
        {
            var transfer = new DomainItem.TransferPayload(from, to, itemId, qty, reason, 0, quality,
                strictQuality);
            uint h = _arena.Alloc(transfer);
            _bus.Publish(SimEvent.Directed(EventIds.TransferRequest, to, from, Fp32.Zero, h));
        }

        /// <summary>品质售价倍率(凡/良/上/极)。</summary>
        public static Fp32 QualityPriceMult(byte quality) => quality switch
        {
            1 => Fp32.FromRatio(5, 4),
            2 => Fp32.FromRatio(3, 2),
            3 => Fp32.FromInt(2),
            _ => Fp32.One,
        };

        private ushort MoneyItemId => _content.ItemIdOf("item:gold");

        // ==================== IEconomyQuery 实现 ====================

        public Fp32 Price(uint townId, ushort itemId, byte kind)
            => CurrentPrice(default, townId, itemId, kind);

        /// <summary>指定买家的成交价(M2:警惕道德买价翻倍/卖价减半)。</summary>
        public Fp32 PriceFor(EntityId actor, uint townId, ushort itemId, byte kind)
            => CurrentPrice(actor, townId, itemId, kind);

        private Fp32 CurrentPrice(EntityId actor, uint townId, ushort itemId, byte kind)
        {
            if (!_towns.TryGetValue(townId, out TownState? town)) return Fp32.Zero;
            Fp32 market;
            if (town.PriceCache.TryGetValue(itemId, out Fp32 cached)) market = cached;
            else if (_content.TryGetEconomyParams(itemId, out EconomyParams p)) market = p.Base;
            else market = _content.TryGetItem(itemId, out ItemDto item) ? item.PriceBase : Fp32.Zero;

            Fp32 price = kind == PricingModel.OrderSide.Sell ? market * SellSpread : market;
            if (actor.IsValid)
            {
                Fp32 skillMult = kind == PricingModel.OrderSide.Sell
                    ? Fp32.One + _entityQuery.GetStat(actor, Components.StatKey.ShopSellMult)
                    : Fp32.One + _entityQuery.GetStat(actor, Components.StatKey.ShopPriceMult);
                price *= Fp32.Clamp(skillMult, Fp32.FromRatio(1, 2), Fp32.FromInt(2));
            }
            if (actor.IsValid && _morality != null && _morality.State(actor) == DomainMorality.MoralityState.Wary)
                price = kind == PricingModel.OrderSide.Sell
                    ? price / WaryPriceMultiplier
                    : price * WaryPriceMultiplier;
            return price;
        }

        public int Stock(uint townId, ushort itemId)
        {
            if (!_towns.TryGetValue(townId, out TownState? town)) return 0;
            return town.Stock.TryGetValue(itemId, out int s) ? s : 0;
        }

        /// <summary>
        /// 交易许可(M2):敌视/通缉 = 拒绝;警惕 = 允许但价格翻倍(见 CurrentPrice)。
        /// 阵营敌视后续经 0x18A 冻结扩展。
        /// </summary>
        public bool CanTrade(EntityId actor, uint townId)
        {
            if (!_entityQuery.IsAlive(actor)) return false;
            if (!_towns.TryGetValue(townId, out TownState? town)) return false;
            if (_morality == null) return true;
            if (_morality.State(actor) >= DomainMorality.MoralityState.Hostile) return false;
            // M4 派系:城镇所属派系敌视玩家 → 拒绝交易。
            if (town.FactionRef != 0 && _morality.IsFactionHostile(actor, town.FactionRef)) return false;
            return true;
        }

        /// <summary>商店条目(按物品句柄升序;M2 交易面板)。返回写入条数。</summary>
        public int CopyShop(EntityId actor, uint townId, Span<ShopEntry> buffer)
        {
            if (!_towns.TryGetValue(townId, out TownState? town)) return 0;
            var ids = new List<ushort>(town.Stock.Count);
            foreach (KeyValuePair<ushort, int> kv in town.Stock)
                if (kv.Value > 0) ids.Add(kv.Key);
            ids.Sort();
            int n = Math.Min(ids.Count, buffer.Length);
            for (int i = 0; i < n; i++)
            {
                ushort itemId = ids[i];
                buffer[i] = new ShopEntry(itemId, StockOf(town, itemId),
                    CurrentPrice(actor, townId, itemId, PricingModel.OrderSide.Buy),
                    CurrentPrice(actor, townId, itemId, PricingModel.OrderSide.Sell));
            }
            return n;
        }

        /// <summary>0x18A 订阅:敌对阵营城镇冻结交易并撤单(第一版:撤该城镇全部挂单)。</summary>
        public static void OnFactionHostilityChanged(in SimEvent ev)
        {
            // 第一版:无阵营数据,空实现(扩展位;04 §4.9 语义)
        }
    }
}
