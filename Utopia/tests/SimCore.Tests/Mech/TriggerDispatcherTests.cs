using System;
using System.Collections.Generic;
using System.Diagnostics;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using Xunit;

namespace SimCore.Tests.Mech
{
    /// <summary>
    /// TriggerDispatcher(03 §3.8):16 个触发点映射、14 个条件 op、周期扫描分桶、索引维护。
    /// </summary>
    [Collection("PerfSerial")]
    public class TriggerDispatcherTests
    {
        private sealed class CountingSink : IRequestSink
        {
            public readonly TickArena Arena = new TickArena();
            public int Count;

            public uint Alloc<T>(in T payload) where T : unmanaged => Arena.Alloc(payload);
            public void Send(in SimEvent ev) => Count++;
        }

        /// <summary>只实现技能/被动查询;其余接口为 NotSupported(派发器不会调用)。</summary>
        private sealed class FakeContent : IContent
        {
            public readonly Dictionary<uint, PassiveDto> Passives = new Dictionary<uint, PassiveDto>();

            public bool TryGetPassive(uint refId, out PassiveDto dto) => Passives.TryGetValue(refId, out dto);

            /// <summary>被动视图转统一技能视图(派发器 S 批起读 TryGetSkill)。</summary>
            public bool TryGetSkill(ushort refId, out SkillDto dto)
            {
                dto = default;
                if (!Passives.TryGetValue(refId, out PassiveDto p)) return false;
                dto = new SkillDto(refId, p.StringId, string.Empty, p.Description,
                    SkillKind.Passive, SkillTier.General, SkillSource.Race, 3,
                    SkillScalingMode.Linear, Fp32.One, Fp32.FromDecimal(0.5m), Fp32.One,
                    null, null, 0, p.Priority, false, 0, p.Trigger, 0, Fp32.Zero, 0,
                    SkillTargeting.Self, 0, Fp32.Zero, p.Effects, p.Conditions, p.Direction);
                return true;
            }

