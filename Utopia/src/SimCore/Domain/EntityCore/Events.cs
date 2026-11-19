using SimCore.Infra;

namespace SimCore.Domain.EntityCore
{
    /// <summary>
    /// EntityCore 事件载荷定义(04 §4.2)。
    /// 载荷经 TickArena 随 SimEvent.Payload 传递,tick 内消费完毕。
    /// </summary>

    /// <summary>0x104 SpawnRequest 载荷(04 §4.2)。</summary>
    public readonly struct SpawnSpecPayload
    {
        /// <summary>种族句柄。</summary>
        public readonly ushort RaceRef;
        /// <summary>职业句柄(0 = 无职业,野生怪)。</summary>
        public readonly ushort ClassRef;
        /// <summary>出生格。</summary>
        public readonly Cell Cell;
        /// <summary>发起者(繁殖主人/召唤者,0 = 无)。</summary>
        public readonly EntityId Owner;
        /// <summary>关联 ID(繁殖/召唤回带,0 = 无)。</summary>
        public readonly uint CorrelationRef;
        /// <summary>表现层外观句柄(0 = 按种族自动;玩家开档选择,存档保存)。</summary>
        public readonly ushort SpriteRef;
        /// <summary>是否野生(野怪/Boss = true;玩家/NPC/宠物 = false;难度属性缩放只作用于野生)。</summary>
        public readonly bool IsWild;
        /// <summary>是否自然刷怪(只有 TrySpawnWild 为 true;Boss/刷怪塔/测试怪不计入自然配额)。</summary>
        public readonly bool IsNatural;

        public SpawnSpecPayload(ushort raceRef, ushort classRef, Cell cell, EntityId owner, uint correlationRef,
            ushort spriteRef = 0, bool isWild = false, bool isNatural = false)
        {
            RaceRef = raceRef;
            ClassRef = classRef;
            Cell = cell;
            Owner = owner;
            CorrelationRef = correlationRef;
            SpriteRef = spriteRef;
            IsWild = isWild;
            IsNatural = isNatural;
        }
    }

    /// <summary>0x1E1 技能变更事实载荷。</summary>
    public readonly struct SkillChangedPayload
    {
        /// <summary>技能句柄。</summary>
        public readonly ushort SkillRef;

        public SkillChangedPayload(ushort skillRef)
        {
            SkillRef = skillRef;
        }
    }

    /// <summary>0x1E2 天赋三选一待选事实载荷。</summary>
    public readonly struct TalentDraftPayload
    {
        /// <summary>候选 1(0 = 空位)。</summary>
        public readonly uint ChoiceA;
        /// <summary>候选 2。</summary>
        public readonly uint ChoiceB;
        /// <summary>候选 3。</summary>
        public readonly uint ChoiceC;
        /// <summary>候选数。</summary>
        public readonly byte Count;
        /// <summary>触发等级。</summary>
        public readonly byte Level;

        public TalentDraftPayload(uint a, uint b, uint c, byte count, byte level)
        {
            ChoiceA = a;
            ChoiceB = b;
            ChoiceC = c;
            Count = count;
            Level = level;
        }
    }

    /// <summary>0x103 PassiveChangeRequest 载荷(04 §4.2)。</summary>
    public readonly struct PassiveChangePayload
    {
        /// <summary>被动句柄。</summary>
        public readonly uint PassiveRef;
        /// <summary>0 添加 / 1 移除。</summary>
        public readonly byte AddRemove;
        /// <summary>来源种类(<see cref="Content.PassiveSourceKind"/>)。</summary>
        public readonly byte SourceKind;

        public PassiveChangePayload(uint passiveRef, byte addRemove, byte sourceKind)
        {
            PassiveRef = passiveRef;
            AddRemove = addRemove;
            SourceKind = sourceKind;
        }
    }

    /// <summary>0x108 EntityDamaged 载荷(04 §4.2)。</summary>
    public readonly struct DamageResultPayload
    {
        /// <summary>剩余血量。</summary>
        public readonly Fp32 RemainingHp;
        /// <summary>伤害类型。</summary>
        public readonly ushort Type;
        /// <summary>标志位。</summary>
        public readonly byte Flags;

        public DamageResultPayload(Fp32 remainingHp, ushort type, byte flags)
        {
            RemainingHp = remainingHp;
            Type = type;
            Flags = flags;
        }
    }

    /// <summary>0x109 EntityDied 载荷(04 §4.2)。</summary>
    public readonly struct DeathPayload
    {
        /// <summary>死者。</summary>
        public readonly EntityId Victim;
        /// <summary>击杀者(0 = 环境)。</summary>
        public readonly EntityId Killer;
        /// <summary>致死伤害类型。</summary>
        public readonly ushort Type;

        public DeathPayload(EntityId victim, EntityId killer, ushort type)
        {
            Victim = victim;
            Killer = killer;
            Type = type;
        }
    }

