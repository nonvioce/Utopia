namespace Funfun.Game.World;

/// <summary>建筑信息条快照：名称、占地、当前加工作业与可执行配方。</summary>
public readonly struct BuildingInfo
{
    public BuildingInfo(
        int buildingValue,
        int x,
        int y,
        int widthCells,
        int heightCells,
        string buildingName,
        bool isWorking,
        float progress,
        string recipeId,
        string recipeName,
        string outputName,
        int outputUnits,
        string inputSummary)
    {
        BuildingValue = buildingValue;
        X = x;
        Y = y;
        WidthCells = widthCells;
        HeightCells = heightCells;
        BuildingName = buildingName;
        IsWorking = isWorking;
        Progress = progress;
        RecipeId = recipeId;
        RecipeName = recipeName;
        OutputName = outputName;
        OutputUnits = outputUnits;
        InputSummary = inputSummary;
    }

    public int BuildingValue { get; }

    public int X { get; }

    public int Y { get; }

    public int WidthCells { get; }

    public int HeightCells { get; }

    public string BuildingName { get; }

    public bool IsWorking { get; }

    /// <summary>当前作业进度 0..1；空闲时为 0。</summary>
    public float Progress { get; }

    public string RecipeId { get; }

    public string RecipeName { get; }

    public string OutputName { get; }

    public int OutputUnits { get; }

    public string InputSummary { get; }

    public bool HasRecipe => RecipeId.Length > 0;

    public bool IsEmpty => BuildingValue == 0;

    public static BuildingInfo Empty => default;
}

/// <summary>动物信息条快照：饥饿状态、产出计时与饲料消耗。</summary>
public readonly struct AnimalInfo
{
    public AnimalInfo(
        int animalValue,
        int x,
        int y,
        string animalId,
        int animalHandle,
        string animalName,
        int feedCycles,
        bool hungry,
        bool needsFeed,
        int stock,
        int hungryStock,
        float progress,
        long ticksToProduce,
        string productName,
        int yieldUnits,
        string feedName,
        int feedUnits)
    {
        AnimalValue = animalValue;
        X = x;
        Y = y;
        AnimalId = animalId;
        AnimalHandle = animalHandle;
        AnimalName = animalName;
        FeedCycles = feedCycles;
        Hungry = hungry;
        NeedsFeed = needsFeed;
        Stock = stock;
        HungryStock = hungryStock;
        Progress = progress;
        TicksToProduce = ticksToProduce;
        ProductName = productName;
        YieldUnits = yieldUnits;
        FeedName = feedName;
        FeedUnits = feedUnits;
    }

    public int AnimalValue { get; }

    public int X { get; }

    public int Y { get; }

    public string AnimalId { get; }

    public int AnimalHandle { get; }

    public string AnimalName { get; }

    public int FeedCycles { get; }

    public bool Hungry { get; }

    public bool NeedsFeed { get; }

    public int Stock { get; }

    public int HungryStock { get; }

    /// <summary>当前产出周期进度 0..1；饥饿时为 0。</summary>
    public float Progress { get; }

    public long TicksToProduce { get; }

    public string ProductName { get; }

    public int YieldUnits { get; }

    public string FeedName { get; }

    public int FeedUnits { get; }

    public bool IsEmpty => AnimalValue == 0;

    public static AnimalInfo Empty => default;
}
