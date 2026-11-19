using System;
using SimCore.Content;
using SimCore.Infra;
using DomainItem = SimCore.Domain.ItemCore;
using DomainEntity = SimCore.Domain.EntityCore;

namespace SimCore.Domain.FarmCore
{
    public sealed partial class FarmCore
    {
        /// <summary>收获品质:农耕方向进度 + 肥料品质 + 节气品质倍率;cell/day/harvestCount 确定性派生。</summary>
        private byte RollQuality(EntityId actor, PlotState plot, in CropDto crop, in CropTraits traits,
            Fp32 suitability)
        {
            Fp32 progress = actor.IsValid && _entityQuery.IsAlive(actor)
                ? _entityQuery.DirectionProgress(actor, (byte)Direction.Farm)
                : Fp32.Zero;
            progress = Fp32.Clamp(progress, Fp32.Zero, Fp32.One);
            byte fertQ = PlotFertilizerQuality(plot);
            Fp32 q = Fp32.FromRatio(1, 5) * progress
                     + Fp32.FromRatio(1, 5) * Fp32.FromInt(fertQ)
                       * ((progress * Fp32.FromInt(10) + Fp32.FromInt(2)) / Fp32.FromInt(12))
                     + Fp32.FromRatio(1, 100);
            Fp32 qualityFactor = crop.OffSeasonQualityMult
                                 + (Fp32.One - crop.OffSeasonQualityMult) * suitability;
            q = Fp32.Clamp(q * qualityFactor, Fp32.Zero, Fp32.One);
            Fp32 q2 = Fp32.Min(Fp32.FromRatio(3, 4), q * Fp32.FromInt(2));

            ulong seed = _worldSeed
                         ^ (ulong)(uint)plot.Cell.X * 73856093UL
                         ^ (ulong)(uint)plot.Cell.Y * 19349663UL
                         ^ (ulong)Calendar.DayOfYear(_tick)
                         ^ (ulong)plot.HarvestCount;
            RngStream rng = RngStream.Create(seed).Fork(RngSalts.Harvest);

            byte quality;
            if (fertQ >= 3 && rng.NextChance((q / Fp32.FromInt(2)).Raw, Fp32.OneRaw))
                quality = 3;
            else if (rng.NextChance(q.Raw, Fp32.OneRaw))
                quality = 2;
            else if (rng.NextChance(q2.Raw, Fp32.OneRaw) || fertQ >= 3)
                quality = 1;
            else
                quality = 0;
            byte max = crop.HarvestMaxQuality == 255
                ? (byte)3
                : (byte)Math.Min((byte)3, crop.HarvestMaxQuality);
            return (byte)Math.Clamp(quality, crop.HarvestMinQuality, max);
        }

        /// <summary>0x142 HarvestRequest:校验 → 枯死清理 / 正常收获。</summary>
        public void OnHarvestRequest(in SimEvent ev)
        {
            EntityId actor = ev.Target;
            if (!_entityQuery.IsAlive(actor)) return;
            var payload = _arena.GetRef<HarvestPayload>(ev.Payload);
            if (!_plots.TryGetValue(payload.PlotId, out PlotState? plot))
            {
                SimLog.Debug($"0x142 拒绝:地块 {payload.PlotId} 不存在");
                return;
            }
            if (!plot.Dead && !plot.Mature)
            {
                SimLog.Debug($"0x142 拒绝:地块 {payload.PlotId} 未成熟");
                return;
            }
            if (payload.Mode == 0 && !InReach(actor, plot.Cell))
            {
                SimLog.Debug($"0x142 拒绝:{actor} 距离地块 {payload.PlotId} 过远");
                return;
            }
            if (plot.Dead)
            {
                ClearDead(actor, payload.PlotId, plot);
                return;
            }
            if (!_content.TryGetCrop(plot.CropId, out CropDto crop))
            {
                SimLog.Debug($"0x142 拒绝:作物 {plot.CropId} 数据缺失");
                return;
            }
            ResolveHarvest(actor, payload, plot, crop);
        }

        /// <summary>枯死清理:无产出/无留种/不报偷窃。</summary>
        private void ClearDead(EntityId actor, int plotId, PlotState plot)
        {
            _plotByCell.Remove(plot.Cell);
            _plots.Remove(plotId);
            var cleared = new HarvestedPayload(plotId, plot.CropId, 0, actor, 0, 0,
                plot.HarvestCount, 1);
            uint h = _arena.Alloc(cleared);
            _bus.Publish(SimEvent.Broadcast(EventIds.CropHarvested, actor, actor, Fp32.Zero, h));
        }

