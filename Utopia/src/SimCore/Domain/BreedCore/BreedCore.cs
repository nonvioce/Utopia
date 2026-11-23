using System;
using System.Collections.Generic;
using System.Diagnostics;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using DomainEntity = SimCore.Domain.EntityCore;
using DomainItem = SimCore.Domain.ItemCore;
using System.Text.Json.Nodes;
using SimCore.Save;

namespace SimCore.Domain.BreedCore
{
    /// <summary>蛋只读视图(M2:表现层蛋标记)。</summary>
    public readonly struct EggView
    {
        /// <summary>蛋实体 ID。</summary>
        public readonly EntityId Egg;
        /// <summary>子代种族。</summary>
        public readonly ushort RaceRef;
        /// <summary>所在格。</summary>
        public readonly Cell Cell;
        /// <summary>孵化到期 tick。</summary>
        public readonly ulong HatchDueTick;
        /// <summary>主人。</summary>
        public readonly EntityId Owner;

        public EggView(EntityId egg, ushort raceRef, Cell cell, ulong hatchDueTick, EntityId owner)
        {
            Egg = egg;
            RaceRef = raceRef;
            Cell = cell;
            HatchDueTick = hatchDueTick;
            Owner = owner;
        }
    }

    /// <summary>繁殖查询接口(04 §4.7):基因组/驯服度/蛋只读视图。</summary>
    public interface IBreedQuery
    {
        /// <summary>基因组(无 = 空)。</summary>
        ReadOnlySpan<byte> GetGenome(EntityId id);

        /// <summary>驯服度(无 = 0)。</summary>
        Fp32 GetTameness(EntityId id);

        /// <summary>是否可繁殖(冷却就绪 + 饱食,04 §4.7 校验)。</summary>
        bool IsBreedReady(EntityId id);

        /// <summary>未孵化蛋数量。</summary>
        int EggCount { get; }

        /// <summary>按蛋 ID 升序取第 index 枚蛋。</summary>
        EggView EggAt(int index);
    }

    /// <summary>
    /// BreedCore(04 §4.7):孟德尔繁殖、卵生孵化、驯服度与逃跑判定。
    ///
    /// <para><b>顺位 7</b>(Farm 之后):孵化到期扫描(TimerSystem,蛋 ID 升序);驯服度每 K tick
    /// 衰减,喂食(订阅 0x130)回升;低于阈值按 Fork(escapeSalt) 判定 → 0x15B。</para>
    ///
    /// <para><b>繁殖</b>:GeneticsEngine.Cross(A,B,材料,Fork(breedSalt)) + MutationTable 遗传;
    /// 胎生直接 0x158,卵生生成蛋实体并发 0x159(第一版:蛋 = 非角色实体,CompDespawnRule 兜底)。</para>
    ///
    /// <para><b>第一版常量</b>:繁殖冷却 1 游戏日、驯服度衰减每游戏日 0.05、逃逸阈值 0.2、
    /// 抓捕基础成功率 0.25 + 低血加成(每 1% 血量 +0.005)+ 道具 tier×0.1。</para>
    /// </summary>
    public sealed class BreedCore : IBreedQuery, ISaveSource
    {
        // ==================== 第一版常量(后置内容表) ====================

        /// <summary>驯服度结算周期(tick)。</summary>
        public const int TameInterval = 3600;

        /// <summary>驯服度每周期衰减。</summary>
        public static readonly Fp32 TamenessDecay = Fp32.FromRatio(5, 100);

        /// <summary>逃逸阈值(低于触发判定)。</summary>
        public static readonly Fp32 EscapeThreshold = Fp32.FromRatio(1, 5);

        /// <summary>抓捕基础成功率。</summary>
        public static readonly Fp32 CaptureBaseChance = Fp32.FromRatio(1, 4);

        /// <summary>每 1% 失血加成。</summary>
        public static readonly Fp32 CaptureHpBonusPerPct = Fp32.FromRatio(1, 200);

        /// <summary>道具每 tier 加成。</summary>
        public static readonly Fp32 CaptureTierBonus = Fp32.FromRatio(1, 10);

        /// <summary>繁殖冷却(tick)。</summary>
        public const int BreedCooldownTicks = SimClock.TicksPerDay;

        /// <summary>孵化时长(tick,第一版)。</summary>
        public const int HatchTicks = SimClock.TicksPerDay / 2;

        // ==================== 依赖 ====================

        private readonly IWorld _world;
        private readonly IEventBus _bus;
        private readonly TickArena _arena;
        private readonly IContent _content;
        private readonly DomainEntity.IEntityQuery _entityQuery;
        private readonly DomainItem.IItemQuery _itemQuery;
        private readonly ArchetypeId _eggArchetype;

