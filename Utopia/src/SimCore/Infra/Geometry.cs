using System;

namespace SimCore.Infra
{
    /// <summary>
    /// 世界格坐标(01 §1.3):整数格 (x, y),右为 +x、下为 +y。
    /// 全模拟的坐标单位:移动/寻路/建造/事件载荷统一用 Cell,不做浮点插值(插值在表现层)。
    /// </summary>
    public readonly struct Cell : IEquatable<Cell>
    {
        /// <summary>格 x 坐标。</summary>
        public readonly int X;

        /// <summary>格 y 坐标。</summary>
        public readonly int Y;

        public Cell(int x, int y) { X = x; Y = y; }

        public static Cell operator +(Cell a, Cell b) => new Cell(a.X + b.X, a.Y + b.Y);
        public static Cell operator -(Cell a, Cell b) => new Cell(a.X - b.X, a.Y - b.Y);

        public static bool operator ==(Cell a, Cell b) => a.X == b.X && a.Y == b.Y;
        public static bool operator !=(Cell a, Cell b) => !(a == b);

        /// <summary>转为区块坐标(向下取整除法,负坐标也正确——C# 原生 / 向零截断不可用)。</summary>
        public ChunkPos ToChunk() => new ChunkPos(FloorDiv(X, ChunkPos.Size), FloorDiv(Y, ChunkPos.Size));

        public bool Equals(Cell other) => X == other.X && Y == other.Y;
        public override bool Equals(object? obj) => obj is Cell other && Equals(other);
        public override int GetHashCode() => unchecked(X * 73856093) ^ (Y * 19349663); // 常见散列组合,确定性
        public override string ToString() => $"({X},{Y})";

        /// <summary>数学意义的向下取整除法:floor(a/b),处理负坐标(C# / 向零截断不满足)。</summary>
        internal static int FloorDiv(int a, int b)
        {
            int q = a / b;
            // 仅当 a 与 b 异号且不能整除时,向零结果比 floor 大 1
            if ((a ^ b) < 0 && a % b != 0) q--;
            return q;
        }
    }

    /// <summary>
    /// 区块坐标(01 §1.3):区块 = 32×32 格,区块原点 = chunk×32(可为负)。
    /// 是加载/卸载、地形生成、SDF 管线脏标记的调度单位。
    /// </summary>
    public readonly struct ChunkPos : IEquatable<ChunkPos>
    {
        /// <summary>区块边长(格),32。</summary>
        public const int Size = 32;

        /// <summary>区块 x 坐标(单位:区块)。</summary>
        public readonly int X;

        /// <summary>区块 y 坐标(单位:区块)。</summary>
        public readonly int Y;

        public ChunkPos(int x, int y) { X = x; Y = y; }

        /// <summary>区块左下角(原点)格坐标 = chunk×32。</summary>
        public Cell Origin() => new Cell(X * Size, Y * Size);

        public static bool operator ==(ChunkPos a, ChunkPos b) => a.X == b.X && a.Y == b.Y;
        public static bool operator !=(ChunkPos a, ChunkPos b) => !(a == b);

        public bool Equals(ChunkPos other) => X == other.X && Y == other.Y;
        public override bool Equals(object? obj) => obj is ChunkPos other && Equals(other);
        public override int GetHashCode() => unchecked(X * 19349663) ^ (Y * 83492791);
        public override string ToString() => $"chunk({X},{Y})";

        /// <summary>
        /// 区块 → 种子派生盐:把两个坐标 int 混成一个 u64(01 §4.1:区块生成种子 =
        /// worldSeed.Fork(ChunkHash(chunkPos)))。SplitMix64 单步混淆,同坐标恒同盐。
        /// </summary>
        public ulong Hash()
        {
            ulong z = ((ulong)(uint)X << 32) | (uint)Y;
            z += 0x9E3779B97F4A7C15;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
            return z ^ (z >> 31);
        }
    }
}
