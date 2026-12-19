using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Rules;
using Funfun.Sim.Spatial;
using Funfun.Sim.State;
using Funfun.Sim.Time;

namespace Funfun.Game.DevSim;

/// <summary>dev-only 规则查询分片：只实现表现层与假模拟器自身用得到的部分，其余返回 0 / false / 空。</summary>
public sealed partial class DevRules
{
    // —— IPriceRules ——

    public long BasePrice(int cropHandle) =>
        Content.Crops[cropHandle].SellPrice + ContestBonus(cropHandle);

    /// <summary>夺冠加价：每场已夺冠赛事按作物原价 × 百分比累加，永久生效。</summary>
    public long ContestBonus(int cropHandle)
    {
        if (!Content.Crops.Contains(cropHandle))
        {
            return 0;
        }

        string cropId = Content.Crops[cropHandle].Id;
        long price = Content.Crops[cropHandle].SellPrice;
        long total = 0;
        for (int handle = 0; handle < Content.Contests.Count; handle++)
        {
            ContestDef def = Content.Contests[handle];
            if (!string.Equals(def.Crop, cropId, StringComparison.Ordinal)
                || !_owner.ContestStateOf(handle).Won)
            {
                continue;
            }

            total += price * Math.Max(0, def.PriceBonusPercent) / 100;
        }

        return total;
    }

    public int SaleBonusBp(int cropHandle) => 0;

    public long UnitPrice(in BarnSlot stack) => BasePrice(stack.CropHandle);

    public long RetailUnitPrice(in BarnSlot stack) => UnitPrice(stack);

    public long SaleValue(in BarnSlot stack, int units) => UnitPrice(stack) * units;

    public long DeliveryPay(int customerHandle, int cropHandle, long goodsGold) => goodsGold;

    public long SellValue(int cropHandle, int units, int quality = -1)
    {
        int available = CountUnits(cropHandle);
        int sold = Math.Min(Math.Max(units, 0), available);
        return BasePrice(cropHandle) * sold;
    }

    public long DeliveryPayout(int customerHandle, int cropHandle, int units) => SellValue(cropHandle, units);

    // —— ICropRules ——

    public bool IsPlantable(int cropHandle, int seasonIndex)
    {
        if (!Content.Crops.Contains(cropHandle) || !IsCropAllowed(cropHandle))
        {
            return false;
        }

        CropDef def = Content.Crops[cropHandle];
        return def.Plantable && SeasonAllows(def, seasonIndex);
    }

    public bool CanPlant(EntityId plot, int cropHandle)
    {
        if (!World.TryGet(plot, out Soil soil)
            || soil.Fallowed
            || World.Has<Crop>(plot)
            || !Content.Crops.Contains(cropHandle)
            || !IsCropAllowed(cropHandle))
        {
            return false;
        }

        CropDef def = Content.Crops[cropHandle];
        return def.Plantable && SeasonAllows(def, Date.SeasonIndex);
    }

    public int ConnectCount(EntityId plot, int cropHandle) => 1;

    public int HarvestUnits(EntityId plot, int cropHandle) => Content.Crops[cropHandle].YieldUnits;

    public int HarvestQuality(EntityId plot, int cropHandle) => 0;

    public int HarvestPriceBonus(EntityId plot, int cropHandle) => 0;

    public int StageCount(int cropHandle) => Content.Crops[cropHandle].StageCount;

    public int StageWorkload(int cropHandle, int stage) => 40;

    public int MinStageWorkload(int cropHandle, int stage) => 0;

    public int HarvestWorkload(int cropHandle, int power) => Content.Crops[cropHandle].HarvestWorkload;

    public long SowRequirement(int cropHandle) => RuleUnits.ProgressPerTick;

    // —— IGrowthRules ——

    public bool IsGrowthOwnedByWorkers() => false;

    public long StageRequirement(int cropHandle, int stage) => RuleUnits.ProgressPerTick;

    public long NaturalRate(EntityId plot) => RuleUnits.ProgressPerTick / 150;

    public long WorkRate(EntityId worker, EntityId plot, WorkKind task) => NaturalRate(plot);

    public long TicksToMature(EntityId plot)
    {
        if (!World.TryGet(plot, out Crop crop))
        {
            return 0;
        }

        if (crop.Mature)
        {
            return 0;
        }

        CropDef def = Content.Crops[crop.CropHandle];
        long remaining = (long)(def.StageCount - 1 - crop.Stage) * RuleUnits.ProgressPerTick
            + (RuleUnits.ProgressPerTick - crop.StageProgress);
        long rate = NaturalRate(plot);
        return rate <= 0 ? -1 : (remaining + rate - 1) / rate;
    }

    public int EffectiveWater(EntityId plot) => World.TryGet(plot, out Crop crop) ? crop.Water : 0;

    public int WaterDelta() => 0;

    public int HealthState(EntityId plot, int cropHandle) => 0;

    public long WaterWindowTicks() => Content.Constants.WaterWindowTicks;

    // —— IFieldRules ——

    public bool IsReservedCell(int x, int y) => false;

    public bool IsOccupiedCell(int x, int y) => false;

    public bool IsWalkable(int x, int y) => IsInBounds(x, y);

    public int GroundPowerAt(int x, int y) => 100;

    public int SeasonBonusPercentAt(int x, int y, int seasonIndex) => 0;

    public int CombinationQuantityPercentAt(int x, int y) => 0;

    public int PricePercentAt(int x, int y) => 0;

    public int TastePercentAt(int x, int y, int tasteIndex) => 0;

    public int WaterBonusAt(int x, int y) => 0;

    public bool AllSeasonAt(int x, int y) => false;

    public int BuildingCount() => 0;

    public int SiteCount() => 0;

    public bool HasBuilding(int buildingHandle) => false;

    public int ActiveCombinationCount() => 0;

    public int ActiveSaleBonusBp() => 0;

    public int MoveBonus() => 0;

    public int HarvestBonusBp() => 0;

    public int PopularOf(EntityId building) => 0;

    public int AppealOf(EntityId building) => 0;

    public bool HasEffectNear(BuildingEffect effect, int x, int y) => false;
}
