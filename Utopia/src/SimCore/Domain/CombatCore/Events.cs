using SimCore.Components;
using SimCore.Infra;

namespace SimCore.Domain.CombatCore
{
    /// <summary>
    /// CombatCore 事件载荷定义(04 §4.3)。
    /// 载荷经 TickArena 随 SimEvent.Payload 传递,tick 内消费完毕。
    /// </summary>

    /// <summary>0x120 SkillEffectRequest 载荷(04 §4.3:Cast{target, cell, dir})。</summary>
    public readonly struct CastPayload
    {
        /// <summary>锁定目标(0 = 无,指向性施法)。</summary>
        public readonly EntityId Target;
        /// <summary>目标格。</summary>
        public readonly Cell Cell;
        /// <summary>方向(0-7)。</summary>
        public readonly byte Dir;

        public CastPayload(EntityId target, Cell cell, byte dir)
        {
            Target = target;
            Cell = cell;
            Dir = dir;
        }
    }

    /// <summary>0x121 ProjectileSpawnRequest 载荷(04 §4.3)。</summary>
    public readonly struct ProjectilePayload
    {
        /// <summary>起点格。</summary>
        public readonly Cell Origin;
        /// <summary>目标格。</summary>
        public readonly Cell Target;
        /// <summary>速度(格/tick)。</summary>
        public readonly Fp32 Speed;
        /// <summary>追踪目标(0 = 无,M0 无追踪)。</summary>
        public readonly EntityId Homing;

        public ProjectilePayload(Cell origin, Cell target, Fp32 speed, EntityId homing)
        {
            Origin = origin;
            Target = target;
            Speed = speed;
            Homing = homing;
        }
    }

    /// <summary>0x128 SkillCast 载荷(04 §4.3:CastInfo{target, cell})。</summary>
    public readonly struct CastInfoPayload
    {
        /// <summary>锁定目标。</summary>
        public readonly EntityId Target;
        /// <summary>目标格。</summary>
        public readonly Cell Cell;

        public CastInfoPayload(EntityId target, Cell cell)
        {
            Target = target;
            Cell = cell;
        }
    }

    /// <summary>0x129 Hit 载荷(04 §4.3:HitInfo{target, crit, type, skillRef})。</summary>
    public readonly struct HitInfoPayload
    {
        /// <summary>受击者。</summary>
        public readonly EntityId Target;
        /// <summary>是否暴击。</summary>
        public readonly byte Crit;
        /// <summary>伤害类型。</summary>
        public readonly ushort Type;
        /// <summary>技能句柄(0 = 平 A)。</summary>
        public readonly ushort SkillRef;

        public HitInfoPayload(EntityId target, byte crit, ushort type, ushort skillRef)
        {
            Target = target;
            Crit = crit;
            Type = type;
            SkillRef = skillRef;
        }
    }

    /// <summary>0x12A Kill 载荷(04 §4.3:KillInfo{victim, killer, skillRef})。</summary>
    public readonly struct KillInfoPayload
    {
        /// <summary>死者。</summary>
        public readonly EntityId Victim;
        /// <summary>击杀者。</summary>
        public readonly EntityId Killer;
        /// <summary>击杀技能句柄(0 = 平 A)。</summary>
        public readonly ushort SkillRef;

        public KillInfoPayload(EntityId victim, EntityId killer, ushort skillRef)
        {
            Victim = victim;
            Killer = killer;
            SkillRef = skillRef;
        }
    }

    /// <summary>0x12C ProjectileHit 载荷(04 §4.3)。</summary>
    public readonly struct ProjHitPayload
    {
        /// <summary>投射物实体。</summary>
        public readonly EntityId Projectile;
        /// <summary>技能句柄。</summary>
        public readonly ushort SkillRef;
        /// <summary>命中格。</summary>
        public readonly Cell Cell;
        /// <summary>命中实体(0 = 落空)。</summary>
        public readonly EntityId Hit;

        public ProjHitPayload(EntityId projectile, ushort skillRef, Cell cell, EntityId hit)
        {
            Projectile = projectile;
            SkillRef = skillRef;
            Cell = cell;
            Hit = hit;
        }
    }
}