    /// <summary>0x10A EntitySpawned 载荷(04 §4.2)。</summary>
    public readonly struct SpawnPayload
    {
        /// <summary>种族句柄。</summary>
        public readonly ushort RaceRef;
        /// <summary>职业句柄。</summary>
        public readonly ushort ClassRef;
        /// <summary>出生格。</summary>
        public readonly Cell Cell;
        /// <summary>关联 ID(繁殖/召唤回带)。</summary>
        public readonly uint CorrelationRef;

        public SpawnPayload(ushort raceRef, ushort classRef, Cell cell, uint correlationRef)
        {
            RaceRef = raceRef;
            ClassRef = classRef;
            Cell = cell;
            CorrelationRef = correlationRef;
        }
    }

    /// <summary>0x10D StatusApplied 载荷(04 §4.2)。</summary>
    public readonly struct StatusAppliedPayload
    {
        /// <summary>施加后的总层数。</summary>
        public readonly byte Stacks;
        /// <summary>生效持续 tick。</summary>
        public readonly int DurationTicks;
        /// <summary>施加者。</summary>
        public readonly EntityId Source;

        public StatusAppliedPayload(byte stacks, int durationTicks, EntityId source)
        {
            Stacks = stacks;
            DurationTicks = durationTicks;
            Source = source;
        }
    }

    /// <summary>0x10E StatusRemoved 载荷(04 §4.2)。</summary>
    public readonly struct StatusRemovedPayload
    {
        /// <summary>移除原因(0 到期 / 1 驱散 / 2 消耗耗尽 / 3 死亡)。</summary>
        public readonly byte Reason;

        public StatusRemovedPayload(byte reason) { Reason = reason; }
    }

    /// <summary>状态移除原因常量。</summary>
    public static class StatusRemoveReasons
    {
        public const byte Expired = 0;
        public const byte Dispelled = 1;
        public const byte Consumed = 2;
        public const byte Death = 3;
    }

    /// <summary>0x105 ExpGrantRequest 载荷(04 §4.2):经验 + 熟练度技能键。</summary>
    public readonly struct ExpGrantPayload
    {
        /// <summary>经验值(V 载荷同值;负值拒绝)。</summary>
        public readonly int Exp;
        /// <summary>熟练度技能键(skills 表句柄;0 = 不计熟练度)。</summary>
        public readonly ushort ProficiencyStatKey;

        public ExpGrantPayload(int exp, ushort proficiencyStatKey)
        {
            Exp = exp;
            ProficiencyStatKey = proficiencyStatKey;
        }
    }

    /// <summary>0x10B LevelUp 载荷(04 §4.2)。</summary>
    public readonly struct LevelPayload
    {
        /// <summary>旧等级。</summary>
        public readonly int Old;
        /// <summary>新等级。</summary>
        public readonly int New;
        /// <summary>本等级获得的属性点数(第一版:未分配,预留)。</summary>
        public readonly int Points;

        public LevelPayload(int old, int @new, int points)
        {
            Old = old;
            New = @new;
            Points = points;
        }
    }

    /// <summary>0x10C MutationGained 载荷(04 §4.2)。</summary>
    public readonly struct MutationPayload
    {
        /// <summary>变异句柄。</summary>
        public readonly ushort MutationRef;
        /// <summary>触发来源(0 随机 / 1 环境 / 2 药物 / 3 遗传)。</summary>
        public readonly byte Source;
        /// <summary>来源槽位(药物句柄等;0 = 无)。</summary>
        public readonly ushort Slot;

        public MutationPayload(ushort mutationRef, byte source, ushort slot)
        {
            MutationRef = mutationRef;
            Source = source;
            Slot = slot;
        }
    }

    /// <summary>0x10F PassiveChanged 载荷(04 §4.2)。</summary>
    public readonly struct PassiveChangedPayload
    {
        /// <summary>1 添加 / 0 移除。</summary>
        public readonly byte Added;

        public PassiveChangedPayload(byte added) { Added = added; }
    }

    /// <summary>实体句柄(04 §4.2 IEntityQuery.Get)。</summary>
    public readonly struct EntityHandle
    {
        /// <summary>实体 ID。</summary>
        public readonly EntityId Id;
        /// <summary>是否存活(无效实体为 false)。</summary>
        public readonly bool Alive;

        public EntityHandle(EntityId id, bool alive)
        {
            Id = id;
            Alive = alive;
        }
    }
}
