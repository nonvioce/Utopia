using System;
using System.Collections.Generic;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using SimCore.Save;
using System.Text.Json.Nodes;
using DomainEntity = SimCore.Domain.EntityCore;
using DomainItem = SimCore.Domain.ItemCore;
using DomainWorld = SimCore.Domain.WorldCore;

namespace SimCore.Domain.SurvivalCore
{
    /// <summary>
    /// 生存查询接口(04 §4.4):四项生存压力的只读视图,域模块经 SimContext 注入。
    /// </summary>
    public interface ISurvivalQuery
    {
        /// <summary>需求组件只读引用(无需求组件 = 满状态占位)。</summary>
        ref readonly CompNeeds GetNeeds(EntityId id);

        /// <summary>该实体当前体感温度(℃,含衣物/篝火/建筑修正,第一版恒环境温度)。</summary>
        Fp32 AmbientTemperature(EntityId id);

        /// <summary>是否携带疾病(潜伏期结束后)。</summary>
        bool HasDisease(EntityId id, ushort diseaseId);
    }

    /// <summary>
    /// SurvivalCore(04 §4.4):四项生存压力衰减、环境温度交互、进食饮水、疾病。
    ///
    /// <para><b>顺位 2</b>(World 之后):按 CompNeeds archetype 行序每 tick 结算四项压力
    /// (世界选项倍率,Fp32)。温度:SampleClimate + 修正 → bodyTemp 向环境逼近;
    /// 跨阈值发 0x102(饥饿/脱水/低温/中暑状态),不直改 hp。</para>
    ///
    /// <para><b>需求触底</b>:发 0x13C(饥饿额外发 0x139 别名)+ 每 K tick 0x100(环境伤害,
    /// Source=0);0x138 只在整数百分比桶变化时发(防事件洪泛)。</para>
    ///
    /// <para><b>疾病</b>:TimerSystem 潜伏倒计时 → 0x13A;药物经 0x130 → 0x13B。
    /// 疾病表现 = 状态表状态(携带疾病时施加对应状态,第一版契约)。</para>
    ///
    /// <para><b>第一版常量</b>(文档化,数值后置内容表):饥饿 3 游戏日耗尽、口渴 2 游戏日、
    /// 温度逼近步长 1/64、触底环境伤害每 300 tick 10 点。恢复量:食物 0.3、饮水 0.4。</para>
    /// </summary>
    public sealed partial class SurvivalCore : ISurvivalQuery, SimCore.Save.ISaveSource
    {
        // ==================== 第一版常量(后置内容表,05 §5.2) ====================

        /// <summary>饥饿衰减每 tick(M7 9000 tick 下的定点近似:约 2.4 游戏日耗尽)。</summary>
        public static readonly Fp32 HungerDecayPerTick = Fp32.FromRaw(3);

        /// <summary>口渴衰减每 tick(M7 9000 tick 下的定点近似:约 1.8 游戏日耗尽)。</summary>
        public static readonly Fp32 ThirstDecayPerTick = Fp32.FromRaw(4);

        /// <summary>体温向环境逼近步长(每 tick 1/64)。</summary>
        public static readonly Fp32 TempApproachStep = Fp32.FromRatio(1, 64);

        /// <summary>食物恢复量。</summary>
        public static readonly Fp32 FoodRestore = Fp32.FromRatio(3, 10);

        /// <summary>饮水恢复量。</summary>
        public static readonly Fp32 DrinkRestore = Fp32.FromRatio(2, 5);

        /// <summary>触底环境伤害间隔(tick)。</summary>
        public const int CriticalDamageInterval = 300;

        /// <summary>触底环境伤害量。</summary>
        public static readonly Fp32 CriticalDamage = Fp32.FromInt(10);

        /// <summary>hp_regen/mp_regen 口径:属性值为"每秒回复量",每 tick 乘该系数(1/30)。</summary>
        public static readonly Fp32 RegenPerTick = Fp32.FromRatio(1, SimClock.TicksPerSecond);

        // ==================== 依赖 ====================

        private readonly IWorld _world;
        private readonly IEventBus _bus;
        private readonly TickArena _arena;
        private readonly IContent _content;
        private readonly DomainWorld.IWorldQuery _worldQuery;
        private readonly DomainEntity.IEntityQuery _entityQuery;
        private readonly DomainItem.IItemQuery _itemQuery;
        private readonly EffectRegistry _registry;
        private readonly IRequestSink _sink;

        /// <summary>变异物食用后的加权抽取流(worldSeed.Fork(RngSalts.Mutagen);随存档保存)。</summary>
        private RngStream _mutagenRng;

