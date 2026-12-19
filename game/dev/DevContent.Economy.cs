using Funfun.Sim.Content;
using Funfun.Sim.Spatial;

namespace Funfun.Game.DevSim;

/// <summary>dev-only 内容表分片：只负责构造对应领域的内容行，句柄仍由 DevContent 统一排序。</summary>
public sealed partial class DevContent : IContent
{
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
}
