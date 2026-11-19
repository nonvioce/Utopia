using System;
using System.Collections.Generic;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using DomainEntity = SimCore.Domain.EntityCore;
using DomainItem = SimCore.Domain.ItemCore;
using DomainWorld = SimCore.Domain.WorldCore;
using System.Text.Json.Nodes;
using SimCore.Save;

namespace SimCore.Domain.FarmCore
{
    /// <summary>地块视图(04 §4.6 IFarmQuery.PlotView;M2 增地块 ID/格/主人/阶段进度)。</summary>
    public readonly struct PlotView
    {
        /// <summary>地块 ID(0 = 不存在)。</summary>
        public readonly int PlotId;
        /// <summary>格。</summary>
        public readonly Cell Cell;
        /// <summary>作物句柄(0 = 空地)。</summary>
        public readonly ushort CropId;
        /// <summary>当前阶段(0 起;成熟 = 阶段数)。</summary>
        public readonly byte Stage;
        /// <summary>总生长进度(0..1)。</summary>
        public readonly Fp32 Growth;
        /// <summary>当前阶段进度(0..1)。</summary>
        public readonly Fp32 StageProgress;
        /// <summary>湿度(0..1)。</summary>
        public readonly Fp32 Moisture;
        /// <summary>虫害严重度(0..1)。</summary>
        public readonly Fp32 Pest;
        /// <summary>是否成熟(末阶段)。</summary>
        public readonly bool Mature;
        /// <summary>主人(0 = 无主)。</summary>
        public readonly EntityId Owner;
        /// <summary>肥力(0.5..1.5;1 = 中性;M4 施肥)。</summary>
        public readonly Fp32 Fertility;
        /// <summary>是否耕地(M4;耕地保湿且增产)。</summary>
        public readonly bool IsFarmland;
        /// <summary>再生倒计时(0 = 非再生/已可收)。</summary>
        public readonly int RegrowDaysLeft;
        /// <summary>已收获次数。</summary>
        public readonly int HarvestCount;
        /// <summary>是否枯萎。</summary>
        public readonly bool Dead;
        /// <summary>枯萎原因(0 无 / 1 冻害 / 2 乌鸦 / 3 虫害 / 4 其他)。</summary>
        public readonly byte DeathReason;
        /// <summary>肥料句柄(0 = 无)。</summary>
        public readonly ushort FertilizerId;
        /// <summary>肥料剩余天数(0 = 持续到收获)。</summary>
        public readonly int FertilizerDaysLeft;
        /// <summary>今日是否已浇水(生长门控)。</summary>
        public readonly bool WateredToday;

        public PlotView(int plotId, Cell cell, ushort cropId, byte stage, Fp32 growth, Fp32 stageProgress,
            Fp32 moisture, Fp32 pest, bool mature, EntityId owner,
            Fp32 fertility = default, bool isFarmland = false,
            int regrowDaysLeft = 0, int harvestCount = 0, bool dead = false, byte deathReason = 0,
            ushort fertilizerId = 0, int fertilizerDaysLeft = 0, bool wateredToday = false)
        {
            PlotId = plotId;
            Cell = cell;
            CropId = cropId;
            Stage = stage;
            Growth = growth;
            StageProgress = stageProgress;
            Moisture = moisture;
            Pest = pest;
            Mature = mature;
            Owner = owner;
            Fertility = fertility.Raw == 0 ? Fp32.One : fertility;
            IsFarmland = isFarmland;
            RegrowDaysLeft = regrowDaysLeft;
            HarvestCount = harvestCount;
            Dead = dead;
            DeathReason = deathReason;
            FertilizerId = fertilizerId;
            FertilizerDaysLeft = fertilizerDaysLeft;
            WateredToday = wateredToday;
        }
    }

    /// <summary>农业查询接口(04 §4.6):地块只读视图,域模块经 SimContext 注入。</summary>
    public interface IFarmQuery
    {
        /// <summary>地块视图(不存在 = PlotId 0)。</summary>
        PlotView GetPlot(int plotId);

        /// <summary>湿度。</summary>
        Fp32 GetMoisture(int plotId);

        /// <summary>是否成熟。</summary>
        bool IsMature(int plotId);

        /// <summary>地块总数(按 plotId 升序枚举)。</summary>
        int PlotCount { get; }

        /// <summary>按升序索引取地块视图(0 &lt;= index &lt; PlotCount)。</summary>
        PlotView GetPlotAt(int index);

        /// <summary>按格查地块(0 = 无地块)。</summary>
        int PlotIdAtCell(Cell cell);

        /// <summary>杂交后的品种库基因组(无 = 空)。</summary>
        ReadOnlySpan<byte> GetCultivar(ushort cropId);

