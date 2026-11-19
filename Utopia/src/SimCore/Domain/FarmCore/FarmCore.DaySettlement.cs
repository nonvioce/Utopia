using System;
using SimCore.Content;
using SimCore.Infra;
using DomainWorld = SimCore.Domain.WorldCore;

namespace SimCore.Domain.FarmCore
{
    public sealed partial class FarmCore
    {
        /// <summary>黎明结算:浇水旗标、肥料、肥力、虫害、再生、冻害、乌鸦。按 plotId 升序。</summary>
        private void DaySettlement()
        {
            int[] ids = new int[_plots.Count];
            _plots.Keys.CopyTo(ids, 0);
            Array.Sort(ids);
            bool winter = Calendar.SeasonOfTick(_tick) == 3;
            for (int i = 0; i < ids.Length; i++)
            {
                int plotId = ids[i];
                PlotState plot = _plots[plotId];
                plot.WateredYesterday = plot.WateredToday;
                plot.WateredToday = false;
                if (plot.Dead) continue;

                TickFertilizer(plot);
                if (plot.PestImmuneDays > 0) plot.PestImmuneDays--;
                if (plot.Pest.Raw > 0)
                    plot.Pest = Fp32.Max(plot.Pest - PestDecayPerDay, Fp32.Zero);
                else if (plot.CropId != 0 && plot.PestImmuneDays == 0)
                    RollPest(plotId, plot);

                UpdateFertility(plot);
                if (plot.RegrowDaysLeft > 0 && plot.WateredYesterday)
                {
                    plot.RegrowDaysLeft--;
                    if (plot.RegrowDaysLeft == 0)
                    {
                        plot.Mature = true;
                        var regrown = new RegrownPayload(plotId, plot.CropId, 0);
                        uint h = _arena.Alloc(regrown);
                        _bus.Publish(SimEvent.Broadcast(EventIds.CropRegrown, default, default,
                            Fp32.Zero, h));
                    }
                }
                if (winter) RollFrost(plotId, plot);
            }
            RollCrows();
        }

        private static void TickFertilizer(PlotState plot)
        {
            if (plot.FertilizerId == 0 || plot.FertilizerDaysLeft <= 0) return;
            plot.FertilizerDaysLeft--;
            if (plot.FertilizerDaysLeft == 0) plot.FertilizerId = 0;
        }

        private static void UpdateFertility(PlotState plot)
        {
            if (plot.CropId != 0)
                plot.Fertility = Fp32.Max(Fp32.FromRatio(1, 2), plot.Fertility - FertilityDecayPerDay);
            else
                plot.Fertility = Fp32.Min(Fp32.FromRatio(3, 2), plot.Fertility + FertilityRecoverPerDay);
        }

        /// <summary>每日虫害一掷;抗虫基因 + 节气病害加成。</summary>
        private void RollPest(int plotId, PlotState plot)
        {
            if (!_content.TryGetCrop(plot.CropId, out CropDto crop)) return;
            CropTraits traits = EvaluateTraits(plot.Genome, crop);
            int resistPct = Math.Clamp(
                ((crop.PestResistanceBase + traits.PestResist) * Fp32.FromInt(100)).ToIntFloor(), 0, 95);
            Fp32 suitability = CropGrowth.Suitability(crop, Calendar.DayOfYear(_tick));
            int chance = PestChancePerDay - PestChancePerDay * resistPct / 100;
            chance += (CropGrowth.PestAdd(crop, suitability) * Fp32.FromInt(1000)).ToIntRounded();
            chance = Math.Clamp(chance, 0, 1000);
            if (chance > 0 && _pestRng.NextChance(chance, 1000))
            {
                plot.Pest = PestOutbreakSeverity;
                var pest = new PestPayload(plotId, 0, plot.Pest);
                uint ph = _arena.Alloc(pest);
                _bus.Publish(SimEvent.Broadcast(EventIds.CropPest, default, default, plot.Pest, ph));
            }
        }