        /// <summary>蛋实体:蛋 → (种族/基因组/孵化到期/主人/位置)。</summary>
        private readonly Dictionary<EntityId, EggRecord> _eggs = new Dictionary<EntityId, EggRecord>();

        /// <summary>繁殖对与冷却登记(TimerSystem 语义;第一版:冷却经 CompTimers)。</summary>
        private readonly Dictionary<EntityId, ulong> _breedCooldownUntil = new Dictionary<EntityId, ulong>();

        /// <summary>待挂接基因组:correlationRef → 基因组(0x158 → 0x10A 同 tick 挂接,tick 边界清空)。</summary>
        private readonly Dictionary<uint, byte[]> _pendingGenomes = new Dictionary<uint, byte[]>();

        /// <summary>待落地遗传变异:correlationRef → Cross 时判定出的变异(同 tick 瞬态,不入存档)。</summary>
        private readonly Dictionary<uint, ushort[]> _pendingMutations = new Dictionary<uint, ushort[]>();

        /// <summary>
        /// 已判定但尚未发出的遗传授予(目标, 变异)。0x10A EntitySpawned 级联已到递归深度上限,
        /// 在订阅者内再发 0x106 会被总线丢弃(ADR-0013);故推迟到本 tick 深度 0 的 Tick 末尾统一发出。
        /// </summary>
        private readonly List<(EntityId Target, ushort Mutation)> _deferredGrants =
            new List<(EntityId Target, ushort Mutation)>();

        private RngStream _breedRng;
        private RngStream _escapeRng;

        /// <summary>遗传判定流(worldSeed.Fork(RngSalts.Heredity)):Cross 时掷骰,随存档保存。</summary>
        private RngStream _heredityRng;

        /// <summary>关联 ID 计数器(0x158 → 0x10A 回带)。</summary>
        private uint _nextCorrelation = 1;

        private ulong _tick;

        private sealed class EggRecord
        {
            public ushort RaceRef;
            public byte[] Genome = Array.Empty<byte>();
            /// <summary>Cross 时判定出的遗传变异(孵化时经 0x106 落地;存档携带,读档不重掷)。</summary>
            public ushort[] Mutations = Array.Empty<ushort>();
            public ulong HatchDueTick;
            public EntityId Owner;
            public EntityId ParentA;
            public EntityId ParentB;
            public Cell Cell = default;
        }

        public BreedCore(IWorld world, IEventBus bus, TickArena arena, IContent content,
            DomainEntity.IEntityQuery entityQuery, DomainItem.IItemQuery itemQuery, ulong worldSeed,
            ArchetypeId eggArchetype)
        {
            _world = world;
            _bus = bus;
            _arena = arena;
            _content = content;
            _entityQuery = entityQuery;
            _itemQuery = itemQuery;
            _eggArchetype = eggArchetype;
            _breedRng = RngStream.Create(worldSeed).Fork(RngSalts.Breed);
            _escapeRng = RngStream.Create(worldSeed).Fork(RngSalts.Escape);
            _heredityRng = RngStream.Create(worldSeed).Fork(RngSalts.Heredity);
        }

        /// <summary>每 tick 起始由 SimEngine 调用(时钟口径);清空跨 tick 未消费的挂接基因组。</summary>
        public void BeginTick(ulong tick)
        {
            _tick = tick;
            _pendingGenomes.Clear();
            _pendingMutations.Clear();
        }

        // ==================== 请求处理(装配期注册) ====================

        /// <summary>
        /// 0x150 BreedRequest:双亲存活/同主人/冷却就绪 → GeneticsEngine.Cross →
        /// 胎生 0x158 / 卵生 0x159;人形双亲发 0x180(act=breed_humanoid,道德值)。
        /// </summary>
        public void OnBreedRequest(in SimEvent ev)
        {
            EntityId actor = ev.Target;
            var payload = _arena.GetRef<BreedPayload>(ev.Payload);
            EntityId a = payload.ParentA, b = payload.ParentB;

            // 校验段(原 OnBreedRequest 前半):存活/冷却/驯服归属/繁殖节气。
            if (!CanBreed(actor, a, b, out ushort raceRef)) return;

            // 选配段(原 OnBreedRequest 中段):基因组交叉。
            if (!TryCrossGenome(a, b, out byte[] child)) return;

            // 遗传段(B5-h):Cross 时定下继承结果(蛋与胎生共用;读档不重掷)。
            ushort[] inherited = RollInheritedMutations(a, b);

            // 生成后代段(原 OnBreedRequest 后半):冷却登记/出生位/蛋或胎生/道德上报。
            PublishOffspring(actor, a, b, raceRef, child, inherited);
        }

