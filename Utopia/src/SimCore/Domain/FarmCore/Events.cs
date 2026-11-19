using SimCore.Infra;

namespace SimCore.Domain.FarmCore
{
    /// <summary>
    /// FarmCore 事件载荷定义(04 §4.6)。
    /// 载荷经 TickArena 随 SimEvent.Payload 传递,tick 内消费完毕。
    /// </summary>

    /// <summary>0x140 PlantRequest 载荷(04 §4.6):种子 + 目标格。</summary>
    public readonly struct PlantPayload
    {
        /// <summary>目标格。</summary>
        public readonly Cell Cell;
        /// <summary>种子物品句柄。</summary>
        public readonly ushort SeedRef;

        public PlantPayload(Cell cell, ushort seedRef)
        {
            Cell = cell;
            SeedRef = seedRef;
        }
    }

    /// <summary>0x141 WaterRequest 载荷(04 §4.6)。</summary>
    public readonly struct WaterPayload
    {
        /// <summary>地块 ID。</summary>
        public readonly int PlotId;
        /// <summary>水量(0..1 增量)。</summary>
        public readonly Fp32 Amount;
        /// <summary>模式(0 手动 / 1 自动)。</summary>
        public readonly byte Mode;
        /// <summary>目标格(种田 v2:PlotId=0 时用于识别水格补水)。</summary>
        public readonly Cell Cell;

        public WaterPayload(int plotId, Fp32 amount, byte mode, Cell cell = default)
        {
            PlotId = plotId;
            Amount = amount;
            Mode = mode;
            Cell = cell;
        }
    }

    /// <summary>0x144 FertilizeRequest 载荷(M4):目标地块。</summary>
    public readonly struct FertilizePayload
    {
        /// <summary>地块 ID。</summary>
        public readonly int PlotId;
        /// <summary>选中的肥料物品(0 = 旧行为:按 fertilizer 标签找第一件)。</summary>
        public readonly ushort ItemRef;

        public FertilizePayload(int plotId, ushort itemRef = 0)
        {
            PlotId = plotId;
            ItemRef = itemRef;
        }
    }

    /// <summary>0x145 PesticideRequest 载荷(M4):目标地块。</summary>
    public readonly struct PesticidePayload
    {
        /// <summary>地块 ID。</summary>
        public readonly int PlotId;

        public PesticidePayload(int plotId)
        {
            PlotId = plotId;
        }
    }

    /// <summary>0x14C Fertilized 事实载荷(M4)。</summary>
    public readonly struct FertilizedPayload
    {
        public readonly int PlotId;
        public readonly Fp32 Fertility;
        public readonly ushort FertilizerId;
        public readonly int DaysLeft;

        public FertilizedPayload(int plotId, Fp32 fertility, ushort fertilizerId = 0, int daysLeft = 0)
        {
            PlotId = plotId;
            Fertility = fertility;
            FertilizerId = fertilizerId;
            DaysLeft = daysLeft;
        }
    }

    /// <summary>0x14D PesticideApplied 事实载荷(M4)。</summary>
    public readonly struct PesticideAppliedPayload
    {
        public readonly int PlotId;
        public readonly Fp32 Pest;

        public PesticideAppliedPayload(int plotId, Fp32 pest)
        {
            PlotId = plotId;
            Pest = pest;
        }
    }

    /// <summary>0x142 HarvestRequest 载荷(04 §4.6)。</summary>
    public readonly struct HarvestPayload
    {
        /// <summary>地块 ID。</summary>
        public readonly int PlotId;
        /// <summary>模式(0 手动,需 3 格内;1 农业机自动,免距离校验)。</summary>
        public readonly byte Mode;

        public HarvestPayload(int plotId, byte mode = 0)
        {
            PlotId = plotId;
            Mode = mode;
        }
    }

    /// <summary>0x143 CropCrossRequest 载荷(M2 选种):两块成熟同作物地块。</summary>
    public readonly struct CropCrossPayload
    {
        /// <summary>亲本地块 A。</summary>
        public readonly int PlotA;
        /// <summary>亲本地块 B。</summary>
        public readonly int PlotB;

        public CropCrossPayload(int plotA, int plotB)
        {
            PlotA = plotA;
            PlotB = plotB;
        }
    }

