using Funfun.Sim.Content;
using Funfun.Sim.Spatial;

namespace Funfun.Game.DevSim;

/// <summary>dev-only 内容表分片：只负责构造对应领域的内容行，句柄仍由 DevContent 统一排序。</summary>
public sealed partial class DevContent : IContent
{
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
}
