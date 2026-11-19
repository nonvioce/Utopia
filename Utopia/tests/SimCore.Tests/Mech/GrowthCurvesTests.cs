using System;
using SimCore.Infra;
using SimCore.Mech;
using Xunit;

namespace SimCore.Tests.Mech
{
    /// <summary>GrowthCurves(03 §3.9):经验表查表/二分、熟练度档位、派生属性先加后乘。</summary>
    public class GrowthCurvesTests
    {
        private static GrowthParams Params(int maxLevel)
            => new GrowthParams(Fp32.One, Fp32.One, Fp32.Zero, maxLevel,
                new long[] { 0, 0, 100, 300, 600, 1000 });

        [Fact]
        public void ExpForLevel_ClampsToTable()
        {
            GrowthParams p = Params(5);
            Assert.Equal(0, GrowthCurves.ExpForLevel(0, in p));
            Assert.Equal(0, GrowthCurves.ExpForLevel(1, in p));
            Assert.Equal(100, GrowthCurves.ExpForLevel(2, in p));
            Assert.Equal(1000, GrowthCurves.ExpForLevel(5, in p));
            Assert.Equal(1000, GrowthCurves.ExpForLevel(99, in p));
        }

        [Fact]
        public void LevelForExp_BinarySearchBoundaries()
        {
            GrowthParams p = Params(5);
            Assert.Equal(1, GrowthCurves.LevelForExp(-5, in p));
            Assert.Equal(1, GrowthCurves.LevelForExp(0, in p));
            Assert.Equal(1, GrowthCurves.LevelForExp(99, in p));
            Assert.Equal(2, GrowthCurves.LevelForExp(100, in p));
            Assert.Equal(2, GrowthCurves.LevelForExp(299, in p));
            Assert.Equal(3, GrowthCurves.LevelForExp(300, in p));
            Assert.Equal(5, GrowthCurves.LevelForExp(1000, in p));
            Assert.Equal(5, GrowthCurves.LevelForExp(long.MaxValue, in p));

            GrowthParams single = Params(1);
            Assert.Equal(1, GrowthCurves.LevelForExp(999, in single));
        }

        [Fact]
        public void ProficiencyTier_LinearThresholds()
        {
            int[] thresholds = { 10, 25, 50 };
            Assert.Equal(0, GrowthCurves.ProficiencyTier(-1, thresholds));
            Assert.Equal(0, GrowthCurves.ProficiencyTier(9, thresholds));
            Assert.Equal(1, GrowthCurves.ProficiencyTier(10, thresholds));
            Assert.Equal(1, GrowthCurves.ProficiencyTier(24, thresholds));
            Assert.Equal(2, GrowthCurves.ProficiencyTier(25, thresholds));
            Assert.Equal(3, GrowthCurves.ProficiencyTier(50, thresholds));
            Assert.Equal(3, GrowthCurves.ProficiencyTier(999, thresholds));
            Assert.Equal(0, GrowthCurves.ProficiencyTier(999, ReadOnlySpan<int>.Empty));
        }

        [Fact]
        public void DeriveStats_AddThenMultiply_AndBufferClamp()
        {
            var primary = new PrimaryStats(Fp32.FromInt(10), Fp32.FromInt(8), Fp32.FromInt(6), Fp32.FromInt(4));
            var curve = new ClassCurve(new[]
            {
                Fp32.FromInt(2), // str→键1
                Fp32.FromInt(3), // agi→键2
                Fp32.FromInt(4), // int→键3
                Fp32.FromInt(5), // vit→键4
                Fp32.FromInt(6), // 越界主属性 → 0
            }, Fp32.FromRatio(1, 10));

            Span<StatPair> outStats = stackalloc StatPair[8];
            int n = GrowthCurves.DeriveStats(in primary, 5, in curve, outStats);
            Assert.Equal(5, n);
            // profFactor = 1 + 5×0.1 = 1.5
            Assert.Equal(30, outStats[0].Value.ToIntRounded()); // 2×10×1.5
            Assert.Equal(36, outStats[1].Value.ToIntRounded()); // 3×8×1.5
            Assert.Equal(36, outStats[2].Value.ToIntRounded()); // 4×6×1.5
            Assert.Equal(30, outStats[3].Value.ToIntRounded()); // 5×4×1.5
            Assert.Equal(0, outStats[4].Value.ToIntRounded());  // 越界主属性 = 0
            Assert.Equal(1, outStats[0].StatKey);
            Assert.Equal(5, outStats[4].StatKey);

            Span<StatPair> small = stackalloc StatPair[2];
            Assert.Equal(2, GrowthCurves.DeriveStats(in primary, 0, in curve, small));
        }
    }
}