        /// <summary>疾病实例表:实体 → 疾病(潜伏到期后为活动态)。</summary>
        private readonly Dictionary<EntityId, List<DiseaseInstance>> _diseases = new Dictionary<EntityId, List<DiseaseInstance>>();

        /// <summary>低温暴露累计 tick(连续低温达阈值 → 感冒发烧)。</summary>
        private readonly Dictionary<EntityId, int> _coldExposure = new Dictionary<EntityId, int>();

        /// <summary>低温致病阈值(连续 tick)。</summary>
        public const int ColdExposureTicks = 1800;

        /// <summary>发热疾病状态句柄(数据表 status:fever;0 = 未配置)。</summary>
        private readonly ushort _feverStatusId;

        /// <summary>发热潜伏期(tick)。</summary>
        public const int FeverIncubationTicks = 1800;

        /// <summary>篝火保暖半径(格)与保暖值(℃)。</summary>
        public const int CampfireRadius = 2;
        public const int CampfireWarmth = 8;

        /// <summary>玩家建筑(木地板/石砖/篝火)提供的庇护保暖(℃,半径 1 格;M1)。</summary>
        public const int ShelterWarmth = 2;

        /// <summary>需求触底标记(只发一次 0x13C)。</summary>
        private readonly Dictionary<EntityId, byte> _criticalMask = new Dictionary<EntityId, byte>();

        /// <summary>需求桶缓存(0-100,0x138 只在桶变化时发)。</summary>
        private readonly Dictionary<EntityId, (byte Hunger, byte Thirst)> _needBuckets =
            new Dictionary<EntityId, (byte, byte)>();

        /// <summary>饥饿状态句柄(数据表 status:starving;0 = 未配置则跳过施加)。</summary>
        private readonly ushort _starvingStatusId;

        /// <summary>脱水状态句柄。</summary>
        private readonly ushort _dehydratedStatusId;

        /// <summary>低温状态句柄。</summary>
        private readonly ushort _coldStatusId;

        /// <summary>中暑状态句柄。</summary>
        private readonly ushort _heatStatusId;

        private ulong _tick;

        private sealed class DiseaseInstance
        {
            public ushort DiseaseId;      // 疾病 = 状态表句柄(表现承载)
            public bool Active;           // 潜伏期结束 = 已发病
            public ulong ActiveAtTick;    // 潜伏到期 tick
            public bool StatusApplied;    // 已施加承载状态
            public EntityId Source;
        }

        public SurvivalCore(IWorld world, IEventBus bus, TickArena arena, IContent content,
            DomainWorld.IWorldQuery worldQuery, DomainEntity.IEntityQuery entityQuery, DomainItem.IItemQuery itemQuery,
            EffectRegistry registry, IRequestSink sink, ulong worldSeed)
        {
            _world = world;
            _bus = bus;
            _arena = arena;
            _content = content;
            _worldQuery = worldQuery;
            _entityQuery = entityQuery;
            _itemQuery = itemQuery;
            _registry = registry;
            _sink = sink;
            _mutagenRng = RngStream.Create(worldSeed).Fork(RngSalts.Mutagen);
            _starvingStatusId = content.StatusIdOf("status:starving");
            _dehydratedStatusId = content.StatusIdOf("status:dehydrated");
            _coldStatusId = content.StatusIdOf("status:cold");
            _heatStatusId = content.StatusIdOf("status:heat");
            _feverStatusId = content.StatusIdOf("status:fever");
        }

        /// <summary>每 tick 起始由 SimEngine 调用(时钟口径)。</summary>
        public void BeginTick(ulong tick) => _tick = tick;

        // ==================== 请求处理(0x130,装配期注册) ====================

