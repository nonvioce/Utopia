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
/// dev-only 的最小内容集：5 种可种作物、2 种天气、10×10 地图与 8×8 地块。
/// 执照与研究只服务「成长面板 + 购买闭环」联调，不冒充正式数值。
/// 其余表为空；数值只用于联调，不代表设计口径。
/// </summary>
public sealed partial class DevContent : IContent
{
    public DevContent()
        : this(stress: false)
    {
    }

    public DevContent(bool stress)
        : this(stress, Array.Empty<ModInfo>())
    {
    }

    /// <param name="stress">true = 30×30 压测内容：64 地块、20 建筑、20 动物、10 工人。</param>
    /// <param name="mods">dev 扫描器从 modsRoot 读到的 mod；无 mod 时为空。</param>
    public DevContent(bool stress, IReadOnlyList<ModInfo> mods)
        : this(stress, mods, emptyLists: false)
    {
    }

    /// <param name="emptyLists">
    /// true = 空态检查/截图专用：全部列表内容表置空、新档无工人无库存；
    /// 保留作物/天气/地图/日历，让世界与 HUD 能正常启动。不影响默认内容。
    /// </param>
    public DevContent(bool stress, IReadOnlyList<ModInfo> mods, bool emptyLists)
    {
        IsStress = stress;
        EmptyLists = emptyLists;
        Mods = mods;
        Crops = new DevContentTable<CropDef>(BuildCrops(), c => c.Id);
        Skills = emptyLists ? Empty<SkillDef>() : new DevContentTable<SkillDef>(BuildSkills(), s => s.Id);
        Weathers = new DevContentTable<WeatherDef>(BuildWeathers(), w => w.Id);
        Buildings = emptyLists ? Empty<BuildingDef>() : new DevContentTable<BuildingDef>(BuildBuildings(), b => b.Id);
        Combinations = Empty<CombinationDef>();
        CombinationRecipes = emptyLists
            ? Empty<CombinationRecipeDef>()
            : new DevContentTable<CombinationRecipeDef>(BuildCombinationRecipes(), r => r.Id);
        FactoryRecipes = emptyLists
            ? Empty<FactoryRecipeDef>()
            : new DevContentTable<FactoryRecipeDef>(BuildFactoryRecipes(), r => r.Id);
        Workers = emptyLists ? Empty<WorkerDef>() : new DevContentTable<WorkerDef>(BuildWorkers(), w => w.Id);
        Equipment = emptyLists ? Empty<EquipmentDef>() : new DevContentTable<EquipmentDef>(BuildEquipment(), e => e.Id);
        Items = emptyLists ? Empty<ItemDef>() : new DevContentTable<ItemDef>(BuildItems(), i => i.Id);
        Lunches = Empty<LunchDef>();
        Animals = emptyLists ? Empty<AnimalDef>() : new DevContentTable<AnimalDef>(BuildAnimals(), a => a.Id);
        GatheringNodes = stress || emptyLists
            ? Empty<GatheringNodeDef>()
            : new DevContentTable<GatheringNodeDef>(BuildGatherNodes(), n => n.Id);
        LandParcels = stress || emptyLists
            ? Empty<LandParcelDef>()
            : new DevContentTable<LandParcelDef>(BuildLandParcels(), l => l.Id);
        Vehicles = emptyLists ? Empty<VehicleDef>() : new DevContentTable<VehicleDef>(BuildVehicles(), v => v.Id);
        Licenses = emptyLists ? Empty<LicenseDef>() : new DevContentTable<LicenseDef>(BuildLicenses(), l => l.Id);
        Research = emptyLists ? Empty<ResearchDef>() : new DevContentTable<ResearchDef>(BuildResearch(), r => r.Id);
        Requests = emptyLists ? Empty<RequestDef>() : new DevContentTable<RequestDef>(BuildRequests(), r => r.Id);
        Customers = new DevContentTable<CustomerDef>(BuildCustomers(), c => c.Id);
        Rivals = Empty<RivalDef>();
        Contests = emptyLists ? Empty<ContestDef>() : new DevContentTable<ContestDef>(BuildContests(), c => c.Id);
        RankingFarms = Empty<RankingFarmDef>();
        RankingCrops = Empty<RankingCropDef>();
        Pests = Empty<PestDef>();
        Events = Empty<EventDef>();
        Stories = emptyLists ? Empty<StoryDef>() : new DevContentTable<StoryDef>(BuildStories(), s => s.Id);
        DelayedEvents = Empty<DelayedEventDef>();
        EventLogs = emptyLists ? Empty<EventLogDef>() : new DevContentTable<EventLogDef>(BuildEventLogs(), d => d.Id);
        Bibles = emptyLists ? Empty<BibleDef>() : new DevContentTable<BibleDef>(BuildBibles(), b => b.Id);
        Investments = emptyLists ? Empty<InvestmentDef>() : new DevContentTable<InvestmentDef>(BuildInvestments(), i => i.Id);
        Places = emptyLists ? Empty<PlaceDef>() : new DevContentTable<PlaceDef>(BuildPlaces(), p => p.Id);
        Tours = emptyLists ? Empty<TourDef>() : new DevContentTable<TourDef>(BuildTours(), t => t.Id);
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
        Map = stress ? BuildStressMap() : BuildMap();
        // 普通档开局免费雇 3 人：2 名农夫占住房，1 台机器人不占住房、不吃午饭。
        // 压测档直接给 10 人，验证工人视图与对象池在规模下的稳定性。
        NewGame = new NewGameDef
        {
            Gold = 500,
            Workers = emptyLists
                ? Array.Empty<string>()
                : stress
                    ? new[] { "farmer", "farmer", "farmer_strong", "robot", "farmer", "farmer_strong", "robot", "farmer", "farmer_strong", "robot" }
                    : new[] { "farmer", "farmer", "robot" },
        };
        Tourism = new TourismDef();
        // 3 个槽位、1440 tick（dev 默认时间参数下一个月）自动刷新、手动刷新 80 金。
        SkillShop = new SkillShopDef
        {
            SlotCount = 3,
            RefreshTicks = 1440,
            RefreshCost = 80,
        };
    }

    /// <summary>压测内容标记；DevSimulation 用它选择 64 作物 / 20 建筑 / 20 动物布局。</summary>
    public bool IsStress { get; }

    /// <summary>空态检查/截图专用内容标记：列表表为空、无初始库存/工人。</summary>
    public bool EmptyLists { get; }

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

    public IReadOnlyList<ModInfo> Mods { get; }

    public IReadOnlyList<ModComponentSchema> ModComponents => Array.Empty<ModComponentSchema>();

    public IReadOnlyList<ModBlueprintDef> ModBlueprints => Array.Empty<ModBlueprintDef>();

    public IReadOnlyList<ModSystemInfo> ModSystems => Array.Empty<ModSystemInfo>();

    private static DevContentTable<T> Empty<T>() => new(Array.Empty<T>(), _ => string.Empty);
}