    /// <summary>0x146 CropPlanted 载荷(M2):播种成功。</summary>
    public readonly struct CropPlantedPayload
    {
        public readonly int PlotId;
        public readonly ushort CropId;
        public readonly Cell Cell;
        public readonly EntityId Owner;

        public CropPlantedPayload(int plotId, ushort cropId, Cell cell, EntityId owner)
        {
            PlotId = plotId;
            CropId = cropId;
            Cell = cell;
            Owner = owner;
        }
    }

    /// <summary>0x14B CropCrossed 载荷(M2):杂交品种性状(增量口径,0 = 中性)。</summary>
    public readonly struct CropCrossedPayload
    {
        public readonly ushort CropId;
        public readonly int PlotA;
        public readonly int PlotB;
        public readonly Fp32 Growth;
        public readonly Fp32 Yield;
        public readonly Fp32 PestResist;
        public readonly Fp32 Hardiness;

        public CropCrossedPayload(ushort cropId, int plotA, int plotB,
            Fp32 growth, Fp32 yield, Fp32 pestResist, Fp32 hardiness)
        {
            CropId = cropId;
            PlotA = plotA;
            PlotB = plotB;
            Growth = growth;
            Yield = yield;
            PestResist = pestResist;
            Hardiness = hardiness;
        }
    }

    /// <summary>0x148 CropGrown 载荷(04 §4.6):阶段阈值跨越(非每 tick)。</summary>
    public readonly struct CropGrowthPayload
    {
        /// <summary>地块 ID。</summary>
        public readonly int PlotId;
        /// <summary>新阶段(0 起)。</summary>
        public readonly byte Stage;
        /// <summary>作物句柄。</summary>
        public readonly ushort CropId;

        public CropGrowthPayload(int plotId, byte stage, ushort cropId)
        {
            PlotId = plotId;
            Stage = stage;
            CropId = cropId;
        }
    }

    /// <summary>0x149 CropPest 载荷(04 §4.6):虫害爆发。</summary>
    public readonly struct PestPayload
    {
        /// <summary>地块 ID。</summary>
        public readonly int PlotId;
        /// <summary>虫害类型(第一版恒 0 = 通用虫害)。</summary>
        public readonly byte PestType;
        /// <summary>严重度(0..1)。</summary>
        public readonly Fp32 Severity;

        public PestPayload(int plotId, byte pestType, Fp32 severity)
        {
            PlotId = plotId;
            PestType = pestType;
            Severity = severity;
        }
    }

    /// <summary>0x14A CropHarvested 载荷(04 §4.6)。</summary>
    /// <summary>0x147 CropWithered 载荷(种田 v2):枯萎/死亡。</summary>
    public readonly struct WitheredPayload
    {
        public readonly int PlotId;
        public readonly ushort CropId;
        public readonly byte Reason;

        public WitheredPayload(int plotId, ushort cropId, byte reason)
        {
            PlotId = plotId;
            CropId = cropId;
            Reason = reason;
        }
    }

    /// <summary>0x14E CropRegrown 载荷(种田 v2):再生倒计时归零。</summary>
    public readonly struct RegrownPayload
    {
        public readonly int PlotId;
        public readonly ushort CropId;
        public readonly int DaysLeft;

        public RegrownPayload(int plotId, ushort cropId, int daysLeft)
        {
            PlotId = plotId;
            CropId = cropId;
            DaysLeft = daysLeft;
        }
    }

    public readonly struct HarvestedPayload
    {
        /// <summary>地块 ID。</summary>
        public readonly int PlotId;
        /// <summary>作物句柄。</summary>
        public readonly ushort CropId;
        /// <summary>产量。</summary>
        public readonly int Yield;
        /// <summary>收获者。</summary>
        public readonly EntityId Actor;
        /// <summary>品质(0 凡 / 1 良 / 2 上 / 3 极)。</summary>
        public readonly byte Quality;
        /// <summary>再生倒计时(0 = 地块已移除)。</summary>
        public readonly int RegrowLeft;
        /// <summary>已收获次数。</summary>
        public readonly int HarvestCount;
        /// <summary>标志位(1 = 枯死清理,无产出)。</summary>
        public readonly byte Flags;

        public HarvestedPayload(int plotId, ushort cropId, int yield, EntityId actor,
            byte quality = 0, int regrowLeft = 0, int harvestCount = 0, byte flags = 0)
        {
            PlotId = plotId;
            CropId = cropId;
            Yield = yield;
            Actor = actor;
            Quality = quality;
            RegrowLeft = regrowLeft;
            HarvestCount = harvestCount;
            Flags = flags;
        }
    }
}
