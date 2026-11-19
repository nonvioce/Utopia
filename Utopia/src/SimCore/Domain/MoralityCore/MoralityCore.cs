using System;
using System.Collections.Generic;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.World;
using DomainEntity = SimCore.Domain.EntityCore;
using System.Text.Json.Nodes;
using SimCore.Save;

namespace SimCore.Domain.MoralityCore
{
    /// <summary>道德状态枚举(04 §4.10 阈值状态机:正常→警惕→敌视→通缉)。</summary>
    public enum MoralityState : byte
    {
        /// <summary>正常(道德 ≥ 0)。</summary>
        Normal = 0,
        /// <summary>警惕(小恶)。</summary>
        Wary = 1,
        /// <summary>敌视(道德过低)。</summary>
        Hostile = 2,
        /// <summary>通缉(重大恶行)。</summary>
        Wanted = 3,
    }

    /// <summary>道德查询接口(04 §4.10):道德值/状态/敌视关系只读视图。</summary>
    public interface IMoralityQuery
    {
        /// <summary>道德值(-1000..1000)。</summary>
        int Morality(EntityId id);

        /// <summary>道德状态。</summary>
        MoralityState State(EntityId id);

        /// <summary>是否互相敌视(第一版:任一为通缉即敌视)。</summary>
        bool IsHostile(EntityId a, EntityId b);

        /// <summary>实体对派系的声望(M4;无记录 = 派系默认值)。</summary>
        int FactionReputation(EntityId id, ushort factionRef);

        /// <summary>实体是否被派系敌视(声望 ≤ 派系敌视阈值;未知派系 = false)。</summary>
        bool IsFactionHostile(EntityId id, ushort factionRef);
    }

    /// <summary>
    /// MoralityCore(04 §4.10):行为道德结算、阈值状态机、通缉/阵营后果、道德恢复。
    ///
    /// <para><b>顺位 10</b>(Economy 之后):每游戏日对低于基线的小恶按固定步长向 0 回移
    /// (内容设计三节"小恶随时间流逝缓慢衰减");做好事即时回涨。</para>
    ///
    /// <para><b>计分入口唯一</b>:0x180 ActReportRequest(偷窃/破坏/杀 NPC/养殖人形/帮助/捐赠);
    /// delta 按行为表(05 morality 表;未定义行为 = 拒绝)。</para>
    ///
    /// <para><b>阈值</b>(第一版常量):道德 ≥ 0 正常;-1..-200 警惕;-201..-500 敌视;
    /// &lt;-500 通缉。跨阈值发 0x188 + 0x189/0x18A。</para>
    /// </summary>
    public sealed class MoralityCore : IMoralityQuery, ISaveSource
    {
        // ==================== 第一版阈值常量(后置内容表) ====================

        /// <summary>警惕阈值(道德低于此进入警惕)。</summary>
        public const int WaryThreshold = 0;

        /// <summary>敌视阈值。</summary>
        public const int HostileThreshold = -200;

        /// <summary>通缉阈值。</summary>
        public const int WantedThreshold = -500;

        /// <summary>小恶每日回移步长(向 0 回移)。</summary>
        public const int DailyDecay = 10;

        /// <summary>道德值域。</summary>
        public const int MoralityMin = -1000;

        /// <summary>道德值域上限。</summary>
        public const int MoralityMax = 1000;

        // ==================== 依赖 ====================

        private readonly IWorld _world;
        private readonly IEventBus _bus;
        private readonly TickArena _arena;
        private readonly IContent _content;
        private readonly DomainEntity.IEntityQuery _entityQuery;

        /// <summary>行为冷却表:(actor, actType) → 冷却到期 tick(第一版:除捐赠外无冷却)。</summary>
        private readonly Dictionary<(EntityId, ushort), ulong> _actCooldowns = new Dictionary<(EntityId, ushort), ulong>();

        /// <summary>派系声望:owner → (factionRef → reputation)。M4;无数据 = 空表。</summary>
        private readonly Dictionary<EntityId, Dictionary<ushort, int>> _factionReputation =
            new Dictionary<EntityId, Dictionary<ushort, int>>();

        private ulong _tick;

