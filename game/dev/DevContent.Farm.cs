using Funfun.Sim.Content;
using Funfun.Sim.Spatial;

namespace Funfun.Game.DevSim;

/// <summary>dev-only 内容表分片：只负责构造对应领域的内容行，句柄仍由 DevContent 统一排序。</summary>
public sealed partial class DevContent : IContent
{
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
}