        /// <summary>校验段:原 OnBreedRequest 前半的校验链(任一失败 = 拒绝并记日志)。</summary>
        private bool CanBreed(EntityId actor, EntityId a, EntityId b, out ushort raceRef)
        {
            raceRef = 0;
            if (!_entityQuery.IsAlive(a) || !_entityQuery.IsAlive(b) || !_entityQuery.IsAlive(actor))
            {
                SimLog.Debug($"0x150 拒绝:亲本或主人无效");
                return false;
            }
            if (!IsBreedReady(a) || !IsBreedReady(b))
            {
                SimLog.Debug($"0x150 拒绝:冷却未就绪");
                return false;
            }

            // M1 养殖闭环:亲本须同主人;一方已驯服而另一方未驯服 = 拒绝
            bool tamedA = _world.Has<CompTaming>(a);
            bool tamedB = _world.Has<CompTaming>(b);
            if (tamedA != tamedB)
            {
                SimLog.Debug("0x150 拒绝:亲本驯服状态不一致");
                return false;
            }
            if (tamedA)
            {
                EntityId tamerA = _world.Get<CompTaming>(a).Tamer;
                EntityId tamerB = _world.Get<CompTaming>(b).Tamer;
                if (!tamerA.IsValid || tamerA != tamerB || tamerA != actor)
                {
                    SimLog.Debug("0x150 拒绝:亲本不属于同一主人");
                    return false;
                }
            }
            raceRef = _entityQuery.RaceOf(a);
            if (raceRef == 0 || raceRef != _entityQuery.RaceOf(b))
            {
                // 跨种族允许(内容设计 8.2)但结果随机不可控——母系 = A 的种族表
            }
            if (_content.TryGetLivestock(raceRef, out LivestockDto livestock))
            {
                byte term = Calendar.TermOfDay(Calendar.DayOfYear(_tick));
                if (!LivestockCalendar.IsBreedingTerm(livestock, term))
                {
                    SimLog.Debug($"0x150 拒绝:种族 {raceRef} 当前节气 {term} 不在繁殖窗口");
                    return false;
                }
            }
            return true;
        }

        /// <summary>选配段:原 OnBreedRequest 中段的基因组交叉(失败 = 无母系基因表)。</summary>
        private bool TryCrossGenome(EntityId a, EntityId b, out byte[] child)
        {
            // 基因组:母系表 + 父系表(同种族 = 同表);种族基因表句柄 = 种族句柄(第一版契约:genes 表 ID 与 races 对齐由数据保证,此处按种族句柄查)
            ushort raceA = _entityQuery.RaceOf(a);
            ushort raceB = _entityQuery.RaceOf(b);
            if (!_content.TryGetGene(raceA, out GeneDto motherTable))
            {
                SimLog.Debug($"0x150 拒绝:种族 {raceA} 无基因表");
                child = Array.Empty<byte>();
                return false;
            }
            ReadOnlySpan<byte> genomeA = GetGenome(a);
            ReadOnlySpan<byte> genomeB = GetGenome(b);
            byte[] defaultGenome = DefaultGenome(motherTable);
            if (genomeA.Length == 0) genomeA = defaultGenome;
            if (genomeB.Length == 0) genomeB = defaultGenome;
            GeneDto fatherTable = motherTable;
            if (raceB != 0) _content.TryGetGene(raceB, out fatherTable);

            RngStream breedRng = _breedRng; // 结构体局部拷贝推进后写回(readonly 字段不能 ref)
            child = GeneticsEngine.Cross(genomeA, genomeB, ref breedRng, default, in motherTable, in fatherTable);
            _breedRng = breedRng;
            return true;
        }

        /// <summary>
        /// 遗传判定(B5-h):双亲已持有变异去重后,逐条按自身 heredity_prob 独立掷骰
        /// (Fork(Heredity) 流);无亲代变异 = 不掷骰(无变异繁殖行为不变)。
        /// 结果在 Cross 时定下,随后随蛋记录/存档往返;孵化落成时经 0x106 走既有 ApplyMutation。
        /// </summary>
        private ushort[] RollInheritedMutations(EntityId a, EntityId b)
        {
            ushort[] fromA = _entityQuery.MutationsOf(a);
            ushort[] fromB = _entityQuery.MutationsOf(b);
            if (fromA.Length == 0 && fromB.Length == 0) return Array.Empty<ushort>();

            var parents = new ushort[fromA.Length + fromB.Length];
            fromA.CopyTo(parents, 0);
            fromB.CopyTo(parents, fromA.Length);

            var ctx = new MutationContext(0, 0, 0, parents, 0, null);
            Span<ushort> rolled = stackalloc ushort[MutationTable.MaxHeredityResults];
            RngStream rng = _heredityRng; // 结构体局部拷贝推进后写回
            int count = MutationTable.RollHeredityAll(ref rng, in ctx, _content, rolled);
            _heredityRng = rng;
            if (count == 0) return Array.Empty<ushort>();
            var result = new ushort[count];
            rolled.Slice(0, count).CopyTo(result);
            return result;
        }