        public MoralityCore(IWorld world, IEventBus bus, TickArena arena, IContent content,
            DomainEntity.IEntityQuery entityQuery)
        {
            _world = world;
            _bus = bus;
            _arena = arena;
            _content = content;
            _entityQuery = entityQuery;
        }

        /// <summary>每 tick 起始由 SimEngine 调用(时钟口径)。</summary>
        public void BeginTick(ulong tick) => _tick = tick;

        // ==================== 请求处理(0x180,唯一计分入口) ====================

        /// <summary>
        /// 0x180 ActReportRequest:行为表 delta(未定义 = 拒绝)→ 应用( clamp[-1000,1000])
        /// → 0x188;跨阈值 → 0x189/0x18A。
        /// </summary>
        public void OnActReportRequest(in SimEvent ev)
        {
            EntityId actor = ev.Target;
            var payload = _arena.GetRef<ActReportPayload>(ev.Payload);
            ApplyAct(actor, payload.ActType, ev.Source);
        }

        /// <summary>
        /// 唯一计分实现(0x180 与 0x109 归因共用):行为表 delta → clamp → 0x188 → 跨阈值 0x189/0x18A。
        /// 0x109 直接调用本方法而不是再发 0x180,避免事件深度 4 导致 MoralityChanged 被守卫丢弃。
        /// </summary>
        private void ApplyAct(EntityId actor, ushort actType, EntityId source)
        {
            if (!_entityQuery.IsAlive(actor) || !_world.Has<CompMorality>(actor)) return;

            int delta = _content.MoralityDeltaOf(actType);
            if (delta == 0)
            {
                SimLog.Debug($"0x180 拒绝:行为类型 {actType} 未定义");
                return;
            }

            // 冷却检查(第一版:恒无冷却,扩展位)
            ref CompMorality morality = ref _world.Get<CompMorality>(actor);
            int old = morality.Morality;
            MoralityState oldState = StateOf(old);
            int next = Math.Clamp(old + delta, MoralityMin, MoralityMax);
            morality.Morality = next;
            MoralityState newState = StateOf(next);
            morality.Flags = (ushort)newState;

            var info = new MoralityInfoPayload(old, next, actType);
            uint h = _arena.Alloc(info);
            _bus.Publish(SimEvent.Broadcast(EventIds.MoralityChanged, actor, source, Fp32.FromInt(next), h));

            PublishStateChange(actor, oldState, newState, source);

            // M4:按派系表配置的行为增量更新声望(无派系数据 = 无操作)。
            ApplyFactionAct(actor, actType);
        }

        /// <summary>跨道德阈值时发 0x189(通缉)/0x18A(派系敌视);行为计分与每日衰减共用。</summary>
        private void PublishStateChange(EntityId actor, MoralityState oldState, MoralityState newState, EntityId source)
        {
            if (newState == oldState) return;
            if (newState == MoralityState.Wanted)
            {
                int morality = Morality(actor);
                var bounty = new BountyPayload(actor, Math.Abs(morality));
                uint bh = _arena.Alloc(bounty);
                _bus.Publish(SimEvent.Broadcast(EventIds.BountyMarked, actor, source, Fp32.FromInt(Math.Abs(morality)), bh));
            }
            var faction = new FactionPayload(0, 0, newState == MoralityState.Hostile || newState == MoralityState.Wanted);
            uint fh = _arena.Alloc(faction);
            _bus.Publish(SimEvent.Broadcast(EventIds.FactionHostilityChanged, actor, source, Fp32.FromInt((byte)newState), fh));
        }

        /// <summary>0x180/M4:把行为增量应用到所有配置了该行为的派系声望。</summary>
        private void ApplyFactionAct(EntityId actor, ushort actType)
        {
            for (ushort h = 1; h <= _content.FactionCount; h++)
            {
                if (!_content.TryGetFaction(h, out FactionDto faction)) continue;
                int delta = 0;
                for (int i = 0; i < faction.ActDeltas.Length; i++)
                    if (faction.ActDeltas[i].ActType == actType) delta += faction.ActDeltas[i].Delta;
                if (delta != 0) AdjustFactionReputation(actor, h, delta);
            }
        }

