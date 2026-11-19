using SimCore.Infra;

namespace SimCore.Domain.BreedCore
{
    /// <summary>
    /// BreedCore 事件载荷定义(04 §4.7)。
    /// 载荷经 TickArena 随 SimEvent.Payload 传递,tick 内消费完毕。
    /// </summary>

    /// <summary>0x150 BreedRequest 载荷(04 §4.7):双亲 + 材料 + 繁殖场。</summary>
    public readonly struct BreedPayload
    {
        /// <summary>亲本 A。</summary>
        public readonly EntityId ParentA;
        /// <summary>亲本 B。</summary>
        public readonly EntityId ParentB;
        /// <summary>主人。</summary>
        public readonly EntityId Owner;

        public BreedPayload(EntityId parentA, EntityId parentB, EntityId owner)
        {
            ParentA = parentA;
            ParentB = parentB;
            Owner = owner;
        }
    }

    /// <summary>0x151 TameAttemptRequest 载荷(04 §4.7)。</summary>
    public readonly struct TamePayload
    {
        /// <summary>抓捕目标。</summary>
        public readonly EntityId Target;
        /// <summary>抓捕道具句柄。</summary>
        public readonly ushort ToolRef;

        public TamePayload(EntityId target, ushort toolRef)
        {
            Target = target;
            ToolRef = toolRef;
        }
    }

    /// <summary>0x152 HatchRequest 载荷(04 §4.7)。</summary>
    public readonly struct HatchPayload
    {
        /// <summary>孵化器建筑引用(0 = 无,自然孵化)。</summary>
        public readonly uint IncubatorRef;

        public HatchPayload(uint incubatorRef) { IncubatorRef = incubatorRef; }
    }

    /// <summary>
    /// 0x158 OffspringBorn 载荷(04 §4.7):胎生/孵化成功,EntityCore 订阅落成实体。
    /// 基因组为变长数据不入载荷——由 BreedCore 按 CorrelationRef 挂接(0x10A 回带时附加 CompGenome)。
    /// </summary>
    public readonly struct OffspringPayload
    {
        /// <summary>种族句柄。</summary>
        public readonly ushort RaceRef;
        /// <summary>亲本 A。</summary>
        public readonly EntityId ParentA;
        /// <summary>亲本 B。</summary>
        public readonly EntityId ParentB;
        /// <summary>主人。</summary>
        public readonly EntityId Owner;
        /// <summary>出生格。</summary>
        public readonly Cell Cell;
        /// <summary>关联 ID(0x10A 回带;基因组挂接键)。</summary>
        public readonly uint CorrelationRef;

        public OffspringPayload(ushort raceRef, EntityId parentA, EntityId parentB,
            EntityId owner, Cell cell, uint correlationRef)
        {
            RaceRef = raceRef;
            ParentA = parentA;
            ParentB = parentB;
            Owner = owner;
            Cell = cell;
            CorrelationRef = correlationRef;
        }
    }

    /// <summary>0x159 EggLaid 载荷(04 §4.7;M2 增种族/位置/主人供表现层显示)。</summary>
    public readonly struct EggPayload
    {
        /// <summary>蛋实体。</summary>
        public readonly EntityId Egg;
        /// <summary>孵化到期 tick。</summary>
        public readonly ulong HatchDueTick;
        /// <summary>子代种族。</summary>
        public readonly ushort RaceRef;
        /// <summary>所在格。</summary>
        public readonly Cell Cell;
        /// <summary>主人。</summary>
        public readonly EntityId Owner;

        public EggPayload(EntityId egg, ulong hatchDueTick, ushort raceRef, Cell cell, EntityId owner)
        {
            Egg = egg;
            HatchDueTick = hatchDueTick;
            RaceRef = raceRef;
            Cell = cell;
            Owner = owner;
        }
    }

    /// <summary>0x15A Tamed 载荷(04 §4.7)。</summary>
    public readonly struct TamedPayload
    {
        /// <summary>驯服者。</summary>
        public readonly EntityId Actor;
        /// <summary>被驯服者。</summary>
        public readonly EntityId Target;
        /// <summary>初始驯服度。</summary>
        public readonly Fp32 Tameness;

        public TamedPayload(EntityId actor, EntityId target, Fp32 tameness)
        {
            Actor = actor;
            Target = target;
            Tameness = tameness;
        }
    }

    /// <summary>0x15B Escape 载荷(04 §4.7)。</summary>
    public readonly struct EscapePayload
    {
        /// <summary>逃逸者。</summary>
        public readonly EntityId Target;
        /// <summary>原因(0 低驯服度)。</summary>
        public readonly byte Reason;

        public EscapePayload(EntityId target, byte reason)
        {
            Target = target;
            Reason = reason;
        }
    }
}
