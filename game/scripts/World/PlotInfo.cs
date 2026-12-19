namespace Funfun.Game.World;

/// <summary>信息条用的地块只读快照；数值全部来自 World / Rules。</summary>
public readonly struct PlotInfo
{
    public PlotInfo(
        int plotValue,
        int x,
        int y,
        bool hasCrop,
        string cropName,
        int stage,
        int stageCount,
        bool mature,
        int water,
        bool fallowed,
        int harvestUnits,
        long sellValue,
        string planCropId,
        bool planEnabled,
        int preferredWorkerId,
        string preferredWorkerName,
        long stageProgress,
        long stageRequirement,
        bool waterNeeded)
    {
        PlotValue = plotValue;
        X = x;
        Y = y;
        HasCrop = hasCrop;
        CropName = cropName;
        Stage = stage;
        StageCount = stageCount;
        Mature = mature;
        Water = water;
        Fallowed = fallowed;
        HarvestUnits = harvestUnits;
        SellValue = sellValue;
        PlanCropId = planCropId;
        PlanEnabled = planEnabled;
        PreferredWorkerId = preferredWorkerId;
        PreferredWorkerName = preferredWorkerName;
        StageProgress = stageProgress;
        StageRequirement = stageRequirement;
        WaterNeeded = waterNeeded;
    }

    public int PlotValue { get; }

    public int X { get; }

    public int Y { get; }

    public bool HasCrop { get; }

    public string CropName { get; }

    public int Stage { get; }

    public int StageCount { get; }

    public bool Mature { get; }

    public int Water { get; }

    public bool Fallowed { get; }

    public int HarvestUnits { get; }

    public long SellValue { get; }

    /// <summary>种植计划作物 id；未启用计划时为空。</summary>
    public string PlanCropId { get; }

    /// <summary>种植计划是否启用。</summary>
    public bool PlanEnabled { get; }

    /// <summary>指定工人的实体 id；0 表示不限定。</summary>
    public int PreferredWorkerId { get; }

    /// <summary>指定工人的模板名；不限定或工人已不存在时为空。</summary>
    public string PreferredWorkerName { get; }

    /// <summary>当前阶段已累计进度（契约 Crop.StageProgress）；无作物时为 0。</summary>
    public long StageProgress { get; }

    /// <summary>当前阶段所需总进度（契约 Rules.Growth.StageRequirement）；无作物或已成熟时为 0。</summary>
    public long StageRequirement { get; }

    /// <summary>
    /// 是否缺水：沿用 WorldRoot.PlotSets / PlotView 的浇水窗口口径——
    /// 有作物、未成熟且 <c>Crop.WateredUntilTick &lt;= Tick</c>；只读组件，不推算规则。
    /// </summary>
    public bool WaterNeeded { get; }

    public bool IsEmpty => PlotValue == 0;

    public static PlotInfo Empty => default;
}
