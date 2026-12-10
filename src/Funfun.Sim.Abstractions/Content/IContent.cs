namespace Funfun.Sim.Content;

/// <summary>
/// 本局使用的全部内容：基础内容、mod 新增内容与补丁合并后的最终结果。
/// 内容在加载后不可变；运行期不增删行，句柄因此在一局内稳定。
/// </summary>
/// <remarks>
/// <para>每张表按 id 序数排序，句柄 = 下标。带 <c>Def</c> 后缀的单例对象来自单个 JSON 文件。
/// 文件名见 <see cref="ContentFiles"/>；字段语义与 JSON 键名见 <c>docs/06-数据格式.md</c> 与
/// <c>docs/reference/content.md</c>。</para>
/// <para>除 <see cref="WeatherWeeks"/> 外，每张表都有字符串 id；引用一律用句柄，跨表引用在加载期解析成句柄。</para>
/// </remarks>
public interface IContent
{
    /// <summary>内容格式版本。</summary>
    int SchemaVersion { get; }

    /// <summary>内容指纹（全部表 id 的整体哈希）。</summary>
    ContentFingerprint Fingerprint { get; }

    /// <summary>时间与日历参数（<see cref="ContentFiles.Time"/>）。</summary>
    TimeDef Time { get; }

    /// <summary>季节与小时天气表（<see cref="ContentFiles.Calendar"/>）。</summary>
    CalendarDef Calendar { get; }

    /// <summary>全局常量（<see cref="ContentFiles.Constants"/>）。</summary>
    ConstantsDef Constants { get; }

    /// <summary>调参常量（<see cref="ContentFiles.Tuning"/>）。</summary>
    TuningDef Tuning { get; }

    /// <summary>地图布局（<see cref="ContentFiles.Map"/>）。</summary>
    MapDef Map { get; }

    /// <summary>新档配置（<see cref="ContentFiles.NewGame"/>）。</summary>
    NewGameDef NewGame { get; }

    /// <summary>观光参数（<see cref="ContentFiles.Tourism"/>）。</summary>
    TourismDef Tourism { get; }

    /// <summary>技能商店配置（<see cref="ContentFiles.SkillShop"/>）。</summary>
    SkillShopDef SkillShop { get; }

    /// <summary>作物（<see cref="ContentFiles.Crops"/>）。</summary>
    IContentTable<CropDef> Crops { get; }

    /// <summary>技能（<see cref="ContentFiles.Skills"/>）。</summary>
    IContentTable<SkillDef> Skills { get; }

    /// <summary>天气（<see cref="ContentFiles.Weathers"/>）。</summary>
    IContentTable<WeatherDef> Weathers { get; }

    /// <summary>建筑（<see cref="ContentFiles.Buildings"/>）。</summary>
    IContentTable<BuildingDef> Buildings { get; }

    /// <summary>建筑组合（<see cref="ContentFiles.Combinations"/>）。</summary>
    IContentTable<CombinationDef> Combinations { get; }

    /// <summary>组合配方（<see cref="ContentFiles.CombinationRecipes"/>）。</summary>
    IContentTable<CombinationRecipeDef> CombinationRecipes { get; }

    /// <summary>加工配方（<see cref="ContentFiles.FactoryRecipes"/>）。</summary>
    IContentTable<FactoryRecipeDef> FactoryRecipes { get; }

    /// <summary>工人模板（<see cref="ContentFiles.Workers"/>）。</summary>
    IContentTable<WorkerDef> Workers { get; }

    /// <summary>工人装备（<see cref="ContentFiles.Equipment"/>）。</summary>
    IContentTable<EquipmentDef> Equipment { get; }

    /// <summary>道具（<see cref="ContentFiles.Items"/>）。</summary>
    IContentTable<ItemDef> Items { get; }

    /// <summary>午饭菜单（<see cref="ContentFiles.Lunches"/>）。</summary>
    IContentTable<LunchDef> Lunches { get; }

    /// <summary>动物（<see cref="ContentFiles.Animals"/>）。</summary>
    IContentTable<AnimalDef> Animals { get; }

    /// <summary>采集点（<see cref="ContentFiles.Gathering"/>）。</summary>
    IContentTable<GatheringNodeDef> GatheringNodes { get; }