            public bool TryGetRace(ushort refId, out RaceDto dto) => throw new NotSupportedException();
            public bool TryGetClass(ushort refId, out ClassDto dto) => throw new NotSupportedException();
            public bool TryGetStatus(ushort refId, out StatusDto dto) => throw new NotSupportedException();
            public bool TryGetLootTable(uint refId, out LootTableDto dto) => throw new NotSupportedException();
            public bool TryGetDifficulty(ushort refId, out DifficultyDto dto) => throw new NotSupportedException();
            public bool TryGetDecor(ushort refId, out DecorDto dto) => throw new NotSupportedException();
            public ushort DecorIdOf(string id) => throw new NotSupportedException();
            public int DecorCount => throw new NotSupportedException();
            public ushort DifficultyIdOf(string id) => throw new NotSupportedException();
            public ushort DefaultDifficultyId => throw new NotSupportedException();
            public ushort StatusIdOf(string id) => throw new NotSupportedException();
            public ushort RaceIdOf(string id) => throw new NotSupportedException();
            public ushort ClassIdOf(string id) => throw new NotSupportedException();
            public ushort SkillIdOf(string id) => throw new NotSupportedException();
            public uint PassiveIdOf(string id) => throw new NotSupportedException();
            public uint LootTableIdOf(string id) => throw new NotSupportedException();
            public Fp32 GetTypeMultiplier(byte damageType, ushort defenderTag) => Fp32.One;
            public ushort DamageTagIdOf(string id) => 0;
            public bool TryGetItem(ushort refId, out ItemDto dto) => throw new NotSupportedException();
            public ushort ItemIdOf(string id) => throw new NotSupportedException();
            public ushort BlockIdOf(string id) => throw new NotSupportedException();
            public bool TryGetKnowledge(ushort refId, out KnowledgeDto dto) => throw new NotSupportedException();
            public ushort KnowledgeIdOf(string id) => throw new NotSupportedException();
            public int FusionsWithDir(byte dir, Span<FusionRuleDto> outRules) => 0;
            public bool TryGetGatherable(ushort refId, out GatherableDto dto) => throw new NotSupportedException();
            public bool TryGetBlock(ushort blockId, out BlockDto dto) => throw new NotSupportedException();
            public ushort GatherableOfTerrain(ushort terrainId) => 0;
            public bool TryGetBiome(ushort refId, out BiomeDto dto) => throw new NotSupportedException();
            public bool TryGetDialogue(ushort refId, out DialogueDto dto) => throw new NotSupportedException();
            public bool TryGetDialogueByRole(byte npcRole, out DialogueDto dto) => throw new NotSupportedException();
            public bool TryGetFaction(ushort refId, out FactionDto dto) => throw new NotSupportedException();
            public ushort FactionIdOf(string id) => 0;
            public int FactionCount => 0;
            public bool TryGetTown(ushort refId, out TownDto dto) => throw new NotSupportedException();
            public ushort TownIdOf(string id) => 0;
            public int TownCount => 0;
            public bool TryGetBrain(ushort refId, out BrainDto dto) => throw new NotSupportedException();
            public ushort BrainIdOf(string id) => 0;
            public ushort BrainForRole(byte npcRole) => 0;
            public ushort BrainForRace(ushort raceRef) => 0;
            public int BrainCount => 0;
            public bool TryGetSchedule(ushort refId, out ScheduleDto dto) => throw new NotSupportedException();
            public ushort ScheduleIdOf(string id) => 0;
            public ushort ScheduleForRole(byte npcRole) => 0;
            public int ScheduleCount => 0;
            public bool TryGetPart(ushort refId, out PartDto dto) => throw new NotSupportedException();
            public ushort PartIdOf(string id) => 0;
            public int PartCount => 0;
            public bool TryGetWorldGen(out WorldGenDto dto) => throw new NotSupportedException();
            public ushort BiomeIdOf(string id) => 0;
            public int BiomeCount => 0;
            public bool TryGetCrop(ushort refId, out CropDto dto) => throw new NotSupportedException();
            public ushort CropOfSeed(ushort seedItemId) => 0;
            public bool TryGetGene(ushort refId, out GeneDto dto) => throw new NotSupportedException();
            public bool TryGetFertilizer(ushort refId, out FertilizerDto dto) => throw new NotSupportedException();
            public ushort FertilizerOfItem(ushort itemId) => throw new NotSupportedException();
            public bool TryGetMachine(ushort refId, out MachineDto dto) => throw new NotSupportedException();
            public bool TryGetQuest(ushort refId, out QuestDto dto) => throw new NotSupportedException();
                        public bool TryGetAchievement(ushort refId, out AchievementDto dto) => throw new NotSupportedException();
            public int AchievementCount => 0;
public bool TryGetMutation(ushort refId, out MutationDto dto) => throw new NotSupportedException();
            public ushort MutationIdOf(string id) => 0;
            public bool TryGetEconomyParams(ushort itemId, out EconomyParams p) { p = default; return false; }
            public int MoralityDeltaOf(ushort actType) => 0;
            public byte DirectionOfSkill(ushort skillRef) => 0xFF;
            public bool TryGetRecipe(ushort refId, out RecipeDto dto) => throw new NotSupportedException();
            public ushort RecipeIdOf(string id) => 0;
            public bool TryGetExpCurve(ushort classRef, out long[] expTable, out int maxLevel)
            { expTable = Array.Empty<long>(); maxLevel = 0; return false; }

            public CombatRulesDto CombatRules => CombatRulesDto.Default;
            public ProgressionRulesDto Progression => ProgressionRulesDto.Default;
            public AutomationRulesDto Automation => AutomationRulesDto.Default;
            public int SolarTermCount => 0;
            public bool TryGetSolarTerm(byte index, out SolarTermDto dto) { dto = default; return false; }
            public byte TermOfDay(int dayOfYear) => 0;
            public byte SeasonOfDay(int dayOfYear) => 0;
            public bool TryGetLivestock(ushort raceRef, out LivestockDto dto) { dto = default; return false; }
            public bool TryGetMarketTerm(byte term, out MarketTermDto dto) { dto = default; return false; }
            public FarmCostRulesDto FarmCosts => FarmCostRulesDto.Default;
            public bool TryGetNewspaper(out NewspaperDto dto) { dto = default; return false; }
            public bool TryGetNpcInfo(byte role, out NpcInfoDto dto) { dto = default; return false; }
        }

        private sealed class FakeQuery : IPassiveQuery
        {
            public Fp32 Hp = Fp32.FromRatio(1, 2);
            public Fp32 Mp = Fp32.FromRatio(1, 2);
            public Cell Pos = new Cell(0, 0);
            public bool Has = true;
            public int Stacks = 3;
            public ushort Race = 1;
            public ushort Class = 2;
            public ushort Faction = 3;
            public bool Ready = true;
            public bool Moved = true;
            public int Phase = 1;
            public int SeasonValue = 2;

