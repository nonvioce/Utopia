using System;
using System.Collections.Generic;
using SimCore.Content;
using SimCore.Infra;

namespace SimCore.Mech
{
    /// <summary>
    /// 被动查询接口(03 §3.8 补充定义,实现为具体查询方法):
    /// 域模块适配 IWorld/自身数据提供的只读视图,TriggerDispatcher 凭此求值条件 DSL。
    /// 全部方法只读、确定性;实现方由 EntityCore/WorldCore/CombatCore 在装配期注入。
    /// </summary>
    public interface IPassiveQuery
    {
        /// <summary>血量百分比(0..1)。</summary>
        Fp32 HpPct(EntityId id);

        /// <summary>蓝量百分比(0..1)。</summary>
        Fp32 MpPct(EntityId id);

        /// <summary>实体格坐标。</summary>
        Cell Position(EntityId id);

        /// <summary>是否持有状态。</summary>
        bool HasStatus(EntityId id, ushort statusId);

        /// <summary>状态总层数。</summary>
        int StatusStacks(EntityId id, ushort statusId);

        /// <summary>种族句柄(0 = 无)。</summary>
        ushort RaceOf(EntityId id);

        /// <summary>职业句柄(0 = 无)。</summary>
        ushort ClassOf(EntityId id);

        /// <summary>阵营句柄(0 = 无)。</summary>
        ushort FactionOf(EntityId id);

        /// <summary>指定技能冷却就绪(CompSkills.ReadyTick 口径)。</summary>
        bool CooldownReady(EntityId id, ushort skillRef);

        /// <summary>自上次周期扫描以来是否移动过(on_move 触发点)。</summary>
        bool MovedSinceLastScan(EntityId id);

        /// <summary>当前昼夜相位(0-3)。</summary>
        int TimeOfDayPhase { get; }

        /// <summary>当前季节(0-3)。</summary>
        int Season { get; }
    }

    /// <summary>
    /// TriggerDispatcher:被动订阅倒排索引,按(优先级, ID)固定序派发事件与周期扫描(03 §3.8)。
    ///
    /// <para><b>索引</b>:Dictionary&lt;EntityId, PassiveSubs&gt;(只查不迭代);PassiveSubs =
    /// 16 个触发点槽 × 被动引用数组;CompPassives 已按(优先级, ID)排序,Rebuild 保序分组不重排。
    /// 另维护按 entityIndex 升序的 _periodic 数组(仅 on_tick/on_move 订阅者),供分桶扫描。</para>
    ///
    /// <para><b>维护</b>:收到 0x10F PassiveChanged(EntityCore 发出)→ Rebuild 该实体;
    /// Despawn → Remove。索引只存 passiveRef,不存实体数据副本。</para>
    ///
    /// <para><b>派发主体规则</b>(01 §1.7):on_hit/on_kill/on_cast 取 Source,其余取 Target;
    /// Target=0 时取 Source;两者皆 0 跳过。</para>
    ///
    /// <para><b>周期扫描</b>(T-06):on_tick/on_move 不走事件;PeriodicScan 在系统序列末尾调用,
    /// K=10,桶 = entityIndex%10,每 tick 只扫 tick%10 桶;on_move 仅当 MovedSinceLastScan。
    /// stat_mod 静态被动不进索引,由 EntityCore 编译进修饰器栈。</para>
    ///
    /// <para><b>递归</b>:由 EventBus 全局 Depth 守卫(>3 丢弃),派发器不另设计数。</para>
    /// </summary>
    public sealed class TriggerDispatcher
    {
        /// <summary>周期扫描间隔 K(tick,03 §3.8 / 08 §8.2 降级阶梯可调)。</summary>
        public const int PeriodicInterval = 10;

        private readonly EffectRegistry _registry;

        /// <summary>实体 → 被动订阅(只查不迭代)。</summary>
        private readonly Dictionary<EntityId, PassiveSubs> _index = new Dictionary<EntityId, PassiveSubs>();

        /// <summary>周期订阅者(entityIndex 升序,仅 on_tick/on_move 订阅者)。</summary>
        private readonly List<EntityId> _periodic = new List<EntityId>();

        /// <summary>无订阅者的事件数(诊断:事件洪泛观察)。</summary>
        public int NoSubscriberCount { get; private set; }

        private readonly IContent _content;

        public TriggerDispatcher(EffectRegistry registry, IContent content)
        {
            _registry = registry;
            _content = content;
        }

        // ==================== 索引维护 ====================

