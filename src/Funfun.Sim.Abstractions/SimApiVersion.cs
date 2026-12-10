using System.Globalization;

namespace Funfun.Sim;

/// <summary>
/// 契约版本：上层用它判断模拟层实现是否与自己的编译期假设一致。
/// </summary>
/// <remarks>
/// 主版本不同 = 破坏性变更（上层必须改代码）；次版本不同 = 只增不改（新增命令、事件、只读成员）；
/// 修订号不同 = 实现修正，契约不变。
/// </remarks>
public readonly struct SimApiVersion : IEquatable<SimApiVersion>, IComparable<SimApiVersion>
{
    /// <summary>当前契约版本。</summary>
    public static SimApiVersion Current => new(1, 0, 0);

    /// <summary>构造版本。</summary>
    public SimApiVersion(int major, int minor, int patch)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
    }

    /// <summary>主版本：破坏性变更时递增。</summary>
    public int Major { get; }

    /// <summary>次版本：向后兼容的增量。</summary>
    public int Minor { get; }

    /// <summary>修订号：实现修正。</summary>
    public int Patch { get; }

    /// <inheritdoc />
    public bool Equals(SimApiVersion other) =>
        Major == other.Major && Minor == other.Minor && Patch == other.Patch;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is SimApiVersion other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Major, Minor, Patch);

    /// <inheritdoc />
    public int CompareTo(SimApiVersion other)
    {
        int byMajor = Major.CompareTo(other.Major);
        if (byMajor != 0)
        {
            return byMajor;
        }

        int byMinor = Minor.CompareTo(other.Minor);
        return byMinor != 0 ? byMinor : Patch.CompareTo(other.Patch);
    }

    /// <summary>形如 <c>1.0.0</c> 的文本。</summary>
    public override string ToString() =>
        Major.ToString(CultureInfo.InvariantCulture) + "."
        + Minor.ToString(CultureInfo.InvariantCulture) + "."
        + Patch.ToString(CultureInfo.InvariantCulture);

    /// <summary>相等比较。</summary>
    public static bool operator ==(SimApiVersion left, SimApiVersion right) => left.Equals(right);

    /// <summary>不等比较。</summary>
    public static bool operator !=(SimApiVersion left, SimApiVersion right) => !left.Equals(right);
}