        /// <summary>地块当前基因组(M4 每粒种子基因;无 = 空)。</summary>
        ReadOnlySpan<byte> GetPlotGenome(int plotId);
    }

    /// <summary>
    /// FarmCore(04 §4.6):作物地块与生长模型(土壤/湿度/气候/虫害/基因表现)。
    ///
    /// <para><b>顺位 6</b>(Combat 之后):每 K=10 tick 按 plotId 升序批量结算:
    /// <c>growth += 基因生长速率 × 湿度 × 气候适应 × (1-虫害) × dt</c>,全 Fp32;
    /// 阶段变化发 0x148。</para>
    ///
    /// <para><b>湿度</b>:降雨/风暴整体加成、温度蒸发、0x141 补水;干旱停止生长。</para>
    ///
    /// <para><b>虫害</b>:RngStream.Fork(Pest) + 作物基础抗虫/基因抗虫抽取;爆发发 0x149。</para>
    ///
    /// <para><b>M2 基因/选种</b>:每块地保存二倍体基因组;播种时优先使用品种库中的杂交
    /// 基因组,否则按世界随机流生成初始基因型。
    /// 0x143 杂交两块成熟同作物地块 → GeneticsEngine.Cross → 写入品种库并 0x14B;
    /// 之后播种该作物即继承改良基因(生长/产量/抗虫/耐候)。</para>
    ///
    /// <para><b>第一版常量</b>:肥力恒 1(土壤系统后置内容表)、蒸发每 tick 0.0005、
    /// 降雨每生长周期 +0.02、干旱阈值 0.05、虫害基础 1/500 每周期。</para>
    /// </summary>
    public sealed partial class FarmCore : IFarmQuery, ISaveSource
    {
        // ==================== 第一版常量(后置内容表) ====================

        /// <summary>生长结算周期(tick)。</summary>
        public const int GrowthInterval = 10;

        /// <summary>蒸发速率(每 tick;种田 v2:满湿约 1 游戏日见底,仅用于表现/保水)。</summary>
        public static readonly Fp32 EvaporationPerTick = Fp32.FromRatio(1, SimClock.TicksPerDay);

        /// <summary>降雨/风暴每生长周期湿度加成。</summary>
        public static readonly Fp32 RainMoistureBonus = Fp32.FromRatio(1, 50);

        /// <summary>干旱表现阈值(低于此显示干旱;生长门控是 WateredToday)。</summary>
        public static readonly Fp32 MinMoistureForGrowth = Fp32.FromRatio(1, 20);

        /// <summary>虫害每日基础概率(3%,按抗虫比例线性降低)。</summary>
        public const int PestChancePerDay = 30; // 30/1000

        /// <summary>虫害爆发初始严重度。</summary>
        public static readonly Fp32 PestOutbreakSeverity = Fp32.FromRatio(1, 2);

        /// <summary>虫害每日自然消退。</summary>
        public static readonly Fp32 PestDecayPerDay = Fp32.FromRatio(1, 10);

        /// <summary>肥力每日退化/休耕恢复。</summary>
        public static readonly Fp32 FertilityDecayPerDay = Fp32.FromRatio(2, 1000);

        /// <summary>休耕地力恢复。</summary>
        public static readonly Fp32 FertilityRecoverPerDay = Fp32.FromRatio(1, 1000);

        /// <summary>不适气候生长因子。</summary>
        public static readonly Fp32 BadClimateFactor = Fp32.FromRatio(1, 2);

        /// <summary>地块上限(第一版)。</summary>
        public const int MaxPlots = 4096;

        /// <summary>收获经验(计入 skill:farming 熟练度)。</summary>
        public const int HarvestExp = 5;

        // ==================== 依赖 ====================

        private readonly IWorld _world;
        private readonly IEventBus _bus;
        private readonly TickArena _arena;
        private readonly IContent _content;
        private readonly DomainWorld.IWorldQuery _worldQuery;
        private readonly DomainEntity.IEntityQuery _entityQuery;
        private readonly DomainItem.IItemQuery _itemQuery;

        /// <summary>地块表:plotId → 地块状态(按 plotId 升序扫描)。</summary>
        private readonly Dictionary<int, PlotState> _plots = new Dictionary<int, PlotState>();

        /// <summary>格 → 地块 ID(种植校验用)。</summary>
        private readonly Dictionary<Cell, int> _plotByCell = new Dictionary<Cell, int>();

        /// <summary>品种库:作物句柄 → 最近一次杂交基因组(播种继承)。</summary>
        private readonly Dictionary<ushort, byte[]> _cultivars = new Dictionary<ushort, byte[]>();

        /// <summary>下一地块 ID(单调)。</summary>
        private int _nextPlotId = 1;