            public Fp32 HpPct(EntityId id) => Hp;
            public Fp32 MpPct(EntityId id) => Mp;
            public Func<EntityId, Cell>? PositionFn;
            public Cell Position(EntityId id) => PositionFn?.Invoke(id) ?? Pos;
            public bool HasStatus(EntityId id, ushort statusId) => Has;
            public int StatusStacks(EntityId id, ushort statusId) => Stacks;
            public ushort RaceOf(EntityId id) => Race;
            public ushort ClassOf(EntityId id) => Class;
            public ushort SpriteOf(EntityId id) => 0;
            public int LevelOf(EntityId id) => 1;
            public long ExpOf(EntityId id) => 0;
            public ushort FactionOf(EntityId id) => Faction;
            public bool CooldownReady(EntityId id, ushort skillRef) => Ready;
            public bool MovedSinceLastScan(EntityId id) => Moved;
            public int TimeOfDayPhase => Phase;
            public int Season => SeasonValue;
        }

        private static EffectSpec DamageEffect()
            => new EffectSpec(EffectPrimitive.Damage, Fp32.One, 0, 0, 0, DamageType.Physical, null);

        private static PassiveDto Passive(uint id, TriggerPoint trigger, ConditionSpec[]? conditions = null)
            => new PassiveDto(id, "passive:test", string.Empty, 0, PassiveSourceKind.Race, trigger, 100, conditions,
                new[] { DamageEffect() }, 0xFF);

        private static void Rebuild(TriggerDispatcher dispatcher, EntityId id, FakeContent content, params uint[] refs)
        {
            var levels = new byte[refs.Length];
            Array.Fill(levels, (byte)1);
            dispatcher.Rebuild(id, refs, levels, content);
        }

        private static SimEvent Ev(ushort type, EntityId target, EntityId source)
            => SimEvent.Broadcast(type, target, source, Fp32.One, 0);

        [Fact]
        [Trait("Category", "Perf")]
        public void QA_PERF_004_二十被动乘二百角色派发批()
        {
            var content = new FakeContent();
            var sink = new CountingSink();
            var query = new FakeQuery();
            var dispatcher = new TriggerDispatcher(new EffectRegistry(content), content);
            const int passives = 20;
            const int entities = 200;
            uint[] refs = new uint[passives];
            for (int p = 0; p < passives; p++)
            {
                uint id = (uint)(p + 1);
                refs[p] = id;
                content.Passives[id] = Passive(id, TriggerPoint.OnDamaged);
            }
            EntityId[] ids = new EntityId[entities];
            for (int e = 0; e < entities; e++)
            {
                ids[e] = EntityId.FromParts(e + 100, 1);
                Rebuild(dispatcher, ids[e], content, refs);
            }
            SimEvent[] events = new SimEvent[entities];
            for (int e = 0; e < entities; e++)
                events[e] = Ev(EventIds.EntityDamaged, ids[e], ids[(e + 1) % entities]);

            RngStream rng = RngStream.Create(1);
            for (int i = 0; i < 20; i++) dispatcher.Dispatch(in events[i], ref rng, sink, query); // 预热
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < entities; i++)
                dispatcher.Dispatch(in events[i], ref rng, sink, query);
            sw.Stop();
            double avgMs = sw.Elapsed.TotalMilliseconds / entities;
            Assert.True(avgMs < 0.1, $"20 被动 × 200 角色的单实体派发平均 {avgMs:F4}ms 超过 0.1ms");
        }

        [Fact]
        public void AllTriggerPoints_Dispatch()
        {
            var content = new FakeContent();
            var sink = new CountingSink();
            var query = new FakeQuery();
            var dispatcher = new TriggerDispatcher(new EffectRegistry(content), content);
            var entity = EntityId.FromParts(11, 1);
            var other = EntityId.FromParts(12, 1);

            (TriggerPoint Trigger, ushort EventId, bool ActorTrigger)[] map =
            {
                (TriggerPoint.OnDamaged, EventIds.EntityDamaged, false),
                (TriggerPoint.OnHit, EventIds.Hit, true),
                (TriggerPoint.OnKill, EventIds.Kill, true),
                (TriggerPoint.OnDeath, EventIds.EntityDied, false),
                (TriggerPoint.OnCast, EventIds.SkillCast, true),
                (TriggerPoint.OnSpawn, EventIds.EntitySpawned, false),
                (TriggerPoint.OnStatusApplied, EventIds.StatusApplied, false),
                (TriggerPoint.OnStatusRemoved, EventIds.StatusRemoved, false),
                (TriggerPoint.OnEat, EventIds.NeedChanged, false),
                (TriggerPoint.OnBreed, EventIds.OffspringBorn, false),
                (TriggerPoint.OnHarvest, EventIds.CropHarvested, false),
                (TriggerPoint.OnTrade, EventIds.TradeCompleted, false),
                (TriggerPoint.OnLevelUp, EventIds.LevelUp, false),
            };

            uint passiveId = 1;
            foreach ((TriggerPoint trigger, ushort eventId, bool actorTrigger) in map)
            {
                content.Passives.Clear();
                content.Passives[passiveId] = Passive(passiveId, trigger);
                Rebuild(dispatcher, entity, content, passiveId);
                SimEvent ev = actorTrigger ? Ev(eventId, default, entity) : Ev(eventId, entity, other);
                RngStream rng = RngStream.Create(1);
                int executed = dispatcher.Dispatch(in ev, ref rng, sink, query);
                Assert.Equal(1, executed);
                passiveId++;
            }
        }