        /// <summary>生成后代段:原 OnBreedRequest 后半(冷却 → 出生位置 → 蛋/胎生 → 人形道德上报)。</summary>
        private void PublishOffspring(EntityId actor, EntityId a, EntityId b, ushort raceRef, byte[] child,
            ushort[] inherited)
        {
            // 冷却登记
            _breedCooldownUntil[a] = _tick + BreedCooldownTicks;
            _breedCooldownUntil[b] = _tick + BreedCooldownTicks;

            // 出生位置:亲本 A 旁(确定性:东侧优先)
            Cell birthCell = _world.Has<CompPosition>(a)
                ? new Cell(_world.Get<CompPosition>(a).Cell.X + 1, _world.Get<CompPosition>(a).Cell.Y)
                : default;

            // 卵生:生成蛋实体并登记孵化;胎生:直接 0x158 落成子代
            bool eggLaying = _content.TryGetRace(raceRef, out RaceDto race) && race.EggLaying;
            if (eggLaying)
            {
                LayEgg(raceRef, a, b, actor, birthCell, child, mutations: inherited);
            }
            else
            {
                // 基因组/遗传变异挂接(correlation → 0x10A 回带时附加 CompGenome / 发 0x106)
                uint correlation = _nextCorrelation++;
                _pendingGenomes[correlation] = child;
                if (inherited.Length > 0) _pendingMutations[correlation] = inherited;

                var offspring = new OffspringPayload(raceRef, a, b, actor, birthCell, correlation);
                uint oh = _arena.Alloc(offspring);
                _bus.Publish(SimEvent.Broadcast(EventIds.OffspringBorn, default, actor, Fp32.Zero, oh));
            }

            // 人形繁殖道德上报(act 类型常量见 Infra.ActTypes)
            if (IsHumanoid(raceRef))
            {
                var act = new ActReportPayload(ActTypes.BreedHumanoid, a, 0);
                uint ah = _arena.Alloc(act);
                _bus.Publish(SimEvent.Directed(EventIds.ActReportRequest, actor, actor, Fp32.Zero, ah));
            }
        }

        /// <summary>
        /// 0x151 TameAttemptRequest:目标可抓捕(非主角)、道具消耗(0x160)→ 成功率
        /// = 基础 + 低血加成 + 道具 tier(第一版常量)→ Fork(tameSalt) 抽取 → 0x15A。
        /// </summary>
        public void OnTameAttemptRequest(in SimEvent ev)
        {
            EntityId actor = ev.Target;
            if (!_entityQuery.IsAlive(actor)) return;

            var payload = _arena.GetRef<TamePayload>(ev.Payload);
            EntityId target = payload.Target;
            if (!_entityQuery.IsAlive(target))
            {
                SimLog.Debug($"0x151 拒绝:目标 {target} 不存在");
                return;
            }
            if (!_content.TryGetItem(payload.ToolRef, out ItemDto tool) || (tool.Tags & ItemTags.Capture) == 0)
            {
                SimLog.Debug($"0x151 拒绝:物品 {payload.ToolRef} 非抓捕道具");
                return;
            }
            if (!_itemQuery.HasItem(actor, payload.ToolRef))
            {
                SimLog.Debug($"0x151 拒绝:{actor} 无抓捕道具");
                return;
            }

            // 已有主人且不是自己:拒绝抢夺(不能用一个道具直接覆盖别人的宠物)。
            if (_world.Has<CompTaming>(target))
            {
                EntityId owner = _world.Get<CompTaming>(target).Tamer;
                if (owner.IsValid && owner != actor)
                {
                    SimLog.Debug($"0x151 拒绝:目标 {target} 已被 {owner} 驯服");
                    return;
                }
            }

            // 成功率:基础 + 低血加成(每 1% 失血 +0.5%)+ 道具 tier×10%
            Fp32 hpPct = _entityQuery.HpPct(target);
            Fp32 lost = Fp32.One - hpPct;
            Fp32 chance = CaptureBaseChance + lost * Fp32.FromInt(100) * CaptureHpBonusPerPct
                          + Fp32.FromInt(tool.ToolTier) * CaptureTierBonus;
            chance = Fp32.Clamp(chance, Fp32.Zero, Fp32.One);

            _itemQuery.ConsumeOne(actor, payload.ToolRef, DomainItem.TransferReasons.Consume);

            ref RngStream tameRng = ref _entityQuery.RngOf(actor, RngSalts.Tame);
            if (!tameRng.NextChance(chance.Raw, Fp32.OneRaw))
            {
                SimLog.Debug($"0x151 抓捕失败:{target}(成功率 {chance})");
                return;
            }

            // 驯服落地:CompTaming 组件 + 归属;野生超时回收规则移除(宠物持久化,T-02)
            if (!_world.Has<CompTaming>(target))
                _world.Add(target, new CompTaming { Tameness = Fp32.FromRatio(1, 2), Tamer = actor, EscapeCooldown = 0 });
            else
                _world.Get<CompTaming>(target) = new CompTaming { Tameness = Fp32.FromRatio(1, 2), Tamer = actor, EscapeCooldown = 0 };
            if (_world.Has<CompDespawnRule>(target)) _world.Remove<CompDespawnRule>(target);

            var tamed = new TamedPayload(actor, target, Fp32.FromRatio(1, 2));
            uint h = _arena.Alloc(tamed);
            _bus.Publish(SimEvent.Broadcast(EventIds.Tamed, target, actor, Fp32.FromRatio(1, 2), h));
        }

