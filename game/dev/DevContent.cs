using Funfun.Sim.Content;
using Funfun.Sim.Spatial;

namespace Funfun.Game.DevSim;

/// <summary>dev-only 的内容表：按 id 序数排序，句柄 = 下标。</summary>
public sealed class DevContentTable<T> : IContentTable<T>
{
    private readonly List<T> _rows = new();
    private readonly Dictionary<string, int> _ids = new(StringComparer.Ordinal);

    public DevContentTable(IEnumerable<T> rows, Func<T, string> idOf)
    {
        foreach (T row in rows)
        {
            _rows.Add(row);
        }

        _rows.Sort((a, b) => string.CompareOrdinal(idOf(a), idOf(b)));
        for (int i = 0; i < _rows.Count; i++)
        {
            _ids[idOf(_rows[i])] = i;
        }
    }

    public int Count => _rows.Count;

    public T this[int handle] => _rows[handle];

    public bool Contains(int handle) => handle >= 0 && handle < _rows.Count;

    public bool TryGetHandle(string id, out int handle) => _ids.TryGetValue(id, out handle);

    public bool TryGet(string id, out T definition, out int handle)
    {
        if (_ids.TryGetValue(id, out handle))
        {
            definition = _rows[handle];
            return true;
        }

        definition = default;
        handle = -1;
        return false;
    }
}

/// <summary>
/// dev-only 的最小内容集：4 种作物、2 种天气、10×10 地图与 8×8 地块。
/// 其余表为空；数值只用于联调，不代表设计口径。
/// </summary>
public sealed class DevContent : IContent
{
    public DevContent()
    {
        Crops = new DevContentTable<CropDef>(BuildCrops(), c => c.Id);
        Skills = Empty<SkillDef>();
        Weathers = new DevContentTable<WeatherDef>(BuildWeathers(), w => w.Id);
        Buildings = Empty<BuildingDef>();
        Combinations = Empty<CombinationDef>();
        CombinationRecipes = Empty<CombinationRecipeDef>();
        FactoryRecipes = Empty<FactoryRecipeDef>();
        Workers = Empty<WorkerDef>();
        Equipment = Empty<EquipmentDef>();
        Items = Empty<ItemDef>();
        Lunches = Empty<LunchDef>();
        Animals = Empty<AnimalDef>();
        GatheringNodes = Empty<GatheringNodeDef>();
        LandParcels = Empty<LandParcelDef>();
        Vehicles = Empty<VehicleDef>();
        Licenses = Empty<LicenseDef>();
        Research = Empty<ResearchDef>();
        Requests = Empty<RequestDef>();
        Customers = Empty<CustomerDef>();
        Rivals = Empty<RivalDef>();
        Contests = Empty<ContestDef>();
        RankingFarms = Empty<RankingFarmDef>();
        RankingCrops = Empty<RankingCropDef>();
        Pests = Empty<PestDef>();
        Events = Empty<EventDef>();
        Stories = Empty<StoryDef>();
        DelayedEvents = Empty<DelayedEventDef>();
        EventLogs = Empty<EventLogDef>();
        Bibles = Empty<BibleDef>();
        Investments = Empty<InvestmentDef>();
        Places = Empty<PlaceDef>();
        Tours = Empty<TourDef>();
        Characters = Empty<CharacterDef>();
        ChipModels = Empty<ChipModelDef>();
        ChipItems = Empty<ChipItemDef>();

        Time = new TimeDef();
        Calendar = BuildCalendar();
        Constants = new ConstantsDef
        {
            InitialWater = 50,
            WaterMin = 0,
            WaterMax = 100,
            WaterBonusBp = 12000,
            WaterWindowTicks = 120,
            WaterSettleTicks = 72000,
        };
        Tuning = new TuningDef();
        Map = BuildMap();
        NewGame = new NewGameDef { Gold = 500 };
        Tourism = new TourismDef();
        SkillShop = new SkillShopDef();
    }

    public int SchemaVersion => 1;

    public ContentFingerprint Fingerprint => new(0, 0, 0);

    public TimeDef Time { get; }

    public CalendarDef Calendar { get; }

    public ConstantsDef Constants { get; }

    public TuningDef Tuning { get; }

    public MapDef Map { get; }

    public NewGameDef NewGame { get; }

    public TourismDef Tourism { get; }

    public SkillShopDef SkillShop { get; }

    public IContentTable<CropDef> Crops { get; }

    public IContentTable<SkillDef> Skills { get; }

    public IContentTable<WeatherDef> Weathers { get; }

    public IContentTable<BuildingDef> Buildings { get; }

    public IContentTable<CombinationDef> Combinations { get; }

    public IContentTable<CombinationRecipeDef> CombinationRecipes { get; }

    public IContentTable<FactoryRecipeDef> FactoryRecipes { get; }

    public IContentTable<WorkerDef> Workers { get; }

    public IContentTable<EquipmentDef> Equipment { get; }

    public IContentTable<ItemDef> Items { get; }

    public IContentTable<LunchDef> Lunches { get; }

    public IContentTable<AnimalDef> Animals { get; }

    public IContentTable<GatheringNodeDef> GatheringNodes { get; }

