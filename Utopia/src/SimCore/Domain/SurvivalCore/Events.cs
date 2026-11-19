using SimCore.Infra;

namespace SimCore.Domain.SurvivalCore
{
    /// <summary>
    /// SurvivalCore 事件载荷定义(04 §4.4)。
    /// 载荷经 TickArena 随 SimEvent.Payload 传递,tick 内消费完毕。
    /// </summary>

    /// <summary>0x130 ConsumeRequest 载荷(04 §4.4):进食/饮水/用药。</summary>
    public readonly struct ConsumePayload
    {
        /// <summary>消耗物品句柄。</summary>
        public readonly ushort ItemRef;
        /// <summary>用途类别(0 食物 / 1 饮水 / 2 药物,<see cref="ConsumeKinds"/>)。</summary>
        public readonly byte Kind;

        public ConsumePayload(ushort itemRef, byte kind)
        {
            ItemRef = itemRef;
            Kind = kind;
        }
    }

    /// <summary>0x130 用途类别常量。</summary>
    public static class ConsumeKinds
    {
        public const byte Food = 0;
        public const byte Drink = 1;
        public const byte Medicine = 2;
    }

    /// <summary>需求种类常量(0x138/0x13C 载荷 needKind,04 §4.4)。</summary>
    public static class NeedKinds
    {
        public const byte Hunger = 0;
        public const byte Thirst = 1;
        public const byte Cold = 2;   // 低温
        public const byte Heat = 3;   // 中暑
    }

    /// <summary>0x138 NeedChanged 载荷(04 §4.4):整数百分比桶变化时发(非每 tick)。</summary>
    public readonly struct NeedChangedPayload
    {
        /// <summary>需求种类(<see cref="NeedKinds"/>)。</summary>
        public readonly byte NeedKind;
        /// <summary>旧桶值(0-100)。</summary>
        public readonly byte Old;
        /// <summary>新桶值。</summary>
        public readonly byte New;
        /// <summary>变化原因(0 自然衰减 / 1 进食 / 2 环境)。</summary>
        public readonly byte Cause;

        public NeedChangedPayload(byte needKind, byte old, byte @new, byte cause)
        {
            NeedKind = needKind;
            Old = old;
            New = @new;
            Cause = cause;
        }
    }

    /// <summary>0x13A DiseaseContracted 载荷(04 §4.4):潜伏期到期发病。</summary>
    public readonly struct DiseasePayload
    {
        /// <summary>疾病状态句柄(状态表承载疾病表现)。</summary>
        public readonly ushort DiseaseId;
        /// <summary>感染来源(0 = 环境)。</summary>
        public readonly EntityId Source;

        public DiseasePayload(ushort diseaseId, EntityId source)
        {
            DiseaseId = diseaseId;
            Source = source;
        }
    }
}