        /// <summary>冬季户外冻害:温度低于作物下限 - 耐寒扩宽时按差值掷;命中即枯萎。</summary>
        private void RollFrost(int plotId, PlotState plot)
        {
            if (plot.CropId == 0 || plot.Mature) return;
            if (!_content.TryGetCrop(plot.CropId, out CropDto crop)) return;
            CropTraits traits = EvaluateTraits(plot.Genome, crop);
            DomainWorld.ClimateSample climate = _worldQuery.SampleClimate(plot.Cell);
            Fp32 temp = Calendar.TemperatureBaseline(3, climate.Encoded);
            Fp32 threshold = crop.Env.TempMin - Fp32.Max(traits.Hardiness, Fp32.Zero);
            if (temp.Raw >= threshold.Raw) return;
            Fp32 chance = Fp32.Clamp((threshold - temp) / Fp32.FromInt(10),
                Fp32.Zero, Fp32.FromRatio(1, 2));
            if (_pestRng.NextChance(chance.Raw, Fp32.OneRaw))
                Wither(plotId, plot, 1);
        }

        /// <summary>乌鸦:16 块作物 1 次机会、30%、最多 4 次;稻草人半径内保护。</summary>
        private void RollCrows()
        {
            int cropCount = 0;
            int[] ids = new int[_plots.Count];
            _plots.Keys.CopyTo(ids, 0);
            Array.Sort(ids);
            for (int i = 0; i < ids.Length; i++)
                if (_plots[ids[i]].CropId != 0 && !_plots[ids[i]].Dead) cropCount++;
            int attempts = Math.Min(4, cropCount / 16);
            for (int a = 0; a < attempts; a++)
            {
                if (!_pestRng.NextChance(30, 100)) continue; // 30%
                int pick = _pestRng.NextInt(0, cropCount);
                int seen = 0;
                for (int i = 0; i < ids.Length; i++)
                {
                    PlotState plot = _plots[ids[i]];
                    if (plot.CropId == 0 || plot.Dead) continue;
                    if (seen++ != pick) continue;
                    if (plot.Stage <= 1) break;
                    if (HasScarecrow(plot.Cell, 9)) break;
                    Wither(ids[i], plot, 2);
                    break;
                }
            }
        }

        private bool HasScarecrow(Cell center, int radius)
        {
            for (int dy = -radius; dy <= radius; dy++)
                for (int dx = -radius; dx <= radius; dx++)
                    if (_worldQuery.GetBlock(new Cell(center.X + dx, center.Y + dy)) == ScarecrowBlock)
                        return true;
            return false;
        }

        /// <summary>稻草人方块 ID(WorldCore.BlockIds 追加;当前 92)。</summary>
        public const ushort ScarecrowBlock = 92;

        private void Wither(int plotId, PlotState plot, byte reason)
        {
            if (plot.Dead) return;
            plot.Dead = true;
            plot.DeathReason = reason;
            var doomed = new WitheredPayload(plotId, plot.CropId, reason);
            uint h = _arena.Alloc(doomed);
            _bus.Publish(SimEvent.Broadcast(EventIds.CropWithered, default, default, Fp32.Zero, h));
        }

        private Fp32 PlotFertilizerSpeed(PlotState plot)
        {
            if (plot.FertilizerId == 0 || !_content.TryGetFertilizer(plot.FertilizerId, out FertilizerDto f))
                return Fp32.Zero;
            return f.SpeedPct;
        }

        private Fp32 PlotFertilizerYield(PlotState plot)
        {
            if (plot.FertilizerId == 0 || !_content.TryGetFertilizer(plot.FertilizerId, out FertilizerDto f))
                return Fp32.Zero;
            return f.YieldPct;
        }

        private byte PlotFertilizerQuality(PlotState plot)
        {
            if (plot.FertilizerId == 0 || !_content.TryGetFertilizer(plot.FertilizerId, out FertilizerDto f))
                return 0;
            return f.QualityBoost;
        }
    }
}