        /// <summary>0x130 ConsumeRequest:进食/饮水/用药。校验 → 恢复 → 0x138/0x13B。</summary>
        public void OnConsumeRequest(in SimEvent ev)
        {
            EntityId actor = ev.Target;
            if (!_entityQuery.IsAlive(actor) || !_world.Has<CompNeeds>(actor)) return;

            var payload = _arena.GetRef<ConsumePayload>(ev.Payload);
            if (!_content.TryGetItem(payload.ItemRef, out ItemDto item))
            {
                SimLog.Warn($"0x130 拒绝:物品句柄 {payload.ItemRef} 不存在");
                return;
            }

            // 物品在库存且标签匹配(库存校验由 ItemCore 承担;这里做语义校验)
            if (!_itemQuery.HasItem(actor, payload.ItemRef))
            {
                SimLog.Debug($"0x130 拒绝:{actor} 无物品 {payload.ItemRef}");
                return;
            }
            // 知识门槛(M1:未解锁知识的消耗品/药物不可用)
            if (item.KnowledgeReq != 0 && !_itemQuery.HasKnowledge(actor, item.KnowledgeReq))
            {
                SimLog.Debug($"0x130 拒绝:{actor} 未解锁物品所需知识 {item.KnowledgeReq}");
                return;
            }

            ref CompNeeds needs = ref _world.Get<CompNeeds>(actor);
            if (!TryApplyConsume(actor, in payload, in item, ref needs)) return;

            // 消耗品效果(M1:use_effects 经 EffectPrimitives 唯一请求出口;heal/apply_status…)
            ExecuteUseEffects(actor, item);

            // 物品消耗走 ItemCore 唯一写入口(0x160;第一版:直接扣 1 件)
            _itemQuery.ConsumeOne(actor, payload.ItemRef, DomainItem.TransferReasons.Consume);
        }

        /// <summary>原 OnConsumeRequest 按 kind 分支段:进食/饮水/用药语义校验与恢复,返回是否继续结算。</summary>
        private bool TryApplyConsume(EntityId actor, in ConsumePayload payload, in ItemDto item,
            ref CompNeeds needs)
        {
            switch (payload.Kind)
            {
                case ConsumeKinds.Food:
                {
                    if ((item.Tags & ItemTags.Edible) == 0)
                    {
                        SimLog.Debug($"0x130 拒绝:物品 {payload.ItemRef} 不可食用");
                        return false;
                    }
                    if (needs.Hunger.Raw >= Fp32.OneRaw) return false; // 已饱:拒绝(04 §4.4 校验)
                    byte oldBucket = Bucket(needs.Hunger);
                    needs.Hunger = Fp32.Clamp(needs.Hunger + FoodRestore, Fp32.Zero, Fp32.One);
                    PublishNeedChanged(actor, NeedKinds.Hunger, oldBucket, Bucket(needs.Hunger), 1);
                    ClearCritical(actor, NeedKinds.Hunger);
                    if ((item.Tags & ItemTags.Mutagen) != 0) GrantRandomMutation(actor);
                    break;
                }
                case ConsumeKinds.Drink:
                {
                    if ((item.Tags & ItemTags.Drinkable) == 0)
                    {
                        SimLog.Debug($"0x130 拒绝:物品 {payload.ItemRef} 不可饮用");
                        return false;
                    }
                    if (needs.Thirst.Raw >= Fp32.OneRaw) return false;
                    byte oldBucket = Bucket(needs.Thirst);
                    needs.Thirst = Fp32.Clamp(needs.Thirst + DrinkRestore, Fp32.Zero, Fp32.One);
                    PublishNeedChanged(actor, NeedKinds.Thirst, oldBucket, Bucket(needs.Thirst), 1);
                    ClearCritical(actor, NeedKinds.Thirst);
                    break;
                }
                case ConsumeKinds.Medicine:
                {
                    if ((item.Tags & ItemTags.Medicine) == 0)
                    {
                        SimLog.Debug($"0x130 拒绝:物品 {payload.ItemRef} 非药物");
                        return false;
                    }
                    CureAll(actor, default); // 药物生效 → 0x13B
                    // 药物治愈变异(M4):按药物句柄请求 EntityCore 移除可治变异。
                    var cure = new MutationChangePayload(0, MutationModes.Cure, payload.ItemRef, 0);
                    uint mh = _arena.Alloc(cure);
                    _bus.Publish(SimEvent.Directed(EventIds.MutationChangeRequest, actor, actor, Fp32.Zero, mh));
                    break;
                }
                default:
                    SimLog.Warn($"0x130 拒绝:kind {payload.Kind} 非法");
                    return false;
            }
            return true;
        }

        /// <summary>
        /// 变异物食用(B5-a):按 data/mutations 的 weight 全表加权抽取,排除已持有,
        /// 经 0x106 Grant 交 EntityCore 落地属性/被动。无可用变异时不消耗随机数。
        /// </summary>
        private void GrantRandomMutation(EntityId actor)
        {
            var ctx = new MutationContext(0, 0, _entityQuery.LevelOf(actor), null, 0,
                _entityQuery.MutationsOf(actor));
            ushort mutation = MutationTable.RollWeighted(ref _mutagenRng, in ctx, _content);
            if (mutation == 0) return;
            var grant = new MutationChangePayload(mutation, MutationModes.Grant, 0, 1);
            uint h = _arena.Alloc(grant);
            _bus.Publish(SimEvent.Directed(EventIds.MutationChangeRequest, actor, actor, Fp32.Zero, h));
        }