        /// <summary>0x152 HatchRequest:蛋有效且到期 → 0x158 落成子代(04 §4.7)。</summary>
        public void OnHatchRequest(in SimEvent ev)
        {
            EntityId egg = ev.Target;
            if (!_eggs.TryGetValue(egg, out EggRecord? record))
            {
                SimLog.Debug($"0x152 拒绝:蛋 {egg} 不存在");
                return;
            }
            if (record.HatchDueTick > _tick)
            {
                SimLog.Debug($"0x152 拒绝:蛋 {egg} 未到孵化期");
                return;
            }
            HatchEgg(egg, record);
        }

        /// <summary>调试/测试/内容铺量:在指定格产一枚立即到期的蛋(M4 孵化器验收)。</summary>
        public EntityId DebugLayEgg(ushort raceRef, Cell cell, EntityId owner, byte[]? genome = null)
        {
            if (raceRef == 0) return default;
            return LayEgg(raceRef, default, default, owner, cell, genome ?? Array.Empty<byte>(), _tick);
        }

        /// <summary>产蛋:生成蛋实体(CompPosition+CompEgg)+ 登记记录 + 0x159。</summary>
        private EntityId LayEgg(ushort raceRef, EntityId parentA, EntityId parentB, EntityId owner,
            Cell cell, byte[] genome, ulong? dueTick = null, ushort[]? mutations = null)
        {
            EntityId egg = _world.Spawn(_eggArchetype);
            _world.Get<CompPosition>(egg) = new CompPosition { Cell = cell, Facing = 0 };
            ulong due = dueTick ?? (_tick + HatchTicks);
            _world.Get<CompEgg>(egg) = new CompEgg { RaceRef = raceRef, HatchDueTick = due, Owner = owner };

            _eggs[egg] = new EggRecord
            {
                RaceRef = raceRef,
                Genome = genome,
                Mutations = mutations ?? Array.Empty<ushort>(),
                HatchDueTick = due,
                Owner = owner,
                ParentA = parentA,
                ParentB = parentB,
                Cell = cell,
            };

            var payload = new EggPayload(egg, due, raceRef, cell, owner);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Broadcast(EventIds.EggLaid, egg, owner, Fp32.FromInt(raceRef), h));
            return egg;
        }

        /// <summary>孵化:移除蛋记录/蛋实体 → 基因组挂接 → 0x158(EntityCore 落成子代)。</summary>
        private void HatchEgg(EntityId egg, EggRecord record)
        {
            _eggs.Remove(egg);
            if (_world.Exists(egg)) _world.Despawn(egg);

            uint correlation = _nextCorrelation++;
            _pendingGenomes[correlation] = record.Genome;
            if (record.Mutations.Length > 0) _pendingMutations[correlation] = record.Mutations;
            var offspring = new OffspringPayload(record.RaceRef, record.ParentA, record.ParentB,
                record.Owner, record.Cell, correlation);
            uint oh = _arena.Alloc(offspring);
            _bus.Publish(SimEvent.Broadcast(EventIds.OffspringBorn, default, record.Owner, Fp32.Zero, oh));
        }

        // ==================== tick 逻辑(顺位 7,02 §2.8) ====================