        /// <summary>虫害抽取随机流(世界级,Fork(Pest))。</summary>
        private RngStream _pestRng;

        /// <summary>初始基因型随机流(世界级,Fork(CropPlant))。</summary>
        private RngStream _plantRng;

        /// <summary>杂交重组随机流(世界级,Fork(CropCross))。</summary>
        private RngStream _crossRng;

        private ulong _tick;

        /// <summary>世界种子(品质无状态派生用)。</summary>
        private readonly ulong _worldSeed;

        private sealed class PlotState
        {
            public Cell Cell;
            public ushort CropId;
            public EntityId Owner;
            public byte Stage;
            public byte StageCount;
            public Fp32 StageProgress;
            public Fp32 Moisture;
            public Fp32 Pest;
            public bool Mature;
            public byte[] Genome = Array.Empty<byte>();
            /// <summary>肥力(0.5..1.5;M4 施肥/作物生长乘数)。</summary>
            public Fp32 Fertility;
            /// <summary>是否耕地(M4;保湿 + 增产)。</summary>
            public bool IsFarmland;
            /// <summary>今日是否已浇水(生长门控)。</summary>
            public bool WateredToday;
            /// <summary>昨日是否浇水(黎明结算/再生倒计时)。</summary>
            public bool WateredYesterday;
            /// <summary>再生倒计时(>0 = 正在再生)。</summary>
            public int RegrowDaysLeft;
            /// <summary>已收获次数。</summary>
            public int HarvestCount;
            /// <summary>播种日(年内日序号)。</summary>
            public int PlantedDay;
            /// <summary>是否枯萎。</summary>
            public bool Dead;
            /// <summary>枯萎原因(0 无 / 1 冻害 / 2 乌鸦 / 3 虫害 / 4 其他)。</summary>
            public byte DeathReason;
            /// <summary>肥料表句柄(0 = 无)。</summary>
            public ushort FertilizerId;
            /// <summary>肥料剩余天数(0 = 持续到收获)。</summary>
            public int FertilizerDaysLeft;
            /// <summary>施药后虫害免疫天数。</summary>
            public int PestImmuneDays;
            /// <summary>上一茬科属(轮作;0xFF = 无)。</summary>
            public byte LastFamily = 0xFF;
        }

        public FarmCore(IWorld world, IEventBus bus, TickArena arena, IContent content,
            DomainWorld.IWorldQuery worldQuery, DomainEntity.IEntityQuery entityQuery, DomainItem.IItemQuery itemQuery,
            ulong worldSeed)
        {
            _world = world;
            _bus = bus;
            _arena = arena;
            _content = content;
            _worldQuery = worldQuery;
            _entityQuery = entityQuery;
            _itemQuery = itemQuery;
            _worldSeed = worldSeed;
            _pestRng = RngStream.Create(worldSeed).Fork(RngSalts.Pest);
            _plantRng = RngStream.Create(worldSeed).Fork(RngSalts.CropPlant);
            _crossRng = RngStream.Create(worldSeed).Fork(RngSalts.CropCross);
        }

        /// <summary>每 tick 起始由 SimEngine 调用(时钟口径)。</summary>
        public void BeginTick(ulong tick) => _tick = tick;

        // ==================== 请求处理(装配期注册) ====================