    public IContentTable<LandParcelDef> LandParcels { get; }

    public IContentTable<VehicleDef> Vehicles { get; }

    public IContentTable<LicenseDef> Licenses { get; }

    public IContentTable<ResearchDef> Research { get; }

    public IContentTable<RequestDef> Requests { get; }

    public IContentTable<CustomerDef> Customers { get; }

    public IContentTable<RivalDef> Rivals { get; }

    public IContentTable<ContestDef> Contests { get; }

    public IContentTable<RankingFarmDef> RankingFarms { get; }

    public IContentTable<RankingCropDef> RankingCrops { get; }

    public IContentTable<PestDef> Pests { get; }

    public IContentTable<EventDef> Events { get; }

    public IContentTable<StoryDef> Stories { get; }

    public IContentTable<DelayedEventDef> DelayedEvents { get; }

    public IContentTable<EventLogDef> EventLogs { get; }

    public IContentTable<BibleDef> Bibles { get; }

    public IContentTable<InvestmentDef> Investments { get; }

    public IContentTable<PlaceDef> Places { get; }

    public IContentTable<TourDef> Tours { get; }

    public IContentTable<CharacterDef> Characters { get; }

    public IContentTable<ChipModelDef> ChipModels { get; }

    public IContentTable<ChipItemDef> ChipItems { get; }

    public IReadOnlyList<WeatherWeekDef> WeatherWeeks => Array.Empty<WeatherWeekDef>();

    public bool TryGetWeatherWeek(int month, int week, out WeatherWeekDef definition)
    {
        definition = null;
        return false;
    }

    public IReadOnlyList<ModInfo> Mods => Array.Empty<ModInfo>();

    public IReadOnlyList<ModComponentSchema> ModComponents => Array.Empty<ModComponentSchema>();

    public IReadOnlyList<ModBlueprintDef> ModBlueprints => Array.Empty<ModBlueprintDef>();

    public IReadOnlyList<ModSystemInfo> ModSystems => Array.Empty<ModSystemInfo>();

    private static DevContentTable<T> Empty<T>() => new(Array.Empty<T>(), _ => string.Empty);

    private static IEnumerable<CropDef> BuildCrops()
    {
        yield return Crop("carrot", "胡萝卜", 1, 5, 30, 8);
        yield return Crop("corn", "玉米", 2, 7, 55, 14);
        yield return Crop("pumpkin", "南瓜", 3, 8, 80, 18);
        yield return Crop("tomato", "番茄", 0, 6, 40, 10);
    }

    private static CropDef Crop(string id, string name, int row, int yield, long price, long seed)
    {
        return new CropDef
        {
            Id = id,
            Name = name,
            Plantable = true,
            GrowTicks = 600,
            StageCount = 4,
            YieldUnits = yield,
            SellPrice = price,
            SeedCost = seed,
            WaterRangeMin = 10,
            WaterRangeMax = 90,
            Workload = new[] { 40, 40, 40, 40 },
            Seasons = Array.Empty<int>(),
            SpriteSheet = "res://assets/crops/crops.png",
            SpriteRow = row,
            StageFrames = new[] { 1, 2, 3, 4, 5 },
        };
    }

    private static IEnumerable<WeatherDef> BuildWeathers()
    {
        yield return new WeatherDef { Id = "rainy", Name = "雨", GrowBp = 9000, WaterPoints = 3, Rain = true };
        yield return new WeatherDef { Id = "sunny", Name = "晴", GrowBp = 10000, WaterPoints = 0, Rain = false };
    }

    private static CalendarDef BuildCalendar()
    {
        string[] hours = new string[24];
        for (int i = 0; i < hours.Length; i++)
        {
            hours[i] = i is >= 18 or <= 5 ? "rainy" : "sunny";
        }

        return new CalendarDef
        {
            Seasons = new[]
            {
                new SeasonDef("spring", "春", 0),
                new SeasonDef("summer", "夏", 0),
                new SeasonDef("autumn", "秋", 0),
                new SeasonDef("winter", "冬", 0),
            },
            HourlyWeather = hours,
        };
    }

    private static MapDef BuildMap()
    {
        var plots = new List<PlotSlotDef>(64);
        for (int y = 1; y <= 8; y++)
        {
            for (int x = 1; x <= 8; x++)
            {
                plots.Add(new PlotSlotDef(x, y, PlotUnlock.Initial));
            }
        }

        var roads = new List<GridPoint>();
        for (int i = 0; i < 10; i++)
        {
            roads.Add(new GridPoint(i, 0));
            roads.Add(new GridPoint(i, 9));
            roads.Add(new GridPoint(0, i));
            roads.Add(new GridPoint(9, i));
        }

        return new MapDef
        {
            Width = 10,
            Height = 10,
            TilesPerCell = 2,
            Plots = plots,
            Blocks = Array.Empty<MapBlockDef>(),
            WorkerSpawn = new GridPoint(0, 5),
            BarnDoor = new GridPoint(0, 0),
            Garages = new[] { new GridPoint(9, 5) },
            VisitorGate = new GridPoint(9, 0),
            VisitorQueue = new[] { new GridPoint(9, 1), new GridPoint(9, 2) },
            InitialRoads = roads,
        };
    }
}
