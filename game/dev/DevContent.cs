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
public sealed class DevContent : IContent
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

    /// <summary>6 条道具：四种 ItemKind 各至少 1 条；图标一律 0，本批不新增图片素材。</summary>
    private static IEnumerable<ItemDef> BuildItems()
    {
        yield return Item(
            "watering_can", "洒水壶", "补满全田水分", ItemKind.Water,
            value: 0, price: 30, have: 2, haveMax: 10);
        yield return Item(
            "fertilizer", "肥料", "给全田作物追加生长进度", ItemKind.Work,
            value: 20, price: 60, have: 1, haveMax: 9);
        yield return Item(
            "price_tag", "加价牌", "全田作物每单位加价 5 金", ItemKind.Price,
            value: 5, price: 80, have: 0, haveMax: 5);
        yield return Item(
            "grow_spray", "增产喷剂", "全田作物额外增产 1 单位", ItemKind.Quantity,
            value: 1, price: 120, have: 0, haveMax: 3);
        yield return Item(
            "compost", "堆肥", "大幅追加全田作物生长进度", ItemKind.Work,
            value: 40, price: 100, have: 0, haveMax: 3);
        yield return Item(
            "sprinkler", "自动喷灌", "补满全田水分", ItemKind.Water,
            value: 0, price: 150, have: 0, haveMax: 2);
    }

    private static ItemDef Item(
        string id,
        string name,
        string description,
        ItemKind kind,
        int value,
        long price,
        int have,
        int haveMax)
    {
        return new ItemDef
        {
            Id = id,
            Name = name,
            Description = description,
            Kind = kind,
            Value = value,
            Price = price,
            Have = have,
            HaveMax = haveMax,
            Icon = 0,
        };
    }

    private static IEnumerable<SkillDef> BuildSkills()
    {
        // 6 条技能：3 普通、2 稀有、1 传说；效果只用契约现有的 SkillEffectType，数值只服务联调。
        yield return Skill(
            "crop_tender",
            "勤快之手",
            "浇水窗口延长 20%，更适合忙碌的早晨。",
            price: 120,
            weight: 10000,
            rarity: SkillRarity.Common,
            new SkillEffectDef(SkillEffectType.WaterWindowBp, 2000));
        yield return Skill(
            "good_harvest",
            "好收成",
            "每次收获的产量提高 15%。",
            price: 180,
            weight: 10000,
            rarity: SkillRarity.Common,
            new SkillEffectDef(SkillEffectType.YieldBp, 1500));
        yield return Skill(
            "green_thumb",
            "绿拇指",
            "作物生长速度提高 15%。",
            price: 150,
            weight: 10000,
            rarity: SkillRarity.Common,
            new SkillEffectDef(SkillEffectType.GrowBp, 1500));
        yield return Skill(
            "market_sense",
            "市场嗅觉",
            "卖出作物时售价提高 25%。",
            price: 360,
            weight: 4000,
            rarity: SkillRarity.Rare,
            new SkillEffectDef(SkillEffectType.SellBp, 2500));
        yield return Skill(
            "seed_saver",
            "省种能手",
            "每次收获额外多收 2 单位。",
            price: 420,
            weight: 4000,
            rarity: SkillRarity.Rare,
            new SkillEffectDef(SkillEffectType.YieldFlat, 2));
        yield return Skill(
            "golden_season",
            "黄金季节",
            "生长速度与售价各提高 30%，传说中的丰收祝福。",
            price: 900,
            weight: 1000,
            rarity: SkillRarity.Legendary,
            new SkillEffectDef(SkillEffectType.GrowBp, 3000),
            new SkillEffectDef(SkillEffectType.SellBp, 3000));
    }

    private static SkillDef Skill(
        string id,
        string name,
        string description,
        long price,
        int weight,
        SkillRarity rarity,
        params SkillEffectDef[] effects)
    {
        return new SkillDef
        {
            Id = id,
            Name = name,
            Description = description,
            Price = price,
            Weight = weight,
            Rarity = rarity,
            Effects = effects,
        };
    }

    private static IEnumerable<CropDef> BuildCrops()
    {
        // 四维口味（鲜味、食感、香气、外观）只服务评鉴计分，不参与生长或售价。
        yield return Crop("carrot", "胡萝卜", 1, 5, 30, 8, new[] { 12, 8, 6, 10 });
        yield return Crop("corn", "玉米", 2, 7, 55, 14, new[] { 9, 11, 7, 6 });
        yield return Crop("pumpkin", "南瓜", 3, 8, 80, 18, new[] { 14, 9, 11, 16 });
        yield return Crop("tomato", "番茄", 0, 6, 40, 10, new[] { 10, 8, 7, 13 });
        // 第 29 批：草莓只由「草莓执照」放开，用来验证 CropLocked → 购买执照后变可种。
        yield return Crop("strawberry", "草莓", 0, 9, 95, 22, new[] { 20, 15, 13, 22 });
        // 产物也走作物表（契约里 AnimalProduced / FactoryJobCompleted 用 CropHandle）。
        yield return Product("egg", "鸡蛋", 0, 0, 12, new[] { 7, 5, 4, 6 });
        yield return Product("milk", "牛奶", 0, 1, 20);
        yield return Product("flour", "面粉", 1, 0, 35);
        yield return Product("stew", "炖菜", 1, 2, 130);
        // 采集点产物也走作物表：Gathered 与仓库槽都用 CropHandle。
        yield return Product("apple", "苹果", 0, 0, 24);
        yield return Product("stone", "石料", 0, 0, 15);
    }

    private static CropDef Crop(
        string id,
        string name,
        int row,
        int yield,
        long price,
        long seed,
        IReadOnlyList<int> taste = null)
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
            Taste = taste ?? Array.Empty<int>(),
            SpriteSheet = "res://assets/crops/crops.png",
            SpriteRow = row,
            StageFrames = new[] { 1, 2, 3, 4, 5 },
        };
    }

    private static CropDef Product(
        string id,
        string name,
        int row,
        int column,
        long price,
        IReadOnlyList<int> taste = null)
    {
        return new CropDef
        {
            Id = id,
            Name = name,
            Plantable = false,
            GrowTicks = 0,
            StageCount = 1,
            YieldUnits = 1,
            SellPrice = price,
            SeedCost = 0,
            WaterRangeMin = 0,
            WaterRangeMax = 100,
            Workload = Array.Empty<int>(),
            Seasons = Array.Empty<int>(),
            Taste = taste ?? Array.Empty<int>(),
            SpriteSheet = "res://assets/ui/icons.png",
            SpriteRow = row,
            StageFrames = new[] { column },
        };
    }

    /// <summary>
    /// 3 张执照：草莓执照是唯一锁住内容的执照；另外两张开局默认解锁，
    /// 只用于让「覆盖建筑 / 配方」的展示行也有真实内容可查。
    /// </summary>
    private static IEnumerable<LicenseDef> BuildLicenses()
    {
        yield return new LicenseDef
        {
            Id = "strawberry_license",
            Name = "草莓执照",
            Description = "允许种植与销售草莓。",
            Kind = LicenseKind.Crop,
            Targets = new[] { "strawberry" },
            Cost = 160,
            UnlockedByDefault = false,
        };
        yield return new LicenseDef
        {
            Id = "market_license",
            Name = "商店执照",
            Description = "允许建造商店；开局默认解锁。",
            Kind = LicenseKind.Building,
            Targets = new[] { "shop" },
            Cost = 220,
            UnlockedByDefault = true,
        };
        yield return new LicenseDef
        {
            Id = "craft_license",
            Name = "加工执照",
            Description = "允许使用炖菜相关配方；开局默认解锁。",
            Kind = LicenseKind.Recipe,
            Targets = new[] { "stew_pot", "veggie_stew" },
            Cost = 260,
            UnlockedByDefault = true,
        };
    }

    /// <summary>
    /// 4 项研究组成 3 层树：土壤学 → 胡萝卜育种 → 南瓜育种，另有一条土壤学 → 草莓栽培。
    /// 效果只做展示；dev 的售价公式尚未接入研究加成（与技能数值同口径）。
    /// </summary>
    private static IEnumerable<ResearchDef> BuildResearch()
    {
        yield return MakeResearch(
            "soil_study", "土壤学", "研究土壤肥力，提升全局售价。",
            cost: 100, requires: string.Empty,
            effect: ResearchEffect.SellBp, target: string.Empty, value: 300);
        yield return MakeResearch(
            "carrot_breed", "胡萝卜育种", "改良胡萝卜品种，提高胡萝卜售价。",
            cost: 180, requires: "soil_study",
            effect: ResearchEffect.CropSellBp, target: "carrot", value: 500);
        yield return MakeResearch(
            "pumpkin_breed", "南瓜育种", "继续改良南瓜，提高南瓜售价。",
            cost: 240, requires: "carrot_breed",
            effect: ResearchEffect.CropSellBp, target: "pumpkin", value: 700);
        yield return MakeResearch(
            "strawberry_study", "草莓栽培", "研究草莓的栽培与保存，提高草莓售价。",
            cost: 260, requires: "soil_study",
            effect: ResearchEffect.CropSellBp, target: "strawberry", value: 600);
    }

    private static ResearchDef MakeResearch(
        string id,
        string name,
        string description,
        long cost,
        string requires,
        ResearchEffect effect,
        string target,
        int value)
    {
        return new ResearchDef
        {
            Id = id,
            Name = name,
            Description = description,
            Cost = cost,
            Requires = requires,
            Effect = effect,
            Target = target,
            Value = value,
        };
    }

    /// <summary>
    /// 3 处场所：农夫市集只需建筑数量、茶馆要求建成商店，天文台要求南瓜育种研究。
    /// 条件只用于联调；正式口径由模拟层内容表提供。
    /// </summary>
    private static IEnumerable<PlaceDef> BuildPlaces()
    {
        yield return new PlaceDef
        {
            Id = "farmers_market",
            Name = "农夫市集",
            Description = "把农产品摆到集市上卖，提升全局售价。",
            Cost = 300,
            RequiresBuildings = 3,
            Effect = PlaceEffect.SaleBonusBp,
            EffectValue = 200,
            TermExplain = "建成任意 3 栋建筑",
        };
        yield return new PlaceDef
        {
            Id = "tea_house",
            Name = "茶馆",
            Description = "游客歇脚的地方，提升满意度。",
            Cost = 420,
            RequiresBuilding = "shop",
            Effect = PlaceEffect.Satisfaction,
            EffectValue = 5,
            TermExplain = "建成商店",
        };
        yield return new PlaceDef
        {
            Id = "observatory",
            Name = "天文台",
            Description = "夜间观星，提升观光吸引力。",
            Cost = 600,
            RequiresResearch = "pumpkin_breed",
            Effect = PlaceEffect.TourAppeal,
            EffectValue = 6,
            TermExplain = "完成研究 南瓜育种",
        };
    }

    /// <summary>
    /// 3 处观光点：农场巡游只需建筑数量，谷仓品鉴要求番茄库存，星光露营要求草莓。
    /// 开局能发现前两处；草莓要买执照后才会种下，留给截图与 smoke 一行「未发现」。
    /// 评分与掉落数值只服务联调，不代表正式口径。
    /// </summary>
    private static IEnumerable<TourDef> BuildTours()
    {
        yield return new TourDef
        {
            Id = "barn_tasting",
            Name = "谷仓品鉴",
            Num = 8,
            ScoreBase = 120,
            Appeal = 6,
            Popular = 4,
            ExecCost = 30,
            CooldownMonths = 1,
            DiscoverBuilding = "barn",
            MoneyMin = 60,
            MoneyMax = 90,
            RatioItem = 50,
            DropItems = new[] { new TourDropDef(100, "fertilizer") },
        };
        yield return new TourDef
        {
            Id = "farm_walk",
            Name = "农场巡游",
            Num = 6,
            ScoreBase = 100,
            Appeal = 4,
            Popular = 2,
            ExecCost = 20,
            CooldownMonths = 1,
            MinBuildings = 3,
            MoneyMin = 40,
            MoneyMax = 70,
        };
        yield return new TourDef
        {
            Id = "starlight",
            Name = "星光露营",
            Num = 12,
            ScoreBase = 140,
            Appeal = 8,
            Popular = 6,
            ExecCost = 45,
            CooldownMonths = 2,
            DiscoverCrop = "strawberry",
            MoneyMin = 80,
            MoneyMax = 120,
            ResearchMin = 1,
            ResearchMax = 2,
            RatioResearchPoint = 40,
            RatioItem = 70,
            DropItems = new[]
            {
                new TourDropDef(60, "compost"),
                new TourDropDef(100, "grow_spray"),
            },
        };
    }

    /// <summary>
    /// 2 条剧情：丰收节邀请（开局可用，两个分支节点）与远方的信（第 1 个月后上架）。
    /// 金币、赠礼与浇水数值只服务联调，不代表正式平衡。
    /// </summary>
    private static IEnumerable<StoryDef> BuildStories()
    {
        yield return new StoryDef
        {
            Id = "festival_invite",
            Title = "丰收节邀请",
            Month = 0,
            Body = "村长托人带来口信：丰收节要办了，集市缺一个懂农活的人帮忙。",
            Choices = new[]
            {
                new StoryChoiceDef
                {
                    Id = "go_market",
                    Label = "去集市帮忙",
                    Next = "market_help",
                },
                new StoryChoiceDef
                {
                    Id = "stay_farm",
                    Label = "留在农场干活",
                    GoldDelta = 30,
                    WaterAll = true,
                },
            },
            Nodes = new[]
            {
                new StoryNodeDef(
                    "market_help",
                    "你在集市上忙到傍晚，摊主们凑了一份谢礼。",
                    new[]
                    {
                        new StoryChoiceDef
                        {
                            Id = "take_gift",
                            Label = "收下谢礼",
                            GoldDelta = 120,
                            GiftCrop = "carrot",
                            GiftUnits = 2,
                        },
                        new StoryChoiceDef
                        {
                            Id = "give_village",
                            Label = "把谢礼捐给村里",
                            GoldDelta = -100,
                            WaterAll = true,
                        },
                    }),
            },
        };
        yield return new StoryDef
        {
            Id = "star_letter",
            Title = "远方的信",
            Month = 1,
            Body = "第二个月，一封来自远方的信落在了农场的信箱里。",
            Choices = new[]
            {
                new StoryChoiceDef
                {
                    Id = "read_letter",
                    Label = "读完来信",
                    GoldDelta = 40,
                    GiftCrop = "egg",
                    GiftUnits = 2,
                },
            },
        };
    }

    /// <summary>
    /// 2 位每天轮换的顾客：早餐店收鸡蛋、奶站收牛奶；数量都取 2，
    /// 便于 smoke 用固定库存断言扣货与金币差额。数值只服务联调。
    /// </summary>
    private static IEnumerable<CustomerDef> BuildCustomers()
    {
        yield return new CustomerDef
        {
            Id = "egg_breakfast",
            Name = "早餐店",
            Crop = "egg",
            Units = 2,
            BonusBp = 1000,
            Taste = TasteKind.Umami,
            TastePremiumBp = 800,
            Source = "dev",
        };
        yield return new CustomerDef
        {
            Id = "milk_stand",
            Name = "奶站",
            Crop = "milk",
            Units = 2,
            BonusBp = 800,
            Taste = TasteKind.Sweet,
            TastePremiumBp = 600,
            Source = "dev",
        };
    }

    /// <summary>
    /// 3 场评鉴：两场蛋类（一胜一负）、一场草莓（库存不足）。
    /// 作物与数量由内容表固定，表现层只展示；数值只服务联调，不代表正式平衡。
    /// </summary>
    private static IEnumerable<ContestDef> BuildContests()
    {
        yield return new ContestDef
        {
            Id = "egg_show",
            Name = "鲜蛋品鉴",
            Crop = "egg",
            RequiredUnits = 2,
            EntryFee = 20,
            ScorePerUnit = 25,
            QualityBonusBp = 2000,
            MinScore = 60,
            PrizeGold = 220,
            SecondPrizeBp = 6000,
            ThirdPrizeBp = 3000,
            // 鸡蛋原价 12：25% 加价 = 3 金，便于 smoke 直接断言金额。
            PriceBonusPercent = 25,
            PopularBonusPercent = 3,
            Type = ContestType.TasteSum,
            RivalCount = 2,
            RivalBaseScore = 40,
            RivalSpread = 8,
        };
        yield return new ContestDef
        {
            Id = "egg_expo",
            Name = "蛋品博览会",
            Crop = "egg",
            RequiredUnits = 2,
            EntryFee = 15,
            ScorePerUnit = 20,
            QualityBonusBp = 1000,
            MinScore = 80,
            PrizeGold = 160,
            SecondPrizeBp = 5000,
            ThirdPrizeBp = 2000,
            PriceBonusPercent = 2,
            PopularBonusPercent = 2,
            Type = ContestType.TasteSum,
            RivalCount = 3,
            RivalBaseScore = 300,
            RivalSpread = 20,
        };
        yield return new ContestDef
        {
            Id = "berry_show",
            Name = "草莓品鉴会",
            Crop = "strawberry",
            RequiredUnits = 2,
            EntryFee = 10,
            ScorePerUnit = 30,
            QualityBonusBp = 0,
            MinScore = 80,
            PrizeGold = 180,
            SecondPrizeBp = 6000,
            ThirdPrizeBp = 3000,
            PriceBonusPercent = 3,
            PopularBonusPercent = 2,
            Type = ContestType.TasteSum,
            RivalCount = 1,
            RivalBaseScore = 90,
            RivalSpread = 5,
        };
    }

    /// <summary>
    /// 3 笔投资：面包坊可追加，粮仓基金一次性，磨坊股份可追加但波动更大。
    /// 分红与波动只做界面展示，dev 不在月末结算。
    /// </summary>
    private static IEnumerable<InvestmentDef> BuildInvestments()
    {
        yield return new InvestmentDef
        {
            Id = "bakery_bond",
            Name = "面包坊债券",
            Description = "面包坊的分红债券，可以追加份额。",
            Cost = 260,
            CostUpPercent = 25,
            MonthlyDividend = 40,
            VolatilityBp = 1000,
            SellBonusBp = 50,
        };
        yield return new InvestmentDef
        {
            Id = "silo_fund",
            Name = "粮仓基金",
            Description = "一次性入股，不可追加。",
            Cost = 300,
            CostUpPercent = 0,
            MonthlyDividend = 55,
            VolatilityBp = 0,
            SellBonusBp = 0,
        };
        yield return new InvestmentDef
        {
            Id = "mill_share",
            Name = "磨坊股份",
            Description = "磨坊股份，可以追加，分红波动更大。",
            Cost = 480,
            CostUpPercent = 15,
            MonthlyDividend = 70,
            VolatilityBp = 2000,
            SellBonusBp = 80,
        };
    }

    private static IEnumerable<WorkerDef> BuildWorkers()
    {
        // 数值只用于联调：农夫占住房、吃午饭；壮农夫更贵、力量更高；机器人不占住房。
        yield return Worker(
            "farmer", "农夫", power: 100, brain: 10, hireCost: 120, salary: 30,
            isRobot: false, sprite: "res://assets/actors/farmer.png");
        yield return Worker(
            "farmer_strong", "壮农夫", power: 160, brain: 10, hireCost: 220, salary: 45,
            isRobot: false, sprite: "res://assets/actors/farmer_buba.png");
        yield return Worker(
            "robot", "机器人", power: 80, brain: 40, hireCost: 300, salary: 0,
            isRobot: true, sprite: "res://assets/actors/farmer_buba.png");
    }

    private static WorkerDef Worker(
        string id,
        string name,
        int power,
        int brain,
        long hireCost,
        long salary,
        bool isRobot,
        string sprite)
    {
        return new WorkerDef
        {
            Id = id,
            Name = name,
            Power = power,
            Brain = brain,
            Stamina = 100,
            HireCost = hireCost,
            Salary = salary,
            IsRobot = isRobot,
            LunchCrop = isRobot ? string.Empty : "corn",
            LunchUnits = isRobot ? 0 : 1,
            LunchHour = 12,
            SpriteSheet = sprite,
            SpriteRow = 0,
        };
    }

    private static IEnumerable<EquipmentDef> BuildEquipment()
    {
        yield return new EquipmentDef
        {
            Id = "cart",
            Name = "手推车",
            Cost = 140,
            WorkBonusBp = 3000,
        };
        yield return new EquipmentDef
        {
            Id = "hoe",
            Name = "锄头",
            Cost = 60,
            WorkBonusBp = 1500,
        };
    }

    private static IEnumerable<BuildingDef> BuildBuildings()
    {
        // 占地按源图内容像素 ÷ 16 向上取整，和表现层 3 倍比例尺一致；
        // 不要再把 6 格宽的房屋塞进 1 格。
        yield return Building("house_a", "住宅", 5, 8, housing: 2);
        yield return Building("house_b", "木屋", 8, 8, housing: 1);
        yield return Building("workshop", "加工坊", 4, 8);
        yield return Building("coop", "鸡舍", 4, 8);
        yield return Building("barn", "畜舍", 7, 8);
        yield return Building("warehouse", "仓库", 5, 6);
        yield return Building("granary", "粮仓", 2, 5);
        yield return Building("shop", "商店", 3, 3);
    }

    private static BuildingDef Building(string id, string name, int width, int height, int housing = 0)
    {
        return new BuildingDef
        {
            Id = id,
            Name = name,
            WidthCells = width,
            HeightCells = height,
            Housing = housing,
            BuildCost = 100,
            BuildTicks = 0,
            Upkeep = 0,
            Removal = 0,
            SeasonBonusPercent = Array.Empty<int>(),
        };
    }

    private static IEnumerable<AnimalDef> BuildAnimals()
    {
        yield return Animal("chicken", "鸡", "egg", 3, 420, "corn", 1, 120);
        yield return Animal("cow", "奶牛", "milk", 5, 600, "corn", 2, 320);
    }

    private static AnimalDef Animal(
        string id,
        string name,
        string product,
        int yield,
        int produceTicks,
        string feed,
        int feedUnits,
        long buyCost)
    {
        return new AnimalDef
        {
            Id = id,
            Name = name,
            BuyCost = buyCost,
            FeedCrop = feed,
            FeedUnits = feedUnits,
            GrowTicks = 0,
            ProduceTicks = produceTicks,
            Product = product,
            YieldUnits = yield,
        };
    }

    /// <summary>
    /// 3 个采集点：老橡树与碎石坡全季开放，红叶林只在秋季开放（开局春季，面板可观察季节关闭）。
    /// 坐标全部落在草地空格，避开道路、地块、建筑与畜栏。
    /// </summary>
    private static IEnumerable<GatheringNodeDef> BuildGatherNodes()
    {
        yield return GatheringNode(
            "oak_grove", "老橡树", GatheringKind.Tree, "apple",
            gatherGold: 2, maxUnits: 3, regrowTicks: 240, seasons: Array.Empty<int>(), x: 4, y: 2);
        yield return GatheringNode(
            "stone_pit", "碎石坡", GatheringKind.Mountain, "stone",
            gatherGold: 0, maxUnits: 2, regrowTicks: 360, seasons: Array.Empty<int>(), x: 8, y: 4);
        yield return GatheringNode(
            "maple_grove", "红叶林", GatheringKind.Tree, "apple",
            gatherGold: 4, maxUnits: 2, regrowTicks: 480, seasons: new[] { 2 }, x: 1, y: 20);
    }

    private static GatheringNodeDef GatheringNode(
        string id,
        string name,
        GatheringKind kind,
        string crop,
        long gatherGold,
        int maxUnits,
        int regrowTicks,
        IReadOnlyList<int> seasons,
        int x,
        int y)
    {
        return new GatheringNodeDef
        {
            Id = id,
            Name = name,
            Kind = kind,
            Crop = crop,
            GatherGold = gatherGold,
            MaxUnits = maxUnits,
            RegrowTicks = regrowTicks,
            Seasons = seasons,
            X = x,
            Y = y,
        };
    }

    /// <summary>
    /// 2 种车辆：手推车可升到 3 级，货运马车更贵但 1 级载重更大。数值只用于联调。
    /// </summary>
    private static IEnumerable<VehicleDef> BuildVehicles()
    {
        yield return Vehicle(
            "handcart", "手推车", "cart", buyCost: 160, capacity: 4,
            speedBp: 9000, cargoBp: 0, upgradeCost: 120, upgradeCapacity: 3, maxLevel: 3);
        yield return Vehicle(
            "wagon", "货运马车", "wagon", buyCost: 320, capacity: 8,
            speedBp: 8000, cargoBp: 1000, upgradeCost: 200, upgradeCapacity: 4, maxLevel: 2);
    }

    private static VehicleDef Vehicle(
        string id,
        string name,
        string type,
        long buyCost,
        int capacity,
        int speedBp,
        int cargoBp,
        long upgradeCost,
        int upgradeCapacity,
        int maxLevel)
    {
        return new VehicleDef
        {
            Id = id,
            Name = name,
            Type = type,
            BuyCost = buyCost,
            Capacity = capacity,
            SpeedBp = speedBp,
            CargoBp = cargoBp,
            UpgradeCost = upgradeCost,
            UpgradeCapacity = upgradeCapacity,
            MaxLevel = maxLevel,
        };
    }

    private static IEnumerable<RequestDef> BuildRequests()
    {
        // 两条开局可接的委托，需求只用现有 4 种作物；数值只服务联调，不代表正式玩法口径。
        yield return new RequestDef
        {
            Id = "carrot_order",
            Name = "农场早餐",
            Requirements = new[]
            {
                new RequestRequirementDef("carrot", 6),
                new RequestRequirementDef("corn", 4),
            },
            Months = 1,
            RewardGold = 150,
            AvailableAtStart = true,
            Comment = "早餐店要一批胡萝卜和玉米，接单后一个月内交齐。",
        };
        yield return new RequestDef
        {
            Id = "harvest_fair",
            Name = "丰收集市",
            Requirements = new[]
            {
                new RequestRequirementDef("pumpkin", 3),
                new RequestRequirementDef("tomato", 6),
            },
            Months = 2,
            RewardGold = 220,
            AvailableAtStart = true,
            Comment = "丰收集市需要南瓜和番茄装点摊位，期限两个月。",
        };
    }

    private static IEnumerable<BibleDef> BuildBibles()
    {
        // 契约 BibleDef 只有 Name/Kind/Target/Rank：不臆造说明文本。
        // Kind=crop 对应可种植作物；Kind=product 对应 AnimalProduced / FactoryJobCompleted 的产物。
        yield return Bible("carrot", "胡萝卜", "crop", "carrot", 1);
        yield return Bible("corn", "玉米", "crop", "corn", 2);
        yield return Bible("pumpkin", "南瓜", "crop", "pumpkin", 3);
        yield return Bible("tomato", "番茄", "crop", "tomato", 4);
        yield return Bible("egg", "鸡蛋", "product", "egg", 5);
        yield return Bible("milk", "牛奶", "product", "milk", 6);
        yield return Bible("flour", "面粉", "product", "flour", 7);
    }

    private static BibleDef Bible(string id, string name, string kind, string target, int rank)
    {
        return new BibleDef
        {
            Id = id,
            Name = name,
            Kind = kind,
            Target = target,
            Rank = rank,
        };
    }

    /// <summary>
    /// 8 条日志模板：Id 排序后句柄稳定；表现层只按 handle 读，不按 Id 硬编码。
    /// <c>{0}</c> 由模拟层写入的 <see cref="Funfun.Sim.State.EventLogEntry.Value"/> 替换。
    /// </summary>
    private static IEnumerable<EventLogDef> BuildEventLogs()
    {
        yield return EventLog("log_planted", "播种", "种下了作物（{0} 株）", LogTrigger.CropPlanted, "farm");
        yield return EventLog("log_matured", "成熟", "有作物成熟了", LogTrigger.CropMatured, "farm");
        yield return EventLog("log_harvested", "收获", "收获作物 {0} 单位", LogTrigger.CropHarvested, "farm");
        yield return EventLog("log_sold", "卖货", "卖货收入 {0} 金", LogTrigger.CropSold, "market");
        yield return EventLog("log_factory_done", "加工完成", "加工完成 {0} 单位", LogTrigger.FactoryJobCompleted, "market");
        yield return EventLog("log_fed", "喂食", "喂了 {0} 头动物", LogTrigger.AnimalsFed, "animal");
        yield return EventLog("log_animal_bought", "买动物", "买了一只动物", LogTrigger.AnimalBought, "animal");
        yield return EventLog("log_item_bought", "买道具", "买了道具，现有 {0}", LogTrigger.ItemBought, "shop");
        yield return EventLog("log_gathered", "采集", "采集到 {0} 单位", LogTrigger.Gathered, "farm");
        yield return EventLog("log_vehicle_bought", "买车", "买了一辆车", LogTrigger.VehicleBought, "market");
        yield return EventLog("log_vehicle_upgraded", "升级车辆", "车辆升到 {0} 级", LogTrigger.VehicleUpgraded, "market");
    }

    private static EventLogDef EventLog(
        string id,
        string name,
        string text,
        LogTrigger trigger,
        string kind)
    {
        return new EventLogDef
        {
            Id = id,
            Name = name,
            Text = text,
            Trigger = trigger,
            Kind = kind,
        };
    }

    private static IEnumerable<FactoryRecipeDef> BuildFactoryRecipes()
    {
        yield return new FactoryRecipeDef
        {
            Id = "mill_flour",
            Name = "磨面粉",
            Description = "把玉米磨成面粉。",
            Building = "workshop",
            Inputs = new[] { new FactoryInputDef("corn", 1) },
            OutputCrop = "flour",
            OutputUnits = 1,
            DurationTicks = 240,
            ElementWeights = new[] { 10000, 0, 0, 0, 0, 0, 0, 0 },
        };
        yield return new FactoryRecipeDef
        {
            Id = "stew_pot",
            Name = "炖菜预制",
            Description = "胡萝卜和南瓜在加工坊里慢炖成一份炖菜。",
            Building = "workshop",
            Inputs = new[]
            {
                new FactoryInputDef("carrot", 2),
                new FactoryInputDef("pumpkin", 1),
            },
            OutputCrop = "stew",
            OutputUnits = 1,
            DurationTicks = 120,
            ElementWeights = new[] { 5000, 5000, 0, 0, 0, 0, 0, 0 },
        };
    }

    private static IEnumerable<CombinationRecipeDef> BuildCombinationRecipes()
    {
        yield return new CombinationRecipeDef
        {
            Id = "veggie_stew",
            Name = "蔬菜炖锅",
            Description = "胡萝卜和南瓜慢炖成一锅热菜。",
            Inputs = new[]
            {
                new FactoryInputDef("carrot", 3),
                new FactoryInputDef("pumpkin", 2),
            },
            OutputCrop = "stew",
            OutputUnits = 1,
            GoldCost = 20,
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
            hours[i] = i >= 19 ? "rainy" : "sunny";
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

    /// <summary>
    /// 3 块待售土地，对应 BuildMap 追加的 64–66 号 Purchase 槽位。
    /// id 前缀保证内容表按 id 排序后仍与购买顺序一致；第二块带山石。
    /// </summary>
    private static IEnumerable<LandParcelDef> BuildLandParcels()
    {
        yield return new LandParcelDef
        {
            Id = "land_01_north",
            Name = "北边空地",
            Description = "紧挨着现有耕地，买下就能播种。",
            Cost = 120,
            PlotIndex = 64,
            LargeBlockPercent = 0,
            Obstacle = false,
        };
        yield return new LandParcelDef
        {
            Id = "land_02_rocky",
            Name = "乱石坡",
            Description = "坡上压着一堆碎石，先清障才能开垦。",
            Cost = 160,
            PlotIndex = 65,
            LargeBlockPercent = 10,
            Obstacle = true,
            ObstacleName = "碎石堆",
            ClearCost = 40,
        };
        yield return new LandParcelDef
        {
            Id = "land_03_back",
            Name = "后山空地",
            Description = "要先把前面的地买下来才能继续开辟。",
            Cost = 200,
            PlotIndex = 66,
            LargeBlockPercent = 20,
            Obstacle = false,
        };
    }

    /// <summary>
    /// 30×30 压测地图：左上 8×8 = 64 块初始耕地，下方两排摆 20 栋建筑，
    /// 顶部 3 行放 20 只动物。无道路/水池，避免与压测实体抢格。
    /// </summary>
    private static MapDef BuildStressMap()
    {
        var plots = new List<PlotSlotDef>(64);
        for (int y = 3; y <= 10; y++)
        {
            for (int x = 1; x <= 8; x++)
            {
                plots.Add(new PlotSlotDef(x, y, PlotUnlock.Initial));
            }
        }

        return new MapDef
        {
            Width = 30,
            Height = 30,
            TilesPerCell = 2,
            Plots = plots,
            Blocks = Array.Empty<MapBlockDef>(),
            WorkerSpawn = new GridPoint(1, 11),
            BarnDoor = new GridPoint(10, 11),
            Garages = new[]
            {
                new GridPoint(13, 28), new GridPoint(16, 28), new GridPoint(23, 28),
            },
            VisitorGate = new GridPoint(29, 29),
            VisitorQueue = new[]
            {
                new GridPoint(28, 29), new GridPoint(27, 29), new GridPoint(26, 29),
            },
            InitialRoads = Array.Empty<GridPoint>(),
        };
    }

    private static MapDef BuildMap()
    {
        // 28×30 竖屏地图：比例接近 1080×1920 的可视区，相机 cover 后
        // 整屏都是农场；左侧 8×8 耕地，右侧三排建筑，底部水池/畜栏/入口。
        // 耕地下方 y=15 追加 3 个 Purchase 槽位，由 land.json 的待售土地购买解锁。
        var plots = new List<PlotSlotDef>(67);
        for (int y = 6; y <= 13; y++)
        {
            for (int x = 2; x <= 9; x++)
            {
                plots.Add(new PlotSlotDef(x, y, PlotUnlock.Initial));
            }
        }

        plots.Add(new PlotSlotDef(2, 15, PlotUnlock.Purchase));
        plots.Add(new PlotSlotDef(3, 15, PlotUnlock.Purchase));
        plots.Add(new PlotSlotDef(4, 15, PlotUnlock.Purchase));

        var roads = new List<GridPoint>();
        for (int x = 0; x < 28; x++)
        {
            roads.Add(new GridPoint(x, 0));
            roads.Add(new GridPoint(x, 5));
            roads.Add(new GridPoint(x, 14));
            roads.Add(new GridPoint(x, 18));
            roads.Add(new GridPoint(x, 27));
            roads.Add(new GridPoint(x, 29));
        }

        for (int y = 0; y < 30; y++)
        {
            roads.Add(new GridPoint(0, y));
            roads.Add(new GridPoint(10, y));
            roads.Add(new GridPoint(27, y));
        }

        return new MapDef
        {
            Width = 28,
            Height = 30,
            TilesPerCell = 2,
            Plots = plots,
            // 水池 3×2，放在畜栏上方，避开所有工作/游客路径。
            Blocks = new[] { new MapBlockDef(3, 20, 3, 2, MapBlockKind.Water) },
            WorkerSpawn = new GridPoint(1, 5),
            BarnDoor = new GridPoint(18, 18),
            // 车库：底部草地三格，按声明顺序分配给买下的车。
            Garages = new[] { new GridPoint(14, 28), new GridPoint(15, 28), new GridPoint(16, 28) },
            VisitorGate = new GridPoint(27, 28),
            VisitorQueue = new[] { new GridPoint(26, 28), new GridPoint(25, 28), new GridPoint(24, 28) },
            InitialRoads = roads,
        };
    }
}