        /// <summary>
        /// 重建实体订阅:passiveRefs 已按(优先级, ID)排序,按触发点保序分组;
        /// stat_mod 跳过(不进索引);周期性订阅者同步 _periodic(按 entityIndex 升序插入)。
        /// </summary>
        public void Rebuild(EntityId id, ReadOnlySpan<uint> passiveRefs, ReadOnlySpan<byte> levels, in IContent content)
        {
            Remove(id); // 先摘旧订阅(幂等)

            var subs = new PassiveSubs();
            bool hasPeriodic = false;
            for (int i = 0; i < passiveRefs.Length; i++)
            {
                if (passiveRefs[i] == 0 || passiveRefs[i] > ushort.MaxValue) continue;
                if (!content.TryGetSkill((ushort)passiveRefs[i], out SkillDto dto)) continue;
                if (dto.Kind == SkillKind.Active) continue;
                if (dto.Trigger == TriggerPoint.StatMod) continue; // 静态被动:修饰器栈路径
                byte level = i < levels.Length ? levels[i] : (byte)1;
                subs.Add(dto.Trigger, passiveRefs[i], level);
                if (dto.Trigger == TriggerPoint.OnTick || dto.Trigger == TriggerPoint.OnMove)
                    hasPeriodic = true;
            }

            if (subs.IsEmpty) return; // 无可索引被动(stat_mod 全跳过):不进索引
            _index.Add(id, subs);

            if (hasPeriodic)
                InsertPeriodicSorted(id); // 按 entityIndex 升序二分插入
        }

        /// <summary>移除实体订阅(Despawn/重建前调用,幂等)。</summary>
        /// <summary>清空全部订阅(读档重建前调用;M1)。</summary>
        public void Clear()
        {
            _index.Clear();
            _periodic.Clear();
        }

        public void Remove(EntityId id)
        {
            _index.Remove(id);
            int pos = _periodic.BinarySearch(id, EntityIndexComparer.Instance);
            if (pos >= 0) _periodic.RemoveAt(pos);
        }

        // ==================== 事件派发 ====================

        /// <summary>
        /// 事件 → 触发点派发(03 §3.8):返回执行的效果数(无订阅/无映射返回 0)。
        /// 条件按行序求值(短路),random_p 只在被求值到时消耗 rng;
        /// 效果按(优先级, ID)固定序执行。
        /// </summary>
        public int Dispatch(in SimEvent ev, ref RngStream rng, IRequestSink sink, in IPassiveQuery query)
        {
            TriggerPoint? trigger = TriggerMap.Of(ev.Type);
            if (trigger == null) return 0;

            // 派发主体:on_hit/on_kill/on_cast 取 Source,其余取 Target;Target=0 取 Source;皆 0 跳过
            EntityId subject = IsActorTrigger(trigger.Value) ? ev.Source : ev.Target;
            if (!subject.IsValid) subject = ev.Source;
            if (!subject.IsValid) return 0;

            if (!_index.TryGetValue(subject, out PassiveSubs? subs))
            {
                NoSubscriberCount++;
                return 0;
            }

            ReadOnlySpan<uint> refs = subs.ByTrigger((int)trigger.Value);
            ReadOnlySpan<byte> levels = subs.LevelsByTrigger((int)trigger.Value);
            if (refs.Length == 0) return 0;

            // 效果目标:事件受事实体优先,否则回落到被动持有者自身
            EntityId effectTarget = ev.Target.IsValid ? ev.Target : subject;
            // 距离条件的另一方:actor 触发点是 Target,其余触发点是 Source。
            EntityId distanceRef = IsActorTrigger(trigger.Value) ? ev.Target : ev.Source;

            int executed = 0;
            for (int i = 0; i < refs.Length; i++)
            {
                if (!contentLookup(refs[i], out SkillDto dto)) continue;
                if (!EvalConditions(in dto, subject, in ev, distanceRef, in query, ref rng)) continue;
                ExecuteEffects(in dto, i < levels.Length ? levels[i] : (byte)1, subject, effectTarget, ev.Value, ref rng, sink);
                executed++;
            }
            return executed;
        }

        // ==================== 周期扫描(T-06) ====================

