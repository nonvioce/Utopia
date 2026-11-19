using System.IO;
using SimCore.Content;
using SimCore.Domain.FarmCore;
using SimCore.Infra;
using Xunit;

namespace SimCore.Tests.Domain
{
    /// <summary>M7：作物节气适配度、真实生长天数与错季四层倍率。</summary>
    public sealed class M7FarmTests
    {
        private static CropDto Crop(byte[] terms, int growthDays)
        {
            var stages = new[]
            {
                new CropStageSpec(9000),
                new CropStageSpec(9000),
                new CropStageSpec(9000),
            };
            var yields = new[] { new CropYieldSpec(1, 2, 4) };
            var env = new EnvRange(Fp32.FromInt(0), Fp32.FromInt(40), Fp32.Zero, Fp32.One);
            return new CropDto(1, 1, stages, yields, env, Fp32.Zero, 0, terms, growthDays);
        }

        [Fact]
        public void 时令适配度_窗口内为1窗口外连续衰减()
        {
            CropDto crop = Crop(new byte[] { 0, 1 }, 90);
            Assert.Equal(Fp32.One.Raw, CropGrowth.Suitability(crop, 0).Raw);
            Assert.Equal(Fp32.Zero.Raw, CropGrowth.Suitability(crop, 180).Raw);

            // 单节气窗口:距离 3 个节气、falloff 6 → S = 0.5。
            CropDto solo = Crop(new byte[] { 0 }, 90);
            int day = SimCore.Infra.Calendar.TermStartDay(3);
            Assert.Equal(Fp32.FromRatio(1, 2).Raw, CropGrowth.Suitability(solo, day).Raw);
            // 距离 6 个节气 → S = 0。
            day = SimCore.Infra.Calendar.TermStartDay(6);
            Assert.Equal(Fp32.Zero.Raw, CropGrowth.Suitability(solo, day).Raw);
        }

        [Fact]
        public void 生长加速上限_保证至少一个游戏日()
        {
            CropDto crop = Crop(new byte[] { 0 }, 1);
            Assert.Equal(1 * SimClock.TicksPerDay, CropGrowth.TotalTicks(crop));
            Assert.Equal(Fp32.One.Raw, CropGrowth.MaxGrowthFactor(crop).Raw);
        }

        [Fact]
        public void 真实生长天数_按阶段均分()
        {
            CropDto crop = Crop(new byte[] { 0 }, 90);
            Assert.Equal(90 * SimClock.TicksPerDay / 3, CropGrowth.StageTicks(crop, 0));
            Assert.Equal(90 * SimClock.TicksPerDay / 3, CropGrowth.StageTicks(crop, 2));
        }

        [Fact]
        public void 家畜表_繁殖窗口与成长期()
        {
            ContentDB db = ContentDB.Load(Path.GetFullPath(
                Path.Combine(System.AppContext.BaseDirectory, "../../../../../data")));
            Assert.Empty(db.Errors);
            ushort goblin = db.RaceIdOf("race:goblin");
            Assert.NotEqual(0, goblin);
            Assert.True(db.TryGetLivestock(goblin, out LivestockDto dto));
            Assert.Equal(365, dto.MaturityDays);
            Assert.Equal(2, dto.BreedingTerms.Length);
            Assert.True(LivestockCalendar.IsBreedingTerm(dto, 0));
            Assert.False(LivestockCalendar.IsBreedingTerm(dto, 12));
        }

        [Fact]
        public void 错季四层倍率_按适配度插值()
        {
            CropDto crop = Crop(new byte[] { 0 }, 90);
            Fp32 good = Fp32.One;
            Fp32 bad = Fp32.Zero;

            Assert.Equal(Fp32.One.Raw, CropGrowth.YieldMultiplier(crop, good).Raw);
            Assert.Equal(Fp32.FromRatio(2, 5).Raw, CropGrowth.YieldMultiplier(crop, bad).Raw);
            Assert.Equal(Fp32.Zero.Raw, CropGrowth.PestAdd(crop, good).Raw);
            Assert.Equal(Fp32.FromRatio(2, 5).Raw, CropGrowth.PestAdd(crop, bad).Raw);
            Assert.Equal(Fp32.One.Raw, CropGrowth.InputMultiplier(crop, good).Raw);
            Assert.Equal(Fp32.FromRatio(3, 2).Raw, CropGrowth.InputMultiplier(crop, bad).Raw);
        }
    }
}
