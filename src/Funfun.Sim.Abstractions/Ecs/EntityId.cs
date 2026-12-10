using System.Globalization;

namespace Funfun.Sim.Ecs;

/// <summary>
/// 实体 id：世界里一个实体的稳定标识。
/// </summary>
/// <remarks>
/// <para>id 由世界分配，从 1 起单调递增；实体销毁后 id 不复用，因此上层可以安全地跨帧持有。</para>
/// <para><see cref="None"/>（0）表示「没有实体」。组件里用 <see cref="None"/> 而不是 -1 表示空引用。</para>
/// </remarks>
public readonly struct EntityId : IEquatable<EntityId>, IComparable<EntityId>
{
    /// <summary>空引用。</summary>
    public static EntityId None => default;

    /// <summary>构造实体 id。</summary>
    /// <exception cref="ArgumentOutOfRangeException">value 为负数。</exception>
    public EntityId(int value)
    {
        if (value < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(value), "实体 id 不能为负数。");
        }

        Value = value;
    }

    /// <summary>id 数值（0 表示空引用）。</summary>
    public int Value { get; }

    /// <summary>是否为空引用。</summary>
    public bool IsNone => Value == 0;

    /// <inheritdoc />
    public bool Equals(EntityId other) => Value == other.Value;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is EntityId other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => Value;

    /// <inheritdoc />
    public int CompareTo(EntityId other) => Value.CompareTo(other.Value);

    /// <summary>形如 <c>e12</c> 的诊断文本。</summary>
    public override string ToString() => "e" + Value.ToString(CultureInfo.InvariantCulture);

    /// <summary>相等比较。</summary>
    public static bool operator ==(EntityId left, EntityId right) => left.Equals(right);

    /// <summary>不等比较。</summary>
    public static bool operator !=(EntityId left, EntityId right) => !left.Equals(right);
}
