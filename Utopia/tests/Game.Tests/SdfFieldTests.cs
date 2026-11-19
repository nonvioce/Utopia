using System;
using GameCore.World;
using Xunit;

namespace Game.Tests
{
    /// <summary>
    /// SDF 距离场黄金对照(07 §7.5 / 08 §8.4):随机掩码 × 100 组,
    /// 精确平方欧氏距离必须与暴力最近点搜索逐格一致。
    /// </summary>
    public class SdfFieldTests
    {
        [Fact]
        public void DistanceSquared_MatchesBruteForce_100RandomMasks()
        {
            var rng = new Random(20261023);
            int size = SdfField.ChunkCells;
            var mask = new byte[size * size];
            var dist = new int[size * size];
            var brute = new int[size * size];

            for (int trial = 0; trial < 100; trial++)
            {
                for (int i = 0; i < mask.Length; i++)
                    mask[i] = rng.Next(2) == 0 ? SdfField.Grass : SdfField.Stone;

                for (byte type = SdfField.Grass; type <= SdfField.Stone; type++)
                {
                    SdfField.ComputeDistanceSquared(mask, size, type, dist);
                    BruteForce(mask, size, type, brute);
                    for (int i = 0; i < dist.Length; i++)
                    {
                        if (dist[i] != brute[i])
                            Assert.Fail($"trial {trial} type {type} cell {i}: edt={dist[i]} brute={brute[i]}");
                    }
                }
            }
        }

        [Fact]
        public void Top2_NearestTypeAndDistanceInvariants()
        {
            int cells = SdfField.ChunkCells * SdfField.ChunkCells;
            var mask = new byte[cells];
            // 左半草、右半石
            for (int y = 0; y < SdfField.ChunkCells; y++)
                for (int x = 0; x < SdfField.ChunkCells; x++)
                    mask[y * SdfField.ChunkCells + x] = x < 16 ? SdfField.Grass : SdfField.Stone;

            var t1 = new byte[cells];
            var d1 = new byte[cells];
            var t2 = new byte[cells];
            var d2 = new byte[cells];
            SdfField.ComputeTop2(mask, t1, d1, t2, d2);

            for (int y = 0; y < SdfField.ChunkCells; y++)
            {
                for (int x = 0; x < SdfField.ChunkCells; x++)
                {
                    int i = y * SdfField.ChunkCells + x;
                    byte own = mask[i];
                    Assert.Equal(own, t1[i]);
                    Assert.Equal(0, d1[i]);
                    Assert.NotEqual(own, t2[i]);
                    // 距中线 x=15/16 的距离:右侧草地格 → 石距离 ≥1
                    int expected = own == SdfField.Grass ? 16 - x : x - 15;
                    Assert.Equal(expected, d2[i]);
                }
            }
        }

        [Fact]
        public void ChannelTexture_SignedFieldCrossesZeroAtBoundary_AndIsDeterministic()
        {
            int cells = SdfField.ChunkCells * SdfField.ChunkCells;
            var mask = new byte[cells];
            for (int y = 0; y < SdfField.ChunkCells; y++)
                for (int x = 0; x < SdfField.ChunkCells; x++)
                    mask[y * SdfField.ChunkCells + x] = x < 16 ? SdfField.Grass : SdfField.Stone;

            int len = SdfField.TextureSize * SdfField.TextureSize * 4;
            var a = new byte[len];
            var b = new byte[len];
            SdfField.ComputeChannelTexture(mask, a);
            SdfField.ComputeChannelTexture(mask, b);
            Assert.Equal(a, b); // 逐位确定

            int ts = SdfField.TextureSize;
            // 草地深处 R>128,石地深处 R<128。
            Assert.True(a[(4 * ts + 4) * 4] > 128);
            Assert.True(a[(4 * ts + 60) * 4] < 128);
            // 边界两列(31,32 texel)的符号相反,跨越 128。
            int left = a[(32 * ts + 31) * 4];
            int right = a[(32 * ts + 32) * 4];
            Assert.True(left > 128);
            Assert.True(right < 128);
        }

        [Fact]
        public void DistanceSquared_SingleTypeChunk_SaturatesButDoesNotThrow()
        {
            int size = SdfField.ChunkCells;
            int cells = size * size;
            var mask = new byte[cells];
            Array.Fill(mask, SdfField.Stone);
            var dist = new int[cells];
            SdfField.ComputeDistanceSquared(mask, size, SdfField.Stone, dist);
            for (int i = 0; i < cells; i++) Assert.Equal(0, dist[i]);

            SdfField.ComputeDistanceSquared(mask, size, SdfField.Grass, dist);
            for (int i = 0; i < cells; i++) Assert.True(dist[i] > 0);

            var t1 = new byte[cells];
            var d1 = new byte[cells];
            var t2 = new byte[cells];
            var d2 = new byte[cells];
            SdfField.ComputeTop2(mask, t1, d1, t2, d2);
            for (int i = 0; i < cells; i++)
            {
                Assert.Equal(SdfField.Stone, t1[i]);
                Assert.Equal(0, d1[i]);
                Assert.Equal(255, d2[i]); // 远处类型饱和
            }
        }

        private static void BruteForce(ReadOnlySpan<byte> mask, int size, byte type, Span<int> output)
        {
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int best = int.MaxValue;
                    for (int yy = 0; yy < size; yy++)
                    {
                        for (int xx = 0; xx < size; xx++)
                        {
                            if (mask[yy * size + xx] != type) continue;
                            int dx = x - xx;
                            int dy = y - yy;
                            int d = dx * dx + dy * dy;
                            if (d < best) best = d;
                        }
                    }
                    output[y * size + x] = best;
                }
            }
        }
    }
}