        /// <summary>0x140 PlantRequest:种子→作物映射 → 消耗种子(0x160)→ 建地块(基因组入档)。</summary>
        public void OnPlantRequest(in SimEvent ev)
        {
            EntityId actor = ev.Target;
            if (!_entityQuery.IsAlive(actor)) return;

            var payload = _arena.GetRef<PlantPayload>(ev.Payload);
            if (!ValidatePlantCell(actor, in payload, out bool isFarmland)) return;
            if (!_content.TryGetItem(payload.SeedRef, out ItemDto seed) || (seed.Tags & ItemTags.Seed) == 0)
            {
                SimLog.Debug($"0x140 拒绝:物品 {payload.SeedRef} 非种子");
                return;
            }
            ushort cropId = _content.CropOfSeed(payload.SeedRef);
            if (cropId == 0 || !_content.TryGetCrop(cropId, out CropDto crop))
            {
                SimLog.Debug($"0x140 拒绝:种子 {payload.SeedRef} 未映射到作物");
                return;
            }
            if (!_content.TryGetGene(crop.GeneTableId, out GeneDto geneTable))
            {
                SimLog.Debug($"0x140 拒绝:作物 {cropId} 无基因表");
                return;
            }
            if (_plots.Count >= MaxPlots)
            {
                SimLog.Debug($"0x140 拒绝:地块数已达上限 {MaxPlots}");
                return;
            }
            if (!_itemQuery.HasItem(actor, payload.SeedRef))
            {
                SimLog.Debug($"0x140 拒绝:{actor} 无种子");
                return;
            }

            DomainWorld.ClimateSample climate = _worldQuery.SampleClimate(payload.Cell);
            int season = Calendar.SeasonOfTick(_tick);
            Fp32 hum = Calendar.HumidityBaseline(season, climate.Encoded);

            // M4 每粒种子基因:优先使用即将被消耗的种子堆基因组;无则品种库;再则初始基因型。
            byte[]? seedGenome = _itemQuery.PeekSeedGenome(actor, payload.SeedRef);
            _itemQuery.ConsumeOne(actor, payload.SeedRef, DomainItem.TransferReasons.Consume);

            byte[] genome = seedGenome != null && GeneticsEngine.Validate(seedGenome, geneTable)
                ? seedGenome
                : _cultivars.TryGetValue(cropId, out byte[]? cultivar)
                    && GeneticsEngine.Validate(cultivar, geneTable)
                        ? (byte[])cultivar.Clone()
                        : GenerateInitialGenome(geneTable);

            int plotId = _nextPlotId++;
            _plots.Add(plotId, new PlotState
            {
                Cell = payload.Cell,
                CropId = cropId,
                Owner = actor,
                Stage = 0,
                StageCount = (byte)Math.Clamp(crop.Stages.Length, 1, 255),
                StageProgress = Fp32.Zero,
                Moisture = _worldQuery.NearWater(payload.Cell, WaterReach)
                    ? Fp32.One
                    : Fp32.Clamp(hum, Fp32.FromRatio(1, 5), Fp32.One),
                Pest = Fp32.Zero,
                Mature = false,
                Genome = genome,
                Fertility = Fp32.One,
                IsFarmland = isFarmland,
                PlantedDay = Calendar.DayOfYear(_tick),
            });
            _plotByCell.Add(payload.Cell, plotId);

            var planted = new CropPlantedPayload(plotId, cropId, payload.Cell, actor);
            uint ph = _arena.Alloc(planted);
            _bus.Publish(SimEvent.Broadcast(EventIds.CropPlanted, actor, actor, Fp32.Zero, ph));
        }

        /// <summary>原 OnPlantRequest 前段:格已加载/在范围内/无地块 + 可种植地表(草地或耕地)。</summary>
        private bool ValidatePlantCell(EntityId actor, in PlantPayload payload, out bool isFarmland)
        {
            isFarmland = false;
            if (!_worldQuery.IsCellLoaded(payload.Cell))
            {
                SimLog.Debug($"0x140 拒绝:格 {payload.Cell} 区块未加载");
                return false;
            }
            if (!InReach(actor, payload.Cell))
            {
                SimLog.Debug($"0x140 拒绝:{actor} 距离 {payload.Cell} 过远");
                return false;
            }
            if (_plotByCell.ContainsKey(payload.Cell))
            {
                SimLog.Debug($"0x140 拒绝:格 {payload.Cell} 已有地块");
                return false;
            }
            // 种植允许自然草地或耕地(M4);采集物/矿脉/石地/其他玩家方块不可。
            ushort block = _worldQuery.GetBlock(payload.Cell);
            isFarmland = block == DomainWorld.BlockIds.Farmland;
            if (_worldQuery.NaturalBase(payload.Cell) != DomainWorld.BlockIds.Grass
                || (block != DomainWorld.BlockIds.Grass && !isFarmland))
            {
                SimLog.Debug($"0x140 拒绝:格 {payload.Cell} 不是可种植的草地/耕地");
                return false;
            }
            return true;
        }

