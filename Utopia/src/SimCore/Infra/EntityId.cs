using System;

namespace SimCore.Infra
{
    /// <summary>
    /// 实体 ID(01 §1.3 / 02 §2.7):uint32 = 低 24 位 index + 高 8 位 generation。
    ///
    /// <para><b>generation 防悬垂</b>:实体回收时 generation+1,旧的 ID 引用(路径、任务、技能锁定目标)
    /// 与现存实体对比 generation 不等即失效——避免 index 复用后旧引用指向新实体。
    /// generation 为 0 的 ID(含全零)一律视为无效。</para>
    /// </summary>
    public readonly struct EntityId : IEquatable<EntityId>
    {
        /// <summary>index 掩码(24 位,最多 16M 实体)。</summary>
        public const uint IndexMask = 0x00FFFFFF;

        /// <summary>generation 位移(24)。</summary>
        public const int GenerationShift = 24;

        /// <summary>无效实体 ID(全零)。</summary>
        public static readonly EntityId Invalid = default;

        /// <summary>原始 uint 值(序列化/快照存此字段)。</summary>
        public readonly uint Value;

        public EntityId(uint value) { Value = value; }

        /// <summary>由 index + generation 组合(World.Spawn 内部使用)。</summary>
        public static EntityId FromParts(int index, byte generation)
        {
            if ((uint)index > IndexMask)
                throw new SimException($"EntityId 索引超 24 位:{index}");
            return new EntityId((uint)index | ((uint)generation << GenerationShift));
        }

        /// <summary>低 24 位:实体槽位索引(World 平行数组下标)。</summary>
        public int Index => (int)(Value & IndexMask);

        /// <summary>高 8 位:代数(每次回收 +1)。</summary>
        public byte Generation => (byte)(Value >> GenerationShift);

        /// <summary>是否有效(非全零;generation 为 0 的 ID 按约定无效)。</summary>
        public bool IsValid => Value != 0 && Generation != 0;

        public static bool operator ==(EntityId a, EntityId b) => a.Value == b.Value;
        public static bool operator !=(EntityId a, EntityId b) => a.Value != b.Value;

        public bool Equals(EntityId other) => Value == other.Value;
        public override bool Equals(object? obj) => obj is EntityId other && Equals(other);
        public override int GetHashCode() => (int)Value;
        public override string ToString() => $"e{Index}:g{Generation}";
    }
}