        /// <summary>孵化到期扫描(蛋记录升序)+ 驯服度衰减/逃逸判定。</summary>
        public void Tick()
        {
            // 1. 孵化到期(自动孵化,无玩家干预;蛋 ID 升序保证确定性)
            EntityId[] eggs = new EntityId[_eggs.Count];
            _eggs.Keys.CopyTo(eggs, 0);
            Array.Sort(eggs, static (a, b) => a.Value.CompareTo(b.Value));
            for (int i = 0; i < eggs.Length; i++)
            {
                EggRecord record = _eggs[eggs[i]];
                if (record.HatchDueTick > _tick) continue;
                HatchEgg(eggs[i], record);
            }

            // 1b. 孵化级联结束后(深度 0)统一落地遗传变异,避免 0x106 被递归守卫丢弃。
            FlushDeferredGrants();

            // 2. 驯服度衰减 + 逃逸(每 TameInterval)
            if (_tick % TameInterval != 0) return;
            int count = _world.Count<CompTaming, CompStats>();
            if (count == 0) return;
            EntityId[] entities = new EntityId[count];
            int q = _world.QueryInto<CompTaming, CompStats>(entities);
            for (int i = 0; i < q; i++)
            {
                EntityId id = entities[i];
                ref CompTaming taming = ref _world.Get<CompTaming>(id);
                if (!taming.Tamer.IsValid) continue;
                taming.Tameness = Fp32.Max(taming.Tameness - TamenessDecay, Fp32.Zero);
                if (taming.Tameness.Raw < EscapeThreshold.Raw)
                {
                    if (_escapeRng.NextChance(1, 3)) // 低于阈值:1/3 概率逃逸
                    {
                        taming.Tamer = default;
                        var escape = new EscapePayload(id, 0);
                        uint h = _arena.Alloc(escape);
                        _bus.Publish(SimEvent.Broadcast(EventIds.Escape, id, default, taming.Tameness, h));
                    }
                }
            }
        }

        // ==================== 内部辅助 ====================

        /// <summary>无基因组角色 → 默认纯合基因组(全部位点取 0 号等位基因)。</summary>
        private static byte[] DefaultGenome(in GeneDto table)
        {
            byte[] genome = new byte[table.Loci.Length * 4];
            for (int i = 0; i < table.Loci.Length; i++)
            {
                genome[i * 4] = (byte)i;
                genome[i * 4 + 2] = (byte)i;
                // 等位基因索引 0(默认)
            }
            return genome;
        }

        /// <summary>人形判定(第一版:种族表 direction == 中立且无基因表 = 非人形;人形 = 有职业可担任。
        /// 简化:种族句柄 == race:human 即人形(数据铺量后走种族表 is_humanoid 字段)。</summary>
        private bool IsHumanoid(ushort raceRef)
        {
            return _content.RaceIdOf("race:human") == raceRef;
        }

        /// <summary>喂食回升(0x130 订阅:food 消耗时驯服度 +0.05)。</summary>
        public void OnConsumeForTame(in SimEvent ev)
        {
            EntityId eater = ev.Target;
            if (!_world.Has<CompTaming>(eater)) return;
            ref CompTaming taming = ref _world.Get<CompTaming>(eater);
            if (!taming.Tamer.IsValid) return;
            taming.Tameness = Fp32.Clamp(taming.Tameness + Fp32.FromRatio(5, 100), Fp32.Zero, Fp32.One);
        }

        /// <summary>0x158 订阅:子代落成(转 0x104 SpawnRequest,EntityCore 装配;基因组经 correlation 挂接)。</summary>
        public void OnOffspringBorn(in SimEvent ev)
        {
            var offspring = _arena.GetRef<OffspringPayload>(ev.Payload);
            if (offspring.RaceRef == 0)
            {
                SimLog.Debug($"0x158 子代无种族,丢弃");
                return;
            }
            var spec = new DomainEntity.SpawnSpecPayload(offspring.RaceRef, 0, offspring.Cell,
                offspring.Owner, offspring.CorrelationRef);
            uint h = _arena.Alloc(spec);
            _bus.Publish(SimEvent.Directed(EventIds.SpawnRequest, default, offspring.Owner, Fp32.Zero, h));
        }

        /// <summary>0x10A 订阅:correlation 匹配挂接基因组/遗传变异 → CompGenome + 0x106(B5-h)。</summary>
        public void OnEntitySpawned(in SimEvent ev)
        {
            var spawned = _arena.GetRef<DomainEntity.SpawnPayload>(ev.Payload);
            if (spawned.CorrelationRef == 0) return;
            AttachGenome(ev.Target, spawned.CorrelationRef);
            AttachInheritedMutations(ev.Target, spawned.CorrelationRef);

            // M1 养殖闭环:有主(玩家/驯服者)的子代出生即归属主人并跟随
            if (ev.Source.IsValid && _entityQuery.IsAlive(ev.Source) && !_world.Has<CompTaming>(ev.Target))
            {
                _world.Add(ev.Target, new CompTaming
                {
                    Tameness = Fp32.FromRatio(1, 2), Tamer = ev.Source, EscapeCooldown = 0,
                });
            }
        }