        /// <summary>0x141 WaterRequest:湿度 clamp[0,1];manual 需水具(第一版免水具)。</summary>
        public void OnWaterRequest(in SimEvent ev)
        {
            EntityId actor = ev.Target;
            if (!_entityQuery.IsAlive(actor)) return;

            var payload = _arena.GetRef<WaterPayload>(ev.Payload);
            if (!_plots.TryGetValue(payload.PlotId, out PlotState? plot))
            {
                // PlotId=0 + 水格 = 补水壶(种田 v2)。
                if (payload.PlotId == 0 && payload.Mode == 0 && InReach(actor, payload.Cell)
                    && _worldQuery.GetBlock(payload.Cell) == DomainWorld.BlockIds.Water)
                {
                    ushort can = _itemQuery.FindItemWithTag(actor, ItemTags.WateringCan);
                    if (can == 0) return;
                    var refill = new ToolRefillPayload(can, 0);
                    uint rh = _arena.Alloc(refill);
                    _bus.Publish(SimEvent.Directed(EventIds.ToolRefillRequest, actor, actor, Fp32.Zero, rh));
                }
                else
                {
                    SimLog.Debug($"0x141 拒绝:地块 {payload.PlotId} 不存在");
                }
                return;
            }
            if (payload.Mode == 0 && !InReach(actor, plot.Cell))
            {
                SimLog.Debug($"0x141 拒绝:{actor} 距离地块 {payload.PlotId} 过远");
                return;
            }
            // M4 水具:手动浇水需携带浇水工具;农业机(模式 1)免校验。
            if (payload.Mode == 0)
            {
                ushort can = _itemQuery.FindItemWithTag(actor, ItemTags.WateringCan);
                if (can == 0)
                {
                    SimLog.Debug($"0x141 拒绝:{actor} 未携带浇水工具");
                    return;
                }
                Fp32 suitability = _content.TryGetCrop(plot.CropId, out CropDto crop)
                    ? CropGrowth.Suitability(crop, Calendar.DayOfYear(_tick))
                    : Fp32.One;
                int cost = Math.Max(1,
                    CropGrowth.InputMultiplier(crop, suitability).ToIntCeil());
                if (_itemQuery.DurabilityOf(actor, can) < cost)
                {
                    SimLog.Debug($"0x141 拒绝:{actor} 水壶水量不足({cost})");
                    return;
                }
                var wear = new DurabilityWearPayload(can, cost);
                uint wh = _arena.Alloc(wear);
                _bus.Publish(SimEvent.Directed(EventIds.DurabilityWearRequest, actor, actor, Fp32.Zero, wh));
            }
            plot.Moisture = Fp32.Clamp(plot.Moisture + payload.Amount, Fp32.Zero, Fp32.One);
            plot.WateredToday = true;
        }

        /// <summary>0x144 FertilizeRequest:按选中的肥料物品映射肥料表 → 一地块一槽 → 0x14C。</summary>
        public void OnFertilizeRequest(in SimEvent ev)
        {
            EntityId actor = ev.Target;
            if (!_entityQuery.IsAlive(actor)) return;
            var payload = _arena.GetRef<FertilizePayload>(ev.Payload);
            if (!_plots.TryGetValue(payload.PlotId, out PlotState? plot))
            {
                SimLog.Debug($"0x144 拒绝:地块 {payload.PlotId} 不存在");
                return;
            }
            if (!InReach(actor, plot.Cell))
            {
                SimLog.Debug($"0x144 拒绝:{actor} 距离地块 {payload.PlotId} 过远");
                return;
            }
            ushort itemRef = payload.ItemRef != 0
                ? payload.ItemRef
                : _itemQuery.FindItemWithTag(actor, ItemTags.Fertilizer);
            if (itemRef == 0 || !_content.TryGetItem(itemRef, out ItemDto item)
                || (item.Tags & ItemTags.Fertilizer) == 0)
            {
                SimLog.Debug($"0x144 拒绝:{actor} 未携带肥料");
                return;
            }
            ushort fertId = _content.FertilizerOfItem(itemRef);
            if (fertId == 0 || !_content.TryGetFertilizer(fertId, out FertilizerDto fert))
            {
                SimLog.Debug($"0x144 拒绝:物品 {itemRef} 未映射肥料表");
                return;
            }
            if (plot.FertilizerId == fertId)
            {
                SimLog.Debug($"0x144 拒绝:地块 {payload.PlotId} 已有同名肥料");
                return;
            }
            if (plot.FertilizerId != 0 && plot.CropId != 0 && !fert.ApplyAfterPlant)
            {
                SimLog.Debug($"0x144 拒绝:种植后不能替换肥料 {fertId}");
                return;
            }
            if (plot.CropId != 0 && !fert.ApplyAfterPlant)
            {
                SimLog.Debug($"0x144 拒绝:肥料 {fertId} 只能播种前施");
                return;
            }
            if (!_itemQuery.ConsumeOne(actor, itemRef, DomainItem.TransferReasons.Consume))
            {
                SimLog.Debug($"0x144 拒绝:{actor} 肥料被消耗失败");
                return;
            }
            plot.FertilizerId = fertId;
            plot.FertilizerDaysLeft = fert.DurationDays;
            plot.Fertility = Fp32.Clamp(plot.Fertility + fert.FertilityAdd,
                Fp32.FromRatio(1, 2), Fp32.FromRatio(3, 2));
            var info = new FertilizedPayload(payload.PlotId, plot.Fertility, fertId, plot.FertilizerDaysLeft);
            uint h = _arena.Alloc(info);
            _bus.Publish(SimEvent.Broadcast(EventIds.Fertilized, actor, actor, plot.Fertility, h));
        }