        /// <summary>
        /// on_tick/on_move 分桶扫描:每 K=10 tick 一轮,每 tick 只扫 entityIndex%10 == tick%10 的桶
        /// (每实体恰好每 10 tick 扫 1 次);on_move 仅当 MovedSinceLastScan。
        /// rng:M0 共享世界被动流(worldSeed.Fork(Passive)),per-entity 流随被动铺量引入(M2)。
        /// </summary>
        public int PeriodicScan(ulong tick, in IPassiveQuery query, ref RngStream rng, IRequestSink sink)
        {
            int bucket = (int)(tick % PeriodicInterval);
            int executed = 0;

            for (int i = 0; i < _periodic.Count; i++)
            {
                EntityId id = _periodic[i];
                if (id.Index % PeriodicInterval != bucket) continue;
                if (!_index.TryGetValue(id, out PassiveSubs? subs)) continue;

                // on_tick
                ReadOnlySpan<uint> tickRefs = subs.ByTrigger((int)TriggerPoint.OnTick);
                ReadOnlySpan<byte> tickLevels = subs.LevelsByTrigger((int)TriggerPoint.OnTick);
                for (int t = 0; t < tickRefs.Length; t++)
                {
                    if (!contentLookup(tickRefs[t], out SkillDto dto)) continue;
                    if (!EvalConditions(in dto, id, default, default, in query, ref rng)) continue;
                    ExecuteEffects(in dto, t < tickLevels.Length ? tickLevels[t] : (byte)1,
                        id, id, default, ref rng, sink);
                    executed++;
                }

                // on_move:仅当本周期移动过
                ReadOnlySpan<uint> moveRefs = subs.ByTrigger((int)TriggerPoint.OnMove);
                ReadOnlySpan<byte> moveLevels = subs.LevelsByTrigger((int)TriggerPoint.OnMove);
                if (moveRefs.Length > 0 && query.MovedSinceLastScan(id))
                {
                    for (int m = 0; m < moveRefs.Length; m++)
                    {
                        if (!contentLookup(moveRefs[m], out SkillDto dto)) continue;
                        if (!EvalConditions(in dto, id, default, default, in query, ref rng)) continue;
                        ExecuteEffects(in dto, m < moveLevels.Length ? moveLevels[m] : (byte)1,
                            id, id, default, ref rng, sink);
                        executed++;
                    }
                }
            }
            return executed;
        }

        // ==================== 条件求值 ====================

        /// <summary>行序短路求值条件 DSL(05 passives.conditions,14 个 op)。</summary>
        private static bool EvalConditions(in SkillDto dto, EntityId subject, in SimEvent ev,
            EntityId distanceRef, in IPassiveQuery query, ref RngStream rng)
        {
            if (dto.Conditions == null) return true;
            for (int i = 0; i < dto.Conditions.Length; i++)
            {
                ConditionSpec c = dto.Conditions[i];
                Fp32 hundred = Fp32.FromInt(100);
                switch (c.Op)
                {
                    case ConditionOp.HpPctLt:
                        if (!(query.HpPct(subject) < c.Value / hundred)) return false;
                        break;
                    case ConditionOp.HpPctGt:
                        if (!(query.HpPct(subject) > c.Value / hundred)) return false;
                        break;
                    case ConditionOp.MpPctLt:
                        if (!(query.MpPct(subject) < c.Value / hundred)) return false;
                        break;
                    case ConditionOp.MpPctGt:
                        if (!(query.MpPct(subject) > c.Value / hundred)) return false;
                        break;
                    case ConditionOp.DistanceLt:
                        // 距离基准 = 事件的"另一方":actor 触发点(subject=Source)取 Target,
                        // 其余触发点(subject=Target)取 Source。周期扫描没有另一方 → 条件不成立。
                        if (!distanceRef.IsValid) return false;
                        if (!(GridMath.Chebyshev(query.Position(subject), query.Position(distanceRef)) < c.Value.ToIntRounded())) return false;
                        break;
                    case ConditionOp.RandomP:
                    {
                        // 概率条件:只在被求值到时消耗 rng(03 §3.8)
                        Fp32 p = Fp32.Clamp(c.Value, Fp32.Zero, Fp32.One);
                        int threshold = (p.Raw * 10000) >> Fp32.FractionBits;
                        if (rng.NextInt(0, 10000) >= threshold) return false;
                        break;
                    }
                    case ConditionOp.HasStatus:
                        if (!query.HasStatus(subject, c.RefId)) return false;
                        break;
                    case ConditionOp.StatusStacks:
                        if (query.StatusStacks(subject, c.RefId) < c.Value.ToIntRounded()) return false;
                        break;
                    case ConditionOp.IsRace:
                        if (query.RaceOf(subject) != c.RefId) return false;
                        break;
                    case ConditionOp.IsClass:
                        if (query.ClassOf(subject) != c.RefId) return false;
                        break;
                    case ConditionOp.IsFaction:
                        if (query.FactionOf(subject) != c.RefId) return false;
                        break;
                    case ConditionOp.CooldownReady:
                        if (!query.CooldownReady(subject, c.RefId)) return false;
                        break;
                    case ConditionOp.TimeOfDay:
                        if (query.TimeOfDayPhase != c.Value.ToIntRounded()) return false;
                        break;
                    case ConditionOp.Season:
                        if (query.Season != c.Value.ToIntRounded()) return false;
                        break;
                    default:
                        throw new SimException($"未知条件 op:{c.Op}(ContentDB 校验应在启动期拦截)");
                }
            }
            return true;
        }

        // ==================== 效果执行 ====================

