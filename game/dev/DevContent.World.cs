using Funfun.Sim.Content;
using Funfun.Sim.Spatial;

namespace Funfun.Game.DevSim;

/// <summary>dev-only 内容表分片：只负责构造对应领域的内容行，句柄仍由 DevContent 统一排序。</summary>
public sealed partial class DevContent : IContent
{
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