        /// <summary>0x145 PesticideRequest(M4):消耗农药 → 虫害清零 → 0x14D。</summary>
        public void OnPesticideRequest(in SimEvent ev)
        {
            EntityId actor = ev.Target;
            if (!_entityQuery.IsAlive(actor)) return;
            var payload = _arena.GetRef<PesticidePayload>(ev.Payload);
            if (!_plots.TryGetValue(payload.PlotId, out PlotState? plot))
            {
                SimLog.Debug($"0x145 拒绝:地块 {payload.PlotId} 不存在");
                return;
            }
            if (!InReach(actor, plot.Cell))
            {
                SimLog.Debug($"0x145 拒绝:{actor} 距离地块 {payload.PlotId} 过远");
                return;
            }
            ushort pesticide = _itemQuery.FindItemWithTag(actor, ItemTags.Pesticide);
            if (pesticide == 0 || !_itemQuery.ConsumeOne(actor, pesticide, DomainItem.TransferReasons.Consume))
            {
                SimLog.Debug($"0x145 拒绝:{actor} 未携带农药");
                return;
            }
            plot.Pest = Fp32.Zero;
            plot.PestImmuneDays = 3;
            var info = new PesticideAppliedPayload(payload.PlotId, plot.Pest);
            uint h = _arena.Alloc(info);
            _bus.Publish(SimEvent.Broadcast(EventIds.PesticideApplied, actor, actor, plot.Pest, h));
        }

        /// <summary>
        /// 0x143 CropCrossRequest:两块成熟同作物地块杂交 → GeneticsEngine.Cross →
        /// 品种库更新(之后播种继承)+ 0x14B。杂交不消耗地块,只改良品种。
        /// </summary>
        public void OnCropCrossRequest(in SimEvent ev)
        {
            EntityId actor = ev.Target;
            if (!_entityQuery.IsAlive(actor)) return;

            var payload = _arena.GetRef<CropCrossPayload>(ev.Payload);
            if (payload.PlotA == payload.PlotB
                || !_plots.TryGetValue(payload.PlotA, out PlotState? a)
                || !_plots.TryGetValue(payload.PlotB, out PlotState? b))
            {
                SimLog.Debug("0x143 拒绝:地块不存在或相同");
                return;
            }
            if (a.CropId == 0 || a.CropId != b.CropId)
            {
                SimLog.Debug("0x143 拒绝:杂交地块作物不同");
                return;
            }
            if (!a.Mature || !b.Mature)
            {
                SimLog.Debug("0x143 拒绝:杂交需双方成熟");
                return;
            }
            if ((a.Owner.IsValid && a.Owner != actor) || (b.Owner.IsValid && b.Owner != actor))
            {
                SimLog.Debug("0x143 拒绝:杂交地块不属于发起者");
                return;
            }
            if (!InReach(actor, a.Cell) || !InReach(actor, b.Cell))
            {
                SimLog.Debug("0x143 拒绝:杂交地块超出操作距离");
                return;
            }
            if (!_content.TryGetCrop(a.CropId, out CropDto crop)
                || !_content.TryGetGene(crop.GeneTableId, out GeneDto geneTable))
            {
                SimLog.Debug("0x143 拒绝:作物/基因表缺失");
                return;
            }

            RngStream crossRng = _crossRng; // 结构体局部拷贝推进后写回
            byte[] child = GeneticsEngine.Cross(a.Genome, b.Genome, ref crossRng, default,
                in geneTable, in geneTable);
            _crossRng = crossRng;
            if (!GeneticsEngine.Validate(child, geneTable))
            {
                SimLog.Warn("0x143 杂交结果基因组非法,拒绝写入品种库");
                return;
            }
            _cultivars[a.CropId] = child;

            CropTraits traits = EvaluateTraits(child, crop);
            var result = new CropCrossedPayload(a.CropId, payload.PlotA, payload.PlotB,
                traits.Growth, traits.Yield, traits.PestResist, traits.Hardiness);
            uint h = _arena.Alloc(result);
            _bus.Publish(SimEvent.Broadcast(EventIds.CropCrossed, actor, actor, traits.Yield, h));
        }

        // ==================== tick 逻辑(顺位 6,02 §2.8) ====================

        /// <summary>每 K=10 tick 按 plotId 升序批量结算生长/湿度/虫害。</summary>
        public void Tick()
        {
            if (_plots.Count == 0) return;
            if (_tick % SimClock.TicksPerDay == 0) DaySettlement();

            if (_tick % GrowthInterval != 0) return;

            int[] plotIds = new int[_plots.Count];
            _plots.Keys.CopyTo(plotIds, 0);
            Array.Sort(plotIds); // plotId 升序(确定性)

            for (int i = 0; i < plotIds.Length; i++)
                TickPlot(plotIds[i]);
        }