        private void ExecuteEffects(in SkillDto dto, byte level, EntityId actor, EntityId target,
            Fp32 value, ref RngStream rng, IRequestSink sink)
        {
            var ctx = new EffectContext
            {
                Actor = actor,
                Target = target,
                Value = value,
                Rng = ref rng,
                Depth = 0,
                Sink = sink,
                SkillRef = dto.Id,
            };
            Fp32 factor = dto.LevelFactor(level);
            for (int i = 0; i < dto.Effects.Length; i++)
            {
                EffectSpec scaled = SkillScaling.Scale(in dto.Effects[i], factor);
                _registry.Execute(ref ctx, in scaled);
            }
        }

        // ==================== 内部 ====================

        private bool contentLookup(uint refId, out SkillDto dto)
        {
            // content 为构造期注入的只读快照;统一技能表包含被动
            dto = default;
            if (refId == 0 || refId > ushort.MaxValue || !_content.TryGetSkill((ushort)refId, out dto))
            {
                SimLog.Warn($"TriggerDispatcher 引用未知技能:{refId}(热重载竞态?)");
                return false;
            }
            return true;
        }

        /// <summary>施动者型触发点(on_hit/on_kill/on_cast 取 Source 为主体的三个)。</summary>
        private static bool IsActorTrigger(TriggerPoint trigger) =>
            trigger == TriggerPoint.OnHit || trigger == TriggerPoint.OnKill || trigger == TriggerPoint.OnCast;

        /// <summary>按 entityIndex 升序二分插入 _periodic(确定性;防重复插入)。</summary>
        private void InsertPeriodicSorted(EntityId id)
        {
            int pos = _periodic.BinarySearch(id, EntityIndexComparer.Instance);
            if (pos >= 0) return; // 已在
            _periodic.Insert(~pos, id);
        }

        private sealed class EntityIndexComparer : IComparer<EntityId>
        {
            public static readonly EntityIndexComparer Instance = new EntityIndexComparer();
            public int Compare(EntityId x, EntityId y) => x.Index.CompareTo(y.Index);
        }

        /// <summary>单实体订阅:16 触发点槽 × 被动引用数组(按(优先级, ID)保序)。</summary>
        private sealed class PassiveSubs
        {
            private readonly uint[]?[] _byTrigger = new uint[]?[16];
            private readonly byte[]?[] _levelsByTrigger = new byte[]?[16];
            private bool _empty = true;

            public bool IsEmpty => _empty;

            public void Add(TriggerPoint trigger, uint passiveRef, byte level)
            {
                int slot = (int)trigger;
                Append(ref _byTrigger[slot], passiveRef);
                Append(ref _levelsByTrigger[slot], level == 0 ? (byte)1 : level);
                _empty = false;
            }

            private static void Append<T>(ref T[]? array, T value)
            {
                if (array == null)
                {
                    array = new[] { value };
                    return;
                }
                T[] next = new T[array.Length + 1];
                Array.Copy(array, next, array.Length);
                next[array.Length] = value;
                array = next;
            }

            public ReadOnlySpan<uint> ByTrigger(int triggerIndex)
            {
                uint[]? list = _byTrigger[triggerIndex];
                return list == null ? ReadOnlySpan<uint>.Empty : list;
            }

            public ReadOnlySpan<byte> LevelsByTrigger(int triggerIndex)
            {
                byte[]? list = _levelsByTrigger[triggerIndex];
                return list == null ? ReadOnlySpan<byte>.Empty : list;
            }
        }

        /// <summary>事件类型 → 触发点映射(01 §1.7 触发点映射表)。</summary>
        private static class TriggerMap
        {
            public static TriggerPoint? Of(ushort eventType) => eventType switch
            {
                EventIds.EntityDamaged => TriggerPoint.OnDamaged,
                EventIds.Hit => TriggerPoint.OnHit,
                EventIds.Kill => TriggerPoint.OnKill,
                EventIds.EntityDied => TriggerPoint.OnDeath,
                EventIds.SkillCast => TriggerPoint.OnCast,
                EventIds.EntitySpawned => TriggerPoint.OnSpawn,
                EventIds.StatusApplied => TriggerPoint.OnStatusApplied,
                EventIds.StatusRemoved => TriggerPoint.OnStatusRemoved,
                EventIds.NeedChanged => TriggerPoint.OnEat, // on_eat → 0x138
                EventIds.OffspringBorn => TriggerPoint.OnBreed, // on_breed → 0x158
                EventIds.CropHarvested => TriggerPoint.OnHarvest, // on_harvest → 0x14A
                EventIds.TradeCompleted => TriggerPoint.OnTrade, // on_trade → 0x178
                EventIds.LevelUp => TriggerPoint.OnLevelUp,
                _ => null,
            };
        }
    }
}