        /// <summary>挂接基因组(correlation 匹配 → CompGenome;04 §4.7 绑定子代)。</summary>
        private void AttachGenome(EntityId target, uint correlation)
        {
            if (!_pendingGenomes.TryGetValue(correlation, out byte[]? genome)) return;
            _pendingGenomes.Remove(correlation);

            var comp = new CompGenome();
            int len = Math.Min(genome.Length, Buf512<byte>.Capacity);
            genome.AsSpan(0, len).CopyTo(comp.Bytes.AsSpan());
            comp.Length = (ushort)len;
            _world.Add(target, in comp);
        }

        /// <summary>
        /// 落地遗传变异(B5-h):Cross 时已判定的结果按序登记,待 tick 末尾经 0x106 Grant 交
        /// EntityCore 的既有 ApplyMutation(属性/被动/0x10C 一致),子代与普通授予无差异。
        /// 不能在此直接 Publish:本方法运行在 0x10A EntitySpawned 级联第 3 层,总线会丢弃再发布。
        /// </summary>
        private void AttachInheritedMutations(EntityId target, uint correlation)
        {
            if (!_pendingMutations.TryGetValue(correlation, out ushort[]? mutations)) return;
            _pendingMutations.Remove(correlation);
            for (int i = 0; i < mutations.Length; i++)
                _deferredGrants.Add((target, mutations[i]));
        }

        /// <summary>发出推迟的遗传授予(调用点须在事件级联之外,深度 0)。</summary>
        private void FlushDeferredGrants()
        {
            for (int i = 0; i < _deferredGrants.Count; i++)
            {
                (EntityId target, ushort mutation) = _deferredGrants[i];
                var grant = new MutationChangePayload(mutation, MutationModes.Grant, 0,
                    MutationSources.Heredity);
                uint h = _arena.Alloc(grant);
                _bus.Publish(SimEvent.Directed(EventIds.MutationChangeRequest, target, default, Fp32.Zero, h));
            }
            _deferredGrants.Clear();
        }

        // ==================== IBreedQuery 实现 ====================

        public ReadOnlySpan<byte> GetGenome(EntityId id)
        {
            if (!_world.Has<CompGenome>(id)) return ReadOnlySpan<byte>.Empty;
            ref CompGenome genome = ref _world.Get<CompGenome>(id);
            return genome.Bytes.AsReadOnlySpan().Slice(0, genome.Length);
        }

        public Fp32 GetTameness(EntityId id)
        {
            return _world.Has<CompTaming>(id) ? _world.Get<CompTaming>(id).Tameness : Fp32.Zero;
        }

        public bool IsBreedReady(EntityId id)
        {
            return !_breedCooldownUntil.TryGetValue(id, out ulong until) || _tick >= until;
        }

        public int EggCount => _eggs.Count;

        public EggView EggAt(int index)
        {
            if (index < 0 || index >= _eggs.Count) return default;
            EntityId[] ids = new EntityId[_eggs.Count];
            _eggs.Keys.CopyTo(ids, 0);
            Array.Sort(ids, static (a, b) => a.Value.CompareTo(b.Value));
            EggRecord record = _eggs[ids[index]];
            return new EggView(ids[index], record.RaceRef, record.Cell, record.HatchDueTick, record.Owner);
        }

        // ==================== ISaveSource(06 §6.9:繁殖冷却/蛋) ====================