        /// <summary>执行消耗品 use_effects(行序固定;每实体 Consume 独立随机流)。</summary>
        private void ExecuteUseEffects(EntityId actor, in ItemDto item)
        {
            if (item.UseEffects == null || item.UseEffects.Length == 0) return;
            ref RngStream rng = ref _entityQuery.RngOf(actor, RngSalts.Consume);
            for (int i = 0; i < item.UseEffects.Length; i++)
            {
                var ctx = new EffectContext
                {
                    Actor = actor,
                    Target = actor,
                    Value = Fp32.Zero,
                    Rng = ref rng,
                    Depth = 0,
                    Sink = _sink,
                };
                _registry.Execute(ref ctx, in item.UseEffects[i]);
            }
        }

        // ==================== tick 逻辑(顺位 2,02 §2.8) ====================

        /// <summary>Survival 槽位 tick:需求衰减(含自然回复)→ 温度交互 → 触底判定 → 疾病潜伏。</summary>
        public void Tick()
        {
            TickNeedsDecay();
            TickDisease();
        }

        /// <summary>
        /// 自然回复(hp_regen/mp_regen 静态被动/装备属性):属性值 = 每秒回复量,每 tick 折算;
        /// 默认 0 = 不回复,故现有内容与确定性基线不受影响。仅存活实体,封顶最大值。
        /// </summary>
        private void TickRegen(EntityId id, ref CompStats stats)
        {
            Fp32 hpRegen = _entityQuery.GetStat(id, StatKey.HpRegen);
            if (hpRegen.Raw > 0)
            {
                Fp32 maxHp = _entityQuery.GetMaxHp(id);
                if (stats.Hp.Raw < maxHp.Raw)
                {
                    Fp32 next = stats.Hp + hpRegen * RegenPerTick;
                    stats.Hp = next.Raw > maxHp.Raw ? maxHp : next;
                }
            }
            Fp32 mpRegen = _entityQuery.GetStat(id, StatKey.MpRegen);
            if (mpRegen.Raw > 0)
            {
                Fp32 maxMp = _entityQuery.GetStat(id, StatKey.MaxMp);
                if (stats.Mp.Raw < maxMp.Raw)
                {
                    Fp32 next = stats.Mp + mpRegen * RegenPerTick;
                    stats.Mp = next.Raw > maxMp.Raw ? maxMp : next;
                }
            }
        }

        /// <summary>免疫值 0..1(0 = 无,1 = 完全免疫;属性缺省 0)。</summary>
        private Fp32 Immunity(EntityId id, StatKey key)
            => Fp32.Clamp(_entityQuery.GetStat(id, key), Fp32.Zero, Fp32.One);