        /// <summary>调整派系声望(公开:赎罪/调试/未来捐赠 UI);跨敌视阈值发 0x18A。</summary>
        public bool AdjustFactionReputation(EntityId id, ushort factionRef, int delta)
        {
            if (!_content.TryGetFaction(factionRef, out FactionDto faction)) return false;
            int old = FactionReputation(id, factionRef);
            int next = Math.Clamp(old + delta, MoralityMin, MoralityMax);
            if (next == old) return false;
            if (!_factionReputation.TryGetValue(id, out Dictionary<ushort, int>? map))
                _factionReputation[id] = map = new Dictionary<ushort, int>();
            map[factionRef] = next;

            bool oldHostile = old <= faction.HostileThreshold;
            bool newHostile = next <= faction.HostileThreshold;
            if (oldHostile != newHostile)
            {
                var payload = new FactionPayload(factionRef, 0, newHostile);
                uint h = _arena.Alloc(payload);
                _bus.Publish(SimEvent.Broadcast(EventIds.FactionHostilityChanged, id, default,
                    Fp32.FromInt(next), h));
            }
            return true;
        }

        public int FactionReputation(EntityId id, ushort factionRef)
        {
            if (_factionReputation.TryGetValue(id, out Dictionary<ushort, int>? map)
                && map.TryGetValue(factionRef, out int rep))
                return rep;
            return _content.TryGetFaction(factionRef, out FactionDto faction) ? faction.DefaultReputation : 0;
        }

        public bool IsFactionHostile(EntityId id, ushort factionRef)
        {
            if (!_content.TryGetFaction(factionRef, out FactionDto faction)) return false;
            return FactionReputation(id, factionRef) <= faction.HostileThreshold;
        }

        /// <summary>
        /// 0x109 订阅(M2):杀死 NPC → 直接调用唯一计分实现(act=kill_npc)。
        /// 野生怪物/玩家死亡不扣道德;归因核对由本域统一处理,避免各域重复计分。
        /// </summary>
        public void OnEntityDied(in SimEvent ev)
        {
            EntityId victim = ev.Target;
            EntityId killer = ev.Source;
            if (!killer.IsValid || killer == victim) return;
            if (!_world.Has<CompNpc>(victim) || _world.Get<CompNpc>(victim).Role == NpcRoles.None) return;
            ApplyAct(killer, ActTypes.KillNpc, killer);
        }

        // ==================== tick 逻辑(顺位 10,02 §2.8) ====================

        /// <summary>每游戏日:小恶(道德 &lt; 0)按步长向 0 回移;做好事即时回涨(0x180 处理)。</summary>
        public void Tick()
        {
            if (_tick == 0 || _tick % (ulong)SimClock.TicksPerDay != 0) return;
            int count = _world.Count<CompMorality, CompStats>();
            if (count == 0) return;
            EntityId[] entities = new EntityId[count];
            int q = _world.QueryInto<CompMorality, CompStats>(entities);
            for (int i = 0; i < q; i++)
            {
                EntityId id = entities[i];
                ref CompMorality morality = ref _world.Get<CompMorality>(id);
                if (morality.Morality >= 0) continue;
                int old = morality.Morality;
                MoralityState oldState = StateOf(old);
                morality.Morality = Math.Min(0, old + DailyDecay);
                MoralityState newState = StateOf(morality.Morality);
                morality.Flags = (ushort)newState;
                if (morality.Morality != old)
                {
                    var info = new MoralityInfoPayload(old, morality.Morality, 0);
                    uint h = _arena.Alloc(info);
                    _bus.Publish(SimEvent.Broadcast(EventIds.MoralityChanged, id, default, Fp32.FromInt(morality.Morality), h));
                }
                // 每日回移也可能跨阈值(通缉/敌视→警惕),必须撤销过期状态。
                PublishStateChange(id, oldState, newState, default);
            }
        }

        // ==================== 内部辅助 ====================

        private static MoralityState StateOf(int morality)
        {
            if (morality < WantedThreshold) return MoralityState.Wanted;
            if (morality < HostileThreshold) return MoralityState.Hostile;
            if (morality < WaryThreshold) return MoralityState.Wary;
            return MoralityState.Normal;
        }

        // ==================== IMoralityQuery 实现 ====================