        /// <summary>单地块结算:原 Tick 的 for 循环体(成熟跳过 → 湿度 → 虫害 → 生长)。</summary>
        private void TickPlot(int plotId)
        {
            PlotState plot = _plots[plotId];
            if (plot.Dead) return;

            // 1. 湿度:蒸发 → 降雨/风暴加成(M1 天气);M4 耕地的水分蒸发减半。
            UpdateMoisture(plot);
            if (plot.Mature || plot.RegrowDaysLeft > 0) return;

            if (!_content.TryGetCrop(plot.CropId, out CropDto crop))
            {
                // 数据缺失:停止生长但不删除地块(存档可诊断)
                return;
            }
            if (!_content.TryGetGene(crop.GeneTableId, out GeneDto geneTable))
            {
                return;
            }
            CropTraits traits = EvaluateTraits(plot.Genome, crop);

            // 2. 生长:基因生长速率 × 日浇水旗标 × 气候适应 × 肥力 × (1-虫害) × dt
            UpdateGrowth(plotId, plot, crop, traits);
        }

        /// <summary>湿度推进:原 Tick 循环体内的第 1 段。</summary>
        private void UpdateMoisture(PlotState plot)
        {
            Fp32 input = Fp32.One;
            if (plot.CropId != 0 && _content.TryGetCrop(plot.CropId, out CropDto crop))
            {
                Fp32 suitability = CropGrowth.Suitability(crop, Calendar.DayOfYear(_tick));
                input = CropGrowth.InputMultiplier(crop, suitability);
            }
            Fp32 evaporation = plot.IsFarmland
                ? EvaporationPerTick * Fp32.FromRatio(1, 2)
                : EvaporationPerTick;
            if (plot.FertilizerId != 0 && _content.TryGetFertilizer(plot.FertilizerId, out FertilizerDto fert))
                evaporation *= Fp32.One - fert.RetainPct;
            plot.Moisture = Fp32.Max(
                plot.Moisture - evaporation * input * Fp32.FromInt(GrowthInterval), Fp32.Zero);
            byte weather = _worldQuery.Weather.Weather;
            if (weather == WeatherKind.Rain || weather == WeatherKind.Storm)
            {
                plot.Moisture = Fp32.Clamp(plot.Moisture + RainMoistureBonus, Fp32.Zero, Fp32.One);
                plot.WateredToday = true;
            }
            // 水域附近自动保湿:作物无需浇水。
            if (_worldQuery.NearWater(plot.Cell, WaterReach))
            {
                plot.Moisture = Fp32.One;
                plot.WateredToday = true;
            }
        }

        /// <summary>生长推进:原 Tick 循环体内的第 3 段。</summary>
        private void UpdateGrowth(int plotId, PlotState plot, in CropDto crop, in CropTraits traits)
        {
            if (crop.NeedsWatering && !plot.WateredToday) return; // 日浇水旗标
            Fp32 envFactor = ClimateAdaptFactor(plot.Cell, crop, traits);
            Fp32 ownerGrowth = plot.Owner.IsValid && _entityQuery.IsAlive(plot.Owner)
                ? _entityQuery.GetStat(plot.Owner, SimCore.Components.StatKey.CropGrowth)
                : Fp32.Zero;
            Fp32 fertSpeed = PlotFertilizerSpeed(plot);
            Fp32 growthFactor = Fp32.Clamp(
                Fp32.One + traits.Growth + ownerGrowth + fertSpeed,
                Fp32.FromRatio(1, 5), Fp32.FromInt(4));
            growthFactor = Fp32.Min(growthFactor, CropGrowth.MaxGrowthFactor(crop));
            if (crop.IsPaddy && _worldQuery.NearWater(plot.Cell, WaterReach))
                growthFactor *= Fp32.FromRatio(5, 4);
            int stageTicks = CropGrowth.StageTicks(crop, plot.Stage);
            Fp32 baseRate = Fp32.FromRatio(1, stageTicks) * Fp32.FromInt(GrowthInterval);
            Fp32 progress = baseRate * growthFactor * envFactor * plot.Fertility
                            * (Fp32.One - plot.Pest * Fp32.FromRatio(3, 4));
            plot.StageProgress = Fp32.Clamp(plot.StageProgress + progress, Fp32.Zero, Fp32.One);

            if (plot.StageProgress.Raw >= Fp32.OneRaw)
            {
                plot.Stage++;
                plot.StageProgress = Fp32.Zero;
                if (plot.Stage >= crop.Stages.Length)
                {
                    plot.Mature = true;
                    plot.Stage = (byte)crop.Stages.Length;
                    plot.StageProgress = Fp32.One;
                }
                var grown = new CropGrowthPayload(plotId, plot.Stage, plot.CropId);
                uint gh = _arena.Alloc(grown);
                _bus.Publish(SimEvent.Broadcast(EventIds.CropGrown, default, default,
                    Fp32.FromInt(plot.Stage), gh));
            }
        }

