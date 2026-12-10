using System.Globalization;

namespace Funfun.Sim.Spatial;

/// <summary>
/// 格坐标：x 向右、y 向下，原点在左上角，与屏幕坐标方向一致。
/// </summary>
public readonly struct GridPoint : IEquatable<GridPoint>
{
    /// <summary>构造坐标。</summary>
    public GridPoint(int x, int y)
    {
        X = x;
        Y = y;
    }

    /// <summary>列。</summary>
    public int X { get; }

    /// <summary>行。</summary>
    public int Y { get; }

    /// <inheritdoc />
    public bool Equals(GridPoint other) => X == other.X && Y == other.Y;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is GridPoint other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => unchecked((X * 397) ^ Y);

    /// <summary>形如 <c>(3,7)</c> 的诊断文本。</summary>
    public override string ToString() =>
        "(" + X.ToString(CultureInfo.InvariantCulture) + "," + Y.ToString(CultureInfo.InvariantCulture) + ")";

    /// <summary>相等比较。</summary>
    public static bool operator ==(GridPoint left, GridPoint right) => left.Equals(right);

    /// <summary>不等比较。</summary>
    public static bool operator !=(GridPoint left, GridPoint right) => !left.Equals(right);
}