        /// <summary>写出:繁殖冷却表与蛋记录(绝对 tick;pending 基因组为同 tick 瞬态,不存)。</summary>
        public void WriteSave(SaveWriter w)
        {
            // 不变量:存档帧不应残留待发授予(正常流程已在 Tick 末尾清空)。
            // 防御:若从 tick 中途保存,先落地已判定的遗传授予,避免子代继承结果丢失。
            Debug.Assert(_deferredGrants.Count == 0, "存档时不应残留待发遗传授予");
            if (_deferredGrants.Count != 0)
            {
                SimLog.Warn($"存档时残留 {_deferredGrants.Count} 条待发遗传授予,先落地再写档");
                FlushDeferredGrants();
            }

            JsonObject s = w.Section("breed");
            var cooldowns = new JsonObject();
            foreach (KeyValuePair<EntityId, ulong> kv in _breedCooldownUntil)
                cooldowns[kv.Key.Value.ToString()] = kv.Value;
            s["cooldowns"] = cooldowns;
            var eggs = new JsonArray();
            foreach (KeyValuePair<EntityId, EggRecord> kv in _eggs)
            {
                // mut:Cross 时判定出的遗传变异(读档后孵化不得重掷)
                var mut = new JsonArray();
                foreach (ushort m in kv.Value.Mutations) mut.Add((int)m);
                eggs.Add(new JsonObject
                {
                    ["egg"] = kv.Key.Value, ["due"] = kv.Value.HatchDueTick,
                    ["owner"] = kv.Value.Owner.Value, ["genome"] = Convert.ToBase64String(kv.Value.Genome),
                    ["race"] = (int)kv.Value.RaceRef, ["x"] = kv.Value.Cell.X, ["y"] = kv.Value.Cell.Y,
                    ["pa"] = kv.Value.ParentA.Value, ["pb"] = kv.Value.ParentB.Value,
                    ["mut"] = mut,
                });
            }
            s["eggs"] = eggs;
            s["next_correlation"] = _nextCorrelation;
            (ulong bs0, ulong bs1) = _breedRng.State;
            (ulong es0, ulong es1) = _escapeRng.State;
            (ulong hs0, ulong hs1) = _heredityRng.State;
            s["breed_rng"] = new JsonObject { ["s0"] = bs0, ["s1"] = bs1 };
            s["escape_rng"] = new JsonObject { ["s0"] = es0, ["s1"] = es1 };
            s["heredity_rng"] = new JsonObject { ["s0"] = hs0, ["s1"] = hs1 };
        }

        /// <summary>读回:重建冷却与蛋记录。</summary>
        public void LoadSave(SaveReader r)
        {
            _breedCooldownUntil.Clear();
            _eggs.Clear();
            _deferredGrants.Clear(); // 读档从干净状态开始,不继承上一局的瞬态授予队列
            JsonObject? s = r.Section("breed");
            if (s == null) return;
            if (s["cooldowns"] is JsonObject cooldowns)
                foreach (KeyValuePair<string, JsonNode?> kv in cooldowns)
                    _breedCooldownUntil[new EntityId(uint.Parse(kv.Key))] = kv.Value!.GetValue<ulong>();
            if (s["eggs"] is JsonArray eggs)
            {
                foreach (JsonNode? node in eggs)
                {
                    if (node is not JsonObject e) continue;
                    EntityId eggId = new EntityId(e["egg"]!.GetValue<uint>());
                    var record = new EggRecord
                    {
                        HatchDueTick = e["due"]!.GetValue<ulong>(),
                        Owner = new EntityId(e["owner"]!.GetValue<uint>()),
                        Genome = Convert.FromBase64String(e["genome"]!.GetValue<string>()),
                        RaceRef = (ushort)(e["race"]?.GetValue<int>() ?? 0),
                        Cell = new Cell(e["x"]?.GetValue<int>() ?? 0, e["y"]?.GetValue<int>() ?? 0),
                        ParentA = new EntityId(e["pa"]?.GetValue<uint>() ?? 0),
                        ParentB = new EntityId(e["pb"]?.GetValue<uint>() ?? 0),
                        Mutations = ReadMutations(e["mut"] as JsonArray),
                    };
                    _eggs[eggId] = record;
                    // 重建蛋实体(世界已 Clear;保留原 ID)
                    if (record.RaceRef != 0)
                    {
                        _world.SpawnWithId(_eggArchetype, eggId);
                        _world.Get<CompPosition>(eggId) = new CompPosition { Cell = record.Cell, Facing = 0 };
                        _world.Get<CompEgg>(eggId) = new CompEgg
                        {
                            RaceRef = record.RaceRef, HatchDueTick = record.HatchDueTick, Owner = record.Owner,
                        };
                    }
                }
            }
            _nextCorrelation = s["next_correlation"]?.GetValue<uint>() ?? 1;
            if (s["breed_rng"] is JsonObject breedRng)
                _breedRng = RngStream.FromState(breedRng["s0"]!.GetValue<ulong>(), breedRng["s1"]!.GetValue<ulong>());
            if (s["escape_rng"] is JsonObject escapeRng)
                _escapeRng = RngStream.FromState(escapeRng["s0"]!.GetValue<ulong>(), escapeRng["s1"]!.GetValue<ulong>());
            if (s["heredity_rng"] is JsonObject heredityRng)
                _heredityRng = RngStream.FromState(heredityRng["s0"]!.GetValue<ulong>(),
                    heredityRng["s1"]!.GetValue<ulong>());
        }

        /// <summary>读回蛋记录的遗传变异数组(旧档无 "mut" = 无遗传)。</summary>
        private static ushort[] ReadMutations(JsonArray? array)
        {
            if (array == null || array.Count == 0) return Array.Empty<ushort>();
            var result = new ushort[array.Count];
            for (int i = 0; i < array.Count; i++) result[i] = (ushort)array[i]!.GetValue<int>();
            return result;
        }
    }
}