        /// <summary>正常收获:偷窃上报 → 品质/产量/经验 → 再生或移除 → 0x14A。</summary>
        private void ResolveHarvest(EntityId actor, in HarvestPayload payload, PlotState plot,
            in CropDto crop)
        {
            if (plot.Owner.IsValid && plot.Owner != actor)
            {
                var act = new ActReportPayload(ActTypes.Steal, plot.Owner, (uint)payload.PlotId);
                uint ah = _arena.Alloc(act);
                _bus.Publish(SimEvent.Directed(EventIds.ActReportRequest, actor, actor, Fp32.Zero, ah));
            }

            CropTraits traits = EvaluateTraits(plot.Genome, crop);
            Fp32 suitability = CropGrowth.Suitability(crop, Calendar.DayOfYear(_tick));
            byte quality = RollQuality(actor, plot, crop, traits, suitability);
            int totalYield = HarvestYields(actor, plot, crop, traits, suitability, quality);
            GrantHarvestExp(actor, crop);

            plot.HarvestCount++;
            plot.LastFamily = crop.Family;
            int regrowLeft = 0;
            if (crop.RegrowDays > 0)
            {
                plot.Mature = false;
                plot.RegrowDaysLeft = crop.RegrowDays;
                plot.Stage = plot.StageCount;
                plot.StageProgress = Fp32.Zero;
                regrowLeft = plot.RegrowDaysLeft;
            }
            else
            {
                _plotByCell.Remove(plot.Cell);
                _plots.Remove(payload.PlotId);
            }

            var result = new HarvestedPayload(payload.PlotId, plot.CropId, totalYield, actor, quality,
                regrowLeft, plot.HarvestCount, 0);
            uint h = _arena.Alloc(result);
            _bus.Publish(SimEvent.Broadcast(EventIds.CropHarvested, actor, actor,
                Fp32.FromInt(totalYield), h));
        }

        private void GrantHarvestExp(EntityId actor, in CropDto crop)
        {
            ushort skill = _content.SkillIdOf("skill:farming");
            if (skill == 0) return;
            int expValue = Math.Max(1, crop.HarvestExp);
            var exp = new DomainEntity.ExpGrantPayload(expValue, skill);
            uint h = _arena.Alloc(exp);
            _bus.Publish(SimEvent.Directed(EventIds.ExpGrantRequest, actor, default,
                Fp32.FromInt(expValue), h));
        }

        /// <summary>收获产物:产量 × 基因/肥力/耕地/节气/病虫害/肥料;留种按概率,首收保底 1 粒。</summary>
        private int HarvestYields(EntityId actor, PlotState plot, in CropDto crop, in CropTraits traits,
            Fp32 suitability, byte quality)
        {
            int total = 0;
            ref RngStream harvestRng = ref _entityQuery.RngOf(actor, RngSalts.Harvest);
            Fp32 ownerYield = _entityQuery.GetStat(actor, SimCore.Components.StatKey.CropYield);
            Fp32 farmlandBonus = plot.IsFarmland ? Fp32.FromRatio(6, 5) : Fp32.One;
            Fp32 progress = actor.IsValid && _entityQuery.IsAlive(actor)
                ? Fp32.Clamp(_entityQuery.DirectionProgress(actor, (byte)Direction.Farm),
                    Fp32.Zero, Fp32.One)
                : Fp32.Zero;
            Fp32 fertYield = PlotFertilizerYield(plot);
            Fp32 yieldFactor = Fp32.Clamp(Fp32.One + traits.Yield + ownerYield,
                Fp32.FromRatio(1, 4), Fp32.FromInt(3));
            yieldFactor = yieldFactor * plot.Fertility * farmlandBonus
                * CropGrowth.YieldMultiplier(crop, suitability)
                * (Fp32.One - plot.Pest * Fp32.FromRatio(1, 2))
                * (Fp32.One + fertYield);

            for (int i = 0; i < crop.Yields.Length; i++)
            {
                int min = crop.Yields[i].CountMin;
                int max = crop.Yields[i].CountMax;
                max += (progress * Fp32.FromInt(10) * crop.HarvestMaxIncreasePerFarmingLevel)
                    .ToIntFloor();
                int baseQty = min >= max ? min : harvestRng.NextInt(min, max + 1);
                int extra = 0;
                Fp32 extraChance = Fp32.Min(Fp32.FromRatio(9, 10), crop.ExtraHarvestChance);
                while (extra < 16 && harvestRng.NextChance(extraChance.Raw, Fp32.OneRaw)) extra++;
                int qty = Math.Max(1, (Fp32.FromInt(baseQty + extra) * yieldFactor).ToIntRounded());
                if (qty <= 0) continue;
                QueueTransfer(default, actor, crop.Yields[i].ItemId, qty,
                    DomainItem.TransferReasons.Craft, null, quality);
                total += qty;
            }

            Fp32 chance = crop.SeedReturnChance
                          + (quality >= 2 ? Fp32.FromRatio(1, 4) : Fp32.Zero)
                          + (progress.Raw >= Fp32.FromRatio(1, 2).Raw ? Fp32.FromRatio(3, 20) : Fp32.Zero);
            chance = Fp32.Min(Fp32.FromRatio(19, 20), chance);
            if (crop.SeedItemId != 0)
            {
                bool returned = harvestRng.NextChance(chance.Raw, Fp32.OneRaw);
                // 首收保底 1 粒:避免新手第一茬断种;之后按概率。
                if (!returned && plot.HarvestCount > 0) return total;
                int min = Math.Max(0, crop.SeedReturnMin);
                int max = Math.Max(min, crop.SeedReturnMax);
                int seeds = min >= max ? min : harvestRng.NextInt(min, max + 1);
                if (seeds <= 0) seeds = returned ? 1 : 0;
                if (seeds > 0)
                {
                    QueueTransfer(default, actor, crop.SeedItemId, seeds,
                        DomainItem.TransferReasons.Craft, plot.Genome, 0);
                    total += seeds;
                }
            }
            return total;
        }
    }
}