        [Fact]
        public void DistanceLt_按事件另一方计算()
        {
            var content = new FakeContent();
            var sink = new CountingSink();
            var dispatcher = new TriggerDispatcher(new EffectRegistry(content), content);
            var attacker = EntityId.FromParts(21, 1);
            var victim = EntityId.FromParts(22, 1);
            var query = new FakeQuery
            {
                PositionFn = id => id == attacker ? new Cell(0, 0) : new Cell(3, 0),
            };
            content.Passives[1] = Passive(1, TriggerPoint.OnHit,
                new[] { new ConditionSpec(ConditionOp.DistanceLt, Fp32.FromInt(2), 0) });
            Rebuild(dispatcher, attacker, content, 1);

            // actor 触发点 subject=attacker,另一方必须是 Target(victim),距离 3 ≥ 2 → 不触发。
            SimEvent far = Ev(EventIds.Hit, victim, attacker);
            RngStream rng = RngStream.Create(1);
            Assert.Equal(0, dispatcher.Dispatch(in far, ref rng, sink, query));

            query.PositionFn = id => id == attacker ? new Cell(0, 0) : new Cell(1, 0);
            rng = RngStream.Create(1);
            Assert.Equal(1, dispatcher.Dispatch(in far, ref rng, sink, query));
        }

        [Fact]
        public void AllConditionOps_TrueAndFalse()
        {
            var content = new FakeContent();
            var sink = new CountingSink();
            var dispatcher = new TriggerDispatcher(new EffectRegistry(content), content);
            var entity = EntityId.FromParts(21, 1);
            var source = EntityId.FromParts(22, 1);
            SimEvent ev = Ev(EventIds.EntityDamaged, entity, source);

            var cases = new (ConditionSpec Condition, bool Expected)[]
            {
                (new ConditionSpec(ConditionOp.HpPctLt, Fp32.FromInt(60), 0), true),
                (new ConditionSpec(ConditionOp.HpPctLt, Fp32.FromInt(40), 0), false),
                (new ConditionSpec(ConditionOp.HpPctGt, Fp32.FromInt(40), 0), true),
                (new ConditionSpec(ConditionOp.HpPctGt, Fp32.FromInt(60), 0), false),
                (new ConditionSpec(ConditionOp.MpPctLt, Fp32.FromInt(60), 0), true),
                (new ConditionSpec(ConditionOp.MpPctLt, Fp32.FromInt(40), 0), false),
                (new ConditionSpec(ConditionOp.MpPctGt, Fp32.FromInt(40), 0), true),
                (new ConditionSpec(ConditionOp.MpPctGt, Fp32.FromInt(60), 0), false),
                (new ConditionSpec(ConditionOp.DistanceLt, Fp32.FromInt(1), 0), true),
                (new ConditionSpec(ConditionOp.DistanceLt, Fp32.Zero, 0), false),
                (new ConditionSpec(ConditionOp.RandomP, Fp32.One, 0), true),
                (new ConditionSpec(ConditionOp.RandomP, Fp32.Zero, 0), false),
                (new ConditionSpec(ConditionOp.HasStatus, Fp32.Zero, 1), true),
                (new ConditionSpec(ConditionOp.StatusStacks, Fp32.FromInt(2), 1), true),
                (new ConditionSpec(ConditionOp.StatusStacks, Fp32.FromInt(4), 1), false),
                (new ConditionSpec(ConditionOp.IsRace, Fp32.Zero, 1), true),
                (new ConditionSpec(ConditionOp.IsRace, Fp32.Zero, 9), false),
                (new ConditionSpec(ConditionOp.IsClass, Fp32.Zero, 2), true),
                (new ConditionSpec(ConditionOp.IsClass, Fp32.Zero, 9), false),
                (new ConditionSpec(ConditionOp.IsFaction, Fp32.Zero, 3), true),
                (new ConditionSpec(ConditionOp.IsFaction, Fp32.Zero, 9), false),
                (new ConditionSpec(ConditionOp.CooldownReady, Fp32.Zero, 1), true),
                (new ConditionSpec(ConditionOp.TimeOfDay, Fp32.FromInt(1), 0), true),
                (new ConditionSpec(ConditionOp.TimeOfDay, Fp32.Zero, 0), false),
                (new ConditionSpec(ConditionOp.Season, Fp32.FromInt(2), 0), true),
                (new ConditionSpec(ConditionOp.Season, Fp32.Zero, 0), false),
            };

            uint id = 1;
            foreach ((ConditionSpec condition, bool expected) in cases)
            {
                content.Passives.Clear();
                content.Passives[id] = Passive(id, TriggerPoint.OnDamaged, new[] { condition });
                Rebuild(dispatcher, entity, content, id);
                RngStream rng = RngStream.Create(1);
                int executed = dispatcher.Dispatch(in ev, ref rng, sink, new FakeQuery());
                Assert.Equal(expected ? 1 : 0, executed);
                id++;
            }

            // HasStatus / CooldownReady 的 false 分支
            var falseQuery = new FakeQuery { Has = false, Ready = false };
            content.Passives.Clear();
            content.Passives[100] = Passive(100, TriggerPoint.OnDamaged,
                new[] { new ConditionSpec(ConditionOp.HasStatus, Fp32.Zero, 1) });
            Rebuild(dispatcher, entity, content, 100);
            RngStream r1 = RngStream.Create(1);
            Assert.Equal(0, dispatcher.Dispatch(in ev, ref r1, sink, falseQuery));

            content.Passives.Clear();
            content.Passives[101] = Passive(101, TriggerPoint.OnDamaged,
                new[] { new ConditionSpec(ConditionOp.CooldownReady, Fp32.Zero, 1) });
            Rebuild(dispatcher, entity, content, 101);
            RngStream r2 = RngStream.Create(1);
            Assert.Equal(0, dispatcher.Dispatch(in ev, ref r2, sink, falseQuery));
        }

