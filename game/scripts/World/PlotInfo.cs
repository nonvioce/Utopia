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
        long sellValue)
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

    public bool IsEmpty => PlotValue == 0;

    public static PlotInfo Empty => default;
}