        public int Morality(EntityId id)
        {
            return _world.Has<CompMorality>(id) ? _world.Get<CompMorality>(id).Morality : 0;
        }

        public MoralityState State(EntityId id) => StateOf(Morality(id));

        public bool IsHostile(EntityId a, EntityId b)
        {
            return State(a) == MoralityState.Wanted || State(b) == MoralityState.Wanted;
        }

        // ==================== ISaveSource(06 §6.9:道德值) ====================

        /// <summary>写出:各实体道德值(CompMorality 组件快照)。</summary>
        public void WriteSave(SaveWriter w)
        {
            JsonObject s = w.Section("morality");
            int count = _world.Count<CompMorality, CompStats>();
            if (count > 0)
            {
                EntityId[] entities = new EntityId[count];
                int q = _world.QueryInto<CompMorality, CompStats>(entities);
                for (int i = 0; i < q; i++)
                {
                    ref CompMorality m = ref _world.Get<CompMorality>(entities[i]);
                    s[entities[i].Value.ToString()] = m.Morality;
                }
            }

            // M4 派系声望:嵌套对象(不与旧档的 entity→int 结构冲突)。
            if (_factionReputation.Count > 0)
            {
                var factionObj = new JsonObject();
                foreach (KeyValuePair<EntityId, Dictionary<ushort, int>> kv in _factionReputation)
                {
                    var perEntity = new JsonObject();
                    foreach (KeyValuePair<ushort, int> e in kv.Value)
                        perEntity[e.Key.ToString()] = e.Value;
                    factionObj[kv.Key.Value.ToString()] = perEntity;
                }
                s["factions"] = factionObj;
            }
        }

        /// <summary>读回:恢复道德值与派系声望(实体由开档流程装配)。</summary>
        public void LoadSave(SaveReader r)
        {
            _factionReputation.Clear();
            JsonObject? s = r.Section("morality");
            if (s == null) return;
            foreach (KeyValuePair<string, JsonNode?> kv in s)
            {
                if (kv.Key == "factions" && kv.Value is JsonObject factions)
                {
                    foreach (KeyValuePair<string, JsonNode?> entityNode in factions)
                    {
                        if (entityNode.Value is not JsonObject perEntity) continue;
                        var map = new Dictionary<ushort, int>();
                        foreach (KeyValuePair<string, JsonNode?> repNode in perEntity)
                        {
                            if (repNode.Value is JsonValue rv)
                                map[ushort.Parse(repNode.Key)] = rv.GetValue<int>();
                        }
                        _factionReputation[new EntityId(uint.Parse(entityNode.Key))] = map;
                    }
                    continue;
                }
                if (kv.Value is not JsonValue v) continue;
                EntityId id = new EntityId(uint.Parse(kv.Key));
                if (!_world.Has<CompMorality>(id)) continue;
                ref CompMorality morality = ref _world.Get<CompMorality>(id);
                int value = Math.Clamp(v.GetValue<int>(), MoralityMin, MoralityMax);
                morality.Morality = value;
                morality.Flags = (ushort)StateOf(value); // 读档必须让状态位与数值一致
            }
        }
    }

    /// <summary>0x188 MoralityChanged 载荷(04 §4.10)。</summary>
    public readonly struct MoralityInfoPayload
    {
        public readonly int Old;
        public readonly int New;
        public readonly ushort ActType;

        public MoralityInfoPayload(int old, int @new, ushort actType)
        {
            Old = old;
            New = @new;
            ActType = actType;
        }
    }

    /// <summary>0x189 BountyMarked 载荷(04 §4.10)。</summary>
    public readonly struct BountyPayload
    {
        public readonly EntityId Actor;
        public readonly int Level;

        public BountyPayload(EntityId actor, int level)
        {
            Actor = actor;
            Level = level;
        }
    }

    /// <summary>0x18A FactionHostilityChanged 载荷(04 §4.10)。</summary>
    public readonly struct FactionPayload
    {
        public readonly ushort FactionA;
        public readonly ushort FactionB;
        public readonly bool Hostile;

        public FactionPayload(ushort factionA, ushort factionB, bool hostile)
        {
            FactionA = factionA;
            FactionB = factionB;
            Hostile = hostile;
        }
    }
}