        /// <summary>气候适应因子:基因耐候扩展温度区间;区间外生长减半。</summary>
        private Fp32 ClimateAdaptFactor(Cell cell, in CropDto crop, in CropTraits traits)
        {
            DomainWorld.ClimateSample climate = _worldQuery.SampleClimate(cell);
            int season = Calendar.SeasonOfTick(_tick);
            Fp32 temp = Calendar.TemperatureBaseline(season, climate.Encoded);
            Fp32 hum = Calendar.HumidityBaseline(season, climate.Encoded);
            Fp32 widen = Fp32.Max(traits.Hardiness, Fp32.Zero);
            Fp32 tempMin = crop.Env.TempMin - widen;
            Fp32 tempMax = crop.Env.TempMax + widen;
            Fp32 humMin = Fp32.Max(crop.Env.HumMin - widen * Fp32.FromRatio(1, 100), Fp32.Zero);
            bool inRange = temp.Raw >= tempMin.Raw && temp.Raw <= tempMax.Raw
                           && hum.Raw >= humMin.Raw && hum.Raw <= crop.Env.HumMax.Raw;
            return inRange ? Fp32.One : BadClimateFactor;
        }

        /// <summary>基因组表现型 → 作物性状(4 个位点;缺失/非法 = 中性)。</summary>
        private CropTraits EvaluateTraits(ReadOnlySpan<byte> genome, in CropDto crop)
        {
            if (genome.Length == 0 || !_content.TryGetGene(crop.GeneTableId, out GeneDto table)
                || !GeneticsEngine.Validate(genome, table))
                return default;

            Span<StatModifier> mods = stackalloc StatModifier[64];
            int n = GeneticsEngine.Phenotype(genome, table, mods);
            CropTraits traits = new CropTraits(Fp32.One, Fp32.One, Fp32.Zero, Fp32.Zero);
            for (int i = 0; i < n; i++)
            {
                StatModifier m = mods[i];
                switch ((SimCore.Components.StatKey)m.StatKey)
                {
                    case SimCore.Components.StatKey.CropGrowth:
                        traits.Growth = Apply(traits.Growth, m);
                        break;
                    case SimCore.Components.StatKey.CropYield:
                        traits.Yield = Apply(traits.Yield, m);
                        break;
                    case SimCore.Components.StatKey.CropPestResist:
                        traits.PestResist = Apply(traits.PestResist, m);
                        break;
                    case SimCore.Components.StatKey.CropHardiness:
                        traits.Hardiness = Apply(traits.Hardiness, m);
                        break;
                }
            }
            // 转成"修正增量"口径(1 = 中性)供下游使用
            traits.Growth -= Fp32.One;
            traits.Yield -= Fp32.One;
            traits.Growth = Fp32.Clamp(traits.Growth, Fp32.FromRatio(-3, 4), Fp32.FromInt(2));
            traits.Yield = Fp32.Clamp(traits.Yield, Fp32.FromRatio(-3, 4), Fp32.FromInt(2));
            traits.PestResist = Fp32.Clamp(traits.PestResist, Fp32.Zero, Fp32.FromRatio(9, 10));
            traits.Hardiness = Fp32.Clamp(traits.Hardiness, Fp32.FromInt(-5), Fp32.FromInt(10));
            return traits;
        }

        private static Fp32 Apply(Fp32 value, in StatModifier m)
        {
            return m.Mode == StatMode.Mult ? value * m.Value : value + m.Value;
        }

        /// <summary>初始基因型:每位点一枚随机等位基因 + 一枚"正常"(索引 1),制造可选择的变异。</summary>
        private byte[] GenerateInitialGenome(in GeneDto table)
        {
            byte[] genome = new byte[table.Loci.Length * 4];
            for (int i = 0; i < table.Loci.Length; i++)
            {
                int off = i * 4;
                int alleles = Math.Max(1, table.Loci[i].Alleles.Length);
                genome[off] = (byte)i;
                genome[off + 2] = (byte)i;
                genome[off + 1] = alleles <= 1 ? (byte)0 : (byte)_plantRng.NextInt(0, alleles);
                genome[off + 3] = (byte)Math.Min(1, alleles - 1);
            }
            return genome;
        }

        /// <summary>近水判定半径(格):水域附近自动保湿,无需浇水。</summary>
        public const int WaterReach = 3;

        /// <summary>农业操作距离(格;与建造 3 格一致)。</summary>
        private bool InReach(EntityId actor, Cell cell)
        {
            Cell pos = _entityQuery.Position(actor);
            return Math.Max(Math.Abs(pos.X - cell.X), Math.Abs(pos.Y - cell.Y)) <= DomainWorld.WorldCore.BuildReach;
        }

    }
}