    /// <summary>待售土地（<see cref="ContentFiles.Land"/>）。</summary>
    IContentTable<LandParcelDef> LandParcels { get; }

    /// <summary>车辆（<see cref="ContentFiles.Vehicles"/>）。</summary>
    IContentTable<VehicleDef> Vehicles { get; }

    /// <summary>执照（<see cref="ContentFiles.Licenses"/>）。</summary>
    IContentTable<LicenseDef> Licenses { get; }

    /// <summary>研究（<see cref="ContentFiles.Research"/>）。</summary>
    IContentTable<ResearchDef> Research { get; }

    /// <summary>委托（<see cref="ContentFiles.Requests"/>）。</summary>
    IContentTable<RequestDef> Requests { get; }

    /// <summary>顾客（<see cref="ContentFiles.Customers"/>）。</summary>
    IContentTable<CustomerDef> Customers { get; }

    /// <summary>排名对手（<see cref="ContentFiles.Rivals"/>）。</summary>
    IContentTable<RivalDef> Rivals { get; }

    /// <summary>评鉴（<see cref="ContentFiles.Contests"/>）。</summary>
    IContentTable<ContestDef> Contests { get; }

    /// <summary>农场榜（<see cref="ContentFiles.RankingFarms"/>）。</summary>
    IContentTable<RankingFarmDef> RankingFarms { get; }

    /// <summary>作物产量榜（<see cref="ContentFiles.RankingCrops"/>）。</summary>
    IContentTable<RankingCropDef> RankingCrops { get; }

    /// <summary>害虫（<see cref="ContentFiles.Pests"/>）。</summary>
    IContentTable<PestDef> Pests { get; }

    /// <summary>月度事件（<see cref="ContentFiles.Events"/>）。</summary>
    IContentTable<EventDef> Events { get; }

    /// <summary>剧情（<see cref="ContentFiles.Stories"/>）。</summary>
    IContentTable<StoryDef> Stories { get; }

    /// <summary>延迟事件（<see cref="ContentFiles.DelayedEvents"/>）。</summary>
    IContentTable<DelayedEventDef> DelayedEvents { get; }

    /// <summary>事件日志模板（<see cref="ContentFiles.EventLog"/>）。</summary>
    IContentTable<EventLogDef> EventLogs { get; }

    /// <summary>图鉴条目（<see cref="ContentFiles.Bibles"/>）。</summary>
    IContentTable<BibleDef> Bibles { get; }

    /// <summary>投资（<see cref="ContentFiles.Investments"/>）。</summary>
    IContentTable<InvestmentDef> Investments { get; }

    /// <summary>场所（<see cref="ContentFiles.Places"/>）。</summary>
    IContentTable<PlaceDef> Places { get; }

    /// <summary>观光点（<see cref="ContentFiles.Tours"/>）。</summary>
    IContentTable<TourDef> Tours { get; }

    /// <summary>角色（<see cref="ContentFiles.Characters"/>）。</summary>
    IContentTable<CharacterDef> Characters { get; }

    /// <summary>建筑模型（<see cref="ContentFiles.ChipModels"/>）。</summary>
    IContentTable<ChipModelDef> ChipModels { get; }

    /// <summary>建筑内置物件（<see cref="ContentFiles.ChipItems"/>）。</summary>
    IContentTable<ChipItemDef> ChipItems { get; }

    /// <summary>天气硬表（<see cref="ContentFiles.WeatherWeeks"/>），按「月 × 周」查。</summary>
    IReadOnlyList<WeatherWeekDef> WeatherWeeks { get; }

    /// <summary>查某月某周的天气硬表；没有配置时返回 false。</summary>
    bool TryGetWeatherWeek(int month, int week, out WeatherWeekDef? definition);

    /// <summary>已加载的 mod（按加载顺序）。</summary>
    IReadOnlyList<ModInfo> Mods { get; }

    /// <summary>mod 动态组件 schema（按 id 排序）。</summary>
    IReadOnlyList<ModComponentSchema> ModComponents { get; }

    /// <summary>mod 蓝图（按 id 排序）。</summary>
    IReadOnlyList<ModBlueprintDef> ModBlueprints { get; }

    /// <summary>mod 声明式系统（按执行顺序排序）。</summary>
    IReadOnlyList<ModSystemInfo> ModSystems { get; }
}
