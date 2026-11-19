using System;
using SimCore.Content;
using SimCore.Infra;

namespace SimCore.Domain.FarmCore
{
    /// <summary>作物时令/生长纯函数(M7):节气适配度、阶段时长、错季倍率。</summary>
    public static class CropGrowth
    {
        /// <summary>时令适配度:窗口内 = 1,按节气环距离线性衰减到 0;空窗口 = 1(兼容旧数据)。</summary>
        public static Fp32 Suitability(in CropDto crop, int dayOfYear)
        {
            if (crop.PlantingTerms.Length == 0) return Fp32.One;
            byte term = Calendar.TermOfDay(dayOfYear);
            int best = TermCount;
            for (int i = 0; i < crop.PlantingTerms.Length; i++)
            {
                int d = Math.Abs(term - crop.PlantingTerms[i]);
                d = Math.Min(d, TermCount - d); // 节气环:0/23 相邻
                if (d < best) best = d;
            }
            if (best == 0) return Fp32.One;
            int falloff = Math.Clamp(crop.SuitabilityFalloffTerms, 1, 12);
            if (best >= falloff) return Fp32.Zero;
            return Fp32.FromRatio(falloff - best, falloff);
        }

        /// <summary>节气总数(24)。</summary>
        public const int TermCount = 24;

        /// <summary>阶段时长:GrowthDays > 0 时按总天数均分;否则用数据表 stage_ticks。</summary>
        public static int StageTicks(in CropDto crop, int stageIndex)
        {
            if (crop.Stages.Length == 0) return 1;
            if (crop.GrowthDays > 0)
                return Math.Max(1, crop.GrowthDays * SimClock.TicksPerDay / crop.Stages.Length);
            int idx = Math.Clamp(stageIndex, 0, crop.Stages.Length - 1);
            return Math.Max(1, crop.Stages[idx].StageTicks);
        }

        /// <summary>整株基础总时长(tick;至少 1 日)。</summary>
        public static int TotalTicks(in CropDto crop)
        {
            long total = 0;
            for (int i = 0; i < crop.Stages.Length; i++) total += StageTicks(crop, i);
            return (int)Math.Max(SimClock.TicksPerDay, total);
        }

        /// <summary>加速上限:保证任何加速后整株仍 ≥1 游戏日。</summary>
        public static Fp32 MaxGrowthFactor(in CropDto crop)
            => Fp32.FromRatio(TotalTicks(crop), SimClock.TicksPerDay);

        /// <summary>产量倍率:0.4 + 0.6S(默认下限)。</summary>
        public static Fp32 YieldMultiplier(in CropDto crop, Fp32 suitability)
            => crop.OffSeasonYieldMult + (Fp32.One - crop.OffSeasonYieldMult) * suitability;

        /// <summary>错季病害概率加成:(1-S) × 配置值。</summary>
        public static Fp32 PestAdd(in CropDto crop, Fp32 suitability)
            => crop.OffSeasonPestAdd * (Fp32.One - suitability);

        /// <summary>错季水肥消耗倍率:1 + (配置值-1) × (1-S)。</summary>
        public static Fp32 InputMultiplier(in CropDto crop, Fp32 suitability)
            => Fp32.One + (crop.OffSeasonInputMult - Fp32.One) * (Fp32.One - suitability);
    }
}