        /// <summary>四项压力结算(archetype 行序,确定性)。</summary>
        private void TickNeedsDecay()
        {
            int count = _world.Count<CompNeeds, CompStats>();
            if (count == 0) return;
            EntityId[] entities = new EntityId[count];
            int q = _world.QueryInto<CompNeeds, CompStats>(entities);

            for (int i = 0; i < q; i++)
            {
                EntityId id = entities[i];
                if (!_entityQuery.IsAlive(id)) continue;
                bool isNpc = _world.Has<CompNpc>(id) && _world.Get<CompNpc>(id).Role != NpcRoles.None;
                ref CompNeeds needs = ref _world.Get<CompNeeds>(id);

                // 0. 自然回复(hp_regen/mp_regen,默认 0 不生效)
                TickRegen(id, ref _world.Get<CompStats>(id));

                // 1. 饥饿/口渴衰减(难度倍率注入见 ApplyNeedDecay)
                byte oldHunger = Bucket(needs.Hunger);
                byte oldThirst = Bucket(needs.Thirst);
                ApplyNeedDecay(id, ref needs);
                byte newHunger = Bucket(needs.Hunger);
                byte newThirst = Bucket(needs.Thirst);
                if (newHunger != oldHunger) PublishNeedChanged(id, NeedKinds.Hunger, oldHunger, newHunger, 0);
                if (newThirst != oldThirst) PublishNeedChanged(id, NeedKinds.Thirst, oldThirst, newThirst, 0);

                // 2. 温度:环境温度(季节/天气/昼夜,M1)+ 衣物保暖 + 篝火 → bodyTemp 逼近
                Cell cell = _world.Get<CompPosition>(id).Cell;
                Fp32 ambient = _worldQuery.AmbientTemperature(cell);
                int npcHomeWarmth = NpcHomeWarmth(id, cell);
                int warmth = _itemQuery.WarmthOf(id) + NearbyCampfireWarmth(cell)
                             + NearbyShelterWarmth(cell) + npcHomeWarmth;
                if (warmth != 0) ambient += Fp32.FromInt(warmth);
                // NPC 住所最低 18℃(虚拟房屋;M3 城镇建筑替换)
                if (npcHomeWarmth > 0) ambient = Fp32.Max(ambient, Fp32.FromInt(18));
                needs.BodyTemp += (ambient - needs.BodyTemp) * TempApproachStep;

                // 2b. D.2 免疫:满级直接夹到舒适区;缺/渴满级直接补满(同时触发状态清除)。
                if (Immunity(id, StatKey.ColdImmunity).Raw >= Fp32.OneRaw)
                    needs.BodyTemp = Fp32.Max(needs.BodyTemp, Fp32.FromInt(20));
                if (Immunity(id, StatKey.HeatImmunity).Raw >= Fp32.OneRaw)
                    needs.BodyTemp = Fp32.Min(needs.BodyTemp, Fp32.FromInt(30));
                if (Immunity(id, StatKey.HungerImmunity).Raw >= Fp32.OneRaw)
                {
                    needs.Hunger = Fp32.One;
                    RemoveNeedStatus(id, _starvingStatusId);
                }
                if (Immunity(id, StatKey.ThirstImmunity).Raw >= Fp32.OneRaw)
                {
                    needs.Thirst = Fp32.One;
                    RemoveNeedStatus(id, _dehydratedStatusId);
                }
                if (Immunity(id, StatKey.ColdImmunity).Raw >= Fp32.OneRaw) RemoveNeedStatus(id, _coldStatusId);
                if (Immunity(id, StatKey.HeatImmunity).Raw >= Fp32.OneRaw) RemoveNeedStatus(id, _heatStatusId);
                if (Immunity(id, StatKey.DiseaseImmunity).Raw >= Fp32.OneRaw) CureAll(id, default);

                // 3. 触底判定(只发一次;恢复后清标记可再发)
                byte mask = ApplyCriticalThresholds(id, ref needs);

                // 4. 触底环境伤害:每 K tick(Source=0 环境伤害,Direct true 伤害跳过护甲——第一版走 0x100)
                //    NPC 生存为 M2 简化模型:无进食 AI,不因饥渴/低温扣血致死(城镇人口稳定);
                //    玩家与宠物仍按完整规则结算。
                if (mask != 0 && !isNpc && _tick % CriticalDamageInterval == 0)
                {
                    var dmg = new DamagePayload(DamageType.True, 0);
                    uint dh = _arena.Alloc(dmg);
                    _bus.Publish(SimEvent.Directed(EventIds.DamageRequest, id, default, CriticalDamage, dh));
                }

                // 5. 恢复解除触底状态(M1:进食/取暖后移除承载状态,可再次触发)
                mask = ClearRecoveredCritical(id, ref needs, mask);
                if (mask == 0) _criticalMask.Remove(id);
                else _criticalMask[id] = mask;
            }
        }

        /// <summary>原 TickNeedsDecay 第 3 步:四项触底判定(只发一次),返回更新后的触底标记位。</summary>
        private byte ApplyCriticalThresholds(EntityId id, ref CompNeeds needs)
        {
            byte mask = _criticalMask.TryGetValue(id, out byte m) ? m : (byte)0;
            if (needs.Hunger.Raw <= 0 && (mask & 1) == 0)
            {
                mask |= 1;
                _criticalMask[id] = mask;
                PublishCritical(id, NeedKinds.Hunger);
                if (_starvingStatusId != 0)
                    ApplyNeedStatus(id, _starvingStatusId);
            }
            if (needs.Thirst.Raw <= 0 && (mask & 2) == 0)
            {
                mask |= 2;
                _criticalMask[id] = mask;
                PublishCritical(id, NeedKinds.Thirst);
                if (_dehydratedStatusId != 0)
                    ApplyNeedStatus(id, _dehydratedStatusId);
            }
            // D.2:免疫越高,临界温度推得越远(cold 0→-10℃,heat 40→50℃;满级在步骤 2b 直接夹回)。
            Fp32 coldThreshold = Fp32.FromInt(0) - Fp32.FromInt(10) * Immunity(id, StatKey.ColdImmunity);
            Fp32 heatThreshold = Fp32.FromInt(40) + Fp32.FromInt(10) * Immunity(id, StatKey.HeatImmunity);
            if (needs.BodyTemp <= coldThreshold && (mask & 4) == 0)
            {
                mask |= 4;
                _criticalMask[id] = mask;
                PublishCritical(id, NeedKinds.Cold);
                if (_coldStatusId != 0)
                    ApplyNeedStatus(id, _coldStatusId);
            }
            if (needs.BodyTemp >= heatThreshold && (mask & 8) == 0)
            {
                mask |= 8;
                _criticalMask[id] = mask;
                PublishCritical(id, NeedKinds.Heat);
                if (_heatStatusId != 0)
                    ApplyNeedStatus(id, _heatStatusId);
            }
            return mask;
        }