        [Fact]
        public void PeriodicScan_BucketsAndMoveGate()
        {
            var content = new FakeContent();
            var sink = new CountingSink();
            var dispatcher = new TriggerDispatcher(new EffectRegistry(content), content);
            var entity = EntityId.FromParts(3, 1); // index%10 = 3
            content.Passives[1] = Passive(1, TriggerPoint.OnTick);
            content.Passives[2] = Passive(2, TriggerPoint.OnMove);
            Rebuild(dispatcher, entity, content, 1, 2);

            var query = new FakeQuery { Moved = false };
            RngStream rng = RngStream.Create(1);
            Assert.Equal(1, dispatcher.PeriodicScan(3, query, ref rng, sink));
            Assert.Equal(0, dispatcher.PeriodicScan(4, query, ref rng, sink));

            query.Moved = true;
            Assert.Equal(2, dispatcher.PeriodicScan(3, query, ref rng, sink));
        }

        [Fact]
        public void IndexMaintenance_StatModSkipped_RemoveAndNoSubscriber()
        {
            var content = new FakeContent();
            var sink = new CountingSink();
            var dispatcher = new TriggerDispatcher(new EffectRegistry(content), content);
            var entity = EntityId.FromParts(31, 1);
            SimEvent ev = Ev(EventIds.EntityDamaged, entity, default);
            RngStream rng = RngStream.Create(1);
            var query = new FakeQuery();

            // 仅 stat_mod → 不进索引
            content.Passives[1] = Passive(1, TriggerPoint.StatMod);
            Rebuild(dispatcher, entity, content, 1);
            Assert.Equal(0, dispatcher.Dispatch(in ev, ref rng, sink, query));
            Assert.Equal(1, dispatcher.NoSubscriberCount);

            // 重建 + 移除
            content.Passives[2] = Passive(2, TriggerPoint.OnDamaged);
            Rebuild(dispatcher, entity, content, 2);
            Assert.Equal(1, dispatcher.Dispatch(in ev, ref rng, sink, query));
            dispatcher.Remove(entity);
            Assert.Equal(0, dispatcher.Dispatch(in ev, ref rng, sink, query));

            // 未知事件类型 / 无主体
            Assert.Equal(0, dispatcher.Dispatch(in ev, ref rng, sink, query)); // 仍无索引
            SimEvent unknown = Ev(0x0F0, entity, default);
            Assert.Equal(0, dispatcher.Dispatch(in unknown, ref rng, sink, query));
            SimEvent noSubject = Ev(EventIds.Hit, default, default);
            Assert.Equal(0, dispatcher.Dispatch(in noSubject, ref rng, sink, query));
        }
    }
}