        /// <summary>原 TickNeedsDecay 第 5 步:恢复后清除对应触底位与承载状态,返回更新后的标记位。</summary>
        private byte ClearRecoveredCritical(EntityId id, ref CompNeeds needs, byte mask)
        {
            if (needs.Hunger.Raw > Fp32.FromRatio(5, 100).Raw && (mask & 1) != 0)
                mask = ClearCriticalBit(id, mask, 1, _starvingStatusId);
            if (needs.Thirst.Raw > Fp32.FromRatio(5, 100).Raw && (mask & 2) != 0)
                mask = ClearCriticalBit(id, mask, 2, _dehydratedStatusId);
            if (needs.BodyTemp.Raw > Fp32.FromInt(5).Raw && (mask & 4) != 0)
                mask = ClearCriticalBit(id, mask, 4, _coldStatusId);
            if (needs.BodyTemp.Raw < Fp32.FromInt(35).Raw && (mask & 8) != 0)
                mask = ClearCriticalBit(id, mask, 8, _heatStatusId);
            return mask;
        }

        /// <summary>清除单个触底位与承载状态。</summary>
        private byte ClearCriticalBit(EntityId id, byte mask, byte bit, ushort statusId)
        {
            if (statusId != 0) RemoveNeedStatus(id, statusId);
            return (byte)(mask & ~bit);
        }

        /// <summary>进食/饮水解除对应触底标记与状态。</summary>
        private void ClearCritical(EntityId id, byte kind)
        {
            byte mask = _criticalMask.TryGetValue(id, out byte m) ? m : (byte)0;
            if (kind == NeedKinds.Hunger)
            {
                mask = ClearCriticalBit(id, mask, 1, _starvingStatusId);
            }
            else if (kind == NeedKinds.Thirst)
            {
                mask = ClearCriticalBit(id, mask, 2, _dehydratedStatusId);
            }
            if (mask == 0) _criticalMask.Remove(id);
            else _criticalMask[id] = mask;
        }

        private void RemoveNeedStatus(EntityId id, ushort statusId)
        {
            var remove = new StatusApplyPayload(statusId, 0, 0, StatusModes.Remove, default);
            uint h = _arena.Alloc(remove);
            _bus.Publish(SimEvent.Directed(EventIds.StatusApplyRequest, id, default, Fp32.Zero, h));
        }

        /// <summary>
        /// 疾病(M1):低温暴露累积 → 潜伏期 → 发病(施加承载状态 + 0x13A);
        /// 活动疾病提高 Disease 压力;药物(0x130 medicine)经 CureAll 治愈 → 0x13B。
        /// </summary>
        private void TickDisease()
        {
            if (_diseases.Count > 0)
            {
                // 键复制 + 排序(确定性遍历;int 索引升序 ≈ EntityId index 升序)
                EntityId[] entities = new EntityId[_diseases.Count];
                _diseases.Keys.CopyTo(entities, 0);
                Array.Sort(entities, static (a, b) => a.Value.CompareTo(b.Value));

                for (int i = 0; i < entities.Length; i++)
                {
                    EntityId id = entities[i];
                    if (!_entityQuery.IsAlive(id))
                    {
                        _diseases.Remove(id);
                        _coldExposure.Remove(id);
                        continue;
                    }
                    List<DiseaseInstance> list = _diseases[id];
                    bool anyActive = false;
                    for (int d = 0; d < list.Count; d++)
                    {
                        DiseaseInstance disease = list[d];
                        if (!disease.Active && _tick >= disease.ActiveAtTick)
                        {
                            disease.Active = true;
                            var payload = new DiseasePayload(disease.DiseaseId, disease.Source);
                            uint h = _arena.Alloc(payload);
                            _bus.Publish(SimEvent.Broadcast(EventIds.DiseaseContracted, id, disease.Source, Fp32.FromInt(disease.DiseaseId), h));
                        }
                        if (disease.Active)
                        {
                            anyActive = true;
                            if (!disease.StatusApplied && !HasCarrierStatus(id, disease.DiseaseId))
                            {
                                ApplyNeedStatus(id, disease.DiseaseId);
                                disease.StatusApplied = true;
                            }
                        }
                    }
                    if (_world.Has<CompNeeds>(id))
                    {
                        ref CompNeeds needs = ref _world.Get<CompNeeds>(id);
                        needs.Disease = anyActive ? Fp32.One : Fp32.Zero;
                    }
                }
            }

            TickColdExposure();
        }

        /// <summary>连续低温暴露 → 发烧(潜伏 FeverIncubationTicks)。</summary>
        private void TickColdExposure()
        {
            int count = _world.Count<CompNeeds, CompStats>();
            if (count == 0) return;
            EntityId[] entities = new EntityId[count];
            int q = _world.QueryInto<CompNeeds, CompStats>(entities);
            for (int i = 0; i < q; i++)
            {
                EntityId id = entities[i];
                if (!_entityQuery.IsAlive(id)) continue;
                // M3 NPC 简化:不因环境暴露患病(城镇人口稳定;M4 生活系统替换)
                if (_world.Has<CompNpc>(id) && _world.Get<CompNpc>(id).Role != NpcRoles.None) continue;
                // D.2 不病:满级不感染;部分免疫拉长暴露阈值。
                Fp32 diseaseImm = Immunity(id, StatKey.DiseaseImmunity);
                if (diseaseImm.Raw >= Fp32.OneRaw) { _coldExposure.Remove(id); continue; }
                int threshold = (Fp32.FromInt(ColdExposureTicks)
                    * (Fp32.One + Fp32.FromInt(3) * (Fp32.One - diseaseImm))).ToIntRounded();
                if (_diseases.ContainsKey(id)) continue; // 已患病(含潜伏)
                Fp32 bodyTemp = _world.Get<CompNeeds>(id).BodyTemp;
                int exposure = _coldExposure.TryGetValue(id, out int e) ? e : 0;
                if (bodyTemp.Raw <= Fp32.FromInt(2).Raw)
                {
                    exposure++;
                    if (exposure >= threshold && _feverStatusId != 0)
                    {
                        ContractDisease(id, _feverStatusId, default, FeverIncubationTicks);
                        exposure = 0;
                    }
                }
                else
                {
                    exposure = 0;
                }
                if (exposure == 0) _coldExposure.Remove(id);
                else _coldExposure[id] = exposure;
            }
        }

        private bool HasCarrierStatus(EntityId id, ushort statusId)
        {
            if (!_world.Has<CompStatuses>(id)) return false;
            ref CompStatuses statuses = ref _world.Get<CompStatuses>(id);
            return StatusEffectStack.Has(in statuses, statusId);
        }

        /// <summary>篝火保暖:以实体格为中心半径 2 内存在篝火方块 → 固定保暖值。</summary>
        private int NearbyCampfireWarmth(Cell cell)
        {
            for (int dy = -CampfireRadius; dy <= CampfireRadius; dy++)
            {
                for (int dx = -CampfireRadius; dx <= CampfireRadius; dx++)
                {
                    if (_worldQuery.GetBlock(new Cell(cell.X + dx, cell.Y + dy)) == DomainWorld.BlockIds.Campfire)
                        return CampfireWarmth;
                }
            }
            return 0;
        }

        /// <summary>
        /// M2 NPC 住所保暖:NPC 在自家 2 格内视为有房屋庇护(城镇建筑系统 M3 前的最小模型)。
        /// 避免无建筑 NPC 在夜晚被低温环境伤害杀死,稳定城镇人口。
        /// </summary>
        private int NpcHomeWarmth(EntityId id, Cell cell)
        {
            if (!_world.Has<CompNpc>(id)) return 0;
            ref CompNpc npc = ref _world.Get<CompNpc>(id);
            if (npc.Role == NpcRoles.None) return 0;
            var home = new Cell(npc.HomeX, npc.HomeY);
            return GridMath.Chebyshev(cell, home) <= 2 ? 20 : 0;
        }

        /// <summary>庇护:半径 1 格内有玩家建筑(木地板/石砖/篝火)→ 固定保暖。</summary>
        private int NearbyShelterWarmth(Cell cell)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    ushort block = _worldQuery.GetBlock(new Cell(cell.X + dx, cell.Y + dy));
                    if (block == DomainWorld.BlockIds.WoodFloor
                        || block == DomainWorld.BlockIds.PlacedStone
                        || block == DomainWorld.BlockIds.Campfire)
                        return ShelterWarmth;
                }
            }
            return 0;
        }

        // ==================== 内部辅助 ====================

        private void ApplyNeedStatus(EntityId id, ushort statusId)
        {
            if (statusId == 0) return;
            var payload = new StatusApplyPayload(statusId, -1, 1, StatusModes.Apply, default);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Directed(EventIds.StatusApplyRequest, id, default, Fp32.Zero, h));
        }

        private void PublishNeedChanged(EntityId id, byte kind, byte oldBucket, byte newBucket, byte cause)
        {
            if (oldBucket == newBucket) return;
            var payload = new NeedChangedPayload(kind, oldBucket, newBucket, cause);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Broadcast(EventIds.NeedChanged, id, default, Fp32.FromInt(newBucket), h));
        }

        private void PublishCritical(EntityId id, byte kind)
        {
            var payload = new NeedChangedPayload(kind, 0, 0, 0);
            uint h = _arena.Alloc(payload);
            _bus.Publish(SimEvent.Broadcast(EventIds.NeedCritical, id, default, Fp32.FromInt(kind), h));
            if (kind == NeedKinds.Hunger)
                _bus.Publish(SimEvent.Broadcast(EventIds.Starving, id, default, Fp32.Zero, h));
        }

        private void CureAll(EntityId id, EntityId source)
        {
            if (!_diseases.TryGetValue(id, out List<DiseaseInstance>? list) || list.Count == 0) return;
            foreach (DiseaseInstance d in list)
            {
                var payload = new DiseasePayload(d.DiseaseId, source);
                uint h = _arena.Alloc(payload);
                _bus.Publish(SimEvent.Broadcast(EventIds.DiseaseCured, id, source, Fp32.FromInt(d.DiseaseId), h));
                // 移除疾病承载状态
                var remove = new StatusApplyPayload(d.DiseaseId, 0, 0, StatusModes.Remove, source);
                uint rh = _arena.Alloc(remove);
                _bus.Publish(SimEvent.Directed(EventIds.StatusApplyRequest, id, source, Fp32.Zero, rh));
            }
            _diseases.Remove(id);
        }

        /// <summary>0..1 → 整数百分比桶(0-100)。</summary>
        private static byte Bucket(Fp32 value)
        {
            int b = (value * Fp32.FromInt(100)).ToIntFloor();
            return (byte)Math.Clamp(b, 0, 100);
        }

        // ==================== ISurvivalQuery 实现 ====================

        public ref readonly CompNeeds GetNeeds(EntityId id) => ref _world.Get<CompNeeds>(id);

        public Fp32 AmbientTemperature(EntityId id)
        {
            if (!_world.Has<CompPosition>(id)) return Fp32.FromInt(20);
            Cell cell = _world.Get<CompPosition>(id).Cell;
            Fp32 ambient = _worldQuery.AmbientTemperature(cell);
            int warmth = _itemQuery.WarmthOf(id) + NearbyCampfireWarmth(cell) + NearbyShelterWarmth(cell);
            return warmth != 0 ? ambient + Fp32.FromInt(warmth) : ambient;
        }

        public bool HasDisease(EntityId id, ushort diseaseId)
        {
            if (!_diseases.TryGetValue(id, out List<DiseaseInstance>? list)) return false;
            for (int i = 0; i < list.Count; i++)
                if (list[i].DiseaseId == diseaseId && list[i].Active) return true;
            return false;
        }

        /// <summary>
        /// 感染疾病(M1):incubationTicks &gt; 0 先潜伏(到期发 0x13A 并施加承载状态);
        /// 0 = 立即发病。已感染同一疾病 = 忽略。
        /// </summary>
        public void ContractDisease(EntityId id, ushort diseaseId, EntityId source, int incubationTicks = 0)
        {
            if (!_entityQuery.IsAlive(id)) return;
            if (!_diseases.TryGetValue(id, out List<DiseaseInstance>? list))
            {
                list = new List<DiseaseInstance>(2);
                _diseases.Add(id, list);
            }
            for (int i = 0; i < list.Count; i++)
                if (list[i].DiseaseId == diseaseId) return; // 已感染
            bool active = incubationTicks <= 0;
            list.Add(new DiseaseInstance
            {
                DiseaseId = diseaseId,
                Active = active,
                ActiveAtTick = _tick + (ulong)Math.Max(0, incubationTicks),
                StatusApplied = false,
                Source = source,
            });
            if (active)
            {
                ApplyNeedStatus(id, diseaseId);
                list[list.Count - 1].StatusApplied = true;
                var payload = new DiseasePayload(diseaseId, source);
                uint h = _arena.Alloc(payload);
                _bus.Publish(SimEvent.Broadcast(EventIds.DiseaseContracted, id, source, Fp32.FromInt(diseaseId), h));
            }
        }
    }
}
